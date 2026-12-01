using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace VitanCut.WinUI.Controllers;

/// <summary>
/// Makes child windows owned by the main window and reliably brings them to the foreground.
/// </summary>
public sealed class OwnedWindowActivator
{
    private const int GwlHwndParent = -8;
    private readonly Window _owner;
    private readonly Action<Window>? _opened;
    private readonly HashSet<Window> _windows = [];
    private bool _changingOwnership;
    private int _activationDepth;
    public bool HasOpenEditors => _windows.Any(window => window is Views.ProductWindow or Views.CreateProjectWindow);

    public OwnedWindowActivator(Window owner, Action<Window>? opened = null)
    {
        _owner = owner;
        _opened = opened;
        owner.Activated += OwnerActivated;
        owner.Closed += (_, _) =>
        {
            owner.Activated -= OwnerActivated;
            foreach (var window in _windows.ToArray()) Untrack(window);
        };
    }

    private void OwnerActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated || _changingOwnership || _activationDepth > 0 ||
            GetForegroundWindow() != WindowNative.GetWindowHandle(_owner)) return;
        // An owned HWND is always above its owner, regardless of which one has focus.
        _changingOwnership = true;
        try
        {
        foreach (var child in _windows)
            if (child is not Views.StartupWindow)
                SetWindowLongPtr(WindowNative.GetWindowHandle(child), GwlHwndParent, IntPtr.Zero);
        BringWindowToTop(WindowNative.GetWindowHandle(_owner));
        }
        finally { _changingOwnership = false; }
    }

    private void ChildActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated || sender is not Window child || !_windows.Contains(child)) return;
        var hwnd = WindowNative.GetWindowHandle(child);
        var parent = WindowNative.GetWindowHandle(_owner);
        if (GetWindow(hwnd, 4) == parent) return;
        _changingOwnership = true;
        try { SetWindowLongPtr(hwnd, GwlHwndParent, parent); }
        finally { _changingOwnership = false; }
    }

    private void ChildClosed(object sender, WindowEventArgs args)
    {
        if (sender is Window window) Untrack(window);
    }

    private void Untrack(Window window)
    {
        _windows.Remove(window);
        window.Activated -= ChildActivated;
        window.Closed -= ChildClosed;
    }

    public void Activate(Window window)
    {
        _activationDepth++;
        try
        {
        var child = WindowNative.GetWindowHandle(window);
        if (_windows.Add(window))
        {
            window.AppWindow.IsShownInSwitchers = false;
            window.Activated += ChildActivated;
            window.Closed += ChildClosed;
        }
        SetWindowLongPtr(child, GwlHwndParent, WindowNative.GetWindowHandle(_owner));
        ChildWindowChrome.Attach(window);
        _opened?.Invoke(window);
        window.Activate();
        BringWindowToTop(child);
        SetForegroundWindow(child);
        }
        finally { _activationDepth--; }
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr newLong);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
}
