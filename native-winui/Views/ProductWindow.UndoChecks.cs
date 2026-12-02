#if VITANCUT_UNDO_CHECKS
using Microsoft.UI.Xaml;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Views;

public sealed partial class ProductWindow
{
    internal void CheckDraftUndo(Action<bool, string> check)
    {
        FocusEditorAnchor();
        var count = _sourceProduct.Details.Count;
        AddDetailClick(Root, new RoutedEventArgs());
        FocusEditorAnchor();
        check(UndoProductAction() && _sourceProduct.Details.Count == count && _detailRows.Count == count,
            "Undo removes a newly added detail and reconciles visible rows");
        _sourceProduct.Details.Add(new Detail { Name = "A", LengthExpr = "200", WidthExpr = "300" });
        _sourceProduct.Details.Add(new Detail { Name = "B", LengthExpr = "400", WidthExpr = "500" });
        UpdateSummary(reconcileRows: true);
        CaptureProductUndo(force: true);
        var first = _sourceProduct.Details[^2];
        var second = _sourceProduct.Details[^1];
        _sourceProduct.Details.Reverse();
        UpdateSummary(reconcileRows: true);
        CaptureProductUndo(force: true);
        check(UndoProductAction() && _sourceProduct.Details[^2].Id == first.Id && _sourceProduct.Details[^1].Id == second.Id,
            "Undo restores detail order and stable identifiers after reordering");
        _sourceProduct.Details[^1].LengthExpr = "sqrt(100) ^ 2";
        UpdateSummary();
        CaptureProductUndo(force: true);
        check(UndoProductAction() && _sourceProduct.Details[^1].LengthExpr == "400",
            "Undo restores formulas after reordered rows are rebound");
        for (var index = 0; index < 25; index++)
        {
            _sourceProduct.Details[^1].Name = "Changed " + index;
            CaptureProductUndo(force: true);
        }
        var undone = 0;
        while (UndoProductAction()) undone++;
        check(undone == 20 && _sourceProduct.Details[^1].Name == "Changed 4", "Product window retains twenty logical changes");
    }
}
#endif
