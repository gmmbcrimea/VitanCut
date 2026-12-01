using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VitanCut.WinUI.Services;
using Windows.System;
using Windows.UI.Core;

namespace VitanCut.WinUI.Views;

public sealed partial class ProductWindow
{
    private readonly HashSet<DetailRow> _clipboardSelection = [];
    private DetailRow? _clipboardAnchor;
    private static bool ClipboardModifierDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    private void CopySelectedDetails()
    {
        if (_editorClosed || _saving || _materialPickerOpen) return;
        var viewport = HoldCommandViewport();
        try
        {
            ProjectClipboard.CopyDetails(_sourceProduct, _detailRows.Where(r =>
                _clipboardSelection.Contains(r)).Select(r => r.Detail));
        }
        finally { ReleaseCommandViewport(viewport); }
    }

    private async void PasteCopiedDetails()
    {
        if (_editorClosed || _saving || _materialPickerOpen || _confirmingDetailDelete || !ProjectClipboard.HasDetails) return;
        var viewport = HoldCommandViewport();
        try
        {
            var copies = ProjectClipboard.PasteDetails(_sourceProduct);
            _sourceProduct.Details.AddRange(copies);
            UpdateSummary(reconcileRows: true);
            if (copies.LastOrDefault() is { } last && _detailRows.FirstOrDefault(r => r.Detail == last) is { } row)
            {
                _clipboardSelection.Clear();
                foreach (var inserted in _detailRows.Where(r => copies.Contains(r.Detail))) _clipboardSelection.Add(inserted);
                _selectedDetailRow = row;
                _clipboardAnchor = row;
                UpdateDetailSelectionVisuals();
                var done = new System.Threading.Tasks.TaskCompletionSource();
                if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
                {
                    try
                    {
                        if (!_editorClosed && _selectedDetailRow == row && _detailEditor.Contains(row.Detail))
                            await RevealPastedRow(row, viewport);
                    }
                    catch (Exception error) { done.TrySetException(error); }
                    finally { done.TrySetResult(); }
                })) done.TrySetResult();
                await done.Task;
            }
        }
        catch (Exception error)
        {
            await new ContentDialog { XamlRoot = Root.XamlRoot, Title = UiText.Get("Не удалось сохранить"),
                Content = error.Message, CloseButtonText = UiText.Get("Понятно") }.ShowAsync();
        }
        finally { ReleaseCommandViewport(viewport); }
    }

    private void SelectClipboardRow(DetailRow row)
    {
        bool Down(VirtualKey key) => ClipboardModifierDown(key);
        if (Down(VirtualKey.Shift) && _clipboardAnchor is { } anchor)
        {
            var start = _detailRows.IndexOf(anchor);
            var end = _detailRows.IndexOf(row);
            if (!Down(VirtualKey.Control)) _clipboardSelection.Clear();
            for (var i = Math.Min(start, end); i <= Math.Max(start, end) && i >= 0; i++) _clipboardSelection.Add(_detailRows[i]);
        }
        else if (Down(VirtualKey.Control))
        {
            if (!_clipboardSelection.Remove(row)) _clipboardSelection.Add(row);
            _clipboardAnchor = row;
        }
        else
        {
            _clipboardSelection.Clear();
            _clipboardSelection.Add(row);
            _clipboardAnchor = row;
        }
        _selectedDetailRow = row;
        UpdateDetailSelectionVisuals();
    }
}
