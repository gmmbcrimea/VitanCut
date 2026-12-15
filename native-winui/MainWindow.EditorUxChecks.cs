#if VITANCUT_EDITOR_UX_CHECKS
using Microsoft.UI.Xaml;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Views;

namespace VitanCut.WinUI;
public sealed partial class MainWindow
{
    internal async Task CheckEditorUxAsync()
    {
        var log = new List<string>();
        void Check(bool success, string text) { if (!success) throw new InvalidOperationException(text); log.Add("PASS: " + text); }
        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Isolated data required");
            if (Environment.GetEnvironmentVariable("VITANCUT_CHECK_BOTTOM_SCROLL") == "1")
            {
                var fixture = new Project { Name = "Scroll fixture" };
                var populated = new Product { Name = "Scroll fixture" };
                for (var i = 0; i < 120; i++)
                    populated.Details.Add(new Detail { Name = "Row " + i, LengthExpr = "100", WidthExpr = "200" });
                foreach (var item in new[] { populated, new Product { Name = "Empty fixture" } })
                {
                    var editor = new ProductWindow(fixture, item);
                    editor.Activate();
                    await editor.CheckBottomScrollAsync(Check);
                    editor.Close();
                }
                App.Activity.SaveFailure(new InvalidOperationException("Diagnostic test marker"));
                var report = File.ReadAllText(Path.Combine(App.Paths.LogsDirectory, $"failure-{Environment.ProcessId}.log"));
                Check(report.Contains("product.detail.add") && report.Contains("product.scroll.settled") &&
                    report.Contains("Diagnostic test marker"), "Failure report preserves activity and exception on disk");
                return;
            }
            var material = new Material { Name = "ЛДСП", Unit = "m2", SheetLength = 2000, SheetWidth = 2000, Cost = 100 };
            App.State.Database.Materials["ЛДСП"] = [material];
            var project = new Project { Name = "UX" };
            App.Projects.Add(project);
            RefreshProjects(project);
            var accent = Application.Current.Resources["AccentButtonStyle"];
            void CheckButtonShapes()
            {
                foreach (var button in new[] { ProjectAddProductButton, ProjectCutButton })
                {
                    button.ApplyTemplate();
                    Check(button.CornerRadius.TopLeft > 0 && button.CornerRadius.TopRight > 0 &&
                        button.CornerRadius.BottomLeft > 0 && button.CornerRadius.BottomRight > 0,
                        "Project command retains rounded corners: " + button.Name);
                }
            }
            CheckButtonShapes();
            Check(ReferenceEquals(ProjectAddProductButton.Style, accent) && !ReferenceEquals(ProjectCutButton.Style, accent), "Empty project accents Add");
            var product = new Product { Name = "Test" };
            project.Products.Add(product);
            FillProjectCard();
            Check(!ReferenceEquals(ProjectCutButton.Style, accent), "Product without details does not accent cutting");
            CheckButtonShapes();
            product.Details.Add(new Detail { MaterialId = material.Id, Type = "ЛДСП", LengthExpr = "100", WidthExpr = "200", Name = "Part" });
            FillProjectCard();
            Check(ReferenceEquals(ProjectCutButton.Style, accent), "Cuttable detail immediately accents cutting");
            CheckButtonShapes();
            var window = new ProductWindow(project, product);
            window.Activate();
            await Task.Delay(500);
            await window.CheckEditorSurfaceAsync(Check);
            window.Close();
            product.Details.Clear();
            FillProjectCard();
            Check(!ReferenceEquals(ProjectCutButton.Style, accent), "Removing last cuttable detail removes accent");
            CheckButtonShapes();
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally { File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "editor-ux-checks.log"), log); Application.Current.Exit(); }
    }
}
#endif
