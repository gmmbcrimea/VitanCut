namespace VitanCut.WinUI.Services;

internal sealed class RecentActivityLog
{
    private readonly string folder;
    private readonly Queue<(long Tick, string Line)> entries = new();
    private readonly Timer timer;
    private int writing;

    internal RecentActivityLog(string folder)
    {
        this.folder = folder;
        timer = new Timer(_ => Checkpoint(), null, 1000, 1000);
    }

    internal void Record(string message)
    {
        var now = Environment.TickCount64;
        lock (entries)
        {
            Trim(now);
            if (entries.Count >= 8192) entries.Dequeue();
            entries.Enqueue((now, $"{DateTimeOffset.Now:O} {message}"));
        }
    }

    private void Trim(long now)
    {
        while (entries.TryPeek(out var entry) && now - entry.Tick >= 30_000) entries.Dequeue();
    }

    private string[] Snapshot()
    {
        lock (entries)
        {
            Trim(Environment.TickCount64);
            return entries.Select(entry => entry.Line).ToArray();
        }
    }

    private void Checkpoint()
    {
        if (Interlocked.Exchange(ref writing, 1) != 0) return;
        try { Write($"activity-{Environment.ProcessId}.log", Snapshot()); }
        finally { Volatile.Write(ref writing, 0); }
    }

    internal void SaveFailure(Exception error) =>
        Write($"failure-{Environment.ProcessId}.log", Snapshot().Append($"{DateTimeOffset.Now:O} {error}"));

    private void Write(string name, IEnumerable<string> lines)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name);
            File.WriteAllLines(path + ".tmp", lines);
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
