using System.Numerics;
using Microsoft.Graphics.Canvas;
using TinyClips.App.ScreenshotEditor;
using TinyClips.Core.Editing;
using Windows.Foundation;
using Windows.UI;

namespace TinyClips.App.Tests;

public sealed class CalloutPointerStyleRenderTests
{
    private static readonly Color Black = Color.FromArgb(255, 0, 0, 0);
    private static readonly Color White = Color.FromArgb(255, 255, 255, 255);
    private static readonly Color Key = Color.FromArgb(255, 229, 52, 46);

    [Fact]
    public void ArrowConnectorIsDrawnInTheOutlineColorFromTheBubbleToTheTip()
    {
        var body = new RectD(200, 100, 200, 80);
        var tip = new PointD(300, 330);
        using var target = Render(body, tip, CalloutPointerStyle.Arrow with { Merged = false }, TextBoxPreset.Outline);
        // Halfway down the connector is the outline color; beside it is the background.
        Assert.Equal(Key, target.GetPixelColors(300, 250, 1, 1)[0]);
        Assert.Equal(Black, target.GetPixelColors(320, 250, 1, 1)[0]);
        // The bubble below its text area stays white: the connector starts at the edge.
        Assert.Equal(White, target.GetPixelColors(300, 170, 1, 1)[0]);
    }

    [Fact]
    public void ArrowIsFilledWithTheBubbleAndOutlinedOnce()
    {
        var body = new RectD(200, 100, 200, 80);
        var tip = new PointD(300, 330);
        using var target = Render(body, tip, CalloutPointerStyle.Arrow, TextBoxPreset.Outline);
        // Inside the shaft is the bubble fill, and so is where the shaft joins the bubble: no
        // border runs across the join.
        Assert.Equal(White, target.GetPixelColors(300, 240, 1, 1)[0]);
        var column = target.GetPixelColors(300, 150, 1, 60);
        Assert.All(column, c => Assert.Equal(White, c));
    }

    [Fact]
    public void DashedConnectorHasGaps()
    {
        var body = new RectD(200, 100, 200, 80);
        var tip = new PointD(300, 380);
        using var target = Render(body, tip, CalloutPointerStyle.Dashed, TextBoxPreset.Solid);
        var column = target.GetPixelColors(300, 190, 1, 140);
        Assert.Contains(column, c => c == Key);
        Assert.Contains(column, c => c == Black);
    }

    private static CanvasRenderTarget Render(RectD body, PointD tip, CalloutPointerStyle pointer, TextBoxPreset preset)
    {
        var a = new ScreenshotAnnotation
        {
            Tool = EditTool.Callout,
            Bounds = new Rect(body.X, body.Y, body.Width, body.Height),
            TextBoxStyle = TextBoxStyle.Resolve(preset, Key, 28).Style,
            PointerWidth = 30,
            FontSize = 28,
            Text = string.Empty,
            CalloutPointer = pointer,
        };
        a.Points.Add(new Vector2((float)tip.X, (float)tip.Y));
        var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 600, 450, 96);
        using (var ds = target.CreateDrawingSession())
        {
            ds.Clear(Black);
            CalloutPainter.Draw(ds, a.CaptureSnapshot());
        }
        return target;
    }

    /// <summary>Saves a sheet of every preset when TINYCLIPS_CALLOUT_POINTER_SHEET names a PNG.</summary>
    [Fact]
    public async Task PresetSheet()
    {
        var path = Environment.GetEnvironmentVariable("TINYCLIPS_CALLOUT_POINTER_SHEET");
        if (string.IsNullOrEmpty(path)) return;
        var presets = Enum.GetValues<CalloutPointerPreset>().Where(p => p != CalloutPointerPreset.Custom).ToArray();
        TextBoxPreset[] looks = [TextBoxPreset.Solid, TextBoxPreset.Outline, TextBoxPreset.Dark];
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 260 * presets.Length, 260 * looks.Length, 96);
        using (var ds = target.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(255, 236, 239, 244));
            for (var row = 0; row < looks.Length; row++)
            for (var col = 0; col < presets.Length; col++)
            {
                var ox = col * 260;
                var oy = row * 260;
                var a = new ScreenshotAnnotation
                {
                    Tool = EditTool.Callout,
                    Bounds = new Rect(ox + 90, oy + 30, 150, 60),
                    TextBoxStyle = TextBoxStyle.Resolve(looks[row], Key, 28).Style,
                    PointerWidth = 30,
                    FontSize = 28,
                    Text = presets[col].ToString(),
                    Color = looks[row] == TextBoxPreset.Outline ? TextBoxStyle.Ink : White,
                    CalloutPointer = CalloutPointerStyle.For(presets[col]),
                };
                a.Points.Add(new Vector2(ox + 30, oy + 220));
                a.Points.Add(new Vector2(ox + 200, oy + 230));
                CalloutPainter.Draw(ds, a.CaptureSnapshot());
            }
        }
        await target.SaveAsync(path).AsTask(TestContext.Current.CancellationToken);
    }
}
