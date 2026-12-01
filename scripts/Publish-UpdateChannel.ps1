param(
    [Parameter(Mandatory)] [string] $Archive,
    [Parameter(Mandatory)] [string] $BuildInfo,
    [Parameter(Mandatory)] [ValidateSet('update','hotfix')] [string] $Kind,
    [Parameter(Mandatory)] [string] $NumericVersion,
    [Parameter(Mandatory)] [string] $NotesFile,
    [Parameter(Mandatory)] [ValidatePattern('^[a-zA-Z0-9._-]+$')] [string] $ReleaseTag,
    [switch] $ExistingStableRelease
)
$ErrorActionPreference = 'Stop'
if (-not $env:GH_TOKEN) { throw 'Configure the scoped UPDATE_DISTRIBUTION_TOKEN secret first' }
$repository = 'gmmbcrimea/VitanCut-updates'
$archivePath = (Resolve-Path -LiteralPath $Archive).Path
$build = Get-Content -LiteralPath $BuildInfo -Raw | ConvertFrom-Json
function Invoke-Gh([string[]] $Arguments, [switch] $AllowMissing) {
    $result = & gh @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        if ($AllowMissing -and (($result -join "`n") -match '\(HTTP 404\)')) { return $null }
        throw "GitHub operation failed: $($result -join "`n")"
    }
    return ($result -join "`n")
}
$repo = Invoke-Gh -Arguments @('api', "repos/$repository") | ConvertFrom-Json
if ($repo.private) { throw 'The update repository must be public so clients can download without credentials' }
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('VitanCut-distribution-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary | Out-Null
try {
    $previous = Invoke-Gh -Arguments @('api', "repos/$repository/contents/channels/index.json?ref=main") -AllowMissing
    $previousPath = $null
    $sha = $null
    if ($previous) {
        $file = $previous | ConvertFrom-Json
        $sha = $file.sha
        $previousPath = Join-Path $temporary 'previous.json'
        [IO.File]::WriteAllBytes($previousPath, [Convert]::FromBase64String($file.content))
    }
    $source = if ($ExistingStableRelease) { 'gmmbcrimea/VitanCut' } else { $repository }
    if ($ExistingStableRelease -and ($build.channel -ne 'release' -or $Kind -ne 'update' -or $ReleaseTag -notmatch '^v\d+\.\d+\.\d+$')) {
        throw 'Only numeric stable updates may use the legacy Releases feed'
    }
    $download = "https://github.com/$source/releases/download/$ReleaseTag/$([IO.Path]::GetFileName($archivePath))"
    $releaseUrl = "https://github.com/$source/releases/tag/$ReleaseTag"
    $index = Join-Path $temporary 'index.json'
    $parameters = @{ Archive=$archivePath; BuildInfo=$BuildInfo; Kind=$Kind; NumericVersion=$NumericVersion;
        NotesFile=$NotesFile; DownloadUrl=$download; ReleaseUrl=$releaseUrl; Output=$index }
    if ($previousPath) {
        $old = Get-Content -LiteralPath $previousPath -Raw | ConvertFrom-Json
        $existing = @($old.packages | Where-Object { $_.id -eq $build.id })
        if ($existing.Count) {
            $hash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash
            if ($existing.Count -ne 1 -or $existing[0].sha256 -ne $hash -or $existing[0].downloadUrl -ne $download -or
                $existing[0].channel -ne $build.channel -or $existing[0].line -ne $build.line -or
                $existing[0].sequence -ne $build.sequence -or $existing[0].version -ne $build.version -or
                $existing[0].numericVersion -ne $NumericVersion -or $existing[0].kind -ne $Kind) {
                throw 'Published build identity is immutable'
            }
            Write-Output "Already indexed: $($build.id)"
            return
        }
        $parameters.PreviousIndex = $previousPath
    }
    & "$PSScriptRoot/New-UpdateIndex.ps1" @parameters
    $release = Invoke-Gh -Arguments @('api', "repos/$source/releases/tags/$ReleaseTag") -AllowMissing
    if (-not $release) {
        if ($ExistingStableRelease) { throw 'Stable release must be published before indexing it' }
        $create = @('release','create',$ReleaseTag,'--repo',$repository,'--draft','--title',$build.version,'--notes-file',$NotesFile)
        if ($build.channel -eq 'preview') { $create += '--prerelease' }
        Invoke-Gh -Arguments $create | Out-Null
        Invoke-Gh -Arguments @('release','upload',$ReleaseTag,$archivePath,'--repo',$repository) | Out-Null
        Invoke-Gh -Arguments @('release','edit',$ReleaseTag,'--repo',$repository,'--draft=false','--latest=false') | Out-Null
    }
    elseif (($release | ConvertFrom-Json).draft) {
        throw 'An unfinished draft exists; inspect it before retrying. Published assets are never overwritten.'
    }
    # Verify the same anonymous download path that installed clients will use.
    $downloaded = Join-Path $temporary 'verified.zip'
    Invoke-WebRequest -Uri $download -OutFile $downloaded
    if ((Get-FileHash -LiteralPath $downloaded -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash) {
        throw 'Public archive checksum does not match the prepared build'
    }
    $body = @{ message="Publish $($build.id)"; branch='main'; content=[Convert]::ToBase64String([IO.File]::ReadAllBytes($index)) }
    if ($sha) { $body.sha = $sha }
    $bodyPath = Join-Path $temporary 'commit.json'
    [IO.File]::WriteAllText($bodyPath, ($body | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    # GitHub compares the previous file SHA: a concurrent writer fails instead of losing entries.
    Invoke-Gh -Arguments @('api','--method','PUT',"repos/$repository/contents/channels/index.json",'--input',$bodyPath) | Out-Null
    Write-Output "Published and verified: $($build.id)"
}
finally {
    $resolved = [IO.Path]::GetFullPath($temporary)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved).StartsWith('VitanCut-distribution-')) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
