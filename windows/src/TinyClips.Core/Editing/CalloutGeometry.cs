namespace TinyClips.Core.Editing;

public enum CalloutEdge
{
    Top,
    Right,
    Bottom,
    Left,
}

/// <summary>Pointer base points in clockwise order around the body.</summary>
public readonly record struct CalloutAttachment(CalloutEdge Edge, PointD First, PointD Second);

public readonly record struct CalloutArc(PointD Center, double RadiusX, double RadiusY, double Start, double Sweep)
{
    public PointD At(double fraction) => new(
        Center.X + RadiusX * Math.Cos(Start + Sweep * fraction),
        Center.Y + RadiusY * Math.Sin(Start + Sweep * fraction));
}

/// <summary>A line, quadratic curve, or clockwise elliptical arc (at most half a turn).</summary>
public readonly record struct CalloutPathSegment(PointD End, PointD? Control = null, CalloutArc? Arc = null);

/// <summary>One closed contour, shared by live preview and flattened output.</summary>
public sealed record CalloutPath(PointD Start, IReadOnlyList<CalloutPathSegment> Segments);

/// <summary>Callout pointer placement in top-left source-image coordinates.</summary>
public static class CalloutGeometry
{
    public static double TextFactor(CalloutShape shape) => shape switch
    {
        CalloutShape.Oval => 1 / Math.Sqrt(2),
        CalloutShape.Thought => 0.56,
        _ => 1,
    };

    public static RectD TextArea(RectD body, CalloutShape shape, TextBoxStyle style)
    {
        var factor = TextFactor(shape);
        var inset = style.Padding + style.BorderWidth / 2;
        var width = Math.Max(0, body.Width * factor - 2 * inset);
        var height = Math.Max(0, body.Height * factor - 2 * inset);
        return new(body.Center.X - width / 2, body.Center.Y - height / 2, width, height);
    }

    public static double BodyExtent(double textExtent, CalloutShape shape, TextBoxStyle style) =>
        (textExtent + 2 * style.Padding + style.BorderWidth) / TextFactor(shape);

    /// <summary>Conservative visual bounds of the rotated contour including its centered outline.</summary>
    public static RectD VisualBounds(RectD body, PointD tip, double radius, double pointerWidth,
        double rotation, double outlineWidth, CalloutShape shape = CalloutShape.Rectangle) =>
        VisualBounds(body, [tip], radius, pointerWidth, rotation, outlineWidth, shape);

    /// <summary>Visual bounds for a callout with any number of pointers (including none).</summary>
    public static RectD VisualBounds(RectD body, IReadOnlyList<PointD> tips, double radius, double pointerWidth,
        double rotation, double outlineWidth, CalloutShape shape = CalloutShape.Rectangle)
    {
        var center = body.Center;
        var points = new List<PointD>();
        if (shape != CalloutShape.Oval)
            points.AddRange(RotatableAnnotationGeometry.Corners(body, rotation));
        else
        {
            // Only the oval is bounded by the rotated inscribed ellipse.
            var (sin, cos) = Math.SinCos(rotation * Math.PI / 180);
            var dx = double.Hypot(body.Width * cos, body.Height * sin) / 2;
            var dy = double.Hypot(body.Width * sin, body.Height * cos) / 2;
            points.Add(new(center.X - dx, center.Y - dy));
            points.Add(new(center.X + dx, center.Y + dy));
        }
        foreach (var tip in tips)
        {
            if (!HasPointer(body, tip, radius, pointerWidth, shape)) continue;
            if (shape == CalloutShape.Thought)
            {
                foreach (var dot in ThoughtDots(body, tip, pointerWidth))
                {
                    var c = RotatableAnnotationGeometry.Rotate(dot.Center, center, rotation);
                    points.Add(new(c.X - dot.Radius, c.Y - dot.Radius));
                    points.Add(new(c.X + dot.Radius, c.Y + dot.Radius));
                }
            }
            else
                points.Add(RotatableAnnotationGeometry.Rotate(tip, center, rotation));
        }
        var half = Math.Max(0, outlineWidth) / 2;
        var left = points.Min(p => p.X) - half;
        var top = points.Min(p => p.Y) - half;
        return new RectD(left, top, points.Max(p => p.X) + half - left, points.Max(p => p.Y) + half - top);
    }

