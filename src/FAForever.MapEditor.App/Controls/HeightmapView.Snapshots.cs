using Avalonia;
using Avalonia.Media;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.App.Tools;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// The map's snapshots in the top view (user story V-6): a camera symbol at each eye's place on the
/// ground, pointing the way the camera looks, a dashed line to its pivot (a ring, what a click picks and
/// a drag moves) and the part of the picture's footprint that lies on the map (the selected snapshot's
/// filled and in the selection's colour, the others quieter). A camera whose eye is outside the map stands
/// at the map's edge with an arrow towards it. Symbols keep their size on screen.
/// </summary>
public sealed partial class HeightmapView
{
    /// <summary>
    /// The camera symbol's half length along the looking direction, in pixels.
    /// </summary>
    internal const double SnapshotSymbolSize = 11;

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
        IBrush quiet = InkOf(ToolInk.SnapshotQuiet);
        IBrush footprintInk = InkOf(ToolInk.SnapshotFootprint);
        foreach (Snapshot snapshot in document.Snapshots)
        {
            ObjectRef thing = ObjectRef.Snapshot(snapshot.Id);
            if (model.Isolated is not null && !model.Isolated.Contains(thing))
            {
                continue;
            }
            bool selected = model.Selection.Contains(thing);
            IBrush ink = selected ? overlay.Selection.Brush! : quiet;
            float ground = document.Terrain.Heightmap.HeightAt((float)snapshot.X, (float)snapshot.Z);
            System.Numerics.Vector3 eye = SnapshotGeometry.Eye(snapshot, ground);
            // an eye outside the map is kept in sight at the map's edge, with an arrow towards it
            float edgeX = Math.Clamp(eye.X, 0, document.Width);
            float edgeZ = Math.Clamp(eye.Z, 0, document.Height);
            Point eyeAt = MapToControl(edgeX, edgeZ);
            Point pivot = MapToControl(snapshot.X, snapshot.Z);
            System.Numerics.Vector2[] corners = SnapshotGeometry.ClipToMap(SnapshotGeometry.Footprint(snapshot, ground), document.Width, document.Height);
            if (corners.Length >= 3)
            {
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
                using (context.PushClip(map))
                {
                    context.DrawGeometry(selected ? overlay.SelectionFill : null, new Pen(selected ? ink : footprintInk, selected ? 1.5 : 1.25, selected ? null : DashStyle.Dash), footprint);
                }
            }
            using (context.PushClip(view))
            {
                context.DrawLine(new Pen(overlay.Shadow.Brush, 3), eyeAt, pivot);
                context.DrawLine(new Pen(ink, 1.25, DashStyle.Dash), eyeAt, pivot);
                // the pivot: what a click picks and a drag moves
                context.DrawEllipse(overlay.Canvas, new Pen(ink, 2), pivot, 4.5, 4.5);
                DrawCameraSymbol(context, overlay, ink, eyeAt, snapshot.Yaw);
                if (edgeX != eye.X || edgeZ != eye.Z)
                {
                    DrawOutsideArrow(context, ink, eyeAt, new Vector(eye.X - edgeX, eye.Z - edgeZ));
                }
            }
            SnapshotsDrawn++;
        }
    }

    /// <summary>
    /// A small arrow beside a camera at the map's edge, pointing the way the camera really is, outside the map.
    /// </summary>
    private static void DrawOutsideArrow(DrawingContext context, IBrush ink, Point at, Vector towards)
    {
        double length = Math.Sqrt(towards.X * towards.X + towards.Y * towards.Y);
        if (length < 1e-6)
        {
            return;
        }
        Vector direction = new Vector(towards.X / length, towards.Y / length);
        Vector side = new Vector(-direction.Y, direction.X);
        Point tip = at + direction * (SnapshotSymbolSize + 14);
        Point baseCentre = at + direction * (SnapshotSymbolSize + 5);
        StreamGeometry arrow = new StreamGeometry();
        using (StreamGeometryContext figure = arrow.Open())
        {
            figure.BeginFigure(tip, true);
            figure.LineTo(baseCentre + side * 5);
            figure.LineTo(baseCentre - side * 5);
            figure.EndFigure(true);
        }
        context.DrawGeometry(ink, null, arrow);
    }

    /// <summary>
    /// A camera at a point: a body and a lens that points the way the camera looks (yaw 0 north, up the
    /// view; the top view has z growing downwards).
    /// </summary>
    private static void DrawCameraSymbol(DrawingContext context, Overlay overlay, IBrush ink, Point at, double yaw)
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
        context.DrawGeometry(overlay.Strong, new Pen(ink, 2), body);
        context.DrawEllipse(overlay.Canvas, overlay.Shadow, at, 2.5, 2.5);
    }
}
