using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.App.ViewModels;
using MediatR;

namespace FAForever.MapEditor.App.Commands;

/// <summary>
/// One file of a render, as <see cref="RenderMap"/> answers it.
/// </summary>
public sealed record RenderedFile(string Path, int Width, int Height, string Format, long Bytes);

/// <summary>
/// What <see cref="RenderMap"/> answers.
/// </summary>
public sealed record RenderedMap(
    IReadOnlyList<RenderedFile> Files,
    double Seconds,
    int Tiles,
    int TileSize,
    bool Settled,
    double SettleSeconds,
    long PeakMemoryMegabytes);

/// <summary>
/// Draws the map as the 3D view does, from a camera of the request's, up to 16384 pixels on the long side,
/// without the editor's own drawing (user story M-12). Writes the largest size as a PNG (sRGB, 300 dpi) and every size
/// from 1024 up to the largest or 8192, whichever is smaller (each halving), as a WebP, beside <paramref name="Path"/>:
/// <c>view-16384.png</c>, <c>view-8192.webp</c>, ...; with 4096 the largest has a WebP too (<c>view-4096.png</c>,
/// <c>view-4096.webp</c>). The 3D tab shows while it runs (the answer comes at the end; <c>state.render</c>
/// says how far it is, and <c>view.cancelRender</c> stops it).
/// </summary>
/// <param name="X">The place of the ground the camera looks at, in ogrids; the 3D camera's when left out.</param>
/// <param name="Z">See <paramref name="X"/>.</param>
/// <param name="Distance">From the pivot to the eye, in ogrids; the 3D camera's when left out.</param>
/// <param name="Yaw">The turn in degrees; the 3D camera's when left out.</param>
/// <param name="Pitch">The tilt in degrees, 10 to 90; the 3D camera's when left out.</param>
/// <param name="FieldOfView">The vertical field of view in degrees; 60 when left out.</param>
/// <param name="Aspect">The width divided by the height; else <paramref name="Frame"/>'s, else the 3D view's.</param>
/// <param name="Frame">A frame: <c>3:2</c>, <c>4:3</c>, <c>16:9</c>, <c>2:1</c>, <c>1:1</c> or <c>A</c> (the square root
/// of 2); landscape unless <paramref name="Portrait"/>.</param>
/// <param name="Portrait">Whether the frame stands.</param>
/// <param name="Size">The long side in pixels, 1 to 16384.</param>
/// <param name="Path">The files' path; a <c>.png</c> or <c>.webp</c> extension is dropped.</param>
/// <param name="Include">What is drawn besides the terrain, separated by commas: <c>water</c>, <c>decals</c>,
/// <c>mapWideDecals</c>, <c>props</c>, <c>units</c>, <c>sky</c>, or <c>all</c> or <c>none</c>; all when left out.</param>
/// <param name="Background"><c>sky</c> (the map's) or <c>transparent</c>.</param>
/// <param name="Tile">The side of a tile in pixels, 64 and up; 2048 when left out. The card's limits make it smaller.</param>
/// <param name="Supersample">1 or 2 (the default): how many times larger than its pixels a tile is drawn.</param>
[EditorCommand("view.render", "Render the map", Story = "M-12", Needs = Needs.Map)]
public sealed record RenderMap(
    int Size,
    string Path,
    float? X = null,
    float? Z = null,
    float? Distance = null,
    float? Yaw = null,
    float? Pitch = null,
    float? FieldOfView = null,
    float? Aspect = null,
    string? Frame = null,
    bool Portrait = false,
    string? Include = null,
    string? Background = null,
    int? Tile = null,
    int? Supersample = null) : IRequest<RenderedMap>;

public sealed class RenderMapHandler(MainViewModel model) : IRequestHandler<RenderMap, RenderedMap>
{
    public async Task<RenderedMap> Handle(RenderMap request, CancellationToken cancellationToken)
    {
        (float x, float z, float distance, float yaw, float pitch) = model.Camera.Now;
        float aspect = request.Aspect ?? (request.Frame is null ? 1.5f : FrameAspect(request.Frame, request.Portrait));
        RenderRequest render = new RenderRequest(
            request.X ?? x,
            request.Z ?? z,
            request.Distance ?? distance,
            request.Yaw ?? yaw,
            request.Pitch ?? pitch,
            request.FieldOfView ?? 60,
            aspect,
            request.Size,
            Layers(request.Include),
            BackgroundOf(request.Background),
            request.Tile ?? RenderRequest.DefaultTileSize,
            request.Supersample ?? 2);
        RenderResult result = await model.RenderMapAsync(render, RenderSizes.StemOf(System.IO.Path.GetFullPath(request.Path)));
        return new RenderedMap(
            [.. result.Files.Select(file => new RenderedFile(file.Path, file.Width, file.Height, file.Format, file.Bytes))],
            Math.Round(result.Elapsed.TotalSeconds, 2),
            result.Tiles,
            result.TileSize,
            result.Settled,
            Math.Round(result.SettleTime.TotalSeconds, 2),
            result.PeakMemoryBytes >> 20);
    }

    /// <summary>
    /// The width divided by the height of a frame name (<c>3:2</c>, <c>A</c>, ...), turned when <paramref name="portrait"/>.
    /// </summary>
    internal static float FrameAspect(string frame, bool portrait)
    {
        float landscape = frame.Trim().ToUpperInvariant() switch
        {
            "3:2" => 3f / 2,
            "4:3" => 4f / 3,
            "16:9" => 16f / 9,
            "2:1" => 2,
            "1:1" => 1,
            "A" => MathF.Sqrt(2),
            _ => throw new ArgumentException($"Unknown frame '{frame}': 3:2, 4:3, 16:9, 2:1, 1:1 or A"),
        };
        return portrait ? 1 / landscape : landscape;
    }

    internal static RenderLayers Layers(string? include)
    {
        if (string.IsNullOrWhiteSpace(include))
        {
            return RenderLayers.All;
        }
        RenderLayers layers = RenderLayers.None;
        foreach (string name in include.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            layers |= name.ToLowerInvariant() switch
            {
                "all" => RenderLayers.All,
                "none" => RenderLayers.None,
                "water" => RenderLayers.Water,
                "decals" => RenderLayers.Decals,
                "mapwidedecals" or "mapwide" => RenderLayers.MapWideDecals,
                "props" => RenderLayers.Props,
                "units" or "unitsandwrecks" => RenderLayers.UnitsAndWrecks,
                "sky" => RenderLayers.Sky,
                _ => throw new ArgumentException($"Unknown layer '{name}': water, decals, mapWideDecals, props, units, sky"),
            };
        }
        return layers;
    }

    private static RenderBackground BackgroundOf(string? background) =>
        background?.ToLowerInvariant() switch
        {
            null or "" or "sky" => RenderBackground.MapSky,
            "transparent" => RenderBackground.Transparent,
            _ => throw new ArgumentException($"Unknown background '{background}': sky or transparent"),
        };
}

/// <summary>
/// Stops the render that runs and removes its files (user story M-12).
/// </summary>
/// <returns>Whether a render was running.</returns>
[EditorCommand("view.cancelRender", "Cancel the render", Story = "M-12")]
public sealed record CancelRender : IRequest<bool>;

public sealed class CancelRenderHandler(MainViewModel model) : IRequestHandler<CancelRender, bool>
{
    public Task<bool> Handle(CancelRender request, CancellationToken cancellationToken) => Task.FromResult(model.CancelRender());
}
