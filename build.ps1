[CmdletBinding()]
param(
    [ValidateSet("Dev", "Online", "Offline", "All")]
    [string]$Mode = "Dev",
    [switch]$ForceDownload,
    [string]$MirrorPrefix = "",
    [switch]$SkipReleaseNotesCheck
)

$ErrorActionPreference = "Stop"
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 -bor [Net.SecurityProtocolType]12288
} catch {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
}

$RootDir  = $PSScriptRoot
$CacheDir = Join-Path $RootDir "cache"
$BuildDir = Join-Path $RootDir "build"
$DistDir  = Join-Path $RootDir "dist"

$initDirs = @($CacheDir, $BuildDir)
if ($Mode -ne "Dev") { $initDirs += $DistDir }
foreach ($d in $initDirs) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
}

$VersionFile = Join-Path $RootDir "VERSION"
if (-not (Test-Path $VersionFile)) { throw "Missing VERSION file at $VersionFile" }
$SuiteVersion = (Get-Content -Path $VersionFile -Raw -Encoding UTF8).Trim()
if ($SuiteVersion -notmatch '^(\d+)\.(\d+)\.(\d+)(?:[-+].*)?$') {
    throw "Invalid VERSION format '$SuiteVersion' (expected SemVer X.Y.Z)"
}
$VerMajor = [int]$Matches[1]
$VerMinor = [int]$Matches[2]
$VerPatch = [int]$Matches[3]
$FileVer4 = "$VerMajor.$VerMinor.$VerPatch.0"

$CscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $CscPath)) {
    throw "Missing .NET Framework 4.x compiler at $CscPath"
}

$LicensePath = Join-Path $RootDir "LICENSE"
$NoticesPath = Join-Path $RootDir "THIRD_PARTY_NOTICES.md"
if (-not (Test-Path $LicensePath)) { throw "Missing LICENSE at $LicensePath" }
if (-not (Test-Path $NoticesPath)) { throw "Missing THIRD_PARTY_NOTICES.md at $NoticesPath" }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Write-Step([string]$msg) {
    Write-Host "==> $msg" -ForegroundColor Cyan
}

function Parse-Sha256Digest([string]$raw) {
    if ([string]::IsNullOrWhiteSpace($raw)) { return "" }
    $s = $raw.Trim()
    if ($s.StartsWith("sha256:", [System.StringComparison]::OrdinalIgnoreCase)) {
        $s = $s.Substring(7).Trim()
    }
    if ($s -match '^[0-9a-fA-F]{64}$') { return $s.ToLowerInvariant() }
    return ""
}

function Invoke-GitHubJson([string]$url) {
    $headers = @{
        "User-Agent" = "SongYun-Builder/$SuiteVersion"
        "Accept"     = "application/vnd.github+json"
    }
    if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_TOKEN)) {
        $headers["Authorization"] = "Bearer $env:GITHUB_TOKEN"
    }
    return Invoke-RestMethod -Uri $url -Headers $headers -TimeoutSec 20
}

function Test-DownloadedFileMagic([string]$filePath, [string]$kind) {
    if (-not (Test-Path $filePath)) { return $false }
    $len = (Get-Item $filePath).Length
    if ($kind -eq "exe") {
        if ($len -lt 65536) { return $false }
        $fs = [System.IO.File]::OpenRead($filePath)
        try { return ($fs.ReadByte() -eq 0x4D -and $fs.ReadByte() -eq 0x5A) } finally { $fs.Dispose() }
    }
    if ($kind -eq "zip") {
        if ($len -lt 65536) { return $false }
        $fs = [System.IO.File]::OpenRead($filePath)
        try { return ($fs.ReadByte() -eq 0x50 -and $fs.ReadByte() -eq 0x4B) } finally { $fs.Dispose() }
    }
    if ($kind -eq "gram") {
        return ($len -gt 10MB)
    }
    return ($len -gt 1024)
}

function Download-WithFallback([string]$url, [string]$destPath, [long]$expectedSize, [string]$kind = "", [string]$expectedSha256 = "") {
    $candidates = New-Object System.Collections.Generic.List[string]
    if (-not [string]::IsNullOrWhiteSpace($MirrorPrefix)) {
        $p = $MirrorPrefix.Trim()
        if ($p -notmatch '^https?://') { $p = "https://$p" }
        $p = $p.TrimEnd('/') + "/"
        $candidates.Add($p + $url)
    }
    $candidates.Add($url)
    $candidates.Add("https://ghfast.top/" + $url)
    $candidates.Add("https://gh-proxy.com/" + $url)

    $cleanSha = Parse-Sha256Digest $expectedSha256
    $tmp = "$destPath.downloading"
    foreach ($u in $candidates) {
        Write-Host "    Downloading: $u"
        if (Test-Path $tmp) { Remove-Item $tmp -Force }
        & curl.exe -L --fail --retry 2 --connect-timeout 15 -o $tmp $u
        if ($LASTEXITCODE -eq 0 -and (Test-Path $tmp)) {
            $len = (Get-Item $tmp).Length
            $ok = ($len -gt 1024) -and ($expectedSize -le 0 -or $len -eq $expectedSize) -and (Test-DownloadedFileMagic $tmp $kind)
            if ($ok -and -not [string]::IsNullOrEmpty($cleanSha)) {
                $actualSha = (Get-FileHash -Path $tmp -Algorithm SHA256).Hash.ToLowerInvariant()
                if ($actualSha -ne $cleanSha) {
                    Write-Warning "SHA256 mismatch from $u (expected $cleanSha, got $actualSha)"
                    $ok = $false
                }
            }
            if ($ok) {
                if (Test-Path $destPath) { Remove-Item $destPath -Force }
                Move-Item $tmp $destPath
                return
            }
            Write-Warning "Downloaded file validation failed (actual=$len, expected=$expectedSize, kind=$kind)"
        }
        if (Test-Path $tmp) { Remove-Item $tmp -Force }
    }
    throw "Failed to download $url from all candidate endpoints."
}

