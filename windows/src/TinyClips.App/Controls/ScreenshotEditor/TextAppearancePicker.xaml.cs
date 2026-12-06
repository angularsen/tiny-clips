using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TinyClips.App.Controls.Studio;
using TinyClips.Core.Editing;
using Windows.System;
using Windows.UI;
using ShapesPath = Microsoft.UI.Xaml.Shapes.Path;

namespace TinyClips.App.ScreenshotEditor;

/// <summary>
/// Shape, look and palette for text and callouts, shared by the inspector and the text dialog.
/// A look (outline weight and pointer) and a palette (text, fill and outline colors) are picked
/// separately: changing one keeps the other.
/// </summary>
public sealed partial class TextAppearancePicker : UserControl
{
    // Look tiles sit on a light, screenshot-like backdrop so white bubbles still show.
    private static readonly SolidColorBrush s_tileBackdrop = new(Color.FromArgb(255, 215, 222, 232));

    private bool _isSyncing = true;
    private string _prefix = "Text";
    private CalloutShape? _shape;
    private Color _key;
    private string? _lookId;
    private string? _paletteId;
    private CalloutPalette? _previewPalette;
    private string? _tilesFor;
    private string? _chipsFor;
    private string _groupId = "basic";
    private readonly List<(string Id, ToggleButton Tile)> _lookTiles = [];
    private readonly List<(string Id, ToggleButton Chip)> _paletteChips = [];

    internal event Action<CalloutShape?>? ShapePicked;
    internal event Action<string>? LookPicked;
    internal event Action<string>? PalettePicked;

    public TextAppearancePicker()
    {
        InitializeComponent();
        UpdateMoreLooksButton();
    }

    internal void Configure(string prefix, bool showNames)
    {
        _prefix = prefix;
        AutomationProperties.SetAutomationId(ShapeGroup, prefix + "CalloutShape");
        foreach (SegmentedItem item in ShapeGroup.Items)
            AutomationProperties.SetAutomationId(item, prefix + "CalloutShape" + item.Tag);
        foreach (SegmentedItem item in ShapeGroup.Items)
            ((StackPanel)item.Content).Children[1].Visibility = showNames ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetAutomationId(LookGrid, prefix + "Look");
        AutomationProperties.SetAutomationId(MoreLooksButton, prefix + "MoreLooks");
        AutomationProperties.SetAutomationId(PaletteGroupCombo, prefix + "PaletteGroup");
        AutomationProperties.SetAutomationId(PaletteGrid, prefix + "Palette");
    }

    /// <summary>Shows the current appearance. Returns true when its colors or outline match no
    /// palette or look, so the caller can open the details.</summary>
    internal bool Show(CalloutShape? shape, TextBoxStyle style, Color ink, Color key, double fontSize, CalloutPointerStyle pointer)
    {
        _isSyncing = true;
        ShapeGroup.SelectedIndex = shape.HasValue ? (int)shape + 1 : 0;
        _shape = shape;
        _key = key;
        _lookId = CalloutStyles.MatchLook(shape, style, pointer);
        // Keep showing the palette (or at least the group) last picked when another has the same colors.
        _paletteId = CalloutStyles.MatchPalette(shape, style, ink, key, fontSize, _paletteId ?? _groupId);
        var groups = CalloutStyles.Groups(key, fontSize);
        if (_paletteId is { } matched) _groupId = groups.First(g => g.Palettes.Any(p => p.Id == matched)).Id;
        _previewPalette = CalloutStyles.Palette(_paletteId, key, fontSize) ?? CalloutStyles.CurrentColors(style, ink, key, fontSize);

        BuildLookTiles();
        // Show the chosen look even when it is one of the extra ones.
        if (_lookId is { } look && CalloutStyles.Looks(shape).ToList().FindIndex(l => l.Id == look) >= CalloutStyles.PrimaryLookCount)
            MoreLookGrid.Visibility = Visibility.Visible;
        UpdateMoreLooksButton();
        foreach (var (id, tile) in _lookTiles) tile.IsChecked = id == _lookId;

        if (PaletteGroupCombo.Items.Count != groups.Count)
        {
            PaletteGroupCombo.Items.Clear();
            foreach (var group in groups) PaletteGroupCombo.Items.Add(new ComboBoxItem { Content = group.Name, Tag = group.Id });
        }
        PaletteGroupCombo.SelectedIndex = Math.Max(0, groups.ToList().FindIndex(g => g.Id == _groupId));
        BuildPaletteChips(groups);

        var custom = _paletteId is null || !CalloutStyles.Looks(shape).Any(l => Math.Abs(l.BorderWidth - style.BorderWidth) < 0.001);
        CustomLabel.Visibility = _paletteId is null || _lookId is null ? Visibility.Visible : Visibility.Collapsed;
        _isSyncing = false;
        return custom;
    }

