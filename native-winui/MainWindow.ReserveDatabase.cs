using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VitanCut.WinUI.Services;
using VitanCut.WinUI.Views;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private void AddReserveSettings()
    {
        var reserve = App.Reserve;
        var enabled = new CheckBox { Content = UiText.Get("Включить резервную базу данных"), IsChecked = reserve.Configuration.Enabled };
        var path = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var choose = new Button { Content = UiText.Get("Выбрать папку") };
        var location = new Grid { ColumnSpacing = 12 };
        location.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        location.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var section = new StackPanel { Spacing = 8 };
        location.Children.Add(path);
        Grid.SetColumn(choose, 1);
        location.Children.Add(choose);
        section.Children.Add(enabled);
        section.Children.Add(location);
        Grid.SetRow(section, 2);
        Grid.SetColumnSpan(section, 2);
        _settingsSurface.DatabaseControlsGrid.Children.Add(section);

        void Refresh()
        {
            path.Text = reserve.Configuration.Directory.Length == 0 ? UiText.Get("Папка не выбрана") : reserve.Configuration.Directory;
            location.Visibility = reserve.Configuration.Enabled ? Visibility.Visible : Visibility.Collapsed;
        }

        void Apply(bool on, string directory)
        {
            reserve.Configure(on, directory);
            Refresh();
        }

        async Task OfferRestartAsync()
        {
            if (!reserve.IsConfigured || enabled.XamlRoot is not { } root) return;
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                RequestedTheme = enabled.ActualTheme,
                Title = UiText.Get("Резервная база настроена"),
                Content = UiText.Get("При следующем запуске данные из выбранной папки будут импортированы. Перед перезапуском сохраните открытые карточки."),
                PrimaryButtonText = UiText.Get("Перезапустить сейчас"),
                CloseButtonText = UiText.Get("Позже"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            App.RestartRequested = true;
            Close();
        }

        async Task ReportFailure(Exception error) =>
            await _dialogs.ShowMessageAsync(UiText.Get("Резервная база данных"), error.Message);

        enabled.Click += async (_, _) =>
        {
            try
            {
                Apply(enabled.IsChecked == true, reserve.Configuration.Directory);
                if (enabled.IsChecked == true) await OfferRestartAsync();
            }
            catch (Exception error) when (ReserveError(error))
            {
                enabled.IsChecked = reserve.Configuration.Enabled;
                Refresh();
                await ReportFailure(error);
            }
        };
        choose.Click += async (_, _) =>
        {
            choose.IsEnabled = false;
            try
            {
                var picker = new FolderPicker();
                picker.FileTypeFilter.Add("*");
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle((Window?)_settingsWindow ?? this));
                if (await picker.PickSingleFolderAsync() is { } folder && reserve.Configuration.Enabled)
                {
                    if (string.Equals(reserve.Configuration.Directory, folder.Path, StringComparison.OrdinalIgnoreCase)) return;
                    Apply(true, folder.Path);
                    await OfferRestartAsync();
                }
            }
            catch (Exception error) when (ReserveError(error)) { await ReportFailure(error); }
            finally { choose.IsEnabled = true; }
        };
        Refresh();
    }

    private static bool ReserveError(Exception error) => error is IOException or UnauthorizedAccessException or
        JsonException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException;

    private async Task SaveReserveOnExitAsync(CloudPublishWindow window)
    {
        var reserve = App.Reserve;
        try
        {
            window.ShowReserveState("Проверяем резервную базу", "Облако недоступно. Проверяем дату снимка и занятость резервной базы.", syncing: true);
            await Task.Delay(150);
            while (!reserve.TryAcquire())
            {
                window.ShowReserveState("Резервная база занята", "Другой компьютер работает с резервной базой. Можно подождать или оставить изменения на этом ПК.");
                var choice = await window.ChooseReserveActionAsync("Подождать", "Сохранить на ПК");
                if (choice != 0)
                {
                    reserve.MarkPending();
                    window.Complete(false, "Изменения сохранены на этом ПК. Проверим резервную базу при следующем запуске.");
                    await Task.Delay(1600);
                    return;
                }
                window.ShowReserveState("Проверяем резервную базу", "Ждём освобождения резервной базы…", syncing: true);
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    await Task.Delay(1000);
                    if (reserve.TryAcquire()) break;
                }
            }

            var savedAt = await reserve.UpdateAsync(App.State, async conflict =>
            {
                window.ShowReserveState("Найдены конфликтующие изменения",
                    $"{conflict.DisplayName}\nНа этом ПК: {DescribeReserveVersion(conflict.Local)}\nВ резервной базе: {DescribeReserveVersion(conflict.Remote)}");
                return (await window.ChooseReserveActionAsync("Версия на ПК", "Из резервной базы", "Отложить")) switch
                {
                    0 => true, 1 => false, _ => null
                };
            });

            if (savedAt is { } time)
                window.ShowReserveState("Резервная база обновлена", $"Изменения сохранены. Дата снимка: {time.ToLocalTime():g}.", success: true);
            else
            {
                reserve.MarkPending();
                window.Complete(false, "Объединение отложено. Изменения сохранены на этом ПК.");
            }
        }
        catch (Exception error) when (ReserveError(error))
        {
            try { reserve.MarkPending(); } catch (Exception pendingError) when (ReserveError(pendingError)) { }
            window.ShowReserveState("Не удалось обновить резервную базу", $"{error.Message}\nИзменения остались на этом ПК.");
        }
        await Task.Delay(2400);
    }

    private static string DescribeReserveVersion(CloudEntity? entity)
    {
        if (entity is null) return UiText.Get("Запись удалена");
        using var document = JsonDocument.Parse(entity.Payload);
        var item = document.RootElement;
        if (item.ValueKind == JsonValueKind.Object)
        {
            if (item.TryGetProperty("material", out var material)) item = material;
            else if (item.TryGetProperty("product", out var product)) item = product;
            if (item.TryGetProperty("name", out var name))
            {
                if (item.TryGetProperty("cost", out var cost) && cost.TryGetDouble(out var value))
                    return $"{name.GetString()} · {Calculator.Money(value)}";
                if (item.TryGetProperty("updatedAt", out var updated) && updated.TryGetDateTimeOffset(out var when))
                    return $"{name.GetString()} · {when.ToLocalTime():g}";
                return name.GetString() ?? entity.Key.Id;
            }
        }
        return entity.Key.Id;
    }
}
