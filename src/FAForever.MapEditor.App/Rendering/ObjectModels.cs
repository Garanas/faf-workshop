using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.Project.Workspaces;

namespace FAForever.MapEditor.App.Rendering;

/// <summary>
/// The models of the blueprints the map places (props and units), read from the workspace's
/// converted assets: its levels of detail (<c>&lt;name&gt;_lod0.glb</c>, <c>_lod1.glb</c>, ...) with the
/// distances they show up to, scaled by the blueprint's <c>uniformScale</c>, each with its albedo and
/// the alpha its shader cuts out below. A model is read on a
/// thread of the pool the first time it is asked for; until then, and for a blueprint the
/// workspace does not have, there is none. Asking never touches the disk.
/// </summary>
/// <param name="loaded">Called (on a thread of the pool) when a model has been read: draw again.</param>
internal sealed class ObjectModels(Action loaded)
{
    /// <summary>
    /// A model ready to go on the graphics card.
    /// </summary>
    /// <param name="Lods">Its levels of detail, the most detailed first: at least one.</param>
    /// <param name="Bounds">The box around the first level.</param>
    public sealed record Model(string Key, ImmutableArray<Lod> Lods, ObjectBounds Bounds)
    {
        /// <summary>
        /// Whether the game draws the blueprint as an effect (steam over lava, blowing sand, mist):
        /// its mesh is the game's marker (<c>/env/common/props/marker01_lod0.scm</c>), which the game
        /// does not show. The 3D view draws a small diamond in its place.
        /// </summary>
        public bool IsEffect { get; init; }

        /// <summary>
        /// Whether the model is foliage: a level of it cuts leaves out (a normal-mapped level with an alpha
        /// reference, or the game's clutter). Its levels, the far ones lit by their vertices' normals too, are
        /// lit as a crown (<c>uFoliage</c>); a rock whose shader has an alpha reference is not.
        /// </summary>
        public bool IsFoliage { get; } = Lods.Any(lod => lod.AlphaTest is float cut && (lod.Shader == PreviewShader.NormalMapped || cut < 0.05f));

        private readonly float[] _cutoffs = [.. Lods.Select(lod => lod.Cutoff)];

        /// <summary>
        /// The level that shows at a depth in the view, as the engine chooses it
        /// (<see cref="ObjectLods.LevelAt"/>).
        /// </summary>
        public int LodAt(float depth) => ObjectLods.LevelAt(_cutoffs, depth);
    }

    /// <summary>
    /// A level of detail of a model.
    /// </summary>
    /// <param name="Cutoff">Up to what depth in the view it shows, in ogrids; 0 or less: at every depth.</param>
    /// <param name="Vertices"><see cref="VertexFloats"/> a vertex: position (in ogrids), normal, tangent, binormal,
    /// the first and the second texture coordinates.</param>
    /// <param name="Indices">Three a triangle.</param>
    /// <param name="Albedo">Its albedo texture; null for none.</param>
    /// <param name="Normals">Its normal map (the game's x in green, y in alpha); null for none.</param>
    /// <param name="Specular">Its specular map (the game's <c>_specteam</c>: specular in red, green and blue, the
    /// team colour's mask in alpha); null for none.</param>
    /// <param name="AlphaTest">The albedo's alpha below which a pixel is cut out; null for none.</param>
    /// <param name="Shader">How the game shades it, which says how its albedo reads.</param>
    public sealed record Lod(
        float Cutoff,
        float[] Vertices,
        ushort[] Indices,
        TextureSource? Albedo,
        TextureSource? Normals,
        TextureSource? Specular,
        float? AlphaTest,
        PreviewShader Shader)
    {
        /// <summary>
        /// The files the level was read from, for checks that draw it another way (<see cref="ModelProbeRequest"/>).
        /// </summary>
        public LodFiles? Files { get; init; }
    }

    /// <summary>
    /// The files of a level of detail, as on disk (their case kept; a texture the workspace lacks is null).
    /// </summary>
    /// <param name="ShaderName">The blueprint's shader name for the level, as the converted blueprint holds it.</param>
    public sealed record LodFiles(string Mesh, string? Albedo, string? Normals, string? Specular, string? ShaderName);

    /// <summary>
    /// The floats of a vertex of <see cref="Lod.Vertices"/>: position (3), normal (3), tangent (3),
    /// binormal (3), <c>Uv0</c> (2), <c>Uv1</c> (2).
    /// </summary>
    public const int VertexFloats = 16;

