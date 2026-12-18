using System.Numerics;
using FAForever.FileFormats.Mesh;

namespace FAForever.MapEditor.App.Rendering;

/// <summary>
/// What a model probe draws: one blueprint's model, alone, as <see cref="MeshPreview"/> frames and lights it.
/// </summary>
/// <param name="Blueprint">A unit's id or a prop's blueprint path, as the map names it.</param>
/// <param name="TeamColour">The army's colour, red, green and blue from 0 to 1.</param>
/// <param name="Yaw">Degrees, as <see cref="MeshPreviewOptions.Yaw"/>.</param>
/// <param name="Pitch">Degrees, as <see cref="MeshPreviewOptions.Pitch"/>.</param>
/// <param name="Size">The width and height of the picture, in pixels.</param>
/// <param name="Lod">The level of detail to draw, 0 the first; a level the model lacks gives its last.</param>
internal sealed record ModelProbeRequest(string Blueprint, Vector3 TeamColour, float Yaw, float Pitch, int Size, int Lod);

/// <summary>
/// A finished probe: the picture and what was drawn, so another renderer can draw the same level.
/// </summary>
/// <param name="Image">Straight (not premultiplied) colours, transparent where the model is not.</param>
/// <param name="Lod">The level that was drawn.</param>
/// <param name="Lods">How many levels the model has.</param>
/// <param name="Shader">How the level is shaded.</param>
/// <param name="AlphaTest">The albedo's alpha a pixel must exceed; null for none.</param>
/// <param name="Files">The files of the level.</param>
/// <param name="Vertices">The level's vertices.</param>
/// <param name="Triangles">The level's triangles.</param>
internal sealed record ModelProbeResult(
    RgbaImage Image,
    int Lod,
    int Lods,
    PreviewShader Shader,
    float? AlphaTest,
    ObjectModels.LodFiles? Files,
    int Vertices,
    int Triangles);

/// <summary>
/// How far a probe is: not drawable yet (the model or a texture is being read), failed, or done.
/// </summary>
internal sealed record ModelProbeOutcome(ModelProbeResult? Result, string? Failure)
{
    /// <summary>
    /// The model or one of its textures is still being read: ask again with the next frame.
    /// </summary>
    public static ModelProbeOutcome Waiting { get; } = new ModelProbeOutcome(null, null);

    /// <summary>
    /// Whether the probe is neither done nor failed.
    /// </summary>
    public bool IsWaiting => Result is null && Failure is null;
}

/// <summary>
/// The camera of a probe: an orthographic projection that frames the model as <see cref="MeshPreview.ViewOf"/>
/// does, so the 3D view's model program draws the picture <see cref="MeshPreview.Render"/> draws.
/// </summary>
internal static class ModelProbeCamera
{
    /// <summary>
    /// The matrix (row vectors, as the rest of the 3D view) that puts a position into clip space for
    /// <paramref name="view"/>: x and y fill the picture less the margins, z holds the depth from the camera's
    /// nearest to farthest point of <paramref name="depths"/>' range.
    /// </summary>
    /// <param name="depths">The smallest and largest <see cref="PreviewView.ToCamera"/> dot product of the model's positions.</param>
    public static Matrix4x4 ViewProjection(PreviewView view, (float Min, float Max) depths)
    {
        float scale = view.Extent > 0 ? 2 * (1 - 2 * PreviewView.Margin) / view.Extent : 1;
        float middleDepth = (depths.Min + depths.Max) / 2;
        float depthScale = 0.9f / Math.Max((depths.Max - depths.Min) / 2, 1e-4f);
        return new Matrix4x4(
            view.Right.X * scale, view.Up.X * scale, -view.ToCamera.X * depthScale, 0,
            view.Right.Y * scale, view.Up.Y * scale, -view.ToCamera.Y * depthScale, 0,
            view.Right.Z * scale, view.Up.Z * scale, -view.ToCamera.Z * depthScale, 0,
            -view.MiddleX * scale, -view.MiddleY * scale, middleDepth * depthScale, 1);
    }
}
