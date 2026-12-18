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
            await Task.Delay(1200);
            Check(!_ambientBackground.IsRunning && _ambientBackground.MotionRate == 0, "Inactive animation smoothly settles and then stops its timer");
            _ambientBackground.SetActive(true);
            Check(_ambientBackground.MotionRate == 0, "Resume starts from zero velocity without a jump");
            await Task.Delay(500);
            Check(_ambientBackground.MotionRate > 0 && _ambientBackground.MotionRate < 1, "Resume ramps through intermediate velocity");
            await Task.Delay(700);
            _ambientBackground.SetActive(false);
            Check(_ambientBackground.IsRunning && _ambientBackground.MotionRate > 0, "Pause does not immediately freeze the frame");
            await Task.Delay(500);
            Check(_ambientBackground.MotionRate > 0 && _ambientBackground.MotionRate < 1, "Pause ramps through intermediate velocity");
            await Task.Delay(700);
            Check(!_ambientBackground.IsRunning, "No timer remains running after the pause ramp");
            App.Preferences.SetAcrylicBackgroundEnabled(false);
            await Task.Delay(150);
            Check(_ambientBackground.Surface.Visibility == Visibility.Collapsed && !_ambientBackground.IsRunning, "Disabling Acrylic removes the effect and stops the timer");
            App.Preferences.SetAcrylicBackgroundEnabled(true);
            App.Preferences.SetAnimationsEnabled(false);
            await Task.Delay(150);
            Check(_ambientBackground.Surface.Visibility == Visibility.Collapsed && !_ambientBackground.IsRunning, "Global animation switch disables background motion");
            await OpenSettingsWindowAsync();
            await Task.Delay(150);
            Check(_settingsSurface.BackgroundMotionBox.Items.Count == 6 && _ambientBackground.Surface.XamlRoot != _settingsWindow!.DialogRoot,
                "Settings expose all six choices but the effect belongs only to the main window");
            App.Preferences.SetAnimationsEnabled(true);
            foreach (var choice in new[] { "dust", "waves", "circles", "geometry" })
            {
                _settingsSurface.BackgroundMotionBox.SelectedItem = _settingsSurface.BackgroundMotionBox.Items.OfType<ComboBoxItem>().First(item => Equals(item.Tag, choice));
                await Task.Delay(150);
                Check(App.Preferences.Current.BackgroundMotion == choice && _ambientBackground.CurrentMode == choice,
                    "Dropdown applies the chosen background while settings stay open: " + choice);
            }
            await Task.Delay(400);
            Check(_ambientBackground.IsRunning, "Active settings keep main-window background running");
            _settingsSurface.BackgroundMotionBox.SelectedItem = _settingsSurface.BackgroundMotionBox.Items.OfType<ComboBoxItem>().First(item => Equals(item.Tag, "season"));
            await Task.Delay(500);
            Check(_ambientBackground.CurrentMode == "season" && _ambientBackground.SeasonalScene is not null, "Season choice applies immediately");
            if (InterfaceOptions.SeasonForMonth(DateTime.Now.Month) == "winter")
            {
                _ambientBackground.SetActive(false);
                await Task.Delay(1200);
                var scene = _ambientBackground.SeasonalScene!;
                void CheckFireworks(double offset, bool expected)
                {
                    scene.Draw(0, Root.ActualWidth, Root.ActualHeight, TimeSpan.FromHours(12) + TimeSpan.FromSeconds(offset));
                    Check((scene.ActiveBursts > 0) == expected, $"Hourly fireworks at {offset}s: {expected}");
                }
                CheckFireworks(-.01, false);
                CheckFireworks(0, true);
                CheckFireworks(2, true);
                CheckFireworks(4.99, true);
                CheckFireworks(5, false);
                CheckFireworks(3600, true);
                CheckFireworks(3605, false);
                var longest = 0;
                for (var frame = 0; frame < 1200; frame++)
                {
                    scene.Draw(frame * .05, Root.ActualWidth, Root.ActualHeight, TimeSpan.FromMinutes(1));
                    longest = Math.Max(longest, scene.LongestTrail);
                }
                Check(longest == 10, "Each walker leaves at most ten prints and a full trail reaches ten");
                Check(scene.SnowyEdges > 0, "Snow settles on panel edges");
                Check(!AccentSelector.IsEnabled && ((SolidColorBrush)Root.Resources["MainAccent"]).Color == Microsoft.UI.Colors.White, "White accent locked in winter");
                Check(scene.SnowyButtons > 0, "Falling flakes deposit persistent snow on visible buttons");
                Check(scene.HasSurface(ProjectsTabButton), "Selected visible button catches snow");
                Check(!scene.HasSurface(AddCatalogProductButton), "Hidden catalog button cannot collect snow");
                Check(scene.HasSurface(CreateProjectButton), "Visible project command has a snow surface before navigation");
                await Capture("winter");
                ShowTab("materials");
                Check(!scene.HasSurface(CreateProjectButton) && scene.HasSurface(ProjectsTabButton),
                    "Tab switch immediately clears hidden snow but preserves permanent navigation snow");
                ShowTab("projects");
                var originalTheme = App.Preferences.Current.Theme;
                foreach (var theme in new[] { "dark", "light" })
                {
                    App.Preferences.SetTheme(theme);
                    foreach (var button in new[] { MaterialsTabButton, CustomersTabButton, ProjectsTabButton })
                    {
                        ShowTab((string)button.Tag);
                        await Task.Delay(220);
                        var content = (StackPanel)button.Content;
                        var icon = content.Children.OfType<SymbolIcon>().Single();
                        var label = content.Children.OfType<TextBlock>().Single();
                        Check(((SolidColorBrush)button.Background).Color == Microsoft.UI.Colors.White &&
                            ((SolidColorBrush)icon.Foreground).Color == Microsoft.UI.Colors.Black &&
                            ((SolidColorBrush)label.Foreground).Color == Microsoft.UI.Colors.Black,
                            $"Selected tab has black icon and label on white: {theme}/{button.Tag}");
                    }
                }
                App.Preferences.SetTheme(originalTheme);
                ProjectsTabButton.Visibility = Visibility.Collapsed;
                scene.Draw(61, Root.ActualWidth, Root.ActualHeight, null);
                Check(!scene.HasSurface(ProjectsTabButton), "Hiding the button clears its previous accumulation");
                ProjectsTabButton.Visibility = Visibility.Visible;
            }
            async Task Capture(string name)
            {
                var target = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                await target.RenderAsync(Root);
                var pixels = await target.GetPixelsAsync();
                using var output = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, output);
                encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                    (uint)target.PixelWidth, (uint)target.PixelHeight, 96, 96, System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels));
                await encoder.FlushAsync();
                using var reader = new Windows.Storage.Streams.DataReader(output.GetInputStreamAt(0));
                await reader.LoadAsync((uint)output.Size);
                var png = new byte[(int)output.Size]; reader.ReadBytes(png);
                File.WriteAllBytes(Path.Combine(App.Paths.DataRoot, name + "-review.png"), png);
                Check(target.PixelWidth > 0 && target.PixelHeight > 0, name + " scene renders");
            }
            var calendar = _ambientBackground.DisplayedSeason;
            for (var i = 0; i < 4; i++)
            {
                Check(_ambientBackground.CycleSeason(1), "Next season preview");
                if (_ambientBackground.DisplayedSeason != "spring") continue;
                Check(_ambientBackground.Surface.Opacity > 0, "Season preview is visible while paused");
                var meadow = _ambientBackground.SeasonalScene!.Meadow!;
                await meadow.Ready;
                meadow.Draw(0, Root.ActualWidth, Root.ActualHeight);
                meadow.Draw(1.7, Root.ActualWidth, Root.ActualHeight);
                Check(meadow.WindVisible && meadow.SoftEdges, "Spring wind has a feathered mask and an opaque core");
                Check(!AccentSelector.IsEnabled && MainAccent.Color == Windows.UI.Color.FromArgb(255, 104, 217, 115),
                    "Spring locks the green accent");
                Root.UpdateLayout();
                await Capture("spring");
            }
            Check(_ambientBackground.DisplayedSeason == calendar && _ambientBackground.CycleSeason(-1) &&
                _ambientBackground.CycleSeason(1) && _ambientBackground.DisplayedSeason == calendar, "Season preview cycles in both directions");
            App.Preferences.SetBackgroundMotion("dust");
            Check(_ambientBackground.CurrentMode == "dust" && AccentSelector.IsEnabled && _ambientBackground.Decorations.Children.Count == 0 &&
                ((SolidColorBrush)Root.Resources["MainAccent"]).Color == ((SolidColorBrush)Application.Current.Resources["AppAccentBrush"]).Color,
                "Leaving winter restores the main accent, unlocks settings and removes all snow");
            App.Preferences.SetBackgroundMotion("season");
            CutTrimBox.Text = "17";
            CutGapBox.Text = "5";
            await Task.Delay(100);
            Check(App.Preferences.Current.CutTrim == 17 && App.Preferences.Current.CutGap == 5, "Numeric settings save live text without a Save command");
            _settingsWindow!.Close();
            await Task.Delay(150);
            var reopened = new AppState(); reopened.Load(App.State.DatabasePath);
            Check(reopened.Database.Preferences.BackgroundMotion == "season", "Season choice is persisted and survives restart");
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally { File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "background-motion-checks.log"), log); Application.Current.Exit(); }
    }
}
#endif
