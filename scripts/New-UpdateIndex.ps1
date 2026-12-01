param(
    [Parameter(Mandatory)] [string] $Archive,
    [Parameter(Mandatory)] [string] $BuildInfo,
    [Parameter(Mandatory)] [ValidateSet('update','hotfix')] [string] $Kind,
    [Parameter(Mandatory)] [string] $NumericVersion,
    [Parameter(Mandatory)] [string] $DownloadUrl,
    [Parameter(Mandatory)] [string] $ReleaseUrl,
    [Parameter(Mandatory)] [string] $NotesFile,
    [Parameter(Mandatory)] [string] $Output,
    [string] $PreviousIndex
)
$ErrorActionPreference = 'Stop'
$build = Get-Content -LiteralPath $BuildInfo -Raw | ConvertFrom-Json
if ($build.channel -notin @('release','preview') -or -not $build.id -or -not $build.version -or -not $build.line -or [long]$build.sequence -le 0) { throw 'Invalid build identity' }
if (-not [version]::TryParse($NumericVersion, [ref]([version]$null))) { throw 'Numeric version is required' }
foreach ($url in @($DownloadUrl, $ReleaseUrl)) {
    $uri = [uri]$url
    if ($uri.Scheme -ne 'https' -or $uri.Host -ne 'github.com' -or $uri.UserInfo -or
        $uri.AbsolutePath -notmatch '^/gmmbcrimea/(VitanCut|VitanCut-updates)/releases/') { throw 'Untrusted release URL' }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive))
try {
    $identity = $zip.GetEntry('update-build.json')
    if (-not $identity) { throw 'Archive is missing build identity' }
    $reader = [IO.StreamReader]::new($identity.Open())
    try { $packaged = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    foreach ($key in @('id','sequence','version','channel','line')) {
        if ($packaged.$key -ne $build.$key) { throw "Archive identity mismatch: $key" }
    }
} finally { $zip.Dispose() }
$packages = @()
if ($PreviousIndex) {
    $previous = Get-Content -LiteralPath $PreviousIndex -Raw | ConvertFrom-Json
    if ($previous.schemaVersion -ne 1) { throw 'Unsupported index schema' }
    $packages = @($previous.packages)
    if ($packages | Where-Object { $_.id -eq $build.id -or [long]$_.sequence -eq [long]$build.sequence -or
        ($_.channel -eq $build.channel -and $_.line -eq $build.line -and [long]$_.sequence -gt [long]$build.sequence) }) {
        throw 'Build IDs and sequences must be unique and increasing within a compatibility line'
    }
}
if ($Kind -eq 'hotfix') {
    $base = @($packages | Where-Object { $_.channel -eq $build.channel -and $_.line -eq $build.line -and $_.kind -eq 'update' })
    if ($base.Count -eq 0) { throw 'Hotfix requires a published base update in the same channel and compatibility line' }
    $latest = $packages | Where-Object { $_.channel -eq $build.channel -and $_.line -eq $build.line } | Sort-Object sequence -Descending | Select-Object -First 1
    if ([version]$NumericVersion -lt [version]$latest.numericVersion) { throw 'Hotfix cannot downgrade its compatibility line' }
}
$fixes = @(Get-Content -LiteralPath $NotesFile | Where-Object { $_.Trim() -and -not $_.StartsWith('#') } | ForEach-Object { $_.Trim().TrimStart('-','*',' ') })
if ($fixes.Count -eq 0) { throw 'Release notes cannot be empty' }
$package = @{ id=$build.id; sequence=[long]$build.sequence; version=$build.version; numericVersion=$NumericVersion;
    channel=$build.channel; kind=$Kind; line=$build.line; downloadUrl=$DownloadUrl; releaseUrl=$ReleaseUrl;
    sha256=(Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash.ToLowerInvariant(); fixes=$fixes }
$json = @{ schemaVersion=1; packages=@($packages) + @($package) } | ConvertTo-Json -Depth 20
[IO.File]::WriteAllText([IO.Path]::GetFullPath($Output), $json, [Text.UTF8Encoding]::new($false))
Write-Output "Validated update index prepared: $Output"
