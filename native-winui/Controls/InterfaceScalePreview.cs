using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace VitanCut.WinUI.Controls;

public sealed class InterfaceScalePreview : Grid
{
    public static readonly DependencyProperty DensityProperty = DependencyProperty.Register(
        nameof(Density), typeof(double), typeof(InterfaceScalePreview), new PropertyMetadata(1d, OnPreviewChanged));
    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(
        nameof(Appearance), typeof(string), typeof(InterfaceScalePreview), new PropertyMetadata("current", OnPreviewChanged));

    public double Density { get => (double)GetValue(DensityProperty); set => SetValue(DensityProperty, value); }
    public string Appearance { get => (string)GetValue(AppearanceProperty); set => SetValue(AppearanceProperty, value); }

    public InterfaceScalePreview()
    {
        Width = 96;
        Height = 72;
        IsHitTestVisible = false;
        Clip = new RectangleGeometry { Rect = new Rect(0, 0, 96, 72) };
        Rebuild();
    }

    private static void OnPreviewChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((InterfaceScalePreview)sender).Rebuild();

    private void Rebuild()
    {
        Children.Clear();
        RowDefinitions.Clear();
        if (Appearance == "auto")
        {
            foreach (var dark in new[] { false, true })
                Children.Add(new InterfaceScalePreview { Appearance = dark ? "dark" : "light", Density = Density,
                    Clip = new RectangleGeometry { Rect = new Rect(dark ? 48 : 0, 0, 48, 72) } });
            return;
        }
        var density = double.IsFinite(Density) ? Math.Clamp(Density, .75, 1.4) : 1;
        Brush Resource(string key)
        {
            if (Appearance is "light" or "dark")
            {
                var dark = Appearance == "dark";
                var color = key switch
                {
                    "PanelSurfaceBrush" => dark ? Microsoft.UI.ColorHelper.FromArgb(255, 29, 34, 39) : Microsoft.UI.Colors.White,
                    "SoftPanelBrush" => dark ? Microsoft.UI.ColorHelper.FromArgb(255, 49, 56, 63) : Microsoft.UI.ColorHelper.FromArgb(255, 228, 233, 239),
                    "AppTextBrush" => dark ? Microsoft.UI.Colors.WhiteSmoke : Microsoft.UI.ColorHelper.FromArgb(255, 30, 34, 39),
                    _ => (Windows.UI.Color?)null
                };
                if (color is { } value) return new SolidColorBrush(value);
            }
            return (Brush)Application.Current.Resources[key];
        }
        Background = Resource("PanelSurfaceBrush");
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var title = new Grid { Background = Resource("SoftPanelBrush"), Padding = new Thickness(5, 3, 5, 3) };
        title.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(1),
            Background = Resource("AppAccentBrush"), HorizontalAlignment = HorizontalAlignment.Left });
        title.Children.Add(new Border { Width = 16, Height = 2, Background = Resource("AppTextBrush"),
            Opacity = .35, HorizontalAlignment = HorizontalAlignment.Right });
        Children.Add(title);
        var body = new Grid { ColumnSpacing = 5 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var sidebar = new StackPanel { Background = Resource("SoftPanelBrush"), Padding = new Thickness(3, 6, 3, 0), Spacing = 5 * density };
        for (var index = 0; index < 5; index++)
            sidebar.Children.Add(new Border { Height = 3 * density, CornerRadius = new CornerRadius(1),
                Background = Resource(index == 1 ? "AppAccentBrush" : "AppTextBrush"), Opacity = index == 1 ? 1 : .25 });
        body.Children.Add(sidebar);
        var rows = new StackPanel { Spacing = 4 * density, Padding = new Thickness(0, 2, 4, 0) };
        rows.Children.Add(new TextBlock { Text = "Aa", FontSize = 18 * density, Foreground = Resource("AppTextBrush"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsTextScaleFactorEnabled = false });
        for (var index = 0; index < 6; index++)
        {
            var row = new Grid { Height = 5 * density, ColumnSpacing = 3 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5 * density) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new Border { Background = Resource("AppAccentBrush"), CornerRadius = new CornerRadius(1), Opacity = .5 });
            var line = new Border { Height = 2 * density, Background = Resource("AppTextBrush"), Opacity = .3,
                Margin = new Thickness(0, 0, index % 2 == 0 ? 3 : 12, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(line, 1);
            row.Children.Add(line);
            rows.Children.Add(row);
        }
        Grid.SetColumn(rows, 1);
        body.Children.Add(rows);
        Grid.SetRow(body, 1);
        Children.Add(body);
    }
}
