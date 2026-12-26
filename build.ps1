param(
    [switch]$Package
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { throw 'Windows .NET Framework 4.x compiler not found.' }
$sources = @(
    (Join-Path $PSScriptRoot 'Native.cs'),
    (Join-Path $PSScriptRoot 'UiTheme.cs'),
    (Join-Path $PSScriptRoot 'Hotkeys.cs'),
    (Join-Path $PSScriptRoot 'MacroScript.cs'),
    (Join-Path $PSScriptRoot 'Recorder.cs'),
    (Join-Path $PSScriptRoot 'Player.cs'),
    (Join-Path $PSScriptRoot 'MainForm.cs'),
    (Join-Path $PSScriptRoot 'AppSettings.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Layout.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Steps.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Hotkeys.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Playback.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Library.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Input.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Workspace.cs'),
    (Join-Path $PSScriptRoot 'MainForm.Editing.cs'),
    (Join-Path $PSScriptRoot 'Update.cs'),
    (Join-Path $PSScriptRoot 'SelfTests.cs'),
    (Join-Path $PSScriptRoot 'Program.cs')
)
$output = Join-Path $PSScriptRoot 'KeyMacro.exe'
$testExe = Join-Path $PSScriptRoot 'KeyMacro.selftest.exe'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'app.ico'
if (!(Test-Path $icon)) { throw "缺少 app.ico，桌面/资源管理器图标会空白" }
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll'
)
& $compiler @cscArgs "/out:$testExe" $sources
if ($LASTEXITCODE -ne 0) { throw "Compile failed: $LASTEXITCODE" }
$report = Join-Path $PSScriptRoot 'self-test.txt'
$test = Start-Process -FilePath $testExe -ArgumentList @('--self-test', ('"' + $report + '"')) -Wait -PassThru
if ($test.ExitCode -ne 0) { throw "Self-test failed: $report" }
Get-Content -LiteralPath $report
Remove-Item -LiteralPath $testExe -Force -ErrorAction SilentlyContinue
# 正式包：普通权限清单 + Win32 图标（桌面快捷方式）+ 内嵌图标（窗体标题栏）
& $compiler @cscArgs "/win32manifest:$manifest" "/win32icon:$icon" "/res:$icon,KeyMacro.app.ico" "/out:$output" $sources
if ($LASTEXITCODE -ne 0) { throw "Compile failed: $LASTEXITCODE" }

# 从 Program.cs 读出版本号，便于发布命名
$version = '0.1.0'
$programCs = Join-Path $PSScriptRoot 'Program.cs'
$vm = [regex]::Match([System.IO.File]::ReadAllText($programCs), 'public const string Version = "([^"]+)";')
if ($vm.Success) { $version = $vm.Groups[1].Value }

if ($Package) {
    $dist = Join-Path $PSScriptRoot 'dist'
    $scripts = Join-Path $dist 'scripts'
    $srcScripts = Join-Path $PSScriptRoot 'scripts'
    New-Item -ItemType Directory -Path $scripts -Force | Out-Null
    Copy-Item -LiteralPath $output -Destination (Join-Path $dist ("KeyMacro-" + $version + ".exe")) -Force
    try {
        Copy-Item -LiteralPath $output -Destination (Join-Path $dist 'KeyMacro.exe') -Force -ErrorAction Stop
    }
    catch {
        Write-Warning "dist\KeyMacro.exe is in use; close it and rebuild to refresh it. Versioned exe is up to date."
    }
    if (Test-Path $srcScripts) {
        Get-ChildItem -LiteralPath $srcScripts -File | Where-Object { -not (Test-Path (Join-Path $scripts $_.Name)) } |
            Copy-Item -Destination $scripts
    }
    Write-Host ("Package ready v" + $version + " (exe + scripts):")
    Get-ChildItem -LiteralPath $dist | Select-Object Name, Length, FullName
    Get-ChildItem -LiteralPath $scripts -ErrorAction SilentlyContinue | Select-Object Name, Length
}
else {
    Get-Item -LiteralPath $output | Select-Object Name, Length, FullName
}
