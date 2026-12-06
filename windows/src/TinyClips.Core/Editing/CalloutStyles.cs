using Windows.UI;

namespace TinyClips.Core.Editing;

/// <summary>Three colors chosen together: text, fill and outline.</summary>
public sealed record CalloutPalette(string Id, string Name, Color Text, Color Fill, Color Outline);

public sealed record CalloutPaletteGroup(string Id, string Name, IReadOnlyList<CalloutPalette> Palettes);

/// <summary>How a text box or callout is drawn apart from its colors: outline weight and, for
/// rectangle and oval callouts, the pointer. <see cref="Plain"/> is text without a box.</summary>
public sealed record CalloutLook(string Id, string Name, double BorderWidth, CalloutPointerStyle Pointer, bool Plain = false);

/// <summary>
/// The look and palette pickers. A look and a palette are independent: changing one keeps the
/// other, so several callouts can share a look in different colors. Both resolve to an ordinary
/// <see cref="TextBoxStyle"/>, text color and pointer style, so nothing new is stored.
/// </summary>
public static class CalloutStyles
{
    public const string DefaultLook = "crisp";
    public const string DefaultPalette = "basic.current";

    /// <summary>How many looks the picker shows before "More looks".</summary>
    public const int PrimaryLookCount = 4;

    private static readonly Color White = Color.FromArgb(255, 255, 255, 255);
    private static readonly Color Clear = Color.FromArgb(0, 0, 0, 0);
    private static readonly Color Ink = TextBoxStyle.Ink;

    private static readonly CalloutLook[] s_calloutLooks =
    [
        new("crisp", "Crisp", 1, CalloutPointerStyle.Arrow),
        new("bold", "Bold outline", 3, CalloutPointerStyle.Arrow),
        new("line", "Line", 1, CalloutPointerStyle.Line),
        new("wedge", "Wedge", 1, CalloutPointerStyle.Wedge),
        new("tapered", "Tapered", 1, CalloutPointerStyle.Tapered),
        new("dashed", "Dashed", 1, CalloutPointerStyle.Dashed),
        new("dotted", "Dotted", 1, CalloutPointerStyle.Dotted),
        new("flat", "No outline", 0, CalloutPointerStyle.Arrow),
        new("flat-wedge", "Classic wedge", 0, CalloutPointerStyle.Wedge),
        new("bold-wedge", "Bold wedge", 3, CalloutPointerStyle.Wedge),
    ];

    private static readonly CalloutLook[] s_thoughtLooks =
    [
        new("crisp", "Thin outline", 1, CalloutPointerStyle.Wedge),
        new("bold", "Bold outline", 3, CalloutPointerStyle.Wedge),
        new("flat", "No outline", 0, CalloutPointerStyle.Wedge),
    ];

    private static readonly CalloutLook[] s_textLooks =
    [
        new("plain", "Plain", 0, CalloutPointerStyle.Wedge, Plain: true),
        new("box", "Box", 1, CalloutPointerStyle.Wedge),
        new("bold", "Bold outline", 3, CalloutPointerStyle.Wedge),
    ];

    public static IReadOnlyList<CalloutLook> Looks(CalloutShape? shape) => shape switch
    {
        null => s_textLooks,
        CalloutShape.Thought => s_thoughtLooks,
        _ => s_calloutLooks,
    };

    /// <summary>The look with this id for the shape, or the closest one: a look from another
    /// shape keeps its outline weight.</summary>
    public static CalloutLook LookFor(CalloutShape? shape, string? id)
    {
        var looks = Looks(shape);
        if (looks.FirstOrDefault(l => l.Id == id) is { } exact) return exact;
        if (shape is null && id == "plain") return s_textLooks[0];
        var width = s_calloutLooks.Concat(s_thoughtLooks).Concat(s_textLooks).FirstOrDefault(l => l.Id == id)?.BorderWidth ?? 1;
        return looks.FirstOrDefault(l => !l.Plain && l.BorderWidth == width) ?? looks.First(l => !l.Plain);
    }

