using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Controls;
using Windows.UI.ViewManagement;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private AmbientBackground? _ambientBackground;

    internal void ApplyBackgroundMotion(bool acrylic)
    {
        if (_ambientBackground is null)
        {
            _ambientBackground = new AmbientBackground();
            Grid.SetRowSpan(_ambientBackground.Surface, Math.Max(1, Root.RowDefinitions.Count));
            Grid.SetColumnSpan(_ambientBackground.Surface, Math.Max(1, Root.ColumnDefinitions.Count));
            // Draw behind all content. Opaque section brushes naturally mask this layer.
            Root.Children.Insert(0, _ambientBackground.Surface);
            Activated += (_, args) => _ambientBackground.SetActive(args.WindowActivationState != WindowActivationState.Deactivated);
            Closed += (_, _) => _ambientBackground.Dispose();
        }
        var preferences = App.Preferences.Current;
        var allowed = acrylic && preferences.AnimationsEnabled && new UISettings().AnimationsEnabled;
        var accent = ((SolidColorBrush)Application.Current.Resources["AppAccentBrush"]).Color;
        _ambientBackground.Apply(allowed ? preferences.BackgroundMotion : "off", accent, Root.ActualTheme == ElementTheme.Dark,
            Services.InterfaceOptions.Speed(preferences.AnimationSpeed));
    }

    private void BackgroundMotionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loadingSettings || _settingsSurface.BackgroundMotionBox.SelectedItem is not ComboBoxItem item) return;
        App.Preferences.SetBackgroundMotion(item.Tag?.ToString() ?? "off");
    }
}
