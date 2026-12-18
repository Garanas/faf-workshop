using System.Globalization;

namespace FAForever.Inspect
{
    /// <summary>
    /// A value that a path selected, with the path that leads to it.
    /// </summary>
    internal sealed record ModelMatch(ModelPath Path, object? Value);

    /// <summary>
    /// The path does not lead anywhere in the model; the message says where it stopped and what was there.
    /// </summary>
    internal sealed class ModelPathException(string message) : Exception(message);

    /// <summary>
    /// Follows a <see cref="ModelPath"/> through a model, reading deferred parts on the way.
    /// </summary>
    internal static class ModelNavigator
    {
        /// <summary>
        /// The values the path selects: one for a path of keys and positions, any number for one with a
        /// range, <c>[*]</c> or a filter. A position, range or filter right after a filter, range or
        /// <c>[*]</c> picks from what that selected: <c>userInput[type=IssueCommand][0..9]</c> is the first ten
        /// commands, where <c>decals[*].textures[0]</c> is the first texture of every decal.
        /// </summary>
        /// <exception cref="ModelPathException">A step finds nothing.</exception>
        public static IReadOnlyList<ModelMatch> Select(object? root, ModelPath path)
        {
            List<ModelMatch> current = [new ModelMatch(ModelPath.Root, root)];
            PathStep? previous = null;
            foreach (PathStep step in path.Steps)
            {
                bool previousSelectedSeveral = previous is PathStep.Filter or PathStep.Range or PathStep.All;
                previous = step;
                if (previousSelectedSeveral && step is PathStep.Index or PathStep.Range or PathStep.Filter)
                {
                    current = PickFromSelection(current, step);
                    continue;
                }

                List<ModelMatch> next = new List<ModelMatch>();
                ModelPathException? firstFailure = null;
                foreach (ModelMatch match in current)
                {
                    try
                    {
                        next.AddRange(Apply(match, step));
                    }
                    catch (ModelPathException failure)
                    {
                        // Over several values (props[*].blueprint) a value without the field is
                        // skipped; only when none has it is the step wrong.
                        firstFailure ??= failure;
                    }
                }
                if (next.Count == 0 && firstFailure is not null)
                {
                    throw firstFailure;
                }
                current = next;
            }

            // A part that is read when asked for is read when the path selects it.
            return current
                .Select(match => match.Value is DeferredValue deferred ? match with { Value = deferred.Value } : match)
                .ToList();
        }

        private static List<ModelMatch> PickFromSelection(List<ModelMatch> selection, PathStep step)
        {
            switch (step)
            {
                case PathStep.Index index:
                    if (index.Position >= selection.Count)
                    {
                        throw new ModelPathException(
                            $"The selection holds {Count(selection.Count, "value")}, so there is no [{index.Position}] of it");
                    }
                    return [selection[index.Position]];
                case PathStep.Range range:
                    int last = Math.Min(range.Last ?? int.MaxValue, selection.Count - 1);
                    return selection.Skip(range.First).Take(Math.Max(0, last - range.First + 1)).ToList();
                case PathStep.Filter filter:
                    return selection.Where(match => Matches(match.Value, filter)).ToList();
                default:
                    throw new ArgumentException($"{step} does not pick from a selection", nameof(step));
            }
        }

