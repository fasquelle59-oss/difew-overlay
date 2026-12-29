using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vigie;

internal sealed record HudCardFace(string Id, string Name, string Rules, string Details);

internal sealed class HudCardArt(string cacheFolder, bool fetch = false)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(7), MaxResponseContentBufferSize = 1_500_000 };
    private readonly Dictionary<string, Task<BitmapSource?>> images = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim pending = new(3);

    internal Task<BitmapSource?> ShopPortrait(string id) => Get(id, full: false);

    internal static FrameworkElement Tile(HudCardFace card, HudCardArt? art, int width, int height, bool full = false)
    {
        var image = new Image { Stretch = full ? Stretch.Uniform : Stretch.UniformToFill };
        var tile = new Border
        {
            Width = width, Height = height, Margin = new Thickness(1, 0, 1, 0), Tag = card,
            CornerRadius = new CornerRadius(3), Background = (Brush)Application.Current.Resources["Line"], ClipToBounds = true
        };
        var layers = new Grid();
        var fallback = new TextBlock { Text = string.IsNullOrEmpty(card.Name) ? "?" : card.Name[..1], FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["Muted"] };
        layers.Children.Add(fallback);
        layers.Children.Add(image);
        tile.Child = layers;
        if (art is not null) tile.Loaded += async (_, _) =>
        {
            var bitmap = await art.Get(card.Id, full);
            if (bitmap is null && full) bitmap = await art.Get(card.Id, full: false);
            if (bitmap is null) return;
            image.Source = bitmap;
            fallback.Visibility = Visibility.Collapsed;
        };
        return tile;
    }

    private Task<BitmapSource?> Get(string id, bool full)
    {
        if (id.Length is < 1 or > 70 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            return Task.FromResult<BitmapSource?>(null);
        string key = (full ? "fr-" : "art-") + id;
        if (images.TryGetValue(key, out var cached)) return cached;
        if (images.Count >= 256)
        {
            var old = images.FirstOrDefault(item => item.Value.IsCompleted);
            if (old.Key is null) return Task.FromResult<BitmapSource?>(null);
            images.Remove(old.Key);
        }
        return images[key] = Load();

        async Task<BitmapSource?> Load()
        {
            await pending.WaitAsync();
            try
            {
                string path = Path.Combine(cacheFolder, key + (full ? ".png" : ".jpg"));
                bool cachedFile = File.Exists(path) && (!full || File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-7));
                byte[] bytes;
                if (cachedFile) bytes = await File.ReadAllBytesAsync(path);
                else if (fetch)
                {
                    string route = full ? $"render/latest/frFR/256x/{id}.png" : $"256x/{id}.jpg";
                    bytes = await Http.GetByteArrayAsync($"https://art.hearthstonejson.com/v1/{route}");
                }
                else return null;
                if (bytes.Length is 0 or > 1500000) return null;
                var bitmap = new BitmapImage();
                using var stream = new MemoryStream(bytes, writable: false);
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = full ? 256 : 80;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                if (!cachedFile)
                {
                    try
                    {
                        Directory.CreateDirectory(cacheFolder);
                        await File.WriteAllBytesAsync(path, bytes);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                return bitmap;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or
                UnauthorizedAccessException or NotSupportedException or FileFormatException) { return null; }
            finally { pending.Release(); }
        }
    }
}
