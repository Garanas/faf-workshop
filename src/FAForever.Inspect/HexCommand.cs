using System.Globalization;
using System.Text;
using System.Text.Json;

namespace FAForever.Inspect
{
    /// <summary>
    /// The <c>hex</c> verb: the bytes of a part of a file, sixteen to a line, each field starting a new
    /// line with its name beside it.
    /// </summary>
    internal static class HexCommand
    {
        private const int BytesPerLine = 16;

        /// <summary>
        /// Writes the bytes the target names.
        /// </summary>
        /// <returns>The exit code: 0 when it wrote, 1 when the file or the target is wrong.</returns>
        public static int Run(HexOptions options, TextWriter output, TextWriter errors)
        {
            try
            {
                IReadOnlyList<LayoutSpace> spaces = FileLayout.Read(options.File, options.Format, allowText: true);
                IReadOnlyList<ByteRange> ranges = SectionPaths.Resolve(spaces, options.Target, options.Space, options.Bytes);
                long budget = options.All ? long.MaxValue : options.Bytes;
                if (options.Json)
                {
                    WriteJson(output, spaces, ranges, budget);
                }
                else
                {
                    WriteText(output, spaces, ranges, budget, options);
                }
                return 0;
            }
            catch (Exception failure) when (failure is InspectException or ModelPathException or FormatException or OverflowException)
            {
                errors.WriteLine(failure.Message);
                return 1;
            }
        }

        private static void WriteText(
            TextWriter output, IReadOnlyList<LayoutSpace> spaces, IReadOnlyList<ByteRange> ranges, long budget, HexOptions options)
        {
            if (ranges.Count == 0)
            {
                output.WriteLine("(nothing matches)");
                return;
            }

            long written = 0;
            for (int r = 0; r < ranges.Count; r++)
            {
                ByteRange range = ranges[r];
                if (written >= budget)
                {
                    output.WriteLine($"… {Count(ranges.Count - r)} more selected parts");
                    return;
                }

                string title = range.Path.Length > 0 ? range.Path : spaces.Count > 1 ? range.Space.Name : "bytes";
                output.WriteLine($"{title} ({Hex(range.Offset)}, {Count(range.Length)} bytes):");
                foreach (LocatedSection leaf in SectionPaths.Leaves(range.Space.Sections, SectionPaths.Prefix(spaces, range.Space), range.Offset, range.End))
                {
                    long start = Math.Max(leaf.Section.Offset, range.Offset);
                    long end = Math.Min(leaf.Section.Offset + leaf.Section.Length, range.End);
                    string label = Relative(leaf.Path, range.Path);
                    if (leaf.Section.Detail is not null && leaf.Section.Children.Count == 0 && leaf.Section.Length <= 64)
                    {
                        label += ": " + leaf.Section.Detail;
                    }

                    for (long line = start; line < end; line += BytesPerLine)
                    {
                        if (written >= budget)
                        {
                            string file = options.File.Contains(' ') ? $"\"{options.File}\"" : options.File;
                            string space = spaces.Count > 1 ? $" --space {range.Space.Name}" : "";
                            output.WriteLine($"… {Count(range.End - line)} more bytes: hex {file} {Hex(line)}:{range.End - line}{space}");
                            goto nextRange;
                        }
                        int length = (int)Math.Min(BytesPerLine, end - line);
                        ReadOnlySpan<byte> bytes = range.Space.Bytes.AsSpan((int)line, length);
                        output.WriteLine($"{Hex(line)}  {HexBytes(bytes),-47}  {Printable(bytes),-16}  {(line == start ? label : "")}".TrimEnd());
                        written += length;
                    }
                }
            nextRange:;
            }
        }

        private static void WriteJson(TextWriter output, IReadOnlyList<LayoutSpace> spaces, IReadOnlyList<ByteRange> ranges, long budget)
        {
            using MemoryStream json = new MemoryStream();
            using (Utf8JsonWriter writer = new Utf8JsonWriter(json, InspectorJson.WriterOptions))
            {
                long written = 0;
                writer.WriteStartArray();
                foreach (ByteRange range in ranges)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", range.Path);
                    writer.WriteString("space", range.Space.Name);
                    writer.WriteNumber("offset", range.Offset);
                    writer.WriteNumber("length", range.Length);
                    writer.WritePropertyName("parts");
                    writer.WriteStartArray();
                    foreach (LocatedSection leaf in SectionPaths.Leaves(range.Space.Sections, SectionPaths.Prefix(spaces, range.Space), range.Offset, range.End))
                    {
                        long start = Math.Max(leaf.Section.Offset, range.Offset);
                        long end = Math.Min(leaf.Section.Offset + leaf.Section.Length, range.End);
                        long shown = Math.Max(0, Math.Min(end - start, budget - written));
                        writer.WriteStartObject();
                        writer.WriteString("path", leaf.Path);
                        writer.WriteNumber("offset", start);
                        writer.WriteNumber("length", end - start);
                        writer.WriteString("hex", Convert.ToHexStringLower(range.Space.Bytes.AsSpan((int)start, (int)shown)));
                        if (shown < end - start)
                        {
                            writer.WriteNumber("$notShown", end - start - shown);
                        }
                        writer.WriteEndObject();
                        written += shown;
                    }
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            output.WriteLine(Encoding.UTF8.GetString(json.ToArray()));
        }

        /// <summary>
        /// A field's path without the selected part's path before it: <c>sunColor</c> inside <c>lighting</c>.
        /// </summary>
        private static string Relative(string path, string selected)
        {
            if (selected.Length == 0 || path == selected)
            {
                return path;
            }
            if (path.StartsWith(selected + ".", StringComparison.Ordinal))
            {
                return path[(selected.Length + 1)..];
            }
            return path.StartsWith(selected + "[", StringComparison.Ordinal) ? path[selected.Length..] : path;
        }

        internal static string Hex(long offset) => "0x" + offset.ToString("x8", CultureInfo.InvariantCulture);

        internal static string Count(long count) => count.ToString("N0", CultureInfo.InvariantCulture);

        private static string HexBytes(ReadOnlySpan<byte> bytes)
        {
            StringBuilder text = new StringBuilder(bytes.Length * 3);
            for (int i = 0; i < bytes.Length; i++)
            {
                if (i > 0)
                {
                    text.Append(' ');
                }
                text.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        private static string Printable(ReadOnlySpan<byte> bytes)
        {
            StringBuilder text = new StringBuilder(bytes.Length);
            foreach (byte b in bytes)
            {
                text.Append(b is >= 0x20 and < 0x7f ? (char)b : '.');
            }
            return text.ToString();
        }
    }
}
