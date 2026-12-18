using FAForever.MapEditor.App.Diagnostics;
using ImageMagick;

namespace FAForever.MapEditor.App.Rendering.Snapshots;

/// <summary>
/// One file a render made.
/// </summary>
/// <param name="Path">The file's full path.</param>
/// <param name="Width">The picture's width in pixels.</param>
/// <param name="Height">The picture's height in pixels.</param>
/// <param name="Format"><c>png</c> for the largest size (the print file), <c>webp</c> for the others.</param>
/// <param name="Bytes">The file's size on disk.</param>
public sealed record RenderFile(string Path, int Width, int Height, string Format, long Bytes);

/// <summary>
/// The sizes a render is written in and how the files are named: the largest as a PNG for printing, every
/// halving of it down to <see cref="SmallestLongSide"/> pixels on the long side as a WebP for the web.
/// </summary>
public static class RenderSizes
{
    /// <summary>
    /// The smallest long side a halved copy is made at.
    /// </summary>
    public const int SmallestLongSide = 1024;

    /// <summary>
    /// The sizes of the files of a picture <paramref name="width"/> by <paramref name="height"/>: the picture
    /// itself, then each halving (both sides shifted right by one, rounding down) while the long side stays at
    /// least <see cref="SmallestLongSide"/>.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> Of(int width, int height)
    {
        List<(int, int)> sizes = [(width, height)];
        while (Math.Max(width >> 1, height >> 1) >= SmallestLongSide && (width >> 1) >= 1 && (height >> 1) >= 1)
        {
            width >>= 1;
            height >>= 1;
            sizes.Add((width, height));
        }
        return sizes;
    }

    /// <summary>
    /// The file of a size: the stem, the long side in pixels and the format's extension, <c>view-16384.png</c>
    /// for the print file and <c>view-8192.webp</c> for a copy.
    /// </summary>
    /// <param name="stem">A path without extension.</param>
    public static string FileName(string stem, int width, int height, bool print) =>
        $"{stem}-{Math.Max(width, height)}.{(print ? "png" : "webp")}";

    /// <summary>
    /// The stem of a path the caller gave: the path without a <c>.png</c> or <c>.webp</c> extension.
    /// </summary>
    public static string StemOf(string path) =>
        path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? path[..^4]
        : path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ? path[..^5]
        : path;
}

/// <summary>
/// Takes a picture's rows as the renderer finishes them, top to bottom, and writes its files: the picture
/// as a PNG at once, strip by strip (<see cref="PngStreamWriter"/>), and, from the same rows, a copy at half
/// the size by averaging 2 by 2 pixels (weighted by alpha, so the edge of a transparent picture takes no
/// colour from outside it) from which every further halving and its WebP is made when the last row is in.
/// The picture is never held whole; the copy at half the size is.
/// </summary>
public sealed class RenderSink : IDisposable
{
    private const int WebPQuality = 90;

    private readonly string _stem;
    private readonly int _width;
    private readonly int _height;
    private readonly bool _alpha;
    private readonly PngStreamWriter _png;
    private readonly string _pngPath;
    private readonly byte[]? _half;
    private readonly int _halfWidth;
    private readonly int _halfHeight;
    private readonly byte[] _evenRow;
    private int _rowsIn;

