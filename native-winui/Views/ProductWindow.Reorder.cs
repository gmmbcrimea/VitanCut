using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Services;
using Windows.Foundation;

namespace VitanCut.WinUI.Views;

public sealed partial class ProductWindow
{
    private static readonly object DetailDragHandle = new();
    private Border? _detailDropMarker;
    private Canvas _sortLayer = null!;
    private Border? _sortImage;
    private Microsoft.UI.Composition.CompositionVisualSurface? _sortSurface;
    private Border? _sortSlot;
    private DetailRow? _sortSource, _sortTarget;
    private bool _sortAfter, _sortSettling;
    private Windows.Foundation.Point _sortPoint, _sortGrab;
    private double _sortScroll;
    private int _sortVersion;
    private UIElement? _sortHandle;
    private readonly Dictionary<DetailRow, Rect> _sortBounds = [];
    private readonly Dictionary<UIElement, float> _sortTranslations = [];
    private bool _restoringSortViewport;

    private static void InitializeDetailTranslation(UIElement element)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        ElementCompositionPreview.GetElementVisual(element).Properties.InsertVector3("Translation", System.Numerics.Vector3.Zero);
    }

    private void KeepSortViewport(object? sender, object args)
    {
        var expected = _commandScrollOffset ?? (_sortSource is not null ? _sortScroll : (double?)null);
        if (expected is null || _restoringSortViewport || _editorClosed ||
            Math.Abs(ProductScrollViewer.VerticalOffset - expected.Value) < 0.5) return;
        _restoringSortViewport = true;
        try
        {
            TraceMaterial("editor.scroll-guard", _sortSource?.Detail ?? _selectedDetailRow?.Detail,
                $"expected={expected:R};actual={ProductScrollViewer.VerticalOffset:R}");
            ProductScrollViewer.ChangeView(null, expected, null, true);
            ProductScrollViewer.UpdateLayout();
        }
        finally { _restoringSortViewport = false; }
    }

    private void ConfigureDetailReorderViewport()
    {
        _sortLayer = new Canvas { IsHitTestVisible = false };
        Grid.SetRowSpan(_sortLayer, 3);
        Canvas.SetZIndex(_sortLayer, 100);
        Root.Children.Add(_sortLayer);
        ProductScrollViewer.BringIntoViewRequested += (_, e) =>
        {
            if (_sortSource is null && _commandScrollOffset is null) return;
            TraceMaterial("editor.bring-into-view-blocked", _sortSource?.Detail ?? _selectedDetailRow?.Detail, e.TargetElement?.GetType().Name);
            e.Handled = true;
        };
        ProductScrollViewer.ViewChanged += KeepSortViewport;
        Closed += (_, _) => EndPointerSort();
    }

    private void ClearDetailDropMarker() => _detailDropMarker = null;

    private void ConfigureDetailDrag(Border border, Grid nameCell)
    {
        var handle = new Border { Width = 20, Height = 28, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Tag = DetailDragHandle, Child = new FontIcon { Glyph = "\uE700", FontSize = 14, Opacity = 0.6 } };
        ToolTipService.SetToolTip(handle, UiText.Get("Изменить порядок"));
        nameCell.Children.Add(handle);
        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed || _sortSource is not null ||
                _saving || _editorClosed || _materialPickerOpen || border.Tag is not DetailRow row) return;
            if (!handle.CapturePointer(e.Pointer)) return;
            _sortHandle = handle;
            e.Handled = true;
            _detailViewRequests.Begin();
            _sortSource = _sortTarget = row;
            _sortAfter = false;
            _sortScroll = ProductScrollViewer.VerticalOffset;
            TraceMaterial("reorder.pointer-start", row.Detail, $"offset={_sortScroll:R}");
            CompositionTarget.Rendering += KeepSortViewport;
            _sortPoint = e.GetCurrentPoint(Root).Position;
            _sortGrab = e.GetCurrentPoint(border).Position;
            _sortBounds.Clear();
            foreach (var item in _detailRows)
                if (item.Container is { IsLoaded: true } view)
                    _sortBounds[item] = view.TransformToVisual(Root).TransformBounds(new Rect(0, 0, view.ActualWidth, view.ActualHeight));
            _sortBounds[row] = border.TransformToVisual(Root).TransformBounds(new Rect(0, 0, border.ActualWidth, border.ActualHeight));
            ++_sortVersion;
            try
            {
                if (border.Child is not FrameworkElement content) { EndPointerSort(); return; }
                // Capture only the content visual; hiding its parent row does not hide this surface.
                var sourceVisual = ElementCompositionPreview.GetElementVisual(content);
                var compositor = sourceVisual.Compositor;
                _sortSurface = compositor.CreateVisualSurface();
                _sortSurface.SourceVisual = sourceVisual;
                _sortSurface.SourceSize = new System.Numerics.Vector2((float)content.ActualWidth, (float)content.ActualHeight);
                _sortSlot = new Border { Width = border.ActualWidth, Height = border.ActualHeight,
                    CornerRadius = new CornerRadius(6), Background = (Brush)Application.Current.Resources["AppAccentBrush"], Opacity = 0.16 };
                _sortImage = new Border { Width = border.ActualWidth, Height = border.ActualHeight, Opacity = 0.96,
                    CornerRadius = border.CornerRadius, Background = (Brush)Application.Current.Resources["SectionSurfaceBrush"],
                    BorderBrush = border.BorderBrush, BorderThickness = border.BorderThickness };
                var sprite = compositor.CreateSpriteVisual();
                sprite.Brush = compositor.CreateSurfaceBrush(_sortSurface);
                sprite.Size = _sortSurface.SourceSize;
                sprite.Offset = new System.Numerics.Vector3((float)(border.Padding.Left + border.BorderThickness.Left),
                    (float)(border.Padding.Top + border.BorderThickness.Top), 0);
                ElementCompositionPreview.SetElementChildVisual(_sortImage, sprite);
                _sortLayer.Children.Add(_sortSlot);
                _sortLayer.Children.Add(_sortImage);
                AnimateSortLift(_sortImage);
                border.Opacity = 0;
                UpdatePointerSort();
            }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
            { EndPointerSort(); handle.ReleasePointerCaptures(); }
        };
        handle.PointerMoved += (_, e) =>
        {
            if (_sortSource is null || _sortSettling || !ReferenceEquals(_sortHandle, handle)) return;
            _sortPoint = e.GetCurrentPoint(Root).Position;
            UpdatePointerSort();
            e.Handled = true;
        };
        handle.PointerReleased += async (_, e) =>
        {
            if (_sortSource is null || _sortSettling || !ReferenceEquals(_sortHandle, handle)) return;
            e.Handled = true;
            await CompletePointerSort();
            handle.ReleasePointerCaptures();
        };
        handle.PointerCaptureLost += (_, _) => { if (!_sortSettling && ReferenceEquals(_sortHandle, handle)) EndPointerSort(); };
        handle.PointerCanceled += (_, _) => { if (ReferenceEquals(_sortHandle, handle)) EndPointerSort(); };
    }

    private void UpdatePointerSort()
    {
        if (_sortSource is not { } source || _sortImage is null || _sortSlot is null) return;
        if (!_sortBounds.TryGetValue(source, out var sourceBounds)) { EndPointerSort(); return; }
        var target = _sortBounds.Where(p => string.Equals(p.Key.Detail.Type.Trim(), source.Detail.Type.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => Math.Abs(_sortPoint.Y - p.Value.Top - p.Value.Height / 2)).FirstOrDefault();
        if (target.Key is null) return;
        _sortTarget = target.Key;
        _sortAfter = _sortPoint.Y > target.Value.Top + target.Value.Height / 2;
        var from = _detailRows.IndexOf(source);
        var to = _detailRows.IndexOf(target.Key) + (_sortAfter ? 1 : 0);
        if (from < to) to--;
        var height = _sortImage.Height + ((DetailsRowsPanel.Layout as StackLayout)?.Spacing ?? 4);
        foreach (var row in _detailRows)
        {
            if (row.Container is not { } element) continue;
            var index = _detailRows.IndexOf(row);
            var shift = from < to && index > from && index <= to ? -height :
                to < from && index >= to && index < from ? height : 0;
            MoveDetailVisual(element, row == source ? 0 : (float)shift);
        }
        var left = sourceBounds.Left;
        Canvas.SetLeft(_sortImage, left);
        Canvas.SetTop(_sortImage, _sortPoint.Y - _sortGrab.Y);
        Canvas.SetLeft(_sortSlot, left);
        var slotY = from == to ? sourceBounds.Top :
            target.Value.Top + (_sortAfter ? target.Value.Height + 4 : 0) - (from < to ? height : 0);
        Canvas.SetTop(_sortSlot, slotY);
    }

    private async System.Threading.Tasks.Task CompletePointerSort()
    {
        if (_sortSource is not { } source) return;
        _sortSettling = true;
        try
        {
            // Settle the same overlay into the preview slot before touching the virtualized list.
            if (_motion.AllowsAnimations && _sortImage is { } image && _sortSlot is { } slot)
            {
                var visual = ElementCompositionPreview.GetElementVisual(image);
                ElementCompositionPreview.SetIsTranslationEnabled(image, true);
                visual.Properties.InsertVector3("Translation", System.Numerics.Vector3.Zero);
                var done = new System.Threading.Tasks.TaskCompletionSource();
                using var batch = visual.Compositor.CreateScopedBatch(Microsoft.UI.Composition.CompositionBatchTypes.Animation);
                batch.Completed += (_, _) => done.TrySetResult();
                using var move = visual.Compositor.CreateScalarKeyFrameAnimation();
                move.Duration = InterfaceOptions.Duration(TimeSpan.FromMilliseconds(260), App.Preferences.Current.AnimationSpeed);
                move.InsertKeyFrame(0, 0);
                move.InsertKeyFrame(1, (float)(Canvas.GetTop(slot) - Canvas.GetTop(image)),
                    visual.Compositor.CreateCubicBezierEasingFunction(new System.Numerics.Vector2(0.2f, 0.8f), new System.Numerics.Vector2(0.2f, 1)));
                visual.StartAnimation("Translation.Y", move);
                using var scale = visual.Compositor.CreateVector3KeyFrameAnimation();
                scale.Duration = move.Duration;
                scale.InsertKeyFrame(0, new System.Numerics.Vector3(1.015f, 1.06f, 1));
                scale.InsertKeyFrame(1, System.Numerics.Vector3.One);
                visual.StartAnimation("Scale", scale);
                batch.End();
                await done.Task;
                if (_editorClosed || _sortSource != source) return;
            }
            foreach (var row in _detailRows) if (row.Container is { } view) ResetDetailDragAnimation(view);
            if (_sortTarget is { } target) DetailOrdering.Move(_sourceProduct, source.Detail.Id, target.Detail.Id, _sortAfter);
            SyncDetailRows();
            DetailsRowsPanel.UpdateLayout();
            ProductScrollViewer.ChangeView(null, _sortScroll, null, true);
            _clipboardSelection.Clear();
            _clipboardSelection.Add(source);
            _selectedDetailRow = _clipboardAnchor = source;
            UpdateDetailSelectionVisuals();
            CaptureProductUndo(force: true);
        }
        finally { EndPointerSort(); }
    }

    private void EndPointerSort()
    {
        _sortHandle = null;
        CompositionTarget.Rendering -= KeepSortViewport;
        _sortVersion++;
        foreach (var row in _detailRows) if (row.Container is { } view) ResetDetailDragAnimation(view);
        _sortLayer?.Children.Clear();
        if (_sortSurface is { } surface)
        {
            surface.SourceVisual = null;
            surface.Dispose();
            _sortSurface = null;
        }
        _sortSource = _sortTarget = null;
        _sortImage = null;
        _sortSlot = null;
        _sortSettling = false;
        _sortBounds.Clear();
    }

    private void MoveDetailVisual(UIElement element, float offset)
    {
        if (_sortTranslations.TryGetValue(element, out var target) && Math.Abs(target - offset) < 0.5) return;
        _sortTranslations[element] = offset;
        var visual = ElementCompositionPreview.GetElementVisual(element);
        if (visual.Properties.TryGetVector3("Translation", out var previous) != Microsoft.UI.Composition.CompositionGetValueStatus.Succeeded)
        {
            previous = System.Numerics.Vector3.Zero;
            visual.Properties.InsertVector3("Translation", previous);
        }
        if (Math.Abs(previous.Y - offset) < 0.5) return;
        visual.StopAnimation("Translation.Y");
        visual.Properties.InsertVector3("Translation", new(previous.X, offset, previous.Z));
        if (_motion.AllowsAnimations)
        {
            using var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
            animation.Duration = InterfaceOptions.Duration(TimeSpan.FromMilliseconds(240), App.Preferences.Current.AnimationSpeed);
            animation.InsertKeyFrame(0, previous.Y);
            animation.InsertKeyFrame(1, offset, visual.Compositor.CreateCubicBezierEasingFunction(
                new System.Numerics.Vector2(0.25f, 1), new System.Numerics.Vector2(0.5f, 1)));
            visual.StartAnimation("Translation.Y", animation);
        }
    }

    private void AnimateSortLift(FrameworkElement image)
    {
        if (!_motion.AllowsAnimations) return;
        var visual = ElementCompositionPreview.GetElementVisual(image);
        visual.CenterPoint = new((float)image.Width / 2, (float)image.Height / 2, 0);
        using var animation = visual.Compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = InterfaceOptions.Duration(TimeSpan.FromMilliseconds(170), App.Preferences.Current.AnimationSpeed);
        animation.InsertKeyFrame(0, System.Numerics.Vector3.One);
        animation.InsertKeyFrame(1, new System.Numerics.Vector3(1.015f, 1.06f, 1));
        visual.StartAnimation("Scale", animation);
    }

    private void ResetDetailDragAnimation(UIElement element)
    {
        if (!_sortTranslations.Remove(element))
        {
            element.Opacity = 1;
            return;
        }
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Translation.Y");
        visual.Properties.InsertVector3("Translation", System.Numerics.Vector3.Zero);
        element.Opacity = 1;
    }
}
