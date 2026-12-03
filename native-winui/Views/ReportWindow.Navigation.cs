using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace VitanCut.WinUI.Views;

public sealed partial class ReportWindow
{
    private double _mapZoom = 1;
    private bool _manualMapZoom;
    private double _manualMapScale;
    private int _centerMapFrames;

    private void RequestMapCenter()
    {
        if (_cutClosed) return;
        if (_centerMapFrames == 0) CompositionTarget.Rendering += CenterMapFrame;
        _centerMapFrames = 3;
    }

    private void CenterMapFrame(object? sender, object args)
    {
        if (!_cutClosed) ReportScroll.ChangeView(ReportScroll.ScrollableWidth / 2, null, null, true);
        if (_cutClosed || --_centerMapFrames <= 0)
        {
            _centerMapFrames = 0;
            CompositionTarget.Rendering -= CenterMapFrame;
        }
    }
    private int _mapSheetIndex;
    private bool _syncingNavigation;
    private readonly ComboBox _sheetJump = new() { MinWidth = 160 };
    private readonly TextBlock _sheetFill = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _placementStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _showUnplacedMap = new() { Content = "Показать детали" };
    private CommandBar? _mapCommands;
    private AppBarToggleButton? _cutLayerCommand;
    private AppBarToggleButton? _remainderLayerCommand;
    private InteractiveSheet? CurrentMapSheet => _interactiveSheets.ElementAtOrDefault(_mapSheetIndex);

