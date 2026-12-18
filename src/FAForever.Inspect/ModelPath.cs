using System.Globalization;

namespace FAForever.Inspect
{
    /// <summary>
    /// One step of a <see cref="ModelPath"/>.
    /// </summary>
    internal abstract record PathStep
    {
        /// <summary>
        /// A field of an object or a key of a table, matched without regard to case: <c>skybox</c>,
        /// <c>['/maps/x']</c>.
        /// </summary>
        public sealed record Key(string Name) : PathStep
        {
            public override string ToString() => IsPlainName(Name)
                ? "." + Name
                : Name.Length > 0 && Name.All(char.IsAsciiDigit) ? $"[{Name}]" : $"['{Name}']";
        }

        /// <summary>
        /// One element of a list by its position, counted from 0: <c>[3]</c>. On a table (Lua) it is
        /// the key with that number, so <c>Weapon[1]</c> is a unit's first weapon, as in Lua.
        /// </summary>
        public sealed record Index(int Position) : PathStep
        {
            public override string ToString() => $"[{Position}]";
        }

        /// <summary>
        /// The elements of a list from <see cref="First"/> to <see cref="Last"/>, both included:
        /// <c>[2..5]</c>; <c>[2..]</c> runs to the end.
        /// </summary>
        public sealed record Range(int First, int? Last) : PathStep
        {
            public override string ToString() => $"[{First}..{Last}]";
        }

        /// <summary>
        /// Every element of a list or every entry of an object or table: <c>[*]</c>.
        /// </summary>
        public sealed record All : PathStep
        {
            public override string ToString() => "[*]";
        }

        /// <summary>
        /// The elements whose field <see cref="Field"/> reads as <see cref="Value"/>, without regard
        /// to case: <c>[sourceId=1]</c>; the field <c>type</c> also matches the name of the
        /// element's own type (<c>[type=IssueCommand]</c>).
        /// </summary>
        public sealed record Filter(string Field, string Value) : PathStep
        {
            public override string ToString() => $"[{Field}={Value}]";
        }

        /// <summary>
        /// Whether a key can be written after a dot, without brackets and quotes. A number cannot: the
        /// positional keys of a Lua table are written <c>[1]</c>, which selects them too.
        /// </summary>
        public static bool IsPlainName(string name) =>
            name.Length > 0
            && !char.IsDigit(name[0])
            && name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-');
    }

    /// <summary>
    /// A path into a model, such as <c>skybox.planets[0].texture</c> or <c>body.userInput[100..120]</c>:
    /// keys separated by dots, each followed by selectors in brackets. An empty path is the whole model.
    /// </summary>
    internal sealed record ModelPath(IReadOnlyList<PathStep> Steps)
    {
        public static ModelPath Root { get; } = new ModelPath([]);

        /// <summary>
        /// Reads a path as typed on the command line.
        /// </summary>
        /// <exception cref="FormatException">The text is not a path.</exception>
        public static ModelPath Parse(string? text)
        {
            List<PathStep> steps = new List<PathStep>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return new ModelPath(steps);
            }

            int position = 0;
            while (position < text.Length)
            {
                char c = text[position];
                if (c == '.')
                {
                    position++;
                    continue;
                }
                if (c == '[')
                {
                    int close = FindClosingBracket(text, position);
                    steps.Add(ParseSelector(text[(position + 1)..close]));
                    position = close + 1;
                    continue;
                }

                int end = text.IndexOfAny(['.', '['], position);
                if (end < 0)
                {
                    end = text.Length;
                }
                steps.Add(new PathStep.Key(text[position..end]));
                position = end;
            }
            return new ModelPath(steps);
        }

        public ModelPath Append(PathStep step) => new ModelPath([.. Steps, step]);

        public override string ToString()
        {
            string text = string.Concat(Steps.Select(step => step.ToString()));
            return text.StartsWith('.') ? text[1..] : text;
        }

        private static int FindClosingBracket(string text, int open)
        {
            char? quote = null;
            for (int i = open + 1; i < text.Length; i++)
            {
                char c = text[i];
                if (quote is not null)
                {
                    if (c == quote)
                    {
                        quote = null;
                    }
                }
                else if (c is '\'' or '"')
                {
                    quote = c;
                }
                else if (c == ']')
                {
                    return i;
                }
            }
            throw new FormatException($"The bracket at position {open + 1} of the path '{text}' is not closed");
        }

        private static PathStep ParseSelector(string selector)
        {
            string trimmed = selector.Trim();
            if (trimmed == "*")
            {
                return new PathStep.All();
            }
            if (trimmed.Length >= 2 && trimmed[0] is '\'' or '"' && trimmed[^1] == trimmed[0])
            {
                return new PathStep.Key(trimmed[1..^1]);
            }
            if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return new PathStep.Index(index);
            }

            int dots = trimmed.IndexOf("..", StringComparison.Ordinal);
            if (dots >= 0
                && int.TryParse(trimmed[..dots], NumberStyles.None, CultureInfo.InvariantCulture, out int first))
            {
                string rest = trimmed[(dots + 2)..];
                if (rest.Length == 0)
                {
                    return new PathStep.Range(first, null);
                }
                if (int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int last) && last >= first)
                {
                    return new PathStep.Range(first, last);
                }
            }

            int equals = trimmed.IndexOf('=');
            if (equals > 0)
            {
                string value = trimmed[(equals + 1)..].Trim();
                if (value.Length >= 2 && value[0] is '\'' or '"' && value[^1] == value[0])
                {
                    value = value[1..^1];
                }
                return new PathStep.Filter(trimmed[..equals].Trim(), value);
            }

            return new PathStep.Key(trimmed);
        }
    }
}
