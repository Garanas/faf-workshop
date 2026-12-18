namespace FAForever.FileFormats.Mesh
{
    /// <summary>
    /// A part of a mesh file and where it lies, as <see cref="ScmParser.ReadSections"/> finds it.
    /// </summary>
    /// <param name="Name">The property of <see cref="Scm"/> the part is read into, in camel case
    /// (<c>bones</c>, <c>vertices</c>), or <c>header</c> and <c>boneNames</c>; inside a list, the position of
    /// an element (<c>[3]</c>); <c>(not read)</c> for bytes the parser skips.</param>
    /// <param name="Offset">The first byte of the part, counted from the start of the file.</param>
    /// <param name="Length">The size of the part, in bytes.</param>
    /// <param name="Detail">What the bytes hold when the name does not say, such as
    /// "TRIS, 1114 triangles"; null otherwise.</param>
    /// <param name="Children">The parts inside this one, in file order, covering it from its first byte to
    /// its last; empty when it is not divided further.</param>
    public sealed record ScmSection(
        string Name,
        int Offset,
        int Length,
        string? Detail,
        IReadOnlyList<ScmSection> Children);
}
