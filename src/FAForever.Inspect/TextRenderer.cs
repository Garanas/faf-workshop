using System.Text;

namespace FAForever.Inspect
{
    /// <summary>
    /// How much of a model to write: <see cref="Depth"/> levels below each selected value, and at most
    /// <see cref="Items"/> elements of a list.
    /// </summary>
    internal sealed record RenderLimits(int Depth, int Items)
    {
        public static RenderLimits None { get; } = new RenderLimits(int.MaxValue, int.MaxValue);
    }

    /// <summary>
    /// Writes selected values as an indented outline, one entry per line, for reading in a terminal.
    /// </summary>
    internal sealed class TextRenderer(TextWriter output, RenderLimits limits, string fileArgument)
    {
        private const int InlineWidth = 100;
        private const int ShownBytes = 16;

        public void Write(IReadOnlyList<ModelMatch> matches, string rootLabel)
        {
            if (matches.Count == 0)
            {
                output.WriteLine("(nothing matches)");
                return;
            }
            foreach (ModelMatch match in matches)
            {
                string label = match.Path.Steps.Count == 0 ? rootLabel : match.Path.ToString();
                WriteEntry(label, match.Path, match.Value, 0, limits.Depth);
            }
        }

        private void WriteEntry(string label, ModelPath path, object? value, int indent, int depthLeft)
        {
            string prefix = new string(' ', indent * 2) + label;
            switch (ModelNode.Of(value))
            {
                case ModelNode.Scalar scalar:
                    output.WriteLine($"{prefix}: {scalar.Text}");
                    break;

                case ModelNode.Bytes bytes:
                    output.WriteLine($"{prefix}: {DescribeBytes(bytes.Data)}");
                    break;

                case ModelNode.Deferred:
                    output.WriteLine($"{prefix}: (not read; read it with: show {fileArgument} {path})");
                    break;

                case ModelNode.Mapping mapping:
                    WriteMapping(prefix, path, mapping, indent, depthLeft);
                    break;

                case ModelNode.Sequence sequence:
                    WriteSequence(prefix, path, sequence, indent, depthLeft);
                    break;
            }
        }

        private void WriteMapping(string prefix, ModelPath path, ModelNode.Mapping mapping, int indent, int depthLeft)
        {
            string type = mapping.TypeName is null ? "" : $" ({mapping.TypeName})";
            if (mapping.Entries.Count == 0)
            {
                output.WriteLine($"{prefix}:{type} {{}}");
                return;
            }
            if (TryInline(mapping) is string inline)
            {
                output.WriteLine($"{prefix}:{type} {inline}");
                return;
            }
            if (depthLeft <= 0)
            {
                output.WriteLine($"{prefix}:{type} {{{ModelNavigator.Count(mapping.Entries.Count, "field")}}}");
                return;
            }

            output.WriteLine($"{prefix}:{type}");
            foreach (KeyValuePair<string, object?> entry in mapping.Entries)
            {
                PathStep step = new PathStep.Key(entry.Key);
                WriteEntry(Label(entry.Key), path.Append(step), entry.Value, indent + 1, depthLeft - 1);
            }
        }

        private void WriteSequence(string prefix, ModelPath path, ModelNode.Sequence sequence, int indent, int depthLeft)
        {
            int count = sequence.Items.Count;
            if (count == 0)
            {
                output.WriteLine($"{prefix}: []");
                return;
            }

            if (sequence.IsNumeric && count > limits.Items)
            {
                output.WriteLine($"{prefix}: {DescribeNumbers(sequence)}");
                return;
            }

            if (TryInline(sequence) is string inline)
            {
                output.WriteLine($"{prefix}: {inline}");
                return;
            }

            if (depthLeft <= 0)
            {
                output.WriteLine($"{prefix}: [{ModelNavigator.Count(count, "element")}]");
                return;
            }

            output.WriteLine($"{prefix}: {ModelNavigator.Count(count, "element")}");
            int shown = Math.Min(count, limits.Items);
            for (int i = 0; i < shown; i++)
            {
                PathStep step = new PathStep.Index(i);
                WriteEntry(step.ToString(), path.Append(step), sequence.Items[i], indent + 1, depthLeft - 1);
            }
            if (shown < count)
            {
                ModelPath rest = path.Append(new PathStep.Range(shown, null));
                output.WriteLine($"{new string(' ', (indent + 1) * 2)}… {(count - shown).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} more: {rest}");
            }
        }

