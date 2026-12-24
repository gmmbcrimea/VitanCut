using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Controls;
using Windows.UI.ViewManagement;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private AmbientBackground? _ambientBackground;
    private bool _mainBackgroundActive = true;
    private void QueueBackgroundActivity() => DispatcherQueue.TryEnqueue(() =>
        _ambientBackground?.SetActive(_mainBackgroundActive || _settingsWindow?.IsActive == true || _winterPanelActive));

    private bool _winterPanelActive = false;
#if VITANCUT_SEASON_PREVIEW
    internal void OpenWinterControls()
    {
        App.Preferences.SetAcrylicBackgroundEnabled(true);
        App.Preferences.SetAnimationsEnabled(true);
        App.Preferences.SetBackgroundMotion("season");
        ApplyBackgroundMotion(true);
        for (int i = 0; i < 4 && _ambientBackground!.DisplayedSeason != "winter"; i++)
            _ambientBackground.CycleSeason(1);
        var buttons = new StackPanel { Padding = new Thickness(12), Spacing = 6 };
        var panel = new Window { Title = "Зимние события", Content = buttons };
        void Add(string label, SeasonalBackground.Scene scene, bool forceFall = false)
        {
            var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Click += (_, _) => _ambientBackground!.PreviewWinter(scene, forceFall);
            buttons.Children.Add(button);
        }
        Add("Бульдозер", SeasonalBackground.Scene.Plow);
        Add("Человек с санками", SeasonalBackground.Scene.Sled);
        Add("Порыв ветра", SeasonalBackground.Scene.Wind);
        Add("Человек с ёлкой", SeasonalBackground.Scene.Tree);
        Add("Падение с ёлкой", SeasonalBackground.Scene.Tree, forceFall: true);
        Add("Собака", SeasonalBackground.Scene.Dog);
        Add("Догонялки", SeasonalBackground.Scene.Chase);
        panel.Activated += (_, args) =>
        {
            _winterPanelActive = args.WindowActivationState != WindowActivationState.Deactivated;
            QueueBackgroundActivity();
        };
        bool open = true;
        panel.Closed += (_, _) => { open = false; _winterPanelActive = false; QueueBackgroundActivity(); };
        Closed += (_, _) => { if (open) panel.Close(); };
        panel.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(280, 385));
        panel.Activate();
    }
