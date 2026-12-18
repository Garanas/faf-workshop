using System.Buffers.Binary;
using System.Text;

namespace FAForever.Inspect
{
    /// <summary>
    /// How <c>extract</c> writes the bytes it took.
    /// </summary>
    internal enum ExtractForm
    {
        /// <summary>From the output's extension: <c>.pgm</c> as a picture, anything else as it is.</summary>
        Auto,

        /// <summary>The bytes as the file holds them.</summary>
        Raw,

        /// <summary>A greyscale picture (netpbm), for a map's heightmap, water masks and terrain types.</summary>
        Pgm,
    }

    /// <summary>
    /// The <c>extract</c> verb: writes the bytes of one part of a file to a file of its own, as they are or,
    /// for a map's grids, as a greyscale picture.
    /// </summary>
    internal static class ExtractCommand
    {
        /// <summary>
        /// Writes the part the path selects (the whole file without one) to <see cref="ExtractOptions.Output"/>.
        /// </summary>
        /// <returns>The exit code: 0 when it wrote, 1 when the file, the path or the output is wrong.</returns>
        public static int Run(ExtractOptions options, TextWriter output, TextWriter errors)
        {
            try
            {
                IReadOnlyList<LayoutSpace> spaces = FileLayout.Read(options.File, options.Format, allowText: true);
                ByteRange range = Select(spaces, options.Path);
                ExtractForm form = options.As == ExtractForm.Auto
                    ? Path.GetExtension(options.Output).Equals(".pgm", StringComparison.OrdinalIgnoreCase) ? ExtractForm.Pgm : ExtractForm.Raw
                    : options.As;

                // The picture of the heightmap is made of its samples, without the size before them.
                if (form == ExtractForm.Pgm && range.Section is { Name: "heightmap" } heightmap
                    && heightmap.Children.FirstOrDefault(child => child.Name == "samples") is LayoutSection samples)
                {
                    range = new ByteRange(range.Space, samples.Offset, samples.Length, SectionPaths.Join(range.Path, "samples"), samples);
                }
                string described = range.Path.Length > 0 ? range.Path : "the file";
                byte[] bytes = range.Space.Bytes.AsSpan((int)range.Offset, (int)range.Length).ToArray();
                if (form == ExtractForm.Pgm)
                {
                    bytes = ToPgm(spaces, range, bytes);
                }

                File.WriteAllBytes(options.Output, bytes);
                output.WriteLine($"Wrote {described} ({HexCommand.Count(range.Length)} bytes at {HexCommand.Hex(range.Offset)}"
                    + $"{(form == ExtractForm.Pgm ? ", as a picture" : "")}) to {options.Output}");
                return 0;
            }
            catch (Exception failure) when (failure is InspectException or ModelPathException or FormatException or IOException or UnauthorizedAccessException)
            {
                errors.WriteLine(failure.Message);
                return 1;
            }
        }

        /// <summary>
        /// The one stretch of bytes to write: the whole file without a path, else the part the path selects.
        /// An embedded file (a part made of its <c>size</c> and its <c>file</c>, such as a map's preview)
        /// gives its file, so that <c>preview</c> extracts a DDS image.
        /// </summary>
        /// <exception cref="InspectException">The path selects nothing, or several parts.</exception>
        private static ByteRange Select(IReadOnlyList<LayoutSpace> spaces, string? path)
        {
            if (path is null)
            {
                LayoutSpace file = spaces[0];
                return new ByteRange(file, 0, file.Bytes.Length, "");
            }

            IReadOnlyList<ByteRange> ranges = SectionPaths.Resolve(spaces, path, null, 0);
            if (ranges.Count != 1)
            {
                throw new InspectException(ranges.Count == 0
                    ? $"'{path}' selects nothing"
                    : $"'{path}' selects {ranges.Count} parts; extract writes one ({string.Join(", ", ranges.Take(5).Select(range => range.Path))}…)");
            }

            ByteRange range = ranges[0];
            if (range.Section is { Children: [{ Name: "size" }, { Name: "file" } embedded] })
            {
                return new ByteRange(range.Space, embedded.Offset, embedded.Length, SectionPaths.Join(range.Path, "file"), embedded);
            }
            return range;
        }

        /// <summary>
        /// A map's grid as a binary greyscale picture (netpbm P5): the heightmap's samples, 16 bits, one row
        /// along x after the other, (width + 1) by (height + 1); the water masks, 8 bits, half the map's size;
        /// the terrain types, 8 bits, the map's size. The size comes from the heightmap's header in the file.
        /// </summary>
        /// <exception cref="InspectException">The part is not one of these grids.</exception>
        private static byte[] ToPgm(IReadOnlyList<LayoutSpace> spaces, ByteRange range, byte[] bytes)
        {
            LayoutSpace space = range.Space;
            LayoutSection? heightmap = space.Sections.FirstOrDefault(section => section.Name == "heightmap");
            string name = range.Path.ToLowerInvariant();
            if (heightmap is null || spaces.Count != 1)
            {
                throw new InspectException("A picture (.pgm, --as pgm) is made of a map's heightmap, water masks or terrain types");
            }

            int width = ReadField(space, heightmap, "width");
            int height = ReadField(space, heightmap, "height");
            if (name == "heightmap.samples")
            {
                byte[] values = bytes;
                // Netpbm stores 16-bit samples most significant byte first; the map stores them the other way.
                for (int i = 0; i + 1 < values.Length; i += 2)
                {
                    (values[i], values[i + 1]) = (values[i + 1], values[i]);
                }
                return Pgm(width + 1, height + 1, 65535, values);
            }
            if (name is "waterfoammask" or "waterflatnessmask" or "waterdepthbiasmask")
            {
                return Pgm(width / 2, height / 2, 255, bytes);
            }
            if (name == "terraintypes")
            {
                return Pgm(width, height, 255, bytes);
            }
            throw new InspectException(
                $"'{range.Path}' is not a grid; a picture (.pgm, --as pgm) is made of heightmap, waterFoamMask, "
                + "waterFlatnessMask, waterDepthBiasMask or terrainTypes");
        }

        private static int ReadField(LayoutSpace space, LayoutSection parent, string name)
        {
            LayoutSection field = parent.Children.Single(child => child.Name == name);
            return BinaryPrimitives.ReadInt32LittleEndian(space.Bytes.AsSpan((int)field.Offset, 4));
        }

        private static byte[] Pgm(int width, int height, int maximum, byte[] values)
        {
            byte[] header = Encoding.ASCII.GetBytes($"P5\n{width} {height}\n{maximum}\n");
            int expected = width * height * (maximum > 255 ? 2 : 1);
            if (values.Length != expected)
            {
                throw new InspectException($"The grid holds {values.Length} bytes, not the {expected} of {width} by {height}");
            }
            return [.. header, .. values];
        }
    }
}
