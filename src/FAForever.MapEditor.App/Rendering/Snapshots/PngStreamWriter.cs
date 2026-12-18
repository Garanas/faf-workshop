using System.Buffers.Binary;
using System.IO.Compression;

namespace FAForever.MapEditor.App.Rendering.Snapshots;

/// <summary>
/// Writes a PNG while its rows arrive, top to bottom, so a picture too large for memory (16384 pixels
/// across) is written strip by strip as the renderer finishes them. 8 bits a channel, sRGB (with its
/// matching gamma, for readers that look at that instead) and a physical size in dots per inch for
/// printing; the rows are deflated by the framework's <see cref="ZLibStream"/> after the filter that
/// subtracts the row above.
/// </summary>
public sealed class PngStreamWriter : IDisposable
{
    private readonly Stream _output;
    private readonly bool _leaveOpen;
    private readonly int _width;
    private readonly int _height;
    private readonly bool _alpha;
    private readonly IdatStream _idat;
    private readonly ZLibStream _deflate;
    private readonly byte[] _row;
    private readonly byte[] _above;
    private int _rowsWritten;
    private bool _finished;

    /// <summary>
    /// Starts a picture: the file's signature and the chunks before its pixels.
    /// </summary>
    /// <param name="alpha">Whether the picture has an alpha channel; else it is written as RGB.</param>
    /// <param name="dotsPerInch">The print resolution written to the file (<c>pHYs</c>).</param>
    /// <param name="level">How hard the rows are deflated.</param>
    public PngStreamWriter(Stream output, int width, int height, bool alpha, int dotsPerInch = 300, CompressionLevel level = CompressionLevel.Optimal, bool leaveOpen = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        _output = output;
        _leaveOpen = leaveOpen;
        _width = width;
        _height = height;
        _alpha = alpha;
        int bytesPerPixel = alpha ? 4 : 3;
        _row = new byte[1 + width * bytesPerPixel];
        _above = new byte[width * bytesPerPixel];

        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = (byte)(alpha ? 6 : 2);
        header[10] = 0;
        header[11] = 0;
        header[12] = 0;
        WriteChunk(output, "IHDR"u8, header);
        // rendering intent 0: perceptual, as the sRGB specification recommends for photographs
        WriteChunk(output, "sRGB"u8, [0]);
        Span<byte> gamma = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(gamma, 45455);
        WriteChunk(output, "gAMA"u8, gamma);
        Span<byte> physical = stackalloc byte[9];
        int perMetre = (int)Math.Round(dotsPerInch * 100 / 2.54);
        BinaryPrimitives.WriteInt32BigEndian(physical, perMetre);
        BinaryPrimitives.WriteInt32BigEndian(physical[4..], perMetre);
        physical[8] = 1;
        WriteChunk(output, "pHYs"u8, physical);

        _idat = new IdatStream(output);
        _deflate = new ZLibStream(_idat, level, leaveOpen: true);
    }

    /// <summary>
    /// How many rows are written.
    /// </summary>
    public int RowsWritten => _rowsWritten;

    /// <summary>
    /// Writes the next rows of the picture, four bytes a pixel (red, green, blue, alpha), top row first;
    /// the alpha is dropped when the picture has none.
    /// </summary>
    public void WriteRows(ReadOnlySpan<byte> rgba)
    {
        int stride = _width * 4;
        if (rgba.Length % stride != 0)
        {
            throw new ArgumentException("The rows are not a whole number of rows of the picture's width", nameof(rgba));
        }
        int count = rgba.Length / stride;
        if (_rowsWritten + count > _height)
        {
            throw new ArgumentException("More rows than the picture has", nameof(rgba));
        }
        for (int r = 0; r < count; r++)
        {
            ReadOnlySpan<byte> source = rgba.Slice(r * stride, stride);
            // the filter that subtracts the row above (type 2)
            _row[0] = 2;
            if (_alpha)
            {
                for (int i = 0; i < stride; i++)
                {
                    _row[1 + i] = (byte)(source[i] - _above[i]);
                }
                source.CopyTo(_above);
            }
            else
            {
                for (int x = 0, at = 0; x < _width; x++, at += 3)
                {
                    int s = x * 4;
                    _row[1 + at] = (byte)(source[s] - _above[at]);
                    _row[2 + at] = (byte)(source[s + 1] - _above[at + 1]);
                    _row[3 + at] = (byte)(source[s + 2] - _above[at + 2]);
                    _above[at] = source[s];
                    _above[at + 1] = source[s + 1];
                    _above[at + 2] = source[s + 2];
                }
            }
            _deflate.Write(_row);
        }
        _rowsWritten += count;
    }

    /// <summary>
    /// Ends the file after the last row.
    /// </summary>
    public void Finish()
    {
        if (_finished)
        {
            return;
        }
        if (_rowsWritten != _height)
        {
            throw new InvalidOperationException($"The picture has {_height} rows and {_rowsWritten} were written");
        }
        _finished = true;
        _deflate.Dispose();
        _idat.Flush();
        WriteChunk(_output, "IEND"u8, []);
        _output.Flush();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!_finished)
        {
            _finished = true;
            _deflate.Dispose();
        }
        if (!_leaveOpen)
        {
            _output.Dispose();
        }
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        output.Write(type);
        output.Write(data);
        uint crc = Crc32.Update(Crc32.Start, type);
        crc = Crc32.Update(crc, data);
        BinaryPrimitives.WriteUInt32BigEndian(length, ~crc);
        output.Write(length);
    }

    /// <summary>
    /// Collects what the deflater writes into IDAT chunks of up to 256 KiB.
    /// </summary>
    private sealed class IdatStream(Stream output) : Stream
    {
        private readonly byte[] _buffer = new byte[256 * 1024];
        private int _used;

        public override void Write(ReadOnlySpan<byte> data)
        {
            while (!data.IsEmpty)
            {
                int take = Math.Min(data.Length, _buffer.Length - _used);
                data[..take].CopyTo(_buffer.AsSpan(_used));
                _used += take;
                data = data[take..];
                if (_used == _buffer.Length)
                {
                    Flush();
                }
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Flush()
        {
            if (_used > 0)
            {
                WriteChunk(output, "IDAT"u8, _buffer.AsSpan(0, _used));
                _used = 0;
            }
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private static class Crc32
    {
        public const uint Start = 0xFFFFFFFF;

        private static readonly uint[] Table = Make();

        private static uint[] Make()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                }
                table[n] = c;
            }
            return table;
        }

        public static uint Update(uint crc, ReadOnlySpan<byte> data)
        {
            foreach (byte b in data)
            {
                crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }
            return crc;
        }
    }
}
