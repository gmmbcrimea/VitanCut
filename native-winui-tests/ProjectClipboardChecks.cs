using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

internal static class ProjectClipboardChecks
{
    internal static void Run(Action<bool, string> check, string output)
    {
        var first = new Detail { LengthExpr = "200", WidthExpr = "300", ProjectUnitPrice = 123, ProjectPriceIsManual = true,
            EdgeBands = [new() { Side = "left", MaterialId = "edge" }] };
        var second = new Detail { LengthExpr = $"[[detail:{first.Id}:length]]+10", WidthExpr = "Размер" };
        var source = new Product { Name = "Original", Qty = 3, Details = [first, second], FixedSizes = [new() { Name = "Размер", Value = 50 }] };
        ProjectClipboard.CopyProducts([source]);
        source.Name = "Changed";
        var a = ProjectClipboard.PasteProducts().Single();
        var b = ProjectClipboard.PasteProducts().Single();
        check(a.Name == "Original" && a.Qty == 3 && a.Id != b.Id && a.Details[0].Id != b.Details[0].Id, "Product clipboard is a snapshot and every paste has fresh identities");
        check(FormulaEvaluator.Evaluate(a, a.Details[1]).Value == 210 && a.Details[0].ProjectUnitPrice == 123, "Copied product preserves internal formulas and project prices");
        a.Details[0].EdgeBands.Clear();
        check(first.EdgeBands.Count == 1 && b.Details[0].EdgeBands.Count == 1, "Copied edge data is independent");
        ProjectClipboard.CopyDetails(source, [first, second]);
        var target = new Product();
        var copies = ProjectClipboard.PasteDetails(target);
        target.Details.AddRange(copies);
        check(FormulaEvaluator.Evaluate(target, copies[1]).Value == 210 && FormulaEvaluator.Evaluate(target, copies[1], true).Value == 50, "Detail group remaps references and carries fixed-size values across products");
        ProjectClipboard.CopyDetails(source, [second]);
        var single = ProjectClipboard.PasteDetails(new Product()).Single();
        check(FormulaEvaluator.Evaluate(new Product { Details = [single] }, single).Value == 210, "References to uncopied source details become snapshot dimensions");
        var same = ProjectClipboard.PasteDetails(source).Single();
        check(same.LengthExpr.Contains(first.Id), "Same-product paste retains references to existing unselected details");
        ProjectClipboard.CopyDetails(source, [new Detail { IsGeneratedEdgeBand = true }]);
        check(!ProjectClipboard.HasDetails, "Generated rows are not duplicated independently");
        var state = new AppState();
        var path = Path.Combine(output, "clipboard.json");
        state.Load(path);
        var project = new Project();
        state.Database.Projects.Add(project);
        var inserted = new ProjectService(state).PasteProducts(project);
        check(inserted.Count == 1 && ReferenceEquals(inserted[0], project.Products.Last()),
            "Project paste returns the actual inserted rows for selection and focus");
        var reopened = new AppState();
        reopened.Load(path);
        check(reopened.Database.Projects.Single(p => p.Id == project.Id).Products.Count == 1 && source.Details.Count == 2, "Project paste persists copies without modifying the source");
    }
}
