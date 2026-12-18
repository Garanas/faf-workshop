using System.Globalization;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;
using MediatR;

namespace FAForever.MapEditor.App.Commands;

/// <summary>
/// Makes a snapshot of the 3D view as it is now (user story V-6), one step of undo: the pivot, distance,
/// yaw and pitch of the camera, with a frame. The frame is the last one chosen in this session, 3:2
/// before any; the new snapshot is selected.
/// </summary>
/// <param name="Name">Left out, <c>Snapshot</c> and the next free number.</param>
/// <param name="Frame"><c>3:2</c>, <c>4:3</c>, <c>16:9</c>, <c>2:1</c>, <c>1:1</c> or <c>A</c>.</param>
/// <returns>The snapshot's id.</returns>
[EditorCommand("snapshot.add", "New snapshot from the 3D view", Gesture = "Ctrl+Shift+N", Story = "V-6", Needs = Needs.Map | Needs.NoStroke)]
public sealed record AddSnapshotCommand(string? Name = null, string? Frame = null, bool? Portrait = null) : IRequest<int>;

public sealed class AddSnapshotCommandHandler(MainViewModel model, SelectionViewModel selection) : IRequestHandler<AddSnapshotCommand, int>
{
    public Task<int> Handle(AddSnapshotCommand request, CancellationToken cancellationToken)
    {
        MapDocument document = model.ShownDocument ?? throw new InvalidOperationException("No map is open");
        SnapshotFrame frame = request.Frame is null ? model.LastSnapshotFrame : SnapshotArguments.ParseFrame(request.Frame);
        bool portrait = request.Portrait ?? model.LastSnapshotPortrait;
        (float x, float z, float distance, float yaw, float pitch) = model.Camera.Now;
        Snapshot snapshot = new Snapshot
        {
            Id = 0,
            Name = request.Name?.Trim() ?? "",
            X = x,
            Z = z,
            Distance = distance,
            Yaw = yaw,
            Pitch = pitch,
            Frame = frame,
            Portrait = portrait,
        };
        // the name it gets first, so that the step of undo names the snapshot
        document.AddSnapshot(snapshot, out Snapshot named);
        Snapshot added = named;
        model.EditMap($"Add the snapshot {named.Name}", d => d.AddSnapshot(snapshot, out added));
        model.LastSnapshotFrame = frame;
        model.LastSnapshotPortrait = portrait;
        selection.Set([ObjectRef.Snapshot(added.Id)]);
        model.Status = $"Added the snapshot {added.Name} ({SnapshotFrames.Text(frame)}{(portrait ? ", portrait" : "")}) from the 3D view";
        return Task.FromResult(added.Id);
    }
}

/// <summary>
/// Changes a snapshot (user story V-6), one step of undo; the steps that change the same fields of the
/// same snapshot one after the other are one step. What the inspector's fields do. Left out stays.
/// </summary>
/// <param name="Id">The snapshot's id (<c>snapshot:3</c> is the id 3).</param>
/// <param name="X">The pivot, in ogrids.</param>
/// <param name="Yaw">In degrees, 0 looks north and 90 west.</param>
/// <param name="Pitch">In degrees, 10 to 90.</param>
/// <param name="FieldOfView">In degrees, 10 to 120.</param>
/// <param name="Frame"><c>3:2</c>, <c>4:3</c>, <c>16:9</c>, <c>2:1</c>, <c>1:1</c> or <c>A</c>.</param>
[EditorCommand("snapshot.set", "Change a snapshot", Story = "V-6", Needs = Needs.Map | Needs.NoStroke)]
public sealed record SetSnapshot(int Id, string? Name = null, double? X = null, double? Z = null, double? Distance = null, double? Yaw = null,
    double? Pitch = null, double? FieldOfView = null, string? Frame = null, bool? Portrait = null) : IRequest;

public sealed class SetSnapshotHandler(MainViewModel model) : IRequestHandler<SetSnapshot>
{
    public Task Handle(SetSnapshot request, CancellationToken cancellationToken)
    {
        MapDocument document = model.ShownDocument ?? throw new InvalidOperationException("No map is open");
        Snapshot before = document.FindSnapshot(request.Id) ?? throw new ArgumentException($"The map has no snapshot {request.Id}");
        string? name = request.Name?.Trim();
        if (name is { Length: 0 })
        {
            throw new ArgumentException("A snapshot needs a name");
        }
        SnapshotArguments.Range(request.Distance, Snapshot.MinDistance, Snapshot.MaxDistance, "distance", "ogrids");
        SnapshotArguments.Range(request.Pitch, Snapshot.MinPitch, Snapshot.MaxPitch, "pitch", "degrees");
        SnapshotArguments.Range(request.FieldOfView, Snapshot.MinFieldOfView, Snapshot.MaxFieldOfView, "fieldOfView", "degrees");
        SnapshotFrame? frame = request.Frame is null ? null : SnapshotArguments.ParseFrame(request.Frame);
        string fields = string.Join(",", new (string, object?)[]
            {
                ("name", name), ("x", request.X), ("z", request.Z), ("distance", request.Distance), ("yaw", request.Yaw), ("pitch", request.Pitch),
                ("fieldOfView", request.FieldOfView), ("frame", request.Frame), ("portrait", request.Portrait),
            }.Where(field => field.Item2 is not null).Select(field => field.Item1));
        model.EditMap($"Change the snapshot {before.Name}", d => d.UpdateSnapshot(request.Id, snapshot => snapshot with
        {
            Name = name ?? snapshot.Name,
            X = request.X ?? snapshot.X,
            Z = request.Z ?? snapshot.Z,
            Distance = request.Distance ?? snapshot.Distance,
            Yaw = request.Yaw ?? snapshot.Yaw,
            Pitch = request.Pitch ?? snapshot.Pitch,
            FieldOfView = request.FieldOfView ?? snapshot.FieldOfView,
            Frame = frame ?? snapshot.Frame,
            Portrait = request.Portrait ?? snapshot.Portrait,
        }), $"snapshot.set:{request.Id}:{fields}");
        // a new snapshot takes the shape of the one whose shape was chosen last, as a whole: the frame typed
        // for a snapshot that stands is its frame standing, not the last portrait flag chosen for another
        if ((frame is not null || request.Portrait is not null) && model.ShownDocument?.FindSnapshot(request.Id) is Snapshot changed)
        {
            model.LastSnapshotFrame = changed.Frame;
            model.LastSnapshotPortrait = changed.Portrait;
        }
        return Task.CompletedTask;
    }
}

