using System.Globalization;
using System.Text;
using System.Text.Json;

namespace FAForever.Inspect
{
    /// <summary>
    /// What a layout path selected: a whole space (<see cref="Section"/> null) or one part of it.
    /// </summary>
    internal sealed record LayoutMatch(string Path, LayoutSpace Space, LayoutSection? Section)
    {
        public IReadOnlyList<LayoutSection> Children => Section?.Children ?? Space.Sections;
    }

    /// <summary>
    /// The <c>layout</c> verb: where each part of a file lies, as a table of offsets and lengths or as JSON.
    /// </summary>
    internal static class LayoutCommand
    {
        /// <summary>
        /// Writes the parts of the file, or of the part the path selects.
        /// </summary>
        /// <returns>The exit code: 0 when it wrote, 1 when the file or the path is wrong.</returns>
        public static int Run(LayoutOptions options, TextWriter output, TextWriter errors)
        {
            try
            {
                ModelPath path = ModelPath.Parse(options.Path);
                IReadOnlyList<LayoutSpace> spaces = FileLayout.Read(options.File, options.Format);
                IReadOnlyList<LayoutMatch> matches = Select(spaces, path);

                // The whole file shows its parts; a selected part shows what it is made of.
                int depth = options.All ? int.MaxValue : options.Depth ?? (path.Steps.Count == 0 ? 0 : 1);
                RenderLimits limits = new RenderLimits(depth, options.All ? int.MaxValue : options.Items);

                if (options.Json)
                {
                    WriteJson(output, matches, limits, spaces.Count > 1);
                }
                else
                {
                    WriteText(output, matches, limits, spaces.Count > 1);
                }
                return 0;
            }
            catch (Exception failure) when (failure is InspectException or ModelPathException or FormatException)
            {
                errors.WriteLine(failure.Message);
                return 1;
            }
        }

        /// <summary>
        /// The parts a path selects. Its first step may name a space (<c>file</c>, <c>stream</c>); without
        /// one a replay's path goes into its stream, where the header and the messages are.
        /// </summary>
        /// <exception cref="ModelPathException">A step finds nothing.</exception>
        public static IReadOnlyList<LayoutMatch> Select(IReadOnlyList<LayoutSpace> spaces, ModelPath path)
        {
            if (path.Steps.Count == 0)
            {
                return spaces.Select(space => new LayoutMatch(spaces.Count > 1 ? space.Name : "", space, null)).ToList();
            }

            IEnumerable<PathStep> steps = path.Steps;
            LayoutSpace space = spaces[^1];
            if (path.Steps[0] is PathStep.Key key
                && spaces.FirstOrDefault(candidate => string.Equals(candidate.Name, key.Name, StringComparison.OrdinalIgnoreCase))
                    is LayoutSpace named)
            {
                space = named;
                steps = steps.Skip(1);
            }

            string prefix = spaces.Count > 1 ? space.Name : "";
            List<LayoutMatch> current = [new LayoutMatch(prefix, space, null)];
            foreach (PathStep step in steps)
            {
                current = current.SelectMany(match => Apply(match, step)).ToList();
            }
            return current;
        }

        private static IEnumerable<LayoutMatch> Apply(LayoutMatch match, PathStep step)
        {
            IReadOnlyList<LayoutSection> children = match.Children;
            string at = match.Path.Length == 0 ? "The file" : $"'{match.Path}'";
            switch (step)
            {
                case PathStep.Key key:
                    LayoutSection? found = children.FirstOrDefault(child => child.Name == key.Name)
                        ?? children.FirstOrDefault(child => string.Equals(child.Name, key.Name, StringComparison.OrdinalIgnoreCase));
                    if (found is null)
                    {
                        throw new ModelPathException($"{at} has no part '{key.Name}'; it has {NameList(children)}");
                    }
                    return [Child(match, found)];

                case PathStep.Index index:
                    string name = $"[{index.Position}]";
                    LayoutSection element = children.FirstOrDefault(child => child.Name == name)
                        ?? throw new ModelPathException($"{at} has no part {name}; it has {NameList(children)}");
                    return [Child(match, element)];

                case PathStep.Range range:
                    return children
                        .Where(child => ElementIndex(child) is int i && i >= range.First && i <= (range.Last ?? int.MaxValue))
                        .Select(child => Child(match, child))
                        .ToList();

                case PathStep.All:
                    return children.Select(child => Child(match, child)).ToList();

                default:
                    throw new ModelPathException($"layout selects parts by name, [i], [a..b] or [*]; '{step}' is for show");
            }
        }

        private static LayoutMatch Child(LayoutMatch parent, LayoutSection child)
        {
            string step = child.Name.StartsWith('[') || parent.Path.Length == 0 ? child.Name : "." + child.Name;
            return new LayoutMatch(parent.Path + step, parent.Space, child);
        }

