using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using VitanCut.WinUI.Controls;

internal static class RoundedScrollChecks
{
    internal static async Task RunAsync(Window window)
    {
        var scroll = new ScrollViewer { Content = new Border { Height = 1000, Background = new SolidColorBrush(Colors.Magenta) },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var frame = new Border { Width = 160, Height = 100, CornerRadius = new CornerRadius(8), Child = scroll,
            Background = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        RoundedScrollSurface.SetIsEnabled(frame, true);
        window.Content = frame;
        await Task.Delay(150);
        var visual = ElementCompositionPreview.GetElementVisual(frame);
        var clip = visual.Clip as CompositionGeometricClip;
        Require(clip?.Geometry is CompositionRoundedRectangleGeometry, "Rounded list surface clips both background and scrolling children");
        var geometry = (CompositionRoundedRectangleGeometry)clip!.Geometry;
        Require(geometry.CornerRadius == new Vector2(8) && geometry.Size == new Vector2(160, 100), "Clip uses the frame's actual radius and viewport size");
        scroll.ChangeView(null, 200, null, true);
        await Task.Delay(100);
        Require(scroll.VerticalOffset > 0 && geometry.Size == new Vector2(160, 100), "Scrolling changes content offset without moving the rounded viewport");
        frame.Width = 220;
        frame.Height = 140;
        await Task.Delay(100);
        Require(geometry.Size == new Vector2(220, 140), "Rounded viewport follows window layout resizing");
        frame.CornerRadius = new CornerRadius(6);
        Require(geometry.CornerRadius == new Vector2(6), "Changing the surface radius updates the clip");
        RoundedScrollSurface.SetIsEnabled(frame, false);
        Require(visual.Clip is null, "Disabling rounded clipping removes its own clip");
        RoundedScrollSurface.SetIsEnabled(frame, true);
        Require(visual.Clip is CompositionGeometricClip, "Re-enabling the behavior restores rounded clipping");
        window.Content = new Grid();
        await Task.Delay(100);
        Require(visual.Clip is null, "Unloading a list surface releases its clip");
        var existing = visual.Compositor.CreateInsetClip();
        visual.Clip = existing;
        window.Content = frame;
        await Task.Delay(100);
        Require(Equals(visual.Clip, existing), "Existing drag or control clips are not replaced");
        RoundedScrollSurface.SetIsEnabled(frame, false);
        Require(Equals(visual.Clip, existing), "Disabling the behavior preserves someone else's clip");
        window.Content = new Grid();
        var nested = new ScrollViewer { Content = new Border { Height = 500 } };
        var dynamicFrame = new Border { Width = 160, Height = 100, CornerRadius = new CornerRadius(8), Child = nested };
        RoundedScrollSurface.SetIsEnabled(nested, true);
        window.Content = dynamicFrame;
        await Task.Delay(100);
        Require(RoundedScrollSurface.GetIsEnabled(dynamicFrame) &&
            ElementCompositionPreview.GetElementVisual(dynamicFrame).Clip is CompositionGeometricClip,
            "Dynamically loaded lists automatically clip their rounded ancestor frames");
        window.Content = new Grid();
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
