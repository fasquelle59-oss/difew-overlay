using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Vigie;

internal static class OverlayActivation
{
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint window, int command);

    [DllImport("user32.dll")]
    private static extern bool FlashWindow(nint window, bool invert);

    internal static bool Reopen()
    {
        using var current = Process.GetCurrentProcess();
        string[] names = ["DifewOverlay", "Difew Overlay", "Collecteur-IA", current.ProcessName];
        foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (process.Id == current.Id || process.SessionId != current.SessionId ||
                            process.MainWindowTitle != "Difew Overlay") continue;
                        var window = process.MainWindowHandle;
                        if (window == 0) continue;
                        if (Win.IsIconic(window)) ShowWindowAsync(window, 9); // SW_RESTORE
                        if (!Win.SetForegroundWindow(window)) FlashWindow(window, true);
                        return true;
                    }
                    catch (Exception error) when (error is InvalidOperationException or Win32Exception) { }
                }
            }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
        }
        return false;
    }
}
