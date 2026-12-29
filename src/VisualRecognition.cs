using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vigie;

internal enum VisualField { Or, Vie, Armure, Niveau, Montee, Cote, Familles }
internal sealed record VisualZone(double X, double Y, double Width, double Height, double? Aspect = null)
{
    internal bool IsValid => X >= 0 && Y >= 0 && Width >= .005 && Height >= .005 && X + Width <= 1.00001 && Y + Height <= 1.00001;
    public Int32Rect Crop(int width, int height)
    {
        if (!IsValid || width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
        int left = Math.Clamp((int)(X * width), 0, width - 1), top = Math.Clamp((int)(Y * height), 0, height - 1);
        return new(left, top, Math.Clamp((int)Math.Ceiling((X + Width) * width) - left, 1, width - left),
            Math.Clamp((int)Math.Ceiling((Y + Height) * height) - top, 1, height - top));
    }
}
internal sealed record VisualReading(VisualField Field, int? Number, string[] Tribes, int Confidence, string Status)
{
    public bool Accepted => Confidence >= 75 && (Number is not null || Tribes.Length > 0) && Status == "Lecture cohérente";
}

internal static partial class VisualRecognition
{
    internal const int MaximumPixels = 16_000_000;
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "vision");
    private static readonly string Models = Path.Combine(Folder, "tessdata");
    // Maintient la bibliothèque chargée pendant la durée du processus.
    private static readonly Lazy<nint> EngineLibrary = new(() =>
    {
        if (!Environment.Is64BitProcess || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("La lecture visuelle est fournie pour Windows x64.");
        var handle = LoadLibraryEx(Path.Combine(Folder, "x64", "tesseract50.dll"), 0, 0x900);
        return handle != 0 ? handle : throw new DllNotFoundException("Bibliothèques OCR indisponibles. Vérifiez le dossier vision et le runtime Visual C++ x64.");
    });

    static VisualRecognition() => NativeLibrary.SetDllImportResolver(typeof(VisualRecognition).Assembly,
        (library, _, _) => library == "difew-tesseract" ? EngineLibrary.Value : 0);

    [GeneratedRegex(@"\A[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();
    [GeneratedRegex(@"\A[0-9]{1,3}(?:[ \u00a0\u202f,.][0-9]{3})+\z", RegexOptions.CultureInvariant)]
    private static partial Regex GroupedDigits();

    internal static VisualReading Read(BitmapSource source, VisualField field, VisualZone zone)
    {
        if ((long)source.PixelWidth * source.PixelHeight > MaximumPixels) throw new InvalidDataException("Image trop grande pour la lecture visuelle.");
        if (zone.Aspect is > 0 and var ratio && Math.Abs(source.PixelWidth / (double)source.PixelHeight / ratio - 1) > .025)
            return new(field, null, [], 0, "Format d’image différent du cadrage");
        var rect = zone.Crop(source.PixelWidth, source.PixelHeight);
        if (rect.Width < 8 || rect.Height < 8) return new(field, null, [], 0, "Zone trop petite");
        var crop = new CroppedBitmap(source, rect);
        double scale = Math.Min(3, Math.Min(1400d / rect.Width, 700d / rect.Height));
        var resized = new TransformedBitmap(crop, new ScaleTransform(scale, scale));
        var gray = new FormatConvertedBitmap(resized, PixelFormats.Gray8, null, 0);
        int width = gray.PixelWidth, height = gray.PixelHeight;
        var pixels = new byte[width * height];
        gray.CopyPixels(pixels, width, 0);
        int outer = pixels.Take(width).Concat(pixels.Skip((height - 1) * width)).Sum(x => (int)x);
        bool invert = outer / (2d * width) < 120;
        int left = width, top = height, right = -1, bottom = -1;
        for (int line = 0; line < height; line++)
            for (int column = 0; column < width; column++)
            {
                int index = line * width + column;
                if (invert) pixels[index] = (byte)(255 - pixels[index]);
                if (pixels[index] >= 128) continue;
                left = Math.Min(left, column);
                right = Math.Max(right, column);
                top = Math.Min(top, line);
                bottom = Math.Max(bottom, line);
            }
        if (right < left || bottom - top < 6) return new(field, null, [], 0, "Lecture ambiguë");
        const int border = 12;
        int stride = right - left + 1 + 2 * border, croppedHeight = bottom - top + 1;
        var normalized = new byte[stride * (croppedHeight + 2 * border)];
        Array.Fill(normalized, (byte)255);
        for (int line = 0; line < croppedHeight; line++)
            Array.Copy(pixels, (top + line) * width + left, normalized, (line + border) * stride + border, right - left + 1);
        var highContrast = normalized.Select(pixel => pixel >= 160 ? (byte)255 : (byte)0).ToArray();
        using var engine = new Engine(field);
        var first = engine.Recognize(normalized, stride, croppedHeight + 2 * border);
        var second = engine.Recognize(highContrast, stride, croppedHeight + 2 * border);
        var a = Parse(field, first.Text);
        var b = Parse(field, second.Text);
        int confidence = Math.Min(first.Confidence, second.Confidence);
        if (a.Number == b.Number && a.Tribes.SequenceEqual(b.Tribes) && (a.Number is not null || a.Tribes.Length > 0) && confidence >= 75)
            return new(field, a.Number, a.Tribes, confidence, "Lecture cohérente");
        return new(field, null, [], confidence, "Lecture ambiguë");
    }

    private static (int? Number, string[] Tribes) Parse(VisualField field, string text)
    {
        if (field == VisualField.Familles)
        {
            string key = Catalog.SearchKey(text);
            var tribes = Catalog.TribeNames.Values.Where(type => type != "Tous")
                .Where(type => Regex.IsMatch(key, @"(?<!\p{L})" + Regex.Escape(Catalog.SearchKey(type).TrimEnd('S')) + @"S?(?!\p{L})"))
                .Distinct().Order(StringComparer.Ordinal).ToArray();
            return (null, tribes.Length == 5 ? tribes : []);
        }
        var clean = text.Trim();
        if (!Digits().IsMatch(clean))
        {
            if (field != VisualField.Cote || !GroupedDigits().IsMatch(clean)) return (null, []);
            clean = string.Concat(clean.Where(char.IsAsciiDigit));
        }
        if (!int.TryParse(clean, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return (null, []);
        bool valid = field switch
        {
            VisualField.Or => number is >= 0 and <= 100,
            VisualField.Vie => number is >= 1 and <= 100,
            VisualField.Armure => number is >= 0 and <= 100,
            VisualField.Niveau => number is >= 1 and <= 7,
            VisualField.Montee => number is >= 0 and <= 20,
            VisualField.Cote => number is >= 0 and <= 40_000,
            _ => false
        };
        return (valid ? number : null, []);
    }

    private sealed class Engine : IDisposable
    {
        private nint api;
        public Engine(VisualField field) : this(field == VisualField.Familles ? "fra" : "eng",
            field == VisualField.Familles ? 6 : field == VisualField.Cote ? 7 : 8,
            field == VisualField.Familles ? null : "0123456789 .,")
        { }

        public Engine(string language, int segmentation, string? whitelist)
        {
            api = TessBaseAPICreate();
            if (api == 0) throw new InvalidOperationException("Impossible de démarrer la lecture visuelle.");
            try
            {
                if (TessBaseAPIInit3(api, Models, language) != 0)
                    throw new InvalidOperationException("Modèles de lecture visuelle manquants.");
                TessBaseAPISetPageSegMode(api, segmentation);
                if (whitelist is not null) TessBaseAPISetVariable(api, "tessedit_char_whitelist", whitelist);
            }
            catch { Dispose(); throw; }
        }

        public (string Text, int Confidence) Recognize(byte[] frame, int width, int height)
        {
            var pin = GCHandle.Alloc(frame, GCHandleType.Pinned);
            try
            {
                TessBaseAPISetImage(api, pin.AddrOfPinnedObject(), width, height, 1, width);
                TessBaseAPISetSourceResolution(api, 200);
                var result = TessBaseAPIGetUTF8Text(api);
                if (result == 0) return ("", 0);
                try { return (Marshal.PtrToStringUTF8(result) ?? "", TessBaseAPIMeanTextConf(api)); }
                finally { TessDeleteText(result); }
            }
            finally { pin.Free(); }
        }

        public void Dispose()
        {
            if (api == 0) return;
            TessBaseAPIDelete(api);
            api = 0;
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode)]
    private static extern nint LoadLibraryEx(string path, nint file, uint flags);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern nint TessBaseAPICreate();
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern void TessBaseAPIDelete(nint api);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern int TessBaseAPIInit3(nint api,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path, [MarshalAs(UnmanagedType.LPUTF8Str)] string language);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern void TessBaseAPISetPageSegMode(nint api, int mode);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern int TessBaseAPISetVariable(nint api, string name, string value);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern void TessBaseAPISetImage(nint api, nint data, int width, int height, int channels, int stride);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern void TessBaseAPISetSourceResolution(nint api, int dpi);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern nint TessBaseAPIGetUTF8Text(nint api);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern int TessBaseAPIMeanTextConf(nint api);
    [DllImport("difew-tesseract", CallingConvention = CallingConvention.Cdecl)] private static extern void TessDeleteText(nint text);
}
