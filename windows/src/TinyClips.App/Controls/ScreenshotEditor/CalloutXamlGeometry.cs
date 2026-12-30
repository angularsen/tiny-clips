using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI.Xaml.Media;
using TinyClips.Core.Editing;
using Windows.Foundation;

namespace TinyClips.App.ScreenshotEditor;

internal static class CalloutXamlGeometry
{
    /// <summary>The classic wedge callout body (used where no pointer style applies).</summary>
    public static PathGeometry Create(RectD body, IReadOnlyList<PointD> tips, TextBoxStyle style, double width, CalloutShape shape,
        double scale = 1, double offsetX = 0, double offsetY = 0) =>
        Body(CalloutConnectorGeometry.Drawing(body, tips, style, width, shape, CalloutPointerStyle.Wedge, 0), scale, offsetX, offsetY);

    public static PathGeometry Body(CalloutDrawing drawing, double scale = 1, double offsetX = 0, double offsetY = 0)
    {
        Point Place(PointD p) => new(p.X * scale + offsetX, p.Y * scale + offsetY);
        if (drawing.MergeBody)
        {
            // Overlapping pointers: XAML has no geometry union, so merge with Win2D and copy the result.
            using var merged = CalloutWin2DGeometry.Body(CanvasDevice.GetSharedDevice(), drawing);
            var receiver = new XamlPathReceiver(v => Place(new PointD(v.X, v.Y)), scale);
            merged.SendPathTo(receiver);
            return receiver.Geometry;
        }
        var geometry = new PathGeometry { FillRule = FillRule.Nonzero };
        foreach (var contour in drawing.Body)
        {
            var figure = new PathFigure { StartPoint = Place(contour.Start), IsClosed = true, IsFilled = true };
            foreach (var segment in contour.Segments)
            {
                var end = Place(segment.End);
                if (segment.Arc is { } arc)
                    figure.Segments.Add(new ArcSegment { Point = end, Size = new Size(arc.RadiusX * scale, arc.RadiusY * scale),
                        SweepDirection = SweepDirection.Clockwise, IsLargeArc = false });
                else if (segment.Control is { } control)
                    figure.Segments.Add(new QuadraticBezierSegment { Point1 = Place(control), Point2 = end });
                else
                    figure.Segments.Add(new LineSegment { Point = end });
            }
            geometry.Figures.Add(figure);
        }
        return geometry;
    }

    /// <summary>Connector polygons, filled with the ink color over the body.</summary>
    public static PathGeometry Ink(CalloutDrawing drawing, double scale = 1, double offsetX = 0, double offsetY = 0)
    {
        Point Place(PointD p) => new(p.X * scale + offsetX, p.Y * scale + offsetY);
        var geometry = new PathGeometry { FillRule = FillRule.Nonzero };
        foreach (var polygon in drawing.Ink)
        {
            var figure = new PathFigure { StartPoint = Place(polygon[0]), IsClosed = true, IsFilled = true };
            for (var i = 1; i < polygon.Length; i++) figure.Segments.Add(new LineSegment { Point = Place(polygon[i]) });
            geometry.Figures.Add(figure);
        }
        return geometry;
    }

    private sealed class XamlPathReceiver(Func<Vector2, Point> place, double scale) : ICanvasPathReceiver
    {
        private PathFigure? _figure;
        public PathGeometry Geometry { get; } = new() { FillRule = FillRule.Nonzero };

        public void BeginFigure(Vector2 startPoint, CanvasFigureFill figureFill)
        {
            _figure = new PathFigure { StartPoint = place(startPoint), IsFilled = true };
            Geometry.Figures.Add(_figure);
        }

        public void AddArc(Vector2 endPoint, float radiusX, float radiusY, float rotationAngle,
            CanvasSweepDirection sweepDirection, CanvasArcSize arcSize) =>
            _figure?.Segments.Add(new ArcSegment
            {
                Point = place(endPoint),
                Size = new Size(radiusX * scale, radiusY * scale),
                RotationAngle = rotationAngle * 180 / Math.PI,
                SweepDirection = sweepDirection == CanvasSweepDirection.Clockwise
                    ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                IsLargeArc = arcSize == CanvasArcSize.Large,
            });

        public void AddCubicBezier(Vector2 controlPoint1, Vector2 controlPoint2, Vector2 endPoint) =>
            _figure?.Segments.Add(new BezierSegment
            {
                Point1 = place(controlPoint1), Point2 = place(controlPoint2), Point3 = place(endPoint),
            });

        public void AddLine(Vector2 endPoint) => _figure?.Segments.Add(new LineSegment { Point = place(endPoint) });

        public void AddQuadraticBezier(Vector2 controlPoint, Vector2 endPoint) =>
            _figure?.Segments.Add(new QuadraticBezierSegment { Point1 = place(controlPoint), Point2 = place(endPoint) });

        public void SetFilledRegionDetermination(CanvasFilledRegionDetermination filledRegionDetermination) =>
            Geometry.FillRule = filledRegionDetermination == CanvasFilledRegionDetermination.Winding
                ? FillRule.Nonzero : FillRule.EvenOdd;

        public void SetSegmentOptions(CanvasFigureSegmentOptions figureSegmentOptions) { }

        public void EndFigure(CanvasFigureLoop figureLoop)
        {
            if (_figure is not null) _figure.IsClosed = figureLoop == CanvasFigureLoop.Closed;
            _figure = null;
        }
    }
}
