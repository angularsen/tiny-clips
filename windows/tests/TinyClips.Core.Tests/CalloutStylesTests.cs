using TinyClips.Core.Editing;
using Windows.UI;

namespace TinyClips.Core.Tests;

public sealed class CalloutStylesTests
{
    private static readonly Color Key = Color.FromArgb(255, 57, 120, 200);

    [Fact]
    public void PaletteIdsAreUniqueAndBasicStartsWithTheCurrentColor()
    {
        var palettes = CalloutStyles.Palettes(Key).ToList();
        Assert.Equal(palettes.Count, palettes.Select(p => p.Id).Distinct().Count());
        var groups = CalloutStyles.Groups(Key);
        Assert.Equal("basic", groups[0].Id);
        Assert.Equal(Key, groups[0].Palettes[0].Fill);
        Assert.All(groups, g => Assert.All(g.Palettes, p => Assert.StartsWith(g.Id + ".", p.Id)));
    }

    [Theory]
    [InlineData("crisp", "basic.current", TextBoxPreset.Solid)]
    [InlineData("bold", "basic.current-light", TextBoxPreset.Outline)]
    [InlineData("crisp", "basic.black", TextBoxPreset.Dark)]
    [InlineData("crisp", "basic.white", TextBoxPreset.Light)]
    public void TheOriginalStylesAreALookInAPalette(string look, string palette, TextBoxPreset preset)
    {
        var legacy = TextBoxStyle.Resolve(preset, Key, 28);
        var (style, text, _) = CalloutStyles.Apply(CalloutShape.Rectangle, CalloutStyles.LookFor(CalloutShape.Rectangle, look),
            CalloutStyles.Palette(palette, Key)!, Key, 28, CalloutPointerStyle.Wedge);
        Assert.Equal(legacy.Style with { Overrides = TextStyleOverrides.All }, style);
        Assert.Equal(legacy.TextColor, text);
    }

    [Fact]
    public void WedgeIsTheFourthCalloutLookAndEachShapeHasItsOwnLooks()
    {
        var looks = CalloutStyles.Looks(CalloutShape.Rectangle);
        Assert.Equal(["crisp", "bold", "line", "wedge"], looks.Take(CalloutStyles.PrimaryLookCount).Select(l => l.Id));
        Assert.Equal(CalloutStyles.DefaultLook, looks[0].Id);
        Assert.Equal(["plain", "box", "bold"], CalloutStyles.Looks(null).Select(l => l.Id));
        Assert.All(CalloutStyles.Looks(CalloutShape.Thought), l => Assert.False(l.Plain));
        // A look from another shape keeps its outline weight.
        Assert.Equal("bold", CalloutStyles.LookFor(CalloutShape.Thought, "bold-wedge").Id);
        Assert.Equal("crisp", CalloutStyles.LookFor(CalloutShape.Oval, "box").Id);
        Assert.Equal("box", CalloutStyles.LookFor(null, "dotted").Id);
    }

    [Theory]
    [InlineData(CalloutShape.Rectangle)]
    [InlineData(CalloutShape.Oval)]
    [InlineData(CalloutShape.Thought)]
    [InlineData(null)]
    public void EveryLookAndPaletteIsRecognizedAfterItIsApplied(CalloutShape? shape)
    {
        foreach (var look in CalloutStyles.Looks(shape))
        {
            foreach (var palette in CalloutStyles.Palettes(Key))
            {
                var (style, text, pointer) = CalloutStyles.Apply(shape, look, palette, Key, 28, CalloutPointerStyle.Wedge);
                Assert.Equal(look.Id, CalloutStyles.MatchLook(shape, style, pointer));
                var matched = CalloutStyles.Palette(CalloutStyles.MatchPalette(shape, style, text, Key), Key)!;
                // Palettes with the same colors are interchangeable; the first one wins.
                var again = CalloutStyles.Apply(shape, look, matched, Key, 28, CalloutPointerStyle.Wedge);
                // Without an outline, palettes that differ only in it are the same.
                static TextBoxStyle Visible(TextBoxStyle s) => s.BorderWidth > 0 ? s : s with { BorderColor = default };
                Assert.Equal((Visible(style), text), (Visible(again.Style), again.Text));
            }
        }
    }

