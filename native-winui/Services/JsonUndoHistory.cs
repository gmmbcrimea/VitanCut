using System.Text.Json.Nodes;

namespace VitanCut.WinUI.Services;

internal sealed class JsonUndoHistory(int capacity = 20)
{
    private readonly LinkedList<List<Change>> _steps = new();
    internal int Count => _steps.Count;
    internal int PayloadCharacters => _steps.Sum(step => step.Sum(change => change.PayloadCharacters));
    internal void Clear() => _steps.Clear();

    internal void Record(string before, string after)
    {
        if (before == after) return;
        var changes = new List<Change>();
        Compare(JsonNode.Parse(before), JsonNode.Parse(after), [], changes);
        if (changes.Count == 0) return;
        _steps.AddLast(changes);
        while (_steps.Count > Math.Max(1, capacity)) _steps.RemoveFirst();
    }

    internal bool Undo(string current, Action<string> commit)
    {
        if (_steps.Last is not { } last) return false;
        var root = JsonNode.Parse(current) ?? throw new InvalidDataException("Missing undo state");
        foreach (var change in last.Value.AsEnumerable().Reverse()) root = change.Apply(root);
        commit(root.ToJsonString());
        _steps.RemoveLast();
        return true;
    }

    private static void Compare(JsonNode? before, JsonNode? after, string[] path, List<Change> changes)
    {
        if (JsonNode.DeepEquals(before, after)) return;
        if (before is JsonObject left && after is JsonObject right)
        {
            foreach (var key in left.Select(pair => pair.Key).Union(right.Select(pair => pair.Key)))
            {
                var had = left.TryGetPropertyValue(key, out var old);
                var has = right.TryGetPropertyValue(key, out var next);
                var child = path.Append(key).ToArray();
                if (!had) changes.Add(new ValueChange(child, null, true));
                else if (!has) changes.Add(new ValueChange(child, old?.DeepClone(), false));
                else Compare(old, next, child, changes);
            }
        }
        else if (before is JsonArray oldItems && after is JsonArray newItems)
        {
            if (oldItems.Count == newItems.Count)
            {
                for (var index = 0; index < oldItems.Count; index++)
                    Compare(oldItems[index], newItems[index], path.Append(index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), changes);
                return;
            }
            var prefix = 0;
            while (prefix < Math.Min(oldItems.Count, newItems.Count) && JsonNode.DeepEquals(oldItems[prefix], newItems[prefix])) prefix++;
            var suffix = 0;
            while (suffix < Math.Min(oldItems.Count, newItems.Count) - prefix &&
                JsonNode.DeepEquals(oldItems[oldItems.Count - suffix - 1], newItems[newItems.Count - suffix - 1])) suffix++;
            changes.Add(new ArrayChange(path, prefix, newItems.Count - prefix - suffix,
                oldItems.Skip(prefix).Take(oldItems.Count - prefix - suffix).Select(item => item?.DeepClone()).ToArray()));
        }
        else changes.Add(new ValueChange(path, before?.DeepClone(), false));
    }

    private static JsonNode At(JsonNode root, IEnumerable<string> path)
    {
        foreach (var key in path)
            root = (root is JsonArray array ? array[int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)] : root[key])
                ?? throw new InvalidDataException("Undo state no longer matches the document");
        return root;
    }

    private abstract record Change(string[] Path)
    {
        internal abstract JsonNode Apply(JsonNode root);
        internal abstract int PayloadCharacters { get; }
    }

    private sealed record ValueChange(string[] Keys, JsonNode? OldValue, bool Remove) : Change(Keys)
    {
        internal override int PayloadCharacters => OldValue?.ToJsonString().Length ?? 0;
        internal override JsonNode Apply(JsonNode root)
        {
            if (Keys.Length == 0) return OldValue?.DeepClone() ?? throw new InvalidDataException("Invalid undo root");
            var parent = At(root, Keys.Take(Keys.Length - 1));
            if (parent is JsonArray array) array[int.Parse(Keys[^1], System.Globalization.CultureInfo.InvariantCulture)] = OldValue?.DeepClone();
            else if (Remove) ((JsonObject)parent).Remove(Keys[^1]);
            else parent[Keys[^1]] = OldValue?.DeepClone();
            return root;
        }
    }

    private sealed record ArrayChange(string[] Keys, int Start, int RemoveCount, JsonNode?[] OldItems) : Change(Keys)
    {
        internal override int PayloadCharacters => OldItems.Sum(item => item?.ToJsonString().Length ?? 0);
        internal override JsonNode Apply(JsonNode root)
        {
            var array = At(root, Keys) as JsonArray ?? throw new InvalidDataException("Invalid undo list");
            for (var index = 0; index < RemoveCount; index++) array.RemoveAt(Start);
            for (var index = 0; index < OldItems.Length; index++) array.Insert(Start + index, OldItems[index]?.DeepClone());
            return root;
        }
    }
}
