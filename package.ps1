$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'
$releaseDir = Join-Path $root 'release'
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

# 1. 先确保启动器可执行文件为最新编译版本
Write-Host '[1/3] 正在编译最新 AstaLauncher.exe...'
& (Join-Path $root 'build.ps1')

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$storeExts = @('.zip', '.jar', '.mp4', '.webm', '.mkv', '.png', '.jpg', '.jpeg', '.gz', '.7z', '.xz', '.zst')

function Add-FileToZip {
    param(
        [System.IO.Compression.ZipArchive]$Archive,
        [string]$SourcePath,
        [string]$EntryName
    )
    $ext = [System.IO.Path]::GetExtension($SourcePath).ToLowerInvariant()
    $level = if ($storeExts -contains $ext) {
        [System.IO.Compression.CompressionLevel]::NoCompression
    } else {
        [System.IO.Compression.CompressionLevel]::Fastest
    }
    $entry = $Archive.CreateEntry($EntryName.Replace('\', '/'), $level)
    $entry.LastWriteTime = (Get-Item -LiteralPath $SourcePath).LastWriteTime
    $inStream = [System.IO.File]::Open($SourcePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $outStream = $entry.Open()
        try {
            $inStream.CopyTo($outStream)
        } finally {
            $outStream.Dispose()
        }
    } finally {
        $inStream.Dispose()
    }
}

function Add-DirectoryToZip {
    param(
        [System.IO.Compression.ZipArchive]$Archive,
        [string]$SourceDir,
        [string]$EntryPrefix,
        [string[]]$ExcludeRelPrefixes = @(),
        [string[]]$ExcludeExts = @('.java', '.old', '.log', '.lock')
    )
    if (-not (Test-Path -LiteralPath $SourceDir)) { return }
    $baseLen = $SourceDir.TrimEnd('\').Length + 1
    Get-ChildItem -LiteralPath $SourceDir -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($baseLen)
        $relNorm = $rel.Replace('\', '/')
        $ext = $_.Extension.ToLowerInvariant()
        if ($ExcludeExts -contains $ext) { return }
        foreach ($ex in $ExcludeRelPrefixes) {
            if ($relNorm.StartsWith($ex, [System.StringComparison]::OrdinalIgnoreCase)) { return }
        }
        $entryName = if ([string]::IsNullOrEmpty($EntryPrefix)) { $relNorm } else { "$EntryPrefix/$relNorm" }
        Add-FileToZip -Archive $Archive -SourcePath $_.FullName -EntryName $entryName
    }
}

function Add-TextToZip {
    param(
        [System.IO.Compression.ZipArchive]$Archive,
        [string]$EntryName,
        [string]$Content
    )
    $entry = $Archive.CreateEntry($EntryName.Replace('\', '/'), [System.IO.Compression.CompressionLevel]::Fastest)
    $bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($Content)
    $outStream = $entry.Open()
    try {
        $outStream.Write($bytes, 0, $bytes.Length)
    } finally {
        $outStream.Dispose()
    }
}

$readmeText = @"
AstaLauncher 7.3.0 便携启动器整合包使用说明 / Quick Guide
=======================================================

1. 解压即用 · 首次启动语言选择 / Portable & Language Selection:
   将本压缩包解压到任意不含特殊权限限制的目录，双击 AstaLauncher.exe 启动。
   首次启动会弹出中/英双语选择界面，也可随时在「设置 -> 客户端与语言」中即时切换。

2. 从 GitHub 一键拉取 AstaPS 服务端与自动配置运行环境 / GitHub AstaPS & Env Auto-Deploy:
   打开右侧云端部署图标或「设置 -> AstaPS 服务端 -> 部署中心」，可在线拉取 GitHub (MeChen618/AstaPS)
   最新编译好的 JAR 发行版，并自动下载配置便携版 Java 21 (Adoptium)、MongoDB、7.3.0 资源包与 config.json。

3. 匹配本地 7.3.0 国服或国际服客户端 / Match Existing CN or OS 7.3.0 Client:
   点击右下角「定位已有客户端」，支持自动识别国服 (YuanShen.exe) 与国际服 (GenshinImpact.exe)。
   若未下载客户端，也可直接通过右下角下载入口接入官方 Sophon 7.3.0 高速分发源。

4. 内置 CN + OS 双版本 7.3.0 补丁与一键联启 / Dual CN + OS 7.3.0 Built-in Patches:
   启动器内部已集成国服 CN 7.3.0 与国际服 OS 7.3.0 双版本 Astrolabe.dll 补丁，按所匹配客户端自动选用。
   鼠标悬停在右下角「开始游戏」按钮上方，可一键启停 AstaPS 服务端或直接联启游戏。
   启动游戏时自动计算 SHA-256 备份官服原文件并注入补丁，退出游戏后自动无损还原。

5. 默认账号与权限 / Default Account & Permissions:
   已开启自动注册（任意账号登录即自动建号），默认授予最高管理权限。
"@

$prefix = 'AstaLauncher-7.3.0'

# 2. 打包轻量启动器版（仅启动器 + 内置补丁 + 背景动画 + 说明；可在线一键拉取 GitHub AstaPS JAR + Java + MongoDB）
$launcherZipPath = Join-Path $releaseDir 'AstaLauncher-7.3.0-LauncherOnly.zip'
if (Test-Path -LiteralPath $launcherZipPath) { Remove-Item -LiteralPath $launcherZipPath -Force }
Write-Host "[2/3] 正在打包轻量启动器包: $launcherZipPath"

$fs1 = [System.IO.File]::Open($launcherZipPath, [System.IO.FileMode]::Create)
try {
    $zip1 = New-Object System.IO.Compression.ZipArchive($fs1, [System.IO.Compression.ZipArchiveMode]::Create, $false)
    try {
        Add-FileToZip -Archive $zip1 -SourcePath (Join-Path $distDir 'AstaLauncher.exe') -EntryName "$prefix/AstaLauncher.exe"
        Add-FileToZip -Archive $zip1 -SourcePath (Join-Path $assetsDir 'background.mp4') -EntryName "$prefix/assets/background.mp4"
        Add-FileToZip -Archive $zip1 -SourcePath (Join-Path $distDir 'patches\使用说明.txt') -EntryName "$prefix/patches/使用说明.txt"
        Add-TextToZip -Archive $zip1 -EntryName "$prefix/使用说明.txt" -Content $readmeText
    } finally {
        $zip1.Dispose()
    }
} finally {
    $fs1.Dispose()
}

# 3. 打包完整便携整合包（启动器 + 内置补丁 + 背景动画 + JRE 21 + MongoDB + 成品服务端 Jar + 7.3.0 资源包 + 配置表）
$portableZipPath = Join-Path $releaseDir 'AstaLauncher-7.3.0-Portable.zip'
if (Test-Path -LiteralPath $portableZipPath) { Remove-Item -LiteralPath $portableZipPath -Force }
Write-Host "[3/3] 正在打包完整便携整合包: $portableZipPath"

$fs2 = [System.IO.File]::Open($portableZipPath, [System.IO.FileMode]::Create)
try {
    $zip2 = New-Object System.IO.Compression.ZipArchive($fs2, [System.IO.Compression.ZipArchiveMode]::Create, $false)
    try {
        Add-FileToZip -Archive $zip2 -SourcePath (Join-Path $distDir 'AstaLauncher.exe') -EntryName "$prefix/AstaLauncher.exe"
        Add-FileToZip -Archive $zip2 -SourcePath (Join-Path $assetsDir 'background.mp4') -EntryName "$prefix/assets/background.mp4"
        Add-FileToZip -Archive $zip2 -SourcePath (Join-Path $distDir 'patches\使用说明.txt') -EntryName "$prefix/patches/使用说明.txt"
        Add-TextToZip -Archive $zip2 -EntryName "$prefix/使用说明.txt" -Content $readmeText

        # 便携 JRE 21 与 MongoDB 二进制（排除实时锁定的 mongodb/data）
        Add-DirectoryToZip -Archive $zip2 -SourceDir (Join-Path $distDir 'runtime\java') -EntryPrefix "$prefix/runtime/java"
        Add-DirectoryToZip -Archive $zip2 -SourceDir (Join-Path $distDir 'runtime\mongodb\bin') -EntryPrefix "$prefix/runtime/mongodb/bin"
        $zip2.CreateEntry("$prefix/runtime/mongodb/data/") | Out-Null
        $zip2.CreateEntry("$prefix/backups/official/") | Out-Null
        $zip2.CreateEntry("$prefix/server/plugins/") | Out-Null

        # 成品服务端（优先打包最新 AstaPS / grasscutter Jar，兼容已有 SnezhnayaGI-Server.jar，严格排除源码、日志与缓存）
        $serverDir = Join-Path $distDir 'server'
        $jarToPack = Get-ChildItem -LiteralPath $serverDir -Filter '*.jar' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($jarToPack) {
            Add-FileToZip -Archive $zip2 -SourcePath $jarToPack.FullName -EntryName "$prefix/server/$($jarToPack.Name)"
        }
        if (Test-Path -LiteralPath (Join-Path $serverDir 'resources.zip')) {
            Add-FileToZip -Archive $zip2 -SourcePath (Join-Path $serverDir 'resources.zip') -EntryName "$prefix/server/resources.zip"
        }
        if (Test-Path -LiteralPath (Join-Path $serverDir 'config.json')) {
            Add-FileToZip -Archive $zip2 -SourcePath (Join-Path $serverDir 'config.json') -EntryName "$prefix/server/config.json"
        }
        Add-DirectoryToZip -Archive $zip2 -SourceDir (Join-Path $serverDir 'data') -EntryPrefix "$prefix/server/data"
        Add-DirectoryToZip -Archive $zip2 -SourceDir (Join-Path $serverDir 'rewards') -EntryPrefix "$prefix/server/rewards"
        Add-DirectoryToZip -Archive $zip2 -SourceDir (Join-Path $serverDir 'GM Handbook') -EntryPrefix "$prefix/server/GM Handbook"
    } finally {
        $zip2.Dispose()
    }
} finally {
    $fs2.Dispose()
}

$lItem = Get-Item -LiteralPath $launcherZipPath
$pItem = Get-Item -LiteralPath $portableZipPath
Write-Host ("PACKAGE_OK LauncherOnly={0:N2} MB Portable={1:N2} MB" -f ($lItem.Length / 1MB), ($pItem.Length / 1MB))
Write-Host ("LAUNCHER_SHA256=" + (Get-FileHash -LiteralPath $launcherZipPath -Algorithm SHA256).Hash)
Write-Host ("PORTABLE_SHA256=" + (Get-FileHash -LiteralPath $portableZipPath -Algorithm SHA256).Hash)
