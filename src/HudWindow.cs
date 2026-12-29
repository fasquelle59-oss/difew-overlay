using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;

namespace Vigie;

internal sealed class HudWindow : Window
{
    private const int ExtendedStyle = -20;
    private const int MouseThrough = 0x20;
    private const int NoActivate = 0x08000000;
    private const int ToolWindow = 0x80;

    private HudPanel? model;
    private TextBlock? subtitle;
    private HudBounds? position;
    private double scale = 1;
    private nint handle;
    private bool canDrag;
    private StackPanel? contentRoot;
    private ContentControl? skinHost;
    private FrameworkElement? accessory;
    private bool interactive;
    private HudBounds? origin;
    private Win.Point pointer;
    internal Action<int, int>? Dragged;
    internal HudBounds? Bounds => position;
    internal nint Handle => handle;
    internal bool IsDragging => origin is not null;
    internal HudPanel? DisplayedPanel => IsVisible ? model : null;
    internal HudCardArt? Art { get; set; }

    internal void AttachControls(FrameworkElement controls, bool interactive = true)
    {
        accessory = controls;
        HudTheme.ApplyControls(controls);
        this.interactive = interactive;
    }

    public HudWindow()
    {
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        UseLayoutRounding = true;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            ApplyInputStyle();
            HwndSource.FromHwnd(handle)?.AddHook(HitTest);
        };
        DpiChanged += (_, _) => position = null;
        PreviewMouseLeftButtonDown += (_, args) =>
        {
            if (!canDrag || position is not { } current || !Win.ControlDown() || !Win.GetCursorPos(out pointer)) return;
            if (!CaptureMouse()) return;
            origin = current;
            args.Handled = true;
        };
        MouseMove += (_, _) => Drag();
        MouseLeftButtonUp += (_, _) => Finish();
        LostMouseCapture += (_, _) => Finish();
    }

    private nint HitTest(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (interactive && accessory is { IsLoaded: true } && !canDrag && (message == 0x84 || message == 0x21) &&
            Win.GetCursorPos(out var cursor))
        {
            var local = accessory.PointFromScreen(new Point(cursor.X, cursor.Y));
            if (local.X >= 0 && local.Y >= 0 && local.X < accessory.ActualWidth && local.Y < accessory.ActualHeight)
                return 0;
        }
        if (message == 0x21) { handled = true; return 3; }
        if (message != 0x84 || canDrag && Win.ControlDown()) return 0;
        handled = true;
        return -1;
    }

    internal void UpdateDrag(bool enabled)
    {
        if (!enabled) Finish();
        if (enabled == canDrag) return;
        canDrag = enabled;
        ApplyInputStyle();
        Cursor = enabled ? Cursors.SizeAll : Cursors.Arrow;
    }

    private void ApplyInputStyle()
    {
        if (handle == 0) return;
        int current = Win.GetWindowLongW(handle, ExtendedStyle);
        int style = (current | ToolWindow) & ~(MouseThrough | NoActivate);
        if (canDrag || !interactive) style |= NoActivate;
        if (!canDrag && !interactive) style |= MouseThrough;
        if (style != current) Win.SetWindowLongW(handle, ExtendedStyle, style);
    }

    private void Drag()
    {
        if (origin is not { } initial || !Win.GetCursorPos(out var now)) return;
        if (!Win.ControlDown()) { Finish(); return; }
        Move(initial with { X = initial.X + now.X - pointer.X, Y = initial.Y + now.Y - pointer.Y });
    }

    private void Finish()
    {
        if (origin is not { } initial) return;
        origin = null;
        ReleaseMouseCapture();
        if (position is { } placed && placed != initial) Dragged?.Invoke(placed.X, placed.Y);
    }

    internal void Present(HudPanel panel, HudBounds bounds, double contentScale, double opacity)
    {
        if (origin is not null) return;
        if (Opacity != opacity) Opacity = opacity;
        bool newLayout = model is null || model.Spec != panel.Spec || model.Height != panel.Height || scale != contentScale;
        bool newContent = model is null || model.Spec != panel.Spec || model.Title != panel.Title || model.Marker != panel.Marker ||
            model.MarkerCard != panel.MarkerCard ||
            (model.Caption is null) != (panel.Caption is null) || model.Lines.Length != panel.Lines.Length ||
            !model.Lines.SequenceEqual(panel.Lines) || !(model.Board ?? []).SequenceEqual(panel.Board ?? []);
        if (newContent)
        {
            if (Title.Length == 0 || model?.Spec.Module != panel.Spec.Module)
                Title = $"Difew Overlay · {panel.Spec.Label}";
            var skin = HudArtwork.Make(panel, out subtitle, Art);
            if (contentRoot is null && accessory is not null)
            {
                contentRoot = new StackPanel();
                skinHost = new ContentControl();
                contentRoot.Children.Add(skinHost);
                contentRoot.Children.Add(accessory);
                Content = contentRoot;
            }
            if (skinHost is not null) skinHost.Content = skin;
            else Content = skin;
        }
        else if (subtitle is not null && panel.Caption is string caption && subtitle.Text != caption)
            subtitle.Text = caption;
        model = panel;
        if (newContent || newLayout)
        {
            scale = contentScale;
            ((FrameworkElement)Content).LayoutTransform = new ScaleTransform(scale, scale);
        }
        if (newLayout)
        {
            Width = panel.Spec.Width * scale;
            Height = panel.Height * scale;
            position = null;
        }
        bool opening = !IsVisible;
        if (opening)
        {
            new WindowInteropHelper(this).EnsureHandle();
            Move(bounds);
            Show();
        }
        if (opening || position != bounds) Move(bounds);
    }

    internal HudCardFace? CardAt(Win.Point point)
    {
        if (!IsVisible || position is not { } bounds || point.X < bounds.X || point.Y < bounds.Y ||
            point.X >= bounds.X + bounds.Width || point.Y >= bounds.Y + bounds.Height || Content is not Visual content)
            return null;
        var target = VisualTreeHelper.HitTest(content, content.PointFromScreen(new Point(point.X, point.Y)))?.VisualHit;
        while (target is not null)
        {
            if (target is FrameworkElement { Tag: HudCardFace card }) return card;
            if (ReferenceEquals(target, content)) break;
            target = VisualTreeHelper.GetParent(target);
        }
        return null;
    }

    private void Move(HudBounds bounds)
    {
        if (Win.SetWindowPos(handle, new nint(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0010 | 0x0200))
            position = bounds;
    }

    internal void Conceal()
    {
        UpdateDrag(false);
        if (IsVisible) Hide();
        position = null;
    }
}

