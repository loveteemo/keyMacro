# KeyMacro 一键发布：编译 -> 上传博客软件发布页 ->（可选）打 GitHub Release
# 用法：
#   .\release.ps1 -Notes "首发：键鼠录制回放、脚本库、步骤编辑"
#   .\release.ps1 -Version 0.1.1 -Notes "修复xxx" -GitHubRelease
param(
    [string]$Version = "",
    [string]$Notes = "",
    [string]$NotesFile = "",
    [string]$App = "KeyMacro",
    [string]$NoteDir = "D:\code\note",
    [switch]$NoBuild,
    [switch]$GitHubRelease,
    [string]$ResultFile = ""
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$src = Join-Path $root "Program.cs"
$sitePage = "https://loveteemo.com/software"
$siteDetail = "https://loveteemo.com/software/$App"
$repo = "loveteemo/keyMacro"

function WriteResult($obj) {
    if ($ResultFile -ne "") {
        $json = $obj | ConvertTo-Json -Compress
        [System.IO.File]::WriteAllText($ResultFile, $json, (New-Object System.Text.UTF8Encoding($false)))
    }
}

function Fail([string]$msg) {
    WriteResult @{ ok = $false; error = $msg }
    Write-Host ""
    Write-Host "发布失败: $msg" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path $src)) { Fail "找不到源码: $src" }
if (-not (Test-Path $NoteDir)) { Fail "找不到 note 项目: $NoteDir" }

$source = [System.IO.File]::ReadAllText($src, [System.Text.Encoding]::UTF8)
$m = [regex]::Match($source, 'public const string Version = "([^"]+)";')
if (-not $m.Success) { Fail "源码里找不到 Program.Version" }
$currentVersion = $m.Groups[1].Value

if ($Version -ne "") {
    if ($Version -notmatch '^\d+(\.\d+){0,3}$') { Fail "版本号格式不正确（示例 0.1.0）" }
    if ($Version -ne $currentVersion) {
        $source = $source.Replace($m.Value, 'public const string Version = "' + $Version + '";')
        [System.IO.File]::WriteAllText($src, $source, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "版本号: $currentVersion -> $Version" -ForegroundColor Cyan
    }
}
$version = if ($Version -ne "") { $Version } else { $currentVersion }
$exe = Join-Path $root ("dist\KeyMacro-" + $version + ".exe")
$plainExe = Join-Path $root "dist\KeyMacro.exe"
Write-Host "发布版本: $App v$version" -ForegroundColor Cyan

if ($NotesFile -ne "") {
    if (-not (Test-Path $NotesFile)) { Fail "找不到更新日志文件: $NotesFile" }
    $Notes = [System.IO.File]::ReadAllText((Resolve-Path $NotesFile), [System.Text.Encoding]::UTF8)
}
if ([string]::IsNullOrWhiteSpace($Notes)) {
    Fail "更新内容不能为空，请用 -Notes 或 -NotesFile 指定"
}

if (-not $NoBuild) {
    Write-Host "编译打包中..." -ForegroundColor Cyan
    Get-Process KeyMacro -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1") -Package
    if ($LASTEXITCODE -ne 0) { Fail "编译失败" }
}
if (-not (Test-Path $exe)) { Fail "找不到安装包: $exe" }

$size = (Get-Item $exe).Length
$exeBytes = [System.IO.File]::ReadAllBytes($exe)
if ($exeBytes.Length -lt 64 -or [BitConverter]::ToUInt16($exeBytes, 0) -ne 0x5A4D) { Fail "安装包不是有效的 EXE" }

$php = Get-Command php -ErrorAction SilentlyContinue
if (-not $php) { Fail "找不到 php 命令（需要 PHP 8 CLI）" }

$notesFileTmp = Join-Path $env:TEMP ("keymacro_notes_" + [guid]::NewGuid().ToString("N") + ".txt")
[System.IO.File]::WriteAllText($notesFileTmp, $Notes, (New-Object System.Text.UTF8Encoding($false)))

Push-Location $NoteDir
try {
    $phpArgs = @(
        "think", "software:publish", $exe,
        "--app=$App",
        "--ver=$version",
        "--notes-file=$notesFileTmp"
    )
    $previousOutputEncoding = [Console]::OutputEncoding
    try {
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
        $out = & $php.Source @phpArgs 2>&1
        $code = $LASTEXITCODE
    }
    finally { [Console]::OutputEncoding = $previousOutputEncoding }
}
finally {
    Pop-Location
    Remove-Item $notesFileTmp -Force -ErrorAction SilentlyContinue
}

$jsonLine = $out | Where-Object { $_ -match '^\s*\{' } | Select-Object -Last 1
if ($code -ne 0 -or -not $jsonLine) {
    Write-Host ($out -join "`n")
    Fail "上传/写库失败"
}
$res = $jsonLine | ConvertFrom-Json
if (-not $res.ok) { Fail $res.error }

Write-Host ""
Write-Host ("发布成功: " + $res.app + " v" + $res.version) -ForegroundColor Green
Write-Host ("安装包: " + $res.file_url)
Write-Host ("大小: " + [math]::Round($res.file_size / 1KB, 1) + " KB")
Write-Host ("发布页: " + $sitePage)
Write-Host ("详情页: " + $siteDetail)

if ($GitHubRelease) {
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if (-not $gh) { Fail "需要 gh CLI 才能创建 GitHub Release" }
    $tag = "v$version"
    $title = "KeyMacro $tag"
    $body = $Notes -replace "`r`n", "`n"
    & $gh.Source release create $tag $exe --repo $repo --title $title --notes $body --clobber 2>&1
    if ($LASTEXITCODE -ne 0) {
        & $gh.Source release upload $tag $exe --repo $repo --clobber 2>&1
        if ($LASTEXITCODE -ne 0) { Write-Host "GitHub Release 失败，请确认仓库已创建且已登录 gh" -ForegroundColor Yellow }
        else { Write-Host "已更新 GitHub Release 资产: $tag" -ForegroundColor Green }
    }
    else { Write-Host "已创建 GitHub Release: $tag" -ForegroundColor Green }
}

WriteResult @{
    ok = $true
    action = $res.action
    id = $res.id
    app = $res.app
    version = $res.version
    file_url = $res.file_url
    file_size = $res.file_size
    page_url = $sitePage
    detail_url = $siteDetail
    local_exe = $exe
    plain_exe = $plainExe
}
