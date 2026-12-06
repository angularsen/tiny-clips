using System.Numerics;
using TinyClips.Core.Editing;
using Windows.Foundation;

namespace TinyClips.Core.Tests;

public sealed class CalloutPointerStyleTests
{
    private static readonly RectD Body = new(100, 100, 200, 100);
    private static readonly TextBoxStyle Style = TextBoxStyle.Plain with { CornerRadius = 10, BorderWidth = 4 };

    [Fact]
    public void EveryPresetRoundTripsAndEditsBecomeCustom()
    {
        foreach (var preset in Enum.GetValues<CalloutPointerPreset>().Where(p => p != CalloutPointerPreset.Custom))
            Assert.Equal(preset, CalloutPointerStyle.For(preset).Preset);
        Assert.Equal(CalloutPointerPreset.Custom, (CalloutPointerStyle.Arrow with { Bend = 0.3 }).Preset);
        // Any wedge is the wedge: its line options do not apply.
        Assert.Equal(CalloutPointerPreset.Wedge, (CalloutPointerStyle.Wedge with { Dash = CalloutLineDash.Dotted }).Preset);
    }

    [Fact]
    public void NormalizedClampsEveryField()
    {
        var wild = new CalloutPointerStyle(CalloutPointerKind.Connector, CalloutLineDash.Solid, CalloutLineEnd.None,
            CalloutLineEnd.Arrow, 999, -2, 5, double.NaN, false).Normalized();
        Assert.Equal(CalloutPointerStyle.MaximumWidth, wild.Width);
        Assert.Equal(0, wild.Taper);
        Assert.Equal(CalloutPointerStyle.MaximumBend, wild.Bend);
        Assert.Equal(1, wild.HeadScale);
    }

    [Fact]
    public void BoundaryPointFollowsRoundedCornersAndEllipses()
    {
        Assert.Equal(new PointD(200, 200), CalloutConnectorGeometry.BoundaryPoint(Body, 10, CalloutShape.Rectangle, new PointD(200, 400)));
        // Toward the corner the rounded corner is inside the square corner.
        var corner = CalloutConnectorGeometry.BoundaryPoint(Body, 40, CalloutShape.Rectangle, new PointD(400, 300));
        Assert.True(corner.X < 300 && corner.Y < 200);
        Assert.Equal(40, double.Hypot(corner.X - 260, corner.Y - 160), 6);
        var oval = CalloutConnectorGeometry.BoundaryPoint(Body, 0, CalloutShape.Oval, new PointD(500, 150));
        Assert.Equal(new PointD(300, 150), oval);
    }

    [Fact]
    public void ArrowStartsOnTheOutlineAndEndsInAHeadAtTheTip()
    {
        var tip = new PointD(200, 400);
        var drawing = CalloutConnectorGeometry.Drawing(Body, [tip], Style, 24, CalloutShape.Rectangle, CalloutPointerStyle.Arrow with { Merged = false }, 28);
        Assert.False(drawing.MergeBody);
        // The body has no wedge.
        Assert.Equal(CalloutGeometry.Contours(Body, Array.Empty<PointD>(), 10, 24, CalloutShape.Rectangle)[0].Segments,
            Assert.Single(drawing.Body).Segments);
        Assert.Contains(drawing.Ink, polygon => polygon.Contains(tip));
        var top = drawing.Ink.SelectMany(p => p).Min(p => p.Y);
        // The line starts on the outline's outer edge (200 + half the 4 px border); its round cap
        // reaches back half the 4 px line width over the border, never into the bubble.
        Assert.Equal(200, top, 6);
    }

    [Fact]
    public void DashedAndDottedConnectorsArePieces()
    {
        var tip = new PointD(200, 500);
        var dashed = CalloutConnectorGeometry.Connectors(Body, [tip], Style, 24, CalloutShape.Rectangle, CalloutPointerStyle.Dashed, 28);
        var dotted = CalloutConnectorGeometry.Connectors(Body, [tip], Style, 24, CalloutShape.Rectangle, CalloutPointerStyle.Dotted, 28);
        Assert.True(dashed.Count > 5);
        Assert.True(dotted.Count > 10);
        // Every piece is wound the same way, so a nonzero fill never cancels an overlap.
        Assert.All(dashed.Concat(dotted), p => Assert.True(SignedArea(p) > 0));
    }

    [Fact]
    public void PresetArrowsMergeIntoTheBody()
    {
        var drawing = CalloutConnectorGeometry.Drawing(Body, [new PointD(200, 400)], Style, 24, CalloutShape.Rectangle,
            CalloutPointerStyle.Arrow, 28);
        Assert.True(drawing.MergeBody);
        Assert.Empty(drawing.Ink);
        Assert.True(drawing.Body.Count > 1);
    }

    [Fact]
    public void ThoughtBubblesKeepTheirDots()
    {
        var tip = new PointD(200, 400);
        var drawing = CalloutConnectorGeometry.Drawing(Body, [tip], Style, 24, CalloutShape.Thought, CalloutPointerStyle.Arrow, 28);
        Assert.Empty(drawing.Ink);
        Assert.Equal(CalloutGeometry.Contours(Body, [tip], 10, 24, CalloutShape.Thought).Count, drawing.Body.Count);
    }

    [Fact]
    public void HitTestingAndBoundsFollowTheConnector()
    {
        var callout = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(Body.X, Body.Y, Body.Width, Body.Height),
            TextBoxStyle = Style,
            PointerWidth = 24,
            FontSize = 28,
            CalloutPointer = CalloutPointerStyle.Arrow with { Bend = 0.5 },
        };
        callout.Points.Add(new Vector2(200, 500));
        var curve = CalloutConnectorGeometry.Connectors(Body, [new PointD(200, 500)], Style, 24, CalloutShape.Rectangle,
            callout.CalloutPointer, 28).SelectMany(p => p).ToArray();
        // A bend bows the line past the straight path, and the bounds include it.
        var reach = curve.Max(p => p.X);
        Assert.True(reach > 250);
        var snapshot = callout.CaptureSnapshot();
        var bounds = AnnotationOverflowMath.VisualBounds(snapshot)!.Value;
        Assert.True(bounds.Right >= reach - 1e-6);
        Assert.Equal(callout.CalloutPointer, snapshot.CalloutPointer);

        var onCurve = curve.OrderByDescending(p => p.X).First();
        Assert.Same(callout, ScreenshotAnnotationHitTest.FindBody(EditTool.Select, [callout], null, new Point(onCurve.X - 1, onCurve.Y)));
        // Where the wedge would have been, there is nothing.
        Assert.Null(ScreenshotAnnotationHitTest.FindBody(EditTool.Select, [callout], null, new Point(160, 330)));
    }

    [Fact]
    public void SnapshotRestoresThePointerStyle()
    {
        var callout = new ScreenshotAnnotation { Tool = EditTool.Callout, CalloutPointer = CalloutPointerStyle.Dotted };
        var copy = new ScreenshotAnnotation();
        copy.RestoreSnapshot(callout.CaptureSnapshot());
        Assert.Equal(CalloutPointerStyle.Dotted, copy.CalloutPointer);
        // Other tools do not carry one.
        Assert.Null(new ScreenshotAnnotation { Tool = EditTool.Arrow }.CaptureSnapshot().CalloutPointer);
    }

    private static double SignedArea(PointD[] polygon)
    {
        double area = 0;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            area += (polygon[j].X - polygon[i].X) * (polygon[j].Y + polygon[i].Y);
        return area;
    }
}
