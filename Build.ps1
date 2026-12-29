param([switch]$Test, [switch]$Live, [switch]$Native, [switch]$RefreshCatalog)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This WPF desktop application requires Windows.' }
Push-Location -LiteralPath $PSScriptRoot
try {
    $net = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Release -ErrorAction SilentlyContinue
    if (!$net -or $net.Release -lt 528040) { throw 'Install .NET Framework 4.8 or newer, then retry.' }
    $framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath $framework)) { $framework = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319' }
    $compiler = Join-Path $framework 'csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw "The Windows .NET Framework C# compiler is missing: $compiler" }
    $refs = @('/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:Microsoft.CSharp.dll',
        '/r:System.Xaml.dll',"/r:$framework\WPF\PresentationCore.dll",
        "/r:$framework\WPF\PresentationFramework.dll","/r:$framework\WPF\WindowsBase.dll")
    function Invoke-FloatCompiler {
        & $compiler /nologo /codepage:65001 /optimize+ /platform:anycpu @args
        if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    }
    function Invoke-FloatCheck {
        param([string]$FileName)
        & $FileName @args
        if ($LASTEXITCODE -ne 0) { throw "Run failed: $FileName" }
    }
    $release = 'dist\StockFloat'
    New-Item -ItemType Directory -Force -Path 'build',$release | Out-Null
    if($RefreshCatalog) {
        Invoke-FloatCompiler /nowarn:0649 /r:System.Web.Extensions.dll /out:build\CatalogTool.exe tools\CatalogTool.cs Securities.cs Models.cs Market.cs
        Invoke-FloatCheck .\build\CatalogTool.exe data\securities.gz
        $refs += '/resource:data\securities.gz,StockFloat.securities.gz'
    }
    Invoke-FloatCompiler /r:System.Drawing.dll /out:build\BrandIcon.exe tools\BrandIcon.cs
    Invoke-FloatCheck .\build\BrandIcon.exe build\StockFloat.ico
    Invoke-FloatCompiler @refs /target:winexe '/resource:LICENSE,StockFloat.LICENSE' /win32icon:build\StockFloat.ico "/out:$release\StockFloat.exe" *.cs
    Copy-Item -LiteralPath '使用说明.txt','LICENSE' -Destination $release -Force
    if ($Test -or $Live -or $Native) {
        $profileSources = @('AppInstance.cs','Models.cs','Data.cs','Market.cs','tools\ProfileTool.cs')
        Invoke-FloatCompiler /nowarn:0649 /r:System.Web.Extensions.dll /out:build\ProfileTool.exe @profileSources
        Invoke-FloatCompiler /nowarn:0649 /r:System.Web.Extensions.dll /main:StockFloat.ProfileTests /out:build\ProfileTests.exe @profileSources tests\ProfileTests.cs
        Invoke-FloatCheck .\build\ProfileTests.exe
        Invoke-FloatCompiler @refs /nowarn:0649 /out:build\CatalogTests.exe Models.cs Market.cs Securities.cs tests\CatalogTests.cs
        Invoke-FloatCheck .\build\CatalogTests.exe
        Invoke-FloatCompiler /out:build\IndicatorTests.exe Models.cs Indicators.cs tests\IndicatorTests.cs
        Invoke-FloatCheck .\build\IndicatorTests.exe
        Invoke-FloatCompiler /out:build\GuidanceTests.exe Models.cs Indicators.cs Guidance.cs tests\GuidanceTests.cs
        Invoke-FloatCheck .\build\GuidanceTests.exe
        Invoke-FloatCompiler /nowarn:0649 /define:FEED_TEST /out:build\FeedTests.exe Models.cs Data.cs tests\FeedTests.cs
        Invoke-FloatCheck .\build\FeedTests.exe
        Invoke-FloatCompiler /nowarn:0649 /r:System.Web.Extensions.dll /out:build\MarketTests.exe Models.cs Market.cs tests\MarketTests.cs
        if ($Live) { Invoke-FloatCheck .\build\MarketTests.exe --live }
        else { Invoke-FloatCheck .\build\MarketTests.exe }
        Invoke-FloatCompiler @refs /define:VISUAL_TEST /main:StockFloat.Desk /win32icon:build\StockFloat.ico /out:build\VisualTests.exe *.cs tools\ProfileTool.cs tests\VisualTests.cs tests\Preview.cs
        Invoke-FloatCheck .\build\VisualTests.exe --offline
        if ($Live) { Invoke-FloatCheck .\build\VisualTests.exe --live }
        if ($Native) {
            Invoke-FloatCheck .\build\VisualTests.exe --login
            Invoke-FloatCheck .\build\VisualTests.exe --native
        }
    }
    $result = Get-Item -LiteralPath "$release\StockFloat.exe"
    Write-Host "Built $($result.FullName) ($($result.Length) bytes)"
} finally {
    Pop-Location
}
