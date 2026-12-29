#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Config,
    [switch]$VerifyOnly,
    [switch]$NoStart,
    [switch]$Restart
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'StockFloat needs a Windows desktop with .NET Framework 4.8.' }
if ($PSBoundParameters.ContainsKey('Config')) {
    if ([string]::IsNullOrWhiteSpace($Config) -or !(Test-Path -LiteralPath $Config -PathType Leaf)) {
        throw 'Pass a path to a JSON file with -Config.'
    }
    $Config = (Resolve-Path -LiteralPath $Config).ProviderPath
}

# Build, test and parse the profile before changing a running installation.
& (Join-Path $PSScriptRoot 'Build.ps1') -Test
$tool = Join-Path $PSScriptRoot 'build\ProfileTool.exe'
$release = Join-Path $PSScriptRoot 'dist\StockFloat'
$source = Join-Path $release 'StockFloat.exe'
$hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
if ($Config) {
    & $tool check $Config
    if ($LASTEXITCODE -ne 0) { throw 'Invalid profile. The installation is unchanged.' }
}
Write-Host "SHA256 $hash"
if ($VerifyOnly) {
    Write-Host "Verified $source. No installation or launch requested."
    return
}

$targetDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\StockFloat'
$target = Join-Path $targetDir 'StockFloat.exe'
if (Test-Path -LiteralPath $target) {
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo($target).ProductName -ne 'StockFloat') {
        throw "Unrecognized executable at $target. Move it to a safe location before installing."
    }
}
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
$running = @(Get-Process -Name StockFloat -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })
foreach ($item in $running) {
    if (!$Restart -or $item.Path -ne $target) {
        throw 'StockFloat is running. Exit from the tray, or use -Restart to update this installation. Other copies are never closed.'
    }
}
foreach ($item in $running) {
    # Request a normal exit only for this exact executable in this desktop session.
    $event = [Threading.EventWaitHandle]::OpenExisting("Local\StockFloat.Exit.$($item.Id)")
    try { [void]$event.Set() } finally { $event.Dispose() }
    if (!$item.WaitForExit(10000)) { throw 'Timed out waiting for StockFloat. Finish exiting from its tray menu.' }
}
$mutex = $null
if ([Threading.Mutex]::TryOpenExisting('Local\StockFloat.Desktop.v1', [ref]$mutex)) {
    $mutex.Dispose()
    throw 'Another copy is running in this session. Exit StockFloat from the tray before updating.'
}

[void][IO.Directory]::CreateDirectory($targetDir)
$staged = Join-Path $targetDir ("stockfloat-{0}.tmp" -f [guid]::NewGuid().ToString('N'))
$backup = "$target.previous"
$updating = Test-Path -LiteralPath $target
try {
    [IO.File]::Copy($source,$staged)
    if ((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ne $hash) { throw 'Staged file hash mismatch.' }
    Copy-Item -LiteralPath (Join-Path $release 'LICENSE'),(Join-Path $release '使用说明.txt') -Destination $targetDir -Force
    if ($updating) { [IO.File]::Replace($staged,$target,$backup) }
    else { [IO.File]::Move($staged,$target) }
    if ($Config) {
        try {
            & $tool apply $Config
            if ($LASTEXITCODE -ne 0) { throw 'Could not apply profile. Check settings.xml and its directory permissions.' }
        } catch {
            if ($updating) { [IO.File]::Replace($backup,$target,$null) }
            else { [IO.File]::Delete($target) }
            throw
        }
    }
} finally {
    if (Test-Path -LiteralPath $staged) { [IO.File]::Delete($staged) }
}
Write-Host "Installed $target"
if (!$NoStart) {
    $app = Start-Process -FilePath $target -WorkingDirectory $targetDir -PassThru
    if (!$app.WaitForInputIdle(15000) -or $app.HasExited) {
        throw "The app did not reach the desktop. Check running copies and $target"
    }
    Write-Host "Started StockFloat (PID $($app.Id)). Use the system tray to open preferences or exit."
}
