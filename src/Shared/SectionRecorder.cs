namespace FAForever.FileFormats
{
    /// <summary>
    /// Notes where a parser read each part of a file, so that the library can say which bytes hold
    /// what (<c>ScmapParser.ReadSections</c>, <c>ScmParser.ReadSections</c>, <c>ReplayLoader.ReadLayout</c>).
    /// A parser that is given one calls <see cref="Begin"/> and <see cref="End"/> around each part it
    /// reads in order, or <see cref="Add"/> for a part it found by an offset; parts begun inside another
    /// are its children. This file is compiled into each library that uses it (a linked source file), so
    /// the libraries share it without depending on one another.
    /// </summary>
    internal sealed class SectionRecorder
    {
        /// <summary>
        /// The name of a stretch of bytes the parser skipped: between two parts it read, or inside a part
        /// between its children.
        /// </summary>
        public const string NotRead = "(not read)";

        /// <summary>
        /// A recorded part: <see cref="End"/> is the offset of the byte after it.
        /// </summary>
        internal sealed class Node(string name, long offset, string? detail)
        {
            public string Name { get; } = name;

            public long Offset { get; } = offset;

            public long End { get; set; } = offset;

            public string? Detail { get; set; } = detail;

            public List<Node> Children { get; } = [];
        }

        private readonly List<Node> _roots = [];
        private readonly Stack<Node> _open = new Stack<Node>();

        /// <summary>
        /// Starts a part at <paramref name="offset"/>, inside the part that is open, if any.
        /// </summary>
        public void Begin(string name, long offset, string? detail = null)
        {
            Node node = new Node(name, offset, detail);
            Attach(node);
            _open.Push(node);
        }

        /// <summary>
        /// Ends the innermost open part before the byte at <paramref name="offset"/>.
        /// </summary>
        public void End(long offset)
        {
            _open.Pop().End = offset;
        }

        /// <summary>
        /// Records a whole part, inside the part that is open, if any.
        /// </summary>
        public void Add(string name, long offset, long length, string? detail = null)
        {
            Attach(new Node(name, offset, detail) { End = offset + length });
        }

        /// <summary>
        /// Builds the library's records of the parts, in the order of their offsets, with the bytes no part
        /// covers named <see cref="NotRead"/>: between the parts of the file, from 0 to
        /// <paramref name="length"/>, and inside every part that has children.
        /// </summary>
        public IReadOnlyList<TSection> Finish<TSection>(
            long length,
            Func<string, long, long, string?, IReadOnlyList<TSection>, TSection> create)
        {
            return Build(_roots, 0, length, create);
        }

        private void Attach(Node node)
        {
            if (_open.TryPeek(out Node? parent))
            {
                parent.Children.Add(node);
            }
            else
            {
                _roots.Add(node);
            }
        }

        private static IReadOnlyList<TSection> Build<TSection>(
            List<Node> nodes,
            long start,
            long end,
            Func<string, long, long, string?, IReadOnlyList<TSection>, TSection> create)
        {
            List<TSection> sections = new List<TSection>(nodes.Count);
            long position = start;
            foreach (Node node in nodes.OrderBy(node => node.Offset))
            {
                if (node.Offset > position)
                {
                    sections.Add(create(NotRead, position, node.Offset - position, null, []));
                }
                IReadOnlyList<TSection> children = node.Children.Count == 0
                    ? []
                    : Build(node.Children, node.Offset, node.End, create);
                sections.Add(create(node.Name, node.Offset, node.End - node.Offset, node.Detail, children));
                position = Math.Max(position, node.End);
            }
            if (end > position)
            {
                sections.Add(create(NotRead, position, end - position, null, []));
            }
            return sections;
        }
    }
}
