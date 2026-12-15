#if VITANCUT_PRODUCT_ACTIVATION_CHECKS
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI.Views;

public sealed partial class ProductWindow
{
    internal async Task CheckMaterialSurfaceAsync(List<string> log)
    {
        var preferences = App.Preferences.Current;
        var original = (preferences.Theme, preferences.MoreTransparency, preferences.AcrylicBackgroundEnabled);
        try
        {
            foreach (var theme in new[] { "dark", "light" })
            foreach (var transparent in new[] { false, true })
            {
                preferences.Theme = theme;
                preferences.MoreTransparency = transparent;
                preferences.AcrylicBackgroundEnabled = true;
                ThemeService.Apply(this, preferences);
                var opening = PickRowMaterialAsync(_detailRows[0], new Windows.Foundation.Point(100, 100));
                await Task.Delay(250);
                var scrim = Root.Children.OfType<Grid>().Last();
                var surface = scrim.Children.OfType<Border>().Single();
                var pane = (MaterialPickerPane)surface.Child;
                var valid = surface.Background is SolidColorBrush brush && brush.Color.A == 255 && brush.Opacity == 1;
                var cancel = (Button)pane.FindName("CancelButton");
                ((IInvokeProvider)new ButtonAutomationPeer(cancel).GetPattern(PatternInterface.Invoke)).Invoke();
                await opening;
                if (!valid) throw new InvalidOperationException("Material picker is translucent: " + theme + "/" + transparent);
                log.Add("PASS: Open material picker has opaque background: " + theme + "/more-transparency=" + transparent);
            }
        }
        finally
        {
            (preferences.Theme, preferences.MoreTransparency, preferences.AcrylicBackgroundEnabled) = original;
            ThemeService.Apply(this, preferences);
        }
    }
}
#endif
