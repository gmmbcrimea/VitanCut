using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Services;

public static class DetailOrdering
{
    public static bool Move(Product product, string sourceId, string targetId, bool after)
    {
        var source = product.Details.FirstOrDefault(d => d.Id == sourceId);
        var target = product.Details.FirstOrDefault(d => d.Id == targetId);
        if (source is null || target is null || source == target ||
            !string.Equals(source.Type.Trim(), target.Type.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        var previous = product.Details.IndexOf(source);
        var destination = product.Details.IndexOf(target) + (after ? 1 : 0);
        if (previous < destination) destination--;
        if (previous == destination) return false;
        product.Details.RemoveAt(previous);
        product.Details.Insert(destination, source);
        return true;
    }

    public static void SortForSave(Product product) => product.Details = product.Details
        .OrderBy(detail => Priority(detail.Type))
        .ThenBy(detail => detail.Type.Trim(), StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    private static int Priority(string type) => type.Trim().ToLowerInvariant() switch
    {
        "пиломатериалы" or "лдсп" or "дсп" or "двп" or "мдф" or "фанера" => 0,
        "фурнитура" => 1,
        "кромка" => 2,
        _ => 3
    };
}
