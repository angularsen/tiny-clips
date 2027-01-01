using Windows.UI;

namespace TinyClips.Core.Editing;

/// <summary>How a callout reaches what it points at: the classic wedge that is part of the
/// bubble, or a connector line drawn from the bubble's edge to the tip.</summary>
public enum CalloutPointerKind
{
    Wedge,
    Connector,
}

public enum CalloutLineDash
{
    Solid,
    Dashed,
    Dotted,
}

/// <summary>What a connector ends in, at the tip or at the bubble.</summary>
public enum CalloutLineEnd
{
    None,
    Arrow,
    Dot,
}

/// <summary>Pointer style presets; the inspector lists them in this order.</summary>
public enum CalloutPointerPreset
{
    Wedge,
    Arrow,
    Tapered,
    Line,
    Dashed,
    Dotted,
    Custom,
}

/// <summary>
/// A callout's pointer style, shared by all of its arrows. <see cref="Width"/> is the connector's
/// line width in source-image pixels, or 0 to follow the font size. <see cref="Taper"/> thins the
/// line toward the bubble (0 = even, 1 = a point). <see cref="Bend"/> curves it as the arrow
/// tool's bend does. <see cref="Merged"/> (the presets' default) makes the connector part of the
/// bubble, filled and outlined with it; otherwise it is drawn in the bubble's outline color.
/// </summary>
public readonly record struct CalloutPointerStyle(
    CalloutPointerKind Kind,
    CalloutLineDash Dash,
    CalloutLineEnd Start,
    CalloutLineEnd End,
    double Width,
    double Taper,
    double Bend,
    double HeadScale,
    bool Merged)
{
    public const double MaximumWidth = 40;
    public const double MaximumBend = 0.6;
    public const double MinimumHeadScale = 0.5;
    public const double MaximumHeadScale = 3;

    public static readonly CalloutPointerStyle Wedge = new(CalloutPointerKind.Wedge, CalloutLineDash.Solid, CalloutLineEnd.None, CalloutLineEnd.None, 0, 0, 0, 1, false);
    public static readonly CalloutPointerStyle Arrow = Connector(CalloutLineDash.Solid, CalloutLineEnd.Arrow) with { HeadScale = 0.7 };
    public static readonly CalloutPointerStyle Tapered = Connector(CalloutLineDash.Solid, CalloutLineEnd.Arrow) with { Taper = 0.6, HeadScale = 0.8 };
    public static readonly CalloutPointerStyle Line = Connector(CalloutLineDash.Solid, CalloutLineEnd.Dot) with { HeadScale = 0.8 };
    public static readonly CalloutPointerStyle Dashed = Connector(CalloutLineDash.Dashed, CalloutLineEnd.Arrow);
    public static readonly CalloutPointerStyle Dotted = Connector(CalloutLineDash.Dotted, CalloutLineEnd.Dot);

    private static CalloutPointerStyle Connector(CalloutLineDash dash, CalloutLineEnd end) =>
        new(CalloutPointerKind.Connector, dash, CalloutLineEnd.None, end, 0, 0, 0, 1, true);

    public static CalloutPointerStyle For(CalloutPointerPreset preset) => preset switch
    {
        CalloutPointerPreset.Arrow => Arrow,
        CalloutPointerPreset.Tapered => Tapered,
        CalloutPointerPreset.Line => Line,
        CalloutPointerPreset.Dashed => Dashed,
        CalloutPointerPreset.Dotted => Dotted,
        _ => Wedge,
    };

    /// <summary>The preset this style matches, or <see cref="CalloutPointerPreset.Custom"/>.</summary>
    public CalloutPointerPreset Preset
    {
        get
        {
            if (Kind == CalloutPointerKind.Wedge) return CalloutPointerPreset.Wedge;
            foreach (var preset in Enum.GetValues<CalloutPointerPreset>())
                if (preset is not (CalloutPointerPreset.Wedge or CalloutPointerPreset.Custom) && Matches(For(preset)))
                    return preset;
            return CalloutPointerPreset.Custom;
        }
    }

    public bool IsConnector => Kind == CalloutPointerKind.Connector;

    /// <summary>The connector width before any explicit <see cref="Width"/>: a little heavier
    /// than a text stroke, and up to three times that when the line is part of the bubble.</summary>
    public double AutoWidth(double fontSize) =>
        Math.Clamp(Math.Round(0.14 * fontSize, MidpointRounding.AwayFromZero), 2, 24) * AutoWeight;

    /// <summary>How many text strokes wide an automatic connector is. A solid line with an
    /// arrowhead is the heaviest; without one, or broken into dashes or dots, the same width reads
    /// heavier, so those are drawn thinner.</summary>
    private double AutoWeight => !Merged ? 1 : Dash switch
    {
        CalloutLineDash.Dashed => 2,
        CalloutLineDash.Dotted => 2.5,
        _ => Start == CalloutLineEnd.Arrow || End == CalloutLineEnd.Arrow ? 3 : 2,
    };

    public double ResolvedWidth(double fontSize) => Width > 0 ? Width : AutoWidth(fontSize);

    /// <summary>Clamps every field into its supported range.</summary>
    public CalloutPointerStyle Normalized() => this with
    {
        Width = double.IsFinite(Width) ? Math.Clamp(Width, 0, MaximumWidth) : 0,
        Taper = double.IsFinite(Taper) ? Math.Clamp(Taper, 0, 1) : 0,
        Bend = double.IsFinite(Bend) ? Math.Clamp(Bend, -MaximumBend, MaximumBend) : 0,
        HeadScale = double.IsFinite(HeadScale) ? Math.Clamp(HeadScale, MinimumHeadScale, MaximumHeadScale) : 1,
    };

    /// <summary>A connector that is not part of the bubble uses the bubble's outline color, or
    /// its fill when it has no visible outline.</summary>
    public static Color InkColor(TextBoxStyle style) =>
        style.BorderWidth > 0 && style.BorderColor.A > 0 ? style.BorderColor : style.BackgroundColor;

    private bool Matches(CalloutPointerStyle other) =>
        Kind == other.Kind && Dash == other.Dash && Start == other.Start && End == other.End && Merged == other.Merged
        && Math.Abs(Width - other.Width) < 0.001
        && Math.Abs(Taper - other.Taper) < 0.001
        && Math.Abs(Bend - other.Bend) < 0.001
        && Math.Abs(HeadScale - other.HeadScale) < 0.001;
}