        private static int? ElementIndex(LayoutSection section) =>
            section.Name.Length > 2 && section.Name[0] == '[' && section.Name[^1] == ']'
                && int.TryParse(section.Name.AsSpan(1, section.Name.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                ? index
                : null;

        private static string NameList(IReadOnlyList<LayoutSection> children)
        {
            const int shown = 40;
            if (children.Count == 0)
            {
                return "no parts";
            }
            string list = string.Join(", ", children.Take(shown).Select(child => child.Name));
            return children.Count > shown ? $"{list}, … ({children.Count} in all)" : list;
        }

        private static void WriteText(TextWriter output, IReadOnlyList<LayoutMatch> matches, RenderLimits limits, bool severalSpaces)
        {
            if (matches.Count == 0)
            {
                output.WriteLine("(nothing matches)");
                return;
            }

            output.WriteLine("    offset        length  part");
            LayoutSpace? currentSpace = null;
            foreach (LayoutMatch match in matches)
            {
                if (severalSpaces && match.Space != currentSpace)
                {
                    output.WriteLine($"{match.Space.Name} ({match.Space.Description}):");
                    currentSpace = match.Space;
                }
                if (match.Section is null)
                {
                    WriteChildren(output, match.Path, match.Space.Sections, 0, limits.Depth, limits);
                }
                else
                {
                    WriteSection(output, match.Path, match.Section, match.Path, 0, limits.Depth, limits);
                }
            }
        }

        private static void WriteSection(TextWriter output, string label, LayoutSection section, string path, int indent, int depthLeft, RenderLimits limits)
        {
            StringBuilder line = new StringBuilder();
            line.Append("0x").Append(section.Offset.ToString("x8", CultureInfo.InvariantCulture));
            line.Append(section.Length.ToString("N0", CultureInfo.InvariantCulture).PadLeft(14));
            line.Append("  ").Append(new string(' ', indent * 2)).Append(label);
            if (section.Children.Count > 0 && depthLeft <= 0)
            {
                line.Append(" (").Append(ModelNavigator.Count(section.Children.Count, "part")).Append(')');
            }
            if (section.Detail is not null)
            {
                line.Append(": ").Append(section.Detail);
            }
            output.WriteLine(line.ToString());

            if (depthLeft > 0)
            {
                WriteChildren(output, path, section.Children, indent + 1, depthLeft - 1, limits);
            }
        }

        /// <summary>
        /// Writes the parts, all those with a name and at most <see cref="RenderLimits.Items"/> elements of a
        /// list (<c>[i]</c>), then a line that says how many elements are left out and where they start.
        /// </summary>
        private static void WriteChildren(TextWriter output, string path, IReadOnlyList<LayoutSection> children, int indent, int depthLeft, RenderLimits limits)
        {
            int elementsShown = 0;
            int elementsLeft = 0;
            int? firstLeftOut = null;
            foreach (LayoutSection child in children)
            {
                if (ElementIndex(child) is int index)
                {
                    if (elementsShown >= limits.Items)
                    {
                        firstLeftOut ??= index;
                        elementsLeft++;
                        continue;
                    }
                    elementsShown++;
                }
                string childPath = child.Name.StartsWith('[') || path.Length == 0 ? path + child.Name : path + "." + child.Name;
                WriteSection(output, child.Name, child, childPath, indent, depthLeft, limits);
            }
            if (elementsLeft > 0)
            {
                string count = elementsLeft.ToString("N0", CultureInfo.InvariantCulture);
                output.WriteLine($"{new string(' ', 26 + indent * 2)}… {count} more: {path}[{firstLeftOut}..]");
            }
        }

        private static void WriteJson(TextWriter output, IReadOnlyList<LayoutMatch> matches, RenderLimits limits, bool severalSpaces)
        {
            using MemoryStream json = new MemoryStream();
            using (Utf8JsonWriter writer = new Utf8JsonWriter(json, InspectorJson.WriterOptions))
            {
                bool wholeFile = matches.All(match => match.Section is null);
                if (matches.Count == 1 && !(wholeFile && severalSpaces))
                {
                    WriteMatch(writer, matches[0], limits);
                }
                else
                {
                    writer.WriteStartObject();
                    foreach (LayoutMatch match in matches)
                    {
                        writer.WritePropertyName(match.Section is null ? match.Space.Name : match.Path);
                        WriteMatch(writer, match, limits);
                    }
                    writer.WriteEndObject();
                }
            }
            output.WriteLine(Encoding.UTF8.GetString(json.ToArray()));
        }

        private static void WriteMatch(Utf8JsonWriter writer, LayoutMatch match, RenderLimits limits)
        {
            if (match.Section is null)
            {
                WriteSections(writer, match.Space.Sections, limits.Depth + 1, limits);
            }
            else
            {
                WriteSectionJson(writer, match.Section, limits.Depth, limits);
            }
        }

        private static void WriteSectionJson(Utf8JsonWriter writer, LayoutSection section, int depthLeft, RenderLimits limits)
        {
            writer.WriteStartObject();
            writer.WriteString("name", section.Name);
            writer.WriteNumber("offset", section.Offset);
            writer.WriteNumber("length", section.Length);
            if (section.Detail is not null)
            {
                writer.WriteString("detail", section.Detail);
            }
            if (section.Children.Count > 0)
            {
                writer.WritePropertyName("children");
                if (depthLeft <= 0)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("$parts", section.Children.Count);
                    writer.WriteEndObject();
                }
                else
                {
                    WriteSections(writer, section.Children, depthLeft, limits);
                }
            }
            writer.WriteEndObject();
        }

        private static void WriteSections(Utf8JsonWriter writer, IReadOnlyList<LayoutSection> sections, int depthLeft, RenderLimits limits)
        {
            // As in the text: every part with a name, and at most the limit of a list's elements.
            int elements = sections.Count(section => ElementIndex(section) is not null);
            bool truncated = elements > limits.Items;
            if (truncated)
            {
                writer.WriteStartObject();
                writer.WriteNumber("$elements", elements);
                writer.WritePropertyName("first");
            }
            writer.WriteStartArray();
            int elementsWritten = 0;
            foreach (LayoutSection section in sections)
            {
                if (ElementIndex(section) is not null && elementsWritten++ >= limits.Items)
                {
                    continue;
                }
                WriteSectionJson(writer, section, depthLeft - 1, limits);
            }
            writer.WriteEndArray();
            if (truncated)
            {
                writer.WriteEndObject();
            }
        }
    }
}