function Write-RimePakExe([string]$stubExePath, [string]$payloadZipPath, [string]$outExePath) {
    if (Test-Path $outExePath) { Remove-Item $outExePath -Force }
    $stubLen = (Get-Item $stubExePath).Length
    $payLen  = (Get-Item $payloadZipPath).Length

    $outStream = [System.IO.File]::Create($outExePath)
    try {
        $sIn = [System.IO.File]::OpenRead($stubExePath)
        try { $sIn.CopyTo($outStream) } finally { $sIn.Dispose() }

        $pIn = [System.IO.File]::OpenRead($payloadZipPath)
        try { $pIn.CopyTo($outStream) } finally { $pIn.Dispose() }

        $magic    = [System.Text.Encoding]::ASCII.GetBytes("RIMEPAK1")
        $offBytes = [System.BitConverter]::GetBytes([int64]$stubLen)
        $lenBytes = [System.BitConverter]::GetBytes([int64]$payLen)
        $outStream.Write($magic, 0, $magic.Length)
        $outStream.Write($offBytes, 0, $offBytes.Length)
        $outStream.Write($lenBytes, 0, $lenBytes.Length)
    }
    finally {
        $outStream.Dispose()
    }
}

$isRelease   = ($Mode -ne "Dev")
$needOffline = ($Mode -eq "All" -or $Mode -eq "Offline")
$needOnline  = ($Mode -eq "All" -or $Mode -eq "Online")
$utf8NoBom   = New-Object System.Text.UTF8Encoding($false)

if ($isRelease -and -not $SkipReleaseNotesCheck) {
    $checkVersionScript = Join-Path $RootDir "scripts\check-release-version.ps1"
    if (-not (Test-Path $checkVersionScript)) {
        throw "Missing release version policy validator at $checkVersionScript"
    }
    Write-Step "0a/6 Validating SemVer release policy for v$SuiteVersion..."
    & $checkVersionScript -Version $SuiteVersion -Quiet

    $extractNotesScript = Join-Path $RootDir "scripts\extract-release-notes.ps1"
    if (-not (Test-Path $extractNotesScript)) {
        throw "Missing release-notes validator at $extractNotesScript"
    }
    Write-Step "0b/6 Validating formal release notes in CHANGELOG.md for v$SuiteVersion..."
    & $extractNotesScript -Version $SuiteVersion -Quiet
}

$meta = $null
$weaselCached = ""
$iceCached = ""
$gramCached = ""

