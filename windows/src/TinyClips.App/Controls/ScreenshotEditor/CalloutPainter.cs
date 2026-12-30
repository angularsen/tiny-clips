using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using TinyClips.Core.Editing;

namespace TinyClips.App.ScreenshotEditor;

/// <summary>Draw the same contours and source-pixel text layout as the editor preview.
/// The caller owns the session's rotation, scale and output transform.</summary>
internal static class CalloutPainter
{
    public static void Draw(CanvasDrawingSession ds, AnnotationSnapshot a)
    {
        var b = new RectD(a.Bounds.X, a.Bounds.Y, a.Bounds.Width, a.Bounds.Height);
        var tips = a.Points.Select(p => new PointD(p.X, p.Y)).ToArray();
        var drawing = CalloutConnectorGeometry.Drawing(b, tips, a.TextBoxStyle, a.PointerWidth, a.CalloutShape,
            a.CalloutPointer ?? CalloutPointerStyle.Wedge, a.FontSize);
        using (var geometry = CalloutWin2DGeometry.Body(ds, drawing))
        {
            ds.FillGeometry(geometry, a.TextBoxStyle.BackgroundColor);
            if (a.TextBoxStyle.BorderWidth > 0 && a.TextBoxStyle.BorderColor.A > 0)
            {
                using var stroke = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
                ds.DrawGeometry(geometry, a.TextBoxStyle.BorderColor, (float)a.TextBoxStyle.BorderWidth, stroke);
            }
        }
        using (var ink = CalloutWin2DGeometry.Ink(ds, drawing))
        {
            if (ink is not null) ds.FillGeometry(ink, CalloutPointerStyle.InkColor(a.TextBoxStyle));
        }

        var area = a.CalloutInk.Apply(CalloutGeometry.TextArea(b, a.CalloutShape, a.TextBoxStyle));
        using var format = CalloutTextMetrics.Format(a.FontFamily, a.FontSize, a.Bold, a.Italic);
        if (!a.UsesCalloutSoftWrap) format.WordWrapping = CanvasWordWrapping.NoWrap;
        using var layout = new CanvasTextLayout(ds, a.Text, format, (float)area.Width, 0);
        if (a.Underline) layout.SetUnderline(0, a.Text.Length, true);
        if (a.Strikethrough) layout.SetStrikethrough(0, a.Text.Length, true);
        ds.DrawTextLayout(layout, new Vector2((float)area.X, (float)area.Y), a.Color);
    }
}