    [Fact]
    public void ALookChangesThePointerOnlyOnRectanglesAndOvals()
    {
        var palette = CalloutStyles.Palette(CalloutStyles.DefaultPalette, Key)!;
        var dashed = CalloutStyles.LookFor(CalloutShape.Rectangle, "dashed");
        Assert.Equal(CalloutPointerStyle.Dashed, CalloutStyles.Apply(CalloutShape.Oval, dashed, palette, Key, 28, CalloutPointerStyle.Wedge).Pointer);
        var custom = CalloutPointerStyle.Arrow with { Bend = 0.3 };
        Assert.Equal(custom, CalloutStyles.Apply(CalloutShape.Thought, CalloutStyles.LookFor(CalloutShape.Thought, "bold"),
            palette, Key, 28, custom).Pointer);
        // A customized pointer matches no look, but the colors still match their palette.
        var (style, text, _) = CalloutStyles.Apply(CalloutShape.Rectangle, CalloutStyles.LookFor(CalloutShape.Rectangle, "crisp"), palette, Key, 28, custom);
        Assert.Null(CalloutStyles.MatchLook(CalloutShape.Rectangle, style, custom));
        Assert.Equal(CalloutStyles.DefaultPalette, CalloutStyles.MatchPalette(CalloutShape.Rectangle, style, text, Key));
    }

    [Fact]
    public void APickedPaletteIsStillShownWhenAnotherHasTheSameColors()
    {
        var picked = CalloutStyles.Palette("status.success-soft", Key)!;
        var (style, text, _) = CalloutStyles.Apply(CalloutShape.Rectangle, CalloutStyles.LookFor(CalloutShape.Rectangle, "crisp"),
            picked, Key, 28, CalloutPointerStyle.Arrow);
        Assert.Equal("soft.green", CalloutStyles.MatchPalette(CalloutShape.Rectangle, style, text, Key));
        Assert.Equal("status.success-soft", CalloutStyles.MatchPalette(CalloutShape.Rectangle, style, text, Key, prefer: "status.success-soft"));
        // A group alone is enough to stay in it.
        Assert.Equal("status.success-soft", CalloutStyles.MatchPalette(CalloutShape.Rectangle, style, text, Key, prefer: "status"));
    }

    [Fact]
    public void PlainTextTakesTheFillUnlessItIsTooLightToRead()
    {
        Assert.Equal(Key, CalloutStyles.PlainTextColor(CalloutStyles.Palette("basic.current", Key)!));
        var soft = CalloutStyles.Palette("soft.blue", Key)!;
        Assert.Equal(soft.Text, CalloutStyles.PlainTextColor(soft));
        var (style, text, _) = CalloutStyles.Apply(null, CalloutStyles.LookFor(null, "plain"), soft, Key, 28, CalloutPointerStyle.Wedge);
        Assert.Equal((TextBoxStyle.Plain with { Overrides = TextStyleOverrides.All }, soft.Text), (style, text));
        // Turning plain text into a box keeps its palette.
        Assert.Equal(CalloutStyles.Palette("soft.blue", Key)!.Fill, CalloutStyles.CurrentColors(style, text, Key).Fill);
    }

    [Fact]
    public void HandPickedColorsMatchNoPaletteAndANewLookKeepsThem()
    {
        var style = new TextBoxStyle(TextBoxPreset.Custom, Color.FromArgb(255, 1, 2, 3), Color.FromArgb(255, 4, 5, 6), 2, 8, 6);
        var text = Color.FromArgb(255, 7, 8, 9);
        Assert.Null(CalloutStyles.MatchPalette(CalloutShape.Rectangle, style, text, Key));
        Assert.Null(CalloutStyles.MatchLook(CalloutShape.Rectangle, style, CalloutPointerStyle.Arrow));
        var kept = CalloutStyles.CurrentColors(style, text, Key);
        var (next, nextText, _) = CalloutStyles.Apply(CalloutShape.Rectangle, CalloutStyles.LookFor(CalloutShape.Rectangle, "bold"), kept, Key, 28, CalloutPointerStyle.Wedge);
        Assert.Equal((style.BackgroundColor, style.BorderColor, 3d, text), (next.BackgroundColor, next.BorderColor, next.BorderWidth, nextText));
    }
}
