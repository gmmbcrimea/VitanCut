using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;

namespace VitanCut.WinUI.Services;

public sealed record AppNotification(string Title, string Message, DateTime CreatedAt, string? ActionLabel = null, Action? Invoke = null);

public static class NotificationCenter
{
    private static readonly List<AppNotification> HistoryItems = [];
    public static event Action<AppNotification>? Published;
    public static IReadOnlyList<AppNotification> History => HistoryItems.ToArray();

    public static void Publish(string title, string message, string? actionLabel = null, Action? action = null)
    {
        var item = new AppNotification(UiText.Get(title), UiText.Get(message), DateTime.Now, actionLabel, action);
        HistoryItems.Insert(0, item);
        if (HistoryItems.Count > 10) HistoryItems.RemoveAt(HistoryItems.Count - 1);
        Published?.Invoke(item);
    }
}

public sealed class NotificationOverlay : Grid
{
    private readonly Button _historyButton;
    private readonly Border _toast;
    private readonly TextBlock _title;
    private readonly TextBlock _message;
    private readonly Button _action;
    private AppNotification? _current;
    private readonly DispatcherQueueTimer _timer;
    private readonly Flyout _historyFlyout;
    private readonly StackPanel _historyList;
    private Storyboard? _animation;
    private long _animationVersion;

    public NotificationOverlay(Action<FrameworkElement>? shedSnow = null)
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        IsHitTestVisible = true;

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 16, 21, 21)
        };

        _title = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        _message = new TextBlock { Opacity = 0.82, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
        var body = new StackPanel { Spacing = 3 };
        body.Children.Add(_title);
        body.Children.Add(_message);
        _action = new Button { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 5, 0, 0) };
        body.Children.Add(_action);
        _toast = new Border
        {
            Padding = new Thickness(14, 11, 14, 11),
            CornerRadius = new CornerRadius(8),
            Background = (Brush)Application.Current.Resources["FloatingSurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["PanelStrokeBrush"],
            BorderThickness = new Thickness(1),
            Child = body,
            MaxWidth = 390,
            Opacity = 0,
            Visibility = Visibility.Collapsed
        };

        _historyButton = new Button
        {
            Content = new FontIcon { Glyph = "\uEA8F", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 17 },
            Tag = "icon-tool",
            Width = 42,
            Height = 42,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(_historyButton,UiText.Get("Центр уведомлений"));
        AutomationProperties.SetName(_historyButton,UiText.Get("Центр уведомлений"));
        AutomationProperties.SetLiveSetting(_toast, AutomationLiveSetting.Polite);

        _historyList = new StackPanel { Spacing = 10 };
        var presenter = new Style(typeof(FlyoutPresenter));
        presenter.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Microsoft.UI.Colors.Transparent)));
        presenter.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        presenter.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        presenter.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(8)));
        _historyFlyout = new Flyout
        {
            FlyoutPresenterStyle = presenter,
            Placement = FlyoutPlacementMode.TopEdgeAlignedRight,
            ShouldConstrainToRootBounds = true,
            Content = new Border
            {
                Width = 390,
                MaxHeight = 460,
                Padding = new Thickness(16),
                CornerRadius = new CornerRadius(8),
                Background = (Brush)Application.Current.Resources["FloatingSurfaceBrush"],
                BorderBrush = (Brush)Application.Current.Resources["PanelStrokeBrush"],
                BorderThickness = new Thickness(1),
                Child = new ScrollViewer
                {
                    Content = _historyList,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                }
            }
        };
        Controls.RoundedScrollSurface.SetIsEnabled((Border)_historyFlyout.Content, true);
        _historyButton.Click += (_, _) =>
        {
            BuildHistoryList();
            if (_historyFlyout.IsOpen) _historyFlyout.Hide();
            else _historyFlyout.ShowAt(_historyButton);
        };

        stack.Children.Add(_toast);
        stack.Children.Add(_historyButton);
        Children.Add(stack);

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(5);
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => HideToast();
        _shedSnow = shedSnow;
        _action.Click += (_, _) =>
        {
            var invoke = _current?.Invoke;
            _timer.Stop();
            HideToast();
            invoke?.Invoke();
        };
        NotificationCenter.Published += OnPublished;
        Unloaded += (_, _) => NotificationCenter.Published -= OnPublished;
    }

    private void OnPublished(AppNotification item)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _current = item;
            _action.Content = item.ActionLabel is { } label ? UiText.Get(label) : null;
            _action.Visibility = item.Invoke is null ? Visibility.Collapsed : Visibility.Visible;
            _toast.Tag = null;
            _title.Text = item.Title;
            _message.Text = item.Message;
            AutomationProperties.SetName(_toast,item.Title + ". " + item.Message);
            _toast.Visibility = Visibility.Visible;
            FrameworkElementAutomationPeer.FromElement(_toast)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(item.Invoke is null ? 5 : 20);
            AnimateToast(0, 1, null);
            _timer.Start();
        });
    }

    private readonly Action<FrameworkElement>? _shedSnow;

    private void HideToast()
    {
        _toast.Tag = Controls.SeasonalBackground.SnowDismissalTag;
        _shedSnow?.Invoke(_toast);
        AnimateToast(1, 0, () => _toast.Visibility = Visibility.Collapsed);
    }

    private void AnimateToast(double from, double to, Action? completed)
    {
        var version = ++_animationVersion;
        _animation?.Stop();
        if (!App.Preferences.Current.AnimationsEnabled || !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
        {
            _toast.Opacity = to;
            completed?.Invoke();
            return;
        }
        var storyboard = new Storyboard();
        _animation = storyboard;
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = new Duration(InterfaceOptions.Duration(TimeSpan.FromMilliseconds(180), App.Preferences.Current.AnimationSpeed)),
            EnableDependentAnimation = true
        };
        animation.Completed += (_, _) =>
        {
            if (version == _animationVersion) completed?.Invoke();
        };
        Storyboard.SetTarget(animation, _toast);
        Storyboard.SetTargetProperty(animation, "Opacity");
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    private void BuildHistoryList()
    {
        _historyList.Children.Clear();
        var items = NotificationCenter.History;
        if (items.Count == 0)
        {
            _historyList.Children.Add(new TextBlock { Text = UiText.Get("Уведомлений пока нет."), Opacity = 0.8 });
            return;
        }

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var entry = new StackPanel { Spacing = 3 };
            entry.Children.Add(new TextBlock { Text = $"{item.CreatedAt:HH:mm}  {item.Title}", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            entry.Children.Add(new TextBlock { Text = item.Message, TextWrapping = TextWrapping.Wrap, Opacity = 0.82 });
            if (item.Invoke is { } invoke && item.ActionLabel is { } label)
            {
                var button = new Button { Content = UiText.Get(label) };
                button.Click += (_, _) => { _historyFlyout.Hide(); invoke(); };
                entry.Children.Add(button);
            }
            _historyList.Children.Add(entry);
            if (index < items.Count - 1)
                _historyList.Children.Add(new Border { Height = 1, Background = (Brush)Application.Current.Resources["PanelStrokeBrush"] });
        }
    }
}
