using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vigie;

internal static class ShopPortraitLocator
{
    private const int Samples = 25;
    private readonly record struct Match(int X, int Y, int Width, int Height, double Score);
    private readonly record struct Pixel(float Light, float Red, float Blue);

    internal static Dictionary<string, HudBounds> Locate(BitmapSource frame, IReadOnlyDictionary<string, BitmapSource> portraits)
    {
        double scale = Math.Min(1, 420d / frame.PixelHeight);
        var image = Read(Resize(frame, scale), out int width, out int height);
        var located = new Dictionary<string, HudBounds>();
        foreach (var (id, portrait) in portraits)
        {
            var art = Read(portrait, out int aw, out int ah);
            var expected = new Pixel[Samples];
            for (int i = 0; i < Samples; i++)
                expected[i] = art[ah * (18 + 16 * (i / 5)) / 100 * aw + aw * (18 + 16 * (i % 5)) / 100];
            if (Find(expected) is { } hit)
            {
                int x = (int)Math.Round(hit.X / scale), y = (int)Math.Round(hit.Y / scale);
                int w = (int)Math.Round(hit.Width * 1.65 / scale), h = (int)Math.Round(hit.Height * 1.70 / scale);
                located[id] = new(x - w / 2, y - h / 2, w, h);
            }
        }
        // Two different offers cannot occupy the same space. Suppress both on ambiguity.
        foreach (string id in located.Keys.ToArray().Where(id => located.Any(other =>
                     other.Key != id && Math.Abs(other.Value.X + other.Value.Width / 2 - located[id].X - located[id].Width / 2) <
                     Math.Min(other.Value.Width, located[id].Width) / 2)).ToArray())
            located.Remove(id);
        return located;

        Match? Find(Pixel[] expected)
        {
            float mean = expected.Average(pixel => pixel.Light);
            float variance = expected.Sum(pixel => (pixel.Light - mean) * (pixel.Light - mean));
            if (variance < .07f) return null;
            float red = expected.Average(pixel => pixel.Red), blue = expected.Average(pixel => pixel.Blue);
            int minSpan = Math.Max(10, height * 4 / 100), maxSpan = height * 12 / 100;
            int step = Math.Max(2, height / 120);
            int margin = maxSpan + step * 2 + 1;
            int left = Math.Max(margin, width / 2 - height * 55 / 100);
            int right = Math.Min(width - margin - 1, width / 2 + height * 55 / 100);
            int top = Math.Max(margin, height * 22 / 100), bottom = Math.Min(height - margin - 1, height * 48 / 100);
            var nearby = new Dictionary<(int X, int Y), Match>();
            for (int span = minSpan; span <= maxSpan; span += step)
                foreach (int tall in new[] { span, span * 6 / 5, span * 7 / 5, span * 8 / 5 })
                    for (int y = top; y <= bottom; y += step)
                        for (int x = left; x <= right; x += step)
                        {
                            double score = Score(x, y, span, tall);
                            if (score < .64) continue;
                            var cell = (x / 8, y / 8);
                            if (!nearby.TryGetValue(cell, out var previous) || score > previous.Score)
                                nearby[cell] = new(x, y, span, tall, score);
                        }
            if (nearby.Count == 0) return null;
            var ordered = nearby.Values.OrderByDescending(hit => hit.Score).ToArray();
            var best = Refine(ordered[0]);
            var alternatives = ordered.Where(hit => Math.Abs(hit.X - best.X) > best.Width * .65 ||
                Math.Abs(hit.Y - best.Y) > best.Height * .7).Take(8).Select(Refine).ToArray();
            return best.Score >= .80 && alternatives.All(other => best.Score - other.Score >= .055) ? best : null;

            Match Refine(Match seed)
            {
                var match = seed;
                for (int w = seed.Width - step; w <= seed.Width + step; w++)
                    for (int h = seed.Height - step; h <= seed.Height + step; h++)
                        for (int y = seed.Y - step; y <= seed.Y + step; y++)
                            for (int x = seed.X - step; x <= seed.X + step; x++)
                            {
                                double score = Score(x, y, w, h);
                                if (score > match.Score) match = new(x, y, w, h, score);
                            }
                return match;
            }

            double Score(int x, int y, int spanX, int spanY)
            {
                float sum = 0, squared = 0, product = 0, reds = 0, blues = 0;
                for (int row = -2; row <= 2; row++)
                    for (int column = -2; column <= 2; column++)
                    {
                        var actual = image[(y + row * spanY / 4) * width + x + column * spanX / 4];
                        var wanted = expected[(row + 2) * 5 + column + 2];
                        sum += actual.Light;
                        squared += actual.Light * actual.Light;
                        product += actual.Light * (wanted.Light - mean);
                        reds += actual.Red;
                        blues += actual.Blue;
                    }
                float deviation = squared - sum * sum / Samples;
                if (deviation < .03f) return 0;
                return product / Math.Sqrt(deviation * variance) -
                    .8 * (Math.Abs(reds / Samples - red) + Math.Abs(blues / Samples - blue));
            }
        }
    }

    private static BitmapSource Resize(BitmapSource source, double scale) => scale == 1 ? source :
        new TransformedBitmap(source, new ScaleTransform(scale, scale));

    private static Pixel[] Read(BitmapSource source, out int width, out int height)
    {
        var pixels = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        width = pixels.PixelWidth;
        height = pixels.PixelHeight;
        var bytes = new byte[width * height * 4];
        pixels.CopyPixels(bytes, width * 4, 0);
        var result = new Pixel[width * height];
        for (int i = 0; i < result.Length; i++)
        {
            float b = bytes[i * 4] / 255f, g = bytes[i * 4 + 1] / 255f, r = bytes[i * 4 + 2] / 255f;
            result[i] = new(.25f * r + .60f * g + .15f * b, r - g, b - g);
        }
        return result;
    }
}
