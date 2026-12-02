using VitanCut.WinUI.Services;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private bool _undoingAction;

    private bool UndoApplicationAction()
    {
        if (_undoingAction || _shutdownRequested || _shutdownInProgress || !App.State.CanUndo) return false;
        if (_childWindows.HasOpenEditors)
        {
            NotificationCenter.Publish(UiText.Get("Отмена действия"), UiText.Get("Сначала сохраните или закройте открытые карточки."));
            return true;
        }
        _undoingAction = true;
        try
        {
            if (!App.State.Undo()) return false;
            RefreshAfterCloudDatabaseLoad();
            App.Preferences.Apply(this);
            _settingsWindow?.RefreshAppearance();
            ApplyTitleBarForeground();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException)
        {
            NotificationCenter.Publish(UiText.Get("Не удалось отменить действие"), error.Message);
            return true;
        }
        finally { _undoingAction = false; }
    }
}