    private void InitializeMapNavigation()
    {
        MapNavigation.Visibility = Visibility.Visible;
        ReportScroll.HorizontalScrollMode = ScrollMode.Enabled;
        ReportScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        _mapCommands = new CommandBar { IsDynamicOverflowEnabled = true, DefaultLabelPosition = CommandBarDefaultLabelPosition.Collapsed,
            ClosedDisplayMode = AppBarClosedDisplayMode.Compact, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        AppBarButton Command(string glyph, string tip, int overflowOrder, Action run)
        {
            var button = new AppBarButton { Icon = MapIcon(glyph), Label = tip, DynamicOverflowOrder = overflowOrder };
            void Size() { button.Width = button.IsInOverflow ? double.NaN : 40; button.MinWidth = button.IsInOverflow ? 0 : 40; }
            button.RegisterPropertyChangedCallback(AppBarButton.IsInOverflowProperty, (_, _) => Size()); Size();
            ToolTipService.SetToolTip(button, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, tip);
            button.Click += (_, _) => run(); return button;
        }
        _mapCommands.PrimaryCommands.Add(Command("\uE76B", "Предыдущий лист", 0, () => GoToMapSheet(_mapSheetIndex - 1)));
        _sheetJump.MinWidth = 140;
        _mapCommands.PrimaryCommands.Add(new AppBarElementContainer { Content = _sheetJump, DynamicOverflowOrder = 0, VerticalContentAlignment = VerticalAlignment.Center });
        _mapCommands.PrimaryCommands.Add(Command("\uE76C", "Следующий лист", 0, () => GoToMapSheet(_mapSheetIndex + 1)));
        _sheetFill.Margin = new Thickness(8, 0, 8, 0);
        _mapCommands.PrimaryCommands.Add(new AppBarElementContainer { Content = _sheetFill, DynamicOverflowOrder = 8, VerticalContentAlignment = VerticalAlignment.Center });
        _mapCommands.PrimaryCommands.Add(Command("\uE9A6", "Вписать карту", 5, () => ZoomMap(1, automatic: true)));
        _mapCommands.PrimaryCommands.Add(Command("\uE71F", "Уменьшить карту", 6, () => ZoomMap(_mapZoom / 1.25)));
        _mapCommands.PrimaryCommands.Add(Command("\uE8A3", "Увеличить карту", 6, () => ZoomMap(_mapZoom * 1.25)));
        AppBarToggleButton Layer(string glyph, string label, Microsoft.UI.Xaml.Controls.Primitives.ToggleButton original)
        {
            var command = new AppBarToggleButton { Icon = MapIcon(glyph), Label = label, DynamicOverflowOrder = 7, IsChecked = original.IsChecked };
            void Size() { command.Width = command.IsInOverflow ? double.NaN : 40; command.MinWidth = command.IsInOverflow ? 0 : 40; }
            command.RegisterPropertyChangedCallback(AppBarToggleButton.IsInOverflowProperty, (_, _) => Size()); Size();
            command.Checked += (_, _) => { if (original.IsChecked != true) original.IsChecked = true; };
            command.Unchecked += (_, _) => { if (original.IsChecked != false) original.IsChecked = false; };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(command, label);
            _mapCommands.PrimaryCommands.Add(command);
            return command;
        }
        _cutLayerCommand = Layer("\uE8C6", "Линии реза", CutLinesSwitch);
        _remainderLayerCommand = Layer("\uE71D", "Полезные остатки", RemaindersButton);
        var export = Command("\uEDE1", "Экспорт PDF / Excel", 2, () => { });
        var formats = new MenuFlyout();
        foreach (var format in new[] { "pdf", "xlsx" })
        {
            var item = new MenuFlyoutItem { Text = format == "pdf" ? "PDF" : "Excel" };
            item.Click += async (_, _) => await ExportReportAsync(format); formats.Items.Add(item);
        }
        export.Flyout = formats;
        _mapCommands.PrimaryCommands.Add(export);
        _mapCommands.PrimaryCommands.Add(Command("\uE749", "Печать", 3, () => PrintReportClick(this, new RoutedEventArgs())));
        SaveReportButton.Visibility = PrintReportButton.Visibility = Visibility.Collapsed;
        CutLinesSwitch.Visibility = RemaindersButton.Visibility = Visibility.Collapsed;
        var status = new Grid { ColumnSpacing = 8 };
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _placementStatus.VerticalAlignment = VerticalAlignment.Center;
        status.Children.Add(_placementStatus);
        Grid.SetColumn(_showUnplacedMap, 1); status.Children.Add(_showUnplacedMap);
        _showUnplacedMap.Click += ShowUnplacedClick;
        _mapCommands.PrimaryCommands.Add(new AppBarElementContainer { Content = status, DynamicOverflowOrder = 1, VerticalContentAlignment = VerticalAlignment.Center });
        MapNavigationContent.Children.Add(_mapCommands);
        _sheetJump.SelectionChanged += (_, _) => { if (!_syncingNavigation) GoToMapSheet(_sheetJump.SelectedIndex); };
        ReportScroll.ViewChanged += (_, _) => UpdateVisibleMapSheet(); RefreshMapNavigation();
    }

    private static FontIcon MapIcon(string glyph) => new() { Glyph = glyph, FontFamily = new FontFamily("Segoe Fluent Icons") };

    private void ZoomMap(double zoom, bool automatic = false)
    {
        var next = Math.Clamp(zoom, .25, 4);
        if (!automatic && CurrentMapSheet is { } sheet)
            _manualMapScale = sheet.Host.Width / sheet.Width * next / _mapZoom;
        _manualMapZoom = !automatic;
        _mapZoom = automatic ? 1 : next;
        SizeSheetViews();
        CurrentMapSheet?.Host.StartBringIntoView(new BringIntoViewOptions { HorizontalAlignmentRatio = .5 });
    }

    private void GoToMapSheet(int index)
    {
        if (_interactiveSheets.Count == 0) return;
        _mapSheetIndex = Math.Clamp(index, 0, _interactiveSheets.Count - 1);
        RefreshMapParts(); RefreshMapNavigation(); PaintSelection();
        CurrentMapSheet?.Host.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true, VerticalAlignmentRatio = 0, HorizontalAlignmentRatio = .5 });
    }

    private void UpdateVisibleMapSheet()
    {
        if (_interactiveSheets.Count == 0 || !ReportScroll.IsLoaded) return;
        var nearest = _interactiveSheets.Select((sheet, index) => new { index,
            Bounds = sheet.Host.TransformToVisual(ReportScroll).TransformBounds(new Windows.Foundation.Rect(0, 0, sheet.Host.ActualWidth, sheet.Host.ActualHeight)) })
            .OrderByDescending(item => Math.Max(0, Math.Min(item.Bounds.Bottom, ReportScroll.ActualHeight) - Math.Max(0, item.Bounds.Top))).First();
        if (nearest.index == _mapSheetIndex) return;
        _mapSheetIndex = nearest.index; RefreshMapParts(); RefreshMapNavigation(); PaintSelection();
    }

    private void RefreshMapNavigation()
    {
        _mapSheetIndex = Math.Clamp(_mapSheetIndex, 0, Math.Max(0, _interactiveSheets.Count - 1));
        _syncingNavigation = true; _sheetJump.Items.Clear();
        for (var i = 0; i < _interactiveSheets.Count; i++) _sheetJump.Items.Add($"Лист {i + 1} из {_interactiveSheets.Count}");
        _sheetJump.SelectedIndex = _interactiveSheets.Count > 0 ? _mapSheetIndex : -1;
        _sheetJump.IsEnabled = _interactiveSheets.Count > 0; _syncingNavigation = false;
        var sheet = CurrentMapSheet;
        _sheetFill.Text = sheet is null ? "Нет листов" : $"Заполнение: {sheet.Efficiency * 100:0}%";
        _placementStatus.Text = _cutReport?.Unplaced.Count > 0 ? $"Не размещено: {_cutReport.Unplaced.Count}" : "Все детали размещены";
        _showUnplacedMap.Visibility = _cutReport?.Unplaced.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (MapNavigation.Visibility == Visibility.Visible) UnplacedWarning.Visibility = Visibility.Collapsed;
        _placementStatus.Foreground = (Brush)Application.Current.Resources[_cutReport?.Unplaced.Count > 0 ? "UiWarningTextBrush" : "AppTextBrush"];
        CutLinesSwitch.Content = "Линии реза: " + (CutLinesSwitch.IsChecked == true ? "вкл." : "выкл.");
        RemaindersButton.Content = "Полезные остатки: " + (RemaindersButton.IsChecked == true ? "вкл." : "выкл.");
        if (_cutLayerCommand is not null)
        {
            _cutLayerCommand.IsChecked = CutLinesSwitch.IsChecked;
            _cutLayerCommand.Label = CutLinesSwitch.Content.ToString();
            ToolTipService.SetToolTip(_cutLayerCommand, CutLinesSwitch.Content);
        }
        if (_remainderLayerCommand is not null)
        {
            _remainderLayerCommand.IsChecked = RemaindersButton.IsChecked;
            _remainderLayerCommand.Label = RemaindersButton.Content.ToString();
            ToolTipService.SetToolTip(_remainderLayerCommand, RemaindersButton.Content);
        }
    }

    private void RefreshMapParts()
    {
        _syncingAccessibleSelection = true;
        try
        {
            AccessibleCutParts.ItemsSource = CurrentMapSheet?.Parts.GroupBy(part => (part.ProductId, part.DetailId, part.Placement.DisplayNumber))
                .OrderBy(group => group.Key.DisplayNumber).Select(group =>
                {
                    var first = group.First();
                    return new AccessibleCutPart(first.InstanceId,
                        $"№ {first.Placement.DisplayNumber} · {first.Placement.ProductName} · {first.Placement.DetailName} · {N(first.BaseLength)} × {N(first.BaseWidth)} мм · {group.Count()} шт.",
                        group.Select(part => part.InstanceId).ToHashSet());
                }).ToList();
        }
        finally { _syncingAccessibleSelection = false; }
    }

    private void SelectMapPosition(CutPartView part, bool wholePosition = false)
    {
        _mapSheetIndex = _interactiveSheets.IndexOf(part.Sheet); RefreshMapParts(); RefreshMapNavigation(); _selected.Clear();
        if (wholePosition)
            _selected.UnionWith(part.Sheet.Parts.Where(other => other.ProductId == part.ProductId && other.DetailId == part.DetailId &&
                other.Placement.DisplayNumber == part.Placement.DisplayNumber).Select(other => other.InstanceId));
        else _selected.Add(part.InstanceId);
        PaintSelection(); AccessiblePartsExpander.IsExpanded = true;
        if (_narrowLayout == true) ReportToolsToggle.IsChecked = true;
        var item = AccessibleCutParts.Items.OfType<AccessibleCutPart>().FirstOrDefault(row => row.Instances.Contains(part.InstanceId));
        if (item is not null) AccessibleCutParts.ScrollIntoView(item);
    }
}
