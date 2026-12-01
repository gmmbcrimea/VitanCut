using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private AppUpdateInfo? _pendingHotfix;
    private DispatcherTimer? _hotfixReminder;
    private bool _hotfixShowing;
    private DateTimeOffset _hotfixUntil;
    private bool _updateRefreshRequested;
    private bool _updateInstallInProgress;
    private sealed record HotfixDelay(string Id, DateTimeOffset Until);
    private string HotfixDelayPath => Path.Combine(App.Paths.DataRoot, "hotfix-delay.json");

    private void ConfigureUpdateChannels(StackPanel panel)
    {
        var hotfix = new ToggleSwitch { Header = UiText.Get("Получать хотфиксы"), IsOn = App.Preferences.Current.ReceiveHotfixes };
        var channel = new RadioButtons { Header = UiText.Get("Ветка обновлений"), MaxColumns = 2,
            SelectedIndex = App.Preferences.Current.UpdateChannel == "preview" ? 1 : 0 };
        channel.Items.Add("Release"); channel.Items.Add("Preview");
        channel.SelectedIndex = App.Preferences.Current.UpdateChannel == "preview" ? 1 : 0;
        var description = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void Describe() => description.Text = UiText.Get(channel.SelectedIndex == 1
            ? "Последние функции и изменения. Обновления выходят чаще и могут содержать ошибки."
            : "Редкие крупные обновления с подготовленным набором новых функций и улучшений.");
        Describe();
        var updating = false;
        hotfix.Toggled += async (_, _) =>
        {
            if (updating) return;
            if (!hotfix.IsOn)
            {
                updating = true;
                try
                {
                    var dialog = new ContentDialog { XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
                        Title = UiText.Get("Отключить хотфиксы?"),
                        Content = UiText.Get("Вы больше не будете получать оперативные исправления багов и ошибок приложения. Отключить получение хотфиксов?"),
                        PrimaryButtonText = UiText.Get("Отключить"), CloseButtonText = UiText.Get("Отмена"), DefaultButton = ContentDialogButton.Close };
                    if (await dialog.ShowAsync() != ContentDialogResult.Primary) { hotfix.IsOn = true; return; }
                    App.Preferences.SetReceiveHotfixes(false);
                    ResetUpdateSelection();
                }
                catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
                { hotfix.IsOn = App.Preferences.Current.ReceiveHotfixes; }
                finally { updating = false; }
            }
            else { App.Preferences.SetReceiveHotfixes(true); ResetUpdateSelection(); }
        };
        channel.SelectionChanged += (_, _) =>
        {
            App.Preferences.SetUpdateChannel(channel.SelectedIndex == 1 ? "preview" : "release");
            Describe();
            ResetUpdateSelection();
        };
        panel.Children.Add(hotfix); panel.Children.Add(channel); panel.Children.Add(description);
        _hotfixReminder = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _hotfixReminder.Tick += async (_, _) => { if (_pendingHotfix is { } update) await PromptHotfixAsync(update); };
        Closed += (_, _) => _hotfixReminder.Stop();
    }

    private void ResetUpdateSelection()
    {
        _updateRefreshRequested = true;
        if (_updateInstallInProgress) return;
        _pendingHotfix = null;
        _hotfixReminder?.Stop();
        App.Updates.ClearLastCheck();
        if (_installUpdateButton is not null) _installUpdateButton.Visibility = Visibility.Collapsed;
        QueueBackgroundOperation(CheckForUpdatesAsync, "Не удалось проверить обновления");
    }

    private async Task HandleHotfixAsync(AppUpdateInfo update)
    {
        if (!App.Preferences.Current.ReceiveHotfixes || update.Package is not { } package) return;
        if (_pendingHotfix?.Package?.Id != package.Id)
        {
            _hotfixUntil = DateTimeOffset.MinValue;
            try
            {
                if (File.Exists(HotfixDelayPath) && JsonSerializer.Deserialize<HotfixDelay>(File.ReadAllText(HotfixDelayPath)) is { } delay && delay.Id == package.Id)
                    _hotfixUntil = delay.Until;
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        }
        if (!await App.Updates.PrepareAsync(update))
        {
            NotificationCenter.Publish(UiText.Get("Не удалось скачать хотфикс"), UiText.Get("Повторная попытка будет выполнена при следующей проверке обновлений."));
            return;
        }
        if (!App.Preferences.Current.ReceiveHotfixes || _shutdownRequested || _shutdownInProgress || _updateRefreshRequested) return;
        _pendingHotfix = update;
        if (_hotfixReminder is not null)
            _hotfixReminder.Interval = _hotfixUntil > DateTimeOffset.UtcNow ? _hotfixUntil - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(15);
        _hotfixReminder?.Start();
        await PromptHotfixAsync(update);
    }

    private async Task PromptHotfixAsync(AppUpdateInfo update)
    {
        if (_hotfixReminder is not null && DateTimeOffset.UtcNow >= _hotfixUntil) _hotfixReminder.Interval = TimeSpan.FromSeconds(15);
        if (_hotfixShowing || _updateInstallInProgress || _shutdownRequested || _shutdownInProgress || !App.Preferences.Current.ReceiveHotfixes ||
            DateTimeOffset.UtcNow < _hotfixUntil || Root.XamlRoot is not { } root ||
            VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any()) return;
        _hotfixShowing = true;
        try
        {
            var dialog = new ContentDialog { XamlRoot = root, RequestedTheme = Root.ActualTheme,
                Title = UiText.Get("Выпущен хотфикс") + " " + update.Package!.Version,
                Content = new ScrollViewer { MaxHeight = 360, Content = new TextBlock { TextWrapping = TextWrapping.Wrap,
                    Text = string.Join("\n", update.Package.Fixes.Select(note => "- " + note)) + "\n\n" + UiText.Get("Перед установкой сохраните изменения в открытых окнах.") } },
                PrimaryButtonText = UiText.Get("Установить"), CloseButtonText = UiText.Get("Отложить на 5 минут"), DefaultButton = ContentDialogButton.Close };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                if (_pendingHotfix?.Package?.Id != update.Package.Id || !App.Preferences.Current.ReceiveHotfixes) return;
                App.Updates.UsePreparedUpdate(update);
                await InstallUpdateAsync();
            }
            _hotfixUntil = DateTimeOffset.UtcNow.AddMinutes(5);
            if (_hotfixReminder is not null) _hotfixReminder.Interval = TimeSpan.FromMinutes(5);
            try { AtomicJsonFile.Write(HotfixDelayPath, JsonSerializer.Serialize(new HotfixDelay(update.Package.Id, _hotfixUntil))); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            _hotfixUntil = DateTimeOffset.UtcNow.AddSeconds(15);
        }
        finally { _hotfixShowing = false; }
    }
}
