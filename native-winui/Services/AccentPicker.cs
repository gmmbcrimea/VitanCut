using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Models;
using Windows.UI;

namespace VitanCut.WinUI.Services;

internal static class AccentPicker
{
    public static void Populate(RadioButtons picker)
    {
        picker.Items.Clear();
        foreach (var option in AccentPalette.Options)
        {
            var swatch = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                BorderBrush = (Brush)Application.Current.Resources["PanelStrokeBrush"],
                Background = option.Id == "system" ? SystemSwatch()
                    : new SolidColorBrush(Color.FromArgb(255, option.R, option.G, option.B))
            };
            var item = new RadioButton { Tag = option.Id, Content = swatch,
                Style = (Style)Application.Current.Resources["AccentSwatchOptionStyle"] };
            AutomationProperties.SetName(item,UiText.Get(option.Name));
            ToolTipService.SetToolTip(item, UiText.Get(option.Name));
            picker.Items.Add(item);
        }
    }

    public static void Select(RadioButtons picker, string id) => picker.SelectedItem = picker.Items
        .OfType<RadioButton>().First(item => Equals(item.Tag, AccentPalette.Find(id).Id));

    private static Brush SystemSwatch() => new LinearGradientBrush
    {
        StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1),
        GradientStops = new GradientStopCollection
        {
            new() { Color = Color.FromArgb(255, 0, 108, 224), Offset = 0 },
            new() { Color = Color.FromArgb(255, 121, 84, 205), Offset = .33 },
            new() { Color = Color.FromArgb(255, 201, 68, 85), Offset = .66 },
            new() { Color = Color.FromArgb(255, 245, 197, 66), Offset = 1 }
        }
    };
}
