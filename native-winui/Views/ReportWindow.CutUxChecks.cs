#if VITANCUT_CUT_UX_CHECKS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using VitanCut.WinUI.Services;

namespace VitanCut.WinUI.Views;

public sealed partial class ReportWindow
{
    private readonly Queue<ContentDialogResult> _checkAnswers = new();
    private string? _checkExportPath;
    private void PrepareCheckDialog(ContentDialog dialog)
    {
        var answer = _checkAnswers.Dequeue();
        dialog.Opened += async (_, _) =>
        {
            await Task.Delay(100);
            var name = answer == ContentDialogResult.Primary ? "PrimaryButton" : answer == ContentDialogResult.Secondary ? "SecondaryButton" : "CloseButton";
            IEnumerable<DependencyObject> Walk(DependencyObject node)
            {
                yield return node;
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Walk(VisualTreeHelper.GetChild(node, i))) yield return child;
            }
            var button = Walk(dialog).OfType<Button>().First(item => item.Name == name);
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        };
    }

    internal static async Task RunCutUxChecksAsync()
    {
        var log = new List<string>();
        ReportWindow? window = null;
        void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); log.Add("PASS: " + message); }
        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Isolated data required");
            var report = new CutReport("UX", "", "", [new CutGroup("DSP", false, 1000, 1000,
                [new CutSheet(1, 1000, 1000, 0, [new CutPlacement("p", "d", "P", "D", 1, "i", 100, 200, 0, 0, 100, 200, false, true)])], "m")], [], 0, 0);
            var signature = CutPlanService.Signature(report);
            var a = CutPlanService.Capture(report, signature, "A", "Manual");
            var b = CutPlanService.Capture(report, signature, "B", "Manual");
            var fail = false;
            window = new ReportWindow(report, [a,b], a.Id, (_, _) => { if (fail) throw new IOException("Simulated save failure"); });
            window.Activate();
            await Task.Delay(400);
            void Edit() { var proposal = CutEditing.Move(window._cutReport!, new HashSet<string> { "i" }, "m", 1, "i", 100, 100); Check(proposal.Success && window.CommitEdit(proposal.Report), "Move a detail in the WinUI map"); }
            async Task Switch(string id, ContentDialogResult answer)
            {
                window._checkAnswers.Enqueue(answer);
                window.CutVariantBox.SelectedItem = window.CutVariantBox.Items.OfType<ComboBoxItem>().First(item => ((Models.SavedCutPlan)item.Tag).Id == id);
                for (var i = 0; i < 100 && window._cutBusy; i++) await Task.Delay(50);
                Check(!window._cutBusy, "Variant dialog completed");
            }
            Edit();
            var edited = window.LayoutState(window._cutReport!);
            var undo = window._undo.Count;
            await Switch(b.Id, ContentDialogResult.None);
            Check(window._activePlanId == a.Id && window.LayoutState(window._cutReport!) == edited && window._undo.Count == undo, "Stay preserves selection, layout and undo");
            fail = true;
            await Switch(b.Id, ContentDialogResult.Primary);
            Check(window._activePlanId == a.Id && window.HasUnsavedLayout && window._undo.Count == undo, "Failed save preserves edits and variant");
            fail = false;
            await Switch(b.Id, ContentDialogResult.Primary);
            Check(window._activePlanId == b.Id && !window.HasUnsavedLayout && window._plans.First(p => p.Id == a.Id).Layout[0].X == 100, "Save succeeds before switching");
            Edit();
            await Switch(a.Id, ContentDialogResult.Secondary);
            Check(window._activePlanId == a.Id && !window.HasUnsavedLayout && window._undo.Count == 0, "Discard switches to saved state");
            window._cutReport = window._cutReport! with { Unplaced = [new CutUnplacedPart("M", "P", "Oversize", 2000, 2000, "Too large")] };
            window.RenderCut();
            window.ShowUnplacedClick(window.Root, new RoutedEventArgs());
            await Task.Delay(300);
            Check(window._showUnplacedMap.Visibility == Visibility.Visible && window._unplacedList!.IsExpanded, "Warning reveals unplaced list");
            foreach (var format in new[] { "pdf", "xlsx" })
            {
                foreach (var answer in new[] { ContentDialogResult.None, ContentDialogResult.Primary })
                {
                    var path = Path.Combine(App.Paths.DataRoot, "cut-" + answer + "." + format);
                    window._checkAnswers.Enqueue(answer);
                    window._checkExportPath = path;
                    await window.ExportReportAsync(format);
                    window._checkExportPath = null;
                    Check(File.Exists(path) == (answer == ContentDialogResult.Primary), format + ": cancel creates no file; confirm exports");
                }
            }
            window._checkAnswers.Enqueue(ContentDialogResult.None);
            window.PrintReportClick(window.Root, new RoutedEventArgs());
            await Task.Delay(500);
            Check(!Directory.Exists(App.Paths.TemporaryDirectory) || !Directory.EnumerateFiles(App.Paths.TemporaryDirectory, "vitan-cut-*.pdf").Any(), "Cancelling incomplete print creates no temporary PDF");
            window._cutReport = report;
            window.RenderCut();
            Check(window.UnplacedWarning.Visibility == Visibility.Collapsed && await window.ConfirmIncompleteExportAsync(), "Complete layout requires no warning");
            ReportDocumentService.SavePdf(report, Path.Combine(App.Paths.DataRoot, "complete.pdf"));
            ReportDocumentService.SaveXlsx(report, Path.Combine(App.Paths.DataRoot, "complete.xlsx"));
            Check(File.Exists(Path.Combine(App.Paths.DataRoot, "complete.xlsx")), "Complete layout exports both formats");
            var prototype = report.Groups[0].Sheets[0].Placements[0];
            var many = report with { Groups = [report.Groups[0] with { Sheets = Enumerable.Range(1, 22).Select(number =>
                new CutSheet(number, 1000, 1000, .06, [
                    prototype with { InstanceId = $"a-{number}-1", DetailId = "a", DisplayNumber = 27 },
                    prototype with { InstanceId = $"a-{number}-2", DetailId = "a", DisplayNumber = 27, X = 200 },
                    prototype with { InstanceId = $"b-{number}", DetailId = "b", DisplayNumber = 51, X = 400 }])).ToList() }] };
            window._cutReport = window._editOrigin = many;
            window.RenderCut();
            await Task.Delay(300);
            window.GoToMapSheet(21);
            await Task.Delay(900);
            Check(window._mapSheetIndex == 21, "Navigation reaches last of 22 sheets");
            window.GoToMapSheet(0);
            await Task.Delay(900);
            Check(window._mapSheetIndex == 0, "Navigation returns to first sheet");
            window._sheetJump.SelectedIndex = 10;
            await Task.Delay(900);
            Check(window._mapSheetIndex == 10, "Direct sheet selection navigates to sheet eleven");
            window.ReportScroll.ChangeView(null, 0, null, true);
            await Task.Delay(300);
            Check(window._mapSheetIndex == 0, "Manual scrolling updates current sheet");
            var fitWidth = window.CurrentMapSheet!.Host.Width;
            window.ZoomMap(2);
            await Task.Delay(200);
            Check(Math.Abs(window.CurrentMapSheet!.Host.Width - fitWidth * 2) < 1, "Zoom changes visual map size");
            window.ZoomMap(1, automatic: true);
            window.GoToMapSheet(0);
            await Task.Delay(300);
            var unchanged = window.LayoutState(window._cutReport);
            window.SelectMapPosition(window.CurrentMapSheet!.Parts[0]);
            Check(window._selected.SetEquals([window.CurrentMapSheet.Parts[0].InstanceId]) && window.AccessibleCutParts.Items.Count == 2,
                "Map click selects only one instance, preserving distinct positions 27 and 51");
            Check(window.CutStatisticsExpander.IsExpanded, "Statistics starts expanded");
            window.SelectMapPosition(window.CurrentMapSheet.Parts[1]);
            Check(window._selected.SetEquals([window.CurrentMapSheet.Parts[1].InstanceId]), "Clicking another instance of the same position keeps selection singular");
            var row51 = window.AccessibleCutParts.Items.OfType<AccessibleCutPart>().Single(row => row.Label.Contains("№ 51"));
            window.AccessibleCutParts.SelectedItem = row51;
            Check(window._selected.SetEquals(row51.Instances) && window.LayoutState(window._cutReport) == unchanged && !window.HasUnsavedLayout,
                "List selection highlights matching instances without editing layout");
            foreach (var lines in new[] { false, true })
            foreach (var remainders in new[] { false, true })
            {
                window.CutLinesSwitch.IsChecked = lines;
                window.RemaindersButton.IsChecked = remainders;
                Check(window.LayoutState(window._cutReport) == unchanged, "Layer toggles preserve export data: " + lines + "/" + remainders);
            }
            var selected = window._selected.ToHashSet();
            var anchor = selected.First();
            await window.ComputeEditAsync(() => CutEditing.Move(window._cutReport, selected, "m", 1, anchor, 500, 300));
            Check(window.HasUnsavedLayout, "Move remains available after grouped selection");
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32(780, 650));
            await Task.Delay(300);
            Check(window.MapNavigation.ActualHeight > 0 && window.ReportScroll.ActualHeight > 0 &&
                window.ReportScroll.TransformToVisual(window.Root).TransformPoint(new Windows.Foundation.Point()).Y >=
                window.MapNavigation.TransformToVisual(window.Root).TransformPoint(new Windows.Foundation.Point()).Y + window.MapNavigation.ActualHeight,
                "Fixed navigation occupies its own row in a narrow window");
            Check(window.MapNavigationContent.Children.Count == 1 && window._mapCommands!.ActualHeight < 70,
                "Tools occupy a single command-bar row");
            Check(window._mapCommands.PrimaryCommands.OfType<AppBarButton>().All(button => button.Icon is FontIcon) &&
                window._cutLayerCommand!.Icon is FontIcon && window._remainderLayerCommand!.Icon is FontIcon,
                "Navigation, zoom and layers use graphic icons");
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32(480, 650));
            await Task.Delay(300);
            Check(window._mapCommands.PrimaryCommands.OfType<AppBarButton>().Any(button => button.IsInOverflow),
                "Narrow width moves commands into More");
            window._cutLayerCommand.IsChecked = false;
            Check(window.CutLinesSwitch.IsChecked == false, "Overflow layer command updates the existing cut layer");
            window._cutLayerCommand.IsChecked = true;
            Check(window.CutLinesSwitch.IsChecked == true, "Layer command can be enabled again");
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32(780, 650));
            await Task.Delay(200);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32(1200, 1100));
            window.ZoomMap(1, automatic: true);
            await Task.Delay(400);
            var wideFit = window.CurrentMapSheet!.Host.Width;
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32(620, 1100));
            await Task.Delay(400);
            Check(window.CurrentMapSheet!.Host.Width < wideFit, "Automatic fit adapts to a narrower window");
            void CheckCenter()
            {
                var host = window.CurrentMapSheet!.Host;
                var bounds = host.TransformToVisual(window.ReportScroll).TransformBounds(new Windows.Foundation.Rect(0, 0, host.ActualWidth, host.ActualHeight));
                Check(Math.Abs(bounds.X + bounds.Width / 2 - window.ReportScroll.ActualWidth / 2) < 3,
                    $"Sheet is centered in viewport (offset {bounds.X + bounds.Width / 2 - window.ReportScroll.ActualWidth / 2:0.0}px)");
            }
            CheckCenter();
            window.ZoomMap(2);
            await Task.Delay(300);
            var manualWidth = window.CurrentMapSheet!.Host.Width;
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32(1000, 850));
            await Task.Delay(400);
            Check(Math.Abs(window.CurrentMapSheet!.Host.Width - manualWidth) < .1, "Manual zoom preserves sheet size while resizing");
            CheckCenter();
            window.ZoomMap(1, automatic: true);
            await Task.Delay(300);
            Check(!window._manualMapZoom, "Fit returns to automatic zoom");
            CheckCenter();
            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
            await bitmap.RenderAsync(window.Root);
            var pixels = await bitmap.GetPixelsAsync();
            var bytes = new byte[pixels.Length];
            using (var reader = Windows.Storage.Streams.DataReader.FromBuffer(pixels)) reader.ReadBytes(bytes);
            var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(App.Paths.DataRoot);
            var image = await folder.CreateFileAsync("cut-navigation.png", Windows.Storage.CreationCollisionOption.ReplaceExisting);
            using var stream = await image.OpenAsync(Windows.Storage.FileAccessMode.ReadWrite);
            var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, bytes);
            await encoder.FlushAsync();
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally { File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "cut-ux-checks.log"), log); window?.Close(); Application.Current.Exit(); }
    }
}
#endif