    private sealed class Entry
    {
        public volatile Model? Model;
        public volatile bool Missing;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new ConcurrentDictionary<string, Entry>(StringComparer.Ordinal);
    private AssetCatalog? _catalog;
    private int _loading;

    /// <summary>
    /// The models read.
    /// </summary>
    public int Loaded => _entries.Values.Count(entry => entry.Model is not null);

    /// <summary>
    /// The blueprints the workspace has no model for (or whose model could not be read).
    /// </summary>
    public int Missing => _entries.Values.Count(entry => entry.Missing);

    /// <summary>
    /// The models being read now.
    /// </summary>
    public int Loading => _loading;

    /// <summary>
    /// The last model that could not be read, with why.
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// The model of a blueprint (a prop's path or a unit's id) in <paramref name="catalog"/>; null
    /// while it is being read, and for one the workspace does not have (<paramref name="missing"/>).
    /// Another catalog (the assets read again) reads the models again.
    /// </summary>
    public Model? Get(string blueprint, AssetCatalog catalog, out bool missing)
    {
        if (!ReferenceEquals(catalog, _catalog))
        {
            if (catalog.ReloadedFrom is not null && ReferenceEquals(catalog.ReloadedFrom, _catalog))
            {
                // one asset read again (F-8): only its model is read again
                foreach (string reloaded in catalog.ReloadedKeys)
                {
                    _entries.TryRemove(reloaded, out _);
                }
            }
            else
            {
                _entries.Clear();
            }
            _catalog = catalog;
        }
        string key = AssetCatalog.KeyOf(blueprint);
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            entry = new Entry();
            _entries[key] = entry;
            Interlocked.Increment(ref _loading);
            _ = Task.Run(() =>
            {
                try
                {
                    entry.Model = Read(key, catalog);
                    entry.Missing = entry.Model is null;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or GlbFormatException or FormatException or JsonException or InvalidOperationException)
                {
                    entry.Missing = true;
                    LastError = $"{key}: {exception.Message}";
                }
                finally
                {
                    Interlocked.Decrement(ref _loading);
                }
                loaded();
            });
        }
        missing = entry.Missing;
        return entry.Model;
    }

    /// <summary>
    /// The bounds of a blueprint's model, or <see cref="ObjectBounds.Box"/> while there is none.
    /// </summary>
    public ObjectBounds BoundsOf(string blueprint) =>
        _entries.TryGetValue(AssetCatalog.KeyOf(blueprint), out Entry? entry) && entry.Model is Model model ? model.Bounds : ObjectBounds.Box;