    private void BuildLookTiles()
    {
        var palette = _previewPalette!;
        var signature = $"{_shape}|{palette.Text}|{palette.Fill}|{palette.Outline}";
        if (signature == _tilesFor) return;
        _tilesFor = signature;
        _lookTiles.Clear();
        LookGrid.Children.Clear();
        MoreLookGrid.Children.Clear();
        var looks = CalloutStyles.Looks(_shape);
        for (var i = 0; i < looks.Count; i++)
        {
            var look = looks[i];
            var tile = new ToggleButton
            {
                Width = 56,
                Height = 48,
                Padding = new Thickness(0),
                Content = LookPreview(_shape, look, palette, _key),
            };
            ToolTipService.SetToolTip(tile, look.Name);
            AutomationProperties.SetName(tile, look.Name);
            AutomationProperties.SetAutomationId(tile, $"{_prefix}Look{look.Id}");
            var id = look.Id;
            tile.Click += (_, _) =>
            {
                if (_isSyncing) return;
                LookPicked?.Invoke(id);
            };
            _lookTiles.Add((id, tile));
            (i < CalloutStyles.PrimaryLookCount ? LookGrid : MoreLookGrid).Children.Add(tile);
        }
    }

    private void BuildPaletteChips(IReadOnlyList<CalloutPaletteGroup> groups)
    {
        var group = groups.FirstOrDefault(g => g.Id == _groupId) ?? groups[0];
        var plain = _lookId == "plain";
        // Rebuild only when the chips change, so a chip keeps keyboard focus after it is picked.
        var signature = $"{group.Id}|{plain}|{_key}|{string.Join(",", group.Palettes.Select(p => $"{p.Text}{p.Fill}{p.Outline}"))}";
        if (signature == _chipsFor)
        {
            foreach (var (id, chip) in _paletteChips) chip.IsChecked = id == _paletteId;
            return;
        }
        _chipsFor = signature;
        _paletteChips.Clear();
        PaletteGrid.Children.Clear();
        foreach (var palette in group.Palettes)
        {
            var text = plain ? CalloutStyles.PlainTextColor(palette) : palette.Text;
            var chip = new ToggleButton
            {
                Width = 36,
                Height = 32,
                Padding = new Thickness(2),
                IsChecked = palette.Id == _paletteId,
                Content = new Border
                {
                    Width = 30,
                    Height = 24,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(plain ? Microsoft.UI.Colors.Transparent : palette.Fill),
                    BorderBrush = new SolidColorBrush(plain ? Microsoft.UI.Colors.Transparent : palette.Outline),
                    BorderThickness = new Thickness(1.5),
                    Child = new TextBlock
                    {
                        Text = "Aa",
                        FontSize = 12,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(text),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            };
            var name = group.Id == "basic" ? palette.Name : $"{palette.Name}, {group.Name}";
            ToolTipService.SetToolTip(chip, name);
            AutomationProperties.SetName(chip, $"{name} palette");
            AutomationProperties.SetAutomationId(chip, $"{_prefix}Palette.{palette.Id}");
            var id = palette.Id;
            chip.Click += (_, _) =>
            {
                if (_isSyncing) return;
                _paletteId = id;
                PalettePicked?.Invoke(id);
            };
            _paletteChips.Add((id, chip));
            PaletteGrid.Children.Add(chip);
        }
    }

    /// <summary>A small text box or callout in the palette, drawn with the real geometry.</summary>
    private static FrameworkElement LookPreview(CalloutShape? shape, CalloutLook look, CalloutPalette palette, Color key)
    {
        var host = new Grid { Width = 52, Height = 44, CornerRadius = new CornerRadius(4), Background = s_tileBackdrop, IsHitTestVisible = false };
        if (shape is null)
        {
            var sample = new TextBlock
            {
                Text = "Aa",
                FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (look.Plain)
            {
                sample.Foreground = new SolidColorBrush(CalloutStyles.PlainTextColor(palette));
                host.Children.Add(sample);
            }
            else
            {
                sample.Foreground = new SolidColorBrush(palette.Text);
                host.Children.Add(new Border
                {
                    Width = 36,
                    Height = 24,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(palette.Fill),
                    BorderBrush = new SolidColorBrush(palette.Outline),
                    BorderThickness = new Thickness(look.BorderWidth),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = sample,
                });
            }
            return host;
        }

        const double scale = 0.5;
        var (style, text, pointer) = CalloutStyles.Apply(shape, look, palette, key, 28, look.Pointer);
        style = style with { CornerRadius = 10, Padding = 0, BorderWidth = look.BorderWidth * 2 };
        var body = shape == CalloutShape.Thought ? new RectD(28, 6, 64, 40) : PreviewBody;
        var drawing = PreviewDrawing(body, style, shape.Value, pointer);
        var canvas = new Canvas { Width = 52, Height = 44 };
        var outline = look.BorderWidth > 0 ? new SolidColorBrush(palette.Outline) : null;
        canvas.Children.Add(new ShapesPath
        {
            Data = CalloutXamlGeometry.Body(drawing, scale),
            Fill = new SolidColorBrush(palette.Fill),
            Stroke = outline,
            StrokeThickness = look.BorderWidth,
            StrokeLineJoin = PenLineJoin.Round,
        });
        if (CalloutXamlGeometry.Ink(drawing, scale) is { } ink)
            canvas.Children.Add(new ShapesPath { Data = ink, Fill = new SolidColorBrush(CalloutPointerStyle.InkColor(style)) });
        var lineBrush = new SolidColorBrush(text);
        canvas.Children.Add(Line(body.X * scale + 6, body.Y * scale + (shape == CalloutShape.Thought ? 8 : 5), 16, lineBrush));
        canvas.Children.Add(Line(body.X * scale + 6, body.Y * scale + (shape == CalloutShape.Thought ? 12 : 9), 10, lineBrush));
        host.Children.Add(canvas);
        return host;
    }

    /// <summary>The bubble in look and pointer tiles, in image pixels drawn at half size.</summary>
    internal static readonly RectD PreviewBody = new(28, 8, 64, 32);

    // Every tile's pointer reaches the same point, whatever its end: an arrowhead's point, the
    // far edge of a dot or the wedge's tip.
    internal static CalloutDrawing PreviewDrawing(RectD body, TextBoxStyle style, CalloutShape shape, CalloutPointerStyle pointer)
    {
        var target = new PointD(16.5, 75); // about 13% shorter than reaching the tile corner
        var anchor = CalloutConnectorGeometry.BoundaryPoint(body, style.CornerRadius, shape, target);
        var length = RotatableAnnotationGeometry.Distance(anchor, target);
        var u = new PointD((target.X - anchor.X) / length, (target.Y - anchor.Y) / length);
        var drawing = CalloutConnectorGeometry.Drawing(body, [target], style, 22, shape, pointer, 28);
        var reach = Points(drawing).Max(p => (p.X - anchor.X) * u.X + (p.Y - anchor.Y) * u.Y);
        if (reach - length < 0.5) return drawing;
        var tip = new PointD(target.X - u.X * (reach - length), target.Y - u.Y * (reach - length));
        return CalloutConnectorGeometry.Drawing(body, [tip], style, 22, shape, pointer, 28);

        static IEnumerable<PointD> Points(CalloutDrawing d) =>
            d.Body.SelectMany(p => p.Segments.Select(s => s.End).Prepend(p.Start)).Concat(d.Ink.SelectMany(p => p));
    }

    private static Microsoft.UI.Xaml.Shapes.Rectangle Line(double x, double y, double width, Brush brush)
    {
        var line = new Microsoft.UI.Xaml.Shapes.Rectangle { Width = width, Height = 2, RadiusX = 1, RadiusY = 1, Fill = brush };
        Canvas.SetLeft(line, x);
        Canvas.SetTop(line, y);
        return line;
    }

    private void UpdateMoreLooksButton()
    {
        var extra = CalloutStyles.Looks(_shape).Count > CalloutStyles.PrimaryLookCount;
        MoreLooksButton.Visibility = extra ? Visibility.Visible : Visibility.Collapsed;
        if (!extra) MoreLookGrid.Visibility = Visibility.Collapsed;
        MoreLooksButton.Content = MoreLookGrid.Visibility == Visibility.Visible ? "Fewer looks" : "More looks";
        AutomationProperties.SetName(MoreLooksButton, (string)MoreLooksButton.Content);
    }

    private void OnMoreLooksClick(object sender, RoutedEventArgs e)
    {
        MoreLookGrid.Visibility = MoreLookGrid.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        UpdateMoreLooksButton();
    }

    private void OnPaletteGroupChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncing || PaletteGroupCombo.SelectedItem is not ComboBoxItem { Tag: string id } || id == _groupId) return;
        _groupId = id;
        BuildPaletteChips(CalloutStyles.Groups(_key));
    }

    private void OnShapeChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_isSyncing && !ShapeGroup.IsApplyingTemplate && ShapeGroup.SelectedIndex >= 0)
            ShapePicked?.Invoke(ShapeGroup.SelectedIndex == 0 ? null : (CalloutShape)(ShapeGroup.SelectedIndex - 1));
    }

    private void OnGroupKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var group = (StudioSegmented)sender;
        var choices = group.Items.Cast<SegmentedItem>().Where(i => i.Visibility == Visibility.Visible).ToArray();
        var index = Array.IndexOf(choices, group.SelectedItem as SegmentedItem);
        if (e.Key is VirtualKey.Left or VirtualKey.Right or VirtualKey.Home or VirtualKey.End)
        {
            index = e.Key switch
            {
                VirtualKey.Home => 0, VirtualKey.End => choices.Length - 1,
                VirtualKey.Left => index <= 0 ? choices.Length - 1 : index - 1,
                _ => (index + 1) % choices.Length,
            };
            group.SelectedItem = choices[index];
            choices[index].Focus(FocusState.Keyboard);
            e.Handled = true;
        }
    }
}
