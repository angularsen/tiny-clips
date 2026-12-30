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
    /// <param name="classicThoughtDots">Three dots per thought trail however long it is, as Studio draws them.</param>
    public static IReadOnlyList<CalloutPath> Contours(RectD body, IReadOnlyList<PointD> tips, double radius,
        double pointerWidth, CalloutShape shape, bool classicThoughtDots = false)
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
            foreach (var dot in ThoughtDots(body, tip, pointerWidth, classicThoughtDots))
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
    private static IEnumerable<(PointD Center, double Radius)> ThoughtDots(RectD body, PointD tip, double width,
        bool classic = false)
    {
        var distance = EllipseDistance(body, tip);
        if (width <= 0 || !(distance > 1)) yield break;
        var c = body.Center;
        var boundary = new PointD(c.X + (tip.X - c.X) / distance, c.Y + (tip.Y - c.Y) / distance);
        var gap = RotatableAnnotationGeometry.Distance(boundary, tip);
        var radius = Math.Min(width / 2, gap * 0.14);
        if (radius <= 0) yield break;
        if (classic)
        {
            // Studio keeps the original three dots.
            yield return (Along(0.22 * gap), radius);
            yield return (Along(0.55 * gap), radius * 0.66);
            yield return (Along(gap - radius * 0.40), radius * 0.40);
            yield break;
        }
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
        var outline = new RoundedOutline(body, radius);
        // Each wedge's base is centred on the outline point nearest its tip and follows the
        // outline, so it slides smoothly around a corner instead of jumping to the next edge.
        // Bases that would overlap are spread apart along the outline.
        var c = body.Center;
        var anchors = tips
            .Where(tip => Attachment(body, tip, radius, pointerWidth) is not null)
            .Select(tip => (At: outline.Nearest(tip), Tip: tip))
            // Tips nearest the same point (off a sharp corner) keep the order they go round in.
            .OrderBy(a => a.At).ThenBy(a => Math.Atan2(a.Tip.Y - c.Y, a.Tip.X - c.X))
            .ToList();
        // Narrow the wedges when a small bubble has more than fit side by side with a gap.
        var half = Math.Min(Math.Min(pointerWidth / 2, outline.Length / 8), outline.Length / (4.0 * Math.Max(1, anchors.Count)));
        var spread = Spread(anchors.Select(a => a.At).ToArray(), 3 * half, outline.Length);
        var wedges = anchors.Select((a, i) => (From: spread[i] - half, a.Tip)).ToList();

        // Start on the outline outside every base, so closing the contour never runs across one.
        var start = 0.0;
        foreach (var candidate in wedges.Select(w => w.From + 2 * half).Prepend(0))
        {
            if (wedges.All(w => !outline.Within(candidate, w.From, w.From + 2 * half)))
            {
                start = outline.Wrap(candidate);
                break;
            }
        }

        // Pointers are walked clockwise. Overlapping pointers make the contour cross itself;
        // that still fills correctly with the nonzero rule, and renderers merge it into one
        // outline (see the Windows CalloutWin2DGeometry) so no border runs inside.
        var segments = new List<CalloutPathSegment>();
        var at = 0.0;
        foreach (var (from, tip) in wedges
                     .Select(w => (From: outline.Wrap(w.From - start), w.Tip))
                     .OrderBy(w => w.From))
        {
            if (from > at) outline.Walk(start + at, start + from, segments);
            else segments.Add(new(outline.At(start + from)));
            segments.Add(new(tip));
            at = from + 2 * half;
            segments.Add(new(outline.At(start + at)));
        }
        outline.Walk(start + at, start + outline.Length, segments);
        return new CalloutPath(outline.At(start), segments);
    }

    // Pushes sorted positions on a loop of this length apart until neighbours are at least
    // `spacing` apart, keeping their order, so wedge bases leave a gap between them like separate
    // arrows do. Every overlap is split evenly between both neighbours in the same pass, so a
    // crowd spreads around its middle instead of drifting round the loop.
    private static double[] Spread(double[] positions, double spacing, double length)
    {
        var n = positions.Length;
        if (n < 2 || length <= 0) return positions;
        spacing = Math.Min(spacing, length / n * 0.999);
        var p = (double[])positions.Clone();
        var push = new double[n];
        for (var pass = 0; pass < 2000; pass++)
        {
            Array.Clear(push);
            var moved = false;
            for (var i = 0; i < n; i++)
            {
                var j = (i + 1) % n;
                var overlap = spacing - (p[j] + (j == 0 ? length : 0) - p[i]);
                if (overlap <= 1e-6) continue;
                push[i] -= overlap / 2;
                push[j] += overlap / 2;
                moved = true;
            }
            if (!moved) break;
            for (var i = 0; i < n; i++) p[i] += push[i] * 0.5;
        }
        return p;
    }

    /// <summary>
    /// The rounded body outline as eight clockwise pieces (four edges, four corner curves) from
    /// the start of the top edge, addressed by distance along the outline.
    /// </summary>
    private sealed class RoundedOutline
    {
        private const int Samples = 32;
        private readonly (PointD Start, PointD? Control, PointD End, double Offset, double Length, double[]? Table)[] _pieces;

        public double Length { get; }

        public RoundedOutline(RectD body, double radius)
        {
            double left = body.X, top = body.Y, right = body.Right, bottom = body.Bottom, r = radius;
            var corners = new (PointD Start, PointD? Control, PointD End)[]
            {
                (new(left + r, top), null, new(right - r, top)),
                (new(right - r, top), new(right, top), new(right, top + r)),
                (new(right, top + r), null, new(right, bottom - r)),
                (new(right, bottom - r), new(right, bottom), new(right - r, bottom)),
                (new(right - r, bottom), null, new(left + r, bottom)),
                (new(left + r, bottom), new(left, bottom), new(left, bottom - r)),
                (new(left, bottom - r), null, new(left, top + r)),
                (new(left, top + r), new(left, top), new(left + r, top)),
            };
            _pieces = new (PointD, PointD?, PointD, double, double, double[]?)[corners.Length];
            var offset = 0.0;
            for (var i = 0; i < corners.Length; i++)
            {
                var (a, c, b) = corners[i];
                double[]? table = null;
                double length;
                if (c is { } control)
                {
                    table = new double[Samples + 1];
                    for (var j = 1; j <= Samples; j++)
                    {
                        table[j] = table[j - 1] + RotatableAnnotationGeometry.Distance(
                            ArrowGeometry.PointOnCurve(a, control, b, (j - 1) / (double)Samples),
                            ArrowGeometry.PointOnCurve(a, control, b, j / (double)Samples));
                    }
                    length = table[Samples];
                }
                else length = RotatableAnnotationGeometry.Distance(a, b);
                _pieces[i] = (a, c, b, offset, length, table);
                offset += length;
            }
            Length = offset;
        }

        public double Wrap(double s) => Length <= 0 ? 0 : ((s % Length) + Length) % Length;

        /// <summary>Whether <paramref name="s"/> lies strictly inside the range, going clockwise.</summary>
        public bool Within(double s, double from, double to)
        {
            var d = Wrap(s - from);
            return d > 1e-9 && d < to - from - 1e-9;
        }

        public PointD At(double s)
        {
            var local = Wrap(s);
            var i = 0;
            while (i < _pieces.Length - 1 && local >= _pieces[i].Offset + _pieces[i].Length) i++;
            return Point(i, ParameterAt(_pieces[i], local - _pieces[i].Offset));
        }

        /// <summary>Adds the outline from <paramref name="from"/> to <paramref name="to"/>
        /// (clockwise, at most one turn): a line or curve for each piece it covers.</summary>
        public void Walk(double from, double to, List<CalloutPathSegment> segments)
        {
            if (to - from <= 1e-9) return;
            var f = Wrap(from);
            var e = f + (to - from);
            for (var k = 0; k < 2 * _pieces.Length; k++)
            {
                var piece = _pieces[k % _pieces.Length];
                var pieceStart = piece.Offset + (k >= _pieces.Length ? Length : 0);
                var pieceEnd = pieceStart + piece.Length;
                if (pieceEnd < f + 1e-9 && !(piece.Length <= 1e-9 && pieceStart > f)) continue;
                var t0 = ParameterAt(piece, Math.Max(f, pieceStart) - pieceStart);
                var t1 = ParameterAt(piece, Math.Min(e, pieceEnd) - pieceStart);
                var end = Point(k % _pieces.Length, t1);
                segments.Add(piece.Control is { } control
                    ? new(end, Blend(piece.Start, control, piece.End, t0, t1)) // the curve between t0 and t1
                    : new(end));
                if (pieceEnd >= e - 1e-9) return;
            }
        }

        /// <summary>The outline distance of the point nearest <paramref name="tip"/>, which lies
        /// outside the body: on an edge, or on a corner curve for a tip off a corner.</summary>
        public double Nearest(PointD tip)
        {
            var top = _pieces[0];
            var right = _pieces[2];
            double innerLeft = top.Start.X, innerRight = top.End.X, innerTop = right.Start.Y, innerBottom = right.End.Y;
            var inX = tip.X >= innerLeft && tip.X <= innerRight;
            var inY = tip.Y >= innerTop && tip.Y <= innerBottom;
            if (inX && tip.Y < innerTop) return top.Offset + (tip.X - innerLeft);
            if (inY && tip.X > innerRight) return right.Offset + (tip.Y - innerTop);
            if (inX) return _pieces[4].Offset + (innerRight - tip.X);
            if (inY) return _pieces[6].Offset + (innerBottom - tip.Y);
            // Off a corner: the angle from the corner's centre picks the point on its curve.
            var cx = tip.X > innerRight ? innerRight : innerLeft;
            var cy = tip.Y > innerBottom ? innerBottom : innerTop;
            var (index, angle) = (tip.X > innerRight, tip.Y > innerBottom) switch
            {
                (true, false) => (1, Math.Atan2(tip.X - cx, cy - tip.Y)),
                (true, true) => (3, Math.Atan2(tip.Y - cy, tip.X - cx)),
                (false, true) => (5, Math.Atan2(cx - tip.X, tip.Y - cy)),
                _ => (7, Math.Atan2(cy - tip.Y, cx - tip.X)),
            };
            var piece = _pieces[index];
            return piece.Offset + LengthAt(piece, Math.Clamp(angle / (Math.PI / 2), 0, 1));
        }

        private PointD Point(int index, double t)
        {
            var p = _pieces[index];
            return p.Control is { } c
                ? ArrowGeometry.PointOnCurve(p.Start, c, p.End, t)
                : new(p.Start.X + (p.End.X - p.Start.X) * t, p.Start.Y + (p.End.Y - p.Start.Y) * t);
        }

        private static double ParameterAt((PointD Start, PointD? Control, PointD End, double Offset, double Length, double[]? Table) piece, double distance)
        {
            if (piece.Length <= 1e-9) return 0;
            if (piece.Table is not { } table) return Math.Clamp(distance / piece.Length, 0, 1);
            var j = Array.BinarySearch(table, distance);
            if (j >= 0) return j / (double)Samples;
            j = ~j;
            if (j <= 0) return 0;
            if (j > Samples) return 1;
            var span = table[j] - table[j - 1];
            return (j - 1 + (span > 0 ? (distance - table[j - 1]) / span : 0)) / Samples;
        }

        private static double LengthAt((PointD Start, PointD? Control, PointD End, double Offset, double Length, double[]? Table) piece, double t)
        {
            if (piece.Table is not { } table) return piece.Length * t;
            var x = t * Samples;
            var j = Math.Min(Samples - 1, (int)x);
            return table[j] + (table[j + 1] - table[j]) * (x - j);
        }

        // Control point of the quadratic between parameters t0 and t1 (its blossom).
        private static PointD Blend(PointD a, PointD c, PointD b, double t0, double t1) => new(
            a.X * (1 - t0) * (1 - t1) + c.X * ((1 - t0) * t1 + t0 * (1 - t1)) + b.X * t0 * t1,
            a.Y * (1 - t0) * (1 - t1) + c.Y * ((1 - t0) * t1 + t0 * (1 - t1)) + b.Y * t0 * t1);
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
