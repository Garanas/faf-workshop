namespace FAForever.MapEditor.Project.Files.InMemory
{
    /// <summary>
    /// The shape of a snapshot's picture (user story V-6), as its landscape ratio of width to height;
    /// <see cref="Snapshot.Portrait"/> turns it on its side.
    /// </summary>
    public enum SnapshotFrame
    {
        /// <summary>
        /// 3:2, the frame of most cameras and of a print.
        /// </summary>
        ThreeByTwo,

        FourByThree,

        SixteenByNine,

        TwoByOne,

        /// <summary>
        /// 1:1.
        /// </summary>
        Square,

        /// <summary>
        /// The A paper sizes (A4, A3, ...): the long side is the square root of 2 times the short one.
        /// </summary>
        A,
    }

    /// <summary>
    /// What a snapshot's frames are called in the project's file and in commands, and how wide they are.
    /// </summary>
    public static class SnapshotFrames
    {
        /// <summary>
        /// Every frame, in the order a list offers them.
        /// </summary>
        public static IReadOnlyList<SnapshotFrame> All { get; } = [.. Enum.GetValues<SnapshotFrame>()];

        /// <summary>
        /// The frame's text: <c>3:2</c>, <c>4:3</c>, <c>16:9</c>, <c>2:1</c>, <c>1:1</c> or <c>A</c>.
        /// </summary>
        public static string Text(SnapshotFrame frame) => frame switch
        {
            SnapshotFrame.ThreeByTwo => "3:2",
            SnapshotFrame.FourByThree => "4:3",
            SnapshotFrame.SixteenByNine => "16:9",
            SnapshotFrame.TwoByOne => "2:1",
            SnapshotFrame.Square => "1:1",
            _ => "A",
        };

        /// <summary>
        /// The frame a text names (in any case), or false when none.
        /// </summary>
        public static bool TryParse(string? text, out SnapshotFrame frame)
        {
            foreach (SnapshotFrame candidate in All)
            {
                if (string.Equals(Text(candidate), text?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    frame = candidate;
                    return true;
                }
            }
            frame = SnapshotFrame.ThreeByTwo;
            return false;
        }

        /// <summary>
        /// The width of a picture divided by its height: the frame's ratio when landscape, its inverse when portrait.
        /// </summary>
        public static double Aspect(SnapshotFrame frame, bool portrait)
        {
            double landscape = frame switch
            {
                SnapshotFrame.ThreeByTwo => 3.0 / 2,
                SnapshotFrame.FourByThree => 4.0 / 3,
                SnapshotFrame.SixteenByNine => 16.0 / 9,
                SnapshotFrame.TwoByOne => 2,
                SnapshotFrame.Square => 1,
                _ => Math.Sqrt(2),
            };
            return portrait ? 1 / landscape : landscape;
        }
    }

    /// <summary>
    /// A camera on the map (user story V-6): the 3D view's state at a moment, with the frame of the
    /// picture it takes. The map maker makes one from the 3D view, selects, moves and turns it as the
    /// other things on the map, and the preview page renders it. Kept in the project
    /// (<c>snapshots/snapshots.json</c>), never exported.
    /// </summary>
    public sealed record Snapshot
    {
        /// <summary>
        /// The least and most the camera is from its pivot, in ogrids: the 3D view's own limits.
        /// </summary>
        public const double MinDistance = 4.5;

        public const double MaxDistance = 11000;

        /// <summary>
        /// The pitch's range in degrees, as the 3D view's (90 looks straight down).
        /// </summary>
        public const double MinPitch = 10;

        public const double MaxPitch = 90;

        /// <summary>
        /// The field of view's range in degrees (the vertical angle of the picture); the 3D view's is
        /// <see cref="DefaultFieldOfView"/>.
        /// </summary>
        public const double MinFieldOfView = 10;

        public const double MaxFieldOfView = 120;

        public const double DefaultFieldOfView = 60;

        /// <summary>
        /// Which snapshot it is, in the map and on disk: unique among the map's snapshots and kept
        /// while the others change (<see cref="MapDocument.NextSnapshotId"/>).
        /// </summary>
        public required int Id { get; init; }

        /// <summary>
        /// What the map maker calls it ("Snapshot 1" at first); the preview page names its pictures after it.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// The pivot: the point of the ground the camera looks at, in ogrids. Moving a snapshot moves the pivot.
        /// </summary>
        public double X { get; init; }

        public double Z { get; init; }

        /// <summary>
        /// How far the eye is from the pivot, in ogrids, <see cref="MinDistance"/> to <see cref="MaxDistance"/>.
        /// </summary>
        public double Distance { get; init; } = 100;

        /// <summary>
        /// The direction the camera looks across the ground, in degrees, 0 to north (towards smaller z),
        /// 90 to west: counterclockwise as the top view shows it. Turning a snapshot turns this about the pivot.
        /// </summary>
        public double Yaw { get; init; }

        /// <summary>
        /// How steeply the camera looks down, in degrees, <see cref="MinPitch"/> to <see cref="MaxPitch"/>.
        /// </summary>
        public double Pitch { get; init; } = 45;

        /// <summary>
        /// The vertical angle of the picture in degrees, <see cref="MinFieldOfView"/> to
        /// <see cref="MaxFieldOfView"/>; a narrow one gives the flat look of a long lens.
        /// </summary>
        public double FieldOfView { get; init; } = DefaultFieldOfView;

        /// <summary>
        /// The shape of the picture.
        /// </summary>
        public SnapshotFrame Frame { get; init; } = SnapshotFrame.ThreeByTwo;

        /// <summary>
        /// Whether the frame stands up (higher than wide) instead of lying.
        /// </summary>
        public bool Portrait { get; init; }

        /// <summary>
        /// The direction the camera faces across the ground as the map's things have it: in radians, from
        /// +x towards +z (clockwise in the top view, where z grows downwards).
        /// </summary>
        public double Heading => Math.Atan2(-Math.Cos(Yaw * Math.PI / 180), -Math.Sin(Yaw * Math.PI / 180));

        /// <summary>
        /// The yaw (0 up to 360 degrees) of a camera that faces <paramref name="heading"/>, in radians from +x towards +z.
        /// </summary>
        public static double YawOf(double heading)
        {
            double yaw = Math.Atan2(-Math.Cos(heading), -Math.Sin(heading)) * 180 / Math.PI;
            return (yaw + 360) % 360;
        }

        /// <summary>
        /// The width of the picture divided by its height.
        /// </summary>
        public double Aspect => SnapshotFrames.Aspect(Frame, Portrait);

        /// <summary>
        /// The snapshot with every value kept in its range and the yaw in 0 up to 360.
        /// </summary>
        public Snapshot Clamped() => this with
        {
            Distance = Math.Clamp(Distance, MinDistance, MaxDistance),
            Pitch = Math.Clamp(Pitch, MinPitch, MaxPitch),
            FieldOfView = Math.Clamp(FieldOfView, MinFieldOfView, MaxFieldOfView),
            Yaw = ((Yaw % 360) + 360) % 360,
        };
    }
}
