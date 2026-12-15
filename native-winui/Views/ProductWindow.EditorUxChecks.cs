#if VITANCUT_EDITOR_UX_CHECKS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Views;
public sealed partial class ProductWindow
{
    internal async Task CheckEditorSurfaceAsync(Action<bool, string> check)
    {
        var row = _detailRows[0];
        var boxes = row.FormulaBoxes.ToArray();
        check(boxes.Length == 2, "Length and width editors realized");
        boxes[0].Text = "(";
        await Task.Delay(100);
        check(boxes[0].Description is TextBlock && boxes[1].Description is null, "Length error appears beside length only");
        boxes[0].Text = "100";
        boxes[1].Text = "(";
        await Task.Delay(100);
        check(boxes[0].Description is null && boxes[1].Description is TextBlock, "Width error appears beside width only");
        boxes[1].Text = "200";
        await Task.Delay(100);
        check(boxes.All(box => box.Description is null), "Correcting formulas clears errors");
        _fixedNameBoxes[0].Text = "Fixed test";
        _fixedValueBoxes[0].Value = 123;
        FixedSizesCard.IsExpanded = false;
        await Task.Delay(100);
        FixedSizesCard.IsExpanded = true;
        await Task.Delay(100);
        check(_fixedNameBoxes[0].Text == "Fixed test" && _fixedValueBoxes[0].Value == 123, "Collapsing fixed sizes preserves values");
        check(ProductFieldsPanel.Children.Contains(PhotoActions) && ProductFieldsPanel.Children.Contains(ProductImagePreview), "Photo controls remain in the product card");
        for (var i = 0; i < 120; i++) _sourceProduct.Details.Add(new Detail { Name = "Row " + i, LengthExpr = "100", WidthExpr = "200" });
        UpdateSummary(reconcileRows: true);
        ProductScrollViewer.UpdateLayout();
        ProductScrollViewer.ChangeView(null, ProductScrollViewer.ScrollableHeight / 2, null, true);
        await Task.Delay(300);
        UpdateStickyDetailActions();
        check(StickyHeaderSlot.Children.Contains(DetailsHeaderBorder) && StickyDetailsToolbar.Visibility == Visibility.Visible, "Long table pins original column headers");
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter) presenter.Restore();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(780, 760));
        await Task.Delay(300);
        check(DetailsHorizontalScroll.Maximum > 0, "Narrow viewport offers real horizontal scrolling");
        DetailsHorizontalScroll.Value = Math.Min(100, DetailsHorizontalScroll.Maximum);
        await Task.Delay(100);
        check(((Microsoft.UI.Xaml.Media.TranslateTransform)DetailsHeaderBorder.RenderTransform).X == DetailsHorizontalOffset.X, "Horizontal header and row offsets remain identical");
        ProductScrollViewer.ChangeView(null, 0, null, true);
        await Task.Delay(200);
        UpdateStickyDetailActions();
        check(DetailsTable.Children.Contains(DetailsHeaderBorder), "Returning to top restores column headers");
    }

    internal async Task CheckBottomScrollAsync(Action<bool, string> check)
    {
        await Task.Delay(500);
        check(ProductScrollViewer.ActualHeight > 0, "Scroll viewport is laid out");
        async Task ReachBottom()
        {
            for (var i = 0; i < 80; i++)
            {
                var viewer = ProductScrollViewer;
                viewer.ChangeView(null, Math.Min(viewer.ScrollableHeight, viewer.VerticalOffset + 180), null, true);
                await Task.Delay(45);
                if (viewer.ScrollableHeight - viewer.VerticalOffset < 1) break;
            }
            await Task.Delay(200);
            var bottom = ProductScrollViewer.VerticalOffset;
            check(Math.Abs(ProductScrollViewer.ScrollableHeight - bottom) < 1, "Reached the bottom of the details list");
            ProductScrollViewer.ChangeView(null, ProductScrollViewer.ScrollableHeight, null, true);
            await Task.Delay(200);
            check(Math.Abs(ProductScrollViewer.VerticalOffset - bottom) < 1, "Bottom offset stays stable");
        }
        await ReachBottom();
        var count = _detailRows.Count;
        AddDetailClick(Root, new RoutedEventArgs());
        await Task.Delay(600);
        check(_detailRows.Count == count + 1, "Added a detail without closing the editor");
        await ReachBottom();
        ProductScrollViewer.ChangeView(null, ProductScrollViewer.VerticalOffset - 200, null, true);
        await Task.Delay(200);
        check(ProductScrollViewer.ScrollableHeight - ProductScrollViewer.VerticalOffset > 100, "Can scroll back up after adding a detail");
    }
}
#endif
