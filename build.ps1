$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Path $dist -Force | Out-Null

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
if (-not (Test-Path $csc)) { throw ".NET Framework 4.8 compiler not found at $csc" }

$ico = Join-Path $root "assets\app.ico"
$out = Join-Path $dist "MistyBar.exe"
$sources = Get-ChildItem (Join-Path $root "src") -Filter "*.cs" | Select-Object -ExpandProperty FullName

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/out:$out",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:System.Xaml.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Web.Extensions.dll",
    "/r:Microsoft.CSharp.dll"
)
if (Test-Path $ico) { $argsList += "/win32icon:$ico" }
$argsList += $sources

& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

$kb = [math]::Round((Get-Item $out).Length / 1KB, 1)
Write-Host "Built $out ($kb KB) successfully!" -ForegroundColor Green
