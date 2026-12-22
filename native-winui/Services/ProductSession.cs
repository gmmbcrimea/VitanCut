using System.Diagnostics;
using System.Text.Json;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Services;

internal sealed record ProductSession(int ProcessId, long ProcessStarted, string? ProjectId,
    string Counterparty, string? OriginalId, Product Draft)
{
    private static readonly long Started = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
    private static string DirectoryPath => Path.Combine(Path.GetDirectoryName(App.State.DatabasePath)!, "product-sessions");

    internal static string NewPath() => Path.Combine(DirectoryPath, $"{Guid.NewGuid():N}.json");

    internal static void Write(string path, string? projectId, string counterparty, string? originalId, Product draft)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new ProductSession(
            Environment.ProcessId, Started, projectId, counterparty, originalId, draft)));
        File.Move(temporary, path, overwrite: true);
    }

    internal static IReadOnlyList<(string Path, ProductSession Session)> FindInterrupted()
    {
        var sessions = new List<(string, ProductSession)>();
        try
        {
            if (!Directory.Exists(DirectoryPath)) return sessions;
            foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json"))
            {
                try
                {
                    if (JsonSerializer.Deserialize<ProductSession>(File.ReadAllText(path)) is { Draft: not null } session
                        && !session.OwnerIsRunning())
                        sessions.Add((path, session));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    Debug.WriteLine(error);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.WriteLine(error); }
        return sessions;
    }

    private bool OwnerIsRunning()
    {
        try
        {
            using var process = Process.GetProcessById(ProcessId);
            return process.StartTime.ToUniversalTime().Ticks == ProcessStarted && !process.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }

    internal static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.WriteLine(error); }
    }
}
