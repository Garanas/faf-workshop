using System.Buffers.Binary;
using System.Globalization;
using FAForever.FileFormats.Map;
using FAForever.FileFormats.Mesh;
using FAForever.FileFormats.Replay;

namespace FAForever.Inspect
{
    /// <summary>
    /// A part of a file and where it lies, whichever library found it.
    /// </summary>
    /// <param name="Name">The part's name: the property it is read into, the position of a list's element
    /// (<c>[3]</c>), or <c>(not read)</c> for bytes the reader skips.</param>
    /// <param name="Offset">The first byte of the part, in the space of its <see cref="LayoutSpace"/>.</param>
    /// <param name="Length">The size of the part, in bytes.</param>
    /// <param name="Detail">What the bytes hold when the name does not say; null otherwise.</param>
    /// <param name="Children">The parts inside this one, covering it from its first byte to its last.</param>
    internal sealed record LayoutSection(
        string Name,
        long Offset,
        long Length,
        string? Detail,
        IReadOnlyList<LayoutSection> Children)
    {
        public static LayoutSection From(ScmapSection section) => new LayoutSection(
            section.Name, section.Offset, section.Length, section.Detail, section.Children.Select(From).ToList());

        public static LayoutSection From(ScmSection section) => new LayoutSection(
            section.Name, section.Offset, section.Length, section.Detail, section.Children.Select(From).ToList());

        public static LayoutSection From(ReplaySection section) => new LayoutSection(
            section.Name, section.Offset, section.Length, section.Detail, section.Children.Select(From).ToList());
    }

    /// <summary>
    /// The parts of a file in one space of offsets: the file itself, or for a FAF replay also the
    /// decompressed replay stream.
    /// </summary>
    /// <param name="Name">The space's name: <c>file</c>, or <c>stream</c> for a replay's stream.</param>
    /// <param name="Description">What the offsets count from.</param>
    /// <param name="Sections">The parts, in order, from the first byte to the last.</param>
    /// <param name="Bytes">The bytes the offsets count in: the file, or a replay's decompressed stream.</param>
    internal sealed record LayoutSpace(string Name, string Description, IReadOnlyList<LayoutSection> Sections, byte[] Bytes);

    /// <summary>
    /// Reads where each part of a file lies, with the libraries' own readers.
    /// </summary>
    internal static class FileLayout
    {
        /// <summary>
        /// The spaces of a file: one for a map, a mesh or an archive, two for a replay (the file and the stream).
        /// </summary>
        /// <param name="allowText">Whether a text file (Lua, a blueprint) is read as one part named
        /// <c>text</c>, for the verbs that work on bytes; <c>layout</c> refuses it.</param>
        /// <exception cref="InspectException">The file is missing, not in the format, or text.</exception>
        public static IReadOnlyList<LayoutSpace> Read(string argument, FileFormat? format, bool allowText = false)
        {
            (string name, byte[] bytes) = InspectedFile.ReadBytes(argument);
            FileFormat chosen = format ?? InspectedFile.Detect(name, bytes);
            try
            {
                return chosen switch
                {
                    FileFormat.Scmap => [InFile(ScmapParser.ReadSections(bytes).Select(LayoutSection.From), bytes)],
                    FileFormat.Scm => [InFile(ScmParser.ReadSections(bytes).Select(LayoutSection.From), bytes)],
                    FileFormat.Replay => ReadReplay(bytes),
                    FileFormat.Zip => [InFile(ReadZip(bytes), bytes)],
                    FileFormat.Lua when allowText => [InFile([new LayoutSection("text", 0, bytes.Length, "Lua source", [])], bytes)],
                    FileFormat.Lua => throw new InspectException(
                        $"{name} is text: layout reads the binary formats (.scmap, .scm, replays, .zip); use show"),
                    _ => throw new InspectException($"Unknown format {chosen}"),
                };
            }
            catch (Exception failure) when (failure is not InspectException)
            {
                throw new InspectException($"{name} is not a readable {chosen} file: {failure.Message}", failure);
            }
        }

        private static LayoutSpace InFile(IEnumerable<LayoutSection> sections, byte[] bytes) =>
            new LayoutSpace("file", "offsets from the first byte of the file", sections.ToList(), bytes);