if ($needOffline) {
    Write-Step "1/6 Fetching upstream release metadata (Weasel, rime-ice, Wanxiang LTS)..."
    $metaCachePath = Join-Path $CacheDir "upstream-meta.json"
    try {
        $weaselRel = Invoke-GitHubJson "https://api.github.com/repos/rime/weasel/releases/latest"
        $weaselAsset = $weaselRel.assets | Where-Object { $_.name -like "weasel-*-installer.exe" } | Select-Object -First 1
        if (-not $weaselAsset) { throw "Could not find weasel-*-installer.exe in latest release" }

        $iceCommit = Invoke-GitHubJson "https://api.github.com/repos/iDvel/rime-ice/commits/main"
        $iceSha = $iceCommit.sha.Substring(0, 10)
        $iceDate = $iceCommit.commit.committer.date

        $lmdgRel = Invoke-GitHubJson "https://api.github.com/repos/amzxyz/rime-wanxiang-data/releases/tags/LTS"
        $gramAsset = $lmdgRel.assets | Where-Object { $_.name -eq "wanxiang-lts-zh-hans.gram" } | Select-Object -First 1
        if (-not $gramAsset) { throw "Could not find wanxiang-lts-zh-hans.gram in LTS release" }

        $meta = [ordered]@{
            PackageVersion  = $SuiteVersion
            InstallerMode   = "offline"
            BuiltAtUtc      = [DateTime]::UtcNow.ToString("o")
            WeaselVersion   = $weaselRel.tag_name
            WeaselAssetName = $weaselAsset.name
            WeaselUrl       = $weaselAsset.browser_download_url
            WeaselSize      = [long]$weaselAsset.size
            WeaselSha256    = (Parse-Sha256Digest $weaselAsset.digest)
            RimeIceSha      = $iceSha
            RimeIceDate     = $iceDate
            RimeIceUrl      = "https://github.com/iDvel/rime-ice/archive/refs/heads/main.zip"
            GramFileName    = $gramAsset.name
            GramUpdatedAt   = $gramAsset.updated_at
            GramSize        = [long]$gramAsset.size
            GramUrl         = $gramAsset.browser_download_url
            GramSha256      = (Parse-Sha256Digest $gramAsset.digest)
        }
        $meta | ConvertTo-Json -Depth 4 | Set-Content -Path $metaCachePath -Encoding UTF8
    }
    catch {
        if (Test-Path $metaCachePath) {
            Write-Warning "GitHub API unreachable ($($_.Exception.Message)); falling back to cached metadata."
            $metaObj = Get-Content -Path $metaCachePath -Raw -Encoding UTF8 | ConvertFrom-Json
            $meta = [ordered]@{
                PackageVersion  = $SuiteVersion
                InstallerMode   = "offline"
                BuiltAtUtc      = [DateTime]::UtcNow.ToString("o")
                WeaselVersion   = $metaObj.WeaselVersion
                WeaselAssetName = $metaObj.WeaselAssetName
                WeaselUrl       = $metaObj.WeaselUrl
                WeaselSize      = [long]$metaObj.WeaselSize
                WeaselSha256    = (Parse-Sha256Digest ([string]$metaObj.WeaselSha256))
                RimeIceSha      = $metaObj.RimeIceSha
                RimeIceDate     = $metaObj.RimeIceDate
                RimeIceUrl      = $metaObj.RimeIceUrl
                GramFileName    = $metaObj.GramFileName
                GramUpdatedAt   = $metaObj.GramUpdatedAt
                GramSize        = [long]$metaObj.GramSize
                GramUrl         = $metaObj.GramUrl
                GramSha256      = (Parse-Sha256Digest ([string]$metaObj.GramSha256))
            }
        } else {
            throw
        }
    }

    Write-Host "    Weasel   : $($meta.WeaselVersion) ($($meta.WeaselAssetName), $([math]::Round($meta.WeaselSize / 1MB, 2)) MB)"
    Write-Host "    rime-ice : $($meta.RimeIceSha) ($($meta.RimeIceDate))"
    Write-Host "    Wanxiang : $($meta.GramFileName) ($($meta.GramUpdatedAt), $([math]::Round($meta.GramSize / 1MB, 2)) MB)"

    Write-Step "2/6 Ensuring cached offline payload assets..."
    $weaselCached = Join-Path $CacheDir $meta.WeaselAssetName
    if ($ForceDownload -or -not (Test-Path $weaselCached) -or ((Get-Item $weaselCached).Length -ne $meta.WeaselSize) -or -not (Test-DownloadedFileMagic $weaselCached "exe")) {
        Download-WithFallback $meta.WeaselUrl $weaselCached $meta.WeaselSize "exe" $meta.WeaselSha256
    } else {
        Write-Host "    Reusing cached $($meta.WeaselAssetName)"
    }

    $iceCached = Join-Path $CacheDir ("rime-ice-" + $meta.RimeIceSha + ".zip")
    if ($ForceDownload -or -not (Test-Path $iceCached) -or ((Get-Item $iceCached).Length -lt 1MB) -or -not (Test-DownloadedFileMagic $iceCached "zip")) {
        Download-WithFallback $meta.RimeIceUrl $iceCached 0 "zip" ""
    } else {
        Write-Host "    Reusing cached rime-ice-$($meta.RimeIceSha).zip"
    }

    $gramCached = Join-Path $CacheDir $meta.GramFileName
    if ($ForceDownload -or -not (Test-Path $gramCached) -or ((Get-Item $gramCached).Length -ne $meta.GramSize) -or -not (Test-DownloadedFileMagic $gramCached "gram")) {
        Download-WithFallback $meta.GramUrl $gramCached $meta.GramSize "gram" $meta.GramSha256
    } else {
        Write-Host "    Reusing cached $($meta.GramFileName)"
    }
} elseif ($Mode -eq "Dev") {
    Write-Step "1-2/6 Mode=Dev -> Skipping upstream downloads & dist packaging; compiling build\*.exe only."
} else {
    Write-Step "1-2/6 Mode=$Mode -> Skipping 400 MB upstream download; building lean online installer."
}

Write-Step "2b/6 Validating pet manifest, syncing generated tables, and packing sprite atlases..."
$global:LASTEXITCODE = 0
& (Join-Path $RootDir "scripts\sync-pet-manifest.ps1")
if ($null -ne $LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "sync-pet-manifest.ps1 failed (exit=$LASTEXITCODE)" }

