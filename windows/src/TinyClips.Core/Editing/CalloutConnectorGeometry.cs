namespace TinyClips.Core.Editing;

/// <summary>
/// Everything a renderer draws for a callout. <see cref="Body"/> is filled with the bubble's fill
/// and outlined with its border; when <see cref="MergeBody"/> is set its contours overlap and must
/// be merged into one outline first. <see cref="Ink"/> holds connector polygons, all wound the
/// same way, filled (nonzero) with <see cref="CalloutPointerStyle.InkColor"/> after the body.
/// </summary>
public sealed record CalloutDrawing(IReadOnlyList<CalloutPath> Body, bool MergeBody, IReadOnlyList<PointD[]> Ink);

/// <summary>Connector pointers for callouts: a line from the bubble's edge to each tip, with
/// optional dashes, taper, bend, and an arrowhead or dot at either end. Image-pixel coordinates,
/// unrotated, like the rest of <see cref="CalloutGeometry"/>.</summary>
public static class CalloutConnectorGeometry
{
    private const int CurveSamples = 64;
    private const int CapSegments = 8;
    private const int DotSegments = 20;

    /// <summary>Whether a callout of this shape draws connectors; thought bubbles keep their dots.</summary>
    public static bool UsesConnectors(CalloutShape shape, CalloutPointerStyle style) =>
        style.IsConnector && shape != CalloutShape.Thought;

    public static CalloutDrawing Drawing(RectD body, IReadOnlyList<PointD> tips, TextBoxStyle style, double pointerWidth,
        CalloutShape shape, CalloutPointerStyle pointer, double fontSize)
    {
        var radius = style.CornerRadius;
        if (!UsesConnectors(shape, pointer))
        {
            var contours = CalloutGeometry.Contours(body, tips, radius, pointerWidth, shape);
            var visible = tips.Count(t => CalloutGeometry.HasPointer(body, t, radius, pointerWidth, shape));
            return new(contours, visible > 1, []);
        }
        var plain = CalloutGeometry.Contours(body, Array.Empty<PointD>(), radius, pointerWidth, shape);
        var ink = Connectors(body, tips, style, pointerWidth, shape, pointer, fontSize);
        if (!pointer.Merged) return new(plain, false, ink);
        var merged = plain.ToList();
        foreach (var polygon in ink)
            merged.Add(new CalloutPath(polygon[0], polygon.Skip(1).Select(p => new CalloutPathSegment(p)).ToArray()));
        return new(merged, ink.Count > 0, []);
    }

    /// <summary>Connector polygons for every tip that shows a pointer.</summary>
    public static IReadOnlyList<PointD[]> Connectors(RectD body, IReadOnlyList<PointD> tips, TextBoxStyle style,
        double pointerWidth, CalloutShape shape, CalloutPointerStyle pointer, double fontSize)
    {
        if (!UsesConnectors(shape, pointer)) return [];
        var result = new List<PointD[]>();
        foreach (var tip in tips)
        {
            // The wedge's size does not apply to connectors; only a zero size would hide them.
            if (!CalloutGeometry.HasPointer(body, tip, style.CornerRadius, Math.Max(1, pointerWidth), shape)) continue;
            result.AddRange(Build(body, tip, style.CornerRadius, style.BorderWidth, shape, pointer, pointer.ResolvedWidth(fontSize)));
        }
        return result;
    }

    /// <summary>Hit test for any pointer style: the body with its wedges, or the plain body and
    /// its connectors.</summary>
    public static bool Contains(RectD body, IReadOnlyList<PointD> tips, TextBoxStyle style, double pointerWidth,
        CalloutShape shape, CalloutPointerStyle pointer, double fontSize, PointD point, double tolerance)
    {
        if (!UsesConnectors(shape, pointer))
            return CalloutGeometry.Contains(body, tips, style.CornerRadius, pointerWidth, shape, point, tolerance);
        return CalloutGeometry.Contains(body, Array.Empty<PointD>(), style.CornerRadius, pointerWidth, shape, point, tolerance)
            || Connectors(body, tips, style, pointerWidth, shape, pointer, fontSize)
                .Any(polygon => ArrowGeometry.OutlineContains(polygon, point, tolerance));
    }

