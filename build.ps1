param(
    [switch]$Test,
    [switch]$All
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fx = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"; $fx = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319" }

New-Item -ItemType Directory -Force -Path "build" | Out-Null
New-Item -ItemType Directory -Force -Path "dist" | Out-Null

$coreRefs = @(
    "/r:$fx\System.dll", "/r:$fx\System.Core.dll", "/r:$fx\System.Net.Http.dll",
    "/r:$fx\System.Web.Extensions.dll", "/r:$fx\System.IO.Compression.dll",
    "/r:$fx\System.IO.Compression.FileSystem.dll", "/r:$fx\System.Security.dll"
)
$core = @(Get-ChildItem "src\Core\*.cs" | ForEach-Object { $_.FullName })

# --- Тестовая консольная сборка ядра ---
$testArgs = @("/nologo", "/codepage:65001", "/target:exe", "/optimize+", "/platform:anycpu", "/out:build\ZebroYLauncher.Test.exe") + $coreRefs + $core + @((Join-Path $root "src\TestMain.cs"))
& $csc @testArgs
if ($LASTEXITCODE -ne 0) { throw "Ошибка компиляции тестовой сборки" }
Write-Host "OK: build\ZebroYLauncher.Test.exe"

if ($Test) { exit 0 }

# --- GUI-сборка ---
$uiRefs = $coreRefs + @("/r:$fx\System.Drawing.dll", "/r:$fx\System.Windows.Forms.dll", "/r:$fx\System.Xaml.dll", "/r:$fx\WPF\PresentationCore.dll", "/r:$fx\WPF\WindowsBase.dll")
$ui = @(Get-ChildItem "src\Ui\*.cs" -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
if ($ui.Count -eq 0) { Write-Host "UI-файлов пока нет — GUI не собираю."; exit 0 }
$guiArgs = @("/nologo", "/codepage:65001", "/target:winexe", "/optimize+", "/platform:anycpu", "/out:dist\ZebroYLauncher.exe") + $uiRefs + $core + $ui
if (Test-Path "assets\app.ico") { $guiArgs += "/win32icon:assets\app.ico" }
if (Test-Path "assets\zl_logo.png") { $guiArgs += "/resource:assets\zl_logo.png,zl_logo.png" }
if (Test-Path "src\app.manifest") { $guiArgs += "/win32manifest:src\app.manifest" }
& $csc @guiArgs
if ($LASTEXITCODE -ne 0) { throw "Ошибка компиляции GUI" }
Copy-Item "build\ZebroYLauncher.Test.exe" "dist\ZebroYLauncher.Test.exe" -Force
Write-Host "OK: dist\ZebroYLauncher.exe"