Write-Step "3/6 Compiling RimeManager.exe and SetupStub.exe (SongYun v$SuiteVersion, C# 5.0 / .NET 4.x)..."
$sharedCsList = @(Get-ChildItem (Join-Path $RootDir "src\Shared") -Recurse -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName })
$stubSharedCsList = @($sharedCsList | Where-Object { -not $_.EndsWith("\CompanionFallback.cs") -and -not $_.EndsWith("\CustomPhraseControls.cs") })
$mgrCsList    = @(Get-ChildItem (Join-Path $RootDir "src\RimeManager") -Recurse -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName })
$stubCsList   = @(Get-ChildItem (Join-Path $RootDir "src\SetupStub") -Recurse -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName })
if ($sharedCsList.Count -eq 0) { throw "No shared C# source files under src\Shared" }
if ($mgrCsList.Count -eq 0)    { throw "No RimeManager C# source files under src\RimeManager" }
if ($stubCsList.Count -eq 0)   { throw "No SetupStub C# source files under src\SetupStub" }

$mgrAsmInfo  = Join-Path $BuildDir "AssemblyInfo.Manager.cs"
$stubAsmInfo = Join-Path $BuildDir "AssemblyInfo.Setup.cs"

$mgrAsmCode = @"
using System.Reflection;
[assembly: AssemblyTitle("松韵配置中心 (SongYun Manager)")]
[assembly: AssemblyDescription("松韵输入套件配置中心")]
[assembly: AssemblyProduct("松韵输入套件 (SongYun)")]
[assembly: AssemblyCompany("smileyxy")]
[assembly: AssemblyCopyright("Copyright (c) 2026 smileyxy (GPL-3.0)")]
[assembly: AssemblyVersion("$FileVer4")]
[assembly: AssemblyFileVersion("$FileVer4")]
[assembly: AssemblyInformationalVersion("$SuiteVersion")]
"@
$stubAsmCode = @"
using System.Reflection;
[assembly: AssemblyTitle("松韵输入套件安装向导 (SongYun Setup)")]
[assembly: AssemblyDescription("松韵输入套件一键安装程序")]
[assembly: AssemblyProduct("松韵输入套件 (SongYun)")]
[assembly: AssemblyCompany("smileyxy")]
[assembly: AssemblyCopyright("Copyright (c) 2026 smileyxy (GPL-3.0)")]
[assembly: AssemblyVersion("$FileVer4")]
[assembly: AssemblyFileVersion("$FileVer4")]
[assembly: AssemblyInformationalVersion("$SuiteVersion")]
"@
[System.IO.File]::WriteAllText($mgrAsmInfo,  $mgrAsmCode,  $utf8NoBom)
[System.IO.File]::WriteAllText($stubAsmInfo, $stubAsmCode, $utf8NoBom)

$mgrManifest  = Join-Path $RootDir "src\RimeManager\app.manifest"
$mgrIcon      = Join-Path $RootDir "src\Assets\RimeManager.ico"
$brandPng     = Join-Path $RootDir "src\Assets\RimeBrandMark.png"
$petAtlasDir  = Join-Path $BuildDir "pet_atlas"
$petStrip3A   = Join-Path $petAtlasDir "PetStrip3A.png"
$petStrip3B   = Join-Path $petAtlasDir "PetStrip3B.png"
$petFest3A    = Join-Path $petAtlasDir "PetFest3A.png"
$petFest3B    = Join-Path $petAtlasDir "PetFest3B.png"
$mgrOut       = Join-Path $BuildDir "RimeManager.exe"

$stubManifest = Join-Path $RootDir "src\SetupStub\app.manifest"
$stubIcon     = Join-Path $RootDir "src\Assets\RimeSetup.ico"
$stubOut      = Join-Path $BuildDir "SetupStub.exe"

foreach ($assetFile in @($mgrIcon, $stubIcon, $brandPng, $petStrip3A, $petStrip3B, $petFest3A, $petFest3B)) {
    if (-not (Test-Path $assetFile)) { throw "Missing required asset: $assetFile" }
}

$refs = @(
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.IO.Compression.dll",
    "/r:System.IO.Compression.FileSystem.dll",
    "/r:System.Web.Extensions.dll",
    "/r:System.Security.dll",
    "/r:System.Xml.dll",
    "/r:Microsoft.CSharp.dll"
)

& $CscPath /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output "/win32icon:$mgrIcon" "/win32manifest:$mgrManifest" "/resource:$brandPng,RimeBrandMark.png" "/resource:$petStrip3A,PetStrip3A.png" "/resource:$petStrip3B,PetStrip3B.png" "/resource:$petFest3A,PetFest3A.png" "/resource:$petFest3B,PetFest3B.png" "/out:$mgrOut" @refs @sharedCsList @mgrCsList $mgrAsmInfo
$mgrCscExit = $LASTEXITCODE
Remove-Item $mgrAsmInfo -Force -ErrorAction SilentlyContinue
if ($mgrCscExit -ne 0) { throw "csc.exe failed building RimeManager.exe" }

