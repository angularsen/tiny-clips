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
        AutomaticPointerCheck.Visibility = _controller?.SelectedAnnotation is null
            && CalloutPointerWidthSlider.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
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
        ShowCalloutPointer(_controller.SelectedAnnotation is { Tool: EditTool.Callout } selected
            ? selected.CalloutPointer : _controller.CalloutPointerDefault);
    }

    private void EnsurePointerChips()
    {
        if (_pointerChips.Count > 0) return;
        foreach (var (preset, name) in s_pointerPresets)
        {
            var chip = new ToggleButton
            {
                Width = 56,
                Height = 48,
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
        var outline = TextBoxStyle.Plain with { BorderWidth = 3, CornerRadius = 10, BorderColor = Microsoft.UI.Colors.Black };
        var drawing = PreviewDrawing(PreviewBody, outline, CalloutShape.Rectangle, style);
        var brush = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        var canvas = new Canvas { Width = 52, Height = 44, IsHitTestVisible = false };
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

    private static readonly RectD PreviewBody = new(28, 8, 64, 32);

    // Every chip's pointer reaches the same point, whatever its end: an arrowhead's point, the
    // far edge of a dot or the wedge's tip.
    private static CalloutDrawing PreviewDrawing(RectD body, TextBoxStyle style, CalloutShape shape, CalloutPointerStyle pointer)
    {
        var target = new PointD(16.5, 75);
        var anchor = CalloutConnectorGeometry.BoundaryPoint(body, style.CornerRadius, shape, target);
        var length = RotatableAnnotationGeometry.Distance(anchor, target);
        var u = new PointD((target.X - anchor.X) / length, (target.Y - anchor.Y) / length);
        var drawing = CalloutConnectorGeometry.Drawing(body, new[] { target }, style, 22, shape, pointer, 28);
        var reach = Points(drawing).Max(p => (p.X - anchor.X) * u.X + (p.Y - anchor.Y) * u.Y);
        if (reach - length < 0.5) return drawing;
        var tip = new PointD(target.X - u.X * (reach - length), target.Y - u.Y * (reach - length));
        return CalloutConnectorGeometry.Drawing(body, new[] { tip }, style, 22, shape, pointer, 28);

        static IEnumerable<PointD> Points(CalloutDrawing d) =>
            d.Body.SelectMany(p => p.Segments.Select(s => s.End).Prepend(p.Start)).Concat(d.Ink.SelectMany(p => p));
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
