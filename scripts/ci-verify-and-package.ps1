param(
    [switch]$SkipBuild,
    [string]$OutDir = '',
    [string]$Version = 'dev'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $root 'release\ci'
} elseif (-not [System.IO.Path]::IsPathRooted($OutDir)) {
    $OutDir = Join-Path $root $OutDir
}

# 1. Compile AstaLauncher.exe unless skipped
if (-not $SkipBuild) {
    Write-Host '[CI 1/4] Compiling AstaLauncher.exe...'
    & (Join-Path $root 'build.ps1')
}

$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'
$exePath = Join-Path $distDir 'AstaLauncher.exe'
$bgVideoPath = Join-Path $assetsDir 'background.mp4'
$patchReadmePath = Join-Path $distDir 'patches\使用说明.txt'
$licensePath = Join-Path $root 'LICENSE'
$readmeEnPath = Join-Path $root 'README.md'
$readmeZhPath = Join-Path $root 'README_zh-CN.md'

# 2. Verify compiled PE32+ x64 binary, embedded resources, and bundled assets
Write-Host '[CI 2/4] Verifying compiled binary and embedded resources...'
if (-not (Test-Path -LiteralPath $exePath)) {
    throw "Missing compiled executable: $exePath"
}
$exeInfo = Get-Item -LiteralPath $exePath
if ($exeInfo.Length -lt 512KB) {
    throw "AstaLauncher.exe is unexpectedly small ($($exeInfo.Length) bytes); embedded resources may be missing."
}

$exeBytes = [System.IO.File]::ReadAllBytes($exePath)
if ($exeBytes[0] -ne 0x4D -or $exeBytes[1] -ne 0x5A) {
    throw 'AstaLauncher.exe does not have a valid MZ header.'
}
$peOffset = [System.BitConverter]::ToInt32($exeBytes, 0x3C)
if ($peOffset -lt 0 -or ($peOffset + 6) -ge $exeBytes.Length) {
    throw "Invalid PE header offset: $peOffset"
}
$peSig = [System.Text.Encoding]::ASCII.GetString($exeBytes, $peOffset, 4)
if ($peSig -ne "PE`0`0") {
    throw "Invalid PE signature: $peSig"
}
$machine = [System.BitConverter]::ToUInt16($exeBytes, $peOffset + 4)
if ($machine -ne 0x8664) {
    throw ("Expected x64 (0x8664) PE binary, got 0x{0:X4}" -f $machine)
}

$asm = [System.Reflection.Assembly]::ReflectionOnlyLoad($exeBytes)
$resourceNames = $asm.GetManifestResourceNames()
$requiredResources = @(
    'AstaLauncher.Embedded.Astrolabe.dll',
    'AstaLauncher.Embedded.Astrolabe_OS.dll',
    'AstaLauncher.Embedded.libzstd.dll'
)

$embeddedReport = @()
$sha256Alg = [System.Security.Cryptography.SHA256]::Create()
try {
    foreach ($resName in $requiredResources) {
        if ($resourceNames -notcontains $resName) {
            throw "Missing required embedded resource in AstaLauncher.exe: $resName"
        }
        $stream = $asm.GetManifestResourceStream($resName)
        if ($null -eq $stream) {
            throw "Unable to read embedded resource stream: $resName"
        }
        try {
            $ms = New-Object System.IO.MemoryStream
            try {
                $stream.CopyTo($ms)
                $resLen = $ms.Length
                if ($resLen -le 0) {
                    throw "Embedded resource is empty: $resName"
                }
                $hashBytes = $sha256Alg.ComputeHash($ms.ToArray())
                $hashHex = ([System.BitConverter]::ToString($hashBytes) -replace '-', '').ToLowerInvariant()
                $embeddedReport += [PSCustomObject]@{
                    Name   = $resName
                    Bytes  = $resLen
                    Sha256 = $hashHex
                }
                Write-Host ("  OK resource {0} ({1:N0} bytes, sha256={2})" -f $resName, $resLen, $hashHex.Substring(0, 12))
            } finally {
                $ms.Dispose()
            }
        } finally {
            $stream.Dispose()
        }
    }
} finally {
    $sha256Alg.Dispose()
}

foreach ($requiredFile in @($bgVideoPath, $patchReadmePath, $licensePath, $readmeEnPath, $readmeZhPath)) {
    if (-not (Test-Path -LiteralPath $requiredFile)) {
        throw "Missing required release file: $requiredFile"
    }
    if ((Get-Item -LiteralPath $requiredFile).Length -le 0) {
        throw "Required release file is empty: $requiredFile"
    }
}

# 3. Package portable AstaLauncher-win-x64.zip with optimal/store compression
Write-Host "[CI 3/4] Packaging AstaLauncher-win-x64.zip into $OutDir..."
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$zipPath = Join-Path $OutDir 'AstaLauncher-win-x64.zip'
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

