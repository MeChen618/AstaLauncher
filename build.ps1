$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'
$distAssetsDir = Join-Path $distDir 'assets'
$distPatchesDir = Join-Path $distDir 'patches'
$distServerDir = Join-Path $distDir 'server'

New-Item -ItemType Directory -Force -Path $distDir, $distAssetsDir, $distPatchesDir, $distServerDir | Out-Null

# 1. Generate a crisp custom AstaPS .ico file using System.Drawing
Add-Type -AssemblyName System.Drawing
$icoPath = Join-Path $assetsDir 'app.ico'

function New-AstaIconFile([string]$outPath) {
    $size = 64
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $bgRect = New-Object System.Drawing.Rectangle(2, 2, 60, 60)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $bgRect,
        [System.Drawing.Color]::FromArgb(255, 22, 38, 72),
        [System.Drawing.Color]::FromArgb(255, 42, 78, 145),
        45.0
    )
    $g.FillEllipse($bgBrush, $bgRect)

    $ringPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(230, 255, 205, 40), 2.5)
    $g.DrawEllipse($ringPen, 4, 4, 56, 56)

    # Four-point frost star emblem
    $pts = @(
        (New-Object System.Drawing.PointF(32, 11)),
        (New-Object System.Drawing.PointF(37.5, 26.5)),
        (New-Object System.Drawing.PointF(53, 32)),
        (New-Object System.Drawing.PointF(37.5, 37.5)),
        (New-Object System.Drawing.PointF(32, 53)),
        (New-Object System.Drawing.PointF(26.5, 37.5)),
        (New-Object System.Drawing.PointF(11, 32)),
        (New-Object System.Drawing.PointF(26.5, 26.5))
    )
    $starBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Rectangle(10, 10, 44, 44)),
        [System.Drawing.Color]::White,
        [System.Drawing.Color]::FromArgb(255, 165, 228, 255),
        90.0
    )
    $g.FillPolygon($starBrush, $pts)

    $msPng = New-Object System.IO.MemoryStream
    $bmp.Save($msPng, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $msPng.ToArray()

    $fs = [System.IO.File]::Open($outPath, [System.IO.FileMode]::Create)
    $bw = New-Object System.IO.BinaryWriter($fs)
    # ICONDIR header
    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]1)
    # ICONDIRENTRY (PNG-encoded 64x64)
    $bw.Write([Byte]64)
    $bw.Write([Byte]64)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$pngBytes.Length)
    $bw.Write([UInt32]22)
    $bw.Write($pngBytes)
    $bw.Close()
    $fs.Close()
    $msPng.Dispose()
    $starBrush.Dispose()
    $ringPen.Dispose()
    $bgBrush.Dispose()
    $g.Dispose()
    $bmp.Dispose()
}

New-AstaIconFile -outPath $icoPath
Write-Host "Generated icon: $icoPath"

# 2. Compile AstaLauncher.exe with built-in .NET Framework 4.8 csc.exe + embedded patches & Zstd
$fwDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fwDir 'csc.exe'
$wpfDir = Join-Path $fwDir 'WPF'
$outExe = Join-Path $distDir 'AstaLauncher.exe'
foreach ($legacyName in @('AstaPSLauncher.exe', 'SnezhnayaGI.exe')) {
    $legacyExe = Join-Path $distDir $legacyName
    if (Test-Path $legacyExe) {
        try { Remove-Item -LiteralPath $legacyExe -Force -ErrorAction Stop } catch { }
    }
}
# 若启动器正在运行中导致 AstaLauncher.exe 被占用，先原子重命名为 .old，避免中断正在监听的游戏补丁会话
if (Test-Path $outExe) {
    try {
        $fsCheck = [System.IO.File]::Open($outExe, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $fsCheck.Close()
    } catch {
        $backupRunning = Join-Path $distDir 'AstaLauncher.exe.old'
        if (Test-Path $backupRunning) { Remove-Item -LiteralPath $backupRunning -Force -ErrorAction SilentlyContinue }
        Move-Item -LiteralPath $outExe -Destination $backupRunning -Force
        Write-Host "Detected running launcher instance; staged old executable to AstaLauncher.exe.old"
    }
}
$manifest = Join-Path $assetsDir 'app.manifest'
$astrolabeDll = Join-Path $assetsDir 'Astrolabe.dll'
$astrolabeOsDll = Join-Path $assetsDir 'Astrolabe_OS.dll'
$zstdDll = Join-Path $assetsDir 'libzstd.dll'
$bgVideo = Join-Path $assetsDir 'background.mp4'

$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName }

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:x64',
    '/utf8output',
    "/out:$outExe",
    "/win32icon:$icoPath",
    "/win32manifest:$manifest",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$fwDir\System.Xaml.dll",
    "/r:$fwDir\System.dll",
    "/r:$fwDir\System.Core.dll",
    "/r:$fwDir\System.Drawing.dll",
    "/r:$fwDir\System.Windows.Forms.dll",
    "/r:$fwDir\System.Net.Http.dll",
    "/r:$fwDir\System.Web.Extensions.dll",
    "/r:$fwDir\System.IO.Compression.dll",
    "/r:$fwDir\System.IO.Compression.FileSystem.dll"
)
if (Test-Path $astrolabeDll) {
    $argsList += "/resource:$astrolabeDll,AstaLauncher.Embedded.Astrolabe.dll"
    Write-Host "Embedding built-in CN 7.3.0 patch: $astrolabeDll -> AstaLauncher.Embedded.Astrolabe.dll"
}
if (Test-Path $astrolabeOsDll) {
    $argsList += "/resource:$astrolabeOsDll,AstaLauncher.Embedded.Astrolabe_OS.dll"
    Write-Host "Embedding built-in OS 7.3.0 patch: $astrolabeOsDll -> AstaLauncher.Embedded.Astrolabe_OS.dll"
}
if (Test-Path $zstdDll) {
    $argsList += "/resource:$zstdDll,AstaLauncher.Embedded.libzstd.dll"
    Write-Host "Embedding Zstd native codec: $zstdDll -> AstaLauncher.Embedded.libzstd.dll"
}
if (Test-Path $bgVideo) {
    $argsList += "/resource:$bgVideo,AstaLauncher.Embedded.background.mp4"
    Write-Host "Embedding 2K background video: $bgVideo -> AstaLauncher.Embedded.background.mp4"
}
$argsList += $sources