    /// <summary><see cref="CalloutGeometry.VisualBounds(RectD, IReadOnlyList{PointD}, double, double, double, double, CalloutShape)"/>
    /// grown to cover connectors, whose heads, dots and bends can reach past the tips.</summary>
    public static RectD VisualBounds(RectD body, IReadOnlyList<PointD> tips, TextBoxStyle style, double pointerWidth,
        CalloutShape shape, CalloutPointerStyle pointer, double fontSize, double rotation)
    {
        var bounds = CalloutGeometry.VisualBounds(body, tips, style.CornerRadius, pointerWidth, rotation, style.BorderWidth, shape);
        if (!UsesConnectors(shape, pointer)) return bounds;
        double left = bounds.Left, top = bounds.Top, right = bounds.Right, bottom = bounds.Bottom;
        var pad = pointer.Merged ? Math.Max(0, style.BorderWidth) / 2 : 0;
        foreach (var polygon in Connectors(body, tips, style, pointerWidth, shape, pointer, fontSize))
        foreach (var local in polygon)
        {
            var p = RotatableAnnotationGeometry.Rotate(local, body.Center, rotation);
            left = Math.Min(left, p.X - pad);
            top = Math.Min(top, p.Y - pad);
            right = Math.Max(right, p.X + pad);
            bottom = Math.Max(bottom, p.Y + pad);
        }
        return new RectD(left, top, right - left, bottom - top);
    }

    /// <summary>Where the ray from the body's center toward <paramref name="toward"/> leaves the
    /// body's outline (the rounded rectangle, or the ellipse for ovals and thought bubbles).</summary>
    public static PointD BoundaryPoint(RectD body, double cornerRadius, CalloutShape shape, PointD toward)
    {
        var c = body.Center;
        var d = Sub(toward, c);
        if (Length(d) < 1e-9 || body.Width <= 0 || body.Height <= 0) return c;
        double hw = body.Width / 2, hh = body.Height / 2;
        if (shape != CalloutShape.Rectangle)
        {
            var s = 1 / double.Hypot(d.X / hw, d.Y / hh);
            return Add(c, Mul(d, s));
        }
        var t = Math.Min(Math.Abs(d.X) > 1e-12 ? hw / Math.Abs(d.X) : double.MaxValue,
            Math.Abs(d.Y) > 1e-12 ? hh / Math.Abs(d.Y) : double.MaxValue);
        var q = Mul(d, t);
        var r = Math.Clamp(cornerRadius, 0, Math.Min(hw, hh));
        if (r > 0 && Math.Abs(q.X) > hw - r && Math.Abs(q.Y) > hh - r)
        {
            var k = new PointD(Math.Sign(q.X) * (hw - r), Math.Sign(q.Y) * (hh - r));
            var a = Dot(d, d);
            var b = -2 * Dot(d, k);
            var cc = Dot(k, k) - r * r;
            var disc = b * b - 4 * a * cc;
            if (disc >= 0) t = (-b + Math.Sqrt(disc)) / (2 * a);
        }
        return Add(c, Mul(d, t));
    }

