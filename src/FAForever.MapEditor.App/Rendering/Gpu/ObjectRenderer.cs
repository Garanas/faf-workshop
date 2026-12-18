using System.Collections.Immutable;
using System.Numerics;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Commands;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Workspaces;
using Silk.NET.OpenGL;
using FAForever.MapEditor.Project.Editing;

namespace FAForever.MapEditor.App.Rendering.Gpu;

/// <summary>
/// What the 3D view shows of the objects on the map in a frame.
/// </summary>
/// <param name="Catalog">The workspace's assets, where the models of the blueprints come from.</param>
/// <param name="Props">Whether the props show (the overlay <c>props</c>).</param>
/// <param name="Units">Whether the units show (<c>units</c>).</param>
/// <param name="Markers">Whether the spawns, deposits, AI markers and weather show (<c>markers</c>).</param>
/// <param name="PathNodes">Whether the path nodes show (<c>pathNodes</c>).</param>
/// <param name="Highlighted">The objects drawn highlighted (the selection); null for none.</param>
/// <param name="Eye">Where the camera is: the markers keep their size on screen from afar.</param>
/// <param name="HighlightColor">The highlight's colour, from the theme.</param>
/// <param name="MissingColor">The colour of the box that stands in for a model the workspace does
/// not have, from the theme.</param>
/// <param name="MarkerKinds">The kinds of markers that show, of those <paramref name="Markers"/> and <paramref name="PathNodes"/> show (user story R-6).</param>
/// <param name="Hovered">The object under the mouse, drawn lightly highlighted; null for none.</param>
/// <param name="EffectColor">The colour of the diamond drawn for a prop the game shows as an effect, from the theme.</param>
/// <param name="HighestDetail">Whether every model is drawn at its first level of detail whatever its depth (renders for print).</param>
/// <param name="Ghosts">The units the place tool would place, drawn translucent where they would stand (user story U-12); null for none.</param>
/// <param name="DangerColor">The colour a ghost that breaks a rule is mixed with, from the theme.</param>
/// <param name="FindCube">The cube map of a game path (<see cref="GameTextures.FindCube"/>), where the models
/// find the environment they reflect (the map's, <c>Sky.EnvironmentCubemaps</c>); null for none: the
/// gradient of <see cref="MeshPreview.DefaultEnvironment"/>.</param>
internal sealed record ObjectFrame(
    AssetCatalog Catalog,
    bool Props,
    bool Units,
    bool Markers,
    bool PathNodes,
    IReadOnlySet<ObjectRef>? Highlighted,
    Vector3 Eye,
    Vector3 HighlightColor,
    Vector3 MissingColor,
    MarkerKinds MarkerKinds = MarkerKinds.All,
    ObjectRef? Hovered = null,
    IReadOnlySet<ObjectRef>? Isolated = null,
    Vector3 EffectColor = default,
    IReadOnlyList<UnitGhost>? Ghosts = null,
    Vector3 DangerColor = default,
    bool HighestDetail = false,
    Func<string, TextureSource?>? FindCube = null)
{
    /// <summary>
    /// Whether the thing is drawn: every thing, or only those of the isolated selection.
    /// </summary>
    public bool Shows(ObjectRef thing) => Isolated?.Contains(thing) != false;

    /// <summary>
    /// How strongly an object is highlighted: 1 selected, less under the mouse, else 0.
    /// </summary>
    public float HighlightOf(ObjectRef thing) => Highlighted?.Contains(thing) == true ? 1 : Hovered == thing ? HoverStrength : 0;

    /// <summary>
    /// How strongly the object under the mouse is highlighted.
    /// </summary>
    public const float HoverStrength = 0.45f;
}

/// <summary>
/// Draws the objects on the map: the props and units with their models (<see cref="ObjectModels"/>),
/// instanced, one draw per blueprint; a box for a blueprint the workspace has no model of; and the
/// markers as diamonds in their kind's colour, one draw for all. The instances are made again
/// only when the objects (or what is highlighted) change; the models and their albedo textures are
/// read on threads of the pool and go on the card with the next frame.
/// </summary>
internal sealed unsafe partial class ObjectRenderer : IDisposable
{
    // four rows of a placement: sixteen floats an instance
    private const int ModelStride = 16 * sizeof(float);

    // place and size, colour and highlight: eight floats a marker
    private const int MarkerStride = 8 * sizeof(float);

    private readonly GL _gl;
    private readonly ObjectModels _models;
    private readonly GpuTextureCache _textures;
    private readonly TerrainRenderer.Program _model;

    /// <summary>
    /// Whether the models are shaded as the game shades them (<c>game</c>) or, because that program did not compile
    /// or link on this card, in the simpler look of <see cref="ObjectShaders.ModelFragmentFallback"/> (<c>fallback</c>).
    /// </summary>
    public string ShadingProgram { get; }

    /// <summary>
    /// What the card said when the game's shading did not compile or link; empty when it did.
    /// </summary>
    public string ShadingLog { get; } = "";
    private readonly TerrainRenderer.Program _marker;
    private readonly uint _sampler;
    private readonly uint _white;
    private readonly uint _flatNormal;
    private readonly uint _blackSpecular;
    private readonly uint _gradientCube;
    private readonly uint _cubeSampler;
    private readonly GpuMesh _box;
    private readonly GpuMesh _diamond;
    private readonly Dictionary<(string Model, int Lod), GpuMesh> _meshes = [];

    private readonly Instances _props;
    private readonly Instances _units;
    private readonly Instances _ghosts;

    /// <summary>
    /// How much of a ghost shows: translucent enough to see the ground and the models it would stand among.
    /// </summary>
    private const float GhostAlpha = 0.55f;
    private readonly uint _markerInstances;
    private int _markerCount;
    private object? _markersOf;

