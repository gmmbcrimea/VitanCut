using VitanCut.WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.UI;

namespace VitanCut.WinUI.Views;

public sealed partial class CloudPublishWindow : Window
{
    internal bool PreventUserClose { get; set; }

    public CloudPublishWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.Closing += (_, args) =>
        {
            if (PreventUserClose) args.Cancel = true;
        };
        App.Preferences.Apply(this);
        AppWindow.Resize(new SizeInt32(520, 290));
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
        }
    }

    public void Complete(bool succeeded, string message)
    {
        ReserveActions.Visibility = Visibility.Collapsed;
        Progress.Visibility = Visibility.Visible;
        Progress.IsIndeterminate = false;
        Progress.Value = 100;
        StatusIcon.Glyph = succeeded ? "\uE73E" : "\uE783";
        StatusIcon.Foreground = new SolidColorBrush(succeeded
            ? Color.FromArgb(255, 62, 207, 142)
            : Color.FromArgb(255, 242, 192, 108));
        Progress.Foreground = StatusIcon.Foreground;
        TitleText.Text = succeeded ? UiText.Get("Данные сохранены в облаке") : UiText.Get("Данные сохранены на ПК");
        StatusText.Text = UiText.Get(message);
    }

    internal void ShowReserveState(string title, string message, bool syncing = false, bool success = false)
    {
        TitleText.Text = UiText.Get(title);
        StatusText.Text = UiText.Get(message);
        StatusIcon.Glyph = syncing ? "\uE895" : success ? "\uE73E" : "\uE783";
        StatusIcon.Foreground = (Brush)Application.Current.Resources[syncing ? "AppAccentBrush" : success ? "UiSuccessBrush" : "UiWarningTextBrush"];
        ReserveActions.Visibility = Visibility.Collapsed;
        Progress.Foreground = StatusIcon.Foreground;
        Progress.IsIndeterminate = syncing;
        Progress.Value = success ? 100 : 0;
        Progress.Visibility = syncing || success ? Visibility.Visible : Visibility.Collapsed;
    }

    internal async Task<int> ChooseReserveActionAsync(params string[] labels)
    {
        var decision = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Closing(Microsoft.UI.Windowing.AppWindow _, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
        {
            args.Cancel = true;
            decision.TrySetResult(-1);
        }
        ReserveActions.Children.Clear();
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var button = new Button { Content = UiText.Get(labels[index]) };
            button.Click += (_, _) => decision.TrySetResult(index);
            ReserveActions.Children.Add(button);
        }
        AppWindow.Closing += Closing;
        ReserveActions.Visibility = Visibility.Visible;
        try { return await decision.Task; }
        finally
        {
            AppWindow.Closing -= Closing;
            ReserveActions.Visibility = Visibility.Collapsed;
            ReserveActions.Children.Clear();
        }
    }

#if VITANCUT_RESERVE_CHECKS
    internal string ReviewStatus => TitleText.Text;
    internal bool ReviewHasActions => ReserveActions.Visibility == Visibility.Visible;
    internal void InvokeReviewAction(int index)
    {
        var peer = new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer((Button)ReserveActions.Children[index]);
        ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)peer).Invoke();
    }
#endif

#if VITANCUT_SYNC_WINDOW_REVIEW
    internal int ShowReserveReview(string mode)
    {
        var (index, title, text, glyph, buttons) = mode switch
        {
            "reserve-check" => (0, "Проверяем резервную базу", "Облако недоступно. Проверяем дату снимка и занятость резервной базы.", "\uE895", Array.Empty<string>()),
            "reserve-busy" => (1, "Резервная база занята", "Другой компьютер работает с резервной базой. Можно подождать или оставить изменения на этом ПК.", "\uE783", new[] { "Подождать", "Сохранить на ПК" }),
            "reserve-conflict" => (2, "Найдены конфликтующие изменения", "Материал «ЛДСП Дуб» изменён на обоих компьютерах. На этом ПК: 1 240 ₽/м². В резервной базе: 1 350 ₽/м².", "\uE783", new[] { "Версия на ПК", "Из резервной базы" }),
            "reserve-saved" => (3, "Резервная база обновлена", "Изменения объединены и сохранены. Дата снимка: 18.12.2026, 14:30 (демо).", "\uE73E", Array.Empty<string>()),
            _ => (4, "Не удалось обновить резервную базу", "Папка недоступна. Изменения остались на этом ПК. Приложение повторит попытку при следующем запуске.", "\uE783", Array.Empty<string>())
        };
        Title = title;
        TitleText.Text = title;
        StatusText.Text = text;
        StatusIcon.Glyph = glyph;
        if (index != 0)
        {
            StatusIcon.Foreground = (Brush)Application.Current.Resources[index == 3 ? "UiSuccessBrush" : "UiWarningTextBrush"];
            Progress.IsIndeterminate = false;
            Progress.Value = 100;
            Progress.Foreground = StatusIcon.Foreground;
            if (index != 3) Progress.Visibility = Visibility.Collapsed;
        }
        if (buttons.Length > 0)
        {
            foreach (var label in buttons)
                ReserveActions.Children.Add(new Button { Content = label });
            ReserveActions.Visibility = Visibility.Visible;
        }
        return index;
    }
#endif
}
