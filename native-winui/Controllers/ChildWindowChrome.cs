using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace VitanCut.WinUI.Controllers;

public static class ChildWindowChrome
{
    private static readonly ConditionalWeakTable<Window, Registration> Registrations = new();
    public static void Attach(Window window)
    {
        if (window is Views.StartupWindow) return;
        Registrations.GetValue(window, static value => new Registration(value));
    }

    private sealed class Registration
    {
        private bool _closed;
        internal Registration(Window window)
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon.ico");
            if (File.Exists(iconPath)) window.AppWindow.SetIcon(iconPath);
            if (window.ExtendsContentIntoTitleBar || window.Content is not FrameworkElement content) return;
            var root = new Grid { RequestedTheme = content.RequestedTheme,
                Background = content is Panel panel ? panel.Background : null };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var drag = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Margin = new Thickness(12, 0, 144, 0), ColumnSpacing = 8 };
            drag.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            drag.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = new Image { Width = 18, Height = 18, Stretch = Stretch.Uniform,
                Source = new BitmapImage(new Uri("ms-appx:///Assets/logo.png")) };
            var title = new TextBlock { Text = window.Title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(title, 1);
            drag.Children.Add(icon); drag.Children.Add(title);
            window.Content = null;
            Grid.SetRow(content, 1);
            root.Children.Add(content); root.Children.Add(drag);
            window.Content = root;
            window.ExtendsContentIntoTitleBar = true;
            window.SetTitleBar(drag);
            var appWindow = window.AppWindow;
            void Refresh()
            {
                if (_closed) return;
                var bar = appWindow.TitleBar;
                var dark = root.ActualTheme == ElementTheme.Dark;
                bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
                bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
                bar.ButtonForegroundColor = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
                bar.ButtonInactiveForegroundColor = dark ? Microsoft.UI.Colors.LightGray : Microsoft.UI.Colors.DimGray;
                bar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(35, 128, 128, 128);
                bar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(65, 128, 128, 128);
                title.Text = window.Title;
                title.Foreground = (Brush)Application.Current.Resources["AppTextBrush"];
                var scale = root.XamlRoot?.RasterizationScale ?? 1;
                drag.Margin = new Thickness(12, 0, Math.Max(138, bar.RightInset / scale + 8), 0);
            }
            RoutedEventHandler loaded = (_, _) => Refresh();
            Windows.Foundation.TypedEventHandler<FrameworkElement, object> themeChanged = (_, _) => Refresh();
            SizeChangedEventHandler sizeChanged = (_, _) => Refresh();
            root.Loaded += loaded;
            root.ActualThemeChanged += themeChanged;
            root.SizeChanged += sizeChanged;
            Windows.Foundation.TypedEventHandler<Microsoft.UI.Windowing.AppWindow, Microsoft.UI.Windowing.AppWindowChangedEventArgs> changed = (_, _) => Refresh();
            appWindow.Changed += changed;
            window.Closed += (_, _) =>
            {
                _closed = true;
                appWindow.Changed -= changed;
                root.Loaded -= loaded;
                root.ActualThemeChanged -= themeChanged;
                root.SizeChanged -= sizeChanged;
            };
            Refresh();
        }
    }
}
