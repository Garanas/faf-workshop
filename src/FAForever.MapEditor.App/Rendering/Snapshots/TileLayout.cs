using FAForever.MapEditor.App.Rendering.Gpu;

namespace FAForever.MapEditor.App.Rendering.Snapshots;

/// <summary>
/// One tile of a picture drawn in parts: the pixels it covers, rows from the top.
/// </summary>
public readonly record struct Tile(int Column, int Row, int X, int Y, int Width, int Height)
{
    /// <summary>
    /// The part of the whole picture's frustum this tile draws, for
    /// <see cref="EditorCamera.ViewProjectionFor"/>.
    /// </summary>
    public FrustumWindow Window(int imageWidth, int imageHeight) => FrustumWindow.OfPixels(X, Y, Width, Height, imageWidth, imageHeight);
}

/// <summary>
/// How a picture is cut into tiles: rows of tiles from the top, each row from the left, so that a row of
/// the picture is complete as soon as the tile row holding it is drawn.
/// </summary>
public sealed class TileLayout
{
    /// <summary>
    /// Cuts a picture of <paramref name="width"/> by <paramref name="height"/> pixels into tiles of at most
    /// <paramref name="tileSize"/> pixels a side; those at the right and bottom edges are smaller.
    /// </summary>
    public TileLayout(int width, int height, int tileSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(tileSize, 1);
        Width = width;
        Height = height;
        TileSize = tileSize;
        Columns = (width + tileSize - 1) / tileSize;
        Rows = (height + tileSize - 1) / tileSize;
    }

    /// <summary>
    /// The picture's width in pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// The picture's height in pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// The tiles' side in pixels.
    /// </summary>
    public int TileSize { get; }

    /// <summary>
    /// How many tiles lie side by side.
    /// </summary>
    public int Columns { get; }

    /// <summary>
    /// How many rows of tiles lie under each other.
    /// </summary>
    public int Rows { get; }

    /// <summary>
    /// The number of tiles.
    /// </summary>
    public int Count => Columns * Rows;

    /// <summary>
    /// The tile <paramref name="index"/>, counted along each row from the top.
    /// </summary>
    public Tile this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            int column = index % Columns;
            int row = index / Columns;
            int x = column * TileSize;
            int y = row * TileSize;
            return new Tile(column, row, x, y, Math.Min(TileSize, Width - x), Math.Min(TileSize, Height - y));
        }
    }

    /// <summary>
    /// The largest tile side a card allows: a tile is drawn <paramref name="supersample"/> times larger than its
    /// pixels, into a framebuffer of at most <paramref name="maxFramebufferSide"/> pixels.
    /// </summary>
    public static int FitTileSize(int wanted, int supersample, int maxFramebufferSide) =>
        Math.Max(1, Math.Min(wanted, maxFramebufferSide / Math.Max(1, supersample)));
}
