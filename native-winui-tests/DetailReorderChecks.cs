using System.Text.Json;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

internal static class DetailReorderChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var a = new Detail { Name = "A", Type = "Пиломатериалы", LengthExpr = "200" };
        var b = new Detail { Name = "B", Type = a.Type, LengthExpr = $"[[detail:{a.Id}:length]]" };
        var c = new Detail { Name = "C", Type = a.Type };
        var hardware = new Detail { Name = "H", Type = "Фурнитура" };
        var edge = new Detail { Name = "E", Type = "Кромка", IsGeneratedEdgeBand = true };
        var product = new Product { Details = [a, hardware, b, edge, c] };
        check(DetailOrdering.Move(product, c.Id, a.Id, false), "Drag can move a detail upwards within its category");
        DetailOrdering.SortForSave(product);
        check(product.Details.SequenceEqual([c, a, b, hardware, edge]), "Save keeps manual order inside automatically sorted categories");
        check(DetailOrdering.Move(product, c.Id, b.Id, true), "Drag can move a detail after a lower target");
        DetailOrdering.SortForSave(product);
        check(product.Details.SequenceEqual([a, b, c, hardware, edge]), "Downward drop accounts for removal of the original row");
        check(!DetailOrdering.Move(product, a.Id, edge.Id, true) && !DetailOrdering.Move(product, a.Id, a.Id, false)
            && !DetailOrdering.Move(product, "missing", a.Id, false), "Invalid and cross-category drops do not change the model");
        var restored = JsonSerializer.Deserialize<Product>(JsonSerializer.Serialize(product))!;
        DetailOrdering.SortForSave(restored);
        check(restored.Details.Select(d => d.Id).SequenceEqual(product.Details.Select(d => d.Id)), "Manual category order survives serialization and another save");
        check(FormulaEvaluator.Evaluate(restored, restored.Details[1]).Value == 200, "Reordering preserves identities and formula links");
    }
}
