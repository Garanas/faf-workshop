using System.Globalization;
using System.Text.Json.Nodes;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Automation;

/// <summary>
/// The map's snapshots in <c>state.snapshots</c> (user story V-6): the list with each one's values,
/// where its pivot shows in the top view and its camera and pivot in the 3D view (in the views'
/// pixels, to aim the mouse at), whether the overlay shows them, how many each view drew, the frame
/// the next one gets and the snapshot the 3D view looks through.
/// </summary>
public sealed partial class AutomationServer
{
    private JsonObject SnapshotsState()
    {
        MapDocument? document = model.ShownDocument;
        JsonArray list = [];
        if (document is not null)
        {
            foreach (Snapshot snapshot in document.Snapshots.Take(200))
            {
                Avalonia.Point top = window.MapView.MapToControl(snapshot.X, snapshot.Z);
                float ground = document.Terrain.Heightmap.HeightAt((float)snapshot.X, (float)snapshot.Z);
                Tools.ToolView view = window.View3D.ToolViewOf();
                JsonNode? In3D(System.Numerics.Vector3 place) => view.ToScreen(place) is System.Numerics.Vector2 p ? new JsonArray(Math.Round(p.X, 1), Math.Round(p.Y, 1)) : null;
                list.Add(new JsonObject
                {
                    ["id"] = snapshot.Id,
                    ["ref"] = ObjectRef.Snapshot(snapshot.Id).ToString(),
                    ["name"] = snapshot.Name,
                    ["x"] = Math.Round(snapshot.X, 2),
                    ["z"] = Math.Round(snapshot.Z, 2),
                    ["distance"] = Math.Round(snapshot.Distance, 2),
                    ["yaw"] = Math.Round(snapshot.Yaw, 2),
                    ["pitch"] = Math.Round(snapshot.Pitch, 2),
                    ["fieldOfView"] = Math.Round(snapshot.FieldOfView, 2),
                    ["frame"] = SnapshotFrames.Text(snapshot.Frame),
                    ["portrait"] = snapshot.Portrait,
                    ["aspect"] = Math.Round(snapshot.Aspect, 4),
                    ["selected"] = model.Selection.Contains(ObjectRef.Snapshot(snapshot.Id)),
                    ["topPivot"] = new JsonArray(Math.Round(top.X, 1), Math.Round(top.Y, 1)),
                    ["viewPivot"] = In3D(new System.Numerics.Vector3((float)snapshot.X, ground, (float)snapshot.Z)),
                    ["viewCamera"] = In3D(SnapshotGeometry.Eye(snapshot, ground)),
                });
            }
        }
        return new JsonObject
        {
            ["count"] = document?.Snapshots.Length ?? 0,
            ["shown"] = model.ShowSnapshots,
            ["drawnTop"] = window.MapView.SnapshotsDrawn,
            ["drawn3d"] = window.View3D.SnapshotsDrawn.Snapshots,
            ["bars"] = window.View3D.SnapshotsDrawn.Bars,
            ["lastFrame"] = SnapshotFrames.Text(model.LastSnapshotFrame) + (model.LastSnapshotPortrait ? " portrait" : ""),
            ["looking"] = model.LookedSnapshot?.Id,
            ["viewFieldOfView"] = Math.Round(model.Camera.ViewFieldOfView, 2),
            ["items"] = list,
        };
    }
}
