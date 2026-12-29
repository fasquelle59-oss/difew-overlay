using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Vigie;

internal sealed class HudWheel(Func<Win.Point, int, bool> resizeTarget) : IDisposable
{
    private const int LowLevelMouse = 14;
    private const int MouseWheel = 0x020A;
    [StructLayout(LayoutKind.Sequential)]
    private struct WheelData
    {
        public Win.Point Position;
        public uint MouseData;
    }
    private Win.MouseHook? callback;
    private nint hook;

    internal bool Start()
    {
        if (callback is not null) return hook != 0;
        callback = HandleMouse;
        hook = Win.SetWindowsHookExW(LowLevelMouse, callback, Win.GetModuleHandleW(null), 0);
        return hook != 0;
    }

    internal void Stop()
    {
        if (hook != 0 && !Win.UnhookWindowsHookEx(hook)) return;
        hook = 0;
        callback = null;
    }

    public void Dispose() => Stop();

    private nint HandleMouse(int code, nint message, nint data)
    {
        if (code == 0 && message == MouseWheel && Win.ControlDown())
        {
            var wheel = Marshal.PtrToStructure<WheelData>(data);
            int delta = unchecked((short)(wheel.MouseData >> 16));
            if (delta != 0 && resizeTarget(wheel.Position, delta)) return 1;
        }
        return Win.CallNextHookEx(hook, code, message, data);
    }
}

public partial class MainWindow
{
    private HudWheel? hudWheel;
    private readonly Dictionary<HudModule, int> wheelDeltas = [];
    private readonly DispatcherTimer wheelSave = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private bool wheelSettingsChanged;

    private bool QueueHudResize(Win.Point point, int delta)
    {
        if (closed || visualCapturing) return false;
        nint foreground = Win.RootWindow(Win.GetForegroundWindow());
        if (foreground == 0) return false;
        bool game = prefs.Hud && gameHandle != 0 && trackedForeground == gameHandle &&
            (foreground == gameHandle || foreground == compositionHud?.Handle || hudWindows.Values.Any(w => foreground == w.Handle));
        if (!game && !(previewHud && foreground == hwnd)) return false;

        HudModule? target = HudWheelTarget(point);
        if (target is not HudModule module) return false;
        if (wheelDeltas.Count == 0) Dispatcher.BeginInvoke(DispatcherPriority.Input, ApplyHudWheel);
        wheelDeltas[module] = wheelDeltas.GetValueOrDefault(module) + delta;
        return true;
    }

    private HudModule? HudWheelTarget(Win.Point point)
    {
        const uint nextWindow = 2;
        bool IsOver(HudWindow? window) => window is { IsVisible: true, IsDragging: false, Bounds: { } bounds } &&
            bounds.Contains(point);
        bool overRival = IsOver(rivalTip);
        bool overCompositions = IsOver(compositionHud);
        if (!overRival && !overCompositions && !hudWindows.Values.Any(IsOver)) return null;

        nint window = Win.GetTopWindow(0);
        for (int index = 0; index < 256 && window != 0; index++, window = Win.GetWindow(window, nextWindow))
        {
            if (overRival && window == rivalTip?.Handle) return HudModule.Scout;
            if (overCompositions && window == compositionHud?.Handle) return HudModule.Compositions;
            foreach (var (module, panel) in hudWindows)
                if (window == panel.Handle && IsOver(panel)) return module;
        }
        return null;
    }

    private void ApplyHudWheel()
    {
        bool changed = false;
        foreach (var (module, delta) in wheelDeltas)
            changed |= HudLayout.ResizeByWheel(prefs, module, delta);
        wheelDeltas.Clear();
        if (!changed) return;
        wheelSettingsChanged = true;
        if (closed) return;
        wheelSave.Stop();
        wheelSave.Start();
        if (page == 7) redrawHudEditor?.Invoke();
        UpdateHud();
    }

    private void SaveHudWheel()
    {
        wheelSave.Stop();
        if (!wheelSettingsChanged) return;
        wheelSettingsChanged = false;
        Persist(() => storage.Write("reglages.json", prefs));
    }
}

internal static partial class Win
{
    internal delegate nint MouseHook(int code, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern nint GetModuleHandleW(string? module);
    [DllImport("user32.dll")]
    internal static extern nint SetWindowsHookExW(int id, MouseHook callback, nint module, uint thread);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    internal static extern nint GetTopWindow(nint window);
    [DllImport("user32.dll")]
    internal static extern nint GetWindow(nint window, uint command);
}
