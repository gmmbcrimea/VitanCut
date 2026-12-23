using Microsoft.UI.Xaml;
using VitanCut.WinUI.Services;
using VitanCut.WinUI.Views;

namespace VitanCut.WinUI;

public partial class App : Application
{
    internal static bool RestartRequested { get; set; }
    private static bool _restartStarted;

    internal static void ExitOrRestart()
    {
        UiPerformance.Trace(UiLifecycle.AppExitRequested);
        if (RestartRequested && !_restartStarted)
        {
            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Environment.ProcessPath ?? throw new InvalidOperationException("Application path is unavailable."),
                UseShellExecute = false,
                WorkingDirectory = AppContext.BaseDirectory
            };
            start.ArgumentList.Add("--wait-for-process");
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Inherit the isolated data root for development previews as well.
            using var child = System.Diagnostics.Process.Start(start)
                ?? throw new InvalidOperationException("Application restart failed.");
            _restartStarted = true;
        }
        Current.Exit();
    }

    private Window? _mainWindow;
#if VITANCUT_UI_REVIEW
    public static AppPaths Paths { get; } = UiReviewPaths.Create(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("VITANCUT_DATA_ROOT"));
#else
    public static AppPaths Paths { get; } = AppPaths.ForCurrentProcess(AppContext.BaseDirectory);
