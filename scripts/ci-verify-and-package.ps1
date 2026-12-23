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

# 1. Compile standalone AstaLauncher.exe unless skipped
if (-not $SkipBuild) {
    Write-Host '[CI 1/3] Compiling standalone AstaLauncher.exe...'
    & (Join-Path $root 'build.ps1')
}

$distDir = Join-Path $root 'dist'
$exePath = Join-Path $distDir 'AstaLauncher.exe'

# 2. Verify compiled PE32+ x64 binary and all 4 embedded resources
Write-Host '[CI 2/3] Verifying compiled PE32+ binary and embedded resources...'
if (-not (Test-Path -LiteralPath $exePath)) {
    throw "Missing compiled executable: $exePath"
}
$exeInfo = Get-Item -LiteralPath $exePath
if ($exeInfo.Length -lt 5MB) {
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
    'AstaLauncher.Embedded.libzstd.dll',
    'AstaLauncher.Embedded.background.mp4'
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

# 3. Stage standalone AstaLauncher.exe and SHA256SUMS.txt
Write-Host "[CI 3/3] Staging standalone AstaLauncher.exe into $OutDir..."
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$stagedExePath = Join-Path $OutDir 'AstaLauncher.exe'
Copy-Item -LiteralPath $exePath -Destination $stagedExePath -Force

$exeHash = (Get-FileHash -LiteralPath $stagedExePath -Algorithm SHA256).Hash.ToLowerInvariant()
$exeSizeMb = '{0:N2}' -f ((Get-Item -LiteralPath $stagedExePath).Length / 1MB)

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$sumsPath = Join-Path $OutDir 'SHA256SUMS.txt'
[System.IO.File]::WriteAllText($sumsPath, "$exeHash  AstaLauncher.exe`n", $utf8NoBom)

Write-Host "CI_EXE_OK version=$Version exe=${exeSizeMb}MB"
Write-Host "  AstaLauncher.exe SHA256: $exeHash"

if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_OUTPUT)) {
    $outLines = @(
        "exe_sha256=$exeHash",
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