    public ObjectRenderer(GL gl, bool es, ObjectModels models, Action textureLoaded)
    {
        _gl = gl;
        _models = models;
        _textures = new GpuTextureCache(gl, textureLoaded);
        try
        {
            _model = new TerrainRenderer.Program(gl, ObjectShaders.ModelVertex(es), ObjectShaders.ModelFragment(es));
            ShadingProgram = "game";
        }
        catch (InvalidOperationException failure)
        {
            // a card that cannot build the game's shading still shows the models, lit by the sun alone
            ShadingLog = failure.Message;
            _model = new TerrainRenderer.Program(gl, ObjectShaders.ModelVertex(es), ObjectShaders.ModelFragmentFallback(es));
            ShadingProgram = "fallback";
        }
        _marker = new TerrainRenderer.Program(gl, ObjectShaders.MarkerVertex(es), ObjectShaders.MarkerFragment(es));

        _sampler = gl.GenSampler();
        gl.SamplerParameter(_sampler, SamplerParameterI.WrapS, (int)GLEnum.Repeat);
        gl.SamplerParameter(_sampler, SamplerParameterI.WrapT, (int)GLEnum.Repeat);
        gl.SamplerParameter(_sampler, SamplerParameterI.MinFilter, (int)GLEnum.LinearMipmapLinear);
        gl.SamplerParameter(_sampler, SamplerParameterI.MagFilter, (int)GLEnum.Linear);
        _white = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture1);
        GpuTextureCache.UploadRgba(gl, _white, 1, 1, [255, 255, 255, 255], mipmaps: false);