        private static string Label(string key) =>
            PathStep.IsPlainName(key) ? key : new PathStep.Key(key).ToString();

        /// <summary>
        /// A small table of scalars on one line, such as a Lua vector
        /// <c>{[1]: 168.5, [2]: 6.27, [3]: 221.5, type: "VECTOR3"}</c>, or null when it does not fit.
        /// </summary>
        private static string? TryInline(ModelNode.Mapping mapping)
        {
            const int maximumEntries = 6;
            if (mapping.Entries.Count > maximumEntries)
            {
                return null;
            }
            StringBuilder text = new StringBuilder("{");
            foreach (KeyValuePair<string, object?> entry in mapping.Entries)
            {
                if (ModelNode.Of(entry.Value) is not ModelNode.Scalar scalar)
                {
                    return null;
                }
                text.Append(text.Length == 1 ? "" : ", ").Append(Label(entry.Key)).Append(": ").Append(scalar.Text);
                if (text.Length > InlineWidth)
                {
                    return null;
                }
            }
            return text.Append('}').ToString();
        }

        /// <summary>
        /// A short list of scalars on one line, such as <c>[1, 2, 3]</c>, or null when it does not fit.
        /// </summary>
        private string? TryInline(ModelNode.Sequence sequence)
        {
            if (sequence.Items.Count > limits.Items)
            {
                return null;
            }
            StringBuilder text = new StringBuilder("[");
            for (int i = 0; i < sequence.Items.Count; i++)
            {
                if (ModelNode.Of(sequence.Items[i]) is not ModelNode.Scalar scalar)
                {
                    return null;
                }
                text.Append(i == 0 ? "" : ", ").Append(scalar.Text);
                if (text.Length > InlineWidth)
                {
                    return null;
                }
            }
            return text.Append(']').ToString();
        }

        public static string DescribeBytes(byte[] data)
        {
            ReadOnlySpan<byte> start = data.AsSpan(0, Math.Min(ShownBytes, data.Length));
            string hex = Convert.ToHexString(start).ToLowerInvariant();
            string spaced = string.Join(' ', Enumerable.Range(0, start.Length).Select(i => hex.Substring(i * 2, 2)));
            string ascii = new string(start.ToArray().Select(b => b is >= 0x20 and < 0x7f ? (char)b : '.').ToArray());
            string more = data.Length > ShownBytes ? " …" : "";
            return $"{ModelNavigator.Count(data.Length, "byte")}: {spaced}{more} |{ascii}|";
        }

        public static (double Minimum, double Maximum) Range(ModelNode.Sequence sequence)
        {
            double minimum = double.PositiveInfinity;
            double maximum = double.NegativeInfinity;
            foreach (object? item in sequence.Items)
            {
                double value = Convert.ToDouble(item, System.Globalization.CultureInfo.InvariantCulture);
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }
            return (minimum, maximum);
        }

        private string DescribeNumbers(ModelNode.Sequence sequence)
        {
            (double minimum, double maximum) = Range(sequence);
            int shown = Math.Min(sequence.Items.Count, Math.Max(limits.Items, 0));
            string first = string.Join(", ", Enumerable.Range(0, shown).Select(i => ModelNode.FormatNumber(sequence.Items[i]!)));
            return $"{sequence.ElementTypeName}[{sequence.Items.Count}], min {ModelNode.FormatNumber(minimum)}, "
                + $"max {ModelNode.FormatNumber(maximum)}: [{first}, …]";
        }
    }
}
