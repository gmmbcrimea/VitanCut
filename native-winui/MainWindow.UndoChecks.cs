#if VITANCUT_UNDO_CHECKS
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Views;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    internal async Task CheckUndoAsync()
    {
        var log = new List<string>();
        void Check(bool success, string message)
        {
            if (!success) throw new InvalidOperationException(message);
            log.Add("PASS: " + message);
        }
        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Isolated data required");
            var project = new Project { Name = "Undo test" };
            App.Projects.Add(project);
            Check(UndoApplicationAction() && App.State.Database.Projects.All(item => item.Id != project.Id), "Main window undo refreshes and persists project changes");
            var window = new ProductWindow(project);
            window.Activate();
            await Task.Delay(350);
            window.CheckDraftUndo(Check);
            window.Close();
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally
        {
            File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "undo-ui-checks.log"), log);
            Microsoft.UI.Xaml.Application.Current.Exit();
        }
    }
}
#endif