        // every texture unit of the model program always has a complete texture: a draw whose sampler has
        // none is skipped without an error. The game's normal map has x in green and y in alpha, flat is half of each
        _flatNormal = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture2);
        GpuTextureCache.UploadRgba(gl, _flatNormal, 1, 1, [128, 128, 255, 128], mipmaps: false);
        _blackSpecular = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture3);
        GpuTextureCache.UploadRgba(gl, _blackSpecular, 1, 1, [0, 0, 0, 0], mipmaps: false);
        _gradientCube = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture4);
        UploadGradientCube(gl, _gradientCube);
        _cubeSampler = gl.GenSampler();
        gl.SamplerParameter(_cubeSampler, SamplerParameterI.WrapS, (int)GLEnum.ClampToEdge);
        gl.SamplerParameter(_cubeSampler, SamplerParameterI.WrapT, (int)GLEnum.ClampToEdge);
        gl.SamplerParameter(_cubeSampler, SamplerParameterI.WrapR, (int)GLEnum.ClampToEdge);
        gl.SamplerParameter(_cubeSampler, SamplerParameterI.MinFilter, (int)GLEnum.LinearMipmapLinear);
        gl.SamplerParameter(_cubeSampler, SamplerParameterI.MagFilter, (int)GLEnum.Linear);

        _box = new GpuMesh(gl, BoxVertices(), BoxIndices());
        (float[] diamond, ushort[] diamondIndices) = Diamond();
        _diamond = new GpuMesh(gl, diamond, diamondIndices);
        _props = new Instances(gl);
        _units = new Instances(gl);
        _ghosts = new Instances(gl);
        _markerInstances = gl.GenBuffer();
    }

    /// <summary>
    /// The props, units, ghosts and markers drawn in the last frame, the draws they took, the models on
    /// the card, the blueprints drawn as a box for want of a model, and the triangles of the models.
    /// </summary>
    public (int Props, int Units, int Ghosts, int Markers, int Draws, int Meshes, int Missing, long Triangles) State { get; private set; }

    /// <summary>
    /// The models' textures being read, not on the card yet.
    /// </summary>
    public int TexturesLoading => _textures.Loading;

    /// <summary>
    /// The textures of the models (albedo, normal and specular maps, the environment cube) on the card,
    /// whether the cube the models reflect is the map's own (else the gradient that stands in for it), and
    /// the graphics memory in bytes of the models' vertex buffers.
    /// </summary>
    public (int Textures, bool MapEnvironment, long VertexBytes) Shading => (_textures.Count, _mapEnvironment, _vertexBytes);

    private bool _mapEnvironment;
    private long _vertexBytes;

    private long _triangles;

    /// <summary>
    /// The objects that lie on the terrain and hide what is behind them: the props and units.
    /// Call after the terrain, with the depth test on and depth writes on.
    /// </summary>
    /// <param name="sweep">Whether textures this draw did not use are let go (false while several views of one frame share them).</param>
    public void DrawModels(MapDocument document, Matrix4x4 viewProjection, ObjectFrame frame, bool sweep = true)
    {
        // uploads bind to the active unit: the albedo's own
        _gl.ActiveTexture(TextureUnit.Texture1);
        _textures.Upload();
        uint environment = EnvironmentOf(document, frame);

        int draws = 0;
        int props = 0;
        int units = 0;
        int missing = 0;
        _triangles = 0;
        _model.Use();
        _model.Set("uViewProjection", viewProjection);
        SetLighting(_model, document);
        _model.Set("uHighlight", frame.HighlightColor.X, frame.HighlightColor.Y, frame.HighlightColor.Z);
        SetModelUniforms(document, frame, environment);
        _model.Set("uGhostAlpha", 1f);

        if (frame.Props)
        {
            using Performance.Span measure = Performance.Measure("3d.draw-props");
            // the thing under the mouse changes as the mouse moves: only a prop under it makes the props again
            _props.Update((document.Props, frame.Highlighted, frame.Hovered is { Kind: ObjectKind.Prop } hoveredProp ? hoveredProp : (ObjectRef?)null, frame.Isolated), () => document.Props.Where(prop => frame.Shows(ObjectRef.Prop(prop.Id))).Select(prop =>
                (prop.Blueprint, ObjectPlacement.Prop(prop), frame.HighlightOf(ObjectRef.Prop(prop.Id)), 0f, 0)));
            _props.Arrange(blueprint => _models.Get(blueprint, frame.Catalog, out _), viewProjection, frame.Eye, _models.Loaded, frame.HighestDetail);
            (int drawn, int runs, int boxes) = DrawRuns(_props, frame);
            props = drawn;
            draws += runs;
            missing += boxes;
        }
        if (frame.Units)
        {
            using Performance.Span measure = Performance.Measure("3d.draw-units");
            _units.Update((document.Armies, frame.Highlighted, frame.Hovered is { Kind: ObjectKind.Unit } hoveredUnit ? hoveredUnit : (ObjectRef?)null, frame.Isolated), () =>
            {
                // wrecks are drawn grey and dark (U-5)
                ImmutableHashSet<string> wrecks = document.Wrecks();
                return ObjectPlacement.Units(document).Where(placed => frame.Shows(ObjectRef.Unit(placed.Unit.Name))).Select(placed =>
                    (placed.Unit.Blueprint, ObjectPlacement.Unit(placed.Unit), frame.HighlightOf(ObjectRef.Unit(placed.Unit.Name)), wrecks.Contains(placed.Unit.Name) ? 1f : 0f,
                        ArmyIndexOf(document, placed.Army)));
            });
            _units.Arrange(blueprint => _models.Get(blueprint, frame.Catalog, out _), viewProjection, frame.Eye, _models.Loaded, frame.HighestDetail);
            (int drawn, int runs, int boxes) = DrawRuns(_units, frame);
            units = drawn;
            draws += runs;
            missing += boxes;
        }
        _gl.BindVertexArray(0);
        UnbindSamplers();
        if (sweep)
        {
            _textures.Sweep();
        }
        State = State with { Props = props, Units = units, Draws = draws, Meshes = _meshes.Count, Missing = missing, Triangles = _triangles };
    }

    /// <summary>
    /// The ghosts of the units the place tool would place (user story U-12): their models drawn
    /// translucent where a click or release puts them, one that breaks a rule mixed with the danger
    /// colour. Call right after <see cref="DrawModels"/>: the depth test keeps them among the models
    /// and behind hills; depth writes are off, so they hide nothing drawn after them. The blend
    /// function is put back as it was found.
    /// </summary>
    public void DrawGhosts(MapDocument document, Matrix4x4 viewProjection, ObjectFrame frame)
    {
        if (frame.Ghosts is not { Count: > 0 } ghosts)
        {
            State = State with { Ghosts = 0 };
            return;
        }
        using Performance.Span measure = Performance.Measure("3d.draw-ghosts");
        _gl.ActiveTexture(TextureUnit.Texture1);
        _model.Use();
        _model.Set("uViewProjection", viewProjection);
        SetLighting(_model, document);
        _model.Set("uHighlight", frame.DangerColor.X, frame.DangerColor.Y, frame.DangerColor.Z);
        SetModelUniforms(document, frame, EnvironmentOf(document, frame));
        _model.Set("uGhostAlpha", GhostAlpha);
        // the list is the tool's, made anew only when the places change (or the armies do): the instances stay meanwhile
        _ghosts.Update((ghosts, document.Armies), () => ghosts.Select(ghost =>
            (ghost.Blueprint, ghost.Placement, ghost.Blocked ? 1f : 0f, 0f, ArmyIndexOf(document, ghost.Army))));
        _ghosts.Arrange(blueprint => _models.Get(blueprint, frame.Catalog, out _), viewProjection, frame.Eye, _models.Loaded);
        bool blending = _gl.IsEnabled(EnableCap.Blend);
        _gl.GetInteger(GetPName.BlendSrcRgb, out int sourceRgb);
        _gl.GetInteger(GetPName.BlendDstRgb, out int destinationRgb);
        _gl.GetInteger(GetPName.BlendSrcAlpha, out int sourceAlpha);
        _gl.GetInteger(GetPName.BlendDstAlpha, out int destinationAlpha);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        (int drawn, int runs, _) = DrawRuns(_ghosts, frame);
        _gl.DepthMask(true);
        _gl.BlendFuncSeparate((BlendingFactor)sourceRgb, (BlendingFactor)destinationRgb, (BlendingFactor)sourceAlpha, (BlendingFactor)destinationAlpha);
        if (!blending)
        {
            _gl.Disable(EnableCap.Blend);
        }
        _gl.BindVertexArray(0);
        UnbindSamplers();
        State = State with { Ghosts = drawn, Draws = State.Draws + runs };
    }

    /// <summary>
    /// The markers' symbols. Call after the water: they stand on the terrain, in front of it.
    /// </summary>
    public void DrawMarkers(MapDocument document, Matrix4x4 viewProjection, ObjectFrame frame)
    {
        if (!frame.Markers && !frame.PathNodes)
        {
            State = State with { Markers = 0 };
            return;
        }
        using Performance.Span measure = Performance.Measure("3d.draw-markers");
        UpdateMarkers(document, frame);
        if (_markerCount == 0)
        {
            State = State with { Markers = 0 };
            return;
        }
        _marker.Use();
        _marker.Set("uViewProjection", viewProjection);
        _marker.Set("uEye", frame.Eye.X, frame.Eye.Y, frame.Eye.Z);
        _marker.Set("uNear", ObjectPlacement.MarkerNear);
        Vector3 sun = SunOf(document);
        _marker.Set("uSunDirection", sun.X, sun.Y, sun.Z);
        _marker.Set("uHighlight", frame.HighlightColor.X, frame.HighlightColor.Y, frame.HighlightColor.Z);
        _diamond.Bind();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _markerInstances);
        for (uint attribute = 3; attribute <= 4; attribute++)
        {
            _gl.EnableVertexAttribArray(attribute);
            _gl.VertexAttribPointer(attribute, 4, VertexAttribPointerType.Float, false, MarkerStride, (void*)((attribute - 3) * 4 * sizeof(float)));
            _gl.VertexAttribDivisor(attribute, 1);
        }
        _gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)_diamond.IndexCount, DrawElementsType.UnsignedShort, null, (uint)_markerCount);
        _gl.BindVertexArray(0);
        State = State with { Markers = _markerCount, Draws = State.Draws + 1 };
    }

    private (int Drawn, int Draws, int Missing) DrawRuns(Instances instances, ObjectFrame frame)
    {
        int drawn = 0;
        int draws = 0;
        int missing = 0;
        foreach (Run run in instances.Runs)
        {
            ObjectModels.Model? model = _models.Get(run.Blueprint, frame.Catalog, out bool absent);
            if (model is null && !absent)
            {
                // being read: it shows a moment later
                continue;
            }
            GpuMesh mesh;
            uint texture = _white;
            uint normals = _flatNormal;
            uint specular = _blackSpecular;
            float alphaTest = -1;
            _model.Set("uFoliage", model is { IsFoliage: true } ? 1f : 0f);
            _model.Set("uEnvironmentBlur", 1f);
            if (model is { IsEffect: true })
            {
                // the game shows an effect (steam, sand, mist) where the blueprint stands, not its marker mesh
                mesh = _diamond;
                _model.Set("uColor", frame.EffectColor.X, frame.EffectColor.Y, frame.EffectColor.Z);
                _model.Set("uShader", (int)PreviewShader.VertexNormal);
            }
            else if (model is not null)
            {
                int level = Math.Min(run.Lod, model.Lods.Length - 1);
                (level, texture) = LevelWithTexture(model, level);
                ObjectModels.Lod lod = model.Lods[level];
                mesh = MeshOf(model, level);
                alphaTest = lod.AlphaTest ?? -1;
                normals = _textures.Get(lod.Normals, _flatNormal);
                specular = _textures.Get(lod.Specular, _blackSpecular);
                _model.Set("uColor", 1, 1, 1);
                _model.Set("uShader", (int)lod.Shader);
            }
            else
            {
                mesh = _box;
                missing++;
                _model.Set("uColor", frame.MissingColor.X, frame.MissingColor.Y, frame.MissingColor.Z);
                _model.Set("uShader", (int)PreviewShader.VertexNormal);
            }
            _gl.ActiveTexture(TextureUnit.Texture1);
            _gl.BindTexture(TextureTarget.Texture2D, texture);
            _gl.ActiveTexture(TextureUnit.Texture2);
            _gl.BindTexture(TextureTarget.Texture2D, normals);
            _gl.ActiveTexture(TextureUnit.Texture3);
            _gl.BindTexture(TextureTarget.Texture2D, specular);
            _gl.ActiveTexture(TextureUnit.Texture1);
            _model.Set("uAlphaTest", alphaTest);

            mesh.Bind();
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, instances.Buffer);
            nint offset = run.First * ModelStride;
            for (uint attribute = 3; attribute <= 6; attribute++)
            {
                _gl.EnableVertexAttribArray(attribute);
                _gl.VertexAttribPointer(attribute, 4, VertexAttribPointerType.Float, false, ModelStride, (void*)(offset + (attribute - 3) * 4 * sizeof(float)));
                _gl.VertexAttribDivisor(attribute, 1);
            }
            _gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)mesh.IndexCount, DrawElementsType.UnsignedShort, null, (uint)run.Count);
            drawn += run.Count;
            _triangles += (long)run.Count * mesh.IndexCount / 3;
            draws++;
        }
        return (drawn, draws, missing);
    }

    /// <summary>
    /// The level to draw and its albedo: the level asked for once its texture is on the card. Until
    /// then (it is decoded on the pool, a few frames) the nearest level whose texture is there, its
    /// mesh with it, so a model that changes level as the camera moves keeps its colours rather
    /// than turning white; the fallback only when no level of the model has its texture yet.
    /// </summary>
    private (int Level, uint Texture) LevelWithTexture(ObjectModels.Model model, int level)
    {
        ObjectModels.Lod wanted = model.Lods[level];
        uint texture = wanted.AlphaTest is float cut ? _textures.GetCutOut(wanted.Albedo, _white, cut) : _textures.Get(wanted.Albedo, _white);
        if (texture != _white || wanted.Albedo is null)
        {
            return (level, texture);
        }
        for (int distance = 1; distance < model.Lods.Length; distance++)
        {
            foreach (int other in (ReadOnlySpan<int>)[level - distance, level + distance])
            {
                if (other >= 0 && other < model.Lods.Length && _textures.Peek(model.Lods[other].Albedo) is uint ready and not 0)
                {
                    return (other, ready);
                }
            }
        }
        return (level, texture);
    }

    /// <summary>
    /// A level of a model on the card, put there the first time it is drawn.
    /// </summary>
    private GpuMesh MeshOf(ObjectModels.Model model, int level)
    {
        if (!_meshes.TryGetValue((model.Key, level), out GpuMesh? mesh) || !ReferenceEquals(mesh.Of, model))
        {
            using Performance.Span measure = Performance.Measure("3d.upload-model");
            if (mesh is not null)
            {
                _vertexBytes -= mesh.VertexBytes;
            }
            mesh?.Dispose();
            _vertexBytes += model.Lods[level].Vertices.Length * (long)sizeof(float);
            mesh = new GpuMesh(_gl, model.Lods[level].Vertices, model.Lods[level].Indices) { Of = model };
            _meshes[(model.Key, level)] = mesh;
        }
        return mesh;
    }

    private void UpdateMarkers(MapDocument document, ObjectFrame frame)
    {
        object key = (document.Markers, document.Terrain.Heightmap, frame.Markers, frame.PathNodes, frame.Highlighted, frame.MarkerKinds, frame.Hovered, frame.Isolated);
        if (Equals(key, _markersOf))
        {
            return;
        }
        _markersOf = key;
        using Performance.Span measure = Performance.Measure("3d.update-markers");
        List<float> data = [];
        foreach (Marker marker in ObjectPlacement.Markers(document, frame.Markers, frame.PathNodes, frame.MarkerKinds).Where(marker => frame.Shows(ObjectRef.Marker(marker.Id))))
        {
            Vector3 place = ObjectPlacement.MarkerPlace(marker, document.Terrain.Heightmap);
            Color32 color = ViewModels.MarkersViewModel.ShownColour(marker);
            data.AddRange([place.X, place.Y, place.Z, ObjectPlacement.MarkerBase(marker),
                color.Red / 255f, color.Green / 255f, color.Blue / 255f, frame.HighlightOf(ObjectRef.Marker(marker.Id))]);
        }
        _markerCount = data.Count / 8;
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _markerInstances);
        float[] array = data.Count > 0 ? [.. data] : [0f];
        _gl.BufferData<float>(BufferTargetARB.ArrayBuffer, array, BufferUsageARB.StaticDraw);
    }

    /// <summary>
    /// The cube map the models reflect: the one the map names for units (<see cref="SkyFields.EnvironmentOf"/>) once
    /// it is on the card, the gradient meanwhile and when the map or the workspace has none.
    /// </summary>
    private uint EnvironmentOf(MapDocument document, ObjectFrame frame)
    {
        string path = SkyFields.EnvironmentOf(document.Sky);
        TextureSource? source = path.Length == 0 ? null : frame.FindCube?.Invoke(path);
        uint cube = _textures.GetCube(source, _gradientCube);
        _mapEnvironment = cube != _gradientCube;
        return cube;
    }

    /// <summary>
    /// The uniforms of the model program that hold for a whole frame: the light, the camera, the army colours
    /// and the texture units (1 albedo, 2 normal map, 3 specular map, 4 the cube map). A program that does not
    /// use a uniform has no location for it, which setting leaves alone.
    /// </summary>
    private void SetModelUniforms(MapDocument document, ObjectFrame frame, uint environment)
    {
        SetLighting(_model, document);
        _model.Set("uHighlight", frame.HighlightColor.X, frame.HighlightColor.Y, frame.HighlightColor.Z);
        Vector4 specularColor = document.Lighting.SpecularColor;
        _model.Set("uSpecularColor", specularColor.X, specularColor.Y, specularColor.Z, specularColor.W);
        _model.Set("uEye", frame.Eye.X, frame.Eye.Y, frame.Eye.Z);
        _model.SetArray3("uArmyColours", ArmyColoursOf(document));
        _model.Set("uAlbedo", 1);
        _model.Set("uNormals", 2);
        _model.Set("uSpecular", 3);
        _model.Set("uEnvironment", 4);
        foreach (uint unit in (ReadOnlySpan<uint>)[1, 2, 3])
        {
            _gl.BindSampler(unit, _sampler);
        }
        _gl.ActiveTexture(TextureUnit.Texture4);
        _gl.BindTexture(TextureTarget.TextureCubeMap, environment);
        _gl.BindSampler(4, _cubeSampler);
        _gl.ActiveTexture(TextureUnit.Texture1);
    }

    private void UnbindSamplers()
    {
        for (uint unit = 1; unit <= 4; unit++)
        {
            _gl.BindSampler(unit, 0);
        }
    }

    /// <summary>
    /// The highest army index: the colours of the armies are those of indices 1 to 16 (a map has at most 16),
    /// 17 is the civilians'.
    /// </summary>
    public const int CivilianArmy = 17;

    private const int MaxArmies = 16;

    /// <summary>
    /// The index the models' shader finds an army's team colour by: 0 for none (props), 1 to 16 for the
    /// document's armies in order, <see cref="CivilianArmy"/> for the civilians (<c>NEUTRAL_CIVILIAN</c>).
    /// </summary>
    /// <param name="position">The army's place in <see cref="MapDocument.Armies"/>.</param>
    public static int ArmyIndexOf(MapDocument document, int position) =>
        position < 0 || position >= document.Armies.Length ? 0
        : document.Armies[position].Name == "NEUTRAL_CIVILIAN" ? CivilianArmy
        : position % MaxArmies + 1;

    /// <summary>
    /// The index of the army called <paramref name="army"/>: 0 for none (null, or one the map does not have).
    /// </summary>
    public static int ArmyIndexOf(MapDocument document, string? army) =>
        army is null ? 0 : ArmyIndexOf(document, document.Armies.ToList().FindIndex(candidate => candidate.Name == army));

    private (ImmutableArray<Army> Armies, float[] Colours)? _armyColours;

    /// <summary>
    /// The team colour of each army index, three floats each (<see cref="ArmyColours"/>, the colour the 2D views
    /// give the army); index 0 is white, as for a model without an army.
    /// </summary>
    private ReadOnlySpan<float> ArmyColoursOf(MapDocument document)
    {
        if (_armyColours is not { } made || made.Armies != document.Armies)
        {
            float[] colours = new float[(CivilianArmy + 1) * 3];
            Array.Fill(colours, 1f);
            void Set(int index, uint argb)
            {
                colours[index * 3] = (argb >> 16 & 0xFF) / 255f;
                colours[index * 3 + 1] = (argb >> 8 & 0xFF) / 255f;
                colours[index * 3 + 2] = (argb & 0xFF) / 255f;
            }
            // the index of an army is its position in the list, so the colour is looked up by name once per army
            for (int position = 0; position < Math.Min(document.Armies.Length, MaxArmies); position++)
            {
                Set(position + 1, ViewModels.ArmyColours.Of(document, document.Armies[position].Name));
            }
            Set(CivilianArmy, ViewModels.ArmyColours.Civilian);
            made = (document.Armies, colours);
            _armyColours = made;
        }
        return made.Colours;
    }

    /// <summary>
    /// Makes the cube map that stands in for the map's environment: <see cref="MeshPreview.DefaultEnvironment"/>
    /// in each direction, 16 texels a side, with its mipmaps.
    /// </summary>
    private static void UploadGradientCube(GL gl, uint texture)
    {
        const int size = 16;
        gl.BindTexture(TextureTarget.TextureCubeMap, texture);
        byte[] face = new byte[size * size * 4];
        for (int side = 0; side < 6; side++)
        {
            for (int row = 0; row < size; row++)
            {
                for (int column = 0; column < size; column++)
                {
                    // the face's coordinates, from -1 to 1, as the graphics API's cube map lookup defines them
                    float s = 2 * (column + 0.5f) / size - 1;
                    float t = 2 * (row + 0.5f) / size - 1;
                    Vector3 direction = side switch
                    {
                        0 => new Vector3(1, -t, -s),
                        1 => new Vector3(-1, -t, s),
                        2 => new Vector3(s, 1, t),
                        3 => new Vector3(s, -1, -t),
                        4 => new Vector3(s, -t, 1),
                        _ => new Vector3(-s, -t, -1),
                    };
                    Vector3 color = MeshPreview.DefaultEnvironment(Vector3.Normalize(direction));
                    int at = (row * size + column) * 4;
                    face[at] = (byte)Math.Clamp((int)MathF.Round(color.X * 255), 0, 255);
                    face[at + 1] = (byte)Math.Clamp((int)MathF.Round(color.Y * 255), 0, 255);
                    face[at + 2] = (byte)Math.Clamp((int)MathF.Round(color.Z * 255), 0, 255);
                    face[at + 3] = 255;
                }
            }
            gl.TexImage2D(TextureTarget.TextureCubeMapPositiveX + side, 0, InternalFormat.Rgba8, (uint)size, (uint)size, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (ReadOnlySpan<byte>)face);
        }
        gl.GenerateMipmap(TextureTarget.TextureCubeMap);
    }

    private static Vector3 SunOf(MapDocument document) =>
        document.Lighting.SunDirection.LengthSquared() > 0 ? Vector3.Normalize(document.Lighting.SunDirection) : Vector3.UnitY;

    private static void SetLighting(TerrainRenderer.Program program, MapDocument document)
    {
        Lighting lighting = document.Lighting;
        Vector3 sun = SunOf(document);
        program.Set("uSunDirection", sun.X, sun.Y, sun.Z);
        program.Set("uSunColor", lighting.SunColor.X, lighting.SunColor.Y, lighting.SunColor.Z);
        program.Set("uSunAmbience", lighting.SunAmbience.X, lighting.SunAmbience.Y, lighting.SunAmbience.Z);
        program.Set("uShadowFill", lighting.ShadowFillColor.X, lighting.ShadowFillColor.Y, lighting.ShadowFillColor.Z);
        program.Set("uLightMultiplier", lighting.Multiplier);
    }

    #region Shapes

    /// <summary>
    /// A box of one ogrid standing on the ground (<see cref="ObjectBounds.Box"/>), a normal per face.
    /// </summary>
    private static float[] BoxVertices()
    {
        List<float> vertices = [];
        Vector3[] normals = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        foreach (Vector3 normal in normals)
        {
            Vector3 side = MathF.Abs(normal.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 other = Vector3.Cross(normal, side);
            foreach ((float a, float b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                Vector3 corner = (normal + side * a + other * b) * 0.5f + new Vector3(0, 0.5f, 0);
                vertices.AddRange([corner.X, corner.Y, corner.Z, normal.X, normal.Y, normal.Z, 0, 0, 0, 0, 0, 0, (a + 1) / 2, (b + 1) / 2, 0, 0]);
            }
        }
        return [.. vertices];
    }

    private static ushort[] BoxIndices()
    {
        List<ushort> indices = [];
        for (int face = 0; face < 6; face++)
        {
            ushort first = (ushort)(face * 4);
            indices.AddRange([first, (ushort)(first + 1), (ushort)(first + 2), first, (ushort)(first + 2), (ushort)(first + 3)]);
        }
        return [.. indices];
    }

    /// <summary>
    /// An upright diamond one unit high, its lower tip at the origin, a normal per facet.
    /// </summary>
    private static (float[] Vertices, ushort[] Indices) Diamond()
    {
        const float waist = 0.55f;
        const float radius = 0.32f;
        Vector3 bottom = Vector3.Zero;
        Vector3 top = new Vector3(0, 1, 0);
        Vector3[] ring = [new Vector3(radius, waist, 0), new Vector3(0, waist, radius), new Vector3(-radius, waist, 0), new Vector3(0, waist, -radius)];
        List<float> vertices = [];
        List<ushort> indices = [];
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = ring[i];
            Vector3 b = ring[(i + 1) % 4];
            foreach ((Vector3 p, Vector3 q, Vector3 r) in new[] { (top, b, a), (bottom, a, b) })
            {
                Vector3 normal = Vector3.Normalize(Vector3.Cross(q - p, r - p));
                if (Vector3.Dot(normal, (p + q + r) / 3 - new Vector3(0, waist, 0)) < 0)
                {
                    normal = -normal;
                }
                foreach (Vector3 corner in new[] { p, q, r })
                {
                    indices.Add((ushort)(vertices.Count / ObjectModels.VertexFloats));
                    vertices.AddRange([corner.X, corner.Y, corner.Z, normal.X, normal.Y, normal.Z, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
                }
            }
        }
        return ([.. vertices], [.. indices]);
    }

    #endregion

    public void Dispose()
    {
        _textures.Dispose();
        _model.Dispose();
        _marker.Dispose();
        _box.Dispose();
        _diamond.Dispose();
        foreach (GpuMesh mesh in _meshes.Values)
        {
            mesh.Dispose();
        }
        _meshes.Clear();
        _props.Dispose();
        _units.Dispose();
        _ghosts.Dispose();
        _gl.DeleteBuffer(_markerInstances);
        _gl.DeleteSampler(_sampler);
        _gl.DeleteTexture(_white);
        _gl.DeleteTexture(_flatNormal);
        _gl.DeleteTexture(_blackSpecular);
        _gl.DeleteTexture(_gradientCube);
        _gl.DeleteSampler(_cubeSampler);
    }

    /// <summary>
    /// A run of instances with one blueprint and level of detail: one draw.
    /// </summary>
    private sealed record Run(string Blueprint, int Lod, int First, int Count);

    /// <summary>
    /// The placements of the objects of one kind, grouped by blueprint, made again when what they
    /// are made of changes; and on the card, per frame, the ones the camera sees, in runs by
    /// blueprint and level of detail.
    /// </summary>
    private sealed class Instances(GL gl) : IDisposable
    {
        private sealed class Group(string blueprint)
        {
            public string Blueprint { get; } = blueprint;

            // sixteen floats a placement: its four rows, the first row's fourth the highlight, the second's
            // whether it is a wreck, the third's the army's index
            public List<float> Building { get; } = [];

            public float[] Rows { get; set; } = [];

            public int Count => Rows.Length / 16;

            // the sphere around each instance, for the bounds it was worked out for
            public Vector3[] Centers { get; private set; } = [];

            public float[] Radii { get; private set; } = [];

            private ObjectBounds? _spheresOf;

            /// <summary>
            /// Works out the sphere around each instance again when the model's bounds changed
            /// (the model was read).
            /// </summary>
            public void Spheres(ObjectBounds bounds)
            {
                if (_spheresOf == bounds)
                {
                    return;
                }
                _spheresOf = bounds;
                Vector3 center = (bounds.Min + bounds.Max) / 2;
                float radius = (bounds.Max - bounds.Min).Length() / 2;
                Centers = new Vector3[Count];
                Radii = new float[Count];
                for (int i = 0; i < Count; i++)
                {
                    int r = i * 16;
                    Vector3 x = new Vector3(Rows[r], Rows[r + 1], Rows[r + 2]);
                    Vector3 y = new Vector3(Rows[r + 4], Rows[r + 5], Rows[r + 6]);
                    Vector3 z = new Vector3(Rows[r + 8], Rows[r + 9], Rows[r + 10]);
                    Centers[i] = center.X * x + center.Y * y + center.Z * z + new Vector3(Rows[r + 12], Rows[r + 13], Rows[r + 14]);
                    Radii[i] = radius * MathF.Sqrt(Math.Max(x.LengthSquared(), Math.Max(y.LengthSquared(), z.LengthSquared())));
                }
            }
        }

        private readonly List<Group> _groups = [];
        private object? _of;
        private object? _arrangedFor;
        private float[] _data = new float[16];
        private int _capacity;

        public uint Buffer { get; } = gl.GenBuffer();

        public List<Run> Runs { get; } = [];

        /// <param name="of">What the instances are made of; they are made again when it changes.</param>
        /// <param name="objects">Each object's blueprint, placement, highlight, whether it is a wreck (0 or 1) and
        /// the index of its army (<see cref="ArmyIndexOf(MapDocument, int)"/>).</param>
        public void Update(object of, Func<IEnumerable<(string Blueprint, Matrix4x4 Placement, float Highlighted, float Wreck, int Army)>> objects)
        {
            if (Equals(of, _of))
            {
                return;
            }
            _of = of;
            _arrangedFor = null;
            using Performance.Span measure = Performance.Measure("3d.update-objects");
            Dictionary<string, Group> byBlueprint = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
            _groups.Clear();
            foreach ((string blueprint, Matrix4x4 m, float highlighted, float wreck, int army) in objects())
            {
                if (!byBlueprint.TryGetValue(blueprint, out Group? group))
                {
                    group = new Group(blueprint);
                    byBlueprint[blueprint] = group;
                    _groups.Add(group);
                }
                group.Building.AddRange([m.M11, m.M12, m.M13, highlighted, m.M21, m.M22, m.M23, wreck, m.M31, m.M32, m.M33, army, m.M41, m.M42, m.M43, 1]);
            }
            foreach (Group group in _groups)
            {
                group.Rows = [.. group.Building];
                group.Building.Clear();
            }
        }

        /// <summary>
        /// Puts on the card the instances inside the view, each with the level of detail its
        /// depth in the view asks for (the engine's: the placement's position along the line of
        /// sight, <see cref="ObjectLods.ViewDepth"/>); again only when the camera, the instances or
        /// the models read changed.
        /// </summary>
        /// <param name="modelOf">A blueprint's model, or null while there is none (a box, or nothing yet).</param>
        /// <param name="modelsRead">How many models are read: another number arranges them again.</param>
        public void Arrange(Func<string, ObjectModels.Model?> modelOf, Matrix4x4 viewProjection, Vector3 eye, int modelsRead, bool highestDetail = false)
        {
            object key = (viewProjection, eye, modelsRead, highestDetail);
            if (Equals(key, _arrangedFor))
            {
                return;
            }
            _arrangedFor = key;
            using Performance.Span measure = Performance.Measure("3d.arrange-objects");
            Vector4[] planes = FrustumOf(viewProjection);
            Vector3 forward = ObjectLods.ForwardOf(viewProjection);
            Runs.Clear();
            int total = _groups.Sum(group => group.Count);
            if (_data.Length < total * 16)
            {
                _data = new float[Math.Max(16, total * 16)];
            }
            int at = 0;
            List<int>[] byLod = [];
            foreach (Group group in _groups)
            {
                ObjectModels.Model? model = modelOf(group.Blueprint);
                group.Spheres(model?.Bounds ?? ObjectBounds.Box);
                int levels = model?.Lods.Length ?? 1;
                if (byLod.Length < levels)
                {
                    byLod = [.. Enumerable.Range(0, levels).Select(_ => new List<int>())];
                }
                for (int level = 0; level < levels; level++)
                {
                    byLod[level].Clear();
                }

                float[] rows = group.Rows;
                Vector3[] centers = group.Centers;
                float[] radii = group.Radii;
                for (int i = 0; i < centers.Length; i++)
                {
                    if (Inside(planes, centers[i], radii[i]))
                    {
                        int r = i * 16;
                        Vector3 position = new Vector3(rows[r + 12], rows[r + 13], rows[r + 14]);
                        byLod[highestDetail ? 0 : model?.LodAt(ObjectLods.ViewDepth(forward, eye, position)) ?? 0].Add(r);
                    }
                }
                for (int level = 0; level < levels; level++)
                {
                    List<int> chosen = byLod[level];
                    if (chosen.Count == 0)
                    {
                        continue;
                    }
                    Runs.Add(new Run(group.Blueprint, level, at / 16, chosen.Count));
                    foreach (int r in chosen)
                    {
                        rows.AsSpan(r, 16).CopyTo(_data.AsSpan(at));
                        at += 16;
                    }
                }
            }

            gl.BindBuffer(BufferTargetARB.ArrayBuffer, Buffer);
            if (_capacity < _data.Length)
            {
                gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _data, BufferUsageARB.DynamicDraw);
                _capacity = _data.Length;
            }
            else if (at > 0)
            {
                gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, _data.AsSpan(0, at));
            }
        }

        /// <summary>
        /// The six planes of what the camera sees (left, right, bottom, top, near, far), each as a
        /// normal pointing inwards and a distance, normalized.
        /// </summary>
        private static Vector4[] FrustumOf(Matrix4x4 m)
        {
            Vector4 column1 = new Vector4(m.M11, m.M21, m.M31, m.M41);
            Vector4 column2 = new Vector4(m.M12, m.M22, m.M32, m.M42);
            Vector4 column3 = new Vector4(m.M13, m.M23, m.M33, m.M43);
            Vector4 column4 = new Vector4(m.M14, m.M24, m.M34, m.M44);
            Vector4[] planes = [column4 + column1, column4 - column1, column4 + column2, column4 - column2, column3, column4 - column3];
            for (int i = 0; i < planes.Length; i++)
            {
                float length = new Vector3(planes[i].X, planes[i].Y, planes[i].Z).Length();
                planes[i] = length > 0 ? planes[i] / length : planes[i];
            }
            return planes;
        }

        private static bool Inside(Vector4[] planes, Vector3 center, float radius)
        {
            foreach (Vector4 plane in planes)
            {
                if (plane.X * center.X + plane.Y * center.Y + plane.Z * center.Z + plane.W < -radius)
                {
                    return false;
                }
            }
            return true;
        }

        public void Dispose() => gl.DeleteBuffer(Buffer);
    }

    /// <summary>
    /// A model on the card: <see cref="ObjectModels.VertexFloats"/> floats a vertex (position, normal, tangent,
    /// binormal, two texture coordinates) and 16-bit indices.
    /// </summary>
    private sealed class GpuMesh : IDisposable
    {
        private readonly GL _gl;
        private readonly uint _vao;
        private readonly uint _vertices;
        private readonly uint _indices;

        public GpuMesh(GL gl, float[] vertices, ushort[] indices)
        {
            _gl = gl;
            _vao = gl.GenVertexArray();
            _vertices = gl.GenBuffer();
            _indices = gl.GenBuffer();
            gl.BindVertexArray(_vao);
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vertices);
            gl.BufferData<float>(BufferTargetARB.ArrayBuffer, vertices, BufferUsageARB.StaticDraw);
            const uint stride = ObjectModels.VertexFloats * sizeof(float);
            // location: floats in, first float
            (uint Location, int Size, int First)[] attributes = [(0, 3, 0), (1, 3, 3), (7, 3, 6), (8, 3, 9), (2, 2, 12), (9, 2, 14)];
            foreach ((uint location, int size, int first) in attributes)
            {
                gl.EnableVertexAttribArray(location);
                gl.VertexAttribPointer(location, size, VertexAttribPointerType.Float, false, stride, (void*)(first * sizeof(float)));
            }
            VertexBytes = vertices.Length * (long)sizeof(float);
            gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _indices);
            gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer, indices, BufferUsageARB.StaticDraw);
            gl.BindVertexArray(0);
            IndexCount = indices.Length;
        }

        public int IndexCount { get; }

        /// <summary>
        /// The size of its vertex buffer, in bytes.
        /// </summary>
        public long VertexBytes { get; }

        /// <summary>
        /// The model it was made of.
        /// </summary>
        public ObjectModels.Model? Of { get; init; }

        public void Bind() => _gl.BindVertexArray(_vao);

        public void Dispose()
        {
            _gl.DeleteVertexArray(_vao);
            _gl.DeleteBuffer(_vertices);
            _gl.DeleteBuffer(_indices);
        }
    }
}
