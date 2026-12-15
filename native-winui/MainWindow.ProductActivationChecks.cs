#if VITANCUT_PRODUCT_ACTIVATION_CHECKS
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Views;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    internal async Task CheckProductActivationAsync()
    {
        var log = new List<string>();
        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Isolated data required");
            var project = new Project { Name = "Activation test" };
            var product = new Product { Name = "Test product", Details = [new Detail { Name = "Part" }] };
            for (var index = 0; index < 5; index++)
            {
                _productWindows.OpenProjectProduct(project, product, () => { });
                await Task.Delay(750);
                var editor = _childWindows.OpenWindows.OfType<ProductWindow>().Single();
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(editor);
                if (!ActivationIsVisible(hwnd) || ActivationIsIconic(hwnd) || !ActivationIsZoomed(hwnd))
                    throw new InvalidOperationException("Product editor hidden or minimized after opening: " + index);
                log.Add("PASS: Project product opens visible and maximized with shelf tracking: " + index);
                if (Environment.GetEnvironmentVariable("VITANCUT_ONLY_MATERIAL_SURFACE_CHECKS") == "1")
                {
                    await editor.CheckMaterialSurfaceAsync(log);
                    editor.Close();
                    return;
                }
                if (ActivationGetForegroundWindow() != hwnd) throw new InvalidOperationException("Main window stole foreground after editor opening");
                log.Add("PASS: Product editor remains foreground after opening: " + index);
                if (index == 0)
                {
                    await editor.CheckMaterialSurfaceAsync(log);
                    var root = (FrameworkElement)editor.Content;
                    var surface = (Microsoft.UI.Xaml.Controls.Border)root.FindName("FixedSizesSurface");
                    var card = (Microsoft.UI.Xaml.Controls.Border)root.FindName("ProductCard");
                    var expander = (Microsoft.UI.Xaml.Controls.Expander)root.FindName("FixedSizesCard");
                    foreach (var expanded in new[] { false, true })
                    {
                        expander.IsExpanded = expanded;
                        await Task.Delay(250);
                        var clip = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(surface).Clip;
                        if (!surface.CornerRadius.Equals(card.CornerRadius) || clip is not Microsoft.UI.Composition.CompositionGeometricClip)
                            throw new InvalidOperationException("Fixed sizes surface must use the same rounded frame and clip as product card");
                        log.Add("PASS: Matching rounded outer frame and composition clip; expanded=" + expanded);
                    }
                    var preferences = App.Preferences.Current;
                    var originalTheme = preferences.Theme;
                    var originalAccent = preferences.AccentColor;
                    try
                    {
                        foreach (var theme in new[] { "dark", "light" })
                        foreach (var accent in new[] { "blue", "amber" })
                        {
                            preferences.Theme = theme;
                            preferences.AccentColor = accent;
                            Services.ThemeService.Apply(editor, preferences);
                            var brush = (Microsoft.UI.Xaml.Media.LinearGradientBrush)Application.Current.Resources["ProductCardSurfaceBrush"];
                            var pane = (Microsoft.UI.Xaml.Media.LinearGradientBrush)Application.Current.Resources["PaneGlassBrush"];
                            if (brush.StartPoint.X != 0 || brush.StartPoint.Y != 0 || brush.EndPoint.X != 0 || brush.EndPoint.Y != 1
                                || brush.GradientStops[1].Color != pane.GradientStops[1].Color)
                                throw new InvalidOperationException("Invalid product card gradient");
                            log.Add("PASS: Vertical product card gradient follows theme and accent: " + theme + "/" + accent);
                        }
                    }
                    finally
                    {
                        preferences.Theme = originalTheme;
                        preferences.AccentColor = originalAccent;
                        Services.ThemeService.Apply(editor, preferences);
                    }
                }
                ActivationSendMessage(WinRT.Interop.WindowNative.GetWindowHandle(this), 0x21, IntPtr.Zero, new IntPtr(0x02010001));
                Activate();
                await Task.Delay(150);
                if (ActivationGetForegroundWindow() != WinRT.Interop.WindowNative.GetWindowHandle(this)) throw new InvalidOperationException("Main window mouse activation did not raise owner");
                if (!ActivationIsVisible(hwnd) || ActivationIsIconic(hwnd)) throw new InvalidOperationException("Owner activation minimized the editor");
                _childWindows.Activate(editor);
                await Task.Delay(150);
                if (!ActivationIsVisible(hwnd) || !ActivationIsZoomed(hwnd)) throw new InvalidOperationException("Editor did not restore");
                if (ActivationGetForegroundWindow() != hwnd) throw new InvalidOperationException("Editor reactivation did not restore foreground");
                log.Add("PASS: Parent activation and editor reactivation preserve visibility and size: " + index);
                editor.Close();
                await Task.Delay(100);
            }
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally { File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "product-activation-checks.log"), log); Application.Current.Exit(); }
    }
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")] private static extern bool ActivationIsVisible(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "IsIconic")] private static extern bool ActivationIsIconic(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "IsZoomed")] private static extern bool ActivationIsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] private static extern IntPtr ActivationGetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr ActivationSendMessage(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);
}
#endif
