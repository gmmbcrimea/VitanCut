using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

internal static class ReserveDatabaseChecks
{
    internal static void Run(Action<bool, string> check, string output)
    {
        var folder = Path.Combine(output, "reserve-database");
        using (var first = ReserveDatabaseStore.TryOpen(folder)!)
        {
            check(first.Read() is null, "A new reserve has no snapshot");
            using var competing = ReserveDatabaseStore.TryOpen(folder);
            check(competing is null, "A second reserve writer cannot take a live session's lock");
            first.Write(new Database { Projects = [new Project { Name = "Reserve test" }] });
        }
        using var reopened = ReserveDatabaseStore.TryOpen(folder)!;
        var snapshot = reopened.Read();
        check(snapshot is { Status: "saved" } && snapshot.SavedAt > DateTimeOffset.UtcNow.AddMinutes(-1) &&
            snapshot.Database.Projects.Single().Name == "Reserve test",
            "The released reserve can be reopened and contains a dated database snapshot");
        reopened.Dispose();
        var foreign = Path.Combine(folder, "vitancut-reserve-session-other (1).json");
        void SetExpiry(int minutes) => File.WriteAllText(foreign, System.Text.Json.JsonSerializer.Serialize(
            new { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(minutes) }));
        using (var active = ReserveDatabaseStore.TryOpen(folder)!)
        {
            SetExpiry(5);
            bool blocked = false;
            try { active.Write(new Database()); } catch (IOException) { blocked = true; }
            check(blocked && active.Read()!.Database.Projects.Single().Name == "Reserve test",
                "Late synced session copy blocks writes and preserves the snapshot");
        }
        check(File.Exists(foreign) && ReserveDatabaseStore.TryOpen(folder) == null,
            "A foreign session survives local close and prevents reopening");
        var merged = Path.Combine(folder, "vitancut-reserve-session-other.json");
        check(File.ReadAllText(merged) == File.ReadAllText(foreign).Replace("{", "{\"Status\":\"busy\","),
            "Active suffixed session is consolidated without shortening the lease");
        SetExpiry(-1);
        File.Delete(merged);
        using (var recovered = ReserveDatabaseStore.TryOpen(folder))
            check(recovered != null, "Expired foreign session no longer blocks opening");
        var legacy = Path.Combine(folder, "vitancut-reserve.json (1).lock");
        File.WriteAllText(legacy, "busy");
        check(ReserveDatabaseStore.TryOpen(folder) == null, "Recent legacy lock copy is detected");
        RunSyncAsync(check, output).GetAwaiter().GetResult();
    }

