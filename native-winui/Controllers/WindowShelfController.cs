using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VitanCut.WinUI.Services;
using WinRT.Interop;

namespace VitanCut.WinUI.Controllers;

public sealed class WindowShelfController(Window owner, StackPanel panel, Border? surface = null) : IDisposable
{
    private readonly Window _owner = owner;
    private readonly StackPanel _panel = panel;
    private readonly Border? _surface = surface;
    private void RefreshSurface()
    {
        if (_surface is not null)
            _surface.Background = _entries.Count == 0 ? null : (Brush)Application.Current.Resources["SectionSurfaceBrush"];
    }
    private readonly Dictionary<Window, Entry> _entries = [];
    private bool _disposed;
    private Window? _active;
    private void SetActive(Window? window)
    {
        _active = window;
        foreach (var item in _entries) item.Value.SetActive(ReferenceEquals(item.Key, window));
    }

    public void Track(Window window)
    {
        if (_disposed || window is Views.StartupWindow || _entries.ContainsKey(window)) return;
        var entry = new Entry(this, window);
        _entries.Add(window, entry);
        entry.SetActive(ReferenceEquals(_active, window));
        _panel.Children.Add(entry.Card);
        RefreshSurface();
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var entry in _entries.Values.ToArray()) entry.Dispose();
        _entries.Clear();
        _panel.Children.Clear();
        RefreshSurface();
    }

    private sealed class Entry : IDisposable
    {
        private readonly WindowShelfController _shelf;
        private readonly Window _window;
        private readonly IntPtr _hwnd;
        private readonly SubclassProc _proc;
        private readonly Border _preview;
        private readonly TextBlock _title;
        private IntPtr _thumbnail;
        private bool _maximized;
        private bool _closed;
        private ScrollViewer? _scroll;
        private const uint SubclassId = 0x56435348;
        public Border Card { get; }
        private static string CardTitle(string title)
        {
            const string prefix = "Vitan-Cut - ";
            return title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? title[prefix.Length..] : title;
        }

        internal Entry(WindowShelfController shelf, Window window)
        {
            _shelf = shelf; _window = window;
            _hwnd = WindowNative.GetWindowHandle(window);
            _proc = WindowProc;
            _preview = new Border { Height = 48, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Child = new Image { Source = new BitmapImage(new Uri("ms-appx:///Assets/logo.png")), Height = 32, Stretch = Stretch.Uniform } };
            _title = new TextBlock { Text = CardTitle(window.Title), FontSize = 13, MaxLines = 2,
                HorizontalAlignment = HorizontalAlignment.Stretch, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight, LineHeight = 18, Height = 36, MinHeight = 36 };
            var open = new Button { Content = new FontIcon { Glyph = "\uE8A7", FontSize = 12 }, MinWidth = 28, Width = 28, Height = 26, MinHeight = 26, Padding = new Thickness(0) };
            var close = new Button { Content = new FontIcon { Glyph = "\uE8BB", FontSize = 12 }, MinWidth = 28, Width = 28, Height = 26, MinHeight = 26, Padding = new Thickness(0) };
            ToolTipService.SetToolTip(open, UiText.Get("Открыть")); ToolTipService.SetToolTip(close, UiText.Get("Закрыть"));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(open, UiText.Get("Открыть") + ": " + window.Title);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(close, UiText.Get("Закрыть") + ": " + window.Title);
            open.Click += (_, _) => Restore();
            close.Click += (_, _) =>
            {
                if (_closed) return;
                if (_window is Views.ProductWindow product)
                {
                    Restore();
                    product.RequestEditorClose();
                }
                else
                {
                    ReturnForegroundToOwner();
                    _window.Close();
                }
            };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            actions.Children.Add(open); actions.Children.Add(close);
            var content = new StackPanel { Spacing = 4 };
            content.Children.Add(_preview); content.Children.Add(_title); content.Children.Add(actions);
            Card = new Border { Padding = new Thickness(4), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                BorderBrush = null, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Child = content };
            Card.Tapped += (_, args) =>
            {
                for (DependencyObject? node = args.OriginalSource as DependencyObject; node is not null && node != Card; node = VisualTreeHelper.GetParent(node))
                    if (node is Button) return;
                Restore();
                args.Handled = true;
            };
            ToolTipService.SetToolTip(Card, CardTitle(window.Title));
            SetWindowSubclass(_hwnd, _proc, SubclassId, IntPtr.Zero);
            _maximized = (window.AppWindow.Presenter as OverlappedPresenter)?.State == OverlappedPresenterState.Maximized;
            window.AppWindow.Changed += Changed;
            if (window is Views.ProductWindow editor) editor.EditorClosing += ReturnForegroundToOwner;
            else window.AppWindow.Closing += Closing;
            window.Closed += Closed;
            window.Activated += Activated;
            Card.LayoutUpdated += UpdateThumbnail;
            for (DependencyObject? node = _shelf._panel; node is not null; node = VisualTreeHelper.GetParent(node))
                if (node is ScrollViewer scroll) { _scroll = scroll; break; }
            if (_scroll is not null) _scroll.ViewChanged += Scrolled;
            _shelf._owner.Activated += OwnerActivated;
            if (DwmRegisterThumbnail(WindowNative.GetWindowHandle(_shelf._owner), _hwnd, out _thumbnail) == 0)
                _preview.Child = null;
        }

        internal void SetActive(bool active)
        {
            var accent = _shelf._owner is MainWindow main ? main.MainAccent : (SolidColorBrush)Application.Current.Resources["AppAccentBrush"];
            Card.BorderBrush = active ? accent : null;
            Card.Background = active && _shelf._owner.Content is FrameworkElement root && root.Resources.ContainsKey("ListViewItemBackgroundSelected")
                ? (Brush)root.Resources["ListViewItemBackgroundSelected"]
                : new SolidColorBrush(active ? accent.Color : Microsoft.UI.Colors.Transparent) { Opacity = .14 };
        }

        private void Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated) _shelf.SetActive(_window);
            else if (ReferenceEquals(_shelf._active, _window)) _shelf.SetActive(null);
        }

        private void RefreshTitle()
        {
            _title.Text = CardTitle(_window.Title).Replace('\r', ' ').Replace('\n', ' ');
        }

        private void Restore()
        {
            if (_closed) return;
            ShowWindow(_hwnd, _maximized ? 3 : IsIconic(_hwnd) ? 9 : 5);
            _window.Activate();
            SetForegroundWindow(_hwnd);
        }

        private IntPtr WindowProc(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam, UIntPtr id, IntPtr data)
        {
            if (!_closed && message == 0x112 && (wparam.ToUInt64() & 0xFFF0) == 0xF020)
            {
                _maximized = (_window.AppWindow.Presenter as OverlappedPresenter)?.State == OverlappedPresenterState.Maximized;
                ReturnForegroundToOwner();
                ShowWindow(hwnd, 0);
                return IntPtr.Zero;
            }
            return DefSubclassProc(hwnd, message, wparam, lparam);
        }

        private void Closing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (!args.Cancel) ReturnForegroundToOwner();
        }

        private void ReturnForegroundToOwner()
        {
            if (_closed || _shelf._disposed || GetForegroundWindow() != _hwnd) return;
            var owner = WindowNative.GetWindowHandle(_shelf._owner);
            if (owner != IntPtr.Zero && _shelf._owner.AppWindow.IsVisible && !IsIconic(owner))
                SetForegroundWindow(owner);
        }

        private void Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (_closed) return;
            RefreshTitle();
            ToolTipService.SetToolTip(Card, CardTitle(_window.Title));
            var state = (_window.AppWindow.Presenter as OverlappedPresenter)?.State;
            if (state == OverlappedPresenterState.Minimized) ShowWindow(_hwnd, 0);
            else if (_window.AppWindow.IsVisible) _maximized = state == OverlappedPresenterState.Maximized;
        }

        private void OwnerActivated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated) _shelf.SetActive(null);
            UpdateThumbnail(null, null);
        }
        private void Scrolled(object? sender, ScrollViewerViewChangedEventArgs args) => UpdateThumbnail(null, null);

        private void UpdateThumbnail(object? sender, object? args)
        {
            if (_closed || _thumbnail == IntPtr.Zero || _preview.XamlRoot is not { } root) return;
            var bounds = _preview.TransformToVisual(_shelf._owner.Content).TransformBounds(new Windows.Foundation.Rect(0, 0, _preview.ActualWidth, _preview.ActualHeight));
            var visible = bounds.Width > 0 && bounds.Height > 0;
            // Clip thumbnails to the scrolling viewport; DWM draws outside the XAML tree.
            for (DependencyObject? node = _preview; node is not null; node = VisualTreeHelper.GetParent(node))
                if (node is ScrollViewer scroll)
                {
                    var viewport = scroll.TransformToVisual(_shelf._owner.Content).TransformBounds(new Windows.Foundation.Rect(0, 0, scroll.ActualWidth, scroll.ActualHeight));
                    visible &= bounds.Top >= viewport.Top && bounds.Bottom <= viewport.Bottom;
                }
            var scale = root.RasterizationScale;
            if (DwmQueryThumbnailSourceSize(_thumbnail, out var size) == 0 && size.Width > 0 && size.Height > 0)
            {
                var fit = Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
                var width = size.Width * fit; var height = size.Height * fit;
                bounds = new Windows.Foundation.Rect(bounds.X + (bounds.Width - width) / 2,
                    bounds.Y + (bounds.Height - height) / 2, width, height);
            }
            var properties = new ThumbnailProperties { Flags = 1 | 4 | 8 | 16, Visible = visible,
                Opacity = 255, SourceClientOnly = true,
                Destination = new NativeRect { Left = (int)(bounds.Left * scale), Top = (int)(bounds.Top * scale), Right = (int)(bounds.Right * scale), Bottom = (int)(bounds.Bottom * scale) } };
            DwmUpdateThumbnailProperties(_thumbnail, ref properties);
        }

        private void Closed(object sender, WindowEventArgs args)
        {
            Dispose(); _shelf._entries.Remove(_window); _shelf._panel.Children.Remove(Card);
            _shelf.RefreshSurface();
            if (ReferenceEquals(_shelf._active, _window)) _shelf.SetActive(null);
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            RemoveWindowSubclass(_hwnd, _proc, SubclassId);
            _window.AppWindow.Changed -= Changed;
            if (_window is Views.ProductWindow editor) editor.EditorClosing -= ReturnForegroundToOwner;
            else _window.AppWindow.Closing -= Closing;
            _window.Closed -= Closed;
            _window.Activated -= Activated;
            Card.LayoutUpdated -= UpdateThumbnail;
            if (_scroll is not null) _scroll.ViewChanged -= Scrolled;
            _shelf._owner.Activated -= OwnerActivated;
            if (_thumbnail != IntPtr.Zero) { DwmUnregisterThumbnail(_thumbnail); _thumbnail = IntPtr.Zero; }
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] private struct ThumbnailProperties
    {
        public uint Flags; public NativeRect Destination, Source; public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool SourceClientOnly;
    }
    private delegate IntPtr SubclassProc(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc callback, uint id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc callback, uint id);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out NativeSize size);
}