    /// <summary>Rebases a local tip when the body center changes while keeping its visual position.</summary>
    public static PointD RebaseTip(PointD tip, RectD oldBody, RectD newBody, double rotation)
    {
        var world = RotatableAnnotationGeometry.Rotate(tip, oldBody.Center, rotation);
        return RotatableAnnotationGeometry.Rotate(world, newBody.Center, -rotation);
    }

    private static double EllipseDistance(RectD b, PointD p) =>
        double.Hypot((p.X - b.Center.X) / (b.Width / 2), (p.Y - b.Center.Y) / (b.Height / 2));

    public static bool HasPointer(RectD body, PointD tip, double radius, double width, CalloutShape shape) =>
        shape == CalloutShape.Rectangle ? Attachment(body, tip, radius, width) is not null
            : width > 0 && body.Width > 0 && body.Height > 0 && EllipseDistance(body, tip) > 1;

    public static IReadOnlyList<CalloutPath> Contours(RectD body, PointD tip, double radius,
        double pointerWidth, CalloutShape shape) => Contours(body, [tip], radius, pointerWidth, shape);

    /// <summary>Contours for a callout with any number of pointers. With no tips (or only tips
    /// inside the body) this is the plain body.</summary>
    public static IReadOnlyList<CalloutPath> Contours(RectD body, IReadOnlyList<PointD> tips, double radius,
        double pointerWidth, CalloutShape shape)
    {
        if (body.Width <= 0 || body.Height <= 0) return [];
        if (shape == CalloutShape.Rectangle) return [BuildPath(body, tips, radius, pointerWidth)];
        var c = body.Center;
        var rx = body.Width / 2;
        var ry = body.Height / 2;

        if (shape == CalloutShape.Oval)
        {
            var wedges = new List<(double Angle, double Delta, PointD Tip)>();
            foreach (var tip in tips)
            {
                if (!HasPointer(body, tip, radius, pointerWidth, shape)) continue;
                var angle = Math.Atan2((tip.Y - c.Y) / ry, (tip.X - c.X) / rx);
                var tangent = double.Hypot(rx * Math.Sin(angle), ry * Math.Cos(angle));
                var delta = Math.Min(Math.PI / 3, Math.Asin(Math.Min(1, pointerWidth / (2 * tangent))));
                delta = Math.Min(delta, Math.Acos(1 / EllipseDistance(body, tip)));
                wedges.Add((angle, delta, tip));
            }
            if (wedges.Count == 0)
            {
                // Keep the historical start angle for a single hidden tip.
                var tip = tips.Count > 0 ? tips[0] : c;
                return [EllipsePath(c, rx, ry, Math.Atan2((tip.Y - c.Y) / ry, (tip.X - c.X) / rx), 0, tip)];
            }
            if (wedges.Count == 1) return [EllipsePath(c, rx, ry, wedges[0].Angle, wedges[0].Delta, wedges[0].Tip)];
            return [MultiWedgeEllipsePath(c, rx, ry, wedges)];
        }

        var paths = new List<CalloutPath> { ThoughtCloudGeometry.Build(body) };
        foreach (var tip in tips)
            foreach (var dot in ThoughtDots(body, tip, pointerWidth))
                paths.Add(EllipsePath(dot.Center, dot.Radius, dot.Radius, 0, 0, default));
        return paths;
    }

