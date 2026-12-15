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
        var custom = new RadioButton { Tag = "custom", Style = (Style)Application.Current.Resources["AccentSwatchOptionStyle"] };
        AutomationProperties.SetName(custom, UiText.Get("Свой цвет"));
        ToolTipService.SetToolTip(custom, UiText.Get("Выбрать цвет"));
        var choosing = false;
        custom.Click += async (_, _) =>
        {
            if (choosing || picker.XamlRoot is not { } root) return;
            choosing = true;
            Select(picker, App.Preferences.Current.AccentColor);
            try
            {
                var color = ((SolidColorBrush)Application.Current.Resources["AppAccentBrush"]).Color;
                var wheel = new ColorPicker { Color = color, ColorSpectrumShape = ColorSpectrumShape.Ring,
                    IsAlphaEnabled = false, IsAlphaSliderVisible = false, IsAlphaTextInputVisible = false,
                    IsColorSliderVisible = true, IsColorChannelTextInputVisible = true, IsHexInputVisible = true,
                    HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 0, MaxWidth = 360 };
                var dialog = new ContentDialog { XamlRoot = root, Title = UiText.Get("Акцентный цвет"), Content = wheel,
                    RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
                    PrimaryButtonText = UiText.Get("Применить"), CloseButtonText = UiText.Get("Отмена"), DefaultButton = ContentDialogButton.Primary };
                if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    var selected = wheel.Color;
                    App.Preferences.SetAccent($"#{selected.R:X2}{selected.G:X2}{selected.B:X2}");
                }
            }
            finally { Select(picker, App.Preferences.Current.AccentColor); choosing = false; }
        };
        picker.Items.Add(custom);
        UpdateCustom(custom, App.Preferences.Current.AccentColor);
    }

    public static void Select(RadioButtons picker, string id)
    {
        var color = AccentPalette.Find(id);
        var custom = picker.Items.OfType<RadioButton>().First(item => Equals(item.Tag, "custom"));
        UpdateCustom(custom, id);
        picker.SelectedItem = color.Id.StartsWith('#') ? custom : picker.Items.OfType<RadioButton>().First(item => Equals(item.Tag, color.Id));
    }

    private static void UpdateCustom(RadioButton button, string id)
    {
        var option = AccentPalette.Find(id);
        var custom = option.Id.StartsWith('#');
        button.Content = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Application.Current.Resources["PanelStrokeBrush"],
            Background = custom ? new SolidColorBrush(Color.FromArgb(255, option.R, option.G, option.B)) : (Brush)Application.Current.Resources["SoftPanelBrush"],
            Child = new FontIcon { Glyph = "\uEF3C", FontFamily = (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"], FontSize = 13,
                Foreground = custom ? new SolidColorBrush(AccentPalette.UseLightForeground(option.R, option.G, option.B) ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black)
                    : (Brush)Application.Current.Resources["AppTextBrush"] } };
    }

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
