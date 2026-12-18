using System.Collections.Immutable;

namespace FAForever.MapEditor.Project.Files.InMemory
{
    /// <summary>
    /// What the preview page's pictures of the snapshots draw besides the terrain, which is always drawn
    /// (user story M-11).
    /// </summary>
    [Flags]
    public enum PreviewLayers
    {
        None = 0,

        Water = 1,

        /// <summary>
        /// The decals other than the map-wide ones.
        /// </summary>
        Decals = 2,

        /// <summary>
        /// The map-wide albedo, normal and shadow decals.
        /// </summary>
        MapWideDecals = 4,

        Props = 8,

        /// <summary>
        /// The units, wrecks included.
        /// </summary>
        UnitsAndWrecks = 16,

        /// <summary>
        /// The map's sky behind the map.
        /// </summary>
        Sky = 32,

        All = Water | Decals | MapWideDecals | Props | UnitsAndWrecks | Sky,
    }

    /// <summary>
    /// What lies behind the map in the preview page's pictures.
    /// </summary>
    public enum PreviewBackground
    {
        /// <summary>
        /// The map's sky.
        /// </summary>
        Sky,

        /// <summary>
        /// Nothing: transparent wherever the map does not cover the picture.
        /// </summary>
        Transparent,
    }

    /// <summary>
    /// The map maker's choices in the dialog that generates the preview page (user story M-11), kept in
    /// the project (<c>snapshots/snapshots.json</c>) so that the next generation starts from them. Null
    /// fields mean the defaults: every snapshot, everything drawn, the map's sky, the largest size.
    /// </summary>
    public sealed record PreviewPageChoices
    {
        /// <summary>
        /// The sizes the largest picture may have, in pixels on the long side; each is the next one doubled.
        /// </summary>
        public static IReadOnlyList<int> MaxSizes { get; } = [2048, 4096, 8192, 16384];

        /// <summary>
        /// The largest size when none is chosen.
        /// </summary>
        public const int DefaultMaxSize = 16384;

        /// <summary>
        /// The folder the page was generated into last; null before the first time.
        /// </summary>
        public string? Folder { get; init; }

        /// <summary>
        /// The ids of the snapshots that get pictures; null for every snapshot of the map. An id of a
        /// snapshot that is gone is ignored.
        /// </summary>
        public ImmutableArray<int>? Snapshots { get; init; }

        /// <summary>
        /// What the pictures draw besides the terrain.
        /// </summary>
        public PreviewLayers Include { get; init; } = PreviewLayers.All;

        /// <summary>
        /// What lies behind the map in the pictures.
        /// </summary>
        public PreviewBackground Background { get; init; } = PreviewBackground.Sky;

        /// <summary>
        /// The long side of the largest picture, one of <see cref="MaxSizes"/>.
        /// </summary>
        public int MaxSize { get; init; } = DefaultMaxSize;

        /// <summary>
        /// The snapshots of <paramref name="document"/> these choices make pictures of, in the map's order.
        /// </summary>
        public IReadOnlyList<Snapshot> ChosenOf(MapDocument document) =>
            Snapshots is { } ids ? [.. document.Snapshots.Where(snapshot => ids.Contains(snapshot.Id))] : [.. document.Snapshots];
    }
}
