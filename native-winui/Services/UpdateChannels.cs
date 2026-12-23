using System.Text.Json;

namespace VitanCut.WinUI.Services;

public sealed record UpdateBuild(string Id, long Sequence, string Version, string Channel, string Line);
public sealed record UpdatePackage(string Id, long Sequence, string Version, string NumericVersion,
    string Channel, string Kind, string Line, string DownloadUrl, string Sha256, string[] Fixes, string ReleaseUrl);
public sealed record UpdateIndex(int SchemaVersion, List<UpdatePackage> Packages);

public static class UpdateChannels
{
    public const string IndexUrl = "https://raw.githubusercontent.com/gmmbcrimea/VitanCut-updates/refs/heads/main/channels/index.json";
    public static string Normalize(string? channel) => channel == "preview" ? "preview" : "release";
    public static bool SafeUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.UserInfo.Length == 0 && uri.Host == "github.com" &&
        (uri.AbsolutePath.StartsWith("/gmmbcrimea/VitanCut/releases/", StringComparison.Ordinal) ||
         uri.AbsolutePath.StartsWith("/gmmbcrimea/VitanCut-updates/releases/", StringComparison.Ordinal));

    public static UpdatePackage? Select(UpdateIndex index, UpdateBuild installed, Version current, string channel, bool hotfixes)
    {
        if (index.SchemaVersion != 1) throw new InvalidDataException("Unsupported update catalogue schema");
        return (index.Packages ?? throw new InvalidDataException("Missing update packages")).Where(p => p is not null &&
                !string.IsNullOrWhiteSpace(p.Id) && p.Sequence > installed.Sequence && p.Id != installed.Id &&
                Version.TryParse(p.NumericVersion, out var version) && version >= current && SafeUrl(p.DownloadUrl) &&
                SafeUrl(p.ReleaseUrl) && p.Sha256 is { Length: 64 } && p.Sha256.All(Uri.IsHexDigit) && p.Fixes is not null &&
                (p.Channel == "release" || p.Channel == "preview") &&
                (p.Kind == "hotfix" ? hotfixes && p.Line == installed.Line && p.Channel == installed.Channel
                    : p.Kind == "update" && (p.Channel == Normalize(channel) || Normalize(channel) == "preview" && p.Channel == "release")))
            .OrderByDescending(p => p.Sequence).FirstOrDefault();
    }

    public static UpdateBuild Installed(string directory, Version version)
    {
        var path = Path.Combine(directory, "update-build.json");
        if (File.Exists(path))
        {
            var build = JsonSerializer.Deserialize<UpdateBuild>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (build is null || string.IsNullOrWhiteSpace(build.Id) || build.Sequence <= 0 ||
                string.IsNullOrWhiteSpace(build.Version) || string.IsNullOrWhiteSpace(build.Line) ||
                (build.Channel != "release" && build.Channel != "preview"))
                throw new InvalidDataException("Invalid installed build identity");
            return build;
        }
        return new UpdateBuild("legacy/" + version.ToString(3), 0, version.ToString(3), "release", "release/" + version.ToString(3));
    }
}
