using System.Numerics;
using Avalonia;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.App.Tools;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// The map's snapshots in the 3D view (user story V-6): a camera at each eye, its view's four edges
/// down to the ground and the outline of what it covers there, the ray to its pivot; the selected
/// snapshot in the selection's colour. While the view looks through a snapshot (<c>snapshot.look</c>)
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
                bool selected = _model.Selection.Contains(thing) || _model.Selection.Hovered == thing;
                ToolInk ink = selected ? ToolInk.Selection : ToolInk.Handle;
                float pivotHeight = ground.HeightAt((float)snapshot.X, (float)snapshot.Z);
                Vector3 pivot = new Vector3((float)snapshot.X, pivotHeight, (float)snapshot.Z);
                Vector3 eye = SnapshotGeometry.Eye(snapshot, pivotHeight);
                Vector2[] footprint = SnapshotGeometry.Footprint(snapshot, pivotHeight);
                Vector2? eyeAt = view.ToScreen(eye);
                Vector2? pivotAt = view.ToScreen(pivot);
                if (eyeAt is null && pivotAt is null)
                {
                    continue;
                }
                // the outline on the ground, following the hills, closed
                if (TerrainLine(ground, view, [.. footprint.Select(corner => (corner.X, corner.Y)), (footprint[0].X, footprint[0].Y)]) is Vector2[] outline)
                {
                    shapes.Add(new ToolLine(outline, false, 3.5f, ToolInk.Shadow));
                    shapes.Add(new ToolLine(outline, false, 1.5f, ink));
                }
                if (eyeAt is Vector2 camera)
                {
                    // the edges of the view from the camera to the corners of the outline
                    foreach (Vector2 corner in footprint)
                    {
                        if (view.ToScreen(new Vector3(corner.X, ground.HeightAt(corner.X, corner.Y), corner.Y)) is Vector2 far)
                        {
                            shapes.Add(new ToolLine([camera, far], false, 3, ToolInk.Shadow));
                            shapes.Add(new ToolLine([camera, far], false, 1, ink) { Dash = ToolDash.Dashed });
                        }
                    }
                    if (pivotAt is Vector2 toPivot)
                    {
                        shapes.Add(new ToolLine([camera, toPivot], false, 1.5f, ink) { Dash = ToolDash.Dotted });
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
