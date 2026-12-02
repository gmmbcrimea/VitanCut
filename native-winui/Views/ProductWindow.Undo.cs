using System.Text.Json;
using Microsoft.UI.Xaml;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI.Views;

public sealed partial class ProductWindow
{
    private readonly JsonUndoHistory _draftUndo = new();
    private string? _draftSnapshot;
    private DependencyObject? _undoInput;
    private bool _restoringDraft;

    private void InitializeUndo()
    {
        _draftSnapshot = JsonSerializer.Serialize(_sourceProduct);
        UndoKeys.Attach(Root, UndoProductAction);
        Root.GotFocus += (_, _) =>
        {
            var input = UndoKeys.InputOwner(Root.XamlRoot);
            if (!ReferenceEquals(input, _undoInput)) CaptureProductUndo(force: true);
            _undoInput = input;
        };
    }

    private void CaptureProductUndo(bool force = false)
    {
        if (_restoringDraft || _loading || _draftSnapshot is null || _editorClosed) return;
        if (!force && UndoKeys.InputOwner(Root.XamlRoot) is not null) return;
        SaveProductFields();
        var current = JsonSerializer.Serialize(_sourceProduct);
        _draftUndo.Record(_draftSnapshot, current);
        _draftSnapshot = current;
    }

    private bool UndoProductAction()
    {
        if (_restoringDraft || _editorClosed || _saving || _materialPickerOpen || _confirmingDetailDelete || _sortSource is not null) return false;
        CaptureProductUndo(force: true);
        if (_draftUndo.Count == 0) return false;
        _restoringDraft = true;
        var previous = JsonSerializer.Serialize(_sourceProduct);
        try
        {
            foreach (var target in _formulaFlyouts.Keys.ToList()) HideFormulaSuggestions(target);
            _detailViewRequests.Begin();
            var offset = ProductScrollViewer.VerticalOffset;
            FocusEditorAnchor();
            return _draftUndo.Undo(JsonSerializer.Serialize(_sourceProduct), json =>
            {
                var restored = JsonSerializer.Deserialize<Product>(json) ?? throw new InvalidDataException("Invalid product undo state");
                RestoreUndoProduct(restored);
                _clipboardSelection.Clear();
                _clipboardAnchor = _selectedDetailRow = null;
                FillProduct();
                UpdateSummary(reconcileRows: true);
                _draftSnapshot = JsonSerializer.Serialize(_sourceProduct);
                ProductScrollViewer.ChangeView(null, Math.Min(offset, ProductScrollViewer.ScrollableHeight), null, false);
            });
        }
        catch (Exception error)
        {
            RestoreUndoProduct(JsonSerializer.Deserialize<Product>(previous)!);
            FillProduct();
            UpdateSummary(reconcileRows: true);
            _draftSnapshot = previous;
            NotificationCenter.Publish("Не удалось отменить действие", error.Message);
            return true;
        }
        finally { _loading = false; _restoringDraft = false; }
    }

    private void RestoreUndoProduct(Product restored)
    {
        _loading = true;
        foreach (var property in typeof(Product).GetProperties().Where(property => property.CanRead && property.CanWrite))
            property.SetValue(_sourceProduct, property.GetValue(restored));
    }
}
