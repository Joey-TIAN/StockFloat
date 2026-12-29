#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Config,
    [ValidatePattern('\A[A-Za-z0-9][A-Za-z0-9_-]{0,23}\z')]
    [string]$Instance,
    [switch]$CopyWatchlist,
    [switch]$VerifyOnly,
    [switch]$NoStart,
    [switch]$Restart
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'StockFloat needs a Windows desktop with .NET Framework 4.8.' }
$product = 'StockFloat'
if ($Instance) { $product += '.' + $Instance.ToLowerInvariant() }
if ($CopyWatchlist -and !$Instance) { throw '-CopyWatchlist is only for a new named -Instance.' }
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
$profileArgs = @()
if ($Config -or $CopyWatchlist) {
    $profileArgs = @('-', $product)
    if ($Config) { $profileArgs[0] = $Config }
    if ($CopyWatchlist) { $profileArgs += '--copy-watchlist' }
    & $tool check @profileArgs
    if ($LASTEXITCODE -ne 0) { throw 'Invalid profile. The installation is unchanged.' }
}
if ($Config) {
    Push-Location -LiteralPath $PSScriptRoot
    try {
        & .\build\VisualTests.exe --profile $Config
        if ($LASTEXITCODE -ne 0) { throw 'Profile preview failed. The installation is unchanged.' }
        Write-Host "Preview (simulated data): $PSScriptRoot\build\views\profile.png"
    } finally { Pop-Location }
}
Write-Host "Instance: $product"
Write-Host "SHA256 $hash"
if ($VerifyOnly) {
    Write-Host "Verified $source. No installation or launch requested."
    return
}

$targetDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) "Programs\$product"
$target = Join-Path $targetDir "$product.exe"
if (Test-Path -LiteralPath $target) {
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo($target).ProductName -ne 'StockFloat') {
        throw "Unrecognized executable at $target. Move it to a safe location before installing."
    }
}
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
$running = @(Get-Process -Name $product -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })
foreach ($item in $running) {
    if (!$Restart -or $item.Path -ne $target) {
        throw "$product is running. Use -Restart to update this exact installation, or a different -Instance name to run both."
    }
}
foreach ($item in $running) {
    # Request a normal exit only for this exact executable in this desktop session.
    $event = [Threading.EventWaitHandle]::OpenExisting("Local\$product.Exit.$($item.Id)")
    try { [void]$event.Set() } finally { $event.Dispose() }
    if (!$item.WaitForExit(10000)) { throw 'Timed out waiting for StockFloat. Finish exiting from its tray menu.' }
}
$mutex = $null
if ([Threading.Mutex]::TryOpenExisting("Local\$product.Desktop.v1", [ref]$mutex)) {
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
    if ($profileArgs.Count) {
        try {
            & $tool apply @profileArgs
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
    $busy = $null
    if ([Threading.EventWaitHandle]::TryOpenExisting("Local\StockFloat.HotkeyBusy.$($app.Id)", [ref]$busy)) {
        $busy.Dispose()
        Write-Warning 'The configured global shortcut is busy. Choose a different shortcut in preferences.'
    }
    Write-Host "Started $product (PID $($app.Id)). Use the system tray to open preferences or exit."
}
