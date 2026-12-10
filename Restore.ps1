[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$GameDirectory = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\Rainbow Six - Siege'),
    [string]$BackupDirectory = $PSScriptRoot,
    [string]$AccountId,
    [string]$LauncherSaveDirectory = (Join-Path ${env:ProgramFiles(x86)} 'Ubisoft\Ubisoft Game Launcher\savegames')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Assert-NoReparsePoint([string]$Path) {
    while ($Path) {
        if ((Test-Path -LiteralPath $Path) -and
            ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Symbolic links and junctions are not supported: $Path"
        }
        $Path = [IO.Path]::GetDirectoryName($Path)
    }
}

if (Get-Process -ErrorAction SilentlyContinue | Where-Object ProcessName -like 'RainbowSix*') {
    throw 'Exit Rainbow Six before restoring.'
}
$repository = (Resolve-Path -LiteralPath $BackupDirectory).Path.TrimEnd('\')
$source = Join-Path $repository 'Rainbow Six - Siege'
$destination = [IO.Path]::GetFullPath($GameDirectory).TrimEnd('\')
if ($destination -eq $repository -or
    $destination.StartsWith($repository + '\', [StringComparison]::OrdinalIgnoreCase) -or
    $repository.StartsWith($destination + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'GameDirectory and BackupDirectory must not overlap.'
}
Assert-NoReparsePoint $repository
Assert-NoReparsePoint $destination
Assert-NoReparsePoint (Join-Path $repository 'manifest.json')
$launcher = [IO.Path]::GetFullPath($LauncherSaveDirectory).TrimEnd('\')
$manifest = Get-Content -LiteralPath (Join-Path $repository 'manifest.json') -Raw | ConvertFrom-Json
$manifest = @($manifest)
$plan = @()
$seen = @{}
foreach ($entry in $manifest) {
    if ($entry.Path -match '^Rainbow Six - Siege\\([^\\/]+)\\GameSettings\.ini$') {
        $account = $Matches[1]
        if ($account -in @('.', '..') -or $account.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0) {
            throw "Invalid account directory in manifest: $account"
        }
        $relative = Join-Path $account 'GameSettings.ini'
        $outputFile = Join-Path $destination $relative
    } elseif ($entry.Path -match '^Rainbow Six - Siege\\Launcher Saves\\([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})\\(1843|635)\\([0-9]+\.save)$') {
        $account = $Matches[1]
        if ($AccountId -and $account -ne $AccountId) { continue }
        if ($launcher -eq $repository -or
            $launcher.StartsWith($repository + '\', [StringComparison]::OrdinalIgnoreCase) -or
            $repository.StartsWith($launcher + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'LauncherSaveDirectory and BackupDirectory must not overlap.'
        }
        $savePath = "$account\$($Matches[2])\$($Matches[3])"
        $relative = Join-Path 'Launcher Saves' $savePath
        $outputFile = Join-Path $launcher $savePath
    } else {
        continue
    }
    if ($AccountId -and $account -ne $AccountId) { continue }
    if ($seen.ContainsKey($outputFile)) { throw "Duplicate destination in manifest: $outputFile" }
    $seen[$outputFile] = $true
    $inputFile = Join-Path $source $relative
    Assert-NoReparsePoint $inputFile
    Assert-NoReparsePoint $outputFile
    if ((Get-FileHash -LiteralPath $inputFile -Algorithm SHA256).Hash -ne $entry.SHA256 -or
        (Get-Item -LiteralPath $inputFile).Length -ne $entry.Bytes) {
        throw "Backup integrity check failed: $inputFile"
    }
    $plan += [pscustomobject]@{ Source=$inputFile; Target=$outputFile; Relative=$relative; Hash=$entry.SHA256; Existed=(Test-Path -LiteralPath $outputFile) }
}
if (-not $plan.Count) { throw 'No matching settings or launcher saves found in manifest.json.' }
$targets = ($plan | ForEach-Object { Split-Path $_.Target -Parent } | Sort-Object -Unique) -join ', '
if (-not $PSCmdlet.ShouldProcess($targets, "Restore $($plan.Count) Rainbow Six files")) { return }

$safety = Join-Path ([IO.Path]::GetTempPath()) ('RainbowSix-BeforeRestore-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $safety | Out-Null
# Save every file that will be replaced before writing any game configuration.
foreach ($item in $plan) {
    if ($item.Existed) {
        $saved = Join-Path $safety $item.Relative
        New-Item -ItemType Directory -Path (Split-Path $saved -Parent) -Force | Out-Null
        Copy-Item -LiteralPath $item.Target -Destination $saved
        if ((Get-FileHash -LiteralPath $saved).Hash -ne (Get-FileHash -LiteralPath $item.Target).Hash) {
            throw 'Current configuration changed while saving the safety copy. Run restore again.'
        }
    }
}
$written = @()
try {
    foreach ($item in $plan) {
        New-Item -ItemType Directory -Path (Split-Path $item.Target -Parent) -Force | Out-Null
        $written += $item
        Copy-Item -LiteralPath $item.Source -Destination $item.Target -Force
        if ((Get-FileHash -LiteralPath $item.Target -Algorithm SHA256).Hash -ne $item.Hash) {
            throw "Restored file integrity check failed: $($item.Target)"
        }
    }
} catch {
    foreach ($item in $written) {
        if ($item.Existed) {
            Copy-Item -LiteralPath (Join-Path $safety $item.Relative) -Destination $item.Target -Force
        } elseif (Test-Path -LiteralPath $item.Target) {
            Remove-Item -LiteralPath $item.Target
        }
    }
    throw
}
Write-Output "Restored $($plan.Count) Rainbow Six files."
Write-Output "Previous files, if any, retained in: $safety"