        private static IReadOnlyList<LayoutSpace> ReadReplay(byte[] bytes)
        {
            ReplayLayout layout = ReplayLoader.ReadLayout(new MemoryStream(bytes));
            bool compressed = bytes.Length > 0 && bytes[0] == (byte)'{';
            return
            [
                InFile(layout.File.Select(LayoutSection.From), bytes),
                new LayoutSpace(
                    "stream",
                    compressed ? "offsets from the first byte of the decompressed body" : "the file itself",
                    layout.Stream.Select(LayoutSection.From).ToList(),
                    compressed ? Decompress(bytes) : bytes),
            ];
        }

        /// <summary>
        /// The replay stream of a FAF replay, decompressed by the loader's first stages.
        /// </summary>
        private static byte[] Decompress(byte[] bytes)
        {
            ReplayLoadingStage stage = ReplayLoader.ProcessReplayStage(
                new ReplayLoadingStage.NotStarted(new MemoryStream(bytes)));
            stage = ReplayLoader.ProcessReplayStage((ReplayLoadingStage.WithMetadata)stage);
            return ((ReplayLoadingStage.Decompressed)stage).Stream.ToArray();
        }

        /// <summary>
        /// The parts of a zip archive: each file's local header and compressed data, the directory and
        /// the end record (<see cref="MapArchive"/> reads the directory).
        /// </summary>
        private static IEnumerable<LayoutSection> ReadZip(byte[] bytes)
        {
            int tailOffset = Math.Max(0, bytes.Length - MapArchive.TailLength);
            (long directoryOffset, long directoryLength) = MapArchive.FindDirectory(bytes.AsSpan(tailOffset), tailOffset);
            IReadOnlyList<MapArchiveEntry> entries = MapArchive.ReadDirectory(
                bytes.AsSpan((int)directoryOffset, (int)directoryLength));

            List<LayoutSection> sections = new List<LayoutSection>();
            foreach (MapArchiveEntry entry in entries.OrderBy(entry => entry.LocalHeaderOffset))
            {
                // A local header is 30 bytes, then the name and an extra field whose lengths it holds at
                // bytes 26 and 28; it may differ from the directory's copy, so it is read here.
                const int localHeaderSize = 30;
                int start = (int)entry.LocalHeaderOffset;
                int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 26));
                int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 28));
                int headerLength = localHeaderSize + nameLength + extraLength;
                string method = entry.Method switch { 0 => "stored", 8 => "deflated", _ => $"method {entry.Method}" };
                sections.Add(new LayoutSection(
                    entry.Name,
                    start,
                    headerLength + entry.CompressedSize,
                    string.Create(CultureInfo.InvariantCulture, $"{entry.UncompressedSize:N0} bytes, {method}"),
                    [
                        new LayoutSection("localHeader", start, headerLength, null, []),
                        new LayoutSection("data", start + headerLength, entry.CompressedSize, null, []),
                    ]));
            }

            sections.Add(new LayoutSection("directory", directoryOffset, directoryLength,
                $"{entries.Count} entries", []));
            long endRecord = directoryOffset + directoryLength;
            sections.Add(new LayoutSection("endOfDirectory", endRecord, bytes.Length - endRecord,
                "the end record and the archive's comment", []));
            return WithGaps(sections, bytes.Length);
        }

        /// <summary>
        /// The sections in order with the bytes between them named <c>(not read)</c>, such as a data
        /// descriptor after a file's data.
        /// </summary>
        private static List<LayoutSection> WithGaps(List<LayoutSection> sections, long length)
        {
            List<LayoutSection> result = new List<LayoutSection>();
            long position = 0;
            foreach (LayoutSection section in sections.OrderBy(section => section.Offset))
            {
                if (section.Offset > position)
                {
                    result.Add(new LayoutSection("(not read)", position, section.Offset - position, null, []));
                }
                result.Add(section);
                position = Math.Max(position, section.Offset + section.Length);
            }
            if (length > position)
            {
                result.Add(new LayoutSection("(not read)", position, length - position, null, []));
            }
            return result;
        }
    }
}
