using System.Numerics;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.Project.Workspaces;
using Silk.NET.OpenGL;

namespace FAForever.MapEditor.App.Rendering.Gpu;

/// <summary>
/// The model probe: one model drawn alone with the model program, so a check can compare the 3D view's shading
/// with <see cref="MeshPreview"/>'s.
/// </summary>
internal sealed unsafe partial class ObjectRenderer
{
    /// <summary>
    /// How many times a probe's picture has more pixels along a side than it is asked for, averaged down as
    /// <see cref="MeshPreviewOptions.Samples"/> is.
    /// </summary>
    private const int ProbeSamples = 2;

    /// <summary>
    /// How far the eye of a probe is from the model, in ogrids: far enough that every ray runs along the camera's
    /// direction to a fraction of a percent, which is how <see cref="MeshPreview"/>'s orthographic camera looks at
    /// a model.
    /// </summary>
    private const float ProbeEyeDistance = 1e5f;

    /// <summary>
    /// Draws one level of a blueprint's model into a picture with the model program: in
    /// <see cref="MeshPreview.ViewOf"/>'s orthographic camera, with <see cref="MeshPreview.DefaultLight"/>, the
    /// gradient environment cube and the team colour in army slot 1, no overlays, on a transparent background.
    /// Call it once a frame until it answers: the model and its textures are read on the pool. It draws only when
    /// everything is on the card, into framebuffers of its own, and leaves the state of the card as it found it
    /// (but for the bound program, vertex array and sampler units, which the next draw sets again).
    /// </summary>
    public ModelProbeOutcome Probe(ModelProbeRequest request, AssetCatalog catalog)
    {
        using Performance.Span measure = Performance.Measure("3d.probe");
        _gl.ActiveTexture(TextureUnit.Texture1);
        _textures.Upload();
        ObjectModels.Model? model = _models.Get(request.Blueprint, catalog, out bool absent);
        if (model is null)
        {
            return absent ? new ModelProbeOutcome(null, $"The workspace has no model for {request.Blueprint}") : ModelProbeOutcome.Waiting;
        }
        int level = Math.Clamp(request.Lod, 0, model.Lods.Length - 1);
        ObjectModels.Lod lod = model.Lods[level];
        uint albedo = lod.AlphaTest is float cut ? _textures.GetCutOut(lod.Albedo, _white, cut) : _textures.Get(lod.Albedo, _white);
        uint normals = _textures.Get(lod.Normals, _flatNormal);
        uint specular = _textures.Get(lod.Specular, _blackSpecular);
        bool ready = (lod.Albedo is null || albedo != _white)
            && (lod.Normals is null || normals != _flatNormal)
            && (lod.Specular is null || specular != _blackSpecular);
        if (!ready)
        {
            return ModelProbeOutcome.Waiting;
        }

        (PreviewView? view, (float, float) depths) = Frame(lod, request);
        if (view is null)
        {
            return new ModelProbeOutcome(null, "The level has no triangles to draw");
        }
        RgbaImage image = DrawProbe(lod, MeshOf(model, level), view, depths, request, albedo, normals, specular);
        return new ModelProbeOutcome(new ModelProbeResult(image, level, model.Lods.Length, lod.Shader, lod.AlphaTest, lod.Files,
            lod.Vertices.Length / ObjectModels.VertexFloats, lod.Indices.Length / 3), null);
    }

    private static (PreviewView? View, (float Min, float Max) Depths) Frame(ObjectModels.Lod lod, ModelProbeRequest request)
    {
        float[] vertices = lod.Vertices;
        Vector3 PositionOf(ushort index) => new Vector3(
            vertices[index * ObjectModels.VertexFloats],
            vertices[index * ObjectModels.VertexFloats + 1],
            vertices[index * ObjectModels.VertexFloats + 2]);
        PreviewView? view = MeshPreview.ViewOf(lod.Indices.Select(PositionOf), request.Yaw, request.Pitch);
        if (view is null)
        {
            return (null, default);
        }
        float near = float.MaxValue;
        float far = float.MinValue;
        foreach (ushort index in lod.Indices)
        {
            float depth = Vector3.Dot(PositionOf(index), view.ToCamera);
            near = MathF.Min(near, depth);
            far = MathF.Max(far, depth);
        }
        return (view, (near, far));
    }

