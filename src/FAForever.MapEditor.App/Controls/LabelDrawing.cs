using Avalonia;
using Avalonia.Media;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// Draws the views' text labels (the army numbers over spawns, the names of areas and of the sketch). A
/// <see cref="RenderTargetBitmap"/> that renders a control (the automation's screenshots) loses every drawing
/// operation of the control that follows a glyph run drawn after a clip, so there a label is drawn as the outline of
/// its letters instead; the window itself draws glyph runs.
/// </summary>
public static class LabelDrawing
{
    /// <summary>
    /// Whether labels are drawn as outlines: true while a screenshot renders the window. Controls draw on the
    /// window's thread, which is the one that sets it.
    /// </summary>
    public static bool AsOutlines { get; set; }

    /// <summary>
    /// How many labels were drawn as outlines since the process started, for tests that check a screenshot took the
    /// outline path.
    /// </summary>
    public static int OutlinesDrawn { get; private set; }

    /// <summary>
    /// Draws a text with its top left corner at <paramref name="origin"/>, in <paramref name="brush"/>, which is the
    /// brush the text was made with.
    /// </summary>
    public static void DrawLabel(this DrawingContext context, FormattedText text, IBrush brush, Point origin)
    {
        if (AsOutlines && text.BuildGeometry(origin) is Geometry outline)
        {
            OutlinesDrawn++;
            context.DrawGeometry(brush, null, outline);
        }
        else
        {
            context.DrawText(text, origin);
        }
    }
}
