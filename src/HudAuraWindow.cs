using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Vigie;

internal sealed class HudAuraWindow : Window
{
    private static readonly Lazy<BitmapSource> AuraArt = new(LoadAura);
    private readonly Image fire = new() { Stretch = Stretch.Fill, RenderTransformOrigin = new Point(.5, .5) };
    private readonly TextBlock action = new() { FontSize = 11, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border badge;
    private HudBounds? position;
    private bool? mainPiece;
    private nint handle;

    public HudAuraWindow()
    {
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        var layers = new Grid { IsHitTestVisible = false };
        fire.Source = AuraArt.Value;
        layers.Children.Add(fire);
        layers.Children.Add(Embers());
        badge = new Border
        {
            Child = action, CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 1, 4, 2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Background = HudTheme.Accessory, BorderBrush = HudTheme.Rim, BorderThickness = new Thickness(1),
            Margin = new Thickness(4, 0, 4, 0)
        };
        layers.Children.Add(badge);
        Content = layers;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            Win.SetWindowLongW(handle, -20, Win.GetWindowLongW(handle, -20) | 0x080000A0);
        };
        DpiChanged += (_, _) => position = null;
    }

    public void Present(HudBounds bounds, bool core, CompositionOfferAdvice? suggestion = null)
    {
        badge.Visibility = suggestion is null ? Visibility.Collapsed : Visibility.Visible;
        if (suggestion is not null)
        {
            action.Text = suggestion.Action == CompositionOfferAction.CheckFreeze ? "Vérifie" : suggestion.Label;
            action.Foreground = HudTheme.Tone(suggestion.Tone);
        }
        if (core != mainPiece)
        {
            mainPiece = core;
            double peak = core ? 1 : .83;
            fire.Opacity = peak;
            if (SystemParameters.ClientAreaAnimation)
            {
                var pulse = new ScaleTransform(1, 1);
                fire.RenderTransform = pulse;
                var breath = new DoubleAnimation(.97, 1.035, TimeSpan.FromMilliseconds(920))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                pulse.BeginAnimation(ScaleTransform.ScaleXProperty, breath);
                pulse.BeginAnimation(ScaleTransform.ScaleYProperty, breath);
                fire.BeginAnimation(OpacityProperty, new DoubleAnimation(peak * .79, peak, TimeSpan.FromMilliseconds(650))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            }
        }
        var outer = VisualBounds(bounds);
        bool opening = !IsVisible;
        if (opening) new WindowInteropHelper(this).EnsureHandle();
        if (opening || position != outer)
        {
            double dpi = (Win.GetDpiForWindow(handle) is uint value && value > 0 ? value : 96) / 96d;
            badge.Margin = new Thickness(4, (bounds.Y - outer.Y) / dpi, 4, 0);
            if (Win.SetWindowPos(handle, new nint(-1), outer.X, outer.Y, outer.Width, outer.Height, 0x0010 | 0x0200))
                position = outer;
        }
        if (opening) Show();
    }

    internal static HudBounds VisualBounds(HudBounds card)
    {
        int x = (int)Math.Round(card.Width * .16), y = (int)Math.Round(card.Height * .15);
        return new(card.X - x, card.Y - y, card.Width + x * 2, card.Height + y * 2);
    }

    private static BitmapSource LoadAura()
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri("pack://application:,,,/DifewOverlay;component/Resources/aura-feu-eclairs.png");
        image.DecodePixelWidth = 480;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static Viewbox Embers()
    {
        var canvas = new Canvas { Width = 100, Height = 125 };
        (double X, double Y)[] points = [(14, 88), (9, 62), (19, 38), (31, 26), (43, 107),
            (68, 108), (89, 84), (91, 48), (73, 24), (56, 13)];
        for (int i = 0; i < points.Length; i++)
        {
            double radius = i % 3 == 0 ? 2 : 1.3;
            var motion = new TranslateTransform();
            var point = new Ellipse
            {
                Width = radius * 2, Height = radius * 2, RenderTransform = motion,
                Fill = new RadialGradientBrush(i % 3 == 0 ? Colors.White : Color.FromRgb(255, 217, 96),
                    Color.FromArgb(0, 255, 93, 30))
            };
            canvas.Children.Add(point);
            Canvas.SetLeft(point, points[i].X);
            Canvas.SetTop(point, points[i].Y);
            if (!SystemParameters.ClientAreaAnimation) continue;
            var life = TimeSpan.FromMilliseconds(1000 + i % 4 * 160);
            var start = TimeSpan.FromMilliseconds(i * 83);
            motion.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -13, life)
                { BeginTime = start, RepeatBehavior = RepeatBehavior.Forever });
            point.BeginAnimation(OpacityProperty, new DoubleAnimation(.95, 0, life)
                { BeginTime = start, RepeatBehavior = RepeatBehavior.Forever });
        }
        return new Viewbox { Stretch = Stretch.Fill, Child = canvas };
    }
}
