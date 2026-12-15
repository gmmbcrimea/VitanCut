using System.Runtime.InteropServices;

namespace VitanCut.WinUI.Services;

internal static class FatalWinUiDialog
{
    private static int showing;
    private delegate bool WindowCallback(IntPtr window, IntPtr context);

    internal static void ShowAndExit(Exception error, string logDirectory)
    {
        if (Interlocked.Exchange(ref showing, 1) != 0) return;
        try
        {
            EnumThreadWindows(GetCurrentThreadId(), (window, _) => { ShowWindow(window, 0); return true; }, IntPtr.Zero);
            var report = Path.Combine(logDirectory, $"failure-{Environment.ProcessId}.log");
            var message = $"Vitan-Cut завершает работу из-за ошибки. Несохранённые изменения могут быть потеряны.\n\n" +
                $"{error.GetType().Name} (0x{error.HResult:X8})\n\n" +
                (File.Exists(report) ? $"Отчёт: {report}" : $"Папка журналов: {logDirectory}");
            // Do not pump messages on the failed XAML dispatcher.
            var dialog = new Thread(() => MessageBoxW(IntPtr.Zero, message, "Ошибка Vitan-Cut", 0x10010));
            dialog.Start();
            dialog.Join();
        }
        finally { Environment.Exit(1); }
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint threadId, WindowCallback callback, IntPtr context);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
