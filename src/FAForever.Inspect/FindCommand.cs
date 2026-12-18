using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace FAForever.Inspect
{
    /// <summary>
    /// A place where the searched bytes occur: the space, the offset, the innermost part that holds it,
    /// and how the value was written (<c>utf-8</c>, <c>utf-16</c>, <c>float32</c>, …).
    /// </summary>
    internal sealed record FindHit(LayoutSpace Space, long Offset, LocatedSection? Part, string Encoding);

    /// <summary>
    /// The <c>find</c> verb: where text, bytes or a number occur in a file, and in which field.
    /// </summary>
    internal static class FindCommand
    {
        /// <summary>
        /// Writes every place the searched value occurs, at most <see cref="FindOptions.Items"/> of them.
        /// </summary>
        /// <returns>The exit code: 0 when it searched (whether it found anything or not), 1 when the file, the
        /// value or the part to search in is wrong.</returns>
        public static int Run(FindOptions options, TextWriter output, TextWriter errors)
        {
            try
            {
                IReadOnlyList<(string Encoding, byte[] Bytes)> needles = Needles(options);
                IReadOnlyList<LayoutSpace> spaces = FileLayout.Read(options.File, options.Format, allowText: true);
                IReadOnlyList<ByteRange> ranges = options.In is null
                    ? spaces.Select(space => new ByteRange(space, 0, space.Bytes.Length, "")).ToList()
                    : SectionPaths.Resolve(spaces, options.In, null, 0);

                List<FindHit> hits = [];
                foreach (ByteRange range in ranges)
                {
                    foreach ((string encoding, byte[] needle) in needles)
                    {
                        foreach (long offset in Search(range.Space.Bytes, range.Offset, range.End, needle, options.IgnoreCase))
                        {
                            LocatedSection? part = SectionPaths.At(range.Space.Sections, SectionPaths.Prefix(spaces, range.Space), offset);
                            hits.Add(new FindHit(range.Space, offset, part, encoding));
                        }
                    }
                }
                hits = hits
                    .DistinctBy(hit => (hit.Space, hit.Offset, hit.Encoding))
                    .OrderBy(hit => spaces.ToList().IndexOf(hit.Space))
                    .ThenBy(hit => hit.Offset)
                    .ToList();

                int shown = options.All ? hits.Count : Math.Min(hits.Count, options.Items);
                if (options.Json)
                {
                    WriteJson(output, hits, shown);
                }
                else
                {
                    WriteText(output, hits, shown, Describe(options));
                }
                return 0;
            }
            catch (Exception failure) when (failure is InspectException or ModelPathException or FormatException or OverflowException)
            {
                errors.WriteLine(failure.Message);
                return 1;
            }
        }

        /// <summary>
        /// The byte sequences to look for: text in UTF-8 and UTF-16 (the preview's name is UTF-16), or the one
        /// way a number or raw bytes are written.
        /// </summary>
        /// <exception cref="InspectException">No value, or more than one, is given.</exception>
        internal static IReadOnlyList<(string Encoding, byte[] Bytes)> Needles(FindOptions options)
        {
            int given = (options.Text is null ? 0 : 1) + (options.Bytes is null ? 0 : 1)
                + (options.Float is null ? 0 : 1) + (options.Int is null ? 0 : 1);
            if (given != 1)
            {
                throw new InspectException("Give one thing to find: text, --bytes 4d6170, --float 1.5 or --int 60");
            }

            if (options.Text is not null)
            {
                if (options.Text.Length == 0)
                {
                    throw new InspectException("The text to find is empty");
                }
                return [("utf-8", Encoding.UTF8.GetBytes(options.Text)), ("utf-16", Encoding.Unicode.GetBytes(options.Text))];
            }
            if (options.Bytes is not null)
            {
                string hex = options.Bytes.Replace(" ", "", StringComparison.Ordinal);
                hex = hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? hex[2..] : hex;
                if (hex.Length == 0 || hex.Length % 2 != 0)
                {
                    throw new InspectException($"'{options.Bytes}' is not whole bytes in hexadecimal");
                }
                return [("bytes", Convert.FromHexString(hex))];
            }
            if (options.Float is not null)
            {
                byte[] bytes = new byte[4];
                BinaryPrimitives.WriteSingleLittleEndian(bytes, float.Parse(options.Float, CultureInfo.InvariantCulture));
                return [("float32", bytes)];
            }

            byte[] integer = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(integer, int.Parse(options.Int!, CultureInfo.InvariantCulture));
            return [("int32", integer)];
        }

        private static IEnumerable<long> Search(byte[] haystack, long start, long end, byte[] needle, bool ignoreCase)
        {
            ReadOnlySpan<byte> span = haystack.AsSpan((int)start, (int)(end - start));
            List<long> offsets = [];
            if (!ignoreCase)
            {
                int from = 0;
                while (from <= span.Length - needle.Length)
                {
                    int found = span[from..].IndexOf(needle);
                    if (found < 0)
                    {
                        break;
                    }
                    offsets.Add(start + from + found);
                    from += found + 1;
                }
                return offsets;
            }

            for (int i = 0; i <= span.Length - needle.Length; i++)
            {
                if (EqualsIgnoringAsciiCase(span.Slice(i, needle.Length), needle))
                {
                    offsets.Add(start + i);
                }
            }
            return offsets;
        }

        private static bool EqualsIgnoringAsciiCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (char.ToLowerInvariant((char)a[i]) != char.ToLowerInvariant((char)b[i]) || (a[i] >= 0x80 && a[i] != b[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private static string Describe(FindOptions options) =>
            options.Text is not null ? $"\"{options.Text}\""
            : options.Bytes is not null ? $"bytes {options.Bytes}"
            : options.Float is not null ? $"float {options.Float}"
            : $"int {options.Int}";

        private static void WriteText(TextWriter output, List<FindHit> hits, int shown, string what)
        {
            output.WriteLine($"{HexCommand.Count(hits.Count)} {(hits.Count == 1 ? "place" : "places")} of {what}{(hits.Count > 0 ? ":" : "")}");
            foreach (FindHit hit in hits.Take(shown))
            {
                string where = hit.Part is null ? "" : $"{hit.Part.Path} +{hit.Offset - hit.Part.Section.Offset}";
                output.WriteLine($"{HexCommand.Hex(hit.Offset)}  {hit.Encoding,-7}  {where}".TrimEnd());
            }
            if (shown < hits.Count)
            {
                output.WriteLine($"… {HexCommand.Count(hits.Count - shown)} more (--items or --all)");
            }
        }

        private static void WriteJson(TextWriter output, List<FindHit> hits, int shown)
        {
            using MemoryStream json = new MemoryStream();
            using (Utf8JsonWriter writer = new Utf8JsonWriter(json, InspectorJson.WriterOptions))
            {
                writer.WriteStartObject();
                writer.WriteNumber("count", hits.Count);
                writer.WritePropertyName("places");
                writer.WriteStartArray();
                foreach (FindHit hit in hits.Take(shown))
                {
                    writer.WriteStartObject();
                    writer.WriteString("space", hit.Space.Name);
                    writer.WriteNumber("offset", hit.Offset);
                    writer.WriteString("encoding", hit.Encoding);
                    if (hit.Part is not null)
                    {
                        writer.WriteString("path", hit.Part.Path);
                        writer.WriteNumber("offsetInPart", hit.Offset - hit.Part.Section.Offset);
                    }
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            output.WriteLine(Encoding.UTF8.GetString(json.ToArray()));
        }
    }
}