/// <summary>
/// Puts the 3D camera where a snapshot is (user story V-6), at once, and shows its frame as dark bars
/// over the 3D view until the camera moves: what a double-click on a snapshot and Enter with one
/// selected do.
/// </summary>
/// <param name="Id">The snapshot's id.</param>
[EditorCommand("snapshot.look", "Look through a snapshot", Story = "V-6", Needs = Needs.Map)]
public sealed record LookThroughSnapshot(int? Id = null) : IRequest;

public sealed class LookThroughSnapshotHandler(MainViewModel model, SelectionViewModel selection) : IRequestHandler<LookThroughSnapshot>
{
    public Task Handle(LookThroughSnapshot request, CancellationToken cancellationToken)
    {
        int id = request.Id ?? SnapshotArguments.Selected(selection);
        model.LookThrough(id);
        model.Status = $"Looking through the snapshot {model.ShownDocument!.FindSnapshot(id)!.Name}; move the camera to leave it";
        return Task.CompletedTask;
    }
}

/// <summary>
/// Writes the 3D camera into a snapshot (user story V-6), one step of undo: its pivot, distance, yaw and
/// pitch become the camera's; the frame and the field of view stay. "Update from the 3D view".
/// </summary>
/// <param name="Id">The snapshot's id; left out, the selected snapshot.</param>
[EditorCommand("snapshot.fromView", "Update the snapshot from the 3D view", Story = "V-6", Needs = Needs.Map | Needs.NoStroke)]
public sealed record SnapshotFromView(int? Id = null) : IRequest;

public sealed class SnapshotFromViewHandler(MainViewModel model, SelectionViewModel selection) : IRequestHandler<SnapshotFromView>
{
    public Task Handle(SnapshotFromView request, CancellationToken cancellationToken)
    {
        MapDocument document = model.ShownDocument ?? throw new InvalidOperationException("No map is open");
        int id = request.Id ?? SnapshotArguments.Selected(selection);
        Snapshot snapshot = document.FindSnapshot(id) ?? throw new ArgumentException($"The map has no snapshot {id}");
        (float x, float z, float distance, float yaw, float pitch) = model.Camera.Now;
        model.EditMap($"Update the snapshot {snapshot.Name} from the 3D view",
            d => d.UpdateSnapshot(id, s => s with { X = x, Z = z, Distance = distance, Yaw = yaw, Pitch = pitch }));
        model.Status = $"Updated the snapshot {snapshot.Name} from the 3D view";
        return Task.CompletedTask;
    }
}

/// <summary>
/// Removes a snapshot (user story V-6), one step of undo.
/// </summary>
/// <param name="Id">The snapshot's id; left out, the selected snapshot.</param>
[EditorCommand("snapshot.remove", "Remove the snapshot", Story = "V-6", Needs = Needs.Map | Needs.NoStroke)]
public sealed record RemoveSnapshot(int? Id = null) : IRequest;

public sealed class RemoveSnapshotHandler(MainViewModel model, SelectionViewModel selection) : IRequestHandler<RemoveSnapshot>
{
    public Task Handle(RemoveSnapshot request, CancellationToken cancellationToken)
    {
        MapDocument document = model.ShownDocument ?? throw new InvalidOperationException("No map is open");
        int id = request.Id ?? SnapshotArguments.Selected(selection);
        Snapshot snapshot = document.FindSnapshot(id) ?? throw new ArgumentException($"The map has no snapshot {id}");
        model.EditMap($"Remove the snapshot {snapshot.Name}", d => d.RemoveSnapshot(id));
        model.Status = $"Removed the snapshot {snapshot.Name}";
        return Task.CompletedTask;
    }
}

/// <summary>
/// What the snapshot commands check in their arguments.
/// </summary>
internal static class SnapshotArguments
{
    /// <exception cref="ArgumentException">The text is none of the frames.</exception>
    public static SnapshotFrame ParseFrame(string text) =>
        SnapshotFrames.TryParse(text, out SnapshotFrame frame)
            ? frame
            : throw new ArgumentException($"'{text}' is no frame: 3:2, 4:3, 16:9, 2:1, 1:1 or A");

    /// <exception cref="ArgumentException">The value lies outside the range.</exception>
    public static void Range(double? value, double least, double most, string name, string unit)
    {
        if (value is double given && !(given >= least && given <= most))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The {name} is {least} to {most} {unit}, not {given}"));
        }
    }

    /// <summary>
    /// The id of the one selected snapshot.
    /// </summary>
    /// <exception cref="ArgumentException">No snapshot is selected, or more than one.</exception>
    public static int Selected(SelectionViewModel selection)
    {
        ObjectRef[] snapshots = [.. selection.Items.Where(thing => thing.Kind == ObjectKind.Snapshot)];
        return snapshots.Length == 1
            ? snapshots[0].Id
            : throw new ArgumentException(snapshots.Length == 0 ? "Select a snapshot, or give its id" : "Select one snapshot, or give its id");
    }
}