    // One closed ellipse with a wedge per pointer, walked clockwise by angle. Neighbouring wedges
    // that would overlap meet halfway between their tips instead, so the contour never folds back.
    private static CalloutPath MultiWedgeEllipsePath(PointD center, double rx, double ry,
        List<(double Angle, double Delta, PointD Tip)> wedges)
    {
        const double turn = 2 * Math.PI;
        var sorted = wedges
            .Select(w => (Angle: ((w.Angle % turn) + turn) % turn, w.Delta, w.Tip))
            .OrderBy(w => w.Angle)
            .ToArray();
        var n = sorted.Length;
        var lo = sorted.Select(w => w.Angle - w.Delta).ToArray();
        var hi = sorted.Select(w => w.Angle + w.Delta).ToArray();
        for (var i = 0; i < n; i++)
        {
            var next = (i + 1) % n;
            var wrap = next == 0 ? turn : 0;
            if (hi[i] > lo[next] + wrap)
            {
                var mid = (sorted[i].Angle + sorted[next].Angle + wrap) / 2;
                hi[i] = mid;
                lo[next] = mid - wrap;
            }
        }

        PointD At(double angle) => new(center.X + rx * Math.Cos(angle), center.Y + ry * Math.Sin(angle));
        var start = At(hi[0]);
        var segments = new List<CalloutPathSegment>();
        for (var i = 0; i < n; i++)
        {
            var next = (i + 1) % n;
            var from = hi[i];
            var to = lo[next] + (next == 0 ? turn : 0);
            var sweep = to - from;
            // Renderers draw each arc as a small arc, so split anything past half a turn.
            var pieces = sweep > Math.PI ? 2 : 1;
            for (var piece = 0; piece < pieces && sweep > 1e-9; piece++)
            {
                var arc = new CalloutArc(center, rx, ry, from + sweep * piece / pieces, sweep / pieces);
                segments.Add(new(arc.At(1), Arc: arc));
            }
            segments.Add(new(sorted[next].Tip));
            segments.Add(new(next == 0 ? start : At(hi[next])));
        }
        return new(start, segments);
    }

    // Replace the small arc facing the tip with two lines. There is no separate triangle
    // to double-paint translucent fill or leave an outline across the pointer base.
    private static CalloutPath EllipsePath(PointD center, double rx, double ry, double angle, double delta, PointD tip)
    {
        var first = new CalloutArc(center, rx, ry, angle + delta, Math.PI - delta);
        var second = first with { Start = angle + Math.PI };
        var start = first.At(0);
        var segments = new List<CalloutPathSegment>
        {
            new(first.At(1), Arc: first),
            new(delta > 0 ? second.At(1) : start, Arc: second),
        };
        if (delta > 0)
        {
            segments.Add(new(tip));
            segments.Add(new(start));
        }
        return new(start, segments);
    }

    public const int MaximumThoughtDots = 12;

    /// <summary>
    /// The thought trail: dots shrinking from the cloud to the tip. A short trail has three; a
    /// longer one adds dots so the space between neighbours stays about one dot wide instead of
    /// stretching when the dots reach their maximum size.
    /// </summary>
    private static IEnumerable<(PointD Center, double Radius)> ThoughtDots(RectD body, PointD tip, double width)
    {
        var distance = EllipseDistance(body, tip);
        if (width <= 0 || !(distance > 1)) yield break;
        var c = body.Center;
        var boundary = new PointD(c.X + (tip.X - c.X) / distance, c.Y + (tip.Y - c.Y) / distance);
        var gap = RotatableAnnotationGeometry.Distance(boundary, tip);
        var radius = Math.Min(width / 2, gap * 0.14);
        if (radius <= 0) yield break;
        PointD Along(double length) => new(boundary.X + (tip.X - boundary.X) * length / gap,
            boundary.Y + (tip.Y - boundary.Y) * length / gap);
        double Radius(int i, int n) => radius * Math.Pow(0.4, i / (double)(n - 1));

        // The first dot sits as close to the cloud on a long trail as on a short one.
        var start = Math.Min(0.22 * gap, 1.6 * radius);
        var count = 3;
        for (; count < MaximumThoughtDots; count++)
        {
            // Centre-to-centre spacing over the sum of neighbouring radii. Two leaves a gap of
            // about one dot between neighbours, which is what three dots have on a short trail.
            var end = gap - Radius(count - 1, count);
            var pairs = 0.0;
            for (var i = 0; i < count - 1; i++) pairs += Radius(i, count) + Radius(i + 1, count);
            if ((end - start) / pairs <= 2.05) break;
        }
        var last = gap - Radius(count - 1, count);
        var total = 0.0;
        for (var i = 0; i < count - 1; i++) total += Radius(i, count) + Radius(i + 1, count);
        var at = start;
        for (var i = 0; i < count; i++)
        {
            yield return (Along(at), Radius(i, count));
            if (i < count - 1) at += (last - start) * (Radius(i, count) + Radius(i + 1, count)) / total;
        }
    }

