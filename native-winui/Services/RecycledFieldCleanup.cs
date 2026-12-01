namespace VitanCut.WinUI.Services;

internal static class RecycledFieldCleanup
{
    internal static void Release<T>(ICollection<T> rowFields, IEnumerable<T> viewFields,
        Func<T, bool> stillOwned, Action<T> unbind)
    {
        foreach (var field in viewFields)
        {
            rowFields.Remove(field);
            if (stillOwned(field)) unbind(field);
        }
    }
}
