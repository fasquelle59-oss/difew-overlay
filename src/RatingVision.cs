using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vigie;

internal sealed record RatingReading(int Total, int Change);

internal static partial class VisualRecognition
{
    [GeneratedRegex(@"\A(?<sign>[+\-−])\s*(?<points>[0-9]{1,5})\z", RegexOptions.CultureInvariant)]
    private static partial Regex RatingDelta();

    internal static RatingReading? ReadResultRating(BitmapSource frame, Action<string>? trace = null)
    {
        if (frame.PixelWidth < 480 || frame.PixelHeight < 320 || (long)frame.PixelWidth * frame.PixelHeight > MaximumPixels)
            return null;

        int height = frame.PixelHeight, center = frame.PixelWidth / 2;
        using var labels = new Engine("fra+eng", 7, null);
        using var totals = new Engine("eng", 7, "0123456789 .,");
        using var numbers = new Engine("eng", 7, "0123456789+−- .,");
        foreach (double shift in new[] { 0d, -.075, .075 })
        {
            var label = ReadMask(labels, -.15, .16, .645 + shift, .699 + shift,
                (r, g, b) => r >= 148 && r - g >= 30 && b - g >= 23);
            string key = Catalog.SearchKey(label.Text.Trim().TrimEnd('.', ':').TrimEnd());
            trace?.Invoke($"{shift:F3} étiquette {label.Text.Trim()} · {label.Confidence}");
            if (label.Confidence < 65 || key is not ("RATING" or "COTE" or "CLASSEMENT" or "SCORE")) continue;
            var rating = ReadMask(totals, -.17, .087, .696 + shift, .763 + shift,
                (r, g, b) => r >= 164 && g >= 164 && b >= 153 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 55);
            int? total = Parse(VisualField.Cote, rating.Text).Number;
            if (rating.Confidence < 73)
            {
                var alternate = ReadMask(totals, -.17, .087, .696 + shift, .763 + shift,
                    (r, g, b) => r >= 193 && g >= 185 && b >= 172 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 55);
                if (Math.Min(rating.Confidence, alternate.Confidence) < 10 || total != Parse(VisualField.Cote, alternate.Text).Number)
                    total = null;
            }
            if (total is not int score) continue;
            trace?.Invoke($"cote {rating.Text.Trim()} · {rating.Confidence}");
            var delta = ReadMask(numbers, .03, .186, .686 + shift, .755 + shift,
                (r, g, b) => r >= 145 && r - b >= 47 && r - g >= 20, signedNumber: true, incline: true);
            var straight = ReadMask(numbers, .03, .186, .686 + shift, .755 + shift,
                (r, g, b) => r >= 145 && r - b >= 47 && r - g >= 20, signedNumber: true);
            var bright = ReadMask(numbers, .03, .184, .686 + shift, .755 + shift,
                (r, g, b) => r >= 176 && r - b >= 62 && r - g >= 24, signedNumber: true, incline: true);
            var changes = new[] { delta, straight, bright }.Select(candidate => ParseDelta(candidate, score))
                .OfType<int>().Distinct().ToArray();
            if (changes.Length == 1) return new(score, changes[0]);
        }
        return null;

        int? ParseDelta((string Text, int Confidence) reading, int score)
        {
            trace?.Invoke($"variation {reading.Text.Trim()} · {reading.Confidence}");
            var signed = RatingDelta().Match(reading.Text.Trim());
            if (reading.Confidence < 70 || !signed.Success) return null;
            int change = int.Parse(signed.Groups["points"].Value, CultureInfo.InvariantCulture);
            if (signed.Groups["sign"].Value != "+") change = -change;
            return change is >= -10000 and <= 10000 && score - change >= 0 ? change : null;
        }

        (string Text, int Confidence) ReadMask(Engine engine, double left, double right, double top, double bottom,
            Func<int, int, int, bool> foreground, bool signedNumber = false, bool incline = false)
        {
            int x = Math.Max(0, center + (int)(left * height));
            int end = Math.Min(frame.PixelWidth, center + (int)(right * height));
            int y = (int)(top * height), h = (int)(bottom * height) - y;
            var crop = new CroppedBitmap(frame, new Int32Rect(x, y, end - x, h));
            var rgb = new FormatConvertedBitmap(crop, PixelFormats.Bgra32, null, 0);
            int w = rgb.PixelWidth;
            var pixels = new byte[w * h * 4];
            rgb.CopyPixels(pixels, w * 4, 0);
            var ink = new byte[w * h];
            for (int index = 0; index < ink.Length; index++)
                ink[index] = foreground(pixels[index * 4 + 2], pixels[index * 4 + 1], pixels[index * 4]) ? (byte)1 : (byte)0;
            if (signedNumber) ClearEdgeMarks(ink, w, h);
            int x1 = w, y1 = h, x2 = -1, y2 = -1;
            for (int index = 0; index < ink.Length; index++)
            {
                if (ink[index] != 1) continue;
                int col = index % w, row = index / w;
                if (incline) row += col / 6;
                x1 = Math.Min(x1, col); y1 = Math.Min(y1, row);
                x2 = Math.Max(x2, col); y2 = Math.Max(y2, row);
            }
            if (x2 - x1 < 3 || y2 - y1 < 4) return ("", 0);
            int zoom = Math.Clamp(58 / (y2 - y1 + 1), 1, 4);
            const int pad = 12;
            int stride = (x2 - x1 + 1) * zoom + 2 * pad, scanHeight = (y2 - y1 + 1) * zoom + 2 * pad;
            var normalized = new byte[stride * scanHeight];
            Array.Fill(normalized, (byte)255);
            for (int row = pad; row < scanHeight - pad; row++)
                for (int col = pad; col < stride - pad; col++)
                {
                    int sourceX = x1 + (col - pad) / zoom, sourceY = y1 + (row - pad) / zoom;
                    if (incline) sourceY -= sourceX / 6;
                    if (sourceY >= 0 && sourceY < h && ink[sourceY * w + sourceX] == 1)
                        normalized[row * stride + col] = 0;
                }
            return engine.Recognize(normalized, stride, scanHeight);
        }
    }

    private static void ClearEdgeMarks(byte[] ink, int width, int height)
    {
        var queue = new Queue<int>();
        for (int x = 0; x < width; x++)
        {
            Visit(x);
            Visit((height - 1) * width + x);
        }
        for (int y = 0; y < height; y++)
        {
            Visit(y * width);
            Visit(y * width + width - 1);
        }
        while (queue.TryDequeue(out int index))
        {
            if (index % width > 0) Visit(index - 1);
            if (index % width < width - 1) Visit(index + 1);
            if (index >= width) Visit(index - width);
            if (index < ink.Length - width) Visit(index + width);
        }

        void Visit(int index)
        {
            if (ink[index] != 1) return;
            ink[index] = 0;
            queue.Enqueue(index);
        }
    }
}
