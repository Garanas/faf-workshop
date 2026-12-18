using CommunityToolkit.Mvvm.ComponentModel;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.ViewModels;

/// <summary>
/// The map's snapshots (user story V-6): cameras on the map. Their overlay, the frame a new one
/// gets, and looking through one.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// How near the 3D camera has to be to a snapshot's state, in ogrids and degrees, for the view to
    /// still be looking through it: what the camera's float arithmetic and a glide's end leave over.
    /// </summary>
    private const double LookTolerance = 0.05;

    /// <summary>
    /// Whether the views draw the snapshots (the Snapshots overlay): a camera at the pivot with the
    /// footprint of its view in the top view, a camera and the edges of its view in 3D. In every
    /// mode; a hidden snapshot is not picked either.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowSnapshots { get; set; } = true;

    partial void OnShowSnapshotsChanged(bool value)
    {
        // a hidden snapshot is not picked, so it leaves the selection (and the inspector) too
        if (!value && ShownDocument is not null)
        {
            Selection.Set([.. Selection.Items.Where(thing => thing.Kind != ObjectKind.Snapshot)]);
        }
        RefreshOverlays();
    }

    /// <summary>
    /// The frame a new snapshot gets: 3:2 until one is chosen, then the last chosen in this session.
    /// </summary>
    public SnapshotFrame LastSnapshotFrame { get; set; } = SnapshotFrame.ThreeByTwo;

    /// <summary>
    /// Whether a new snapshot stands up: as the last one chosen.
    /// </summary>
    public bool LastSnapshotPortrait { get; set; }

    /// <summary>
    /// The snapshot the 3D view looks through (<c>snapshot.look</c>), or null: its frame shows as dark
    /// bars over the 3D view until the camera moves away from it, and another map ends it.
    /// </summary>
    public int? LookedSnapshotId { get; private set; }

    /// <summary>
    /// The snapshot the 3D view is looking through now: the one <c>snapshot.look</c> sent the camera to
    /// as long as the camera is still where it put it; null once the camera moved.
    /// </summary>
    public Snapshot? LookedSnapshot
    {
        get
        {
            if (LookedSnapshotId is not int id || ShownDocument?.Snapshots.FirstOrDefault(snapshot => snapshot.Id == id) is not Snapshot snapshot)
            {
                return null;
            }
            (float x, float z, float distance, float yaw, float pitch) = Camera.Now;
            double turned = Math.Abs(((yaw - snapshot.Yaw) % 360 + 540) % 360 - 180);
            return Math.Abs(x - snapshot.X) < LookTolerance && Math.Abs(z - snapshot.Z) < LookTolerance && Math.Abs(distance - snapshot.Distance) < LookTolerance
                && turned < LookTolerance && Math.Abs(pitch - snapshot.Pitch) < LookTolerance
                ? snapshot
                : null;
        }
    }

    /// <summary>
    /// Puts the 3D camera where a snapshot is and shows its frame; the view then looks through it.
    /// </summary>
    /// <exception cref="ArgumentException">The map has no such snapshot.</exception>
    public void LookThrough(int id)
    {
        Snapshot snapshot = ShownDocument?.Snapshots.FirstOrDefault(candidate => candidate.Id == id)
            ?? throw new ArgumentException($"The map has no snapshot {id}");
        Camera.Look((float)snapshot.X, (float)snapshot.Z, (float)snapshot.Distance, (float)snapshot.Yaw, (float)snapshot.Pitch);
        LookedSnapshotId = id;
        SyncLookFieldOfView();
        NotifyCameraMoved();
    }

    /// <summary>
    /// Gives the 3D view the field of view of the snapshot it looks through, and 60 degrees when it looks
    /// through none (the camera moved away, another map): the 3D view calls it every frame, after it set
    /// the camera's aspect. A view narrower than the frame widens the vertical field of view so that the
    /// frame's whole width shows, which is the width the snapshot's picture has, so the bars (or the
    /// view's edges) are the picture's edges exactly.
    /// </summary>
    public void SyncLookFieldOfView()
    {
        if (LookedSnapshot is not Snapshot snapshot)
        {
            Camera.ViewFieldOfView = 60;
            return;
        }
        double half = Math.Tan(snapshot.FieldOfView * Math.PI / 360);
        if (Camera.Aspect < snapshot.Aspect)
        {
            half *= snapshot.Aspect / Camera.Aspect;
        }
        Camera.ViewFieldOfView = (float)(2 * Math.Atan(half) * 180 / Math.PI);
    }

    private void InitializeSnapshots() => AnotherMap += (_, _) =>
    {
        LookedSnapshotId = null;
        Camera.ViewFieldOfView = 60;
    };
}