    private static async Task RunSyncAsync(Action<bool, string> check, string output)
    {
        var shared = Path.Combine(output, "reserve-shared");
        AppState Client(string id)
        {
            var state = new AppState();
            state.Load(Path.Combine(output, id, "database.json"));
            return state;
        }

        var a = Client("reserve-client-a");
        var b = Client("reserve-client-b");
        var local = Path.Combine(output, "reserve-client-a");
        using var sync = new ReserveDatabaseSync(local);
        sync.Configure(true, shared);
        a.Database.Projects.Add(new Project { Id = "a", Name = "Base" });
        check(sync.TryAcquire() && await sync.UpdateAsync(a) is not null, "Reserve sync publishes the initial snapshot");
        sync.Dispose();

        var client = Client("reserve-restart");
        client.Database.Projects.Add(new Project { Id = "local", Name = "Local" });
        var root = Path.Combine(output, "reserve-restart");
        using (var selection = new ReserveDatabaseSync(root))
        {
            selection.Configure(true, shared);
            check(!selection.CanPublishOnExit && client.Database.Projects.Count == 1,
                "Selecting a folder defers import and prevents pre-restart publication");
        }
        var snapshotPath = Path.Combine(shared, "vitancut-reserve.json");
        var original = File.ReadAllText(snapshotPath);
        using (var connection = new ReserveDatabaseSync(root))
        {
            connection.Load();
            using (var busy = ReserveDatabaseStore.TryOpen(shared)!)
            {
                await connection.ConnectOnStartupAsync(client);
                check(!connection.CanPublishOnExit && client.Database.Projects.Count == 1,
                    "Busy folder leaves startup import pending");
            }
            connection.Load();
            await connection.ConnectOnStartupAsync(client);
            check(connection.CanPublishOnExit && client.Database.Projects.Select(p => p.Id).ToHashSet().SetEquals(["a", "local"])
                && File.ReadAllText(snapshotPath) == original,
                "Restart imports remote projects without replacing local projects or publishing to the reserve");
            connection.Configure(false, shared);
            connection.Load();
            check(connection.Configuration.Directory == "" && !connection.Configuration.Enabled,
                "Turning off the reserve clears the persisted folder");
        }

        var newcomer = Client("reserve-new-client");
        using (var firstConnection = new ReserveDatabaseSync(Path.Combine(output, "reserve-new-client")))
        {
            firstConnection.Configure(true, shared);
            newcomer.Database.Preferences.BackgroundMotion = "off";
            check(firstConnection.TryAcquire() && firstConnection.TryRestoreOnFirstConnection(newcomer) &&
                newcomer.Database.Projects.Single().Id == "a" &&
                newcomer.Database.Preferences.BackgroundMotion == "off" &&
                !firstConnection.TryRestoreOnFirstConnection(newcomer),
                "A fresh installation restores the reserve snapshot once without conflicts and keeps local appearance");
        }

        var edited = Client("reserve-edited-client");
        edited.Database.Materials["ЛДСП"][0].Cost++;
        using (var firstConnection = new ReserveDatabaseSync(Path.Combine(output, "reserve-edited-client")))
        {
            firstConnection.Configure(true, shared);
            check(firstConnection.TryAcquire() && !firstConnection.TryRestoreOnFirstConnection(edited) &&
                edited.Database.Projects.Count == 0,
                "A changed starter material prevents automatic replacement on first reserve connection");
        }

        using (var external = ReserveDatabaseStore.TryOpen(shared)!)
        {
            check(!sync.TryAcquire(), "A busy reserve is not overwritten");
            sync.MarkPending();
            b.ReplaceFromCloudSnapshot(CloudEntityMerge.SerializeDatabase(external.Read()!.Database));
            b.Database.Projects.Add(new Project { Id = "b", Name = "Remote addition" });
            external.Write(b.Database);
        }
        a.Database.Projects.Add(new Project { Id = "c", Name = "Local addition" });
        using var restarted = new ReserveDatabaseSync(local);
        restarted.Load();
        check(restarted.IsPending && restarted.TryAcquire() && await restarted.UpdateAsync(a) is not null &&
            !restarted.IsPending && a.Database.Projects.Select(x => x.Id).ToHashSet().SetEquals(["a", "b", "c"]),
            "Restart retries pending writes and merges independent project changes");
        restarted.Dispose();

        using (var external = ReserveDatabaseStore.TryOpen(shared)!)
        {
            var remote = external.Read()!.Database;
            remote.Projects.Single(x => x.Id == "a").Name = "Remote revision";
            external.Write(remote);
        }
        a.Database.Projects.Single(x => x.Id == "a").Name = "Local revision";
        restarted.MarkPending();
        check(restarted.TryAcquire() && await restarted.UpdateAsync(a) is null && restarted.IsPending &&
            a.Database.Projects.Single(x => x.Id == "a").Name == "Local revision",
            "Startup leaves a conflict pending without overwriting local edits");
        var conflicts = new List<CloudEntityKey>();
        check(await restarted.UpdateAsync(a, conflict => { conflicts.Add(conflict.Key); return Task.FromResult<bool?>(false); }) is not null &&
            conflicts.SequenceEqual([new CloudEntityKey("project", "a")]) && !restarted.IsPending &&
            a.Database.Projects.Single(x => x.Id == "a").Name == "Remote revision",
            "Exit resolves the conflicting element and writes the selected version");
        restarted.Dispose();
        using var verified = ReserveDatabaseStore.TryOpen(shared)!;
        check(verified.Read()!.Database.Projects.Single(x => x.Id == "a").Name == "Remote revision",
            "Resolved data is persisted in the reserve file");
    }
}
