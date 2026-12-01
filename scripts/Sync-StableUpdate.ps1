param([Parameter(Mandatory)] [string] $WorkingDirectory)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $WorkingDirectory | Out-Null
$headers = @{ Accept='application/vnd.github+json'; 'User-Agent'='VitanCut-distribution' }
$release = Invoke-RestMethod 'https://api.github.com/repos/gmmbcrimea/VitanCut/releases/latest' -Headers $headers
if ($release.draft -or $release.prerelease -or $release.tag_name -notmatch '^v\d+\.\d+\.\d+$') { throw 'Latest release must be a public numeric stable release' }
$version = $release.tag_name.Substring(1)
try {
    $index = Invoke-RestMethod 'https://raw.githubusercontent.com/gmmbcrimea/VitanCut-updates/main/channels/index.json'
    if ($index.schemaVersion -ne 1) { throw 'Unsupported update index' }
    if (@($index.packages | Where-Object id -eq "release/$version").Count) {
        Write-Output "Stable release $version is already indexed"
        return
    }
}
catch {
    if (-not $_.Exception.Response -or [int]$_.Exception.Response.StatusCode -ne 404) { throw }
}
$name = "VitanCut-portable-win-x64-$version.zip"
$asset = @($release.assets | Where-Object name -eq $name)
if ($asset.Count -ne 1) { throw 'Stable archive is missing or ambiguous' }
$archive = Join-Path $WorkingDirectory $name
Invoke-WebRequest $asset[0].browser_download_url -OutFile $archive
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $entry = $zip.GetEntry('update-build.json')
    if (-not $entry) { Write-Output 'Legacy stable release predates channel metadata; nothing to synchronize'; return }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $identity = $reader.ReadToEnd() } finally { $reader.Dispose() }
}
finally { $zip.Dispose() }
$build = $identity | ConvertFrom-Json
if ($build.id -ne "release/$version" -or $build.channel -ne 'release' -or $build.version -ne $version -or $build.line -ne "release/$version") {
    throw 'Stable archive identity does not match the release'
}
$buildInfo = Join-Path $WorkingDirectory 'update-build.json'
[IO.File]::WriteAllText($buildInfo, $identity, [Text.UTF8Encoding]::new($false))
$notes = Join-Path $WorkingDirectory 'notes.md'
[IO.File]::WriteAllText($notes, $release.body, [Text.UTF8Encoding]::new($false))
& "$PSScriptRoot/Publish-UpdateChannel.ps1" -Archive $archive -BuildInfo $buildInfo -Kind update -NumericVersion "$version.0" -NotesFile $notes -ReleaseTag $release.tag_name -ExistingStableRelease
