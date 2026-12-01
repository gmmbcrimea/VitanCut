using System.Xml.Linq;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VitanCut.WinUI.Controls;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

internal static class ScaleSelectorChecks
{
    internal static async Task RunAsync(Window window)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var source = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ScaleStyles.xaml"));
        var definition = source.Descendants(xaml + "Style").Single(item => (string?)item.Attribute(x + "Key") == "AppearancePreviewOptionStyle");
        definition.Attribute(x + "Key")!.Remove();
        foreach (var dark in new[] { false, true })
        {
            Brush Brush(Windows.UI.Color color) => new SolidColorBrush(color);
            var resources = Application.Current.Resources;
            resources["AppTextBrush"] = Brush(dark ? Colors.WhiteSmoke : Colors.Black);
            resources["AppAccentBrush"] = Brush(Colors.DodgerBlue);
            resources["PanelStrokeBrush"] = Brush(Colors.Gray);
            resources["PanelSurfaceBrush"] = Brush(dark ? Colors.Black : Colors.White);
            resources["SoftPanelBrush"] = Brush(dark ? Colors.DimGray : Colors.LightGray);
            var style = (Style)XamlReader.Load(definition.ToString());
            var selector = new RadioButtons { MaxColumns = 3, Width = 360 };
            var density = new[] { .75, 1, 1.4 };
            var names = new[] { "Compact", "Normal", "Large" };
            var options = density.Select((value, index) => new RadioButton { Style = style, Content = names[index],
                Tag = new InterfaceScalePreview { Density = value } }).ToArray();
            foreach (var option in options) selector.Items.Add(option);
            var surface = new Border { Background = (Brush)resources["PanelSurfaceBrush"], Padding = new Thickness(12),
                Width = 384, Child = selector, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            window.Content = surface;
            await Task.Delay(100);
            for (var index = 0; index < options.Length; index++)
            {
                selector.SelectedIndex = index;
                surface.UpdateLayout();
                await Task.Delay(50);
                Require(options.Count(option => option.IsChecked == true) == 1 && options[index].IsChecked == true,
                    "Scale options preserve exclusive selection");
                for (var item = 0; item < options.Length; item++)
                {
                    var frame = Find(options[item], "SelectionFrame")!;
                    Require(frame is not null && frame.Opacity == (item == index ? 1 : 0), "Accent frame follows the selected scale");
                }
            }
            selector.SelectedIndex = 1;
            surface.UpdateLayout();
            Require(options.All(option => option.ActualWidth >= 108 && option.ActualHeight >= 116), "Scale previews keep stable readable dimensions");
            await CaptureAsync(surface, dark ? "scale-selector-dark.png" : "scale-selector-light.png");
            await CheckAppearanceAsync(window, style, source, dark);
        }
    }

    private static async Task CheckAppearanceAsync(Window window, Style style, XDocument source, bool dark)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var swatchStyle = new XElement(source.Descendants(xaml + "Style").Single(item => (string?)item.Attribute(x + "Key") == "AccentSwatchOptionStyle"));
        swatchStyle.Attribute(x + "Key")!.Remove();
        Application.Current.Resources["AccentSwatchOptionStyle"] = XamlReader.Load(swatchStyle.ToString());
        var themes = new RadioButtons { MaxColumns = 3, Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
        var appearances = new[] { "light", "dark", "auto" };
        var labels = new[] { "Светлая", "Тёмная", "Авто" };
        foreach (var (appearance, index) in appearances.Select((value, index) => (value, index)))
            themes.Items.Add(new RadioButton { Style = style, Content = labels[index], Tag = new InterfaceScalePreview { Appearance = appearance } });
        var accents = new RadioButtons { Width = 420, MaxColumns = 10 };
        AccentPicker.Populate(accents);
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(themes);
        content.Children.Add(accents);
        var surface = new Border { Width = 444, Padding = new Thickness(12), Child = content,
            Background = (Brush)Application.Current.Resources["PanelSurfaceBrush"],
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        window.Content = surface;
        await Task.Delay(100);
        for (var index = 0; index < 3; index++)
        {
            themes.SelectedIndex = index;
            surface.UpdateLayout();
            Require(themes.Items.OfType<RadioButton>().Count(item => item.IsChecked == true) == 1 && ((RadioButton)themes.Items[index]).IsChecked == true,
                "Light, dark and automatic theme previews are mutually exclusive");
        }
        var automatic = (InterfaceScalePreview)((RadioButton)themes.Items[2]).Tag;
        Require(automatic.Children.OfType<InterfaceScalePreview>().Select(item => item.Appearance).SequenceEqual(new[] { "light", "dark" }),
            "Automatic theme preview contains both light and dark halves");
        foreach (var color in AccentPalette.Options)
        {
            AccentPicker.Select(accents, color.Id);
            surface.UpdateLayout();
            var selected = (RadioButton)accents.SelectedItem;
            Require(Equals(selected.Tag, color.Id) && Find(selected, "SelectedSwatch")?.Opacity == 1,
                "Every saved accent maps to its selected color swatch");
            Require(!string.IsNullOrEmpty(Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(selected)) && ToolTipService.GetToolTip(selected) is string,
                "Accent swatches have accessible names and hover labels");
        }
        accents.Width = 220;
        surface.UpdateLayout();
        await Task.Delay(50);
        Require(accents.Items.OfType<RadioButton>().All(item => item.TransformToVisual(accents)
            .TransformBounds(new Windows.Foundation.Rect(0, 0, item.ActualWidth, item.ActualHeight)).Right <= accents.ActualWidth + .5),
            "Color swatches wrap without overflowing a narrow settings column");
        accents.Width = 420;
        AccentPicker.Select(accents, "blue");
        surface.UpdateLayout();
        await CaptureAsync(surface, dark ? "appearance-selector-dark.png" : "appearance-selector-light.png");
    }

    private static async Task CaptureAsync(FrameworkElement surface, string name)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(surface);
        var buffer = await bitmap.GetPixelsAsync();
        var pixels = new byte[buffer.Length];
        using (var reader = DataReader.FromBuffer(buffer)) reader.ReadBytes(pixels);
        Require(bitmap.PixelWidth > 0 && pixels.Chunk(4).Select(pixel => Convert.ToHexString(pixel)).Distinct().Count() > 16,
            "Appearance selectors render nonblank previews and labels");
        var output = Environment.GetEnvironmentVariable("VITANCUT_UI_SCREENSHOT_ROOT");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetFullPath(output));
        var file = await folder.CreateFileAsync(name, CreationCollisionOption.ReplaceExisting);
        using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
    }

    private static FrameworkElement? Find(DependencyObject root, string name)
    {
        if (root is FrameworkElement element && element.Name == name) return element;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            if (Find(VisualTreeHelper.GetChild(root, index), name) is { } match) return match;
        return null;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