    private static Color Rgb(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static CalloutPalette P(string id, string name, uint text, uint fill, uint outline) =>
        new(id, name, Rgb(text), Rgb(fill), Rgb(outline));

    private const uint Wh = 0xFFFFFF, Bk = 0x202124;

    // Basic: a color with black or white text and a thin dark outline. Soft: the light, mid and
    // dark steps of one hue (Tailwind 100 / 500 / 900), as alert boxes use them. Color-blind
    // safe: the Okabe-Ito set.
    private static readonly CalloutPaletteGroup[] s_fixedGroups =
    [
        new("soft", "Soft",
        [
            P("soft.red", "Red", 0x7F1D1D, 0xFEE2E2, 0xEF4444), P("soft.orange", "Orange", 0x7C2D12, 0xFFEDD5, 0xF97316),
            P("soft.amber", "Amber", 0x78350F, 0xFEF3C7, 0xF59E0B), P("soft.green", "Green", 0x14532D, 0xDCFCE7, 0x22C55E),
            P("soft.teal", "Teal", 0x134E4A, 0xCCFBF1, 0x14B8A6), P("soft.blue", "Blue", 0x1E3A8A, 0xDBEAFE, 0x3B82F6),
            P("soft.violet", "Violet", 0x4C1D95, 0xEDE9FE, 0x8B5CF6), P("soft.pink", "Pink", 0x831843, 0xFCE7F3, 0xEC4899),
            P("soft.slate", "Slate", 0x0F172A, 0xF1F5F9, 0x64748B),
        ]),
        new("status", "Status",
        [
            P("status.info", "Info", Wh, 0x2563EB, 0x1E40AF), P("status.success", "Success", Wh, 0x16A34A, 0x166534),
            P("status.warning", "Warning", Bk, 0xFBBF24, 0x92400E), P("status.error", "Error", Wh, 0xDC2626, 0x991B1B),
            P("status.info-soft", "Info, soft", 0x1E3A8A, 0xDBEAFE, 0x3B82F6), P("status.success-soft", "Success, soft", 0x14532D, 0xDCFCE7, 0x22C55E),
            P("status.warning-soft", "Warning, soft", 0x78350F, 0xFEF3C7, 0xF59E0B), P("status.error-soft", "Error, soft", 0x7F1D1D, 0xFEE2E2, 0xEF4444),
        ]),
        new("nature", "Nature",
        [
            P("nature.forest", "Forest", 0xF0FDF4, 0x2D6A4F, 0x1B4332), P("nature.moss", "Moss", 0x1B2E14, 0xA7C957, 0x386641),
            P("nature.sand", "Sand", 0x5C4A1F, 0xF2E8CF, 0xBC9A4E), P("nature.clay", "Clay", Wh, 0xBC4B31, 0x7A2E1C),
            P("nature.sky", "Sky", 0x0B3954, 0xBFE3F5, 0x4EA8DE), P("nature.ocean", "Ocean", Wh, 0x0A4D68, 0x05BFDB),
            P("nature.stone", "Stone", 0x292524, 0xE7E5E4, 0x78716C),
        ]),
        new("cool", "Cool",
        [
            P("cool.navy", "Navy", Wh, 0x1E3A8A, 0x93C5FD), P("cool.ice", "Ice", 0x0C4A6E, 0xE0F2FE, 0x38BDF8),
            P("cool.teal", "Teal", Wh, 0x0F766E, 0x042F2E), P("cool.mint", "Mint", 0x064E3B, 0xD1FAE5, 0x34D399),
            P("cool.periwinkle", "Periwinkle", 0x1E1B4B, 0xC7D2FE, 0x6366F1), P("cool.slate", "Slate", Wh, 0x334155, 0x94A3B8),
            P("cool.nord", "Nord", 0xECEFF4, 0x2E3440, 0x88C0D0),
        ]),
        new("warm", "Warm",
        [
            P("warm.coral", "Coral", Wh, 0xF25F5C, 0x9B2226), P("warm.peach", "Peach", 0x7C2D12, 0xFFD8BE, 0xFB923C),
            P("warm.rose", "Rose", 0x881337, 0xFFE4E6, 0xFB7185), P("warm.plum", "Plum", Wh, 0x6D2E46, 0xD5A6BD),
            P("warm.mustard", "Mustard", 0x3D2C00, 0xE9B44C, 0x9C6B00), P("warm.brick", "Brick", Wh, 0x9B2915, 0xE9B872),
        ]),
        new("colorblind", "Color-blind safe",
        [
            P("colorblind.orange", "Orange", Bk, 0xE69F00, Bk), P("colorblind.sky", "Sky", Bk, 0x56B4E9, Bk),
            P("colorblind.green", "Green", Wh, 0x009E73, Bk), P("colorblind.yellow", "Yellow", Bk, 0xF0E442, Bk),
            P("colorblind.blue", "Blue", Wh, 0x0072B2, Bk), P("colorblind.vermilion", "Vermilion", Wh, 0xD55E00, Bk),
            P("colorblind.purple", "Purple", Bk, 0xCC79A7, Bk),
        ]),
    ];

    /// <summary>The palette groups, Basic first. Basic starts with the annotation color
    /// <paramref name="key"/>: filled, and light with a colored outline.</summary>
    public static IReadOnlyList<CalloutPaletteGroup> Groups(Color key, double fontSize = 28)
    {
        key.A = 255;
        CalloutPaletteGroup basic = new("basic", "Basic",
        [
            new("basic.current", "Current color", TextBoxStyle.ContrastTextColor(key, fontSize), key, Ink),
            new("basic.current-light", "Current color, light", Ink, White, key),
            new("basic.black", "Black", White, Ink, White),
            new("basic.white", "White", Ink, White, Color.FromArgb(255, 138, 143, 152)),
            P("basic.red", "Red", Wh, 0xDC2626, Bk), P("basic.blue", "Blue", Wh, 0x2563EB, Bk),
            P("basic.green", "Green", Wh, 0x16A34A, Bk), P("basic.yellow", "Yellow", Bk, 0xFACC15, Bk),
            P("basic.orange", "Orange", Bk, 0xF97316, Bk), P("basic.purple", "Purple", Wh, 0x7C3AED, Bk),
            P("basic.pink", "Pink", Wh, 0xDB2777, Bk), P("basic.gray", "Gray", Wh, 0x64748B, Bk),
        ]);
        return [basic, .. s_fixedGroups];
    }

    public static IEnumerable<CalloutPalette> Palettes(Color key, double fontSize = 28) =>
        Groups(key, fontSize).SelectMany(g => g.Palettes);

    public static CalloutPalette? Palette(string? id, Color key, double fontSize = 28) =>
        Palettes(key, fontSize).FirstOrDefault(p => p.Id == id);

    /// <summary>Plain text takes the palette's fill as its color, or its text color when the
    /// fill is too light to read on most screenshots.</summary>
    public static Color PlainTextColor(CalloutPalette palette) =>
        Luminance(palette.Fill) > 0.6 ? palette.Text : palette.Fill;

    /// <summary>The style, text color and pointer for <paramref name="look"/> in
    /// <paramref name="palette"/>. The pointer only changes on rectangle and oval callouts.</summary>
    public static (TextBoxStyle Style, Color Text, CalloutPointerStyle Pointer) Apply(
        CalloutShape? shape, CalloutLook look, CalloutPalette palette, Color key, double fontSize, CalloutPointerStyle pointer)
    {
        var nextPointer = shape is CalloutShape.Rectangle or CalloutShape.Oval ? look.Pointer : pointer;
        if (look.Plain && shape is null)
            return (TextBoxStyle.Plain with { Overrides = TextStyleOverrides.All }, PlainTextColor(palette), nextPointer);
        var metrics = TextBoxStyle.Resolve(TextBoxPreset.Solid, key, fontSize).Style;
        var style = new TextBoxStyle(TextBoxPreset.Custom, palette.Fill, palette.Outline, look.BorderWidth,
            metrics.Padding, metrics.CornerRadius);
        // Keep the familiar preset name when the result is one of the original styles.
        for (var preset = TextBoxPreset.Solid; preset < TextBoxPreset.Custom; preset++)
        {
            var legacy = TextBoxStyle.Resolve(preset, key, fontSize);
            if (legacy.TextColor == palette.Text && legacy.Style == style with { Preset = preset })
            {
                style = style with { Preset = preset };
                break;
            }
        }
        return (style with { Overrides = TextStyleOverrides.All }, palette.Text, nextPointer);
    }

    /// <summary>The current colors as a palette, so a new look keeps them.</summary>
    public static CalloutPalette CurrentColors(TextBoxStyle style, Color text, Color key, double fontSize = 28) =>
        style.BackgroundColor.A == 0 && style.BorderWidth == 0
            // Plain text has no fill to keep: give the box the palette whose plain color it is.
            ? Palettes(key, fontSize).FirstOrDefault(p => PlainTextColor(p) == text) ?? Palette(DefaultPalette, key, fontSize)!
            : new("custom", "Custom", text, style.BackgroundColor, style.BorderColor);

    public static string? MatchLook(CalloutShape? shape, TextBoxStyle style, CalloutPointerStyle pointer)
    {
        foreach (var look in Looks(shape))
        {
            if (look.Plain)
            {
                if (style.BackgroundColor.A == 0 && style.BorderWidth == 0) return look.Id;
                continue;
            }
            if (Math.Abs(style.BorderWidth - look.BorderWidth) > 0.001) continue;
            if (shape is CalloutShape.Rectangle or CalloutShape.Oval && pointer.Normalized() != look.Pointer) continue;
            if (shape is null && style.BackgroundColor.A == 0) continue;
            return look.Id;
        }
        return null;
    }

    /// <summary>The palette these colors come from. Several palettes can share colors (Status
    /// "Success, soft" is Soft "Green"), so <paramref name="prefer"/>, a palette or group id, is
    /// tried first: the picker keeps showing the one that was picked.</summary>
    public static string? MatchPalette(CalloutShape? shape, TextBoxStyle style, Color text, Color key, double fontSize = 28,
        string? prefer = null)
    {
        var plain = shape is null && style.BackgroundColor.A == 0 && style.BorderWidth == 0;
        var group = prefer is null ? null : prefer.Split('.')[0] + ".";
        var palettes = Palettes(key, fontSize)
            .OrderBy(p => p.Id == prefer ? 0 : group is not null && p.Id.StartsWith(group, StringComparison.Ordinal) ? 1 : 2);
        foreach (var palette in palettes)
        {
            if (plain ? PlainTextColor(palette) == text
                : palette.Fill == style.BackgroundColor && palette.Text == text
                    && (style.BorderWidth <= 0 || palette.Outline == style.BorderColor))
                return palette.Id;
        }
        return null;
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var v = channel / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
