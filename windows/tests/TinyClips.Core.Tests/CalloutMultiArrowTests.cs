using System.Numerics;
using TinyClips.Core.Editing;
using Windows.Foundation;

namespace TinyClips.Core.Tests;

public sealed class CalloutMultiArrowTests
{
    private static readonly RectD Body = new(0, 0, 200, 100);

    [Fact]
    public void RectangleWithTwoTipsIsOneClosedContourThroughBothTips()
    {
        PointD[] tips = [new(40, -60), new(260, 50)];
        var path = CalloutGeometry.BuildPath(Body, tips, 6, 24);
        Assert.Equal(path.Start, path.Segments[^1].End);
        foreach (var tip in tips) Assert.Single(path.Segments, s => s.End == tip);
        Assert.Equal(4, path.Segments.Count(s => s.Control is not null));
        // Top tip first, then the right one: the contour stays clockwise.
        Assert.True(IndexOf(path, tips[0]) < IndexOf(path, tips[1]));
    }

    [Fact]
    public void TipsOnOneEdgeAreWalkedClockwiseWithAGapBetweenTheirBases()
    {
        // Listed right-to-left on purpose; bases that would overlap are pushed apart evenly,
        // keeping their full width and half a base between them.
        PointD[] tips = [new(110, -50), new(100, -50)];
        var path = CalloutGeometry.BuildPath(Body, tips, 6, 24);
        Assert.True(IndexOf(path, tips[1]) < IndexOf(path, tips[0]));
        Assert.Equal(75, path.Segments[IndexOf(path, tips[1]) - 1].End.X, 6);
        Assert.Equal(99, path.Segments[IndexOf(path, tips[1]) + 1].End.X, 6);
        Assert.Equal(111, path.Segments[IndexOf(path, tips[0]) - 1].End.X, 6);
        Assert.True(CalloutGeometry.Contains(Body, tips, 6, 24, CalloutShape.Rectangle, new PointD(105, -5), 0) is false, "the gap between the wedges is not filled");
    }

    [Fact]
    public void SingleTipListMatchesTheSingleTipOverload()
    {
        var tip = new PointD(250, 120);
        foreach (var shape in Enum.GetValues<CalloutShape>())
        {
            var one = CalloutGeometry.Contours(Body, tip, 6, 24, shape);
            var list = CalloutGeometry.Contours(Body, [tip], 6, 24, shape);
            Assert.Equal(one.Count, list.Count);
            for (var i = 0; i < one.Count; i++)
            {
                Assert.Equal(one[i].Start, list[i].Start);
                Assert.Equal(one[i].Segments, list[i].Segments);
            }
        }
    }

    [Fact]
    public void NoTipsDrawsThePlainBody()
    {
        Assert.Equal(8, CalloutGeometry.BuildPath(Body, Array.Empty<PointD>(), 6, 24).Segments.Count);
        var oval = Assert.Single(CalloutGeometry.Contours(Body, Array.Empty<PointD>(), 6, 24, CalloutShape.Oval));
        Assert.Equal(2, oval.Segments.Count);
        Assert.Single(CalloutGeometry.Contours(Body, Array.Empty<PointD>(), 6, 24, CalloutShape.Thought));
    }

    [Fact]
    public void OvalWithThreeTipsHasAWedgePerTipAndArcsUnderHalfATurn()
    {
        var c = Body.Center;
        PointD[] tips = [new(c.X, -80), new(320, c.Y), new(-100, 180)];
        var oval = Assert.Single(CalloutGeometry.Contours(Body, tips, 6, 24, CalloutShape.Oval));
        Assert.Equal(oval.Start, oval.Segments[^1].End);
        foreach (var tip in tips) Assert.Single(oval.Segments, s => s.End == tip);
        Assert.All(oval.Segments.Where(s => s.Arc.HasValue), s => Assert.InRange(s.Arc!.Value.Sweep, 0, Math.PI + 1e-9));
        // The arcs and the three wedges together make one full turn.
        var wedges = tips.Sum(t =>
        {
            var angle = Math.Atan2((t.Y - c.Y) / 50, (t.X - c.X) / 100);
            var tangent = double.Hypot(100 * Math.Sin(angle), 50 * Math.Cos(angle));
            return 2 * Math.Min(Math.PI / 3, Math.Asin(12 / tangent));
        });
        Assert.Equal(Math.Tau - wedges, oval.Segments.Sum(s => s.Arc?.Sweep ?? 0), 8);
    }

    [Fact]
    public void OvalTipsCloseTogetherShareABasePointInsteadOfOverlapping()
    {
        var c = Body.Center;
        PointD[] tips = [new(c.X - 2, -80), new(c.X + 2, -80)];
        var oval = Assert.Single(CalloutGeometry.Contours(Body, tips, 6, 120, CalloutShape.Oval));
        Assert.All(oval.Segments.Where(s => s.Arc.HasValue), s => Assert.True(s.Arc!.Value.Sweep >= 0));
        foreach (var tip in tips) Assert.Single(oval.Segments, s => s.End == tip);
    }