internal static class HudArtwork
{
    public static Border Make(HudPanel panel) => Make(panel, out _);

    public static Border Make(HudPanel panel, out TextBlock? subtitle, HudCardArt? art = null)
    {
        if (panel.Marker == "hand-count")
        {
            subtitle = null;
            var count = Text(panel.Title, 11, "Ink", true);
            count.HorizontalAlignment = HorizontalAlignment.Center;
            count.VerticalAlignment = VerticalAlignment.Center;
            return new Border
            {
                Child = count, Background = new SolidColorBrush(Color.FromArgb(176, 21, 17, 26)),
                CornerRadius = new CornerRadius(5)
            };
        }
        if (panel.Marker is "hero" or "hero-best")
        {
            subtitle = null;
            bool best = panel.Marker == "hero-best";
            var rim = HudTheme.Tone(best ? "Gold" : panel.Title == "—" ? "Muted" : "Violet");
            var text = Text(panel.Title, 25, best ? "Gold" : "Ink", true);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var disk = new Grid();
            disk.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Fill = new SolidColorBrush(Color.FromArgb(234, 21, 14, 33)), Stroke = rim,
                StrokeThickness = best ? 3 : 1.5, Margin = new Thickness(2)
            });
            if (best) disk.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Stroke = HudTheme.Tint(rim, 110), StrokeThickness = 1, Margin = new Thickness(6)
            });
            disk.Children.Add(text);
            return new Border { Child = disk, Tag = panel.MarkerCard };
        }
        if (panel.Marker is "coin" or "position")
        {
            subtitle = null;
            bool gold = panel.Marker == "coin";
            var number = Text(panel.Title, 21, "Ink", true);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            number.Margin = new Thickness(0, 1, 0, 0);
            var medallion = new Grid();
            if (gold)
            {
                medallion.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Fill = HudTheme.Gradient(Color.FromRgb(154, 77, 29), Color.FromRgb(255, 211, 121), 120),
                    Stroke = HudTheme.Tone("Gold"), StrokeThickness = 1.5, Margin = new Thickness(1)
                });
                medallion.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Fill = HudTheme.Gradient(Color.FromRgb(87, 41, 28), Color.FromRgb(171, 83, 37), 65),
                    Stroke = HudTheme.Tone("Gold"), StrokeThickness = 1, Margin = new Thickness(5)
                });
                medallion.Children.Add(number);
                return new Border { Child = medallion, Tag = panel.MarkerCard };
            }
            number.Foreground = HudTheme.Tone("Violet");
            return new Border { Child = HudTheme.Frame(number, compact: true), Tag = panel.MarkerCard };
        }
        var body = new StackPanel { Margin = new Thickness(8, 4, 8, 6) };
        var heading = new DockPanel { Height = 27 };
        var emblem = HudTheme.Emblem(panel.Spec.Accent, panel.Spec.Module is HudModule.Summary or HudModule.Combat);
        emblem.Margin = new Thickness(1, 0, 8, 0);
        emblem.VerticalAlignment = VerticalAlignment.Center;
        var seam = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 0,11 L 7,4 L 10,4 L 3,11 Z M 7,11 L 14,4 L 17,4 L 10,11 Z"),
            Fill = HudTheme.Rim, Width = 17, Height = 13, Margin = new Thickness(5, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(seam, Dock.Right);
        heading.Children.Add(seam);
        heading.Children.Add(emblem);
        heading.Children.Add(Text(panel.Title, 13, "Ink", true));
        body.Children.Add(HudTheme.Header(heading));
        subtitle = null;
        if (panel.Caption is string caption)
        {
            subtitle = Text(caption, 11, "Muted");
            subtitle.Height = 21;
            subtitle.Padding = new Thickness(6, 0, 3, 0);
            body.Children.Add(subtitle);
        }
        if (panel.Board is { Length: > 0 } board)
        {
            var lineup = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center
            };
            foreach (var card in board) lineup.Children.Add(BoardCard(card, art));
            body.Children.Add(new Border
            {
                Height = HudLayout.BoardRowHeight, Child = lineup, CornerRadius = new CornerRadius(10),
                Background = HudTheme.RowAlt, BorderBrush = HudTheme.Tint(HudTheme.Gold, 48), BorderThickness = new Thickness(1)
            });
        }
        bool combat = panel.Spec.Module == HudModule.Combat && panel.Lines.Length >= 3 && panel.Lines[0].Tone == "HudWin";
        if (combat)
        {
            int height = 72 + (panel.Lines.Any(line => line.Damage is not null) ? HudLayout.DamageReadoutHeight : 0);
            var scores = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Height = height, Margin = new Thickness(-1, 0, -1, 0) };
            foreach (var outcome in panel.Lines.Take(3))
            {
                var cell = new StackPanel { Margin = new Thickness(6, 3, 6, 0) };
                var label = Text(outcome.Label.ToUpperInvariant(), 10, outcome.Tone!, true);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(label);
                var score = Text(outcome.Value ?? "—", 27, outcome.Tone!, true);
                score.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(score);
                if (outcome.Damage is { } damage)
                {
                    string labelText = outcome.Tone == "HudWin" ? "Dégâts infligés" : "Dégâts reçus";
                    var damageLabel = Text(labelText, 10, "Muted", true);
                    damageLabel.HorizontalAlignment = HorizontalAlignment.Center;
                    var amount = Text(damage.Value, 18, outcome.Tone!, true);
                    amount.HorizontalAlignment = HorizontalAlignment.Center;
                    var detail = Text(damage.Detail, 9, "Muted");
                    detail.HorizontalAlignment = HorizontalAlignment.Center;
                    cell.Children.Add(damageLabel);
                    cell.Children.Add(amount);
                    cell.Children.Add(detail);
                }
                var tone = HudTheme.Tone(outcome.Tone!);
                scores.Children.Add(new Border
                {
                    Child = cell, Background = HudTheme.Tint(tone, 24), BorderBrush = tone,
                    BorderThickness = new Thickness(0, 2, 0, 0), CornerRadius = new CornerRadius(4, 4, 8, 4),
                    Margin = new Thickness(2, 3, 2, 5), VerticalAlignment = VerticalAlignment.Stretch
                });
            }
            body.Children.Add(scores);
        }
        int index = 0;
        foreach (var line in panel.Lines.Skip(combat ? 3 : 0))
        {
            var row = new DockPanel();
            var accent = HudTheme.Tone(line.Tone ?? panel.Spec.Accent);
            Brush surface = line.Highlight ? HudTheme.Tint(accent, 38) : index++ % 2 == 0 ? HudTheme.Row : HudTheme.RowAlt;
            if (line.Card is { } face)
            {
                var thumb = HudCardArt.Tile(face, art, 26, 22);
                DockPanel.SetDock(thumb, Dock.Left);
                row.Children.Add(thumb);
            }
            if (line.Value is string value)
            {
                var stat = Text(value, 11, line.Tone ?? panel.Spec.Accent, true);
                var pill = new Border
                {
                    Child = stat, Background = HudTheme.Tint(accent, 26), Padding = new Thickness(5, 1, 5, 1),
                    CornerRadius = new CornerRadius(3, 6, 3, 6), Margin = new Thickness(3, 1, 3, 1),
                    VerticalAlignment = VerticalAlignment.Center, MaxWidth = panel.Spec.Width * .55
                };
                DockPanel.SetDock(pill, Dock.Right);
                row.Children.Add(pill);
            }
            var label = Text(line.Label, 12, line.Highlight ? line.Tone ?? panel.Spec.Accent : "Ink", line.Highlight);
            label.Margin = new Thickness(5, 0, 0, 0);
            row.Children.Add(label);
            body.Children.Add(new Border
            {
                Height = 22, Margin = new Thickness(0, 0, 0, 2), Tag = line.Card,
                Background = surface, Child = row, CornerRadius = new CornerRadius(3, 6, 3, 3), BorderBrush = accent,
                BorderThickness = new Thickness(line.Highlight ? 2 : 0, 0, 0, 0)
            });
        }
        return new Border { Child = HudTheme.Frame(body), ClipToBounds = true };
    }

    private static StackPanel BoardCard(HudBoardCard card, HudCardArt? art)
    {
        var cell = new StackPanel { Width = HudLayout.BoardCardWidth, Margin = new Thickness(0, 5, 0, 0), Tag = card.Face };
        var portrait = new Grid { Width = 92, Height = 108 };
        var picture = HudCardArt.Tile(card.Face, art, 76, 100);
        picture.Margin = new Thickness(0);
        picture.Clip = new EllipseGeometry(new Point(38, 50), 38, 50);
        portrait.Children.Add(picture);
        portrait.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 76, Height = 100, Stroke = card.Golden ? HudTheme.Gold : HudTheme.Rim,
            StrokeThickness = card.Golden ? 3 : 2
        });
        portrait.Children.Add(BoardStat(card.Attack, "Attaque", HorizontalAlignment.Left,
            Color.FromRgb(99, 60, 21), HudTheme.Gold));
        portrait.Children.Add(BoardStat(card.Health, "Points de vie", HorizontalAlignment.Right,
            Color.FromRgb(105, 22, 38), HudTheme.Brush(Color.FromRgb(255, 119, 131))));
        cell.Children.Add(portrait);
        var name = Text(card.Face.Name, 11, card.Golden ? "Gold" : "Ink", true);
        name.Margin = new Thickness(3, 0, 3, 0);
        name.Height = 26;
        name.TextAlignment = TextAlignment.Center;
        name.TextWrapping = TextWrapping.Wrap;
        cell.Children.Add(name);
        return cell;
    }

    private static Border BoardStat(int value, string label, HorizontalAlignment side, Color fill, Brush rim)
    {
        var number = Text(value.ToString(), 20, "Ink", true);
        var badge = new Border
        {
            HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 5), MinWidth = 28, Height = 27,
            Background = HudTheme.Brush(fill), BorderBrush = rim, BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(13), Padding = new Thickness(3, 0, 3, 1),
            Child = new Viewbox { MaxWidth = 39, StretchDirection = StretchDirection.DownOnly, Child = number }
        };
        System.Windows.Automation.AutomationProperties.SetName(badge, $"{label} {value}");
        return badge;
    }

    private static TextBlock Text(string text, int size, string color, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = HudTheme.Tone(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        FontFamily = bold ? HudTheme.Display : SystemFonts.MessageFontFamily,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };
}
