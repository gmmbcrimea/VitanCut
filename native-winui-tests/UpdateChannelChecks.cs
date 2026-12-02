using VitanCut.WinUI.Models;
using VitanCut.WinUI.Services;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

internal static class UpdateChannelChecks
{
    internal static async Task RunAsync(Action<bool, string> check, string output)
    {
        var root = Path.Combine(output, "update-transport");
        Directory.CreateDirectory(root);
        var build = new UpdateBuild("stable1", 10, "1.4.0", "release", "release/1.4.0");
        File.WriteAllText(Path.Combine(root, "update-build.json"), JsonSerializer.Serialize(build));
        byte[] archive = [1, 2, 3, 4];
        var package = new UpdatePackage("fix1", 11, "1.4.0-hotfix.1", "1.4.0.0", "release", "hotfix", build.Line,
            "https://github.com/gmmbcrimea/VitanCut-updates/releases/download/test/app.zip",
            Convert.ToHexString(SHA256.HashData(archive)), ["First fix", "Second fix"],
            "https://github.com/gmmbcrimea/VitanCut-updates/releases/tag/test");
        var handler = new UpdateTransportHandler();
        using var client = new HttpClient(handler);
        var service = new AppUpdateService(root, new Version(1, 4, 0, 0), temporaryRoot: Path.Combine(root, "cache"), httpClient: client);
        handler.Respond = _ => Json(new UpdateIndex(1, [package]));
        var info = await service.CheckAsync("release", true);
        check(info.IsHotfix && info.Package?.Id == package.Id && info.ReleaseNotes == "First fix\nSecond fix", "Transport selects hotfix and preserves separate fix lines");
        handler.Respond = _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) };
        var before = handler.Requests;
        check(await service.PrepareAsync(info) && await service.PrepareAsync(info) && handler.Requests == before + 1,
            "Hotfix is downloaded once and verified cache is reused");
        var cache = Path.Combine(root, "cache", package.Sha256.ToLowerInvariant() + ".zip");
        File.WriteAllBytes(cache, [9]);
        handler.Respond = _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent([8]) };
        check(!await service.PrepareAsync(info) && !File.Exists(cache) && !File.Exists(cache + ".partial"),
            "Corrupt downloaded package and temporary file are removed");
        handler.Respond = _ => throw new TaskCanceledException("HTTP timeout");
        check(!await service.PrepareAsync(info), "Hotfix download timeout becomes a retryable failure");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            var cancelled = false;
            try { await service.PrepareAsync(info, cancellation.Token); } catch (OperationCanceledException) { cancelled = true; }
            check(cancelled, "Explicit download cancellation is preserved");
        }
        handler.Respond = request => request.RequestUri!.AbsoluteUri == UpdateChannels.IndexUrl
            ? new(HttpStatusCode.NotFound)
            : Json(new object[] {
                new { tag_name = "v1.5.0-preview.1", draft = false, prerelease = false, assets = new[] { new { name = "portable.zip", browser_download_url = package.DownloadUrl, size = 5 } } },
                new { tag_name = "v1.4.1", draft = false, prerelease = false, assets = new[] { new { name = "portable.zip", browser_download_url = package.DownloadUrl, size = 5 } } }
            });
        var legacy = await service.CheckAsync("release", true);
        check(legacy.LatestVersion == new Version(1, 4, 1) && legacy.Package is null, "Missing index uses stable legacy feed and ignores suffixed releases");
        before = handler.Requests;
        handler.Respond = _ => new(HttpStatusCode.ServiceUnavailable);
        check((await service.CheckAsync("preview", true)).Availability == UpdateAvailability.Unavailable && handler.Requests == before + 1,
            "Index outage never silently falls back to another channel");
        handler.Respond = _ => new(HttpStatusCode.OK) { Content = new StringContent("{broken") };
        check((await service.CheckAsync("release", true)).Availability == UpdateAvailability.Unavailable,
            "Malformed catalogue fails without offering another package");
        handler.Respond = _ => Json(new UpdateIndex(1, [package]));
        check((await service.CheckAsync("release", false)).Availability == UpdateAvailability.UpToDate, "Opt-out is applied during a real catalogue check");
        File.WriteAllText(Path.Combine(root, "update-build.json"), "{}");
        check((await service.CheckAsync("release", true)).Availability == UpdateAvailability.Unavailable, "Invalid installed identity cannot select an update");
        File.Delete(Path.Combine(root, "update-build.json"));
        check(UpdateChannels.Installed(root, new Version(1, 3, 21, 0)).Line == "release/1.3.21", "Old installation receives a deterministic stable compatibility line");
        var source = Path.Combine(root, "unidentified");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "VitanCut.WinUI.exe"), "not executable");
        var zip = Path.Combine(root, "unidentified.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(source, zip);
        var bytes = File.ReadAllBytes(zip);
        var badIdentity = package with { Sha256 = Convert.ToHexString(SHA256.HashData(bytes)) };
        handler.Respond = _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        var installProgress = new DownloadProgressRecorder();
        check(!await service.InstallAsync(info with { Package = badIdentity }, installProgress) && !File.Exists(Path.Combine(root, "VitanCut.WinUI.exe")),
            "An archive without matching build identity is rejected before a helper can replace application files");
        check(installProgress.Items.Any(item => item.DownloadedBytes == 0) && installProgress.Items.Last().Percent == 100,
            "Installing a catalogue package forwards download progress to the UI before identity validation");
        check(!Directory.EnumerateDirectories(Path.Combine(root, "cache"), "VitanCut-update-*").Any(),
            "Rejected installation cleans up its extracted working directory");

        var payload = new byte[512 * 1024];
        new Random(17).NextBytes(payload);
        var previewPackage = package with { Id = "preview-progress", Channel = "preview", Kind = "update",
            Sha256 = Convert.ToHexString(SHA256.HashData(payload)) };
        var previewInfo = info with { Package = previewPackage };
        handler.Respond = _ => new(HttpStatusCode.OK) { Content = new StreamContent(new ChunkedDownloadStream(payload, true)) };
        var progress = new DownloadProgressRecorder();
        check(await service.PrepareAsync(previewInfo, progress: progress) &&
            progress.Items.Any(item => item.Percent is > 0 and < 100) && progress.Items.Last().Percent == 100 &&
            progress.Items.Zip(progress.Items.Skip(1)).All(pair => pair.First.DownloadedBytes <= pair.Second.DownloadedBytes),
            "Preview download reports intermediate, monotonic byte counts and reaches one hundred percent");
        before = handler.Requests;
        var cachedProgress = new DownloadProgressRecorder();
        check(await service.PrepareAsync(previewInfo, progress: cachedProgress) && handler.Requests == before && cachedProgress.Items.Last().Percent == 100,
            "A verified cached package reports completed progress without downloading again");
        File.Delete(Path.Combine(root, "cache", previewPackage.Sha256.ToLowerInvariant() + ".zip"));
        handler.Respond = _ => new(HttpStatusCode.OK) { Content = new StreamContent(new ChunkedDownloadStream(payload, false)) };
        var unknownProgress = new DownloadProgressRecorder();
        check(await service.PrepareAsync(previewInfo, progress: unknownProgress) &&
            unknownProgress.Items.Any(item => item.DownloadedBytes > 0 && item.TotalBytes is null) && unknownProgress.Items.Last().Percent == 100,
            "A download without Content-Length stays indeterminate until completion");
        File.Delete(Path.Combine(root, "cache", previewPackage.Sha256.ToLowerInvariant() + ".zip"));
        using (var cancellation = new CancellationTokenSource())
        {
            var cancelled = false;
            var cancellingProgress = new DownloadProgressRecorder(item => { if (item.DownloadedBytes > 0) cancellation.Cancel(); });
            try { await service.PrepareAsync(previewInfo, cancellation.Token, cancellingProgress); }
            catch (OperationCanceledException) { cancelled = true; }
            check(cancelled && !File.Exists(Path.Combine(root, "cache", previewPackage.Sha256.ToLowerInvariant() + ".zip.partial")),
                "Cancelling a streaming download preserves cancellation and removes the partial archive");
        }
    }

    private sealed class DownloadProgressRecorder(Action<UpdateDownloadProgress>? report = null) : IProgress<UpdateDownloadProgress>
    {
        internal List<UpdateDownloadProgress> Items { get; } = [];
        public void Report(UpdateDownloadProgress value) { Items.Add(value); report?.Invoke(value); }
    }

    private sealed class ChunkedDownloadStream(byte[] bytes, bool seekable) : MemoryStream(bytes)
    {
        public override bool CanSeek => seekable;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(25, cancellationToken);
            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, 32 * 1024)], cancellationToken);
        }
    }

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    { Content = new StringContent(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web))) };

    private sealed class UpdateTransportHandler : HttpMessageHandler
    {
        internal int Requests;
        internal Func<HttpRequestMessage, HttpResponseMessage> Respond = _ => new(HttpStatusCode.NotFound);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        { Requests++; return Task.FromResult(Respond(request)); }
    }

    internal static void Run(Action<bool, string> check)
    {
        var build = new UpdateBuild("stable1", 10, "1.4.0", "release", "release/1.4.0");
        UpdatePackage Package(string id, long seq, string channel, string kind, string line, string version = "1.4.0.0") =>
            new(id, seq, id, version, channel, kind, line,
                "https://github.com/gmmbcrimea/VitanCut-updates/releases/download/test/app.zip", new string('a', 64), ["Fix"],
                "https://github.com/gmmbcrimea/VitanCut-updates/releases/tag/test");
        var hotfix = Package("hotfix1", 11, "release", "hotfix", build.Line);
        var preview = Package("preview1", 12, "preview", "update", "preview/1.5.0", "1.5.0.0");
        UpdatePackage? Select(IEnumerable<UpdatePackage> packages, string channel = "release", bool hotfixes = true, UpdateBuild? installed = null) =>
            UpdateChannels.Select(new(1, packages.ToList()), installed ?? build, new Version(1, 4, 0, 0), channel, hotfixes);
        check(Select([preview, hotfix]) == hotfix, "Release never receives Preview as an ordinary update");
        check(Select([preview, hotfix], hotfixes: false) is null, "Hotfix opt-out suppresses matching hotfixes");
        check(Select([preview, hotfix], "preview") == preview, "Preview receives the newest suitable ordinary build");
        check(Select([hotfix with { Line = "release/1.3.0" }]) is null, "Hotfixes cannot cross installed release lines");
        check(Select([hotfix with { Channel = "preview" }]) is null, "Hotfixes cannot cross installed channels");
        check(Select([hotfix with { Sequence = 9 }]) is null, "Older builds cannot replace newer installations");
        check(Select([hotfix, hotfix with { Id = "fix2", Sequence = 13 }])?.Id == "fix2", "Newest cumulative hotfix wins");
        check(Select([preview with { Channel = "release" }], "preview") is not null, "Preview users can receive the promoted stable release");
        check(Select([preview with { NumericVersion = "1.3.0.0" }]) is null, "Channel switches never downgrade the numeric application version");
        check(Select([hotfix with { DownloadUrl = "https://example.com/app.zip" }]) is null, "Untrusted package hosts are rejected");
        check(Select([hotfix with { Sha256 = "invalid" }]) is null, "Packages must declare a SHA-256 checksum");
        check(new AppPreferences().ReceiveHotfixes && new AppPreferences().UpdateChannel == "release", "Defaults are Release with hotfixes enabled");
        var preferences = new AppPreferences { UpdateChannel = "preview", ReceiveHotfixes = false };
        var restored = new AppPreferences(); InterfaceOptions.CopyLocal(preferences, restored);
        check(restored.UpdateChannel == "preview" && !restored.ReceiveHotfixes, "Cloud replacement preserves local update subscriptions");
    }
}