    /// <summary>The filled polygons of one connector, from the body's edge to <paramref name="tip"/>.</summary>
    public static IReadOnlyList<PointD[]> Build(RectD body, PointD tip, double cornerRadius, double borderWidth,
        CalloutShape shape, CalloutPointerStyle style, double width)
    {
        style = style.Normalized();
        width = Math.Max(0.5, width);
        var c = body.Center;
        var edge = BoundaryPoint(body, cornerRadius, shape, tip);
        var outward = Normalize(Sub(tip, c), new PointD(0, 1));
        // A merged connector starts inside the bubble so the union is seamless; a separate one
        // starts on the outside of the border so it touches the outline without covering it.
        var start = style.Merged
            ? Sub(edge, Mul(outward, Math.Min(width * 1.5, Length(Sub(edge, c)) * 0.5)))
            : Add(edge, Mul(outward, Math.Max(0, borderWidth) / 2));
        if (Dot(Sub(tip, start), outward) <= 1) return [];

        var curve = new Curve(start, ArrowGeometry.Control(start, tip, style.Bend), tip);
        var length = curve.Length;
        var polygons = new List<PointD[]>();
        double HalfAt(double s) => width / 2 * (1 - style.Taper * (1 - s / length));

        double from = 0, to = length;
        var headLength = Math.Min(style.HeadScale * ArrowGeometry.HeadLength(width), 0.45 * length);
        // A dot at the end of a dotted line is only a little larger than the line's own dots.
        var dotRadius = Math.Max(width * (style.Dash == CalloutLineDash.Dotted ? 0.8 : 1.1), 3) * style.HeadScale;
        switch (style.End)
        {
            case CalloutLineEnd.Arrow:
                polygons.Add(Head(tip, Normalize(Sub(tip, curve.At(length - headLength)), outward), headLength, style.Merged));
                to = length - headLength * Math.Cos(ArrowGeometry.HeadSpread) * 0.9;
                break;
            case CalloutLineEnd.Dot:
                polygons.Add(Circle(tip, dotRadius));
                to = length - dotRadius * 0.5;
                break;
        }
        switch (style.Start)
        {
            case CalloutLineEnd.Arrow:
                var startHead = Math.Min(style.HeadScale * ArrowGeometry.HeadLength(width), 0.45 * length);
                polygons.Add(Head(start, Normalize(Sub(start, curve.At(startHead)), Mul(outward, -1)), startHead, style.Merged));
                from = startHead * Math.Cos(ArrowGeometry.HeadSpread) * 0.9;
                break;
            case CalloutLineEnd.Dot:
                polygons.Add(Circle(start, dotRadius));
                from = dotRadius * 0.5;
                break;
        }
        if (to <= from) return Oriented(polygons);

        switch (style.Dash)
        {
            case CalloutLineDash.Dashed:
            {
                var dash = Math.Max(3 * width, 6);
                var gap = Math.Max(2 * width, 4);
                for (var s = from; s < to; s += dash + gap)
                    polygons.Add(Ribbon(curve, s, Math.Min(to, s + dash), HalfAt, roundStart: false, roundEnd: false));
                break;
            }
            case CalloutLineDash.Dotted:
            {
                var spacing = Math.Max(2.5 * width, 6);
                var clear = spacing - width;
                // Keep the same clear space next to an end dot or head as between the dots, and
                // start a separate line's first dot on the outline instead of across it.
                var first = style.Start == CalloutLineEnd.None ? (style.Merged ? from : from + width / 2)
                    : from + (style.Start == CalloutLineEnd.Dot ? dotRadius * 0.5 : 0) + clear + width / 2;
                var last = style.End == CalloutLineEnd.Dot ? to - dotRadius * 0.5 - clear - width / 2
                    : style.End == CalloutLineEnd.None ? to - width / 2 : to;
                if (last <= first)
                {
                    if (style.End == CalloutLineEnd.None) polygons.Add(Circle(curve.At(first), Math.Max(0.5, HalfAt(first))));
                    break;
                }
                var count = Math.Max(1, (int)Math.Round((last - first) / spacing));
                var step = (last - first) / count;
                for (var i = 0; i <= count; i++)
                {
                    var s = first + i * step;
                    polygons.Add(Circle(curve.At(s), Math.Max(0.5, HalfAt(s))));
                }
                break;
            }
            default:
                polygons.Add(Ribbon(curve, from, to, HalfAt,
                    roundStart: style.Start == CalloutLineEnd.None && !style.Merged,
                    roundEnd: style.End == CalloutLineEnd.None));
                break;
        }
        return Oriented(polygons);
    }

    private static PointD[] Head(PointD tip, PointD direction, double length, bool merged)
    {
        var angle = Math.Atan2(direction.Y, direction.X);
        // A merged head is a little wider so it reads as an arrow beside the thick shaft.
        var spread = ArrowGeometry.HeadSpread * (merged ? 1.35 : 1);
        return
        [
            new(tip.X - length * Math.Cos(angle + spread), tip.Y - length * Math.Sin(angle + spread)),
            tip,
            new(tip.X - length * Math.Cos(angle - spread), tip.Y - length * Math.Sin(angle - spread)),
        ];
    }

    private static PointD[] Circle(PointD center, double radius)
    {
        var points = new PointD[DotSegments];
        for (var i = 0; i < DotSegments; i++)
        {
            var a = Math.Tau * i / DotSegments;
            points[i] = new(center.X + radius * Math.Cos(a), center.Y + radius * Math.Sin(a));
        }
        return points;
    }

