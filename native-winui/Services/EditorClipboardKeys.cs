using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace VitanCut.WinUI.Services;

public static class EditorClipboardKeys
{
    public static void Attach(UIElement scope, Action copy, Action paste)
    {
        Add(VirtualKey.C, copy);
        Add(VirtualKey.V, paste);
        void Add(VirtualKey key, Action action)
        {
            var shortcut = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control, ScopeOwner = scope };
            shortcut.Invoked += (_, args) =>
            {
                for (var node = FocusManager.GetFocusedElement(scope.XamlRoot) as DependencyObject;
                     node is not null; node = VisualTreeHelper.GetParent(node))
                    if (node is TextBox or NumberBox or PasswordBox) return;
                action();
                args.Handled = true;
            };
            scope.KeyboardAccelerators.Add(shortcut);
        }
    }
}
