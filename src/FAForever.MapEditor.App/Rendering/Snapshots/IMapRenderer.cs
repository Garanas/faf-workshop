namespace FAForever.MapEditor.App.Rendering.Snapshots;

/// <summary>
/// How far a render is.
/// </summary>
/// <param name="Phase"><c>settling</c> (every texture and model is read first), <c>drawing</c> (the tiles) or
/// <c>encoding</c> (the last files).</param>
/// <param name="Tile">The tiles finished.</param>
/// <param name="Tiles">The tiles the picture is cut into; 0 before it is known.</param>
public sealed record RenderProgress(string Phase, int Tile, int Tiles);

/// <summary>
/// What a render made.
/// </summary>
/// <param name="Files">Every file, the largest (the PNG) first.</param>
/// <param name="Elapsed">From the request to the last file.</param>
/// <param name="Tiles">How many tiles the picture was drawn in.</param>
/// <param name="TileSize">A tile's side in pixels of the picture.</param>
/// <param name="Settled">Whether every texture and model was on the card before the first tile (else the wait
/// ran out and the picture may show boxes or flat colours).</param>
/// <param name="SettleTime">How long the wait for the textures and models took.</param>
/// <param name="PeakMemoryBytes">The editor process's peak working set when the render ended.</param>
public sealed record RenderResult(
    IReadOnlyList<RenderFile> Files,
    TimeSpan Elapsed,
    int Tiles,
    int TileSize,
    bool Settled,
    TimeSpan SettleTime,
    long PeakMemoryBytes);

/// <summary>
/// What draws a <see cref="RenderRequest"/>: the 3D view's renderer on its OpenGL context
/// (<c>Controls/TerrainViewGpu.Render.cs</c>).
/// </summary>
public interface IMapRenderer
{
    /// <summary>
    /// Whether it can draw now: the 3D view shows and its renderer runs. Read from any thread.
    /// </summary>
    bool IsReady { get; }

    /// <summary>
    /// Draws the picture, one or a few tiles a frame so the window stays responsive, and writes its files
    /// (<see cref="RenderSizes"/>) beside <paramref name="stem"/>. One render at a time; a second request
    /// fails while one runs.
    /// </summary>
    /// <param name="stem">The files' path without extension.</param>
    /// <exception cref="InvalidOperationException">The 3D view is hidden or cannot draw, or the card refuses
    /// a framebuffer of any tile size.</exception>
    Task<RenderResult> RenderMapAsync(RenderRequest request, string stem, IProgress<RenderProgress>? progress, CancellationToken cancel);
}