#endif
    public static AppState State { get; } = new(Paths);
    internal static ReserveDatabaseSync Reserve { get; } = new(Paths.DataRoot);
    internal static UiPerformanceLog UiPerformance { get; } = new(Paths.LogsDirectory,
        Paths.IsDevelopment && Environment.GetEnvironmentVariable("VITANCUT_UI_PROFILE") == "1");
    internal static MaterialPickerJournal MaterialPickerTrace { get; } = new(Paths.LogsDirectory);
    internal static RecentActivityLog Activity { get; } = new(Paths.LogsDirectory);
    public static AppUpdateService Updates { get; } = new(Paths);
    public static CloudSyncService Cloud { get; } = new(State);
    public static PreferencesService Preferences { get; } = new(State);
    internal static MaterialPickerHistory MaterialHistory { get; } = new(Path.Combine(Paths.DataRoot, "material-picker-history.json"));
    internal static MaterialPickerHistory EdgeBandHistory { get; } = new(Path.Combine(Paths.DataRoot, "edge-banding-history.json"));
    public static ProjectService Projects { get; } = new(State);
    public static CatalogService Catalog { get; } = new(State);
    public static MaterialService MaterialLibrary { get; } = new(State);

    public App()
    {
        UiPerformance.Trace(UiLifecycle.AppStart);
        Activity.Record("app.start");
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception error) LogError(error);
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => MaterialPickerTrace.Flush();
        if (UiPerformance.Enabled)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => UiPerformance.Trace(UiLifecycle.ProcessExit);
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                UiPerformance.Trace(UiLifecycle.ManagedUnhandled, args.ExceptionObject as Exception);
        }
        UnhandledException += (_, args) =>
        {
            UiPerformance.Trace(UiLifecycle.UiUnhandled, args.Exception);
            args.Handled = true;
            LogError(args.Exception);
            FatalWinUiDialog.ShowAndExit(args.Exception, Paths.LogsDirectory);
        };
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var commandLine = Environment.GetCommandLineArgs();
#if VITANCUT_SYNC_WINDOW_REVIEW
        if (Paths.IsDevelopment && commandLine.Contains("--sync-window-review"))
        {
            var review = new CloudPublishWindow();
            _mainWindow = review;
            var mode = commandLine.Last();
            var slot = mode == "pending" ? 0 : mode == "local" ? 2 : 1;
            var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(review.AppWindow.Id,
                Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
            if (mode.StartsWith("reserve-", StringComparison.Ordinal))
            {
                var index = review.ShowReserveReview(mode);
                var reviewSize = review.AppWindow.Size;
                var columns = Math.Clamp(area.Width / (reviewSize.Width + 12), 1, 3);
                var rows = (5 + columns - 1) / columns;
                var stepY = Math.Clamp((area.Height - reviewSize.Height) / Math.Max(1, rows - 1), 0, reviewSize.Height + 12);
                review.AppWindow.Move(new Windows.Graphics.PointInt32(
                    area.X + Math.Max(0, (area.Width - columns * reviewSize.Width - (columns - 1) * 12) / 2)
                        + index % columns * (reviewSize.Width + 12),
                    area.Y + Math.Max(0, (area.Height - reviewSize.Height - (rows - 1) * stepY) / 2)
                        + index / columns * stepY));
                review.Activate();
                return;
            }
            var size = review.AppWindow.Size;
            if (area.Width >= 3 * size.Width + 32)
                review.AppWindow.Move(new Windows.Graphics.PointInt32(
                    area.X + (area.Width - 3 * size.Width - 24) / 2 + slot * (size.Width + 12),
                    area.Y + (area.Height - size.Height) / 2));
            else
                review.AppWindow.Move(new Windows.Graphics.PointInt32(
                    area.X + Math.Max(0, (area.Width - size.Width) * slot / 2),
                    area.Y + Math.Max(0, (area.Height - size.Height) * slot / 2)));
            review.Activate();
            if (mode == "pending") return;
            await Task.Delay(600);
            if (review.Content is FrameworkElement { XamlRoot: not null })
                review.Complete(mode != "local", mode == "local"
                    ? "Не удалось подключиться к облаку. Изменения сохранены на этом компьютере и будут отправлены при следующем запуске."
                    : "Изменённые данные опубликованы. Приложение можно безопасно закрыть.");
            return;
        }
#endif
        if (commandLine.Length == 2 && commandLine[1] is CloudHealthTask.CheckArgument or CloudHealthTask.RemoveArgument)
        {
            try
            {
                Environment.ExitCode = commandLine[1] == CloudHealthTask.CheckArgument
                    ? await CloudHealthProbe.RunAsync(Paths)
                    : await CloudHealthTask.ForCurrentUser(Paths).RemoveAsync();
            }
            catch (Exception error) { LogError(error); Environment.ExitCode = 1; }
            finally { Current.Exit(); }
            return;
        }
        StartupWindow? startup = null;
        var startupClosed = false;
        try
        {
            if (commandLine.Length == 3 && commandLine[1] == "--wait-for-process"
                && int.TryParse(commandLine[2], out var parentId) && parentId != Environment.ProcessId)
            {
                try
                {
                    using var parent = System.Diagnostics.Process.GetProcessById(parentId);
                    await parent.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
                }
                catch (ArgumentException) { /* The previous instance has already exited. */ }
            }
            startup = new StartupWindow();
            startup.Closed += (_, _) => startupClosed = true;
            _mainWindow = startup;
            var startupDelay = startup.ShowAsync();
            // Let the splash render before reading local state on the UI thread.
            await Task.Delay(50);
            if (startupClosed || _mainWindow != startup) return;
            State.Load();
            await InitializeReserveAsync();
            UiText.Language = UiText.NormalizeLanguage(Preferences.Current.Language);
            startup.RefreshAppearance();
            Cloud.Load();
            await startupDelay;
            if (startupClosed || _mainWindow != startup) return;
            var main = new MainWindow();
            _mainWindow = main;
            main.Activate();
            startup.Close();
#if VITANCUT_SEASON_PREVIEW
            if (Paths.IsDevelopment && commandLine.Contains("--winter-test")) main.OpenWinterControls();
#endif
#if VITANCUT_RESERVE_CHECKS
            await main.CheckReserveWindowsAsync();
            return;
#endif
#if VITANCUT_PRODUCT_ACTIVATION_CHECKS
            await main.CheckProductActivationAsync();
#endif
#if VITANCUT_BACKGROUND_CHECKS
            await main.CheckBackgroundMotionAsync();
#endif
#if VITANCUT_EDITOR_UX_CHECKS
            await main.CheckEditorUxAsync();
#endif
#if VITANCUT_CUT_UX_CHECKS
            await ReportWindow.RunCutUxChecksAsync();
#endif
#if VITANCUT_SETTINGS_CHECKS
            await main.CheckSettingsWindowAsync();
#endif
#if VITANCUT_UNDO_CHECKS
            await main.CheckUndoAsync();
#endif
        }
        catch (Exception error)
        {
            LogError(error);
            ShowRecovery(error);
            if (!startupClosed) startup?.Close();
        }
    }

    private static async Task InitializeReserveAsync()
    {
        try
        {
            Reserve.Load();
            if (Reserve.TryAcquire() && !Reserve.TryRestoreOnFirstConnection(State) && Reserve.IsPending)
                await Reserve.UpdateAsync(State);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException)
        {
            LogError(error);
        }
    }

    private void ShowRecovery(Exception error)
    {
        var startup = _mainWindow as StartupWindow;
        var recovery = new RecoveryWindow(error, RetryLaunchAsync, RollbackAsync, Updates.CanRollback);
        _mainWindow = recovery;
        recovery.Activate();
        startup?.Close();
    }

    private async Task RetryLaunchAsync(RecoveryWindow recovery)
    {
        try
        {
            State.Load();
            UiText.Language = UiText.NormalizeLanguage(Preferences.Current.Language);
            Cloud.Load();
            var main = new MainWindow();
            _mainWindow = main;
            main.Activate();
            recovery.Close();
        }
        catch (Exception error)
        {
            LogError(error);
            recovery.ShowError(error, Updates.CanRollback);
        }
        await Task.CompletedTask;
    }

    private Task<bool> RollbackAsync() => Updates.RollbackAsync();

    private static void LogError(Exception error)
    {
        Activity.SaveFailure(error);
        try
        {
            var folder = State.Paths?.LogsDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VitanCut", "logs");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "errors.log"), $"{DateTimeOffset.Now:O}\n{error}\n");
            if (error is Microsoft.UI.Xaml.Markup.XamlParseException)
            {
                var details = string.Join("\n", error.Data.Keys.Cast<object>()
                    .Where(key => error.Data[key] is string)
                    .Select(key => $"{key}: {error.Data[key]}"));
                File.AppendAllText(Path.Combine(folder, "errors.log"), $"HRESULT: 0x{error.HResult:X8}\n{details}\n");
            }
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
    }
}
