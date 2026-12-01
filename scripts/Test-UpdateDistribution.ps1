param([Parameter(Mandatory)] [string] $TestRoot)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('distribution-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$savedToken = $env:GH_TOKEN
$global:VitanCutDistributionTest = @{ Index=$null; Releases=@{}; Writes=0; Downloads=0; Corrupt=$false; Conflict=$false; Calls=@() }
function gh {
    $a = @($args)
    $state = $global:VitanCutDistributionTest
    $state.Calls += ,$a
    $global:LASTEXITCODE = 0
    if ($a[0] -eq 'api' -and $a[1] -eq 'repos/gmmbcrimea/VitanCut-updates') { return '{"private":false}' }
    if ($a[0] -eq 'api' -and $a[1] -like '*/contents/*') {
        if ($null -eq $state.Index) { $global:LASTEXITCODE=1; return 'Not Found (HTTP 404)' }
        return (@{ sha='old-sha'; content=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($state.Index)) } | ConvertTo-Json)
    }
    if ($a[0] -eq 'api' -and $a[1] -like '*/releases/tags/*') {
        $tag = $a[1].Split('/')[-1]
        if (-not $state.Releases.ContainsKey($tag)) { $global:LASTEXITCODE=1; return 'Not Found (HTTP 404)' }
        return '{"draft":false}'
    }
    if ($a[0] -eq 'api' -and $a[1] -eq '--method') {
        if ($state.Conflict) { $global:LASTEXITCODE=1; return 'Conflict (HTTP 409)' }
        if ($state.Downloads -eq 0) { throw 'Index cannot be written before public verification' }
        $body = Get-Content -LiteralPath $a[-1] -Raw | ConvertFrom-Json
        if ($state.Index -and $body.sha -ne 'old-sha') { throw 'Missing compare-and-swap protection' }
        $state.Index = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($body.content))
        $state.Writes++
        return '{}'
    }
    if ($a[0] -eq 'release' -and $a[1] -eq 'create') { $state.Releases[$a[2]]=$true; return '' }
    if ($a[0] -eq 'release' -and $a[1] -in @('upload','edit')) { return '' }
    throw "Unexpected GitHub command: $a"
}
function Invoke-WebRequest {
    param([string] $Uri, [string] $OutFile)
    $state = $global:VitanCutDistributionTest
    $state.Downloads++
    if ($state.Corrupt) { [IO.File]::WriteAllText($OutFile, 'corrupted') }
    else { Copy-Item -LiteralPath $state.Archive -Destination $OutFile }
}
function Require([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}
function Build([string] $Id, [long] $Sequence, [string] $Line='preview/1.5', [string] $Channel='preview') {
    $build = @{ id=$Id; sequence=$Sequence; version='1.5.0-preview.1'; channel=$Channel; line=$Line }
    $source = Join-Path $root ('source-' + $Sequence)
    New-Item -ItemType Directory -Path $source | Out-Null
    $identity = Join-Path $source 'update-build.json'
    [IO.File]::WriteAllText($identity, ($build | ConvertTo-Json))
    $archive = Join-Path $root ("app-$Sequence.zip")
    [IO.Compression.ZipFile]::CreateFromDirectory($source, $archive)
    $global:VitanCutDistributionTest.Archive = $archive
    return @{ Archive=$archive; BuildInfo=$identity; NumericVersion='1.5.0.0'; NotesFile=(Join-Path $root 'notes.md'); ReleaseTag="build-$Sequence"; Kind='update' }
}
function Reject([hashtable] $Parameters, [string] $Pattern, [string] $Message) {
    $rejected = $false
    try { & "$PSScriptRoot/Publish-UpdateChannel.ps1" @Parameters | Out-Null }
    catch { if ($_.Exception.Message -notmatch $Pattern) { throw }; $rejected=$true }
    Require $rejected $Message
}
try {
    $env:GH_TOKEN = 'local-test-not-a-credential'
    [IO.File]::WriteAllText((Join-Path $root 'notes.md'), "- First fix`n- Second fix")
    $state = $global:VitanCutDistributionTest
    $parameters = Build 'preview/base' 10
    & "$PSScriptRoot/Publish-UpdateChannel.ps1" @parameters | Out-Null
    Require ($state.Writes -eq 1 -and $state.Downloads -eq 1) 'Archive is public and verified before the index is committed'
    Require (@($state.Calls | Where-Object { $_[0] -eq 'release' -and $_[1] -eq 'create' -and $_ -contains '--prerelease' }).Count -eq 1) 'Preview packages are marked as GitHub prereleases'
    & "$PSScriptRoot/Publish-UpdateChannel.ps1" @parameters | Out-Null
    Require ($state.Writes -eq 1) 'Retrying an indexed immutable build is idempotent'
    $parameters = Build 'preview/wrong-line' 11 'preview/another'
    $parameters.Kind = 'hotfix'
    Reject $parameters 'published base' 'A hotfix without a matching published base is rejected'
    Require ($state.Writes -eq 1 -and -not $state.Releases.ContainsKey('build-11')) 'Rejected hotfix never creates a release'
    $parameters = Build 'preview/fix' 12
    $parameters.Kind = 'hotfix'
    & "$PSScriptRoot/Publish-UpdateChannel.ps1" @parameters | Out-Null
    Require ($state.Writes -eq 2) 'Cumulative hotfix in the same line is published'
    $parameters = Build 'preview/corrupt' 13
    $state.Corrupt = $true
    Reject $parameters 'checksum' 'Corrupt public archive is never indexed'
    Require ($state.Writes -eq 2) 'Failed public verification preserves the old index'
    $state.Corrupt = $false
    $state.Conflict = $true
    Reject $parameters '409' 'Concurrent index changes fail rather than overwrite existing entries'
    $state.Conflict = $false
    & "$PSScriptRoot/Publish-UpdateChannel.ps1" @parameters | Out-Null
    Require ($state.Writes -eq 3) 'Retry recovers a public but not yet indexed archive without replacement'
    $parameters = Build 'release/stable' 9 'release/1.5.0' 'release'
    $parameters.ReleaseTag = 'v1.5.0'
    $parameters.ExistingStableRelease = $true
    $state.Releases['v1.5.0'] = $true
    & "$PSScriptRoot/Publish-UpdateChannel.ps1" @parameters | Out-Null
    $stable = ($state.Index | ConvertFrom-Json).packages[-1]
    Require ($stable.channel -eq 'release' -and $stable.downloadUrl -like 'https://github.com/gmmbcrimea/VitanCut/releases/*') 'Stable catalogue entry keeps the original legacy download source'
    Require ($state.Writes -eq 4) 'Delayed stable indexing is independent of newer Preview publication timestamps'
    $parameters.ReleaseTag = 'v1.5.0-preview.1'
    Reject $parameters 'numeric stable' 'Suffixed updates cannot enter the legacy stable feed'
    $env:GH_TOKEN = ''
    Reject $parameters 'scoped' 'Publication fails clearly when the scoped credential is missing'
    Write-Output "Distribution fixtures: $root"
}
finally {
    $env:GH_TOKEN = $savedToken
    Remove-Variable VitanCutDistributionTest -Scope Global
}
