namespace FAForever.FileFormats.Map
{
    /// <summary>
    /// A part of a map file and where it lies, as <see cref="ScmapParser.ReadSections"/> finds it.
    /// </summary>
    /// <param name="Name">The property of <see cref="Scmap"/> the part is read into, in camel case
    /// (<c>heightmap</c>, <c>skybox</c>); inside a list, the position of an element (<c>[3]</c>) or
    /// <c>count</c> for the number of elements before them; <c>(not read)</c> for bytes the parser skips.</param>
    /// <param name="Offset">The first byte of the part, counted from the start of the file.</param>
    /// <param name="Length">The size of the part, in bytes.</param>
    /// <param name="Detail">What the bytes hold when the name does not say, such as
    /// "its length, then a DDS image"; null otherwise.</param>
    /// <param name="Children">The parts inside this one, in file order, covering it from its first byte to
    /// its last; empty when it is not divided further.</param>
    public sealed record ScmapSection(
        string Name,
        int Offset,
        int Length,
        string? Detail,
        IReadOnlyList<ScmapSection> Children);
}
