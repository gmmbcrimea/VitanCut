using System.Text.Json;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Services;

/// <summary>Holds exclusive write access to one reserve database for the current session.</summary>
internal sealed class ReserveDatabaseStore : IDisposable
{
    private readonly string snapshotPath;
    private readonly FileStream lease;
    private bool disposed;

    private ReserveDatabaseStore(string snapshotPath, FileStream lease)
    {
        this.snapshotPath = snapshotPath;
        this.lease = lease;
    }

    internal static ReserveDatabaseStore? TryOpen(string directory)
    {
        var path = Path.Combine(Path.GetFullPath(directory), "vitancut-reserve.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        FileStream handle;
        try { handle = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read); }
        catch (IOException error) when ((error.HResult & 0xFFFF) is 32 or 33) { return null; }
        try
        {
            handle.SetLength(0);
            JsonSerializer.Serialize(handle, new { Status = "busy", StartedAt = DateTimeOffset.UtcNow, Session = Guid.NewGuid() });
            handle.Flush(flushToDisk: true);
            return new ReserveDatabaseStore(path, handle);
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
        AtomicJsonFile.Write(snapshotPath, JsonSerializer.Serialize(
            new ReserveDatabaseSnapshot(1, DateTimeOffset.UtcNow, "saved", database)));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { lease.SetLength(0); }
        finally { lease.Dispose(); }
    }
}

internal sealed record ReserveDatabaseSnapshot(int SchemaVersion, DateTimeOffset SavedAt, string Status, Database Database);
