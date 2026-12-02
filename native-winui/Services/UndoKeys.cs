using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace VitanCut.WinUI.Services;

internal static class UndoKeys
{
    internal static DependencyObject? InputOwner(XamlRoot? root)
    {
        if (root is null) return null;
        DependencyObject? input = null;
        for (var node = FocusManager.GetFocusedElement(root) as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is NumberBox or PasswordBox or RichEditBox) return node;
            if (node is TextBox) input = node;
        }
        return input;
    }

    internal static void Attach(UIElement scope, Func<bool> undo)
    {
        scope.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, args) =>
        {
            bool Down(VirtualKey key) => (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;
            if (args.Key != VirtualKey.Z || !Down(VirtualKey.Control) || Down(VirtualKey.Shift) || Down(VirtualKey.Menu)) return;
            for (var node = FocusManager.GetFocusedElement(scope.XamlRoot) as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
                if (node is PasswordBox or RichEditBox || node is TextBox { CanUndo: true }) return;
            if (scope.XamlRoot is not { } root || VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any()) return;
            args.Handled = undo();
        }), true);
    }
}