        private static IEnumerable<ModelMatch> Apply(ModelMatch match, PathStep step)
        {
            ModelNode node = Resolve(match.Value);
            string at = match.Path.Steps.Count == 0 ? "The file" : $"'{match.Path}'";

            switch (step, node)
            {
                case (PathStep.Key key, ModelNode.Mapping mapping):
                    return [Entry(match.Path, mapping, key.Name, at)];

                case (PathStep.Index index, ModelNode.Sequence sequence):
                    if (index.Position >= sequence.Items.Count)
                    {
                        throw new ModelPathException($"{at} has {Count(sequence.Items.Count, "element")}, so there is no [{index.Position}]");
                    }
                    return [new ModelMatch(match.Path.Append(index), sequence.Items[index.Position])];

                case (PathStep.Index index, ModelNode.Mapping mapping):
                    return [Entry(match.Path, mapping, index.Position.ToString(CultureInfo.InvariantCulture), at)];

                case (PathStep.Range range, ModelNode.Sequence sequence):
                    int last = Math.Min(range.Last ?? int.MaxValue, sequence.Items.Count - 1);
                    return Enumerable.Range(range.First, Math.Max(0, last - range.First + 1))
                        .Select(i => new ModelMatch(match.Path.Append(new PathStep.Index(i)), sequence.Items[i]))
                        .ToList();

                case (PathStep.All, ModelNode.Sequence sequence):
                    return Enumerable.Range(0, sequence.Items.Count)
                        .Select(i => new ModelMatch(match.Path.Append(new PathStep.Index(i)), sequence.Items[i]))
                        .ToList();

                case (PathStep.All, ModelNode.Mapping mapping):
                    return mapping.Entries
                        .Select(entry => new ModelMatch(match.Path.Append(new PathStep.Key(entry.Key)), entry.Value))
                        .ToList();

                case (PathStep.Filter filter, ModelNode.Sequence sequence):
                    return Enumerable.Range(0, sequence.Items.Count)
                        .Where(i => Matches(sequence.Items[i], filter))
                        .Select(i => new ModelMatch(match.Path.Append(new PathStep.Index(i)), sequence.Items[i]))
                        .ToList();

                case (PathStep.Filter filter, ModelNode.Mapping mapping):
                    return mapping.Entries
                        .Where(entry => Matches(entry.Value, filter))
                        .Select(entry => new ModelMatch(match.Path.Append(new PathStep.Key(entry.Key)), entry.Value))
                        .ToList();

                default:
                    throw new ModelPathException($"{at} is {Describe(node)}, so '{step.ToString().TrimStart('.')}' does not apply");
            }
        }

        /// <summary>
        /// The value a node stands for, with a deferred part read: navigating into it is asking for it.
        /// </summary>
        private static ModelNode Resolve(object? value) =>
            value is DeferredValue deferred ? ModelNode.Of(deferred.Value) : ModelNode.Of(value);

        private static ModelMatch Entry(ModelPath path, ModelNode.Mapping mapping, string name, string at)
        {
            int index = mapping.Entries.ToList().FindIndex(entry => entry.Key == name);
            if (index < 0)
            {
                index = mapping.Entries.ToList().FindIndex(entry => string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase));
            }
            if (index < 0)
            {
                throw new ModelPathException($"{at} has no '{name}'; it has {KeyList(mapping)}");
            }
            KeyValuePair<string, object?> entry = mapping.Entries[index];
            return new ModelMatch(path.Append(new PathStep.Key(entry.Key)), entry.Value);
        }

        private static bool Matches(object? element, PathStep.Filter filter)
        {
            if (Resolve(element) is not ModelNode.Mapping mapping)
            {
                return false;
            }
            if (string.Equals(filter.Field, "type", StringComparison.OrdinalIgnoreCase)
                && string.Equals(mapping.TypeName, filter.Value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            foreach (KeyValuePair<string, object?> entry in mapping.Entries)
            {
                if (string.Equals(entry.Key, filter.Field, StringComparison.OrdinalIgnoreCase)
                    && ModelNode.Of(entry.Value) is ModelNode.Scalar scalar
                    && string.Equals(ModelNode.PlainText(scalar), filter.Value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string KeyList(ModelNode.Mapping mapping)
        {
            const int shown = 40;
            List<string> keys = mapping.Entries.Select(entry => entry.Key).ToList();
            if (keys.Count == 0)
            {
                return "no entries";
            }
            string list = string.Join(", ", keys.Take(shown));
            return keys.Count > shown ? $"{list}, … ({keys.Count} in all)" : list;
        }

        private static string Describe(ModelNode node) => node switch
        {
            ModelNode.Sequence sequence => $"a list of {Count(sequence.Items.Count, "element")} (select one with [i], [a..b], [*] or [field=value])",
            ModelNode.Mapping => "an object",
            ModelNode.Bytes bytes => $"{Count(bytes.Data.Length, "byte")} of raw data",
            ModelNode.Scalar scalar => $"the value {scalar.Text}",
            _ => "not an object or a list",
        };

        public static string Count(int count, string noun) =>
            count.ToString("N0", CultureInfo.InvariantCulture) + " " + (count == 1 ? noun : noun + "s");
    }
}
