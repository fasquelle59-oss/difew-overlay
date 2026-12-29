using System.IO;

namespace Vigie;

internal sealed class RatingResultCapture
{
    private string? activeMatch;
    private RatingReading? previous;
    private long expires;
    internal string? PendingMatch { get; private set; }

    internal void Update(LiveState state, long now)
    {
        if (state is { Active: true, Round: > 0, MatchId: { } active })
        {
            activeMatch = active;
            Complete();
        }
        else if (state is { Active: false, Place: > 0, MatchId: { } finished } && activeMatch == finished)
        {
            activeMatch = null;
            PendingMatch = finished;
            expires = now + 45_000;
        }
        else if (now >= expires)
            Complete();
    }

    internal RatingReading? Confirm(string match, long now, RatingReading? value)
    {
        if (PendingMatch != match || now >= expires) return null;
        bool confirmed = value is not null && value == previous;
        previous = value;
        return confirmed ? value : null;
    }

    internal void Complete()
    {
        PendingMatch = null;
        previous = null;
    }

    internal void Reset()
    {
        activeMatch = null;
        Complete();
    }
}

public partial class MainWindow
{
    private readonly RatingResultCapture ratingResult = new();
    private string? ratingLogPath;
    private string? historyReplaySource;

    private async Task<bool> ReadLiveRating(string? path, bool ready, LiveState state)
    {
        if (demo) { ratingResult.Reset(); return false; }
        if (!string.Equals(path, ratingLogPath, StringComparison.OrdinalIgnoreCase))
        {
            ratingLogPath = path;
            ratingResult.Reset();
        }
        if (!ready) return false;
        ratingResult.Update(state, Environment.TickCount64);
        if (ratingResult.PendingMatch is not { } match) return false;
        var target = games.FindIndex(game => game.Source == match);
        if (target < 0) return false;
        if (games[target].Mmr is not null) { ratingResult.Complete(); return false; }
        try
        {
            var read = await Task.Run(() => VisualCapture.GameResultWindow() is { } frame
                ? VisualRecognition.ReadResultRating(frame)
                : null);
            if (closed || demo || path != prefs.Logs) return false;
            var confirmed = ratingResult.Confirm(match, Environment.TickCount64, read);
            if (confirmed is null) return false;
            // A manual edit or a history import may have run while OCR was in progress.
            target = games.FindIndex(game => game.Source == match);
            bool saved = target >= 0 && games[target].Mmr is null;
            if (saved) SaveHistoryPoints(target, confirmed.Change);
            ratingResult.Complete();
            return saved;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or
            BadImageFormatException or PlatformNotSupportedException or IOException or UnauthorizedAccessException)
        {
            ratingResult.Complete();
            return false;
        }
    }
}
