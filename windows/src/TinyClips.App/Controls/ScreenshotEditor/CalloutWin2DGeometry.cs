using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using TinyClips.Core.Editing;

namespace TinyClips.App.ScreenshotEditor;

/// <summary>Win2D geometry for callout contours. With several arrows the single contour can cross
/// itself where arrows overlap; <c>outline</c> merges it into the filled area's true outline so
/// the fill is one shape and the border is drawn once around it.</summary>
internal static class CalloutWin2DGeometry
{
    public static CanvasGeometry Create(ICanvasResourceCreator resources, IReadOnlyList<CalloutPath> contours, bool outline)
    {
        static Vector2 V(PointD p) => new((float)p.X, (float)p.Y);
        using var builder = new CanvasPathBuilder(resources);
        builder.SetFilledRegionDetermination(CanvasFilledRegionDetermination.Winding);
        foreach (var contour in contours)
        {
            builder.BeginFigure(V(contour.Start));
            foreach (var segment in contour.Segments)
            {
                if (segment.Arc is { } arc)
                    builder.AddArc(V(segment.End), (float)arc.RadiusX, (float)arc.RadiusY, 0,
                        CanvasSweepDirection.Clockwise, CanvasArcSize.Small);
                else if (segment.Control is { } control)
                    builder.AddQuadraticBezier(V(control), V(segment.End));
                else builder.AddLine(V(segment.End));
            }
            builder.EndFigure(CanvasFigureLoop.Closed);
        }
        var geometry = CanvasGeometry.CreatePath(builder);
        if (!outline) return geometry;
        var merged = geometry.Outline();
        geometry.Dispose();
        return merged;
    }

    /// <summary>The body of a callout drawing, merged into one outline when its contours overlap.</summary>
    public static CanvasGeometry Body(ICanvasResourceCreator resources, CalloutDrawing drawing) =>
        Create(resources, drawing.Body, drawing.MergeBody);

    /// <summary>Connector polygons as one nonzero geometry (they are all wound the same way).</summary>
    public static CanvasGeometry? Ink(ICanvasResourceCreator resources, CalloutDrawing drawing)
    {
        if (drawing.Ink.Count == 0) return null;
        using var builder = new CanvasPathBuilder(resources);
        builder.SetFilledRegionDetermination(CanvasFilledRegionDetermination.Winding);
        foreach (var polygon in drawing.Ink)
        {
            builder.BeginFigure(new Vector2((float)polygon[0].X, (float)polygon[0].Y));
            for (var i = 1; i < polygon.Length; i++)
                builder.AddLine(new Vector2((float)polygon[i].X, (float)polygon[i].Y));
            builder.EndFigure(CanvasFigureLoop.Closed);
        }
        return CanvasGeometry.CreatePath(builder);
    }
}
