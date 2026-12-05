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
    public void CrossingArrowsFillAsOneShapeWithoutAnOutlineInside()
    {
        var body = new RectD(200, 100, 300, 100);
        var (tips, crossing) = FindCrossingTips(body);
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
        if (!string.IsNullOrEmpty(dump)) target.SaveAsync(dump).AsTask().GetAwaiter().GetResult();

        // The arrows' edges cross at a notch on the merged outline. From just past the notch to
        // the body, the overlap is one white fill: no border runs through it.
        var y = (int)Math.Round(crossing.Y) - 3;
        var from = (int)Math.Ceiling(crossing.X) + 6;
        var to = (int)body.Left - 3;
        var row = target.GetPixelColors(from, y, to - from, 1);
        var bad = Enumerable.Range(0, row.Length).Where(i => row[i] != Color.FromArgb(255, 255, 255, 255))
            .Select(i => $"{from + i},{y}:{row[i]}").ToArray();
        Assert.True(bad.Length == 0, $"crossing {crossing}: " + string.Join(" ", bad));
    }

    /// <summary>The reported case: two arrows on the left edge near the bottom corner whose
    /// pointers cross, and the point where their edges intersect.</summary>
    private static (PointD[] Tips, PointD Crossing) FindCrossingTips(RectD body)
    {
        PointD[] tips = [new(body.Left - 120, body.Bottom - 5), new(body.Left - 95, body.Bottom + 40)];
        var path = CalloutGeometry.BuildPath(body, tips, 6, 30);
        var points = new List<PointD> { path.Start };
        points.AddRange(path.Segments.Select(s => s.End));
        for (var i = 0; i + 1 < points.Count; i++)
        for (var j = i + 2; j + 1 < points.Count; j++)
        {
            if (Intersect(points[i], points[i + 1], points[j], points[j + 1]) is { } hit && hit.X < body.Left - 10)
                return (tips, hit);
        }
        throw new InvalidOperationException("The arrows do not cross.");
    }

    private static PointD? Intersect(PointD a, PointD b, PointD c, PointD d)
    {
        var r = new PointD(b.X - a.X, b.Y - a.Y);
        var s = new PointD(d.X - c.X, d.Y - c.Y);
        var den = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(den) < 1e-9) return null;
        var t = ((c.X - a.X) * s.Y - (c.Y - a.Y) * s.X) / den;
        var u = ((c.X - a.X) * r.Y - (c.Y - a.Y) * r.X) / den;
        return t is > 0.05 and < 0.95 && u is > 0.05 and < 0.95 ? new PointD(a.X + t * r.X, a.Y + t * r.Y) : null;
    }
}
