using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VitanCut.WinUI.Views;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private SettingsWindow? _settingsWindow;
    private bool _settingsSurfaceUsed;
    private XamlRoot? SettingsDialogRoot => _settingsWindow?.DialogRoot ?? Root.XamlRoot;

    private Task OpenSettingsWindowAsync()
    {
        if (_settingsWindow is not null) { _childWindows.Activate(_settingsWindow); return Task.CompletedTask; }
        if (_settingsSurfaceUsed)
        {
            // Controls previously attached to a settings window can retain its XamlRoot.
            _settingsSurface = new();
            _settingsPage = CreateSettingsPageController();
            BindSettingsSurface();
            ConfigureCloudSurface();
            ConfigureUpdateSurface();
            if (App.Updates.LastCheck is { } update) RefreshUpdateSurface(update);
            ApplyMainAccent();
        }
        _settingsSurfaceUsed = true;
        LoadSettings();
        foreach (var section in new FrameworkElement[] { AppearancePanel, ProductSettingsPanel, CuttingPanel, DetailingPanel })
            SettingsLeftColumn.Children.Remove(section);
        DatabasePanel.Children.Remove(_updateCard);
        DatabasePanel.Children.Remove(CloudCard);
        SettingsRightColumn.Children.Remove(DatabasePanel);
        static FrameworkElement Detach(FrameworkElement element)
        {
            if (element.Parent is Panel panel) panel.Children.Remove(element);
            return element;
        }
        var sections = new SettingsWindow.Section[]
        {
            new("appearance", "Настройки вида", Symbol.Setting, Detach(AppearancePanel)),
            new("product", "Карточка изделия", Symbol.Edit, Detach(ProductSettingsPanel)),
            new("cutting", "Настройки раскроя", Symbol.Crop, Detach(CuttingPanel)),
            new("detailing", "Деталировка", Symbol.Document, Detach(DetailingPanel)),
            new("updates", "Обновления", Symbol.Sync, Detach(_updateCard!)),
            new("database", "База данных", Symbol.Save, Detach(DatabasePanel)),
            new("cloud", "Облачная база Cutlist", Symbol.World, Detach(CloudCard))
        };
        var window = new SettingsWindow(this, sections, UndoApplicationAction);
        _settingsWindow = window;
        EventHandler changed = (_, _) => { App.Preferences.Apply(this); window.RefreshAppearance(); };
        window.Activated += (_, _) => QueueBackgroundActivity();
        App.Preferences.Changed += changed;
        window.Closed += (_, _) =>
        {
            App.Preferences.Changed -= changed;
            _settingsWindow = null;
            QueueBackgroundActivity();
        };
        _childWindows.Activate(window);
        return Task.CompletedTask;
    }

