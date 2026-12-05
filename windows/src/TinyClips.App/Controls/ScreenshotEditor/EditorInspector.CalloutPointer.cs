using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using TinyClips.Core.Editing;
using ShapesPath = Microsoft.UI.Xaml.Shapes.Path;

namespace TinyClips.App.ScreenshotEditor;

/// <summary>The callout pointer style picker: preset chips that preview each style, and
/// details for building a custom one.</summary>
public sealed partial class EditorInspector
{
    private static readonly (CalloutPointerPreset Preset, string Name)[] s_pointerPresets =
    [
        (CalloutPointerPreset.Wedge, "Wedge"),
        (CalloutPointerPreset.Arrow, "Arrow"),
        (CalloutPointerPreset.Tapered, "Tapered arrow"),
        (CalloutPointerPreset.Block, "Block arrow"),
        (CalloutPointerPreset.Line, "Line"),
        (CalloutPointerPreset.Dashed, "Dashed arrow"),
        (CalloutPointerPreset.Dotted, "Dotted line"),
    ];

    private readonly List<(CalloutPointerPreset Preset, ToggleButton Chip)> _pointerChips = [];
    private CalloutShape? _shownShape;
    private CalloutPointerStyle _shownPointer = CalloutPointerStyle.Wedge;

    private void ShowCalloutPointer(CalloutPointerStyle pointer)
    {
        var was = _inspectorInitializing;
        _inspectorInitializing = true;
        _shownPointer = pointer;
        EnsurePointerChips();
        var usesStyle = _shownShape is CalloutShape.Rectangle or CalloutShape.Oval;
        CalloutPointerSection.Visibility = usesStyle ? Visibility.Visible : Visibility.Collapsed;
        // The wedge size only shapes wedges (and thought-bubble dots).
        CalloutPointerWidthSlider.Visibility = _shownShape.HasValue && !(usesStyle && pointer.IsConnector)
            ? Visibility.Visible : Visibility.Collapsed;
        var preset = pointer.Preset;
        foreach (var (chipPreset, chip) in _pointerChips) chip.IsChecked = chipPreset == preset;
        CalloutPointerKindCombo.SelectedIndex = (int)pointer.Kind;
        CalloutPointerLineOptions.Visibility = pointer.IsConnector ? Visibility.Visible : Visibility.Collapsed;
        CalloutPointerDashCombo.SelectedIndex = (int)pointer.Dash;
        CalloutPointerEndCombo.SelectedIndex = (int)pointer.End;
        CalloutPointerStartCombo.SelectedIndex = (int)pointer.Start;
        CalloutPointerLineWidthSlider.Value = pointer.Width;
        CalloutPointerTaperSlider.Value = Math.Round(pointer.Taper * 100);
        CalloutPointerBendSlider.Value = Math.Round(pointer.Bend * 100);
        CalloutPointerHeadSlider.Value = Math.Round(pointer.HeadScale * 100);
        CalloutPointerMergedCheck.IsChecked = pointer.Merged;
        _inspectorInitializing = was;
    }

    private void ApplyCalloutPointer(CalloutPointerStyle style)
    {
        style = style.Normalized();
        _controller.SetCalloutPointerStyle(style);
        ShowCalloutPointer(style);
    }

    private void EnsurePointerChips()
    {
        if (_pointerChips.Count > 0) return;
        foreach (var (preset, name) in s_pointerPresets)
        {
            var chip = new ToggleButton
            {
                Width = 56,
                Height = 40,
                Padding = new Thickness(0),
                Content = PointerPreview(CalloutPointerStyle.For(preset)),
            };
            ToolTipService.SetToolTip(chip, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(chip, $"EditorCalloutPointer{preset}");
            chip.Click += (_, _) => ApplyCalloutPointer(CalloutPointerStyle.For(preset));
            _pointerChips.Add((preset, chip));
            CalloutPointerPresetGrid.Children.Add(chip);
        }
    }

    /// <summary>A small outlined callout drawn with the real geometry, pointing down-left.</summary>
    private static Canvas PointerPreview(CalloutPointerStyle style)
    {
        const double scale = 0.5;
        var body = new RectD(36, 6, 56, 32);
        var outline = TextBoxStyle.Plain with { BorderWidth = 3, CornerRadius = 8, BorderColor = Microsoft.UI.Colors.Black };
        var drawing = CalloutConnectorGeometry.Drawing(body, [new PointD(10, 70)], outline, 20, CalloutShape.Rectangle, style, 22);
        var brush = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        var canvas = new Canvas { Width = 52, Height = 38, IsHitTestVisible = false };
        canvas.Children.Add(new ShapesPath
        {
            Data = CalloutXamlGeometry.Body(drawing, scale),
            Stroke = brush,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
        });
        canvas.Children.Add(new ShapesPath { Data = CalloutXamlGeometry.Ink(drawing, scale), Fill = brush });
        return canvas;
    }

    private void OnCalloutPointerDetailChanged(object sender, RoutedEventArgs e)
    {
        if (_inspectorInitializing || _controller is null) return;
        if (ReferenceEquals(sender, CalloutPointerKindCombo))
        {
            var kind = (CalloutPointerKind)Math.Max(0, CalloutPointerKindCombo.SelectedIndex);
            if (kind != _shownPointer.Kind)
                ApplyCalloutPointer(kind == CalloutPointerKind.Wedge ? CalloutPointerStyle.Wedge : CalloutPointerStyle.Arrow);
            return;
        }
        ApplyCalloutPointer(_shownPointer with
        {
            Dash = (CalloutLineDash)Math.Max(0, CalloutPointerDashCombo.SelectedIndex),
            End = (CalloutLineEnd)Math.Max(0, CalloutPointerEndCombo.SelectedIndex),
            Start = (CalloutLineEnd)Math.Max(0, CalloutPointerStartCombo.SelectedIndex),
            Merged = CalloutPointerMergedCheck.IsChecked == true,
        });
    }

    private void OnCalloutPointerSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_inspectorInitializing || _controller is null) return;
        ApplyCalloutPointer(_shownPointer with
        {
            Width = CalloutPointerLineWidthSlider.Value,
            Taper = CalloutPointerTaperSlider.Value / 100,
            Bend = CalloutPointerBendSlider.Value / 100,
            HeadScale = CalloutPointerHeadSlider.Value / 100,
        });
    }
}
