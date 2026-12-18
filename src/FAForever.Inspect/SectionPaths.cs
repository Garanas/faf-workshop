using System.Globalization;
using System.Text.RegularExpressions;

namespace FAForever.Inspect
{
    /// <summary>
    /// A part of a file with the path that names it, as <c>layout</c> writes it (<c>lighting.sunColor</c>,
    /// <c>stream.body[12]</c>).
    /// </summary>
    internal sealed record LocatedSection(string Path, LayoutSection Section);

    /// <summary>
    /// A stretch of bytes in one space of a file, and the path and part a path selected it by (empty and
    /// null for an offset, or a whole space).
    /// </summary>
    internal sealed record ByteRange(LayoutSpace Space, long Offset, long Length, string Path, LayoutSection? Section = null)
    {
        public long End => Offset + Length;
    }

    /// <summary>
    /// Finds the parts of a layout by offset, and turns what a user typed (a path, or an offset and a
    /// length) into stretches of bytes.
    /// </summary>
    internal static partial class SectionPaths
    {
        /// <summary>
        /// The path of a part inside the part at <paramref name="parent"/>: <c>decals[3]</c>, <c>lighting.bloom</c>.
        /// </summary>
        public static string Join(string parent, string name) =>
            name.StartsWith('[') || parent.Length == 0 ? parent + name : parent + "." + name;

        /// <summary>
        /// The path a space's parts start from: its name when the file has several spaces (a replay's
        /// <c>file</c> and <c>stream</c>), else nothing.
        /// </summary>
        public static string Prefix(IReadOnlyList<LayoutSpace> spaces, LayoutSpace space) =>
            spaces.Count > 1 ? space.Name : "";

        /// <summary>
        /// The innermost part that holds the byte at <paramref name="offset"/>, or null past the end.
        /// </summary>
        public static LocatedSection? At(IReadOnlyList<LayoutSection> sections, string prefix, long offset)
        {
            LocatedSection? found = null;
            IReadOnlyList<LayoutSection> level = sections;
            string path = prefix;
            while (true)
            {
                LayoutSection? holder = Containing(level, offset);
                if (holder is null)
                {
                    return found;
                }
                path = Join(path, holder.Name);
                found = new LocatedSection(path, holder);
                level = holder.Children;
            }
        }

        /// <summary>
        /// The innermost parts that overlap the bytes from <paramref name="start"/> up to
        /// <paramref name="end"/>, in order: the fields a hex dump labels.
        /// </summary>
        public static IEnumerable<LocatedSection> Leaves(IReadOnlyList<LayoutSection> sections, string prefix, long start, long end)
        {
            foreach (LayoutSection section in sections)
            {
                if (section.Offset >= end || section.Offset + section.Length <= start)
                {
                    continue;
                }
                string path = Join(prefix, section.Name);
                if (section.Children.Count == 0)
                {
                    yield return new LocatedSection(path, section);
                    continue;
                }
                foreach (LocatedSection leaf in Leaves(section.Children, path, start, end))
                {
                    yield return leaf;
                }
            }
        }

        /// <summary>
        /// The stretches of bytes a target names: a path of the layout (<c>skybox</c>, <c>decals[0..2]</c>),
        /// or an offset and a length (<c>0x1f40:64</c>, <c>8000:64</c>, or an offset alone for
        /// <paramref name="defaultLength"/> bytes) in the space <paramref name="spaceName"/>, by default a
        /// replay's stream or the one space of any other file.
        /// </summary>
        /// <exception cref="ModelPathException">The path finds nothing.</exception>
        /// <exception cref="InspectException">The space does not exist or the offset is past the end.</exception>
        public static IReadOnlyList<ByteRange> Resolve(
            IReadOnlyList<LayoutSpace> spaces, string? target, string? spaceName, long defaultLength)
        {
            Match offset = target is null ? Match.Empty : OffsetPattern().Match(target);
            if (offset.Success)
            {
                LayoutSpace space = FindSpace(spaces, spaceName);
                long start = ParseNumber(offset.Groups["offset"].Value);
                long length = offset.Groups["length"].Success ? ParseNumber(offset.Groups["length"].Value) : defaultLength;
                if (start > space.Bytes.Length)
                {
                    throw new InspectException(
                        $"Offset {start} is past the end of the {space.Name} ({space.Bytes.Length:N0} bytes)");
                }
                length = Math.Min(length, space.Bytes.Length - start);
                return [new ByteRange(space, start, length, "")];
            }

            string? path = spaceName is null || target is null ? target : spaceName + "." + target;
            path ??= spaceName;
            IReadOnlyList<LayoutMatch> matches = LayoutCommand.Select(spaces, ModelPath.Parse(path));
            return matches
                .Select(match => match.Section is null
                    ? new ByteRange(match.Space, 0, match.Space.Bytes.Length, match.Path)
                    : new ByteRange(match.Space, match.Section.Offset, match.Section.Length, match.Path, match.Section))
                .ToList();
        }

        private static LayoutSpace FindSpace(IReadOnlyList<LayoutSpace> spaces, string? name)
        {
            if (name is null)
            {
                return spaces[^1];
            }
            return spaces.FirstOrDefault(space => string.Equals(space.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InspectException(
                    $"The file has no space '{name}'; it has {string.Join(", ", spaces.Select(space => space.Name))}");
        }

        private static long ParseNumber(string text) =>
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? long.Parse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                : long.Parse(text, CultureInfo.InvariantCulture);

        private static LayoutSection? Containing(IReadOnlyList<LayoutSection> sections, long offset)
        {
            // The parts are in order and do not overlap, so a binary search finds the one that holds the byte.
            int low = 0;
            int high = sections.Count - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                LayoutSection section = sections[middle];
                if (offset < section.Offset)
                {
                    high = middle - 1;
                }
                else if (offset >= section.Offset + section.Length)
                {
                    low = middle + 1;
                }
                else
                {
                    return section;
                }
            }
            return null;
        }

        [GeneratedRegex(@"^(?<offset>0x[0-9a-fA-F]+|\d+)(:(?<length>0x[0-9a-fA-F]+|\d+))?$")]
        private static partial Regex OffsetPattern();
    }
}