    private RgbaImage DrawProbe(ObjectModels.Lod lod, GpuMesh mesh, PreviewView view, (float, float) depths,
        ModelProbeRequest request, uint albedo, uint normals, uint specular)
    {
        int size = request.Size * ProbeSamples;
        (uint superFrame, uint superColour, uint superDepth) = MakeTarget(size, size, depth: true);
        (uint resolveFrame, uint resolveColour, _) = MakeTarget(request.Size, request.Size, depth: false);
        bool depthTest = _gl.IsEnabled(EnableCap.DepthTest);
        bool cull = _gl.IsEnabled(EnableCap.CullFace);
        bool blend = _gl.IsEnabled(EnableCap.Blend);
        bool scissor = _gl.IsEnabled(EnableCap.ScissorTest);
        Span<int> viewport = stackalloc int[4];
        _gl.GetInteger(GetPName.Viewport, viewport);
        _gl.GetInteger(GetPName.DrawFramebufferBinding, out int boundFrame);
        uint instances = _gl.GenBuffer();
        try
        {
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, superFrame);
            _gl.Viewport(0, 0, (uint)size, (uint)size);
            _gl.Disable(EnableCap.ScissorTest);
            _gl.Disable(EnableCap.CullFace);
            _gl.Disable(EnableCap.Blend);
            _gl.Enable(EnableCap.DepthTest);
            _gl.DepthFunc(DepthFunction.Less);
            _gl.DepthMask(true);
            _gl.ColorMask(true, true, true, true);
            _gl.ClearColor(0, 0, 0, 0);
            _gl.ClearDepth(1);
            _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

            _model.Use();
            _model.Set("uViewProjection", ModelProbeCamera.ViewProjection(view, depths));
            PreviewLight light = MeshPreview.DefaultLight;
            _model.Set("uSunDirection", view.Sun.X, view.Sun.Y, view.Sun.Z);
            _model.Set("uSunColor", light.SunDiffuse.X, light.SunDiffuse.Y, light.SunDiffuse.Z);
            _model.Set("uSunAmbience", light.SunAmbient.X, light.SunAmbient.Y, light.SunAmbient.Z);
            _model.Set("uShadowFill", light.ShadowFill.X, light.ShadowFill.Y, light.ShadowFill.Z);
            _model.Set("uLightMultiplier", light.Multiplier);
            // the props' highlight takes the map's specular colour here; MeshPreview's constant stands in for it
            _model.Set("uSpecularColor", light.PhongCoefficient.X, light.PhongCoefficient.Y, light.PhongCoefficient.Z, 1);
            Vector3 eye = view.ToCamera * ProbeEyeDistance;
            _model.Set("uEye", eye.X, eye.Y, eye.Z);
            _model.Set("uHighlight", 0, 0, 0);
            _model.Set("uGhostAlpha", 1f);
            _model.Set("uColor", 1, 1, 1);
            _model.Set("uAlphaTest", lod.AlphaTest ?? -1);
            // MeshPreview does not lean a crown's normals up, as the 3D view does for readability
            _model.Set("uFoliage", 0f);
            // MeshPreview reads its environment sharp, the game blurred (the 3D view)
            _model.Set("uEnvironmentBlur", 0f);
            _model.Set("uShader", (int)lod.Shader);
            float[] colours = new float[(CivilianArmy + 1) * 3];
            for (int army = 0; army <= CivilianArmy; army++)
            {
                colours[army * 3] = request.TeamColour.X;
                colours[army * 3 + 1] = request.TeamColour.Y;
                colours[army * 3 + 2] = request.TeamColour.Z;
            }
            _model.SetArray3("uArmyColours", colours);
            _model.Set("uAlbedo", 1);
            _model.Set("uNormals", 2);
            _model.Set("uSpecular", 3);
            _model.Set("uEnvironment", 4);
            foreach (uint unit in (ReadOnlySpan<uint>)[1, 2, 3])
            {
                _gl.BindSampler(unit, _sampler);
            }
            _gl.BindSampler(4, _cubeSampler);
            _gl.ActiveTexture(TextureUnit.Texture1);
            _gl.BindTexture(TextureTarget.Texture2D, albedo);
            _gl.ActiveTexture(TextureUnit.Texture2);
            _gl.BindTexture(TextureTarget.Texture2D, normals);
            _gl.ActiveTexture(TextureUnit.Texture3);
            _gl.BindTexture(TextureTarget.Texture2D, specular);
            _gl.ActiveTexture(TextureUnit.Texture4);
            _gl.BindTexture(TextureTarget.TextureCubeMap, _gradientCube);
            _gl.ActiveTexture(TextureUnit.Texture1);

            // one instance: the identity placement, army 1
            float[] placement = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1, 0, 0, 0, 1];
            mesh.Bind();
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, instances);
            _gl.BufferData<float>(BufferTargetARB.ArrayBuffer, placement, BufferUsageARB.StaticDraw);
            for (uint attribute = 3; attribute <= 6; attribute++)
            {
                _gl.EnableVertexAttribArray(attribute);
                _gl.VertexAttribPointer(attribute, 4, VertexAttribPointerType.Float, false, ModelStride, (void*)((attribute - 3) * 4 * sizeof(float)));
                _gl.VertexAttribDivisor(attribute, 1);
            }
            _gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)mesh.IndexCount, DrawElementsType.UnsignedShort, null, 1);
            _gl.BindVertexArray(0);
            UnbindSamplers();

            // the card averages 2 by 2 samples as it scales down, as MeshPreview averages its samples
            _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, superFrame);
            _gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, resolveFrame);
            _gl.BlitFramebuffer(0, 0, size, size, 0, 0, request.Size, request.Size, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Linear);
            _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, resolveFrame);
            return Read(request.Size);
        }
        finally
        {
            _gl.DeleteBuffer(instances);
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)boundFrame);
            _gl.Viewport(viewport[0], viewport[1], (uint)viewport[2], (uint)viewport[3]);
            SetCap(EnableCap.DepthTest, depthTest);
            SetCap(EnableCap.CullFace, cull);
            SetCap(EnableCap.Blend, blend);
            SetCap(EnableCap.ScissorTest, scissor);
            _gl.DeleteFramebuffer(superFrame);
            _gl.DeleteFramebuffer(resolveFrame);
            _gl.DeleteRenderbuffer(superColour);
            _gl.DeleteRenderbuffer(superDepth);
            _gl.DeleteRenderbuffer(resolveColour);
        }
    }

    private void SetCap(EnableCap capability, bool on)
    {
        if (on)
        {
            _gl.Enable(capability);
        }
        else
        {
            _gl.Disable(capability);
        }
    }

    private (uint Frame, uint Colour, uint Depth) MakeTarget(int width, int height, bool depth)
    {
        uint frame = _gl.GenFramebuffer();
        uint colour = _gl.GenRenderbuffer();
        uint depthBuffer = depth ? _gl.GenRenderbuffer() : 0;
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, colour);
        _gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Rgba8, (uint)width, (uint)height);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, frame);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, colour);
        if (depth)
        {
            _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depthBuffer);
            _gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)width, (uint)height);
            _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, depthBuffer);
        }
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
        if (_gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
        {
            throw new InvalidOperationException($"The card refused a framebuffer of {width} by {height} pixels");
        }
        return (frame, colour, depthBuffer);
    }

    /// <summary>
    /// Reads the bound read framebuffer's pixels top row first, the colours straight: what the geometry left
    /// uncovered is alpha 0, and a pixel the averaging left part covered has its colour divided by the alpha.
    /// </summary>
    private RgbaImage Read(int size)
    {
        byte[] read = new byte[size * size * 4];
        _gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
        fixed (byte* data = read)
        {
            _gl.ReadPixels(0, 0, (uint)size, (uint)size, PixelFormat.Rgba, PixelType.UnsignedByte, data);
        }
        byte[] pixels = new byte[read.Length];
        for (int row = 0; row < size; row++)
        {
            for (int column = 0; column < size; column++)
            {
                int from = ((size - 1 - row) * size + column) * 4;
                int to = (row * size + column) * 4;
                int alpha = read[from + 3];
                pixels[to + 3] = (byte)alpha;
                for (int channel = 0; channel < 3 && alpha > 0; channel++)
                {
                    pixels[to + channel] = alpha == 255 ? read[from + channel] : (byte)Math.Min(255, (read[from + channel] * 255 + alpha / 2) / alpha);
                }
            }
        }
        return new RgbaImage(size, size, pixels);
    }
}
