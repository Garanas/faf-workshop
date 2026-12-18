namespace FAForever.MapEditor.Project.Generation
{
    /// <summary>
    /// One rendered file of a snapshot's view, already in the page's folder.
    /// </summary>
    /// <param name="Path">The file's path in the folder, with forward slashes: <c>assets/views/harbour-4096.webp</c>.</param>
    /// <param name="Width">In pixels.</param>
    /// <param name="Height">In pixels.</param>
    /// <param name="Bytes">The file's size on disk.</param>
    public sealed record PreviewViewFile(string Path, int Width, int Height, long Bytes)
    {
        /// <summary>
        /// Whether this is the print file (the largest size, a PNG) rather than a WebP for the screen.
        /// </summary>
        public bool IsPrint => Path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A snapshot's picture on the preview page (user story M-11): its name and its files, the print PNG
    /// and the WebPs below it. The page links and lists them; it does not render them.
    /// </summary>
    /// <param name="Name">The snapshot's name, which the page shows and uses as the picture's description.</param>
    /// <param name="Files">The rendered files in any order; the page needs at least one.</param>
    public sealed record PreviewView(string Name, IReadOnlyList<PreviewViewFile> Files)
    {
        /// <summary>
        /// The print file, the largest PNG; null when there is none.
        /// </summary>
        public PreviewViewFile? Print => Files.Where(file => file.IsPrint).OrderByDescending(file => file.Width * (long)file.Height).FirstOrDefault();

        /// <summary>
        /// The WebPs for the screen, smallest first.
        /// </summary>
        public IReadOnlyList<PreviewViewFile> Web => [.. Files.Where(file => !file.IsPrint).OrderBy(file => file.Width * (long)file.Height)];
    }
}
