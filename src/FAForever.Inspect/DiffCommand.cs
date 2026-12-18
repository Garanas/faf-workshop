using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace FAForever.Inspect
{
    /// <summary>
    /// One difference between two files: where, what kind (<c>changed</c>, <c>only in a</c>,
    /// <c>only in b</c>, or <c>differs</c> with a sentence about both in <see cref="A"/>), and the two
    /// sides as text (null for a side that has nothing there).
    /// </summary>
    internal sealed record Difference(string Path, string Change, string? A, string? B);

    /// <summary>
    /// The <c>diff</c> verb: what differs between two files of one format, field by field as the library
    /// reads them, or with <c>--layout</c> part by part in their bytes.
    /// </summary>
    internal static class DiffCommand
    {
        /// <summary>
        /// The elements of a numeric list that differ are summarised past this many: a heightmap has
        /// tens of thousands.
        /// </summary>
        private const int NumbersListed = 5;

        /// <summary>
        /// Writes the differences, at most <see cref="DiffOptions.Items"/> of them.
        /// </summary>
        /// <returns>The exit code: 0 when it compared (whether or not the files differ), 1 when a file or the
        /// path is wrong.</returns>
        public static int Run(DiffOptions options, TextWriter output, TextWriter errors)
        {
            try
            {
                List<Difference> differences = options.Layout ? CompareLayouts(options) : CompareModels(options);
                int shown = options.All ? differences.Count : Math.Min(differences.Count, options.Items);
                if (options.Json)
                {
                    WriteJson(output, differences, shown);
                }
                else
                {
                    WriteText(output, differences, shown, options);
                }
                return 0;
            }
            catch (Exception failure) when (failure is InspectException or ModelPathException or FormatException)
            {
                errors.WriteLine(failure.Message);
                return 1;
            }
        }

        private static List<Difference> CompareModels(DiffOptions options)
        {
            ModelPath path = ModelPath.Parse(options.Path);
            object a = InspectedFile.Open(options.A, options.Format);
            object b = InspectedFile.Open(options.B, options.Format);
            IReadOnlyList<ModelMatch> inA = ModelNavigator.Select(a, path);
            IReadOnlyList<ModelMatch> inB = ModelNavigator.Select(b, path);

            ModelComparer comparer = new ModelComparer(options.Tolerance);
            for (int i = 0; i < Math.Max(inA.Count, inB.Count); i++)
            {
                if (i >= inA.Count)
                {
                    comparer.Add(inB[i].Path.ToString(), "only in b", null, Summary(inB[i].Value));
                }
                else if (i >= inB.Count)
                {
                    comparer.Add(inA[i].Path.ToString(), "only in a", Summary(inA[i].Value), null);
                }
                else
                {
                    comparer.Compare(inA[i].Path.ToString(), inA[i].Value, inB[i].Value);
                }
            }
            return comparer.Differences;
        }

        /// <summary>
        /// Compares the innermost parts of the two layouts with the same path: their bytes, and parts only one
        /// file has. Two files that read the same can differ here, in padding or in how a writer wrote a value.
        /// </summary>
        private static List<Difference> CompareLayouts(DiffOptions options)
        {
            IReadOnlyList<LayoutSpace> spacesA = FileLayout.Read(options.A, options.Format, allowText: true);
            IReadOnlyList<LayoutSpace> spacesB = FileLayout.Read(options.B, options.Format, allowText: true);
            Dictionary<string, (LayoutSpace Space, LayoutSection Section)> partsA = Parts(spacesA, options.Path);
            Dictionary<string, (LayoutSpace Space, LayoutSection Section)> partsB = Parts(spacesB, options.Path);

            List<Difference> differences = [];
            foreach ((string path, (LayoutSpace spaceA, LayoutSection sectionA)) in partsA)
            {
                if (!partsB.TryGetValue(path, out (LayoutSpace Space, LayoutSection Section) b))
                {
                    differences.Add(new Difference(path, "only in a", Where(sectionA), null));
                    continue;
                }
                ReadOnlySpan<byte> bytesA = spaceA.Bytes.AsSpan((int)sectionA.Offset, (int)sectionA.Length);
                ReadOnlySpan<byte> bytesB = b.Space.Bytes.AsSpan((int)b.Section.Offset, (int)b.Section.Length);
                if (!bytesA.SequenceEqual(bytesB))
                {
                    int first = bytesA.CommonPrefixLength(bytesB);
                    string where = sectionA.Offset == b.Section.Offset
                        ? $"at {HexCommand.Hex(sectionA.Offset)}"
                        : $"at {HexCommand.Hex(sectionA.Offset)} in a and {HexCommand.Hex(b.Section.Offset)} in b";
                    string size = bytesA.Length == bytesB.Length
                        ? $"{HexCommand.Count(bytesA.Length)} bytes"
                        : $"{HexCommand.Count(bytesA.Length)} → {HexCommand.Count(bytesB.Length)} bytes";
                    differences.Add(new Difference(path, "differs",
                        $"{size} {where}, from byte {first}: {Preview(bytesA, first)} → {Preview(bytesB, first)}", null));
                }
            }
            foreach ((string path, (LayoutSpace _, LayoutSection sectionB)) in partsB)
            {
                if (!partsA.ContainsKey(path))
                {
                    differences.Add(new Difference(path, "only in b", null, Where(sectionB)));
                }
            }
            return differences;
        }

        /// <summary>
        /// The innermost parts under the path, by their path; a name that repeats at one level (two
        /// stretches <c>(not read)</c>) gets the number of its occurrence, <c>(not read)#2</c>.
        /// </summary>
        private static Dictionary<string, (LayoutSpace, LayoutSection)> Parts(IReadOnlyList<LayoutSpace> spaces, string? path)
        {
            Dictionary<string, (LayoutSpace, LayoutSection)> parts = new Dictionary<string, (LayoutSpace, LayoutSection)>();
            IReadOnlyList<LayoutMatch> matches = LayoutCommand.Select(spaces, ModelPath.Parse(path));
            foreach (LayoutMatch match in matches)
            {
                if (match.Section is { Children.Count: 0 })
                {
                    parts[match.Path] = (match.Space, match.Section);
                    continue;
                }
                Collect(match.Space, match.Children, match.Path, parts);
            }
            return parts;
        }

        private static void Collect(
            LayoutSpace space, IReadOnlyList<LayoutSection> sections, string prefix, Dictionary<string, (LayoutSpace, LayoutSection)> parts)
        {
            Dictionary<string, int> seen = new Dictionary<string, int>();
            foreach (LayoutSection section in sections)
            {
                int occurrence = seen[section.Name] = seen.GetValueOrDefault(section.Name) + 1;
                string name = occurrence == 1 ? section.Name : $"{section.Name}#{occurrence}";
                string path = SectionPaths.Join(prefix, name);
                if (section.Children.Count == 0)
                {
                    parts[path] = (space, section);
                }
                else
                {
                    Collect(space, section.Children, path, parts);
                }
            }
        }

        private static string Where(LayoutSection section) =>
            $"{HexCommand.Hex(section.Offset)}, {HexCommand.Count(section.Length)} bytes";

        private static string Preview(ReadOnlySpan<byte> bytes, int from)
        {
            ReadOnlySpan<byte> shown = bytes[Math.Min(from, bytes.Length)..];
            shown = shown[..Math.Min(shown.Length, 8)];
            return shown.IsEmpty ? "(ends)" : Convert.ToHexStringLower(shown) + (bytes.Length - from > 8 ? "…" : "");
        }

        /// <summary>
        /// A value on one line, for a side that only one file has.
        /// </summary>
        internal static string Summary(object? value) => ModelNode.Of(value) switch
        {
            ModelNode.Scalar scalar => scalar.Text,
            ModelNode.Bytes bytes => $"{HexCommand.Count(bytes.Data.Length)} bytes",
            ModelNode.Mapping mapping => mapping.TypeName is null
                ? $"{{{ModelNavigator.Count(mapping.Entries.Count, "field")}}}"
                : $"({mapping.TypeName}) {{{ModelNavigator.Count(mapping.Entries.Count, "field")}}}",
            ModelNode.Sequence sequence => $"[{ModelNavigator.Count(sequence.Items.Count, "element")}]",
            ModelNode.Deferred => "(not read)",
            _ => "?",
        };

        private static void WriteText(TextWriter output, List<Difference> differences, int shown, DiffOptions options)
        {
            string a = Path.GetFileName(options.A);
            string b = Path.GetFileName(options.B);
            if (a == b)
            {
                (a, b) = (options.A, options.B);
            }
            if (differences.Count == 0)
            {
                output.WriteLine($"No differences between {a} and {b}{(options.Layout ? " in their bytes" : "")}");
                return;
            }

            output.WriteLine($"{HexCommand.Count(differences.Count)} {(differences.Count == 1 ? "difference" : "differences")}"
                + $" between {a} (a) and {b} (b){(options.Layout ? " in their bytes" : "")}:");
            foreach (Difference difference in differences.Take(shown))
            {
                string line = difference.Change switch
                {
                    "changed" => $"{difference.A} → {difference.B}",
                    "only in a" => $"only in a: {difference.A}",
                    "only in b" => $"only in b: {difference.B}",
                    _ => difference.A ?? "",
                };
                output.WriteLine($"  {difference.Path}: {line}");
            }
            if (shown < differences.Count)
            {
                output.WriteLine($"  … {HexCommand.Count(differences.Count - shown)} more (--items or --all, or a path to narrow it down)");
            }
        }

        private static void WriteJson(TextWriter output, List<Difference> differences, int shown)
        {
            using MemoryStream json = new MemoryStream();
            using (Utf8JsonWriter writer = new Utf8JsonWriter(json, InspectorJson.WriterOptions))
            {
                writer.WriteStartObject();
                writer.WriteNumber("count", differences.Count);
                writer.WritePropertyName("differences");
                writer.WriteStartArray();
                foreach (Difference difference in differences.Take(shown))
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", difference.Path);
                    writer.WriteString("change", difference.Change);
                    if (difference.A is not null)
                    {
                        writer.WriteString(difference.Change == "differs" ? "description" : "a", difference.A);
                    }
                    if (difference.B is not null)
                    {
                        writer.WriteString("b", difference.B);
                    }
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            output.WriteLine(Encoding.UTF8.GetString(json.ToArray()));
        }

        /// <summary>
        /// Walks two models side by side, as <c>show</c> sees them, and collects where they differ.
        /// </summary>
        private sealed class ModelComparer(double tolerance)
        {
            public List<Difference> Differences { get; } = [];

            public void Add(string path, string change, string? a, string? b) => Differences.Add(new Difference(path, change, a, b));

            public void Compare(string path, object? a, object? b)
            {
                ModelNode nodeA = Loaded(ModelNode.Of(a));
                ModelNode nodeB = Loaded(ModelNode.Of(b));
                switch (nodeA, nodeB)
                {
                    case (ModelNode.Scalar scalarA, ModelNode.Scalar scalarB):
                        if (!ScalarsEqual(scalarA.JsonValue, scalarB.JsonValue) && scalarA.Text != scalarB.Text)
                        {
                            Add(path, "changed", scalarA.Text, scalarB.Text);
                        }
                        break;

                    case (ModelNode.Bytes bytesA, ModelNode.Bytes bytesB):
                        CompareBytes(path, bytesA.Data, bytesB.Data);
                        break;

                    case (ModelNode.Mapping mappingA, ModelNode.Mapping mappingB):
                        if (mappingA.TypeName != mappingB.TypeName)
                        {
                            Add(path, "changed", Summary(a), Summary(b));
                            break;
                        }
                        CompareMappings(path, mappingA, mappingB);
                        break;

                    case (ModelNode.Sequence sequenceA, ModelNode.Sequence sequenceB):
                        if (sequenceA.IsNumeric && sequenceB.IsNumeric)
                        {
                            CompareNumbers(path, sequenceA.Items, sequenceB.Items);
                        }
                        else
                        {
                            CompareSequences(path, sequenceA.Items, sequenceB.Items);
                        }
                        break;

                    default:
                        Add(path, "changed", Summary(a), Summary(b));
                        break;
                }
            }

            private static ModelNode Loaded(ModelNode node) =>
                node is ModelNode.Deferred deferred ? Loaded(ModelNode.Of(deferred.Value.Value)) : node;

            private void CompareMappings(string path, ModelNode.Mapping a, ModelNode.Mapping b)
            {
                Dictionary<string, object?> entriesB = new Dictionary<string, object?>();
                foreach (KeyValuePair<string, object?> entry in b.Entries)
                {
                    entriesB[entry.Key] = entry.Value;
                }
                HashSet<string> keysA = [];
                foreach (KeyValuePair<string, object?> entry in a.Entries)
                {
                    keysA.Add(entry.Key);
                    string child = Child(path, entry.Key);
                    if (entriesB.TryGetValue(entry.Key, out object? valueB))
                    {
                        Compare(child, entry.Value, valueB);
                    }
                    else
                    {
                        Add(child, "only in a", Summary(entry.Value), null);
                    }
                }
                foreach (KeyValuePair<string, object?> entry in b.Entries.Where(entry => !keysA.Contains(entry.Key)))
                {
                    Add(Child(path, entry.Key), "only in b", null, Summary(entry.Value));
                }
            }

            private void CompareSequences(string path, IList a, IList b)
            {
                if (a.Count != b.Count)
                {
                    Add(path, "changed", ModelNavigator.Count(a.Count, "element"), ModelNavigator.Count(b.Count, "element"));
                }
                for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
                {
                    string child = $"{path}[{i}]";
                    if (i >= a.Count)
                    {
                        Add(child, "only in b", null, Summary(b[i]));
                    }
                    else if (i >= b.Count)
                    {
                        Add(child, "only in a", Summary(a[i]), null);
                    }
                    else
                    {
                        Compare(child, a[i], b[i]);
                    }
                }
            }

            /// <summary>
            /// Compares two lists of numbers element by element and reports them as one difference when many
            /// differ: how many, the first few, and the largest difference.
            /// </summary>
            private void CompareNumbers(string path, IList a, IList b)
            {
                if (a.Count != b.Count)
                {
                    Add(path, "changed", ModelNavigator.Count(a.Count, "element"), ModelNavigator.Count(b.Count, "element"));
                }
                List<int> differing = [];
                double largest = 0;
                for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
                {
                    double x = Convert.ToDouble(a[i], CultureInfo.InvariantCulture);
                    double y = Convert.ToDouble(b[i], CultureInfo.InvariantCulture);
                    if (Math.Abs(x - y) > tolerance || double.IsNaN(x) != double.IsNaN(y))
                    {
                        differing.Add(i);
                        largest = Math.Max(largest, Math.Abs(x - y));
                    }
                }
                if (differing.Count <= NumbersListed)
                {
                    foreach (int i in differing)
                    {
                        Add($"{path}[{i}]", "changed", ModelNode.FormatNumber(a[i]!), ModelNode.FormatNumber(b[i]!));
                    }
                    return;
                }
                string first = string.Join(", ", differing.Take(NumbersListed)
                    .Select(i => $"[{i}] {ModelNode.FormatNumber(a[i]!)} → {ModelNode.FormatNumber(b[i]!)}"));
                Add(path, "differs",
                    $"{HexCommand.Count(differing.Count)} of {HexCommand.Count(Math.Min(a.Count, b.Count))} elements differ, "
                    + $"by at most {largest.ToString(CultureInfo.InvariantCulture)}: {first}, …", null);
            }

            private void CompareBytes(string path, byte[] a, byte[] b)
            {
                if (a.AsSpan().SequenceEqual(b))
                {
                    return;
                }
                int first = a.AsSpan().CommonPrefixLength(b);
                int differing = 0;
                for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                {
                    differing += a[i] != b[i] ? 1 : 0;
                }
                Add(path, "differs", a.Length == b.Length
                    ? $"{HexCommand.Count(differing)} of {HexCommand.Count(a.Length)} bytes differ, the first at byte {first}"
                    : $"{HexCommand.Count(a.Length)} → {HexCommand.Count(b.Length)} bytes, the first difference at byte {first}", null);
            }

            private bool ScalarsEqual(object? a, object? b)
            {
                if (a is float[] vectorA && b is float[] vectorB)
                {
                    return vectorA.Length == vectorB.Length && vectorA.Zip(vectorB).All(pair => Math.Abs(pair.First - pair.Second) <= tolerance);
                }
                if (a is float[][] matrixA && b is float[][] matrixB)
                {
                    return matrixA.Length == matrixB.Length && matrixA.Zip(matrixB).All(pair => ScalarsEqual(pair.First, pair.Second));
                }
                if (IsNumber(a) && IsNumber(b))
                {
                    double x = Convert.ToDouble(a, CultureInfo.InvariantCulture);
                    double y = Convert.ToDouble(b, CultureInfo.InvariantCulture);
                    return Math.Abs(x - y) <= tolerance || x.Equals(y);
                }
                return Equals(a, b);
            }

            private static bool IsNumber(object? value) =>
                value is float or double or decimal or byte or sbyte or short or ushort or int or uint or long or ulong;

            private static string Child(string path, string key)
            {
                string step = new ModelPath([new PathStep.Key(key)]).ToString();
                return path.Length == 0 ? step : step.StartsWith('[') ? path + step : path + "." + step;
            }
        }
    }
}
