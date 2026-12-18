namespace FAForever.MapEditor.Project.Files.Serialized
{
    /// <summary>
    /// The map's snapshots (user story V-6), as <c>snapshots/snapshots.json</c> holds them: the list
    /// and, optionally, what the preview page generates from them.
    /// </summary>
    public sealed record SnapshotsFileDto
    {
        public required List<SnapshotDto> Snapshots { get; init; }

        /// <summary>
        /// The map maker's choices in the dialog that generates the preview page, kept per map; null
        /// until it has been used.
        /// </summary>
        public PreviewPageChoicesDto? PreviewPage { get; init; }
    }

    /// <summary>
    /// The choices of the preview page's dialog. Filled in with the dialog; a file written by an
    /// editor that knows more of them is read as far as this record goes.
    /// </summary>
    public sealed record PreviewPageChoicesDto
    {
        /// <summary>
        /// The folder used last.
        /// </summary>
        public string? Folder { get; init; }

        /// <summary>
        /// The ids of the snapshots chosen; absent for every snapshot.
        /// </summary>
        public List<int>? Snapshots { get; init; }

        /// <summary>
        /// What is drawn besides the terrain: <c>water</c>, <c>decals</c>, <c>mapWideDecals</c>, <c>props</c>,
        /// <c>unitsAndWrecks</c>, <c>sky</c>; absent for all.
        /// </summary>
        public List<string>? Include { get; init; }

        /// <summary>
        /// <c>sky</c> or <c>transparent</c>; absent for the sky.
        /// </summary>
        public string? Background { get; init; }

        /// <summary>
        /// The largest size, 2048, 4096, 8192 or 16384; absent for 16384.
        /// </summary>
        public int? MaxSize { get; init; }
    }

    /// <summary>
    /// A snapshot (<see cref="InMemory.Snapshot"/>) in the file: <c>frame</c> is its text (<c>3:2</c>,
    /// <c>4:3</c>, <c>16:9</c>, <c>2:1</c>, <c>1:1</c> or <c>A</c>).
    /// </summary>
    public sealed record SnapshotDto
    {
        public required int Id { get; init; }

        public required string Name { get; init; }

        public required double X { get; init; }

        public required double Z { get; init; }

        public required double Distance { get; init; }

        public double Yaw { get; init; }

        public required double Pitch { get; init; }

        public double FieldOfView { get; init; } = 60;

        public string Frame { get; init; } = "3:2";

        public bool Portrait { get; init; }
    }
}
