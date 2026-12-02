using System.Text.Json.Nodes;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

internal static class UndoHistoryChecks
{
    internal static void Run(Action<bool, string> check, string root)
    {
        string[] samples = [
            "{\"a\":1}", "{\"a\":2}", "{\"a\":null,\"b\":true}", "{\"b\":false}",
            "{\"list\":[1,2,3]}", "{\"list\":[1,4,2,3]}", "{\"list\":[3,1,2]}",
            "{\"list\":[]}", "{\"list\":[{\"id\":\"A\",\"n\":1},{\"id\":\"B\",\"n\":2}]}",
            "{\"list\":[{\"id\":\"B\",\"n\":5},{\"id\":\"A\",\"n\":7}]}"
        ];
        var correct = true;
        foreach (var before in samples)
        foreach (var after in samples)
        {
            var history = new JsonUndoHistory();
            history.Record(before, after);
            var result = after;
            var undone = history.Undo(after, restored => result = restored);
            correct &= JsonNode.DeepEquals(JsonNode.Parse(before), JsonNode.Parse(result)) && undone == (before != after);
        }
        check(correct, "Undo patches restore property changes, nulls, insertions, deletions and reordered lists");
        var bounded = new JsonUndoHistory();
        for (var index = 0; index < 25; index++) bounded.Record($"{{\"n\":{index}}}", $"{{\"n\":{index + 1}}}");
        var json = "{\"n\":25}";
        var count = 0;
        while (bounded.Undo(json, restored => json = restored)) count++;
        check(count == 20 && JsonNode.Parse(json)!["n"]!.GetValue<int>() == 5, "Undo history retains exactly the last twenty actions");
        var image = new string('x', 500000);
        var compact = new JsonUndoHistory();
        compact.Record(new JsonObject { ["name"] = "before", ["image"] = image }.ToJsonString(),
            new JsonObject { ["name"] = "after", ["image"] = image }.ToJsonString());
        check(compact.PayloadCharacters < 100, "Undo does not retain unchanged embedded pictures or duplicate the database");
        var failed = false;
        try { compact.Undo("{\"name\":\"after\"}", _ => throw new IOException("blocked")); } catch (IOException) { failed = true; }
        check(failed && compact.Count == 1, "A failed durable undo keeps its history entry");
        compact.Clear();
        check(compact.Count == 0, "Undo history can be reset at synchronization boundaries");

        var state = new AppState();
        state.Load(Path.Combine(root, "undo-database.json"));
        var service = new ProjectService(state);
        var project = new Project { Name = "Original", Counterparty = "Client" };
        service.Add(project);
        check(state.CanUndo && state.Undo() && state.Database.Projects.Count == 0, "Adding a project can be undone and persisted");
        var reopened = new AppState();
        reopened.Load(state.DatabasePath);
        check(reopened.Database.Projects.Count == 0 && !reopened.CanUndo, "Undo persists data but session history is not imported on restart");
        service.Add(project);
        service.UpdateProject(project, "Renamed", "Client", "Address");
        check(state.Undo() && state.Database.Projects.Single().Name == "Original", "Project field changes are undone by the domain history");
        var revision = state.Revision;
        var snapshot = state.CreateCloudSnapshot();
        var groupState = new AppState();
        groupState.Load(Path.Combine(root, "undo-group.json"));
        using (groupState.BeginUndoGroup())
        {
            groupState.CommitMutation(() => groupState.Database.ProductGroups.Add("A"));
            using (groupState.BeginUndoGroup()) groupState.CommitMutation(() => groupState.Database.ProductGroups.Add("B"));
        }
        check(groupState.Undo() && groupState.Database.ProductGroups.Count == 0 && !groupState.CanUndo,
            "A grouped operation is undone once, including nested commits");
        var failureState = new AppState();
        failureState.Load(Path.Combine(root, "undo-failure.json"));
        try { failureState.CommitMutation(() => throw new InvalidOperationException("test")); } catch (InvalidOperationException) { }
        check(!failureState.CanUndo, "Failed user actions do not enter undo history");
        failureState.CommitMutation(() => { });
        check(!failureState.CanUndo, "Unchanged saves do not consume undo entries");
        failureState.CommitMutation(() => failureState.Database.ProductGroups.Add("Keep"));
        var oldDatabase = failureState.Database;
        File.Move(failureState.DatabasePath, failureState.DatabasePath + ".test-backup");
        Directory.CreateDirectory(failureState.DatabasePath);
        var writeFailed = false;
        try { failureState.Undo(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { writeFailed = true; }
        finally { Directory.Delete(failureState.DatabasePath); File.Move(failureState.DatabasePath + ".test-backup", failureState.DatabasePath); }
        check(writeFailed && ReferenceEquals(oldDatabase, failureState.Database) && failureState.CanUndo && failureState.Database.ProductGroups.Contains("Keep"),
            "A disk failure preserves both current database and undo history");
        check(failureState.Undo() && !failureState.Database.ProductGroups.Contains("Keep"), "Failed undo can be retried after storage recovery");
        state.ReplaceFromCloudSnapshot(snapshot);
        check(!state.CanUndo && state.Revision > revision, "Cloud replacement clears old undo entries and advances revision");
        service.UpdateProject(state.Database.Projects.Single(), "New", "Client", "");
        state.ImportJson(snapshot);
        check(!state.CanUndo, "Database import clears obsolete undo history");
    }
}