#endif

    internal void ApplyBackgroundMotion(bool acrylic)
    {
        if (_ambientBackground is null)
        {
            _ambientBackground = new AmbientBackground();
            _ambientBackground.SeasonChanged += ApplyMainAccent;
            Root.AddHandler(UIElement.PointerMovedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
            {
                if (!_mainBackgroundActive || _ambientBackground.Decorations.Visibility != Visibility.Visible) return;
                var pointer = args.GetCurrentPoint(Root);
                if (pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse)
                    _ambientBackground.SeasonalScene?.BrushSnow(pointer.Position);
            }), true);
            Root.PointerExited += (_, _) => _ambientBackground.SeasonalScene?.ResetSnowBrush();
#if VITANCUT_SEASON_PREVIEW || VITANCUT_BACKGROUND_CHECKS
            if (App.Paths.IsDevelopment)
            {
                Root.PreviewKeyDown += (_, args) =>
                {
                    if (args.Key is not (Windows.System.VirtualKey.F5 or Windows.System.VirtualKey.F6) || args.KeyStatus.WasKeyDown) return;
                    args.Handled = _ambientBackground.CycleSeason(args.Key == Windows.System.VirtualKey.F5 ? -1 : 1);
                };
            }
#endif
            Grid.SetRowSpan(_ambientBackground.Surface, Math.Max(1, Root.RowDefinitions.Count));
            Grid.SetColumnSpan(_ambientBackground.Surface, Math.Max(1, Root.ColumnDefinitions.Count));
            // Draw behind all content. Opaque section brushes naturally mask this layer.
            Root.Children.Insert(0, _ambientBackground.Surface);
            Grid.SetRowSpan(_ambientBackground.Decorations, Math.Max(1, Root.RowDefinitions.Count));
            Grid.SetColumnSpan(_ambientBackground.Decorations, Math.Max(1, Root.ColumnDefinitions.Count));
            Root.Children.Add(_ambientBackground.Decorations);
            Activated += (_, args) =>
            {
                _mainBackgroundActive = args.WindowActivationState != WindowActivationState.Deactivated;
                if (!_mainBackgroundActive) _ambientBackground.SeasonalScene?.ResetSnowBrush();
                QueueBackgroundActivity();
            };
            Closed += (_, _) => _ambientBackground.Dispose();
        }
        var preferences = App.Preferences.Current;
        var allowed = acrylic && preferences.AnimationsEnabled && new UISettings().AnimationsEnabled;
        var accent = ((SolidColorBrush)Application.Current.Resources["AppAccentBrush"]).Color;
        _ambientBackground.Apply(allowed ? preferences.BackgroundMotion : "off", accent, Root.ActualTheme == ElementTheme.Dark,
            Services.InterfaceOptions.Speed(preferences.AnimationSpeed));
        ApplyMainAccent();
    }

    internal SolidColorBrush MainAccent => (SolidColorBrush)Root.Resources["MainAccent"];
    private bool _seasonAccent;
    private Style MainActionStyle => (Style)(_seasonAccent ? Root.Resources["SeasonAccentButtonStyle"] : Application.Current.Resources["AccentButtonStyle"]);

    private void ApplyMainAccent()
    {
        var spring = _ambientBackground?.SeasonalScene?.Meadow != null;
        _seasonAccent = spring || _ambientBackground?.Decorations.Visibility == Visibility.Visible;
        var app = Application.Current.Resources;
        var accent = spring ? Windows.UI.Color.FromArgb(255, 104, 217, 115)
            : _seasonAccent ? Microsoft.UI.Colors.White : ((SolidColorBrush)app["AppAccentBrush"]).Color;
        MainAccent.Color = accent;
        var contrast = !_seasonAccent ? null : new SolidColorBrush(Root.ActualTheme == ElementTheme.Dark
            ? Windows.UI.Color.FromArgb(158, 19, 30, 42) : Windows.UI.Color.FromArgb(165, 250, 252, 255));
        BrandStrip.Background = MainTabs.Background = contrast;
        BrandStrip.Padding = _seasonAccent ? new Thickness(6, 2, 6, 2) : new Thickness(0);
        if (_seasonAccent) SettingsTabButton.Background = contrast;
        else SettingsTabButton.ClearValue(Control.BackgroundProperty);
        ((SolidColorBrush)Root.Resources["MainOnAccent"]).Color = _seasonAccent ? Microsoft.UI.Colors.Black : ((SolidColorBrush)app["AppOnAccentBrush"]).Color;
        foreach (var key in new[] { "ListViewItemSelectionIndicatorBrush", "ListViewItemSelectionIndicatorPointerOverBrush",
            "ListViewItemSelectionIndicatorPressedBrush", "ComboBoxItemSelectionIndicatorBrush", "TextControlBorderBrushFocused",
            "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed",
            "CheckBoxCheckBackgroundStrokeChecked", "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed" })
            ((SolidColorBrush)Root.Resources[key]).Color = accent;
        foreach (var key in new[] { "ListViewItemBackgroundSelected", "ListViewItemBackgroundSelectedPointerOver", "ListViewItemBackgroundSelectedPressed" })
            ((SolidColorBrush)Root.Resources[key]).Color = Windows.UI.Color.FromArgb(38, accent.R, accent.G, accent.B);
        MetricTotalCard.Background = (Brush)(_seasonAccent ? Root.Resources["MainAccent"] : app["AccentSurfaceBrush"]);
        foreach (var button in new[] { CreateProjectButton, AddCustomerButton, CreateCatalogGroupButton, AddCatalogProductButton, AddMaterialButton })
            button.Style = MainActionStyle;
        foreach (var button in new[] { ProjectAddProductButton, ProjectCutButton })
            if (button.Style == (Style)app["AccentButtonStyle"] || button.Style == (Style)Root.Resources["MainAccentButtonStyle"] ||
                button.Style == (Style)Root.Resources["SeasonAccentButtonStyle"])
                button.Style = MainActionStyle;
        ApplyNavigationAccent();
        AccentSelector.IsEnabled = !_seasonAccent;
        _settingsSurface.SeasonAccentLock.Visibility = _seasonAccent ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyNavigationAccent()
    {
        foreach (var button in new[] { ProjectsTabButton, CustomersTabButton, MaterialsTabButton, CatalogTabButton })
        {
            var seasonSelected = _seasonAccent && button.Style == (Style)Application.Current.Resources["AccentTopNavButtonStyle"];
            button.RequestedTheme = seasonSelected ? ElementTheme.Light : ElementTheme.Default;
            if (seasonSelected)
            {
                button.Background = MainAccent;
                button.Foreground = (Brush)Root.Resources["MainOnAccent"];
            }
            else
            {
                button.ClearValue(Control.BackgroundProperty);
                button.ClearValue(Control.ForegroundProperty);
            }

            // WinUI's presenter may override inherited foreground during a state change.
            if (button.Content is not StackPanel content) continue;
            foreach (var child in content.Children)
            {
                var property = child switch
                {
                    SymbolIcon => IconElement.ForegroundProperty,
                    TextBlock => TextBlock.ForegroundProperty,
                    _ => null
                };
                if (property is null) continue;
                if (seasonSelected) child.SetValue(property, button.Foreground);
                else child.ClearValue(property);
            }
        }
    }

    private void BackgroundMotionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loadingSettings || _settingsSurface.BackgroundMotionBox.SelectedItem is not ComboBoxItem item) return;
        if (Equals(item.Tag, "season")) App.Preferences.EnableSeason();
        else App.Preferences.SetBackgroundMotion(item.Tag?.ToString() ?? "off");
        AcrylicBackgroundSwitch.IsOn = App.Preferences.Current.AcrylicBackgroundEnabled;
        RefreshAppearanceControlStates();
        App.Preferences.Apply(this);
    }
}