    /// <summary>
    /// Opens the PNG of a picture and makes room for its half-size copy.
    /// </summary>
    /// <param name="stem">The files' path without extension (<see cref="RenderSizes.FileName"/>).</param>
    /// <param name="alpha">Whether the picture has transparent parts: the files then have an alpha channel.</param>
    /// <param name="dotsPerInch">The print resolution written into the PNG.</param>
    public RenderSink(string stem, int width, int height, bool alpha, int dotsPerInch = 300)
    {
        _stem = stem;
        _width = width;
        _height = height;
        _alpha = alpha;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(stem))!);
        _pngPath = Path.GetFullPath(RenderSizes.FileName(stem, width, height, print: true));
        _png = new PngStreamWriter(File.Create(_pngPath), width, height, alpha, dotsPerInch);
        _evenRow = new byte[width * 4];
        (_halfWidth, _halfHeight) = (width >> 1, height >> 1);
        if (RenderSizes.Of(width, height).Count > 1)
        {
            _half = new byte[(long)_halfWidth * _halfHeight * 4];
        }
    }

    /// <summary>
    /// How many rows are in.
    /// </summary>
    public int RowsIn => _rowsIn;

    /// <summary>
    /// Takes the next rows, four bytes a pixel, straight (not premultiplied) alpha.
    /// </summary>
    public void AddRows(ReadOnlySpan<byte> rgba)
    {
        using Performance.Span measure = Performance.Measure("render.encode");
        _png.WriteRows(rgba);
        if (_half is not null)
        {
            int stride = _width * 4;
            for (int offset = 0; offset < rgba.Length; offset += stride, _rowsIn++)
            {
                ReadOnlySpan<byte> row = rgba.Slice(offset, stride);
                if ((_rowsIn & 1) == 0)
                {
                    row.CopyTo(_evenRow);
                }
                else if (_rowsIn >> 1 < _halfHeight)
                {
                    HalveInto(_evenRow, row, _half.AsSpan((_rowsIn >> 1) * _halfWidth * 4, _halfWidth * 4));
                }
            }
        }
        else
        {
            _rowsIn += rgba.Length / (_width * 4);
        }
    }

    /// <summary>
    /// Ends the PNG and writes the WebP copies, each halved from the one before.
    /// </summary>
    /// <returns>Every file, the largest first.</returns>
    public IReadOnlyList<RenderFile> Complete()
    {
        _png.Finish();
        _png.Dispose();
        List<RenderFile> files = [new RenderFile(_pngPath, _width, _height, "png", new FileInfo(_pngPath).Length)];
        if (_half is null)
        {
            return files;
        }
        using Performance.Span measure = Performance.Measure("render.encode");
        byte[] current = _half;
        int width = _halfWidth;
        int height = _halfHeight;
        while (true)
        {
            string path = Path.GetFullPath(RenderSizes.FileName(_stem, width, height, print: false));
            WriteWebP(current, width, height, path);
            files.Add(new RenderFile(path, width, height, "webp", new FileInfo(path).Length));
            if (Math.Max(width >> 1, height >> 1) < RenderSizes.SmallestLongSide)
            {
                break;
            }
            (current, width, height) = Halve(current, width, height);
        }
        return files;
    }

    /// <summary>
    /// A picture at half its width and height (rounding down), each pixel the average of 2 by 2.
    /// </summary>
    public static (byte[] Rgba, int Width, int Height) Halve(byte[] rgba, int width, int height)
    {
        int halfWidth = width >> 1;
        int halfHeight = height >> 1;
        byte[] half = new byte[(long)halfWidth * halfHeight * 4];
        for (int y = 0; y < halfHeight; y++)
        {
            HalveInto(
                rgba.AsSpan(2 * y * width * 4, halfWidth * 8),
                rgba.AsSpan((2 * y + 1) * width * 4, halfWidth * 8),
                half.AsSpan(y * halfWidth * 4, halfWidth * 4));
        }
        return (half, halfWidth, halfHeight);
    }

    /// <summary>
    /// One row at half the width from two rows: the pixels 2x and 2x + 1 of both averaged, colours weighted
    /// by alpha.
    /// </summary>
    public static void HalveInto(ReadOnlySpan<byte> upper, ReadOnlySpan<byte> lower, Span<byte> half)
    {
        for (int x = 0; x < half.Length / 4; x++)
        {
            int a = x * 8;
            int alpha = upper[a + 3] + upper[a + 7] + lower[a + 3] + lower[a + 7];
            if (alpha == 1020)
            {
                for (int c = 0; c < 3; c++)
                {
                    half[x * 4 + c] = (byte)((upper[a + c] + upper[a + 4 + c] + lower[a + c] + lower[a + 4 + c] + 2) >> 2);
                }
                half[x * 4 + 3] = 255;
            }
            else if (alpha == 0)
            {
                half.Slice(x * 4, 4).Clear();
            }
            else
            {
                for (int c = 0; c < 3; c++)
                {
                    int sum = upper[a + c] * upper[a + 3] + upper[a + 4 + c] * upper[a + 7]
                        + lower[a + c] * lower[a + 3] + lower[a + 4 + c] * lower[a + 7];
                    half[x * 4 + c] = (byte)((sum + alpha / 2) / alpha);
                }
                half[x * 4 + 3] = (byte)((alpha + 2) >> 2);
            }
        }
    }

    private void WriteWebP(byte[] rgba, int width, int height, string path)
    {
        using MagickImage image = new MagickImage(rgba, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.RGBA));
        if (!_alpha)
        {
            image.Alpha(AlphaOption.Off);
        }
        image.Quality = WebPQuality;
        image.Write(path, MagickFormat.WebP);
    }

    /// <inheritdoc/>
    public void Dispose() => _png.Dispose();
}
