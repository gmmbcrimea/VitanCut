using VitanCut.WinUI.Services;

internal static class RecycledFieldCleanupChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var oldLength = new object(); var oldWidth = new object();
        var newLength = new object(); var newWidth = new object();
        var fields = new List<object> { oldLength, oldWidth, newLength, newWidth };
        var bindings = fields.ToHashSet();
        RecycledFieldCleanup.Release(fields, new[] { oldLength, oldWidth }, bindings.Contains, f => bindings.Remove(f));
        check(fields.SequenceEqual(new[] { newLength, newWidth }) && bindings.SetEquals(fields),
            "Delayed cleanup of the old view preserves formulas already bound in the new view");
        bindings.Add(oldLength);
        RecycledFieldCleanup.Release(fields, new[] { oldLength }, _ => false, f => bindings.Remove(f));
        check(bindings.Contains(oldLength), "Old cleanup cannot erase a control rebound to another detail");
        for (var i = 0; i < 50; i++)
        {
            var next = new object();
            var previous = fields.ToArray();
            fields.Add(next); bindings.Add(next);
            RecycledFieldCleanup.Release(fields, previous, bindings.Contains, f => bindings.Remove(f));
            if (fields.Count != 1 || !bindings.Contains(next)) throw new InvalidOperationException("Repeated row reuse lost a binding");
        }
        check(true, "Repeated reordering and view recycling retain the current formula binding");
    }
}