$entriesToPack = @(
    @{ Source = $exePath;         Entry = 'AstaLauncher/AstaLauncher.exe';        Level = [System.IO.Compression.CompressionLevel]::Optimal },
    @{ Source = $bgVideoPath;     Entry = 'AstaLauncher/assets/background.mp4';   Level = [System.IO.Compression.CompressionLevel]::NoCompression },
    @{ Source = $patchReadmePath; Entry = 'AstaLauncher/patches/使用说明.txt';    Level = [System.IO.Compression.CompressionLevel]::Optimal },
    @{ Source = $licensePath;     Entry = 'AstaLauncher/LICENSE';                 Level = [System.IO.Compression.CompressionLevel]::Optimal },
    @{ Source = $readmeEnPath;    Entry = 'AstaLauncher/README.md';               Level = [System.IO.Compression.CompressionLevel]::Optimal },
    @{ Source = $readmeZhPath;    Entry = 'AstaLauncher/README_zh-CN.md';         Level = [System.IO.Compression.CompressionLevel]::Optimal }
)

$fs = [System.IO.File]::Open($zipPath, [System.IO.FileMode]::Create)
try {
    $zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create, $false)
    try {
        foreach ($item in $entriesToPack) {
            $entry = $zip.CreateEntry($item.Entry, $item.Level)
            $entry.LastWriteTime = (Get-Item -LiteralPath $item.Source).LastWriteTime
            $inStream = [System.IO.File]::Open($item.Source, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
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
    } finally {
        $zip.Dispose()
    }
} finally {
    $fs.Dispose()
}

# Re-open and verify archive integrity
$verifyZip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $actualNames = @($verifyZip.Entries | ForEach-Object { $_.FullName })
    foreach ($item in $entriesToPack) {
        if ($actualNames -notcontains $item.Entry) {
            throw "Archive verification failed; missing entry: $($item.Entry)"
        }
        $e = $verifyZip.GetEntry($item.Entry)
        if ($e.Length -le 0) {
            throw "Archive verification failed; empty entry: $($item.Entry)"
        }
    }
    Write-Host "  OK archive verified ($($verifyZip.Entries.Count) entries)"
} finally {
    $verifyZip.Dispose()
}

# 4. Generate SHA256SUMS.txt and GitHub Actions outputs / summary
Write-Host '[CI 4/4] Computing SHA-256 checksums...'
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$exeHash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$zipSizeMb = '{0:N2}' -f ((Get-Item -LiteralPath $zipPath).Length / 1MB)
$exeSizeMb = '{0:N2}' -f ($exeInfo.Length / 1MB)

$sumsPath = Join-Path $OutDir 'SHA256SUMS.txt'
$sumsContent = @(
    "$zipHash  AstaLauncher-win-x64.zip",
    "$exeHash  AstaLauncher.exe"
) -join "`n"
[System.IO.File]::WriteAllText($sumsPath, "$sumsContent`n", (New-Object System.Text.UTF8Encoding($false)))

Write-Host "CI_PACKAGE_OK version=$Version zip=${zipSizeMb}MB exe=${exeSizeMb}MB"
Write-Host "  AstaLauncher-win-x64.zip SHA256: $zipHash"
Write-Host "  AstaLauncher.exe         SHA256: $exeHash"

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_OUTPUT)) {
    $outLines = @(
        "zip_sha256=$zipHash",
        "exe_sha256=$exeHash",
        "zip_size_mb=$zipSizeMb",
        "exe_size_mb=$exeSizeMb"
    ) -join "`n"
    [System.IO.File]::AppendAllText($env:GITHUB_OUTPUT, "$outLines`n", $utf8NoBom)
}

if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_STEP_SUMMARY)) {
    $bt = [char]96
    $summaryLines = @(
        "## AstaLauncher Build Summary ($Version)",
        '',
        '| Artifact | Size | SHA-256 |',
        '| --- | ---: | --- |',
        "| ${bt}AstaLauncher-win-x64.zip${bt} | ${zipSizeMb} MB | ${bt}${zipHash}${bt} |",
        "| ${bt}AstaLauncher.exe${bt} | ${exeSizeMb} MB | ${bt}${exeHash}${bt} |",
        '',
        '### Verified Embedded Resources',
        '',
        '| Resource | Bytes | SHA-256 |',
        '| --- | ---: | --- |'
    )
    foreach ($r in $embeddedReport) {
        $summaryLines += "| ${bt}$($r.Name)${bt} | $($r.Bytes) | ${bt}$($r.Sha256)${bt} |"
    }
    [System.IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, (($summaryLines -join "`n") + "`n"), $utf8NoBom)
}
