using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Services;

internal sealed record ReserveConfiguration(bool Enabled, string Directory, bool ImportOnStartup = false);

internal sealed class ReserveDatabaseSync(string dataRoot) : IDisposable
{
    private readonly string configPath = Path.Combine(dataRoot, "reserve-settings.json");
    private ReserveDatabaseStore? store;
    internal ReserveConfiguration Configuration { get; private set; } = new(false, "");
    internal bool IsConfigured => Configuration.Enabled && Configuration.Directory.Length > 0;
    internal bool CanPublishOnExit => IsConfigured && !Configuration.ImportOnStartup;
    private string CheckpointPrefix => Path.Combine(dataRoot, "reserve-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Configuration.Directory.ToUpperInvariant()))));
    internal bool IsPending => IsConfigured && File.Exists(CheckpointPrefix + ".pending.json");

    internal void Load()
    {
        if (File.Exists(configPath))
        {
            Configuration = JsonSerializer.Deserialize<ReserveConfiguration>(File.ReadAllText(configPath)) ?? new(false, "");
            if (!Configuration.Enabled) Configure(false, "");
        }
    }

    internal void Configure(bool enabled, string directory)
    {
        var path = !enabled || string.IsNullOrWhiteSpace(directory) ? "" : Path.GetFullPath(directory);
        if (Configuration.Enabled == enabled && Configuration.Directory == path) return;
        var next = new ReserveConfiguration(enabled, path, path.Length > 0);
        AtomicJsonFile.Write(configPath, JsonSerializer.Serialize(next));
        Dispose();
        Configuration = next;
    }

    internal bool TryAcquire()
    {
        if (!IsConfigured) return false;
        if (store != null && !store.IsAvailable()) Dispose();
        return (store ??= ReserveDatabaseStore.TryOpen(Configuration.Directory)) != null;
    }

    internal async Task ConnectOnStartupAsync(AppState state)
    {
        if (!TryAcquire()) return;
        if (Configuration.ImportOnStartup)
        {
            // Read the selected folder before allowing this computer to publish to it.
            if (!TryRestoreOnFirstConnection(state, selectedFolder: true))
                await MergeAsync(state, null, importOnly: true);
            var connected = Configuration with { ImportOnStartup = false };
            AtomicJsonFile.Write(configPath, JsonSerializer.Serialize(connected));
            Configuration = connected;
        }
        else if (!TryRestoreOnFirstConnection(state) && IsPending)
            await UpdateAsync(state);
    }

    internal void MarkPending() => AtomicJsonFile.Write(CheckpointPrefix + ".pending.json", JsonSerializer.Serialize(DateTimeOffset.UtcNow));
    internal void ClearPending() => File.Delete(CheckpointPrefix + ".pending.json");

    internal bool TryRestoreOnFirstConnection(AppState state, bool selectedFolder = false)
    {
        if (store is not { } target) return false;
        var basePath = CheckpointPrefix + ".baseline.json";
        if ((!selectedFolder && File.Exists(basePath)) || !IsStarterDatabase(state.Database) ||
            target.Read() is not { } snapshot) return false;

        state.ReplaceFromCloudSnapshot(CloudEntityMerge.SerializeDatabase(snapshot.Database));
        AtomicJsonFile.Write(basePath, CloudEntityMerge.SerializeDatabase(snapshot.Database));
        ClearPending();
        return true;
    }

    private static bool IsStarterDatabase(Database database)
    {
        if (database.Projects.Count != 0 || database.Catalog.Values.Any(products => products.Count != 0) ||
            database.CounterpartyLogos.Count != 0 || database.ProductGroups.Count != 0) return false;

        var starter = new Database();
        ColoredBoards.Initialize(starter);
        if (database.Counterparties.Except(starter.Counterparties).Any() ||
            database.MaterialGroups.Except(starter.MaterialGroups).Any()) return false;

        static string Fingerprint(Material material)
        {
            var data = JsonSerializer.SerializeToNode(material)!.AsObject();
            data.Remove(nameof(Material.Id));
            data.Remove(nameof(Material.CreatedAt));
            return data.ToJsonString();
        }

        return database.Materials.All(pair => pair.Value.Count == 0 ||
            starter.Materials.TryGetValue(pair.Key, out var defaults) &&
            !pair.Value.Select(Fingerprint).Except(defaults.Select(Fingerprint)).Any());
    }

    internal Task<DateTimeOffset?> UpdateAsync(AppState state, Func<CloudEntityConflict, Task<bool?>>? choose = null)
        => MergeAsync(state, choose, importOnly: false);

    private async Task<DateTimeOffset?> MergeAsync(AppState state, Func<CloudEntityConflict, Task<bool?>>? choose, bool importOnly)
    {
        if (store is not { } target) throw new InvalidOperationException("Reserve database is not locked.");
        if (!importOnly && TryRestoreOnFirstConnection(state)) return target.Read()!.SavedAt;
        var previous = target.Read();
        if (importOnly && previous is null) return null;
        bool conflicts = false;
        var basePath = CheckpointPrefix + ".baseline.json";
        var baseline = File.Exists(basePath) ? CloudEntityMerge.DeserializeDatabase(File.ReadAllText(basePath)) : null;
        var local = state.Database;
        var map = CloudEntityMerge.Snapshot(local).ToDictionary();
        if (previous is not null)
        {
            var old = baseline is null ? new Dictionary<CloudEntityKey, CloudEntity>() : CloudEntityMerge.Snapshot(baseline);
            var remote = CloudEntityMerge.Snapshot(previous.Database);
            foreach (var key in old.Keys.Union(map.Keys).Union(remote.Keys).ToArray())
            {
                old.TryGetValue(key, out var before);
                map.TryGetValue(key, out var here);
                remote.TryGetValue(key, out var there);
                if (here == there) continue;
                CloudEntity? selected;
                if (baseline is null && (here is null || there is null)) selected = here ?? there;
                else if (here == before) selected = there;
                else if (there == before) selected = here;
                else
                {
                    if (importOnly)
                    {
                        conflicts = true;
                        continue;
                    }
                    if (choose is null || await choose(new CloudEntityConflict(key, here, there)) is not { } keepLocal)
                        return null;
                    selected = keepLocal ? here : there;
                }
                if (selected is null) map.Remove(key);
                else map[key] = selected;
            }
        }

        if (!target.IsAvailable()) throw new IOException("Другой ПК занял резервную базу. Объединение отложено.");
        if (!importOnly || conflicts) MarkPending();
        if (previous is not null && !CloudEntityMerge.Snapshot(local).OrderBy(x => (x.Key.Type, x.Key.Id))
                .SequenceEqual(map.OrderBy(x => (x.Key.Type, x.Key.Id))))
            state.ReplaceFromCloudSnapshot(CloudEntityMerge.SerializeDatabase(CloudEntityMerge.Restore(map, local.Preferences)));
        if (importOnly)
        {
            // Preserve the old common ancestor for unresolved conflicts.
            if (!conflicts) AtomicJsonFile.Write(basePath, CloudEntityMerge.SerializeDatabase(previous!.Database));
            return previous!.SavedAt;
        }
        target.Write(state.Database);
        AtomicJsonFile.Write(basePath, state.CreateCloudSnapshot());
        ClearPending();
        return target.Read()!.SavedAt;
    }

    public void Dispose()
    {
        var held = store;
        store = null;
        held?.Dispose();
    }
}