& $CscPath /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output "/win32icon:$stubIcon" "/win32manifest:$stubManifest" "/resource:$brandPng,RimeBrandMark.png" "/resource:$petStrip3A,PetStrip3A.png" "/resource:$petStrip3B,PetStrip3B.png" "/out:$stubOut" @refs @stubSharedCsList @stubCsList $stubAsmInfo
$stubCscExit = $LASTEXITCODE
Remove-Item $stubAsmInfo -Force -ErrorAction SilentlyContinue
if ($stubCscExit -ne 0) { throw "csc.exe failed building SetupStub.exe" }

Write-Step "3b/6 Compiling native C++ RimeCompanion.exe..."
$vcvarsCandidates = @(
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat",
    "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat",
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars64.bat",
    "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars64.bat"
)
$vcvarsBat = $vcvarsCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $vcvarsBat) {
    $vswhere = "C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $vsPath = (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1)
        if (-not [string]::IsNullOrWhiteSpace($vsPath)) {
            $candidate = Join-Path $vsPath.Trim() "VC\Auxiliary\Build\vcvars64.bat"
            if (Test-Path $candidate) { $vcvarsBat = $candidate }
        }
    }
}
if (-not $vcvarsBat) { throw "Missing VS 2022 vcvars64.bat toolchain for native RimeCompanion.exe" }

$compObjDir = Join-Path $BuildDir "obj"
if (-not (Test-Path $compObjDir)) { New-Item -ItemType Directory -Path $compObjDir -Force | Out-Null }
$compOut = Join-Path $BuildDir "RimeCompanion.exe"
$compRc  = Join-Path $RootDir "src\Companion\res\companion.rc"
$compRes = Join-Path $compObjDir "companion.res"
$compCppFiles = @(
    "src\Companion\src\state_store.cpp",
    "src\Companion\src\festival_calendar.cpp",
    "src\Companion\src\theme.cpp",
    "src\Companion\src\sprites.cpp",
    "src\Companion\src\menu_draw.cpp",
    "src\Companion\src\pet_rig.cpp",
    "src\Companion\src\pet_engine.cpp",
    "src\Companion\src\pet_window.cpp",
    "src\Companion\src\popover_window.cpp",
    "src\Companion\src\tray_host.cpp",
    "src\Companion\src\main.cpp"
) | ForEach-Object { '"' + (Join-Path $RootDir $_) + '"' }
$compLibs = "user32.lib gdi32.lib shell32.lib advapi32.lib ole32.lib windowscodecs.lib d2d1.lib dwrite.lib wtsapi32.lib shcore.lib delayimp.lib"
$compCmd = @"
@echo off
call "$vcvarsBat" >nul
rc /nologo /c 65001 /i "$petAtlasDir" /D SONGYUN_VER_MAJOR=$VerMajor /D SONGYUN_VER_MINOR=$VerMinor /D SONGYUN_VER_PATCH=$VerPatch /D SONGYUN_VER_STR="\"$SuiteVersion\"" /fo "$compRes" "$compRc"
if errorlevel 1 exit /b 1
cl /nologo /std:c++17 /utf-8 /O2 /MT /W3 /EHsc /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /Fo:"$compObjDir\\" /Fe:"$compOut" $($compCppFiles -join ' ') "$compRes" /link /SUBSYSTEM:WINDOWS /MANIFEST:NO /DELAYLOAD:d2d1.dll /DELAYLOAD:DWrite.dll /DELAYLOAD:WTSAPI32.dll $compLibs
"@
$compBuildBat = Join-Path $compObjDir "build_companion.cmd"
[System.IO.File]::WriteAllText($compBuildBat, $compCmd, [System.Text.Encoding]::Default)
& cmd.exe /c $compBuildBat
$compExit = $LASTEXITCODE
if (Test-Path $compObjDir) { Remove-Item -Path $compObjDir -Recurse -Force -ErrorAction SilentlyContinue }
if ($compExit -ne 0 -or -not (Test-Path $compOut)) { throw "MSVC failed building native RimeCompanion.exe" }

