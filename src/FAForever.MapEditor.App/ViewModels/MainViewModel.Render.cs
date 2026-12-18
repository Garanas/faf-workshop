using FAForever.MapEditor.App.Rendering.Snapshots;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace FAForever.MapEditor.App.ViewModels;

/// <summary>
/// Renders of the map up to 16384 pixels (user story M-12): the 3D view's renderer draws them on its graphics
/// context (<see cref="IMapRenderer"/>), the core asks for one, shows the 3D tab while it runs and keeps how
/// far it is.
/// </summary>
public sealed partial class MainViewModel
{
    private CancellationTokenSource? _renderCancel;

    /// <summary>
    /// What draws renders: the 3D view gives itself here once it has its context; null before.
    /// </summary>
    public IMapRenderer? MapRenderer { get; set; }

    /// <summary>
    /// Whether a render is running.
    /// </summary>
    public bool IsRendering => _renderCancel is not null;

    /// <summary>
    /// How far the running render is; the last one's end while none runs, null before the first.
    /// </summary>
    public RenderProgress? RenderProgress { get; private set; }

    /// <summary>
    /// The long side Ctrl+F12 renders the 3D view at: the last size it was given, 4096 at first.
    /// </summary>
    public int LastRenderNowSize { get; set; } = 4096;

    /// <summary>
    /// The folder the last render of the 3D view went into; the save dialog starts there.
    /// </summary>
    public string? LastRenderNowFolder { get; set; }

    /// <summary>
    /// What the progress over the 3D view says: the snapshot and the phase, <c>Snapshot 2 of 3: Harbour</c>,
    /// <c>Tile 5 of 48</c>.
    /// </summary>
    public string RenderProgressText => string.Join(" · ", new[] { RenderJob, RenderProgress switch
    {
        null => null,
        { Phase: "settling" } => "Loading textures and models",
        { Phase: "drawing" } => $"Tile {Math.Min(RenderProgress.Tile + 1, Math.Max(1, RenderProgress.Tiles))} of {RenderProgress.Tiles}",
        { Phase: "encoding" } => "Writing the files",
        _ => null,
    } }.Where(text => text is not null));

    /// <summary>
    /// How far the running render is as a share of its tiles, 0 to 1; 0 while it settles or writes.
    /// </summary>
    public double RenderFraction => RenderProgress is { Tiles: > 0 } progress ? Math.Clamp((double)progress.Tile / progress.Tiles, 0, 1) : 0;

    /// <summary>
    /// Whether the progress shows over the 3D view: while a render runs and between the snapshots of a page.
    /// </summary>
    public bool ShowsRenderProgress => IsRendering || _generationCancel is not null;

    /// <summary>
    /// Stops the running render, or the page being generated; the progress's Cancel button.
    /// </summary>
    [RelayCommand]
    private void CancelRunningRender() => CancelRender();

    private void RenderChanged()
    {
        OnPropertyChanged(nameof(IsRendering));
        OnPropertyChanged(nameof(ShowsRenderProgress));
        OnPropertyChanged(nameof(RenderProgress));
        OnPropertyChanged(nameof(RenderProgressText));
        OnPropertyChanged(nameof(RenderFraction));
    }

    /// <summary>
    /// What the last render made; null before the first and after one that failed.
    /// </summary>
    public RenderResult? LastRender { get; private set; }

    /// <summary>
    /// Draws a picture of the map (<see cref="RenderRequest"/>) and writes its files beside
    /// <paramref name="stem"/>. The 3D tab is shown while it runs, then the tab that showed is shown again.
    /// </summary>
    /// <exception cref="InvalidOperationException">No map is open, a render is running, or the 3D view cannot draw.</exception>
    public async Task<RenderResult> RenderMapAsync(RenderRequest request, string stem)
    {
        RequireMap();
        if (_renderCancel is not null)
        {
            throw new InvalidOperationException("A render is already running");
        }
        if (request.Problem() is string problem)
        {
            throw new ArgumentException(problem);
        }
        ILogger log = Logger("Rendering");
        MapViewTab before = View;
        RenderResult? result = null;
        using CancellationTokenSource cancel = new CancellationTokenSource();
        _renderCancel = cancel;
        RenderProgress = new RenderProgress("settling", 0, 0);
        RenderChanged();
        try
        {
            if (!Shows3DView)
            {
                View = MapViewTab.ThreeD;
            }
            await WaitForRendererAsync(cancel.Token);
            Progress<RenderProgress> progress = new Progress<RenderProgress>(step =>
            {
                RenderProgress = step;
                RenderChanged();
                Status = step.Phase == "drawing"
                    ? $"Rendering: tile {step.Tile} of {step.Tiles}"
                    : $"Rendering: {step.Phase}";
            });
            await BusyAsync("render", "Rendering...", async () =>
            {
                result = await MapRenderer!.RenderMapAsync(request, stem, progress, cancel.Token);
            });
            LastRender = result;
            Status = $"Rendered {request.Width} by {request.Height} pixels in {result!.Elapsed.TotalSeconds:0.0} s: {result.Files.Count} files";
            log.LogInformation("Rendered {Width} by {Height} pixels in {Seconds:0.0} s ({Tiles} tiles, {Files} files, peak {Memory} MB)",
                request.Width, request.Height, result.Elapsed.TotalSeconds, result.Tiles, result.Files.Count, result.PeakMemoryBytes >> 20);
            return result;
        }
        catch (OperationCanceledException)
        {
            Status = "Render cancelled";
            log.LogInformation("The render was cancelled");
            throw;
        }
        finally
        {
            RenderProgress = RenderProgress is { Phase: "encoding" } or null ? RenderProgress : RenderProgress with { Phase = "ended" };
            _renderCancel = null;
            RenderChanged();
            if (View != before)
            {
                View = before;
            }
        }
    }

    /// <summary>
    /// Stops the running render; its files are removed.
    /// </summary>
    /// <returns>Whether one was running.</returns>
    public bool CancelRender()
    {
        // a page that renders several snapshots stops as a whole, also between two of them
        _generationCancel?.Cancel();
        if (_renderCancel is not { } cancel)
        {
            return _generationCancel is not null;
        }
        cancel.Cancel();
        return true;
    }

    private async Task WaitForRendererAsync(CancellationToken cancel)
    {
        for (int waited = 0; MapRenderer is not { IsReady: true }; waited += 50)
        {
            if (waited > 5000)
            {
                throw new InvalidOperationException(MapRenderer is null
                    ? "The 3D view has no graphics context: it cannot render"
                    : "The 3D view did not start drawing: it must show (the 3D tab) and run on a graphics card");
            }
            await Task.Delay(50, cancel);
        }
    }
}
