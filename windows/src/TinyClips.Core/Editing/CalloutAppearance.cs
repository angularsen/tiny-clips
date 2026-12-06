using Windows.UI;

namespace TinyClips.Core.Editing;

// None in the inspector means EditTool.Text, not a fourth kind of callout.
public enum CalloutShape { Rectangle, Oval, Thought }

[Flags]
public enum TextStyleOverrides
{
    None = 0, Foreground = 1, Background = 2, Border = 4, BorderWidth = 8, Padding = 16, Radius = 32,
    All = Foreground | Background | Border | BorderWidth | Padding | Radius,
}

public static class CalloutAppearance
{
    public static Color AgentKey => Color.FromArgb(255, 229, 52, 46);

    public static double InitialPointerWidth(double fontSize) => Math.Clamp(.75 * fontSize, 24, 120);
    public static double InitialTailLength(double fontSize) => Math.Clamp(1.25 * fontSize, 40, 160);

    public static bool ShowsRadius(CalloutShape? shape, TextBoxStyle style) =>
        shape == CalloutShape.Rectangle || (shape is null && (style.BackgroundColor.A > 0 || style.BorderWidth > 0));

    public static (TextBoxStyle Style, Color TextColor) Starter(CalloutShape? shape, Color key, double fontSize) =>
        TextBoxStyle.Resolve(shape switch
        {
            null => TextBoxPreset.Plain,
            CalloutShape.Thought => TextBoxPreset.Outline,
            _ => TextBoxPreset.Solid,
        }, key, fontSize);

    /// <summary>Change only the automatic parts. Choosing a theme pins the whole theme;
    /// changing one swatch pins only that swatch, even when it matches a starter color.</summary>
    public static (TextBoxStyle Style, Color TextColor) ForShape(
        CalloutShape? shape, TextBoxStyle current, Color currentText, Color key, double fontSize, CalloutShape? from = null)
    {
        var (style, text) = Starter(shape, key, fontSize);
        var edits = current.Overrides;
        if (edits == TextStyleOverrides.All) return (current, currentText);
        var keepMetrics = edits != TextStyleOverrides.None && from.HasValue && shape.HasValue;
        bool Has(TextStyleOverrides field) => (edits & field) != 0;
        return (style with
        {
            Preset = edits == TextStyleOverrides.None || (shape is null && edits == TextStyleOverrides.Foreground)
                ? style.Preset : TextBoxPreset.Custom,
            BackgroundColor = Has(TextStyleOverrides.Background) ? current.BackgroundColor : style.BackgroundColor,
            BorderColor = Has(TextStyleOverrides.Border) ? current.BorderColor : style.BorderColor,
            BorderWidth = Has(TextStyleOverrides.BorderWidth) ? current.BorderWidth : style.BorderWidth,
            Padding = keepMetrics || Has(TextStyleOverrides.Padding) ? current.Padding : style.Padding,
            CornerRadius = keepMetrics || Has(TextStyleOverrides.Radius) ? current.CornerRadius : style.CornerRadius,
            Overrides = edits,
        }, Has(TextStyleOverrides.Foreground) ? currentText : text);
    }
}
