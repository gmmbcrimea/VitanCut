using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private static void SelectOption(ComboBox box, string tag) =>
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag?.ToString() == tag);

    private void LoadAppearanceOptions()
    {
        var preferences = App.Preferences.Current;
        SelectOption(AnimationSpeedBox, InterfaceOptions.Speed(preferences.AnimationSpeed).ToString(CultureInfo.InvariantCulture));
        SelectOption(CursorRevealRadiusBox, InterfaceOptions.Radius(preferences.CursorRevealRadius).ToString(CultureInfo.InvariantCulture));
        SelectOption(CutFileNameFormatBox, InterfaceOptions.FileNameFormat(preferences.CutFileNameFormat));
        SelectOption(DetailingFileNameFormatBox, InterfaceOptions.FileNameFormat(preferences.DetailingFileNameFormat));
        ContrastCutLinesSwitch.IsOn = preferences.ContrastCutLines;
        RefreshAppearanceControlStates();
        RefreshRemainderColors();
    }

    private void RefreshAppearanceControlStates()
    {
        var preferences = App.Preferences.Current;
        var seasonal = preferences.BackgroundMotion == "season";
        MoreTransparencySwitch.IsEnabled = preferences.AcrylicBackgroundEnabled && !seasonal;
        var wasLoading = _loadingSettings;
        _loadingSettings = true;
        try { MoreTransparencySwitch.IsOn = seasonal || preferences.MoreTransparency; }
        finally { _loadingSettings = wasLoading; }
        AnimationSpeedBox.IsEnabled = App.Preferences.Current.AnimationsEnabled;
        CursorRevealRadiusBox.IsEnabled = App.Preferences.Current.CursorRevealEnabled;
    }

    private void MoreTransparencyToggled(object sender, RoutedEventArgs args)
    {
        if (!_loadingSettings) App.Preferences.SetMoreTransparency(MoreTransparencySwitch.IsOn);
    }

    private void AnimationSpeedChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loadingSettings || AnimationSpeedBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed))
            App.Preferences.SetAnimationSpeed(speed);
    }

    private void CursorRevealRadiusChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loadingSettings || CursorRevealRadiusBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var radius))
            App.Preferences.SetCursorRevealRadius(radius);
    }

    private void CutFileNameFormatChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_loadingSettings && CutFileNameFormatBox.SelectedItem is ComboBoxItem { Tag: string format })
            App.Preferences.SetCutFileNameFormat(format);
    }

    private void DetailingFileNameFormatChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_loadingSettings && DetailingFileNameFormatBox.SelectedItem is ComboBoxItem { Tag: string format })
            App.Preferences.SetDetailingFileNameFormat(format);
    }

    private void RemainderColorClick(object sender, RoutedEventArgs args)
    {
        if (sender is not RadioButton { Tag: string color }) return;
        App.Preferences.SetRemainderColor(color);
        RefreshRemainderColors();
    }

    private void RefreshRemainderColors()
    {
        var preferences = App.Preferences.Current;
        var selected = InterfaceOptions.Remainder(preferences.CutPalette, preferences.RemainderColor);
        GreenRemainderButton.IsEnabled = preferences.CutPalette != "green";
        foreach (var button in new[] { SettingsEvent1, SettingsEvent2, SettingsEvent3, SettingsEvent4, SettingsEvent5 })
            button.IsChecked = Equals(button.Tag, preferences.CutPalette);
        foreach (var button in new[] { GreenRemainderButton, RedRemainderButton })
            button.IsChecked = Equals(button.Tag, selected);
    }

    private void ContrastCutLinesToggled(object sender, RoutedEventArgs args)
    {
        if (!_loadingSettings) App.Preferences.SetContrastCutLines(ContrastCutLinesSwitch.IsOn);
    }
}
