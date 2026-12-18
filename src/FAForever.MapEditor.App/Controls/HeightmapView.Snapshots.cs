using Avalonia;
using Avalonia.Media;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// The map's snapshots in the top view (user story V-6): a camera symbol at each pivot, pointing the
/// way the camera looks, and the footprint of its picture on the ground, outlined (the selected
/// snapshot's filled and in the selection's colour). The symbol keeps its size on screen.
/// </summary>
public sealed partial class HeightmapView
{
    /// <summary>
    /// The camera symbol's half length along the looking direction, in pixels.
    /// </summary>
    internal const double SnapshotSymbolSize = 9;

    /// <summary>
    /// How many snapshots the last frame drew, for automation's <c>state.snapshots</c>.
    /// </summary>
    public int SnapshotsDrawn { get; private set; }

    private void DrawSnapshots(DrawingContext context, Overlay overlay, MapDocument document, ViewModels.MainViewModel model)
    {
        SnapshotsDrawn = 0;
        if (!model.ShowSnapshots || document.Snapshots.IsEmpty)
        {
            return;
        }
        using Performance.Span measure = Performance.Measure("top.snapshots");
        Rect view = new Rect(Bounds.Size);
        Rect map = new Rect(MapToControl(0, 0), MapToControl(document.Width, document.Height)).Intersect(view);
        Pen footprintLine = new Pen(overlay.Stroke.Brush, 1.25, DashStyle.Dash);
        foreach (Snapshot snapshot in document.Snapshots)
        {
            ObjectRef thing = ObjectRef.Snapshot(snapshot.Id);
            if (model.Isolated is not null && !model.Isolated.Contains(thing))
            {
                continue;
            }
            bool selected = model.Selection.Contains(thing);
            float ground = document.Terrain.Heightmap.HeightAt((float)snapshot.X, (float)snapshot.Z);
            System.Numerics.Vector2[] corners = SnapshotGeometry.Footprint(snapshot, ground);
            Point pivot = MapToControl(snapshot.X, snapshot.Z);
            StreamGeometry footprint = new StreamGeometry();
            using (StreamGeometryContext figure = footprint.Open())
            {
                figure.BeginFigure(MapToControl(corners[0].X, corners[0].Y), true);
                for (int i = 1; i < corners.Length; i++)
                {
                    figure.LineTo(MapToControl(corners[i].X, corners[i].Y));
                }
                figure.EndFigure(true);
            }
            if (!footprint.Bounds.Intersects(view.Inflate(SnapshotSymbolSize * 2)) && !view.Inflate(SnapshotSymbolSize * 2).Contains(pivot))
            {
                continue;
            }
            using (context.PushClip(map))
            {
                context.DrawGeometry(selected ? overlay.SelectionFill : null, selected ? overlay.Selection : footprintLine, footprint);
            }
            using (context.PushClip(view))
            {
                DrawCameraSymbol(context, overlay, pivot, snapshot.Yaw, selected);
            }
            SnapshotsDrawn++;
        }
    }

    /// <summary>
    /// A camera at a point: a body and a lens that points the way the camera looks (yaw 0 north, up the
    /// view; the top view has z growing downwards).
    /// </summary>
    private static void DrawCameraSymbol(DrawingContext context, Overlay overlay, Point at, double yaw, bool selected)
    {
        (double sin, double cos) = Math.SinCos(yaw * Math.PI / 180);
        // the unit vectors of the looking direction and of its right-hand side in control coordinates
        Point ahead = new Point(-sin, -cos);
        Point right = new Point(cos, -sin);
        Point At(double along, double across) => new Point(at.X + ahead.X * along + right.X * across, at.Y + ahead.Y * along + right.Y * across);
        double s = SnapshotSymbolSize;
        StreamGeometry body = new StreamGeometry();
        using (StreamGeometryContext figure = body.Open())
        {
            // a box behind the lens and a wedge in front of it
            figure.BeginFigure(At(-s, -s * 0.6), true);
            figure.LineTo(At(-s, s * 0.6));
            figure.LineTo(At(s * 0.2, s * 0.6));
            figure.LineTo(At(s, s * 1.0));
            figure.LineTo(At(s, -s * 1.0));
            figure.LineTo(At(s * 0.2, -s * 0.6));
            figure.EndFigure(true);
        }
        context.DrawGeometry(overlay.Strong, selected ? overlay.Selection : overlay.Shadow, body);
        context.DrawEllipse(overlay.Canvas, overlay.Shadow, at, 2.5, 2.5);
    }
}