    [Fact]
    public void ThoughtBubbleGetsDotsForEveryTip()
    {
        PointD[] tips = [new(-40, -30), new(240, 130)];
        var paths = CalloutGeometry.Contours(Body, tips, 6, 24, CalloutShape.Thought);
        Assert.Equal(1 + 3 * tips.Length, paths.Count);
    }

    [Fact]
    public void LongThoughtTrailsAddDotsInsteadOfSpreadingThem()
    {
        int Dots(PointD tip) => CalloutGeometry.Contours(Body, [tip], 6, 24, CalloutShape.Thought).Count - 1;
        var c = new PointD(Body.Center.X, Body.Bottom);
        Assert.Equal(3, Dots(new(c.X, c.Y + 60)));
        var medium = Dots(new(c.X, c.Y + 200));
        var far = Dots(new(c.X, c.Y + 400));
        Assert.InRange(medium, 4, CalloutGeometry.MaximumThoughtDots);
        Assert.InRange(far, medium + 1, CalloutGeometry.MaximumThoughtDots);
    }

    [Fact]
    public void VisualBoundsAndHitTestingCoverEveryTip()
    {
        PointD[] tips = [new(40, -60), new(260, 50)];
        var bounds = CalloutGeometry.VisualBounds(Body, tips, 6, 24, 0, 2);
        Assert.Equal(-61, bounds.Top, 8);
        Assert.Equal(261, bounds.Right, 8);

        var callout = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(0, 0, 200, 100),
            PointerWidth = 24,
            TextBoxStyle = TextBoxStyle.Plain with { CornerRadius = 6 },
        };
        foreach (var tip in tips) callout.Points.Add(new Vector2((float)tip.X, (float)tip.Y));
        Assert.Same(callout, ScreenshotAnnotationHitTest.FindBody(EditTool.Select, [callout], null, new Point(40, -50)));
        Assert.Same(callout, ScreenshotAnnotationHitTest.FindBody(EditTool.Select, [callout], null, new Point(250, 50)));
        Assert.Null(ScreenshotAnnotationHitTest.FindBody(EditTool.Select, [callout], null, new Point(250, -50)));

        var overflow = AnnotationOverflowMath.VisualBounds(callout.CaptureSnapshot());
        Assert.NotNull(overflow);
        var half = callout.TextBoxStyle.BorderWidth / 2;
        Assert.Equal(260 + half, overflow!.Value.Right, 3);
        Assert.Equal(-60 - half, overflow.Value.Top, 3);
    }

    [Fact]
    public void ReflowKeepsEveryTipInPlace()
    {
        var callout = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(100, 100, 200, 100),
            PointerWidth = 24,
            Text = "Hi",
            TextBoxStyle = TextBoxStyle.Plain with { CornerRadius = 6 },
        };
        callout.Points.Add(new Vector2(150, 40));
        callout.Points.Add(new Vector2(360, 150));
        Assert.True(CalloutLayout.TryReflow(callout, 500, 400, (_, _) => new CalloutMeasurement(120)));
        Assert.Equal(120, callout.Bounds.Height);
        Assert.Equal(2, callout.Points.Count);
        Assert.Equal(new Vector2(150, 40), callout.Points[0]);
        Assert.Equal(new Vector2(360, 150), callout.Points[1]);
    }

    [Fact]
    public void PlaceWithTipCentersTheBodyAndKeepsTheTipWhereTheDragStarted()
    {
        var callout = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Text = "Text",
            FontSize = 20,
            TextBoxStyle = TextBoxStyle.Plain with { CornerRadius = 6, Padding = 8 },
        };
        static CalloutMeasurement? Measure(ScreenshotAnnotation _, double w) => new(40, WidestLine: 60, LineCount: 1);
        Assert.True(CalloutLayout.TryPlaceWithTip(callout, new PointD(300, 300), new PointD(100, 80), 800, 600, Measure, 60));
        Assert.Equal(300, callout.Bounds.X + callout.Bounds.Width / 2, 6);
        Assert.Equal(300, callout.Bounds.Y + callout.Bounds.Height / 2, 6);
        Assert.Equal(new Vector2(100, 80), Assert.Single(callout.Points));
        Assert.True(callout.IsCalloutAutoWidth);

        // Dragged past the edge: the body is nudged back inside, the tip is clamped.
        Assert.True(CalloutLayout.TryPlaceWithTip(callout, new PointD(795, 300), new PointD(-20, 80), 800, 600, Measure, 60));
        Assert.True(callout.Bounds.Right <= 800);
        Assert.Equal(0, callout.Points[0].X, 3);
    }

    private static int IndexOf(CalloutPath path, PointD end)
    {
        for (var i = 0; i < path.Segments.Count; i++)
            if (path.Segments[i].End == end) return i;
        return -1;
    }
}