Write-Host "Compiling AstaLauncher.exe ($($sources.Count) source files)..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

# 3. Copy bundled background video & helper notes into dist/
if (Test-Path $bgVideo) {
    $dstVideo = Join-Path $distAssetsDir 'background.mp4'
    $needCopy = $true
    if (Test-Path $dstVideo) {
        $srcItem = Get-Item -LiteralPath $bgVideo
        $dstItem = Get-Item -LiteralPath $dstVideo
        if ($srcItem.Length -eq $dstItem.Length) {
            $srcHash = (Get-FileHash -LiteralPath $bgVideo -Algorithm SHA256).Hash
            $dstHash = (Get-FileHash -LiteralPath $dstVideo -Algorithm SHA256).Hash
            if ($srcHash -eq $dstHash) { $needCopy = $false }
        }
    }
    if ($needCopy) {
        try {
            Copy-Item -LiteralPath $bgVideo -Destination $dstVideo -Force -ErrorAction Stop
            Write-Host "Bundled background.mp4 -> dist\assets\background.mp4"
        } catch {
            try {
                $backupVid = Join-Path $distAssetsDir 'background.mp4.old'
                if (Test-Path $backupVid) { Remove-Item -LiteralPath $backupVid -Force -ErrorAction SilentlyContinue }
                Move-Item -LiteralPath $dstVideo -Destination $backupVid -Force -ErrorAction Stop
                Copy-Item -LiteralPath $bgVideo -Destination $dstVideo -Force -ErrorAction Stop
                Write-Host "Staged locked background.mp4 -> background.mp4.old and deployed new 2K background.mp4"
            } catch {
                Write-Warning "dist\assets\background.mp4 is currently locked by running launcher; release zips will still include the new assets\background.mp4."
            }
        }
    } else {
        Write-Host "Bundled background.mp4 is already up-to-date."
    }
}

$patchReadme = @"
请将需要替换到原神客户端的补丁文件放入此目录中（保持与客户端目录一致的相对路径）。
例如：
- 如果补丁要替换客户端根目录下的 mhypbase.dll，请直接放到本文件夹根目录下。
- 如果补丁要替换子目录中的文件（如 YuanShen_Data\Plugins\xxx.dll），请在本文件夹下建立对应子目录放入。

启动游戏时，启动器会：
1. 自动计算官服原文件 SHA-256 并安全备份到 backups\official\；
2. 将本目录（以及设置中自定义的单文件映射）替换到客户端；
3. 监听游戏退出后，自动无损还原官服原文件并校验完整性。

（本说明文件会被启动器自动忽略，不会复制到游戏目录。）
"@
[System.IO.File]::WriteAllText((Join-Path $distPatchesDir '使用说明.txt'), $patchReadme, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "BUILD SUCCESS: $outExe"
Get-Item -LiteralPath $outExe | Select-Object Name, Length, LastWriteTime
