using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Workspaces;
using MediatR;

namespace FAForever.MapEditor.App.Commands;

/// <summary>
/// Renders the 3D view as it is now (user story M-12) into a file, as large as <paramref name="Size"/> pixels on
/// the long side and in the shape of the 3D view: the largest size as a PNG (sRGB, 300 dpi) and every size
/// from 1024 to the largest or 8192 as a WebP beside it (<c>name-4096.png</c>, <c>name-4096.webp</c>, <c>name-2048.webp</c>). A person is asked for the
/// file in a save dialog, named after the map and the time; the size is the last one used, 4096 at first.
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
            string suggested = $"{FileNames.Clean(model.ShownDocument!.Scenario.Name)} {DateTime.Now:yyyy-MM-dd HH-mm}";
            path = await dialogs.PickSaveFileAsync($"Render the 3D view, {size} pixels wide", suggested, [".png"], model.LastRenderNowFolder);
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
}
