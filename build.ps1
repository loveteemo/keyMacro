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
# 正式包：管理员清单 + Win32 图标（桌面快捷方式）+ 内嵌图标（窗体标题栏）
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
    $backup = Join-Path $env:TEMP ('KeyMacro-scripts-' + [guid]::NewGuid().ToString('N'))
    $oldExes = Join-Path $env:TEMP ('KeyMacro-exes-' + [guid]::NewGuid().ToString('N'))
    if (Test-Path $scripts) {
        New-Item -ItemType Directory -Path $backup | Out-Null
        Copy-Item -LiteralPath (Join-Path $scripts '*') -Destination $backup -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $dist) {
        New-Item -ItemType Directory -Path $oldExes | Out-Null
        Copy-Item -Path (Join-Path $dist 'KeyMacro-*.exe') -Destination $oldExes -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $dist -Recurse -Force
    }
    New-Item -ItemType Directory -Path $dist | Out-Null
    Copy-Item -LiteralPath $output -Destination (Join-Path $dist 'KeyMacro.exe') -Force
    Copy-Item -LiteralPath $output -Destination (Join-Path $dist ("KeyMacro-" + $version + ".exe")) -Force
    if (Test-Path $oldExes) {
        Get-ChildItem -LiteralPath $oldExes -Filter 'KeyMacro-*.exe' | ForEach-Object {
            if ($_.Name -ne ("KeyMacro-" + $version + ".exe")) {
                Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dist $_.Name) -Force
            }
        }
        Remove-Item -LiteralPath $oldExes -Recurse -Force -ErrorAction SilentlyContinue
    }
    New-Item -ItemType Directory -Path $scripts | Out-Null
    if (Test-Path $srcScripts) {
        Copy-Item -LiteralPath (Join-Path $srcScripts '*') -Destination $scripts -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $backup) {
        Copy-Item -LiteralPath (Join-Path $backup '*') -Destination $scripts -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host ("Package ready v" + $version + " (exe + scripts):")
    Get-ChildItem -LiteralPath $dist | Select-Object Name, Length, FullName
    Get-ChildItem -LiteralPath $scripts -ErrorAction SilentlyContinue | Select-Object Name, Length
}
else {
    Get-Item -LiteralPath $output | Select-Object Name, Length, FullName
}
