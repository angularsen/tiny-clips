using System.Numerics;
using Microsoft.Graphics.Canvas;
using TinyClips.App.ScreenshotEditor;
using TinyClips.Core.Editing;
using Windows.Foundation;
using Windows.UI;

namespace TinyClips.App.Tests;

public sealed class CalloutMultiArrowRenderTests
{
    [Fact]
    public async Task CrowdedWedgesNarrowSoTheyStaySeparate()
    {
        // A small bubble with more full-width arrows than fit side by side.
        var body = new RectD(300, 200, 40, 24);
        PointD[] tips = [new(200, 150), new(200, 215), new(210, 290), new(300, 320), new(380, 320)];
        var key = Color.FromArgb(255, 229, 52, 46);
        var outline = TextBoxStyle.Resolve(TextBoxPreset.Outline, key, 28);
        var a = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(body.X, body.Y, body.Width, body.Height),
            TextBoxStyle = outline.Style,
            PointerWidth = 30,
            Text = string.Empty,
        };
        foreach (var tip in tips) a.Points.Add(new Vector2((float)tip.X, (float)tip.Y));

        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 700, 500, 96);
        using (var ds = target.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(255, 0, 0, 0));
            CalloutPainter.Draw(ds, a.CaptureSnapshot());
        }
        var dump = Environment.GetEnvironmentVariable("TINYCLIPS_CALLOUT_RENDER_DUMP");
        if (!string.IsNullOrEmpty(dump)) await target.SaveAsync(dump).AsTask(TestContext.Current.CancellationToken);

        // The bubble stays filled, and every wedge is separate: just outside the outline between
        // two neighbouring bases is background.
        Assert.Equal(Color.FromArgb(255, 255, 255, 255), target.GetPixelColors((int)body.Center.X, (int)body.Center.Y, 1, 1)[0]);
        var path = CalloutGeometry.BuildPath(body, tips, outline.Style.CornerRadius, 30);
        var points = path.Segments.Select(x => x.End).Prepend(path.Start).ToList();
        var order = tips.Select(t => points.IndexOf(t)).Order().ToList();
        for (var k = 0; k + 1 < order.Count; k++)
        {
            var gap = RotatableAnnotationGeometry.Distance(points[order[k] + 1], points[order[k + 1] - 1]);
            Assert.True(gap > 3, $"wedges {k} and {k + 1} are {gap:0.0} px apart");
        }
    }
}
