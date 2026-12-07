using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Controllers;
using WinRT.Interop;

internal static class WindowShelfChecks
{
    internal static async System.Threading.Tasks.Task RunAsync(Window owner)
    {
        var foregroundAllowed = GetForegroundWindow() == WindowNative.GetWindowHandle(owner);
        if (!foregroundAllowed) Console.WriteLine("SKIP: foreground checks require Windows to allow the test owner into the foreground");
        Application.Current.Resources["AppTextBrush"] = new SolidColorBrush(Microsoft.UI.Colors.Gray);
        Application.Current.Resources["AppAccentBrush"] = new SolidColorBrush(Microsoft.UI.Colors.DodgerBlue);
        Application.Current.Resources["SectionSurfaceBrush"] = new SolidColorBrush(Microsoft.UI.Colors.DarkGray);
        var panel = new StackPanel();
        var surface = new Border { Child = panel };
        surface.Width = 94;
        surface.HorizontalAlignment = HorizontalAlignment.Left;
        owner.Content = surface;
        using var shelf = new WindowShelfController(owner, panel, surface);
        Require(surface.Background is null, "Empty window shelf is transparent");
        var child = new Window { Title = "Vitan-Cut - Shelf test", Content = new Grid() };
        var originalContent = child.Content;
        ChildWindowChrome.Attach(child);
        var chrome = child.Content;
        ChildWindowChrome.Attach(child);
        Require(child.ExtendsContentIntoTitleBar && ReferenceEquals(chrome, child.Content), "Integrated child title bar is attached exactly once");
        Require(((Grid)chrome).Children.Contains(originalContent), "Integrated chrome preserves the original working area");
        Require(child.AppWindow.TitleBar.ButtonBackgroundColor?.A == 0 && child.AppWindow.TitleBar.ButtonInactiveBackgroundColor?.A == 0,
            "Native caption controls have no opaque background block");
        var windows = new OwnedWindowActivator(owner);
        var openingWindows = new OwnedWindowActivator(owner, shelf.Track);
        for (var index = 0; index < 8; index++)
        {
            var opening = new Window { Title = "Opening maximized editor " + index, Content = new Grid() };
            opening.AppWindow.Resize(new Windows.Graphics.SizeInt32(980, 760));
            openingWindows.Activate(opening, maximize: true);
            await System.Threading.Tasks.Task.Delay(250);
            var openingHandle = WindowNative.GetWindowHandle(opening);
            Require(IsWindowVisible(openingHandle) && !IsIconic(openingHandle) && IsZoomed(openingHandle), "Maximized editor remains visible after first activation and shelf tracking: " + index);
            opening.Close();
        }
        windows.Activate(child);
        await System.Threading.Tasks.Task.Delay(150);
        if (foregroundAllowed)
        {
            Require(GetForegroundWindow() == WindowNative.GetWindowHandle(child), "Opening a child keeps the child in the foreground");
            SendMessage(WindowNative.GetWindowHandle(owner), 0x21, UIntPtr.Zero, new IntPtr(0x02010001));
            owner.Activate();
            await System.Threading.Tasks.Task.Delay(150);
            Require(GetWindow(WindowNative.GetWindowHandle(child), 4) == IntPtr.Zero && GetForegroundWindow() == WindowNative.GetWindowHandle(owner),
                "Mouse activation of the parent removes the child always-above constraint and raises the parent");
            child.Activate();
            await System.Threading.Tasks.Task.Delay(150);
            Require(GetWindow(WindowNative.GetWindowHandle(child), 4) == WindowNative.GetWindowHandle(owner),
                "Activating the child restores its parent relationship");
        }
        shelf.Track(child); shelf.Track(child);
        Require(panel.Children.Count == 1, "Open window creates exactly one card");
        Require(surface.Background is not null, "Window shelf receives its own background when populated");
        var hwnd = WindowNative.GetWindowHandle(child);
        ShowWindow(hwnd, 4);
        GetWindowRect(hwnd, out var before);
        SendMessage(hwnd, 0x112, new UIntPtr(0xF020), IntPtr.Zero);
        Require(!IsWindowVisible(hwnd) && !IsIconic(hwnd), "Minimize hides the child without an iconic title-bar strip");
        var card = (Border)panel.Children[0];
        var content = (StackPanel)card.Child;
        var title = (TextBlock)content.Children[1];
        Require(card.BorderBrush is null, "Inactive window cards have no outline");
        Require(title.Text == "Shelf test", "Window card omits the application title prefix");
        Require(title.FontSize == 13 && title.MaxLines == 2 && title.HorizontalAlignment == HorizontalAlignment.Stretch,
            "Window card title uses larger text across the full width with at most two lines");
        Require(title.Height == 36 && title.LineHeight == 18 && title.LineStackingStrategy == LineStackingStrategy.BlockLineHeight,
            "Two title lines have explicit, unclipped layout space");
        var settings = new Window { Title = "Настройки", Content = new Grid() };
        shelf.Track(settings);
        var settingsCard = (Border)panel.Children[1];
        settingsCard.Width = 94;
        settingsCard.Measure(new Windows.Foundation.Size(94, double.PositiveInfinity));
        settingsCard.Arrange(new Windows.Foundation.Rect(0, 0, 94, 160));
        settingsCard.UpdateLayout();
        await System.Threading.Tasks.Task.Delay(50);
        var settingsTitle = (TextBlock)((StackPanel)settingsCard.Child).Children[1];
        Require(settingsTitle.Text == "Настройки" && settingsTitle.TextWrapping == TextWrapping.Wrap && settingsTitle.MaxLines == 2,
            "Short window titles have no injected line break and use native wrapping");
        var measured = new TextBlock { Text = settingsTitle.Text, FontSize = settingsTitle.FontSize,
            FontFamily = settingsTitle.FontFamily, FontWeight = settingsTitle.FontWeight };
        measured.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var available = settingsCard.ActualWidth - settingsCard.Padding.Left - settingsCard.Padding.Right
            - settingsCard.BorderThickness.Left - settingsCard.BorderThickness.Right;
        Require(measured.DesiredSize.Width <= available,
            "Settings title fits on one line within the available card width");
        settings.Close();
        var actions = (StackPanel)content.Children[2];
        var open = (Button)actions.Children[0];
        ((IInvokeProvider)new ButtonAutomationPeer(open).GetPattern(PatternInterface.Invoke)).Invoke();
        Require(IsWindowVisible(hwnd), "Open action restores the hidden window");
        if (foregroundAllowed) Require(card.BorderBrush is not null && card.Background is not null, "Focused child window receives accent outline and fill");
        GetWindowRect(hwnd, out var after);
        Require(before.Equals(after), "Restoring preserves the original window position and size");
        ShowWindow(hwnd, 3);
        SendMessage(hwnd, 0x112, new UIntPtr(0xF020), IntPtr.Zero);
        ((IInvokeProvider)new ButtonAutomationPeer(open).GetPattern(PatternInterface.Invoke)).Invoke();
        Require(IsZoomed(hwnd), "Restoring preserves maximized state");
        var close = (Button)actions.Children[1];
        ((IInvokeProvider)new ButtonAutomationPeer(close).GetPattern(PatternInterface.Invoke)).Invoke();
        Require(panel.Children.Count == 0, "Close action removes the window card");
        Require(surface.Background is null, "Closing the last window makes the shelf transparent again");
    }
    private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); Console.WriteLine("PASS: " + message); }
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam);
}

namespace VitanCut.WinUI.Services { public static class UiText { public static string Get(string text) => text; } }
namespace VitanCut.WinUI.Views
{
    public sealed class StartupWindow : Window { }
    public sealed class ProductWindow : Window { }
    public sealed class CreateProjectWindow : Window { }
}
