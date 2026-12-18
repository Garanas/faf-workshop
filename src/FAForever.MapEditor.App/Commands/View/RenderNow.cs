using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Workspaces;
using MediatR;

namespace FAForever.MapEditor.App.Commands;

/// <summary>
/// Renders the 3D view as it is now (user story M-12) into a file, as large as <paramref name="Size"/> pixels on
/// the long side and in the shape of the 3D view: the largest size as a PNG (sRGB, 300 dpi) and a WebP for every size
/// from 1024 up to 8192 (or the largest, when smaller) beside it (<c>name-4096.png</c>, <c>name-4096.webp</c>,
/// <c>name-2048.webp</c>). A person is asked for the long side (the last one used in the session, 4096 at first) and
/// then for the file in a save dialog, named after the map and the time.
/// Everything is drawn, over the map's sky. The progress shows over the 3D view and can be cancelled.
/// </summary>
/// <param name="Size">The long side in pixels, 1 to 16384.</param>
/// <param name="Path">The file; a <c>.png</c> or <c>.webp</c> extension is dropped. Automation must name it.</param>
/// <returns>The files made; null when the save dialog was cancelled.</returns>
[EditorCommand("view.renderNow", "Render the 3D view...", Gesture = "Ctrl+F12", Story = "M-12", Needs = Needs.Map | Needs.Idle)]
public sealed record RenderNow(int? Size = null, string? Path = null) : IRequest<RenderedMap?>;

public sealed class RenderNowHandler(MainViewModel model, IEditorDialogs dialogs) : IRequestHandler<RenderNow, RenderedMap?>
{
    public async Task<RenderedMap?> Handle(RenderNow request, CancellationToken cancellationToken)
    {
        int size = request.Size ?? model.LastRenderNowSize;
        string? path = request.Path;
        if (path is null)
        {
            if (request.Size is null && dialogs is not DialogGuard { Quiet: true })
            {
                if (await AskSizeAsync(size) is not int chosen)
                {
                    return null;
                }
                size = chosen;
            }
            string suggested = $"{FileNames.Clean(model.ShownDocument!.Scenario.Name)} {DateTime.Now:yyyy-MM-dd HH-mm}";
            path = await dialogs.PickSaveFileAsync($"Render the 3D view, {size} pixels on the long side", suggested, [".png"], model.LastRenderNowFolder);
            if (path is null)
            {
                return null;
            }
        }
        string stem = RenderSizes.StemOf(System.IO.Path.GetFullPath(path));
        (float x, float z, float distance, float yaw, float pitch) = model.Camera.Now;
        RenderRequest render = new RenderRequest(x, z, distance, yaw, pitch, 60, Math.Clamp(model.Camera.Aspect, 0.1f, 10f), size);
        model.LastRenderNowSize = size;
        model.LastRenderNowFolder = System.IO.Path.GetDirectoryName(stem);
        RenderResult result = await model.RenderMapAsync(render, stem);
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
    /// Asks for the long side before the save dialog, starting at the size used last (kept for the session in
    /// <see cref="MainViewModel.LastRenderNowSize"/>), until the answer is a whole number the renderer takes.
    /// </summary>
    /// <returns>The size; null when the person cancels.</returns>
    private async Task<int?> AskSizeAsync(int last)
    {
        string text = last.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string error = "";
        while (true)
        {
            if (await dialogs.AskTextAsync(
                    "Render the 3D view",
                    error + $"The picture has the shape of the 3D view. Its long side is 2048, 4096, 8192 or 16384 pixels (any size from 1 to {RenderRequest.MaxLongSide}); "
                        + "the largest size is a PNG for printing, and a WebP beside it for every size from 1024 up to 8192 (or the largest, when smaller).",
                    "Long side in pixels",
                    text,
                    ["Choose the file"]) is not (_, string answered))
            {
                return null;
            }
            text = answered;
            if (int.TryParse(answered.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int size)
                && size is >= 1 and <= RenderRequest.MaxLongSide)
            {
                return size;
            }
            error = $"The long side is a whole number from 1 to {RenderRequest.MaxLongSide}. ";
        }
    }
}
