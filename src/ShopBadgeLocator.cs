using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vigie;

internal static class ShopBadgeLocator
{
    internal static HudBounds[] Locate(BitmapSource frame, int offers)
    {
        if (offers is < 1 or > 8) return [];
        double scale = 420d / frame.PixelHeight;
        var image = new FormatConvertedBitmap(new TransformedBitmap(frame, new ScaleTransform(scale, scale)),
            PixelFormats.Bgra32, null, 0);
        int width = image.PixelWidth, height = image.PixelHeight, stride = width + 1;
        if (width < 180) return [];
        var bytes = new byte[width * height * 4];
        image.CopyPixels(bytes, width * 4, 0);
        var violet = new int[stride * (height + 1)];
        var gold = new int[violet.Length];
        for (int y = 0; y < height; y++)
        {
            int violets = 0, stars = 0;
            for (int x = 0; x < width; x++)
            {
                int pixel = 4 * (y * width + x);
                int b = bytes[pixel], g = bytes[pixel + 1], r = bytes[pixel + 2];
                if (r >= 80 && r - g >= 40 && b - g >= 22 && r >= b - 8) violets++;
                if (r >= 145 && g >= 95 && r - g >= 12 && g - b >= 35) stars++;
                int cell = (y + 1) * stride + x + 1;
                violet[cell] = violet[cell - stride] + violets;
                gold[cell] = gold[cell - stride] + stars;
            }
        }

        int middle = width / 2;
        int left = Math.Max(16, middle - 235), right = Math.Min(width - 17, middle + 235);
        (int X, int Y, int Score)[] best = [];
        int bestScore = 0;
        for (int y = 112; y <= 139; y++)
        {
            var peaks = new List<(int X, int Y, int Score)>();
            for (int x = left; x <= right; x++)
            {
                // Certaines étoiles n'ont que quelques pixels dorés au bord du badge.
                int purple = Sum(violet, x, y, 5, 6), yellow = Sum(gold, x, y, 6, 6);
                if (purple < 40 || yellow < 6 || Sum(violet, x, y - 11, 5, 3) > 25) continue;
                int score = purple + Math.Min(yellow, 24) * 2;
                if (peaks.Count == 0 || x - peaks[^1].X >= 17) peaks.Add((x, y, score));
                else if (score > peaks[^1].Score) peaks[^1] = (x, y, score);
            }
            if (peaks.Count != offers || Math.Abs((peaks[0].X + peaks[^1].X) / 2 - middle) > 18) continue;
            var gaps = peaks.Zip(peaks.Skip(1), (a, b) => b.X - a.X).ToArray();
            if (gaps.Any(gap => gap is < 42 or > 67) || gaps.Length > 1 && gaps.Max() - gaps.Min() > 5) continue;
            int total = peaks.Sum(peak => peak.Score);
            if (total <= bestScore) continue;
            bestScore = total;
            best = peaks.ToArray();
        }

        return best.Select(badge =>
        {
            int x = (int)Math.Round(badge.X / scale), y = (int)Math.Round((badge.Y + 29) / scale);
            int w = (int)Math.Round(52 / scale), h = (int)Math.Round(65 / scale);
            return new HudBounds(x - w / 2, y - h / 2, w, h);
        }).ToArray();

        int Sum(int[] values, int x, int y, int horizontal, int vertical)
        {
            int a = (y - vertical) * stride + x - horizontal;
            int b = a + 2 * horizontal + 1, offset = (2 * vertical + 1) * stride;
            return values[b + offset] - values[a + offset] - values[b] + values[a];
        }
    }
}
