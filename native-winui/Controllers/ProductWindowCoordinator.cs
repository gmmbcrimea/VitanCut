using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI.Controllers;

/// <summary>
/// Opens product editor windows and persists their result in the appropriate collection.
/// </summary>
public sealed class ProductWindowCoordinator(OwnedWindowActivator windows, ProjectService projects, CatalogService catalog)
{
    public void OpenProjectProduct(Project project, Product? product, Action onSaved) =>
        OpenProjectProduct(project, product, onSaved, null, null);

    private void OpenProjectProduct(Project project, Product? product, Action onSaved, Product? draft, string? path)
    {
        var window = new Views.ProductWindow(project, product, catalog, recoveredDraft: draft);
        window.ProductSaved += (saved, isNew) =>
        {
            projects.SaveProduct(project, isNew || product is null ? null : product, saved);
            onSaved();
        };
        window.TrackSession(project.Id, project.Counterparty, product?.Id, path);
        windows.Activate(window, maximize: true);
    }

    public void OpenCatalogProduct(string counterparty, Product? product, Action onSaved) =>
        OpenCatalogProduct(counterparty, product, onSaved, null, null);

    private void OpenCatalogProduct(string counterparty, Product? product, Action onSaved, Product? draft, string? path)
    {
        var catalogProject = new Project { Name = "Каталог", Counterparty = counterparty, Address = string.Empty };
        var window = new Views.ProductWindow(catalogProject, product, catalog, catalogEditor: true, recoveredDraft: draft);
        window.ProductSaved += (saved, isNew) =>
        {
            catalog.SaveProduct(counterparty, isNew || product is null ? null : product, saved);
            onSaved();
        };
        window.TrackSession(null, counterparty, product?.Id, path);
        windows.Activate(window, maximize: true);
    }

    internal bool Restore(ProductSession session, string path, Action projectSaved, Action catalogSaved)
    {
        if (session.ProjectId is { } projectId)
        {
            if (projects.Find(projectId) is not { } project) return false;
            var original = project.Products.FirstOrDefault(item => item.Id == session.OriginalId);
            if (session.OriginalId is not null && original is null) return false;
            OpenProjectProduct(project, original, projectSaved, session.Draft, path);
        }
        else
        {
            var original = catalog.GetProducts(session.Counterparty).FirstOrDefault(item => item.Id == session.OriginalId);
            if (session.OriginalId is not null && original is null) return false;
            OpenCatalogProduct(session.Counterparty, original, catalogSaved, session.Draft, path);
        }
        return true;
    }
}
