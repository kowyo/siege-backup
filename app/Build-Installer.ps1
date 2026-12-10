[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts'),
    [string]$InstallerCompiler
)

$ErrorActionPreference = 'Stop'
if (-not $InstallerCompiler) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) {
        $InstallerCompiler = $command.Source
    } else {
        $locations = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
        )
        $InstallerCompiler = $locations | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
}
if (-not $InstallerCompiler) { throw 'Install Inno Setup 6 or provide -InstallerCompiler.' }

$output = [IO.Path]::GetFullPath($OutputDirectory)
$publish = Join-Path $PSScriptRoot ('artifacts\publish-' + [guid]::NewGuid().ToString('N'))
$project = Join-Path $PSScriptRoot 'SiegeBackup.csproj'
& dotnet publish $project -c Release -r win-x64 --self-contained -o $publish
if ($LASTEXITCODE) { throw 'WinUI app publish failed.' }

& $InstallerCompiler /Q "/DPublishDir=$publish" "/DOutputPath=$output" (Join-Path $PSScriptRoot 'Installer.iss')
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
Write-Output (Join-Path $output 'SiegeBackupSetup-x64.exe')
