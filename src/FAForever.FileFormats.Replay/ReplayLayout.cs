namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// Where each part of a replay lies, as <see cref="ReplayLoader.ReadLayout"/> finds it: once in the
    /// file, once in the replay stream the game recorded.
    /// </summary>
    /// <param name="File">The parts of the file: the metadata line and the compressed body of a
    /// <c>.fafreplay</c>, or the stream itself for a <c>.scfareplay</c>. Offsets count from the file's first byte.</param>
    /// <param name="Stream">The parts of the replay stream: the <c>header</c>, with the parts
    /// <see cref="ReplayHeader"/> is read from as its children, and the <c>body</c>, with a child per
    /// message. Offsets count from the stream's first byte, which for a <c>.fafreplay</c> is the first byte
    /// after decompression.</param>
    public sealed record ReplayLayout(IReadOnlyList<ReplaySection> File, IReadOnlyList<ReplaySection> Stream);

    /// <summary>
    /// A part of a replay and where it lies.
    /// </summary>
    /// <param name="Name">The property of <see cref="ReplayHeader"/> the part is read into, in camel case
    /// (<c>mapPath</c>, <c>armies</c>), or what the bytes are (<c>metadata</c>, <c>lineBreak</c>); inside a
    /// list, the position of an element (<c>[3]</c>) or <c>count</c>; <c>(not read)</c> for bytes the reader
    /// skips.</param>
    /// <param name="Offset">The first byte of the part, counted from the start of the file or the stream
    /// (see <see cref="ReplayLayout"/>).</param>
    /// <param name="Length">The size of the part, in bytes.</param>
    /// <param name="Detail">What the bytes hold when the name does not say; for a message its type, and the
    /// tick (ten per second) and source it belongs to. Null otherwise.</param>
    /// <param name="Children">The parts inside this one, in order, covering it from its first byte to its
    /// last; empty when it is not divided further.</param>
    public sealed record ReplaySection(
        string Name,
        long Offset,
        long Length,
        string? Detail,
        IReadOnlyList<ReplaySection> Children);
}