    private static Model? Read(string key, AssetCatalog catalog)
    {
        using Performance.Span measure = Performance.Measure("3d.read-model");
        if (catalog.Find(key) is not { Model: AssetModel first } entry || !File.Exists(first.Mesh))
        {
            return null;
        }
        using JsonDocument json = JsonDocument.Parse(File.ReadAllBytes(entry.File));
        JsonElement blueprint = json.RootElement;
        float scale = blueprint.TryGetProperty("uniformScale", out JsonElement uniform) && uniform.ValueKind == JsonValueKind.Number && uniform.GetSingle() > 0
            ? uniform.GetSingle()
            : 1;

        // the levels' paths are in the assets folder, where the catalog found the first one
        List<(float Cutoff, string Mesh, string? Albedo, string? Normals, string? Specular, string? Shader)> levels = [];
        if (blueprint.TryGetProperty("lods", out JsonElement lods) && lods.ValueKind == JsonValueKind.Array)
        {
            string? root = null;
            foreach (JsonElement lod in lods.EnumerateArray())
            {
                string? mesh = Text(lod, "mesh");
                if (mesh is null)
                {
                    continue;
                }
                root ??= RootOf(first.Mesh, mesh);
                if (root is null)
                {
                    break;
                }
                levels.Add((ObjectLods.CutoffOf(lod), InAssets(root, mesh),
                    Text(lod, "albedo") is string albedo ? InAssets(root, albedo) : null,
                    Text(lod, "normals") is string normals ? InAssets(root, normals) : null,
                    Text(lod, "specular") is string specular ? InAssets(root, specular) : null,
                    Text(lod, "shader")));
            }
        }
        if (levels.Count == 0)
        {
            levels.Add((ObjectLods.DefaultCutoff, first.Mesh, first.Albedo, first.Normals, first.Specular, first.Shader));
        }

        List<Lod> read = [];
        ObjectBounds bounds = default;
        bool effect = levels.All(level => EffectProps.IsEffectMesh(level.Mesh));
        foreach ((float cutoff, string meshFile, string? albedoFile, string? normalsFile, string? specularFile, string? shaderName) in levels)
        {
            if (!File.Exists(meshFile))
            {
                // a level that is not there: the one before it shows further
                continue;
            }
            Scm mesh = GlbReader.Read(File.ReadAllBytes(meshFile));
            if (mesh.Vertices.Count == 0 || mesh.Indices.Length == 0)
            {
                continue;
            }
            (float[] vertices, ObjectBounds box) = VerticesOf(mesh, scale);
            if (read.Count == 0)
            {
                bounds = box;
            }
            TextureSource? albedo = TextureOf(albedoFile);
            TextureSource? normals = TextureOf(normalsFile);
            TextureSource? specular = TextureOf(specularFile);
            (PreviewShader shader, float? alphaTest) = MeshPreview.ShaderOf(shaderName);
            read.Add(new Lod(cutoff, vertices, mesh.Indices, albedo, normals, specular, alphaTest, shader)
            {
                Files = new LodFiles(meshFile, albedo is null ? null : albedoFile, normals is null ? null : normalsFile,
                    specular is null ? null : specularFile, shaderName),
            });
        }
        if (read.Count == 0)
        {
            return null;
        }
        // an effect is picked by the diamond drawn in its place
        return new Model(key, [.. read], effect ? EffectProps.Bounds : bounds) { IsEffect = effect };
    }

    private static TextureSource? TextureOf(string? file) =>
        file is not null && File.Exists(file)
            ? new TextureSource(file.ToLowerInvariant(), File.GetLastWriteTimeUtc(file), () => GameTextures.Decode(File.ReadAllBytes(file)))
            : null;

    /// <summary>
    /// <see cref="VertexFloats"/> a vertex (position scaled to ogrids, normal, tangent, binormal, both texture
    /// coordinates), and the box around them. The tangent and binormal are the mesh's own, which the game does
    /// not keep orthogonal; a vertex without them leaves zero, which the shader reads as the vertex normal.
    /// </summary>
    internal static (float[] Vertices, ObjectBounds Bounds) VerticesOf(Scm mesh, float scale)
    {
        float[] vertices = new float[mesh.Vertices.Count * VertexFloats];
        Vector3 min = new Vector3(float.PositiveInfinity);
        Vector3 max = new Vector3(float.NegativeInfinity);
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            ScmVertex vertex = mesh.Vertices[i];
            Vector3 position = vertex.Position * scale;
            Vector3 normal = vertex.Normal.LengthSquared() > 0 ? Vector3.Normalize(vertex.Normal) : Vector3.UnitY;
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
            int at = i * VertexFloats;
            vertices[at] = position.X;
            vertices[at + 1] = position.Y;
            vertices[at + 2] = position.Z;
            vertices[at + 3] = normal.X;
            vertices[at + 4] = normal.Y;
            vertices[at + 5] = normal.Z;
            vertices[at + 6] = vertex.Tangent.X;
            vertices[at + 7] = vertex.Tangent.Y;
            vertices[at + 8] = vertex.Tangent.Z;
            vertices[at + 9] = vertex.Binormal.X;
            vertices[at + 10] = vertex.Binormal.Y;
            vertices[at + 11] = vertex.Binormal.Z;
            vertices[at + 12] = vertex.Uv0.X;
            vertices[at + 13] = vertex.Uv0.Y;
            vertices[at + 14] = vertex.Uv1.X;
            vertices[at + 15] = vertex.Uv1.Y;
        }
        return (vertices, new ObjectBounds(min, max));
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// The assets folder: the file of the first level without the path the blueprint names it by.
    /// </summary>
    private static string? RootOf(string file, string gamePath)
    {
        string relative = gamePath.TrimStart('/').Replace('\\', '/');
        string normalized = file.Replace('\\', '/');
        return normalized.EndsWith(relative, StringComparison.OrdinalIgnoreCase) ? file[..^relative.Length] : null;
    }

    private static string InAssets(string root, string gamePath) =>
        Path.Combine(root, gamePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
}
