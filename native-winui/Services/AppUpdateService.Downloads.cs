using System.Security.Cryptography;

namespace VitanCut.WinUI.Services;

public sealed partial class AppUpdateService
{
    private readonly SemaphoreSlim _downloadLock = new(1);
    private string CachedArchive(UpdatePackage package) => Path.Combine(_temporaryRoot ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VitanCut", "updates"), package.Sha256.ToLowerInvariant() + ".zip");

    public async Task<bool> PrepareAsync(AppUpdateInfo update, CancellationToken cancellationToken = default,
        IProgress<UpdateDownloadProgress>? progress = null)
    {
        if (!_enabled || update.Package is not { } package || !UpdateChannels.SafeUrl(package.DownloadUrl) ||
            package.Sha256 is not { Length: 64 } || !package.Sha256.All(Uri.IsHexDigit)) return false;
        progress?.Report(new UpdateDownloadProgress(0, null));
        await _downloadLock.WaitAsync(cancellationToken);
        var path = CachedArchive(package);
        try
        {
            async Task<bool> Valid()
            {
                if (!File.Exists(path)) return false;
                await using var file = File.OpenRead(path);
                return Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken)).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase);
            }
            if (await Valid())
            {
                var length = new FileInfo(path).Length;
                progress?.Report(new UpdateDownloadProgress(length, length));
                return true;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var response = await _client.GetAsync(package.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await DownloadArchiveAsync(response, path + ".partial", progress, cancellationToken);
            File.Move(path + ".partial", path, true);
            if (await Valid()) return true;
            File.Delete(path);
            return false;
        }
        catch (Exception error) when (error is IOException or HttpRequestException or UnauthorizedAccessException) { return false; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
        finally
        {
            try { if (File.Exists(path + ".partial")) File.Delete(path + ".partial"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            _downloadLock.Release();
        }
    }

    private static async Task DownloadArchiveAsync(HttpResponseMessage response, string path,
        IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        var totalBytes = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = File.Create(path);
        var buffer = new byte[80 * 1024];
        long downloadedBytes = 0;
        progress?.Report(new UpdateDownloadProgress(0, totalBytes));
        var nextReport = Environment.TickCount64 + 100;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            downloadedBytes += read;
            if (Environment.TickCount64 < nextReport) continue;
            progress?.Report(new UpdateDownloadProgress(downloadedBytes, totalBytes));
            nextReport = Environment.TickCount64 + 100;
        }
        progress?.Report(new UpdateDownloadProgress(downloadedBytes, totalBytes ?? downloadedBytes));
    }
}
