using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vigie;

internal static class HudTheme
{
    internal static readonly Color Fire = Color.FromRgb(255, 142, 64);
    internal static readonly Color Lightning = Color.FromRgb(170, 99, 250);
    internal static readonly Brush Ink = Brush(Color.FromRgb(255, 247, 232));
    internal static readonly Brush Muted = Brush(Color.FromRgb(200, 187, 206));
    internal static readonly Brush Gold = Brush(Color.FromRgb(255, 186, 98));
    internal static readonly Brush Violet = Brush(Color.FromRgb(207, 165, 255));
    internal static readonly Brush Row = Brush(Color.FromArgb(230, 29, 21, 41));
    internal static readonly Brush RowAlt = Brush(Color.FromArgb(225, 21, 17, 33));
    internal static readonly Brush Accessory = Gradient(Color.FromRgb(19, 15, 29), Color.FromRgb(28, 17, 34), 83);
    internal static readonly Brush Rim = Gradient(Fire, Lightning, 29);
    internal static readonly Brush Selection = Brush(Color.FromRgb(50, 37, 64));
    internal static readonly FontFamily Display = new("Bahnschrift");
    private static readonly Brush Surface = Gradient(Color.FromArgb(250, 33, 22, 42), Color.FromArgb(250, 12, 12, 22), 97);
    private static readonly Brush BottomEdge = Brush(Color.FromArgb(170, 71, 46, 89));
    private static readonly Lazy<BitmapSource> Logo = new(LoadLogo);
    private static readonly Lazy<Brush> HeaderFlare = new(() =>
    {
        var brush = new ImageBrush(Logo.Value)
        {
            Viewbox = new Rect(.14, .09, .76, .35), ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Stretch = Stretch.Fill, Opacity = .13
        };
        brush.Freeze();
        return brush;
    });
    private static readonly Brush FlareMask = Gradient(Colors.Transparent, Colors.Black, 12);
    private static readonly Lazy<ResourceDictionary> Controls = new(() => new()
    {
        Source = new Uri("pack://application:,,,/DifewOverlay;component/Resources/HudControls.xaml")
    });

    internal static void ApplyControls(FrameworkElement element)
    {
        element.Resources.MergedDictionaries.Add(Controls.Value);
        if (element is Border border)
        {
            border.Background = Accessory;
            border.BorderBrush = Rim;
            border.CornerRadius = new CornerRadius(0, 0, 9, 9);
            border.BorderThickness = new Thickness(1, 0, 1, 1);
        }
    }

    internal static Brush Tone(string key) => key switch
    {
        "Ink" => Ink,
        "Muted" => Muted,
        "Gold" => Gold,
        "Violet" => Violet,
        _ => (Brush)Application.Current.Resources[key]
    };

    internal static Brush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    internal static Brush Gradient(Color from, Color to, double angle)
    {
        var brush = new LinearGradientBrush(from, to, angle);
        brush.Freeze();
        return brush;
    }

    internal static Brush Tint(Brush source, byte opacity) => source is SolidColorBrush solid
        ? Brush(Color.FromArgb(opacity, solid.Color.R, solid.Color.G, solid.Color.B)) : Row;

    internal static Grid Frame(FrameworkElement content, bool compact = false)
    {
        var frame = new Grid();
        frame.Children.Add(new FrameSurface { IsHitTestVisible = false, Compact = compact });
        frame.Children.Add(content);
        return frame;
    }

    internal static FrameworkElement Emblem(string accent, bool branded)
    {
        if (branded)
            return new Image { Source = Logo.Value, Width = 25, Height = 25, Stretch = Stretch.Uniform };
        var shape = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 10,0 L 19,5 L 19,15 L 10,20 L 1,15 L 1,5 Z M 11,4 L 5,11 L 10,11 L 9,16 L 15,9 L 10,9 Z"),
            Fill = Tone(accent), Width = 17, Height = 19, Stretch = Stretch.Uniform
        };
        return shape;
    }

    internal static Grid Header(FrameworkElement content)
    {
        var header = new Grid { Height = 27, ClipToBounds = true };
        header.Children.Add(new Border
        {
            Width = 96, Background = HeaderFlare.Value, OpacityMask = FlareMask, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch, IsHitTestVisible = false
        });
        header.Children.Add(content);
        return header;
    }

    private static BitmapSource LoadLogo()
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri("pack://application:,,,/DifewOverlay;component/Resources/logo-hud.png");
        image.DecodePixelWidth = 128;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private sealed class FrameSurface : FrameworkElement
    {
        internal bool Compact { get; init; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth - 1, h = ActualHeight - 1;
            if (w < 10 || h < 10) return;
            double cut = Math.Min(Compact ? 4 : 7, w / 4);
            var plate = new StreamGeometry();
            using (var shape = plate.Open())
            {
                shape.BeginFigure(new Point(.5, .5), true, true);
                shape.PolyLineTo([new(w - cut, .5), new(w, cut), new(w, h),
                    new(cut, h), new(.5, h - cut)], true, false);
            }
            dc.DrawGeometry(Surface, new Pen(BottomEdge, 1), plate);
            dc.PushClip(plate);
            dc.DrawRectangle(Rim, null, new Rect(0, 0, w, Compact ? 1 : 2));
            dc.Pop();
        }
    }
}