    private static PointD[] Ribbon(Curve curve, double from, double to, Func<double, double> half, bool roundStart, bool roundEnd)
    {
        var stations = new List<double> { from };
        stations.AddRange(curve.Stations.Where(s => s > from && s < to));
        stations.Add(to);
        var left = new List<PointD>(stations.Count);
        var right = new List<PointD>(stations.Count);
        foreach (var s in stations)
        {
            var p = curve.At(s);
            var n = Normal(curve.TangentAt(s));
            var h = half(s);
            left.Add(Sub(p, Mul(n, h)));
            right.Add(Add(p, Mul(n, h)));
        }
        var points = new List<PointD>(left);
        if (roundEnd) AddCap(points, curve.At(to), curve.TangentAt(to), half(to));
        right.Reverse();
        points.AddRange(right);
        if (roundStart) AddCap(points, curve.At(from), Mul(curve.TangentAt(from), -1), half(from));
        return points.ToArray();
    }

    /// <summary>A half circle around <paramref name="center"/>, from the left of travel to the right.</summary>
    private static void AddCap(List<PointD> points, PointD center, PointD direction, double half)
    {
        var n = Normal(direction);
        for (var j = 1; j < CapSegments; j++)
        {
            var phi = Math.PI * j / CapSegments;
            points.Add(Add(Sub(center, Mul(n, half * Math.Cos(phi))), Mul(direction, half * Math.Sin(phi))));
        }
    }

    /// <summary>Winds every polygon the same way, so a nonzero fill unions overlapping pieces.</summary>
    private static IReadOnlyList<PointD[]> Oriented(List<PointD[]> polygons)
    {
        foreach (var polygon in polygons)
        {
            double area = 0;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
                area += (polygon[j].X - polygon[i].X) * (polygon[j].Y + polygon[i].Y);
            if (area < 0) Array.Reverse(polygon);
        }
        return polygons;
    }

    /// <summary>A quadratic curve sampled by arc length.</summary>
    private sealed class Curve
    {
        private readonly PointD[] _points = new PointD[CurveSamples + 1];
        private readonly double[] _lengths = new double[CurveSamples + 1];

        public Curve(PointD start, PointD control, PointD end)
        {
            for (var i = 0; i <= CurveSamples; i++)
            {
                _points[i] = ArrowGeometry.PointOnCurve(start, control, end, (double)i / CurveSamples);
                if (i > 0) _lengths[i] = _lengths[i - 1] + Length(Sub(_points[i], _points[i - 1]));
            }
        }

        public double Length => _lengths[^1];

        public IEnumerable<double> Stations => _lengths;

        public PointD At(double s)
        {
            var i = Index(s);
            var span = _lengths[i + 1] - _lengths[i];
            var f = span > 1e-12 ? Math.Clamp((s - _lengths[i]) / span, 0, 1) : 0;
            return new(_points[i].X + (_points[i + 1].X - _points[i].X) * f, _points[i].Y + (_points[i + 1].Y - _points[i].Y) * f);
        }

        public PointD TangentAt(double s)
        {
            var i = Index(s);
            return Normalize(Sub(_points[i + 1], _points[i]), new PointD(1, 0));
        }

        private int Index(double s)
        {
            var i = Array.BinarySearch(_lengths, s);
            if (i < 0) i = ~i - 1;
            return Math.Clamp(i, 0, CurveSamples - 1);
        }
    }

    private static PointD Normal(PointD direction) => new(-direction.Y, direction.X);

    private static PointD Normalize(PointD v, PointD fallback)
    {
        var length = Length(v);
        return length > 1e-9 ? Mul(v, 1 / length) : fallback;
    }

    private static double Length(PointD v) => Math.Sqrt(v.X * v.X + v.Y * v.Y);

    private static double Dot(PointD a, PointD b) => a.X * b.X + a.Y * b.Y;

    private static PointD Add(PointD a, PointD b) => new(a.X + b.X, a.Y + b.Y);

    private static PointD Sub(PointD a, PointD b) => new(a.X - b.X, a.Y - b.Y);

    private static PointD Mul(PointD a, double k) => new(a.X * k, a.Y * k);
}
