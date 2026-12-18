using System.Numerics;
using Avalonia;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.App.Tools;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// The map's snapshots in the 3D view (user story V-6): a camera at each eye, a short pyramid for its
/// view (the frame as a rectangle and its four edges), a dashed line to its pivot and, faint, the part of
/// the picture that lies on the map; the selected snapshot in the selection's colour, the others quieter. While the view looks through a snapshot (<c>snapshot.look</c>)
/// its frame shows as dark bars over the edges of the view. All are shapes at a fixed size on screen
/// (<see cref="ToolShapes"/>), so they stay readable at any distance.
/// </summary>
public sealed partial class TerrainViewGpu
{
    /// <summary>
    /// How near the mouse must be to a snapshot's camera or pivot to pick it, in pixels.
    /// </summary>
    private const float SnapshotPickRadius = 12;

    /// <summary>
    /// How many snapshots the last frame drew, and whether the bars of a frame were drawn, for automation.
    /// </summary>
    public (int Snapshots, bool Bars) SnapshotsDrawn { get; private set; }

    private void SnapshotShapes(MapDocument document, ToolView view, List<ToolShape> shapes)
    {
        int drawn = 0;
        bool bars = false;
        if (_model is { ShowSnapshots: true } && !document.Snapshots.IsEmpty)
        {
            using Performance.Span measure = Performance.Measure("3d.snapshots");
            Heightmap ground = document.Terrain.Heightmap;
            foreach (Snapshot snapshot in document.Snapshots)
            {
                ObjectRef thing = ObjectRef.Snapshot(snapshot.Id);
                if (_model.Isolated is not null && !_model.Isolated.Contains(thing))
                {
                    continue;
                }
                if (snapshot.Id == _model.LookedSnapshotId && _model.LookedSnapshot is not null)
                {
                    // the view is its picture: its camera, frame and footprint would lie over it
                    continue;
                }
                bool selected = _model.Selection.Contains(thing) || _model.Selection.Hovered == thing;
                ToolInk ink = selected ? ToolInk.Selection : ToolInk.SnapshotQuiet;
                float pivotHeight = ground.HeightAt((float)snapshot.X, (float)snapshot.Z);
                Vector3 pivot = new Vector3((float)snapshot.X, pivotHeight, (float)snapshot.Z);
                Vector3 eye = SnapshotGeometry.Eye(snapshot, pivotHeight);
                Vector2? eyeAt = view.ToScreen(eye);
                Vector2? pivotAt = view.ToScreen(pivot);
                if (eyeAt is null && pivotAt is null)
                {
                    continue;
                }
                // what the picture covers of the map, faint: only where it lies on the map
                Vector2[] onMap = SnapshotGeometry.ClipToMap(SnapshotGeometry.Footprint(snapshot, pivotHeight), document.Width, document.Height);
                if (onMap.Length >= 3
                    && TerrainLine(ground, view, [.. onMap.Select(corner => (corner.X, corner.Y)), (onMap[0].X, onMap[0].Y)]) is Vector2[] outline)
                {
                    shapes.Add(new ToolLine(outline, false, selected ? 2 : 1, ToolInk.SnapshotFootprint));
                }
                if (eyeAt is Vector2 camera)
                {
                    FrameShapes(snapshot, pivotHeight, camera, view, ink, selected, shapes);
                    if (pivotAt is Vector2 toPivot)
                    {
                        shapes.Add(new ToolLine([camera, toPivot], false, 1, ink) { Dash = ToolDash.Dashed });
                    }
                    shapes.Add(new ToolSquare(camera, selected ? 7 : 6, ToolInk.Fill, ink));
                    shapes.Add(new ToolDisc(camera, 2.5f, ink, ToolInk.Shadow));
                }
                if (pivotAt is Vector2 centre)
                {
                    shapes.Add(new ToolDisc(centre, selected ? 5 : 4, ToolInk.Fill, ink));
                }
                drawn++;
            }
            if (_model.LookedSnapshot is Snapshot looked)
            {
                bars = Letterbox(looked, shapes);
            }
        }
        SnapshotsDrawn = (drawn, bars);
    }

    /// <summary>
    /// A fraction of the distance to the pivot: how far in front of the eye the frame is drawn.
    /// </summary>
    private const float FrameReach = 0.3f;

