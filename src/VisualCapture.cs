using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Vigie;

internal static class VisualCapture
{
    internal static BitmapSource? GameWindow()
    {
        nint window = Win.RootWindow(Win.GetForegroundWindow());
        if (window == 0) return null;
        Win.GetWindowThreadProcessId(window, out uint pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (!process.ProcessName.Equals("Hearthstone", StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
        return WindowClient(window);
    }

    internal static BitmapSource? WindowClient(nint window) => CaptureClient(window, background: false);

    internal static BitmapSource? GameResultWindow()
    {
        if (GameWindow() is { } foreground) return foreground;
        var candidates = Process.GetProcessesByName("Hearthstone");
        try
        {
            foreach (var process in candidates)
            {
                var window = process.MainWindowHandle;
                if (window != 0 && !Win.IsIconic(window) && WindowClientImage(window) is { } frame) return frame;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { foreach (var process in candidates) process.Dispose(); }
        return null;
    }

    internal static BitmapSource? WindowClientImage(nint window) => CaptureClient(window, background: true);

    private static BitmapSource? CaptureClient(nint window, bool background)
    {
        var topLeft = new Win.Point();
        bool IsForeground() => Win.RootWindow(Win.GetForegroundWindow()) == window;
        if (window == 0 || !background && !IsForeground() || !Win.GetClientRect(window, out var rect) ||
            !background && !Win.ClientToScreen(window, ref topLeft) || rect.Right < 100 || rect.Bottom < 100 ||
            (long)rect.Right * rect.Bottom > VisualRecognition.MaximumPixels) return null;
        nint screen = GetDC(0);
        if (screen == 0) return null;
        nint memory = CreateCompatibleDC(screen), bitmap = 0, selected = 0;
        try
        {
            if (memory == 0) return null;
            bitmap = CreateCompatibleBitmap(screen, rect.Right, rect.Bottom);
            if (bitmap == 0) return null;
            selected = SelectObject(memory, bitmap);
            if (selected == 0 || selected == -1) return null;
            bool captured = background
                ? PrintWindow(window, memory, 3) // PW_CLIENTONLY | PW_RENDERFULLCONTENT
                : IsForeground() && BitBlt(memory, 0, 0, rect.Right, rect.Bottom, screen, topLeft.X, topLeft.Y, 0x00CC0020) &&
                    IsForeground();
            if (!captured) return null;
            var frame = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            frame.Freeze();
            return frame;
        }
        finally
        {
            if (selected != 0 && selected != -1) SelectObject(memory, selected);
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint options);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint source);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint source, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint thing);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint dst, int x, int y, int width, int height, nint src, int sx, int sy, uint operation);
}
