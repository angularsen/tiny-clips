using System.Numerics;
using TinyClips.Core.Editing;
using Windows.Foundation;

namespace TinyClips.Core.Tests;

public sealed class CalloutPathTests
{
    [Theory]
    [InlineData(50, -30)]
    [InlineData(130, 25)]
    [InlineData(50, 80)]
    [InlineData(-30, 25)]
    public void PathUsesOneClosedContourThroughTip(double x, double y)
    {
        var body = new RectD(0, 0, 100, 50);
        var tip = new PointD(x, y);
        var path = CalloutGeometry.BuildPath(body, tip, 6, 24);
        Assert.Equal(path.Start, path.Segments[^1].End);
        Assert.Single(path.Segments, segment => segment.End == tip);
        Assert.Equal(4, path.Segments.Count(segment => segment.Control is not null));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(0)]
    public void WedgeBaseSlidesAroundACornerWithoutJumping(double radius)
    {
        var body = new RectD(0, 0, 100, 50);
        (PointD, PointD)? previous = null;
        // Sweep the tip from above the top edge, round the top-right corner, to beside the right edge.
        for (var step = 0; step <= 200; step++)
        {
            var angle = -Math.PI / 2 + Math.PI / 2 * step / 200;
            var tip = new PointD(85 + 60 * Math.Cos(angle), 15 + 60 * Math.Sin(angle));
            var path = CalloutGeometry.BuildPath(body, tip, radius, 24);
            Assert.Equal(path.Start, path.Segments[^1].End);
            var i = path.Segments.ToList().FindIndex(s => s.End == tip);
            var first = i == 0 ? path.Start : path.Segments[i - 1].End;
            var second = path.Segments[i + 1].End;
            // Straddling a corner the base is a chord of the 24 px along the outline.
            Assert.InRange(RotatableAnnotationGeometry.Distance(first, second), 16, 24.01);
            if (previous is var (a, b))
            {
                Assert.True(RotatableAnnotationGeometry.Distance(a, first) < 2, $"step {step}: {a} -> {first}");
                Assert.True(RotatableAnnotationGeometry.Distance(b, second) < 2, $"step {step}: {b} -> {second}");
            }
            previous = (first, second);
        }
    }

    [Theory]
    [InlineData(6)]
    [InlineData(0)]
    public void WedgesAimedPastTheSameCornerKeepAGapBetweenTheirBases(double radius)
    {
        // Like the screenshot: three targets up and to the right of the bubble.
        var body = new RectD(0, 100, 160, 40);
        PointD[] tips = [new(180, 0), new(260, 60), new(480, 80)];
        var path = CalloutGeometry.BuildPath(body, tips, radius, 24);
        var points = path.Segments.Select(s => s.End).Prepend(path.Start).ToList();
        var bases = tips.Select(tip =>
        {
            var i = points.IndexOf(tip);
            return (First: points[i - 1], Second: points[i + 1]);
        }).ToList();
        for (var i = 0; i < bases.Count; i++)
        for (var j = 0; j < bases.Count; j++)
        {
            if (i == j) continue;
            // Every base corner of one wedge is clear of the other's base.
            foreach (var p in new[] { bases[i].First, bases[i].Second })
            {
                var mid = new PointD((bases[j].First.X + bases[j].Second.X) / 2, (bases[j].First.Y + bases[j].Second.Y) / 2);
                Assert.True(RotatableAnnotationGeometry.Distance(p, mid) > 12 + 4, $"wedge {i} touches wedge {j}");
            }
        }
    }

    [Fact]
    public void PointerThatFillsTheStraightEdgeOfAFractionalBodyStillAttaches()
    {
        // 80.1 - 6 - 34 rounds one step below 0.1 + 6 + 34, so the base has nowhere to slide.
        const double middle = 0.1 + 6 + 34;
        var top = CalloutGeometry.Attachment(new RectD(0.1, 0, 80, 40), new PointD(20, -30), 6, 100);
        Assert.Equal(new CalloutAttachment(CalloutEdge.Top, new(middle - 34, 0), new(middle + 34, 0)), top);
        var right = CalloutGeometry.Attachment(new RectD(0, 0.1, 40, 80), new PointD(70, 20), 6, 100);
        Assert.Equal(new CalloutAttachment(CalloutEdge.Right, new(40, middle - 34), new(40, middle + 34)), right);
        Assert.True(CalloutGeometry.Contains(new RectD(0.1, 0, 80, 40), new PointD(20, -30), 6, 100,
            CalloutShape.Rectangle, new PointD(30, -10), 0));
    }

    [Fact]
    public void InsideTipSuppressesPointerAndPointerIsSelectableOutsideBody()
    {
        var body = new RectD(0, 0, 100, 50);
        var path = CalloutGeometry.BuildPath(body, new PointD(50, 25), 6, 24);
        Assert.Equal(8, path.Segments.Count);

        var callout = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(0, 0, 100, 50),
            PointerWidth = 24,
            TextBoxStyle = TextBoxStyle.Plain with { CornerRadius = 6 },
        };
        callout.Points.Add(new Vector2(50, 80));
        Assert.Same(callout, ScreenshotAnnotationHitTest.FindBody(EditTool.Select, new[] { callout }, null, new Point(50, 70)));
        Assert.Null(ScreenshotAnnotationHitTest.FindBody(EditTool.Select, new[] { callout }, null, new Point(95, 80)));
    }

    [Fact]
    public void RotatedCalloutHitTestsTheBodyAndPointerInVisualCoordinates()
    {
        var callout = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(50, 50, 100, 50),
            Rotation = 90,
            PointerWidth = 24,
            TextBoxStyle = TextBoxStyle.Plain with { CornerRadius = 6 },
        };
        callout.Points.Add(new Vector2(100, 130));
        Assert.True(callout.IsRotated);
        Assert.Same(callout, ScreenshotAnnotationHitTest.FindBody(EditTool.Select, new[] { callout }, null, new Point(55, 75)));
        Assert.Null(ScreenshotAnnotationHitTest.FindBody(EditTool.Select, new[] { callout }, null, new Point(145, 75)));
    }

    [Fact]
    public void RotatedBoundsIncludeVisiblePointerAndOutline()
    {
        var bounds = CalloutGeometry.VisualBounds(new RectD(50, 50, 100, 50),
            new PointD(100, 130), 6, 24, 90, 4);
        Assert.Equal(43, bounds.Left, 5);
        Assert.Equal(23, bounds.Top, 5);
        Assert.Equal(127, bounds.Right, 5);
        Assert.Equal(127, bounds.Bottom, 5);

        var noPointer = CalloutGeometry.VisualBounds(new RectD(50, 50, 100, 50),
            new PointD(100, 130), 6, 0, 90, 4);
        Assert.Equal(73, noPointer.Left, 5);
    }

    [Fact]
    public void ResizeRebasesTipWithoutChangingItsVisualPosition()
    {
        var original = new RectD(20, 30, 80, 40);
        var resized = new RectD(20, 30, 110, 75);
        var tip = new PointD(60, 110);
        var rebased = CalloutGeometry.RebaseTip(tip, original, resized, 37);
        var oldPosition = RotatableAnnotationGeometry.Rotate(tip, original.Center, 37);
        var newPosition = RotatableAnnotationGeometry.Rotate(rebased, resized.Center, 37);
        Assert.Equal(oldPosition.X, newPosition.X, 8);
        Assert.Equal(oldPosition.Y, newPosition.Y, 8);
    }
}
