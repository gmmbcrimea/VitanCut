using System.Text.Json;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Services;

// OS locks protect this computer only. Synced folders exchange short-lived presence files.
internal sealed class ReserveDatabaseStore : IDisposable
{
    private readonly string snapshotPath;
    private readonly string marker;
    private readonly FileStream localLock;
    private readonly object gate = new();
    private readonly Timer heartbeat;
    private bool disposed;

    private ReserveDatabaseStore(string path, FileStream handle, string markerPath)
    {
        snapshotPath = path;
        localLock = handle;
        marker = markerPath;
        Renew();
        heartbeat = new Timer(_ =>
        {
            lock (gate)
            {
                if (disposed) return;
                try { Renew(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A missing or expired lease blocks writes until renewed.
                }
            }
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    private void Renew() => AtomicJsonFile.Write(marker, JsonSerializer.Serialize(new
    {
        Status = "busy", ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5)
    }));

    private static void ConsolidateLocks(string directory, string own)
    {
        var groups = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(directory, "vitancut-reserve*"))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
            if (!name.StartsWith("vitancut-reserve-session-", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) continue;
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\s*\(\d+\)(?=\.|$)")) continue;
            var canonical = Path.Combine(directory,
                System.Text.RegularExpressions.Regex.Replace(name, @"\s*\(\d+\)(?=\.|$)", ""));
            if (string.Equals(canonical, own, StringComparison.OrdinalIgnoreCase)) continue;
            var expires = LockExpiry(file);
            if (expires > DateTimeOffset.UtcNow && expires > groups.GetValueOrDefault(canonical))
                groups[canonical] = expires;
        }
        foreach (var (canonical, expires) in groups)
        {
            try
            {
                if (expires <= LockExpiry(canonical)) continue;
                AtomicJsonFile.Write(canonical, JsonSerializer.Serialize(new { Status = "busy", ExpiresAt = expires }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The original copies still block writes if the synced file cannot be updated.
            }
        }
    }

    private static DateTimeOffset LockExpiry(string file)
    {
        try
        {
            var json = File.ReadAllText(file);
            if (json.Length == 0) return default;
            try
            {
                using var data = JsonDocument.Parse(json);
                if (data.RootElement.ValueKind == JsonValueKind.Object &&
                    data.RootElement.TryGetProperty("ExpiresAt", out var value) &&
                    value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var expires))
                    return expires;
            }
            catch (JsonException) { }
            return File.GetLastWriteTimeUtc(file).AddMinutes(5);
        }
        catch (FileNotFoundException) { return default; }
    }

    private static bool Busy(string directory, string own)
    {
        ConsolidateLocks(directory, own);
        foreach (var file in Directory.EnumerateFiles(directory, "vitancut-reserve*"))
        {
            if (string.Equals(file, own, StringComparison.OrdinalIgnoreCase)) continue;
            var name = Path.GetFileName(file);
            if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.StartsWith("vitancut-reserve-session-", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var data = JsonDocument.Parse(File.ReadAllText(file));
                    if (data.RootElement.GetProperty("ExpiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow) return true;
                }
                catch (FileNotFoundException) { }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
                {
                    if (File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddMinutes(-5)) return true;
                }
            }
            else if (name.Contains(".lock", StringComparison.OrdinalIgnoreCase))
            {
                if (LockExpiry(file) > DateTimeOffset.UtcNow) return true;
            }
        }
        return false;
    }

    internal bool IsAvailable()
    {
        lock (gate)
        {
            return !disposed && File.GetLastWriteTimeUtc(marker) > DateTime.UtcNow.AddMinutes(-5)
                && !Busy(Path.GetDirectoryName(snapshotPath)!, marker);
        }
    }

    internal static ReserveDatabaseStore? TryOpen(string directory)
    {
        directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "vitancut-reserve.json");
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
        var guard = Path.Combine(Path.GetTempPath(), "vitancut-" + key + ".guard");
        FileStream handle;
        try { handle = new FileStream(guard, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) when ((error.HResult & 0xFFFF) is 32 or 33) { return null; }
        try
        {
            // Keep a random per-PC folder ID locally so restart can reclaim its own stale marker.
            Span<byte> id = stackalloc byte[16];
            if (handle.Length == id.Length) handle.ReadExactly(id);
            else
            {
                Guid.NewGuid().TryWriteBytes(id);
                handle.SetLength(0);
                handle.Write(id);
                handle.Flush(true);
            }
            var marker = Path.Combine(directory, $"vitancut-reserve-session-{new Guid(id):N}.json");
            if (Busy(directory, marker))
            {
                handle.Dispose();
                return null;
            }
            return new ReserveDatabaseStore(path, handle, marker);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal ReserveDatabaseSnapshot? Read()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!File.Exists(snapshotPath)) return null;
        using var stream = File.OpenRead(snapshotPath);
        var snapshot = JsonSerializer.Deserialize<ReserveDatabaseSnapshot>(stream);
        if (snapshot is not { SchemaVersion: 1, Database: not null } || snapshot.SavedAt == default)
            throw new InvalidDataException("Invalid reserve database snapshot.");
        return snapshot;
    }

    internal void Write(Database database)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var json = JsonSerializer.Serialize(new ReserveDatabaseSnapshot(1, DateTimeOffset.UtcNow, "saved", database));
        if (!IsAvailable()) throw new IOException("Резервная база занята или истекло время блокировки. Запись отменена.");
        AtomicJsonFile.Write(snapshotPath, json);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            heartbeat.Dispose();
            try { File.Delete(marker); }
            finally { localLock.Dispose(); }
        }
    }
}

internal sealed record ReserveDatabaseSnapshot(int SchemaVersion, DateTimeOffset SavedAt, string Status, Database Database);
