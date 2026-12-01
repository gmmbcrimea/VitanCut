using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI.Views;

public sealed partial class ProductWindow
{
    private double? _commandScrollOffset;
    private int _commandScrollVersion;

    private int HoldCommandViewport()
    {
        _commandScrollOffset = ProductScrollViewer.VerticalOffset;
        CompositionTarget.Rendering -= KeepSortViewport;
        CompositionTarget.Rendering += KeepSortViewport;
        return ++_commandScrollVersion;
    }

    private void ReleaseCommandViewport(int version)
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_commandScrollVersion != version) return;
            _commandScrollOffset = null;
            if (_sortSource is null) CompositionTarget.Rendering -= KeepSortViewport;
        });
    }

    private async System.Threading.Tasks.Task RevealPastedRow(DetailRow row, int version)
    {
        var request = _detailViewRequests.Begin();
        bool Current() => !_editorClosed && version == _commandScrollVersion && _detailViewRequests.IsCurrent(request) && _detailEditor.Contains(row.Detail);
        if (!Current()) return;
        var index = _detailRows.IndexOf(row);
        if (index < 0) return;
        DetailsRowsPanel.GetOrCreateElement(index);
        DetailsRowsPanel.UpdateLayout();
        KeepSortViewport(null, EventArgs.Empty);
        if (DetailsRowsPanel.TryGetElement(index) is not FrameworkElement host) return;
        var bounds = host.TransformToVisual(ProductScrollViewer).TransformBounds(new Windows.Foundation.Rect(0, 0, host.ActualWidth, host.ActualHeight));
        // An explicitly realized offscreen item may not have a layout slot until scrolling reaches it.
        if (index > 0 && Microsoft.UI.Xaml.Controls.Primitives.LayoutInformation.GetLayoutSlot(host).Y <= 0)
        {
            var anchor = _detailRows.Select((item, i) => (item, i)).FirstOrDefault(pair => pair.i != index &&
                pair.item.Container is { IsLoaded: true, ActualHeight: > 0 });
            if (anchor.item?.Container is { } container)
            {
                var pitch = container.ActualHeight + ((DetailsRowsPanel.Layout as StackLayout)?.Spacing ?? 4);
                var y = container.TransformToVisual(ProductScrollViewer).TransformPoint(new Windows.Foundation.Point()).Y + (index - anchor.i) * pitch;
                bounds = new Windows.Foundation.Rect(bounds.X, y, bounds.Width, container.ActualHeight);
            }
        }
        var start = _commandScrollOffset ?? ProductScrollViewer.VerticalOffset;
        var top = StickyDetailsToolbar.Visibility == Visibility.Visible ? StickyDetailsToolbar.ActualHeight : 0;
        var target = Math.Clamp(start + bounds.Top - top - Math.Max(0, (ProductScrollViewer.ActualHeight - top - bounds.Height) / 2), 0, ProductScrollViewer.ScrollableHeight);
        if (_motion.AllowsAnimations && Math.Abs(start - target) > 1)
        {
            var done = new System.Threading.Tasks.TaskCompletionSource();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var duration = InterfaceOptions.Duration(TimeSpan.FromMilliseconds(300), App.Preferences.Current.AnimationSpeed).TotalMilliseconds;
            EventHandler<object>? frame = null;
            frame = (_, _) =>
            {
                if (!Current()) { CompositionTarget.Rendering -= frame; done.TrySetResult(); return; }
                var t = Math.Min(1, timer.Elapsed.TotalMilliseconds / duration);
                var eased = 1 - Math.Pow(1 - t, 3);
                _commandScrollOffset = start + (target - start) * eased;
                ProductScrollViewer.ChangeView(null, _commandScrollOffset, null, true);
                if (t >= 1) { CompositionTarget.Rendering -= frame; done.TrySetResult(); }
            };
            CompositionTarget.Rendering += frame;
            await done.Task;
        }
        else { _commandScrollOffset = target; ProductScrollViewer.ChangeView(null, target, null, true); }
        if (!Current()) return;
        DetailsRowsPanel.UpdateLayout();
        if (DetailsRowsPanel.TryGetElement(_detailRows.IndexOf(row)) is ContentControl current)
        {
            current.IsTabStop = true;
            current.Focus(FocusState.Programmatic);
        }
    }
}