    /// <summary>Test each filled contour separately; the spaces between thought dots are not a tail.</summary>
    public static bool Contains(RectD body, PointD tip, double radius, double width, CalloutShape shape,
        PointD point, double tolerance) => Contains(body, [tip], radius, width, shape, point, tolerance);

    public static bool Contains(RectD body, IReadOnlyList<PointD> tips, double radius, double width, CalloutShape shape,
        PointD point, double tolerance)
    {
        var reach = tolerance + (shape == CalloutShape.Thought ? width / 2 : 0);
        double left = body.Left, top = body.Top, right = body.Right, bottom = body.Bottom;
        foreach (var tip in tips)
        {
            left = Math.Min(left, tip.X);
            top = Math.Min(top, tip.Y);
            right = Math.Max(right, tip.X);
            bottom = Math.Max(bottom, tip.Y);
        }
        if (point.X < left - reach || point.X > right + reach ||
            point.Y < top - reach || point.Y > bottom + reach) return false;
        foreach (var path in Contours(body, tips, radius, width, shape))
        {
            var polygon = new List<PointD> { path.Start };
            foreach (var segment in path.Segments)
            {
                var start = polygon[^1];
                // Flatten only for picking, to subpixel accuracy at normal screenshot sizes.
                if (segment.Arc is { } arc)
                {
                    var n = Math.Clamp((int)Math.Ceiling(arc.Sweep * Math.Sqrt(Math.Max(arc.RadiusX, arc.RadiusY))), 2, 512);
                    for (var i = 1; i < n; i++) polygon.Add(arc.At((double)i / n));
                }
                else if (segment.Control is { } control)
                {
                    var deviation = double.Hypot(start.X - 2 * control.X + segment.End.X,
                        start.Y - 2 * control.Y + segment.End.Y);
                    var n = Math.Clamp((int)Math.Ceiling(Math.Sqrt(deviation)), 1, 512);
                    for (var i = 1; i < n; i++)
                        polygon.Add(ArrowGeometry.PointOnCurve(start, control, segment.End, (double)i / n));
                }
                polygon.Add(segment.End);
            }
            if (ArrowGeometry.OutlineContains(polygon, point, tolerance)) return true;
        }
        return false;
    }

    public static CalloutPath BuildPath(RectD body, PointD tip, double cornerRadius, double pointerWidth) =>
        BuildPath(body, [tip], cornerRadius, pointerWidth);

