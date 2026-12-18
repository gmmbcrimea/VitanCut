#if VITANCUT_RESERVE_CHECKS
using Microsoft.UI.Xaml;
using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;
using VitanCut.WinUI.Views;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    internal async Task CheckReserveWindowsAsync()
    {
        var log = new List<string>();
        static async Task WaitFor(Func<bool> condition)
        {
            for (var i = 0; i < 80 && !condition(); i++) await Task.Delay(50);
            if (!condition()) throw new TimeoutException("Reserve UI did not reach the expected state.");
        }

        try
        {
            if (!App.Paths.IsDevelopment) throw new InvalidOperationException("Isolated data required.");
            var folder = Path.Combine(App.Paths.DataRoot, "shared");
            App.Reserve.Configure(true, folder);
            App.State.Database.Projects.Add(new Project { Id = "demo", Name = "Base" });
            App.State.Save();
            var window = new CloudPublishWindow();
            window.Activate();

            var run = SaveReserveOnExitAsync(window);
            await WaitFor(() => window.ReviewStatus == "Резервная база обновлена");
            await run;
            App.Reserve.Dispose();
            log.Add("PASS: Real WinUI exit flow saves a new reserve.");

            using (var other = ReserveDatabaseStore.TryOpen(folder)!)
            {
                run = SaveReserveOnExitAsync(window);
                await WaitFor(() => window.ReviewStatus == "Резервная база занята" && window.ReviewHasActions);
                window.InvokeReviewAction(0);
                await WaitFor(() => window.ReviewStatus == "Проверяем резервную базу");
                other.Dispose();
                await WaitFor(() => window.ReviewStatus == "Резервная база обновлена");
                await run;
            }
            App.Reserve.Dispose();
            log.Add("PASS: Wait retries and saves after the competing session releases the reserve.");

            using (var other = ReserveDatabaseStore.TryOpen(folder)!)
            {
                var remote = other.Read()!.Database;
                remote.Projects.Single(x => x.Id == "demo").Name = "Remote revision";
                other.Write(remote);
                run = SaveReserveOnExitAsync(window);
                await WaitFor(() => window.ReviewStatus == "Резервная база занята" && window.ReviewHasActions);
                window.InvokeReviewAction(1);
                await run;
                if (!App.Reserve.IsPending || other.Read()!.Database.Projects.Single(x => x.Id == "demo").Name != "Remote revision")
                    throw new InvalidOperationException("Busy reserve changed or the retry was not scheduled.");
            }
            log.Add("PASS: Busy window leaves the reserve untouched and schedules a retry.");

            App.State.Database.Projects.Single(x => x.Id == "demo").Name = "Local revision";
            App.State.Save();
            run = SaveReserveOnExitAsync(window);
            await WaitFor(() => window.ReviewStatus == "Найдены конфликтующие изменения" && window.ReviewHasActions);
            window.InvokeReviewAction(0);
            await WaitFor(() => window.ReviewStatus == "Резервная база обновлена");
            await run;
            App.Reserve.Dispose();
            using (var verified = ReserveDatabaseStore.TryOpen(folder)!)
                if (verified.Read()!.Database.Projects.Single(x => x.Id == "demo").Name != "Local revision" || App.Reserve.IsPending)
                    throw new InvalidOperationException("Conflict choice was not persisted.");
            log.Add("PASS: Conflict buttons apply the selected version and clear the pending flag.");

            File.WriteAllText(Path.Combine(folder, "vitancut-reserve.json"), "invalid test data");
            run = SaveReserveOnExitAsync(window);
            await WaitFor(() => window.ReviewStatus == "Не удалось обновить резервную базу");
            await run;
            if (!App.Reserve.IsPending || File.ReadAllText(Path.Combine(folder, "vitancut-reserve.json")) != "invalid test data")
                throw new InvalidOperationException("Invalid reserve was overwritten.");
            log.Add("PASS: Unreadable backup remains untouched and reports a recoverable error.");
            window.Close();
        }
        catch (Exception error) { log.Add("FAIL: " + error); }
        finally
        {
            App.Reserve.Dispose();
            File.WriteAllLines(Path.Combine(App.Paths.DataRoot, "reserve-ui-checks.log"), log);
            Application.Current.Exit();
        }
    }
}
#endif
