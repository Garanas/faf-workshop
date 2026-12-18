using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace FAForever.Inspect
{
    /// <summary>
    /// A grid of grey values, one row after the other: 8 bits a sample, or 16 bits most significant byte
    /// first (the order of both PNG and netpbm).
    /// </summary>
    internal sealed record GreyscaleImage(int Width, int Height, int BitDepth, byte[] Samples)
    {
        /// <summary>
        /// The image with its darkest value black and its lightest white, in 8 bits: for looking at a grid
        /// whose values use a small part of their range, such as a heightmap. The values themselves are lost.
        /// </summary>
        public GreyscaleImage Stretched()
        {
            int count = Width * Height;
            int[] values = new int[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = BitDepth == 16 ? BinaryPrimitives.ReadUInt16BigEndian(Samples.AsSpan(i * 2, 2)) : Samples[i];
            }
            int lowest = values.Length == 0 ? 0 : values.Min();
            int highest = values.Length == 0 ? 0 : values.Max();
            int range = Math.Max(1, highest - lowest);
            byte[] stretched = new byte[count];
            for (int i = 0; i < count; i++)
            {
                stretched[i] = (byte)((values[i] - lowest) * 255L / range);
            }
            return new GreyscaleImage(Width, Height, 8, stretched);
        }

        /// <summary>
        /// The image as netpbm's binary greymap (P5).
        /// </summary>
        public byte[] ToPgm()
        {
            byte[] header = Encoding.ASCII.GetBytes($"P5\n{Width} {Height}\n{(BitDepth == 16 ? 65535 : 255)}\n");
            return [.. header, .. Samples];
        }

        /// <summary>
        /// The image as a greyscale PNG (colour type 0), every row unfiltered, compressed with zlib.
        /// </summary>
        public byte[] ToPng()
        {
            int rowLength = Width * BitDepth / 8;
            byte[] filtered = new byte[(rowLength + 1) * Height];
            for (int row = 0; row < Height; row++)
            {
                // Each row starts with its filter type; 0 leaves the samples as they are.
                Samples.AsSpan(row * rowLength, rowLength).CopyTo(filtered.AsSpan(row * (rowLength + 1) + 1));
            }

            using MemoryStream compressed = new MemoryStream();
            using (ZLibStream zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(filtered);
            }

            byte[] header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, Width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
            header[8] = (byte)BitDepth;
            // Colour type 0 (grey), compression 0, filter method 0, no interlacing.

            using MemoryStream png = new MemoryStream();
            png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0d, 0x0a, 0x1a, 0x0a]);
            WriteChunk(png, "IHDR", header);
            WriteChunk(png, "IDAT", compressed.ToArray());
            WriteChunk(png, "IEND", []);
            return png.ToArray();
        }

        private static void WriteChunk(Stream png, string type, byte[] data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            png.Write(number);

            byte[] typeAndData = [.. Encoding.ASCII.GetBytes(type), .. data];
            png.Write(typeAndData);
            BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typeAndData));
            png.Write(number);
        }

        private static readonly uint[] CrcTable = MakeCrcTable();

        /// <summary>
        /// The CRC that closes every PNG chunk: CRC-32 with the polynomial 0xedb88320 (the PNG
        /// specification, section 5.5).
        /// </summary>
        private static uint Crc32(byte[] bytes)
        {
            uint crc = 0xffffffff;
            foreach (byte b in bytes)
            {
                crc = CrcTable[(crc ^ b) & 0xff] ^ (crc >> 8);
            }
            return crc ^ 0xffffffff;
        }

        private static uint[] MakeCrcTable()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < table.Length; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1;
                }
                table[n] = c;
            }
            return table;
        }
    }
}