if (-not $isRelease) {
    Write-Host ""
    Write-Host "Dev build succeeded (SongYun v$SuiteVersion, Mode=Dev)!" -ForegroundColor Green
    foreach ($artName in @("RimeManager.exe", "RimeCompanion.exe", "SetupStub.exe")) {
        $art = Get-Item (Join-Path $BuildDir $artName)
        $mb = [math]::Round($art.Length / 1MB, 2)
        Write-Host ("  build\{0,-34} {1,8} MB" -f $art.Name, $mb)
    }
    Write-Host "  Release packages (dist\) are skipped in Dev mode; pass -Mode Online/Offline/All for formal releases." -ForegroundColor DarkGray
} else {
    # Clean stale legacy files in dist\ if switching from pre-SongYun builds
    foreach ($oldPattern in @("RimeWeasel-*", "SHA256.txt")) {
        Get-ChildItem -Path $DistDir -Filter $oldPattern -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    }

    $onlineExe  = Join-Path $DistDir "SongYun-Setup-Online-v$SuiteVersion.exe"
    $offlineExe = Join-Path $DistDir "SongYun-Setup-Offline-v$SuiteVersion.exe"
    $pkgZip     = Join-Path $DistDir "SongYun-Package-v$SuiteVersion.zip"

if ($needOnline) {
    Write-Step "4a/6 Assembling online installer dist\SongYun-Setup-Online-v$SuiteVersion.exe..."
    $onlineMeta = [ordered]@{
        PackageVersion  = $SuiteVersion
        InstallerMode   = "online"
        BuiltAtUtc      = [DateTime]::UtcNow.ToString("o")
        WeaselVersion   = if ($meta) { $meta.WeaselVersion } else { "latest" }
        RimeIceSha      = if ($meta) { $meta.RimeIceSha } else { "main" }
        RimeIceDate     = if ($meta) { $meta.RimeIceDate } else { "" }
        GramUpdatedAt   = if ($meta) { $meta.GramUpdatedAt } else { "LTS" }
        GramSize        = if ($meta) { [long]$meta.GramSize } else { 0L }
    }
    $onlineManifestPath = Join-Path $BuildDir "manifest-online.json"
    [System.IO.File]::WriteAllText($onlineManifestPath, ($onlineMeta | ConvertTo-Json -Depth 4), $utf8NoBom)

    $onlinePayZip = Join-Path $BuildDir "payload-online.zip"
    if (Test-Path $onlinePayZip) { Remove-Item $onlinePayZip -Force }
    $zfs = [System.IO.File]::Create($onlinePayZip)
    try {
        $z = New-Object System.IO.Compression.ZipArchive($zfs, [System.IO.Compression.ZipArchiveMode]::Create, $false)
        try {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $onlineManifestPath, "manifest.json", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $mgrOut, "RimeManager.exe", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $compOut, "RimeCompanion.exe", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $LicensePath, "LICENSE", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $NoticesPath, "THIRD_PARTY_NOTICES.md", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
        finally { $z.Dispose() }
    }
    finally { $zfs.Dispose() }

    Write-RimePakExe $stubOut $onlinePayZip $onlineExe
    Remove-Item $onlinePayZip, $onlineManifestPath -Force -ErrorAction SilentlyContinue
}

if ($needOffline) {
    Write-Step "4b/6 Pruning rime-ice to clean Windows full-pinyin runtime..."
    function Test-RequiredRimeIcePath([string]$rel) {
        if ([string]::IsNullOrWhiteSpace($rel)) { return $false }
        $norm = $rel.Replace('\', '/').TrimStart('/')
        $parts = $norm.Split('/')
        $requiredRoot = @(
            "default.yaml", "weasel.yaml",
            "rime_ice.schema.yaml", "rime_ice.dict.yaml",
            "melt_eng.schema.yaml", "melt_eng.dict.yaml",
            "radical_pinyin.schema.yaml", "radical_pinyin.dict.yaml",
            "symbols_v.yaml", "symbols_caps_v.yaml"
        )
        if ($parts.Length -eq 1) {
            return ($requiredRoot -contains $parts[0].ToLowerInvariant())
        }
        $dir0 = $parts[0].ToLowerInvariant()
        if ($dir0 -eq "cn_dicts") {
            return $norm.ToLowerInvariant().EndsWith(".dict.yaml")
        }
        if ($dir0 -eq "en_dicts") {
            $lower = $norm.ToLowerInvariant()
            return ($lower -eq "en_dicts/en.dict.yaml" -or $lower -eq "en_dicts/en_ext.dict.yaml" -or $lower -eq "en_dicts/cn_en.txt")
        }
        if ($dir0 -eq "opencc") { return $true }
        if ($dir0 -eq "lua") {
            $lower = $norm.ToLowerInvariant()
            if ($lower.StartsWith("lua/cold_word_drop/")) { return $false }
            if ($lower -eq "lua/t9_preedit.lua" -or $lower -eq "lua/debuger.lua") { return $false }
            return $true
        }
        return $false
    }

    $iceMinimalZip = Join-Path $BuildDir "rime-ice-minimal.zip"
    if (Test-Path $iceMinimalZip) { Remove-Item $iceMinimalZip -Force }

    $srcIceZip = [System.IO.Compression.ZipFile]::OpenRead($iceCached)
    $keptCount = 0
    $totalIceCount = 0
    try {
        $stripPrefix = ""
        foreach ($entry in $srcIceZip.Entries) {
            $fn = $entry.FullName.Replace('\', '/').TrimStart('/')
            if ($fn -match '^([^/]+/)rime_ice\.schema\.yaml$') {
                $stripPrefix = $Matches[1]
                break
            }
        }

        $minFs = [System.IO.File]::Create($iceMinimalZip)
        try {
            $minZip = New-Object System.IO.Compression.ZipArchive($minFs, [System.IO.Compression.ZipArchiveMode]::Create, $false)
            try {
                foreach ($entry in $srcIceZip.Entries) {
                    $full = $entry.FullName.Replace('\', '/')
                    if ($full.EndsWith('/')) { continue }
                    $totalIceCount++

                    $rel = $full
                    if (-not [string]::IsNullOrEmpty($stripPrefix) -and $rel.StartsWith($stripPrefix, [System.StringComparison]::Ordinal)) {
                        $rel = $rel.Substring($stripPrefix.Length)
                    }
                    $rel = $rel.TrimStart('/')
                    if (-not (Test-RequiredRimeIcePath $rel)) { continue }

                    $dstEntry = $minZip.CreateEntry($rel, [System.IO.Compression.CompressionLevel]::Optimal)
                    $inStream = $entry.Open()
                    try {
                        $outStreamEntry = $dstEntry.Open()
                        try { $inStream.CopyTo($outStreamEntry) } finally { $outStreamEntry.Dispose() }
                    }
                    finally { $inStream.Dispose() }
                    $keptCount++
                }
            }
            finally { $minZip.Dispose() }
        }
        finally { $minFs.Dispose() }
    }
    finally { $srcIceZip.Dispose() }

    $origIceMB = [math]::Round((Get-Item $iceCached).Length / 1MB, 2)
    $minIceMB  = [math]::Round((Get-Item $iceMinimalZip).Length / 1MB, 2)
    Write-Host "    Pruned rime-ice: kept $keptCount / $totalIceCount files ($origIceMB MB -> $minIceMB MB)"

    Write-Step "5/6 Assembling offline installer dist\SongYun-Setup-Offline-v$SuiteVersion.exe..."
    $manifestPath = Join-Path $BuildDir "manifest-offline.json"
    [System.IO.File]::WriteAllText($manifestPath, ($meta | ConvertTo-Json -Depth 4), $utf8NoBom)

    $payloadZip = Join-Path $BuildDir "payload-offline.zip"
    if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
    $zipFs = [System.IO.File]::Create($payloadZip)
    try {
        $zip = New-Object System.IO.Compression.ZipArchive($zipFs, [System.IO.Compression.ZipArchiveMode]::Create, $false)
        try {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $manifestPath, "manifest.json", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $mgrOut, "RimeManager.exe", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $compOut, "RimeCompanion.exe", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $LicensePath, "LICENSE", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $NoticesPath, "THIRD_PARTY_NOTICES.md", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $weaselCached, "weasel-installer.exe", [System.IO.Compression.CompressionLevel]::NoCompression) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $iceMinimalZip, "rime-ice.zip", [System.IO.Compression.CompressionLevel]::NoCompression) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $gramCached, "wanxiang-lts-zh-hans.gram", [System.IO.Compression.CompressionLevel]::NoCompression) | Out-Null
        }
        finally { $zip.Dispose() }
    }
    finally { $zipFs.Dispose() }

    Write-RimePakExe $stubOut $payloadZip $offlineExe
    Remove-Item $payloadZip, $iceMinimalZip, $manifestPath -Force -ErrorAction SilentlyContinue

    Write-Step "6/6 Creating clean archive dist\SongYun-Package-v$SuiteVersion.zip..."
    $offlineHash = (Get-FileHash -Path $offlineExe -Algorithm SHA256).Hash
    $innerHashFile = Join-Path $BuildDir "pkg-sha256.txt"
    [System.IO.File]::WriteAllText($innerHashFile, "$offlineHash  SongYun-Setup-Offline-v$SuiteVersion.exe`r`n", $utf8NoBom)

    $guidePath = Join-Path $BuildDir "使用说明.txt"
    $guideText = @"
松韵输入套件 (SongYun v$SuiteVersion · 雾凇拼音 + 万象语法模型)
=================================================================

1. 快速安装
   直接双击运行 SongYun-Setup-Offline-v$SuiteVersion.exe（或从 GitHub Releases 获取轻量在线安装包）：
   - 程序、词库模型与配置统一落盘至 D:\Program Files\Rime\（无 D 盘时自动切换为 C:\Program Files\Rime\）。
   - 已预置开箱即用的全拼方案：雾凇拼音 + 万象 LTS 语法模型 + 7 套主题皮肤（支持系统浅深色自动切换）。
   - 安装时可选择初始候选栏皮肤、桌面助手形态（托盘与热键（默认）/ 桌面小狼「白霜」「拾光」/ 暂不开启）与多端同步方式。

2. 配置与管理（开始菜单 -> 松韵输入套件 -> 松韵配置中心）
   - 性能方案：内置「流畅跟手」「极速响应」「精准整句」「极简省内存」4 套预设档位。
   - 外观样式：7 套预设皮肤，支持横竖排、候选数、字号、圆角、阴影、柔光悬停与 Emoji 开关。
   - 快捷工具：自定义短语 (`custom_phrase.txt`) 可视化管理 + 内置离线 Lua 小工具。
   - 桌面助手 (`RimeCompanion.exe`)：原生 Win32 C++17 / Direct2D 轻量化托盘与桌宠，`Ctrl+Alt+R` 快捷面板。
   - 多端词库同步：支持 iCloud Drive / 常见云盘目录 / WebDAV 网盘同步，以及便携脱敏备份与恢复。
   - 零残留卸载：支持从 Windows 设置 -> 应用、开始菜单或配置中心彻底卸载（绝不删除外部云盘同步目录）。

3. 内置离线基准版本
   - 小狼毫引擎 (Weasel)   : $($meta.WeaselVersion)
   - 雾凇拼音 (rime-ice)   : $($meta.RimeIceSha) ($($meta.RimeIceDate))
   - 万象语法模型 (LTS)    : $($meta.GramFileName) ($($meta.GramUpdatedAt))

4. 开源协议与源码构建
   - 本套件遵循 GNU GPL-3.0 开源（见 LICENSE），上游组件致谢与合规声明见 THIRD_PARTY_NOTICES.md。
   - 重新打包可执行：powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode All
"@
    [System.IO.File]::WriteAllText($guidePath, $guideText, (New-Object System.Text.UTF8Encoding($true)))

    if (Test-Path $pkgZip) { Remove-Item $pkgZip -Force }
    $pkgRootName = "SongYun-v$SuiteVersion"
    $pkgFs = [System.IO.File]::Create($pkgZip)
    try {
        $pkgArc = New-Object System.IO.Compression.ZipArchive($pkgFs, [System.IO.Compression.ZipArchiveMode]::Create, $false)
        try {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($pkgArc, $offlineExe, "$pkgRootName/SongYun-Setup-Offline-v$SuiteVersion.exe", [System.IO.Compression.CompressionLevel]::NoCompression) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($pkgArc, $innerHashFile, "$pkgRootName/SHA256.txt", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($pkgArc, $guidePath, "$pkgRootName/使用说明.txt", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null

            $extraPkgFiles = @(
                @{ src = $VersionFile; entry = "$pkgRootName/VERSION" },
                @{ src = $LicensePath; entry = "$pkgRootName/LICENSE" },
                @{ src = $NoticesPath; entry = "$pkgRootName/THIRD_PARTY_NOTICES.md" },
                @{ src = (Join-Path $RootDir "CHANGELOG.md"); entry = "$pkgRootName/CHANGELOG.md" },
                @{ src = (Join-Path $RootDir "README.md"); entry = "$pkgRootName/README.md" },
                @{ src = (Join-Path $RootDir "build.ps1"); entry = "$pkgRootName/build.ps1" }
            )
            $srcRoot = Join-Path $RootDir "src"
            foreach ($sf in (Get-ChildItem $srcRoot -Recurse -File | Sort-Object FullName)) {
                $relSrc = $sf.FullName.Substring($RootDir.Length + 1).Replace('\', '/')
                $extraPkgFiles += @{ src = $sf.FullName; entry = "$pkgRootName/$relSrc" }
            }
            $scriptsRoot = Join-Path $RootDir "scripts"
            if (Test-Path $scriptsRoot) {
                foreach ($scf in (Get-ChildItem $scriptsRoot -Filter "*.ps1" -File | Sort-Object FullName)) {
                    $relScf = $scf.FullName.Substring($RootDir.Length + 1).Replace('\', '/')
                    $extraPkgFiles += @{ src = $scf.FullName; entry = "$pkgRootName/$relScf" }
                }
            }
            foreach ($f in $extraPkgFiles) {
                if (-not (Test-Path $f.src)) { throw "Missing package source file: $($f.src)" }
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($pkgArc, $f.src, $f.entry, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
        finally { $pkgArc.Dispose() }
    }
    finally { $pkgFs.Dispose() }

    Remove-Item $innerHashFile, $guidePath -Force -ErrorAction SilentlyContinue
}

    # Generate unified dist\SHA256SUMS.txt across current release outputs
    $shaSumsPath = Join-Path $DistDir "SHA256SUMS.txt"
    $sumLines = New-Object System.Collections.Generic.List[string]
    foreach ($art in (Get-ChildItem -Path $DistDir -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | Sort-Object Name)) {
        $h = (Get-FileHash -Path $art.FullName -Algorithm SHA256).Hash
        $sumLines.Add("$h  $($art.Name)")
    }
    [System.IO.File]::WriteAllText($shaSumsPath, (($sumLines -join "`r`n") + "`r`n"), $utf8NoBom)

    Write-Host ""
    Write-Host "Build succeeded (SongYun v$SuiteVersion, Mode=$Mode)!" -ForegroundColor Green
    foreach ($art in (Get-ChildItem -Path $DistDir -File | Sort-Object Name)) {
        $mb = [math]::Round($art.Length / 1MB, 2)
        Write-Host ("  {0,-40} {1,8} MB" -f $art.Name, $mb)
    }
}