#if VITANCUT_SETTINGS_CHECKS
    internal async Task CheckSettingsWindowAsync()
    {
        var log = new List<string>();
        void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            log.Add("PASS: " + message);
        }
        var output = Path.Combine(App.Paths.DataRoot, "settings-window-checks.log");
        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Settings review requires isolated development data");
            if (Environment.GetEnvironmentVariable("VITANCUT_SETTINGS_CLOSE_ONLY") == "1")
            {
                for (var cycle = 0; cycle < 5; cycle++)
                {
                    await OpenSettingsWindowAsync();
                    await Task.Delay(600);
                    File.AppendAllText(output, "OPEN " + cycle + Environment.NewLine);
                    var closing = _settingsWindow!;
                    closing.ShowSection(cycle % 2 == 0 ? "cutting" : "appearance");
                    var trim = App.Preferences.Current.CutTrim + 1;
                    _loadingSettings = true;
                    try { CutTrimBox.Value = trim; }
                    finally { _loadingSettings = false; }
                    App.Preferences.SetTheme(cycle % 2 == 0 ? "light" : "dark");
                    App.Preferences.SetAccent(cycle % 2 == 0 ? "amber" : "coral");
                    SendSettingsClose(WinRT.Interop.WindowNative.GetWindowHandle(closing), 0x0010, IntPtr.Zero, IntPtr.Zero);
                    await Task.Delay(1800);
                    Check(_settingsWindow is null && Root.XamlRoot is not null, "System close releases settings and leaves the main window alive: " + cycle);
                    Check(App.Preferences.Current.CutTrim == trim, "System close saves pending settings: " + cycle);
                    Check(UndoApplicationAction() && App.Preferences.Current.CutTrim == trim - 1,
                        "Undo works after settings closure and stale appearance callbacks: " + cycle);
                    var errorLog = Path.Combine(App.Paths.LogsDirectory, "errors.log");
                    Check(!File.Exists(errorLog) || new FileInfo(errorLog).Length == 0, "No asynchronous errors after closing and changing appearance: " + cycle);
                    File.AppendAllText(output, "CLOSED " + cycle + Environment.NewLine);
                }
                return;
            }
            ShowTab("projects");
            await OpenSettingsWindowAsync();
            await Task.Delay(250);
            var first = _settingsWindow!;
            Check(ProjectsPage.Visibility == Visibility.Visible, "Opening settings leaves the main project page visible");
            DependencyObject? listFrame = ProjectsList;
            while (listFrame is not null)
            {
                if (listFrame is Border border && Controls.RoundedScrollSurface.GetIsEnabled(border) &&
                    Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(border).Clip is Microsoft.UI.Composition.CompositionGeometricClip) break;
                listFrame = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(listFrame);
            }
            Check(listFrame is not null, "Project list receives rounded clipping through its shared surface style");
            Check(first.DialogRoot is not null && first.DialogRoot != Root.XamlRoot, "Settings use their own child window and dialog root");
            await OpenSettingsWindowAsync();
            Check(ReferenceEquals(first, _settingsWindow), "Repeated opening reuses the same settings window");
            foreach (var (id, element) in new (string, FrameworkElement)[] {
                ("appearance", AppearancePanel), ("product", ProductSettingsPanel), ("cutting", CuttingPanel),
                ("detailing", DetailingPanel), ("updates", _updateCard!), ("database", DatabasePanel), ("cloud", CloudCard) })
            {
                first.ShowSection(id);
                await Task.Delay(100);
                Check(element.XamlRoot == first.DialogRoot && element.IsLoaded, "Settings section is attached correctly: " + id);
                Check(first.HasSingleHighlightForReview(), "Only the current section has a painted accent: " + id);
            }
            foreach (var theme in new[] { "dark", "light" })
            {
                App.Preferences.SetTheme(theme);
                foreach (var color in new[] { "amber", "coral" })
                {
                    App.Preferences.SetAccent(color);
                    for (var cycle = 0; cycle < 3; cycle++)
                        foreach (var id in new[] { "appearance", "product", "cutting", "detailing", "updates", "database", "cloud" })
                        {
                            first.ShowSection(id);
                            Check(first.HasSingleHighlightForReview(), "Rapid navigation has a single highlight: " + theme + "/" + color + "/" + id);
                        }
                }
                first.ShowSection("appearance");
                await Task.Delay(100);
                Check(first.ColumnsAlignForReview(), "Sidebar and settings viewport share top and bottom boundaries");
                Check((first.Content as FrameworkElement)?.ActualTheme == (theme == "dark" ? ElementTheme.Dark : ElementTheme.Light),
                    "Settings theme follows saved preference: " + theme);
                Check(first.ScrollToBottomForReview(), "Scrolling content stays inside a fixed rounded viewport");
                await Task.Delay(100);
                var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                await bitmap.RenderAsync((UIElement)first.Content);
                var pixels = await bitmap.GetPixelsAsync();
                var bytes = new byte[pixels.Length];
                using (var reader = Windows.Storage.Streams.DataReader.FromBuffer(pixels)) reader.ReadBytes(bytes);
                Check(bytes.Chunk(4).Select(pixel => Convert.ToHexString(pixel)).Distinct().Count() > 32, "Settings render nonblank in " + theme);
                var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(App.Paths.DataRoot);
                var file = await folder.CreateFileAsync("settings-" + theme + ".png", Windows.Storage.CreationCollisionOption.ReplaceExisting);
                using var stream = await file.OpenAsync(Windows.Storage.FileAccessMode.ReadWrite);
                var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
                encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                    (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, bytes);
                await encoder.FlushAsync();
            }
            first.Close();
            await Task.Delay(100);
            Check(_settingsWindow is null, "Closing settings releases the child window");
            await OpenSettingsWindowAsync();
            await Task.Delay(100);
            _settingsWindow!.ShowSection("updates");
            await Task.Delay(100);
            Check(_updateCard!.XamlRoot == _settingsWindow.DialogRoot, "Settings can be reopened without duplicate-parent errors");
            _settingsWindow.Close();
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally
        {
            File.WriteAllLines(output, log);
            Application.Current.Exit();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool SendSettingsClose(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);
#endif
}
