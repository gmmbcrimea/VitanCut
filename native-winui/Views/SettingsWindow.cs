using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Hosting;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI.Views;

public sealed class SettingsWindow : Window
{
    public sealed record Section(string Id, string Title, Symbol Icon, FrameworkElement Content);
    private readonly Grid _root = new();
    private readonly Border _sidebar = new();
    private readonly Border _detailSurface = new();
    private readonly ListView _navigation = new() { SelectionMode = ListViewSelectionMode.Single,
        IsItemClickEnabled = false, Margin = new Thickness(6, 8, 6, 8) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBlock _heading = new() { FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly IReadOnlyList<Section> _sections;
    private bool _closing;
    public bool IsActive { get; private set; }
    public XamlRoot? DialogRoot => _root.XamlRoot;
    internal void ShowSection(string id)
    {
        for (var index = 0; index < _sections.Count; index++)
            if (_sections[index].Id == id) { _navigation.SelectedIndex = index; return; }
    }

    public SettingsWindow(Window owner, IReadOnlyList<Section> sections, Action save, Func<bool> undo)
    {
        Title = UiText.Get("Настройки");
        UndoKeys.Attach(_root, undo);
        _sections = sections;
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _sidebar.Child = _navigation;
        _sidebar.Style = (Style)Application.Current.Resources["SettingsSectionStyle"];
        _sidebar.Padding = new Thickness(0);
        _sidebar.Margin = new Thickness(12, 0, 0, 24);
        Grid.SetRow(_sidebar, 1);
        _root.Children.Add(_sidebar);
        var header = new Grid { Padding = new Thickness(24, 14, 24, 14), ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_heading);
        var commit = new Button { Content = new FontIcon { Glyph = "\uE74E", FontFamily = new FontFamily("Segoe Fluent Icons") },
            Width = 36, Height = 36, MinWidth = 0, Padding = new Thickness(6), VerticalAlignment = VerticalAlignment.Center };
        ToolTipService.SetToolTip(commit, UiText.Get("Сохранить"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(commit, UiText.Get("Сохранить"));
        commit.Click += (_, _) => save();
        Grid.SetColumn(commit, 1);
        header.Children.Add(commit);
        Grid.SetColumn(header, 1);
        _root.Children.Add(header);
        _detailSurface.Style = (Style)Application.Current.Resources["SettingsSectionStyle"];
        _detailSurface.Margin = new Thickness(24, 0, 24, 24);
        _detailSurface.Child = _scroll;
        Grid.SetRow(_detailSurface, 1);
        Grid.SetColumn(_detailSurface, 1);
        _root.Children.Add(_detailSurface);
        foreach (var section in sections)
        {
            // The viewport owns the frame; section borders must not scroll with the content.
            var frames = section.Content is Border border ? new[] { border }
                : section.Content is Panel panel ? panel.Children.OfType<Border>().ToArray() : [];
            foreach (var frame in frames)
            {
                frame.BorderThickness = new Thickness(0);
                frame.CornerRadius = new CornerRadius(0);
                if (frame.Style is not null)
                    frame.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            }
            var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(6, 8, 6, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new SymbolIcon(section.Icon) { Width = 20, Height = 20 });
            var label = new TextBlock { Text = UiText.Get(section.Title), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            _navigation.Items.Add(new ListViewItem { Tag = section.Id, Content = row,
                Style = (Style)Application.Current.Resources["SettingsNavigationItemStyle"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch });
        }
        _navigation.SelectionChanged += (_, _) => SelectSection();
        Content = _root;
        Activated += (_, args) => IsActive = args.WindowActivationState != WindowActivationState.Deactivated;
        AppWindow.Closing += (_, _) =>
        {
            _closing = true;
            save();
            _scroll.Content = null;
        };
        Closed += (_, _) => { _closing = true; _scroll.Content = null; };
        _navigation.SelectedIndex = 0;
        RefreshAppearance();
        var scale = (owner.Content as FrameworkElement)?.XamlRoot?.RasterizationScale ?? 1;
        var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(owner.AppWindow.Id,
            Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(900 * scale), area.Width - 32);
        var height = Math.Min((int)(720 * scale), area.Height - 32);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            Math.Clamp(owner.AppWindow.Position.X + (owner.AppWindow.Size.Width - width) / 2, area.X, area.X + area.Width - width),
            Math.Clamp(owner.AppWindow.Position.Y + (owner.AppWindow.Size.Height - height) / 2, area.Y, area.Y + area.Height - height), width, height));
    }

#if VITANCUT_SETTINGS_CHECKS
    internal bool HasSingleHighlightForReview()
    {
        _navigation.UpdateLayout();
        var highlights = 0;
        for (var index = 0; index < _navigation.Items.Count; index++)
        {
            var item = (ListViewItem)_navigation.Items[index];
            item.ApplyTemplate();
            if (VisualTreeHelper.GetChildrenCount(item) == 0 || VisualTreeHelper.GetChild(item, 0) is not Border surface) return false;
            var painted = surface.Background is SolidColorBrush brush && brush.Color.A > 0;
            if (painted) highlights++;
            if (painted != (index == _navigation.SelectedIndex)) return false;
        }
        return highlights == 1;
    }

    internal bool ColumnsAlignForReview()
    {
        _root.UpdateLayout();
        var left = _sidebar.TransformToVisual(_root).TransformBounds(new Windows.Foundation.Rect(0, 0, _sidebar.ActualWidth, _sidebar.ActualHeight));
        var right = _detailSurface.TransformToVisual(_root).TransformBounds(new Windows.Foundation.Rect(0, 0, _detailSurface.ActualWidth, _detailSurface.ActualHeight));
        return Math.Abs(left.Top - right.Top) < .5 && Math.Abs(left.Bottom - right.Bottom) < .5;
    }

    internal bool ScrollToBottomForReview()
    {
        _scroll.UpdateLayout();
        _scroll.ChangeView(null, _scroll.ScrollableHeight, null, true);
        return _scroll.ScrollableHeight > 0 && ElementCompositionPreview.GetElementVisual(_detailSurface).Clip is Microsoft.UI.Composition.CompositionGeometricClip;
    }
#endif

    private void SelectSection()
    {
        if (_navigation.SelectedIndex < 0) return;
        _scroll.Content = null;
        var section = _sections[_navigation.SelectedIndex];
        section.Content.Visibility = Visibility.Visible;
        _scroll.Content = section.Content;
        _heading.Text = UiText.Get(section.Title);
        _scroll.ChangeView(null, 0, null, true);
        ThemeService.ApplyLayout(section.Content, App.Preferences.Current);
        UiLocalization.Apply(section.Content);
        RefreshNavigation();
    }

    public void RefreshAppearance()
    {
        if (_closing) return;
        App.Preferences.Apply(this);
        if (Content is FrameworkElement outer) _root.RequestedTheme = outer.RequestedTheme;
        _root.Background = (Brush)Application.Current.Resources["PanelSurfaceBrush"];
        _sidebar.Background = (Brush)Application.Current.Resources["SectionSurfaceBrush"];
        _sidebar.BorderBrush = (Brush)Application.Current.Resources["PanelStrokeBrush"];
        _heading.Foreground = (Brush)Application.Current.Resources["AppTextBrush"];
        RefreshNavigation();
    }

    private void RefreshNavigation()
    {
        for (var index = 0; index < _navigation.Items.Count; index++)
        {
            var item = (ListViewItem)_navigation.Items[index];
            var selected = index == _navigation.SelectedIndex;
            item.Background = selected ? (Brush)Application.Current.Resources["AppAccentBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var foreground = (Brush)Application.Current.Resources[selected ? "AppOnAccentBrush" : "AppTextBrush"];
            if (item.Content is Grid row)
                foreach (var child in row.Children)
                {
                    if (child is TextBlock text) text.Foreground = foreground;
                    if (child is SymbolIcon icon) icon.Foreground = foreground;
                }
        }
    }
}
