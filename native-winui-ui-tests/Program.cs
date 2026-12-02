using System;
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace VitanCut.UiChecks;

class Program
{
    [STAThread]
    static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(
                new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()));
            _ = new Smoke();
        });
    }
}

partial class Smoke : Application
{
    public Smoke() => InitializeComponent();
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new Window();
        var row = new Border();
        window.Content = row;
        try
        {
            window.Activate();
            await System.Threading.Tasks.Task.Delay(150);
            if (Environment.GetEnvironmentVariable("VITANCUT_UI_SCALE_ONLY") == "1")
            {
                await ScaleSelectorChecks.RunAsync(window);
                return;
            }
            await WindowShelfChecks.RunAsync(window);
            ElementCompositionPreview.SetIsTranslationEnabled(row, true);
            var visual = ElementCompositionPreview.GetElementVisual(row);
            using (var surface = visual.Compositor.CreateVisualSurface())
            {
                surface.SourceVisual = visual;
                surface.SourceSize = new Vector2(200, 50);
                var brush = visual.Compositor.CreateSurfaceBrush(surface);
                var sprite = visual.Compositor.CreateSpriteVisual();
                sprite.Brush = brush;
                sprite.Size = surface.SourceSize;
                var overlay = new Border();
                ElementCompositionPreview.SetElementChildVisual(overlay, sprite);
                ElementCompositionPreview.SetElementChildVisual(overlay, null);
                surface.SourceVisual = null;
                Console.WriteLine("PASS: live drag surface creation and cleanup without RenderTargetBitmap");
            }
            visual.Properties.InsertVector3("Translation", Vector3.Zero);
            using var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
            animation.Duration = TimeSpan.FromMilliseconds(100);
            animation.InsertKeyFrame(0, 0);
            animation.InsertKeyFrame(1, 40);
            for (var cycle = 0; cycle < 20; cycle++)
            {
                visual.StartAnimation("Translation.Y", animation);
                visual.StopAnimation("Translation.Y");
                visual.Properties.InsertVector3("Translation", Vector3.Zero);
            }
            Console.WriteLine("PASS: WinUI Translation.Y initialization, animation and reset on a real row visual");
            await ScaleSelectorChecks.RunAsync(window);
            await RoundedScrollChecks.RunAsync(window);
        }
        catch (Exception error) { Console.WriteLine(error); Environment.ExitCode = 1; }
        finally { window.Close(); Exit(); }
    }
}