    public static CalloutPath BuildPath(RectD body, IReadOnlyList<PointD> tips, double cornerRadius, double pointerWidth)
    {
        var radius = Math.Clamp(cornerRadius, 0, Math.Min(body.Width, body.Height) / 2);
        var attachments = new List<(CalloutAttachment Attachment, PointD Tip)>();
        foreach (var tip in tips)
        {
            if (Attachment(body, tip, radius, pointerWidth) is { } attachment) attachments.Add((attachment, tip));
        }
        var segments = new List<CalloutPathSegment>();
        void Line(PointD point) => segments.Add(new(point));
        void Corner(PointD control, PointD end) => segments.Add(new(end, control));
        void Edge(CalloutEdge edge, PointD end)
        {
            // Pointers on one edge are walked clockwise. Overlapping pointers make the contour
            // cross itself; that still fills correctly with the nonzero rule, and renderers merge
            // it into one outline (see the Windows CalloutWin2DGeometry) so no border runs inside.
            foreach (var (a, tip) in attachments.Where(x => x.Attachment.Edge == edge)
                         .OrderBy(x => Along(edge, x.Attachment.First)))
            {
                Line(a.First);
                Line(tip);
                Line(a.Second);
            }
            Line(end);
        }

        var left = body.X;
        var top = body.Y;
        var right = left + body.Width;
        var bottom = top + body.Height;
        Edge(CalloutEdge.Top, new(right - radius, top));
        Corner(new(right, top), new(right, top + radius));
        Edge(CalloutEdge.Right, new(right, bottom - radius));
        Corner(new(right, bottom), new(right - radius, bottom));
        Edge(CalloutEdge.Bottom, new(left + radius, bottom));
        Corner(new(left, bottom), new(left, bottom - radius));
        Edge(CalloutEdge.Left, new(left, top + radius));
        Corner(new(left, top), new(left + radius, top));
        return new CalloutPath(new(left + radius, top), segments);
    }

    // Distance along an edge in its clockwise direction.
    private static double Along(CalloutEdge edge, PointD p) => edge switch
    {
        CalloutEdge.Top => p.X,
        CalloutEdge.Right => p.Y,
        CalloutEdge.Bottom => -p.X,
        _ => -p.Y,
    };

    /// <summary>
    /// Finds an attachment on a straight section of the rounded body. Returns no attachment
    /// when the tip is in or on the body, or when the edge has no usable straight section.
    /// </summary>
    public static CalloutAttachment? Attachment(RectD body, PointD tip, double cornerRadius, double pointerWidth)
    {
        if (!double.IsFinite(body.X) || !double.IsFinite(body.Y)
            || !double.IsFinite(body.Width) || !double.IsFinite(body.Height)
            || !double.IsFinite(tip.X) || !double.IsFinite(tip.Y)
            || !double.IsFinite(cornerRadius) || !double.IsFinite(pointerWidth)
            || body.Width <= 0 || body.Height <= 0 || pointerWidth <= 0)
        {
            return null;
        }

        var left = body.X;
        var top = body.Y;
        var right = left + body.Width;
        var bottom = top + body.Height;
        if (!double.IsFinite(right) || !double.IsFinite(bottom))
        {
            return null;
        }
        if (tip.X >= left && tip.X <= right && tip.Y >= top && tip.Y <= bottom)
        {
            return null;
        }

        var radius = Math.Clamp(cornerRadius, 0, Math.Min(body.Width, body.Height) / 2);
        var dx = Math.Max(Math.Max(left - tip.X, tip.X - right), 0);
        var dy = Math.Max(Math.Max(top - tip.Y, tip.Y - bottom), 0);
        if (dy >= dx)
        {
            var half = Math.Min(pointerWidth / 2, Math.Max(0, body.Width / 2 - radius));
            if (half <= 0)
            {
                return null;
            }
            // Not Math.Clamp: on a fractional-pixel body a pointer that fills the straight edge
            // can leave the upper bound one rounding step below the lower one.
            var x = Math.Max(left + radius + half, Math.Min(tip.X, right - radius - half));
            return tip.Y < top
                ? new(CalloutEdge.Top, new(x - half, top), new(x + half, top))
                : new(CalloutEdge.Bottom, new(x + half, bottom), new(x - half, bottom));
        }

        var verticalHalf = Math.Min(pointerWidth / 2, Math.Max(0, body.Height / 2 - radius));
        if (verticalHalf <= 0)
        {
            return null;
        }
        var y = Math.Max(top + radius + verticalHalf, Math.Min(tip.Y, bottom - radius - verticalHalf));
        return tip.X > right
            ? new(CalloutEdge.Right, new(right, y - verticalHalf), new(right, y + verticalHalf))
            : new(CalloutEdge.Left, new(left, y + verticalHalf), new(left, y - verticalHalf));
    }
}
