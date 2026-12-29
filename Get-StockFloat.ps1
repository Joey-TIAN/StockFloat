#requires -Version 5.1
# Standalone source fetcher. It never executes files from the downloaded project.
[CmdletBinding()]
param(
    [string]$Destination = '.\StockFloat',
    [switch]$ArchiveOnly,
    [ValidateRange(5,300)][int]$GitTimeoutSeconds = 25
)
$ErrorActionPreference = 'Stop'
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$target = [IO.Path]::GetFullPath($target).TrimEnd('\','/')
if (Test-Path -LiteralPath $target) { throw "Destination exists. Choose a new -Destination to protect local edits: $target" }
$parent = [IO.Path]::GetDirectoryName($target)
[void][IO.Directory]::CreateDirectory($parent)
$id = 'stockfloat-fetch-' + [guid]::NewGuid().ToString('N')
$stage = Join-Path $parent $id
$gitUrl = 'https://github.com/Joey-TIAN/StockFloat.git'
$archiveUrls = @(
    'https://codeload.github.com/Joey-TIAN/StockFloat/zip/refs/heads/main',
    'https://github.com/Joey-TIAN/StockFloat/archive/refs/heads/main.zip'
)

function Test-StockFloatSources([string]$Folder) {
    foreach ($name in 'AGENTS.md','Deploy.ps1','Build.ps1','App.cs','LICENSE') {
        if (![IO.File]::Exists((Join-Path $Folder $name))) { return $false }
    }
    return $true
}

function Get-StockFloatClone {
    $git = Get-Command git.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$git) { Write-Host 'Git was not found. Using an official GitHub ZIP.'; return }
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $git.Source
    $info.WorkingDirectory = $stage
    $info.Arguments = "-c credential.helper= -c http.lowSpeedLimit=1 -c http.lowSpeedTime=15 clone --depth 1 --no-tags --no-progress $gitUrl checkout"
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.EnvironmentVariables['GIT_TERMINAL_PROMPT'] = '0'
    $process = [Diagnostics.Process]::Start($info)
    try {
        if (!$process.WaitForExit($GitTimeoutSeconds * 1000)) {
            $process.Kill()
            [void]$process.WaitForExit(3000)
            throw 'Git timed out.'
        }
        if ($process.ExitCode -ne 0) { throw "Git exited with code $($process.ExitCode)." }
        $checkout = Join-Path $stage 'checkout'
        if (!(Test-StockFloatSources $checkout)) { throw 'Incomplete checkout.' }
        return $checkout
    } finally { $process.Dispose() }
}

function Get-StockFloatArchive([string]$Url, [int]$Attempt) {
    $zip = Join-Path $stage "archive-$Attempt.zip"
    $unpack = Join-Path $stage "archive-$Attempt"
    # Windows PowerShell can keep a partially received response open beyond TimeoutSec.
    # Bound both connection and transfer time. Only use HTTPS and keep certificate checks on.
    $curl = Get-Command curl.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($curl -and $Attempt -ne 2) {
        & $curl.Source --disable --fail --silent --show-error --location --max-redirs 4 --proto '=https' --proto-redir '=https' --connect-timeout 8 --max-time 22 --max-filesize 8388608 --output $zip $Url
        if ($LASTEXITCODE -ne 0) { throw "curl exited with code $LASTEXITCODE." }
    } else {
        Add-Type -AssemblyName System.Net.Http
        $client = [Net.Http.HttpClient]::new()
        try {
            $client.Timeout = [TimeSpan]::FromSeconds(20)
            $client.MaxResponseContentBufferSize = 8MB
            $client.DefaultRequestHeaders.UserAgent.ParseAdd('StockFloat-Source/1.7')
            $transfer = $client.GetByteArrayAsync([Uri]$Url)
            if (!$transfer.Wait(22000)) { throw 'Archive download timed out.' }
            [IO.File]::WriteAllBytes($zip,$transfer.Result)
        } finally { $client.Dispose() }
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $size = 0L
        foreach ($entry in $archive.Entries) {
            $size += $entry.Length
            if ($size -gt 64MB -or !$entry.FullName.StartsWith('StockFloat-main/',[StringComparison]::Ordinal) -or
                $entry.FullName -match '[:\\]|(^|/)\.\.(/|$)') { throw 'Unexpected archive contents.' }
        }
    } finally { $archive.Dispose() }
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,$unpack)
    $source = Join-Path $unpack 'StockFloat-main'
    if (!(Test-StockFloatSources $source)) { throw 'Incomplete archive.' }
    return $source
}

$oldProtocols = [Net.ServicePointManager]::SecurityProtocol
$created = New-Item -ItemType Directory -Path $stage
try {
    $source = $null
    $method = 'Git'
    if (!$ArchiveOnly) {
        try { $source = Get-StockFloatClone }
        catch { Write-Warning "$($_.Exception.Message) Falling back to an official GitHub ZIP." }
    }
    if (!$source) {
        $method = 'ZIP'
        [Net.ServicePointManager]::SecurityProtocol = $oldProtocols -bor [Net.SecurityProtocolType]::Tls12
        foreach ($attempt in 1..3) {
            try {
                $source = Get-StockFloatArchive $archiveUrls[($attempt-1) % $archiveUrls.Count] $attempt
                break
            } catch {
                Write-Warning "ZIP attempt $attempt failed: $($_.Exception.Message)"
                if ($attempt -lt 3) { Start-Sleep -Seconds $attempt }
            }
        }
        if (!$source) { throw 'Cannot retrieve StockFloat. Check GitHub connectivity and retry. No files were installed.' }
    }
    # Rename within the same parent. Move fails if another process created the destination.
    [IO.Directory]::Move($source,$target)
    Write-Host "StockFloat source ready ($method): $target"
    Write-Host 'Review AGENTS.md and the deployment scripts, then run .\Deploy.ps1 from the source directory.'
} finally {
    [Net.ServicePointManager]::SecurityProtocol = $oldProtocols
    $resolved = (Resolve-Path -LiteralPath $stage).ProviderPath
    if ($resolved -eq $created.FullName -and $resolved -eq $stage -and
        [IO.Path]::GetFileName($resolved) -eq $id -and [IO.Path]::GetDirectoryName($resolved) -eq $parent -and
        !((Get-Item -LiteralPath $resolved -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Force -Recurse -ErrorAction Continue
    }
}