    /// <summary>
    /// The view as a short pyramid: the frame as a rectangle with the snapshot's aspect and orientation
    /// at <see cref="FrameReach"/> of the way to the pivot, its four edges back to the eye, and a small
    /// triangle on its top edge that says which way is up. Nothing runs to the ground or the horizon.
    /// </summary>
    private static void FrameShapes(Snapshot snapshot, float pivotHeight, Vector2 camera, ToolView view, ToolInk ink, bool selected, List<ToolShape> shapes)
    {
        Vector3[] frame = SnapshotGeometry.FrameCorners(snapshot, pivotHeight, (float)snapshot.Distance * FrameReach);
        Vector2[] corners = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            if (view.ToScreen(frame[i]) is not Vector2 corner)
            {
                return;
            }
            corners[i] = corner;
        }
        if (selected)
        {
            shapes.Add(new ToolLine(corners, true, 3.5f, ToolInk.Shadow));
        }
        shapes.Add(new ToolLine(corners, true, selected ? 1.5f : 1, ink));
        foreach (Vector2 corner in corners)
        {
            shapes.Add(new ToolLine([camera, corner], false, 1, ink));
        }
        Vector2 middle = (corners[0] + corners[1]) / 2;
        Vector2 centre = (corners[0] + corners[1] + corners[2] + corners[3]) / 4;
        Vector2 outward = middle - centre;
        if (outward.LengthSquared() > 1)
        {
            Vector2 direction = Vector2.Normalize(outward);
            Vector2 side = new Vector2(-direction.Y, direction.X);
            shapes.Add(new ToolTriangle(middle + side * 5, middle - side * 5, middle + direction * 8, ink));
        }
    }

    /// <summary>
    /// The dark bars that mask a view down to a snapshot's frame: left and right when the view is
    /// wider than the frame, above and below when it is taller.
    /// </summary>
    private bool Letterbox(Snapshot snapshot, List<ToolShape> shapes)
    {
        float width = (float)Bounds.Width;
        float height = (float)Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return false;
        }
        float aspect = (float)snapshot.Aspect;
        if (Math.Abs(width / height - aspect) < 1e-3f)
        {
            return false;
        }
        void Bar(float x0, float y0, float x1, float y1)
        {
            shapes.Add(new ToolTriangle(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), ToolInk.Letterbox));
            shapes.Add(new ToolTriangle(new Vector2(x0, y0), new Vector2(x1, y1), new Vector2(x0, y1), ToolInk.Letterbox));
        }
        if (width / height > aspect)
        {
            float bar = (width - height * aspect) / 2;
            Bar(0, 0, bar, height);
            Bar(width - bar, 0, width, height);
        }
        else
        {
            float bar = (height - width / aspect) / 2;
            Bar(0, 0, width, bar);
            Bar(0, height - bar, width, height);
        }
        return true;
    }

    /// <summary>
    /// The snapshot whose camera or pivot is within a few pixels of a point of the view, the nearest
    /// first; null for none.
    /// </summary>
    private ObjectRef? SnapshotAt(Point at, MapDocument document)
    {
        if (_model is not { ShowSnapshots: true } || document.Snapshots.IsEmpty)
        {
            return null;
        }
        ToolView view = ToolViewOf();
        Heightmap ground = document.Terrain.Heightmap;
        Vector2 mouse = new Vector2((float)at.X, (float)at.Y);
        ObjectRef? best = null;
        float bestDistance = SnapshotPickRadius;
        foreach (Snapshot snapshot in document.Snapshots)
        {
            float pivotHeight = ground.HeightAt((float)snapshot.X, (float)snapshot.Z);
            foreach (Vector3 place in (ReadOnlySpan<Vector3>)[SnapshotGeometry.Eye(snapshot, pivotHeight), new Vector3((float)snapshot.X, pivotHeight, (float)snapshot.Z)])
            {
                if (view.ToScreen(place) is Vector2 screen && Vector2.Distance(screen, mouse) < bestDistance
                    && (_model.Isolated is null || _model.Isolated.Contains(ObjectRef.Snapshot(snapshot.Id))))
                {
                    bestDistance = Vector2.Distance(screen, mouse);
                    best = ObjectRef.Snapshot(snapshot.Id);
                }
            }
        }
        return best;
    }
}
