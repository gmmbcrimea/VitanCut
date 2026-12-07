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
    private readonly SubclassProc _ownerProc;
    private const uint OwnerSubclassId = 0x56434F41;
    public bool HasOpenEditors => _windows.Any(window => window is Views.ProductWindow or Views.CreateProjectWindow);
    internal IReadOnlyCollection<Window> OpenWindows => _windows.ToArray();

    public OwnedWindowActivator(Window owner, Action<Window>? opened = null)
    {
        _owner = owner;
        _opened = opened;
        _ownerProc = OwnerWindowProc;
        SetWindowSubclass(WindowNative.GetWindowHandle(owner), _ownerProc, OwnerSubclassId, IntPtr.Zero);
        owner.Closed += (_, _) =>
        {
            RemoveWindowSubclass(WindowNative.GetWindowHandle(owner), _ownerProc, OwnerSubclassId);
            foreach (var window in _windows.ToArray()) Untrack(window);
        };
    }

    private IntPtr OwnerWindowProc(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam, UIntPtr id, IntPtr data)
    {
        // Only a new mouse activation expresses intent to raise the main window.
        // Window.Activated can also arrive while an opening click is unwinding.
        if (message == 0x21 && !_changingOwnership && _activationDepth == 0)
        {
        _changingOwnership = true;
        try
        {
        foreach (var child in _windows)
            if (child is not Views.StartupWindow)
                SetWindowLongPtr(WindowNative.GetWindowHandle(child), GwlHwndParent, IntPtr.Zero);
        BringWindowToTop(hwnd);
        }
        finally { _changingOwnership = false; }
        }
        return DefSubclassProc(hwnd, message, wparam, lparam);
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

    public void Activate(Window window, bool maximize = false)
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
        // Finalize the presenter only after ownership, chrome and the visible HWND are ready.
        if (maximize && window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            presenter.Maximize();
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
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    private delegate IntPtr SubclassProc(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam);
}
