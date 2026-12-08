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
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    "/out:$output" $sources
if ($LASTEXITCODE -ne 0) { throw "Compile failed: $LASTEXITCODE" }
$report = Join-Path $PSScriptRoot 'self-test.txt'
$test = Start-Process -FilePath $output -ArgumentList @('--self-test', ('"' + $report + '"')) -Wait -PassThru
if ($test.ExitCode -ne 0) { throw "Self-test failed: $report" }
Get-Content -LiteralPath $report

# 从 Program.cs 读出版本号，便于发布命名
$version = '1.0.0'
$programCs = Join-Path $PSScriptRoot 'Program.cs'
$vm = [regex]::Match([System.IO.File]::ReadAllText($programCs), 'public const string Version = "([^"]+)";')
if ($vm.Success) { $version = $vm.Groups[1].Value }

if ($Package) {
    $dist = Join-Path $PSScriptRoot 'dist'
    $scripts = Join-Path $dist 'scripts'
    $srcScripts = Join-Path $PSScriptRoot 'scripts'
    $backup = Join-Path $env:TEMP ('KeyMacro-scripts-' + [guid]::NewGuid().ToString('N'))
    if (Test-Path $scripts) {
        New-Item -ItemType Directory -Path $backup | Out-Null
        Copy-Item -LiteralPath (Join-Path $scripts '*') -Destination $backup -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
    New-Item -ItemType Directory -Path $dist | Out-Null
    Copy-Item -LiteralPath $output -Destination (Join-Path $dist 'KeyMacro.exe') -Force
    Copy-Item -LiteralPath $output -Destination (Join-Path $dist ("KeyMacro-" + $version + ".exe")) -Force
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
