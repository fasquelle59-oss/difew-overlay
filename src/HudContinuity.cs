namespace Vigie;

internal sealed class HudContinuity
{
    private const int SurfaceGraceMs = 540;
    private const int LogGraceMs = 3500;
    private nint surface;
    private long surfaceAt;
    private string? logPath;
    private long logAt;
    private LiveState snapshot = new();

    public nint Target(nint foreground, nint game, bool editing, long now, bool dragging = false) =>
        editing || foreground == 0 && (dragging || RecentSurface(game, now)) ? game : foreground;

    public bool RecentSurface(nint handle, long now) =>
        handle != 0 && surface == handle && now - surfaceAt <= SurfaceGraceMs;

    public void ObserveSurface(nint handle, long now)
    {
        surface = handle;
        surfaceAt = now;
    }

    public void ClearSurface() => surface = 0;

    public LiveState AcceptLog(string? path, bool ready, LiveState read, long now)
    {
        if (!string.Equals(path, logPath, StringComparison.OrdinalIgnoreCase))
        {
            logPath = path;
            snapshot = new();
        }
        if (ready)
        {
            snapshot = read;
            logAt = now;
        }
        else if (now - logAt > LogGraceMs || read.MatchId is { } match && match != snapshot.MatchId)
            snapshot = new();
        return snapshot;
    }
}
