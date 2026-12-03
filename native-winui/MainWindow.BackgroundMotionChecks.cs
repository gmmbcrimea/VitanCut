#if VITANCUT_BACKGROUND_CHECKS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    internal async Task CheckBackgroundMotionAsync()
    {
        var log = new List<string>();
        void Check(bool success, string text) { if (!success) throw new InvalidOperationException(text); log.Add("PASS: " + text); }
        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Isolated data required");
            Check(App.Preferences.Current.BackgroundMotion == "off", "Background animation defaults to off");
            var copy = new AppPreferences();
            InterfaceOptions.CopyLocal(new AppPreferences { BackgroundMotion = "dust" }, copy);
            Check(copy.BackgroundMotion == "dust" && InterfaceOptions.BackgroundMotion("bad") == "off", "Local animation choice survives preference copying and invalid values normalize");
            App.Preferences.SetAcrylicBackgroundEnabled(true);
            App.Preferences.SetAnimationsEnabled(true);
            foreach (var mode in new[] { "waves", "dust", "circles", "geometry" })
            {
                App.Preferences.SetBackgroundMotion(mode);
                await Task.Delay(150);
                Check(_ambientBackground is not null && Root.Children.IndexOf(_ambientBackground.Surface) == 0 && !_ambientBackground.Surface.IsHitTestVisible,
                    "Animation stays behind the main UI and never captures input: " + mode);
                if (SystemBackdrop is Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
                    Check(_ambientBackground!.Surface.Visibility == Visibility.Visible && _ambientBackground.Surface.Children.Count > 0, "Acrylic animation draws shapes: " + mode);
            }
            App.Preferences.SetMoreTransparency(false);
            await Task.Delay(100);
            Check(((SolidColorBrush)Application.Current.Resources["SectionSurfaceBrush"]).Color.A == 255, "Opaque sections cover the animation with fully opaque brushes");
            App.Preferences.SetMoreTransparency(true);
            await Task.Delay(100);
            Check(((SolidColorBrush)Application.Current.Resources["SectionSurfaceBrush"]).Color.A < 255, "Transparent sections allow the background through");
            _ambientBackground!.SetActive(false);
            Check(!_ambientBackground.IsRunning, "Inactive main window pauses the animation timer");
            App.Preferences.SetAcrylicBackgroundEnabled(false);
            await Task.Delay(150);
            Check(_ambientBackground.Surface.Visibility == Visibility.Collapsed && !_ambientBackground.IsRunning, "Disabling Acrylic removes the effect and stops the timer");
            App.Preferences.SetAcrylicBackgroundEnabled(true);
            App.Preferences.SetAnimationsEnabled(false);
            await Task.Delay(150);
            Check(_ambientBackground.Surface.Visibility == Visibility.Collapsed && !_ambientBackground.IsRunning, "Global animation switch disables background motion");
            await OpenSettingsWindowAsync();
            await Task.Delay(150);
            Check(_settingsSurface.BackgroundMotionBox.Items.Count == 5 && _ambientBackground.Surface.XamlRoot != _settingsWindow!.DialogRoot,
                "Settings expose all five choices but the effect belongs only to the main window");
            _settingsWindow.Close();
            await Task.Delay(150);
            var reopened = new AppState(); reopened.Load(App.State.DatabasePath);
            Check(reopened.Database.Preferences.BackgroundMotion == "geometry", "Choice is persisted and survives restart");
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally { File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "background-motion-checks.log"), log); Application.Current.Exit(); }
    }
}
#endif
