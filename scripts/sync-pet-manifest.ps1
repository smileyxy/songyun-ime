<#
.SYNOPSIS
    Validates src\Assets\Pet\pet_manifest.json, packs desktop companion sprite atlases into
    build\pet_atlas\, and generates C++ (pet_manifest_gen.h) and C# (PetManifest.g.cs) tables.
#>
[CmdletBinding()]
param(
    [switch]$UnpackLegacy,
    [switch]$Force,
    [switch]$CheckOnly
)

$ErrorActionPreference = "Stop"
$RootDir = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$PetRoot = Join-Path $RootDir "src\Assets\Pet"
$ManifestPath = Join-Path $PetRoot "pet_manifest.json"
$FramesRoot = Join-Path $PetRoot "frames"
$RigsRoot = Join-Path $PetRoot "rigs"
$AtlasOutDir = Join-Path $RootDir "build\pet_atlas"
$CppGenPath = Join-Path $RootDir "src\Companion\src\pet_manifest_gen.h"
$CsGenPath = Join-Path $RootDir "src\Shared\Core\PetManifest.g.cs"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class PetAtlasHelper
{
    private static readonly HashSet<string> ForbiddenChunks = new HashSet<string>(StringComparer.Ordinal)
    {
        "tEXt", "iTXt", "zTXt", "eXIf", "tIME"
    };

    public static void GetPngInfo(string path, out int width, out int height, out string badChunk)
    {
        width = 0;
        height = 0;
        badChunk = null;
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 33) throw new InvalidDataException("PNG too small: " + path);
        int pos = 8;
        while (pos + 12 <= bytes.Length)
        {
            int len = (bytes[pos] << 24) | (bytes[pos + 1] << 16) | (bytes[pos + 2] << 8) | bytes[pos + 3];
            string ctype = System.Text.Encoding.ASCII.GetString(bytes, pos + 4, 4);
            if (ctype == "IHDR" && len >= 8 && pos + 16 <= bytes.Length)
            {
                width = (bytes[pos + 8] << 24) | (bytes[pos + 9] << 16) | (bytes[pos + 10] << 8) | bytes[pos + 11];
                height = (bytes[pos + 12] << 24) | (bytes[pos + 13] << 16) | (bytes[pos + 14] << 8) | bytes[pos + 15];
            }
            if (ForbiddenChunks.Contains(ctype) && badChunk == null)
            {
                badChunk = ctype;
            }
            pos += 12 + len;
            if (ctype == "IEND") break;
        }
    }

    public static void SaveCleanPng(Bitmap bmp, string outPath)
    {
        string dir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            byte[] raw = ms.ToArray();
            using (var clean = new MemoryStream(raw.Length))
            {
                clean.Write(raw, 0, 8);
                int pos = 8;
                while (pos + 12 <= raw.Length)
                {
                    int len = (raw[pos] << 24) | (raw[pos + 1] << 16) | (raw[pos + 2] << 8) | raw[pos + 3];
                    int total = 12 + len;
                    if (pos + total > raw.Length) break;
                    string ctype = System.Text.Encoding.ASCII.GetString(raw, pos + 4, 4);
                    if (!ForbiddenChunks.Contains(ctype))
                    {
                        clean.Write(raw, pos, total);
                    }
                    pos += total;
                    if (ctype == "IEND") break;
                }
                File.WriteAllBytes(outPath, clean.ToArray());
            }
        }
    }

    public static void UnpackStrip(string stripPath, string[] frameOutPaths, int frameSize)
    {
        using (var strip = new Bitmap(stripPath))
        {
            int expectedW = frameOutPaths.Length * frameSize;
            if (strip.Width != expectedW || strip.Height != frameSize)
            {
                throw new InvalidDataException("Strip dimensions mismatch for " + stripPath + ": " + strip.Width + "x" + strip.Height + ", expected " + expectedW + "x" + frameSize);
            }
            BitmapData srcBd = strip.LockBits(new Rectangle(0, 0, strip.Width, strip.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = frameSize * 4;
                byte[] buf = new byte[rowBytes];
                for (int i = 0; i < frameOutPaths.Length; i++)
                {
                    using (var frame = new Bitmap(frameSize, frameSize, PixelFormat.Format32bppArgb))
                    {
                        BitmapData dstBd = frame.LockBits(new Rectangle(0, 0, frameSize, frameSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                        try
                        {
                            for (int y = 0; y < frameSize; y++)
                            {
                                IntPtr srcPtr = IntPtr.Add(srcBd.Scan0, y * srcBd.Stride + i * rowBytes);
                                IntPtr dstPtr = IntPtr.Add(dstBd.Scan0, y * dstBd.Stride);
                                Marshal.Copy(srcPtr, buf, 0, rowBytes);
                                Marshal.Copy(buf, 0, dstPtr, rowBytes);
                            }
                        }
                        finally
                        {
                            frame.UnlockBits(dstBd);
                        }
                        SaveCleanPng(frame, frameOutPaths[i]);
                    }
                }
            }
            finally
            {
                strip.UnlockBits(srcBd);
            }
        }
    }

    public static void PackStrip(string[] frameInPaths, string stripOutPath, int frameSize)
    {
        int totalW = frameInPaths.Length * frameSize;
        using (var strip = new Bitmap(totalW, frameSize, PixelFormat.Format32bppArgb))
        {
            BitmapData dstBd = strip.LockBits(new Rectangle(0, 0, totalW, frameSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = frameSize * 4;
                byte[] buf = new byte[rowBytes];
                for (int i = 0; i < frameInPaths.Length; i++)
                {
                    using (var frame = new Bitmap(frameInPaths[i]))
                    {
                        if (frame.Width != frameSize || frame.Height != frameSize)
                        {
                            throw new InvalidDataException("Frame dimensions mismatch for " + frameInPaths[i] + ": " + frame.Width + "x" + frame.Height);
                        }
                        BitmapData srcBd = frame.LockBits(new Rectangle(0, 0, frameSize, frameSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        try
                        {
                            for (int y = 0; y < frameSize; y++)
                            {
                                IntPtr srcPtr = IntPtr.Add(srcBd.Scan0, y * srcBd.Stride);
                                IntPtr dstPtr = IntPtr.Add(dstBd.Scan0, y * dstBd.Stride + i * rowBytes);
                                Marshal.Copy(srcPtr, buf, 0, rowBytes);
                                Marshal.Copy(buf, 0, dstPtr, rowBytes);
                            }
                        }
                        finally
                        {
                            frame.UnlockBits(srcBd);
                        }
                    }
                }
            }
            finally
            {
                strip.UnlockBits(dstBd);
            }
            SaveCleanPng(strip, stripOutPath);
        }
    }

    public static int CompareBitmapPixels(string pathA, string pathB)
    {
        using (var a = new Bitmap(pathA))
        using (var b = new Bitmap(pathB))
        {
            if (a.Width != b.Width || a.Height != b.Height) return -1;
            int w = a.Width, h = a.Height;
            BitmapData bdA = a.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData bdB = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] rowA = new byte[w * 4];
                byte[] rowB = new byte[w * 4];
                int diffs = 0;
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(IntPtr.Add(bdA.Scan0, y * bdA.Stride), rowA, 0, rowA.Length);
                    Marshal.Copy(IntPtr.Add(bdB.Scan0, y * bdB.Stride), rowB, 0, rowB.Length);
                    for (int x = 0; x < w; x++)
                    {
                        int o = x * 4;
                        if (rowA[o] != rowB[o] || rowA[o + 1] != rowB[o + 1] || rowA[o + 2] != rowB[o + 2] || rowA[o + 3] != rowB[o + 3])
                        {
                            diffs++;
                        }
                    }
                }
                return diffs;
            }
            finally
            {
                a.UnlockBits(bdA);
                b.UnlockBits(bdB);
            }
        }
    }
}
"@ -ReferencedAssemblies "System.Drawing"

if (-not (Test-Path $ManifestPath)) {
    throw "Missing pet manifest at $ManifestPath"
}

$manifestJson = [System.IO.File]::ReadAllText($ManifestPath, $Utf8NoBom)
$manifest = $manifestJson | ConvertFrom-Json

$frameSize = [int]$manifest.frameSize
if ($frameSize -le 0) { throw "Invalid frameSize in pet_manifest.json" }
$expressions = @($manifest.expressions)
$festivals = @($manifest.festivals)
$idleFreqs = @($manifest.idleFreqs)
$lunarYears = @($manifest.lunarYears)
$inter = $manifest.interactions

if ($UnpackLegacy) {
    $stripPaths = New-Object System.Collections.Generic.List[string]
    foreach ($ex in $expressions) {
        foreach ($fr in @($ex.frames)) {
            $stripPaths.Add([string]$fr)
        }
    }
    $festPaths = New-Object System.Collections.Generic.List[string]
    foreach ($fe in $festivals) {
        $festPaths.Add([string]$fe.frame)
    }
    foreach ($skin in @($manifest.skins)) {
        $tag = ([string]$skin).ToUpperInvariant()
        $legacyStrip = Join-Path $RootDir ("src\Assets\PetStrip$tag.png")
        $legacyFest = Join-Path $RootDir ("src\Assets\PetFest$tag.png")
        $skinDir = Join-Path $FramesRoot ([string]$skin)
        $outStrip = @($stripPaths | ForEach-Object { Join-Path $skinDir ($_.Replace('/', '\')) })
        $outFest = @($festPaths | ForEach-Object { Join-Path $skinDir ($_.Replace('/', '\')) })
        [PetAtlasHelper]::UnpackStrip($legacyStrip, $outStrip, $frameSize)
        [PetAtlasHelper]::UnpackStrip($legacyFest, $outFest, $frameSize)
    }
    Write-Host ("Unpacked {0} strip frames and {1} festival frames per skin into {2}" -f $stripPaths.Count, $festPaths.Count, $FramesRoot) -ForegroundColor Green
    exit 0
}

# Validate manifest invariants & all referenced PNGs
if ($expressions.Count -lt 20) {
    Write-Warning "Expression count is $($expressions.Count) (default layout checks expect >= 20)"
}
$seenExprKeys = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
$seenExprEnum = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
$stripFrameRefs3a = New-Object System.Collections.Generic.List[string]
$stripFrameRefs3b = New-Object System.Collections.Generic.List[string]
$stripFrameSync3a = New-Object System.Collections.Generic.List[string]
$stripFrameSync3b = New-Object System.Collections.Generic.List[string]
$expIdx = 0
foreach ($ex in $expressions) {
    if ([int]$ex.id -ne $expIdx) { throw "Expression ID must be sequential ($expIdx != $($ex.id))" }
    if (-not $seenExprKeys.Add([string]$ex.key)) { throw "Duplicate expression key: $($ex.key)" }
    if (-not $seenExprEnum.Add([string]$ex.enumName)) { throw "Duplicate expression enumName: $($ex.enumName)" }
    $frames = @($ex.frames)
    $usesRig = ($null -ne $ex.usesRig) -and ([bool]$ex.usesRig)
    if ($frames.Count -lt 1 -and -not $usesRig) { throw "Expression '$($ex.key)' has zero frames and usesRig is false" }
    if ([string]$ex.category -eq "costume") {
        if ([string]$ex.colorSync3a -eq "full") { throw "Red-line violation: costume '$($ex.key)' cannot use colorSync3a='full'" }
        if ([string]$ex.colorSync3b -ne "none") { throw "Red-line violation: costume '$($ex.key)' must keep colorSync3b='none'" }
    }
    foreach ($fr in $frames) {
        $rel = ([string]$fr).Replace('/', '\')
        $p3a = Join-Path (Join-Path $FramesRoot "3a") $rel
        $p3b = Join-Path (Join-Path $FramesRoot "3b") $rel
        foreach ($p in @($p3a, $p3b)) {
            if (-not (Test-Path $p)) { throw "Missing pet source frame: $p" }
            $w = 0; $h = 0; $bad = $null
            [PetAtlasHelper]::GetPngInfo($p, [ref]$w, [ref]$h, [ref]$bad)
            if ($w -ne $frameSize -or $h -ne $frameSize) {
                throw "Frame '$p' has size ${w}x${h}, expected ${frameSize}x${frameSize}"
            }
            if ($null -ne $bad) {
                throw "Frame '$p' contains unstripped metadata chunk '$bad'"
            }
        }
        $stripFrameRefs3a.Add($p3a)
        $stripFrameRefs3b.Add($p3b)
        $stripFrameSync3a.Add([string]$ex.colorSync3a)
        $stripFrameSync3b.Add([string]$ex.colorSync3b)
    }
    $expIdx++
}

$seenFestKeys = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
$festFrameRefs3a = New-Object System.Collections.Generic.List[string]
$festFrameRefs3b = New-Object System.Collections.Generic.List[string]
$fIdx = 0
foreach ($fe in $festivals) {
    if ([int]$fe.id -ne $fIdx) { throw "Festival ID must be sequential ($fIdx != $($fe.id))" }
    if (-not $seenFestKeys.Add([string]$fe.key)) { throw "Duplicate festival key: $($fe.key)" }
    if ([string]$fe.colorSync3a -eq "full") { throw "Red-line violation: festival '$($fe.key)' cannot use colorSync3a='full'" }
    if ([string]$fe.colorSync3b -ne "none") { throw "Red-line violation: festival '$($fe.key)' must keep colorSync3b='none'" }
    $rel = ([string]$fe.frame).Replace('/', '\')
    $p3a = Join-Path (Join-Path $FramesRoot "3a") $rel
    $p3b = Join-Path (Join-Path $FramesRoot "3b") $rel
    foreach ($p in @($p3a, $p3b)) {
        if (-not (Test-Path $p)) { throw "Missing festival source frame: $p" }
        $w = 0; $h = 0; $bad = $null
        [PetAtlasHelper]::GetPngInfo($p, [ref]$w, [ref]$h, [ref]$bad)
        if ($w -ne $frameSize -or $h -ne $frameSize) {
            throw "Festival frame '$p' has size ${w}x${h}, expected ${frameSize}x${frameSize}"
        }
        if ($null -ne $bad) {
            throw "Festival frame '$p' contains unstripped metadata chunk '$bad'"
        }
    }
    $festFrameRefs3a.Add($p3a)
    $festFrameRefs3b.Add($p3b)
    $fIdx++
}

$rigAtlas = $manifest.rigAtlas
$rigFrames = if ($null -ne $rigAtlas -and $null -ne $rigAtlas.frames) { @($rigAtlas.frames) } else { @() }
$rigFrameRefs3a = New-Object System.Collections.Generic.List[string]
$rigFrameRefs3b = New-Object System.Collections.Generic.List[string]
$rigFrameSync3a = New-Object System.Collections.Generic.List[string]
$rigFrameSync3b = New-Object System.Collections.Generic.List[string]
$rIdx = 0
foreach ($rf in $rigFrames) {
    if ([int]$rf.id -ne $rIdx) { throw "Rig frame ID must be sequential ($rIdx != $($rf.id))" }
    $rel = ([string]$rf.path).Replace('/', '\')
    $p3a = Join-Path (Join-Path $RigsRoot "3a") $rel
    $p3b = Join-Path (Join-Path $RigsRoot "3b") $rel
    foreach ($p in @($p3a, $p3b)) {
        if (-not (Test-Path $p)) { throw "Missing rig source frame: $p" }
        $w = 0; $h = 0; $bad = $null
        [PetAtlasHelper]::GetPngInfo($p, [ref]$w, [ref]$h, [ref]$bad)
        if ($w -ne $frameSize -or $h -ne $frameSize) {
            throw "Rig frame '$p' has size ${w}x${h}, expected ${frameSize}x${frameSize}"
        }
        if ($null -ne $bad) {
            throw "Rig frame '$p' contains unstripped metadata chunk '$bad'"
        }
    }
    $rigFrameRefs3a.Add($p3a)
    $rigFrameRefs3b.Add($p3b)
    $rigFrameSync3a.Add([string]$rf.colorSync3a)
    $rigFrameSync3b.Add([string]$rf.colorSync3b)
    $rIdx++
}

if ($CheckOnly) {
    Write-Host ("Pet manifest check passed ({0} expressions, {1} strip frames/skin, {2} rig frames/skin, {3} festivals, {4} lunar years)." -f $expressions.Count, $stripFrameRefs3a.Count, $rigFrameRefs3a.Count, $festivals.Count, $lunarYears.Count) -ForegroundColor Green
    exit 0
}

function Escape-QuotedString([string]$s) {
    if ($null -eq $s) { return "" }
    $sb = New-Object System.Text.StringBuilder
    foreach ($ch in $s.ToCharArray()) {
        $code = [int]$ch
        if ($ch -eq '\') { [void]$sb.Append('\\') }
        elseif ($ch -eq '"') { [void]$sb.Append('\"') }
        elseif ($code -eq 10) { [void]$sb.Append('\n') }
        elseif ($code -eq 13) { [void]$sb.Append('\r') }
        elseif ($code -eq 9) { [void]$sb.Append('\t') }
        else { [void]$sb.Append($ch) }
    }
    return $sb.ToString()
}

function Format-Float([double]$v) {
    return ([string]::Format([System.Globalization.CultureInfo]::InvariantCulture, "{0:0.0###}f", $v))
}

function Map-SyncEnum([string]$s) {
    switch ($s) {
        "full" { return "Full" }
        "head_only" { return "HeadOnly" }
        default { return "None" }
    }
}

function Map-MotionEnum([string]$s) {
    switch ($s) {
        "bounce_hop" { return "BounceHop" }
        "multi_hop" { return "MultiHop" }
        "curious_tilt" { return "CuriousTilt" }
        "sleepy_nod" { return "SleepyNod" }
        "wave_rock" { return "WaveRock" }
        "shy_wiggle" { return "ShyWiggle" }
        "cool_slide" { return "CoolSlide" }
        "surprised_pop" { return "SurprisedPop" }
        "costume_spring" { return "CostumeSpring" }
        "sway_beat" { return "SwayBeat" }
        "pout_sink" { return "PoutSink" }
        "sip_bounce" { return "SipBounce" }
        "type_tap" { return "TypeTap" }
        "tickle_squirm" { return "TickleSquirm" }
        default { return "None" }
    }
}

function Map-ParticleColorEnum([string]$s) {
    switch ($s) {
        "gold" { return "Gold" }
        "rose" { return "Rose" }
        "sky" { return "Sky" }
        default { return "Accent" }
    }
}

function Write-TextIfChanged([string]$path, [string]$content) {
    $dir = Split-Path $path -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    if (Test-Path $path) {
        $existing = [System.IO.File]::ReadAllText($path, $Utf8NoBom)
        if ($existing -eq $content) { return $false }
    }
    [System.IO.File]::WriteAllText($path, $content, $Utf8NoBom)
    return $true
}

# Build C++ header
$cpp = New-Object System.Text.StringBuilder
[void]$cpp.AppendLine("// Auto-generated by scripts/sync-pet-manifest.ps1 from src/Assets/Pet/pet_manifest.json.")
[void]$cpp.AppendLine("// Do not edit manually.")
[void]$cpp.AppendLine("#pragma once")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("#include <windows.h>")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("namespace rime {")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("constexpr int kPetManifestSchemaVersion = $([int]$manifest.schemaVersion);")
[void]$cpp.AppendLine("constexpr int kPetFrameSizePx = $frameSize;")
[void]$cpp.AppendLine("constexpr int kPetExprCount = $($expressions.Count);")
[void]$cpp.AppendLine("constexpr int kPetStripFrameCount = $($stripFrameRefs3a.Count);")
[void]$cpp.AppendLine("constexpr int kPetRigFrameCount = $($rigFrameRefs3a.Count);")
[void]$cpp.AppendLine("constexpr int kPetFestivalCount = $($festivals.Count);")
[void]$cpp.AppendLine("constexpr int kPetIdleFreqCount = $($idleFreqs.Count);")
[void]$cpp.AppendLine("constexpr int kPetLunarYearCount = $($lunarYears.Count);")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("enum class PetColorSyncPolicy : int {")
[void]$cpp.AppendLine("    None = 0,")
[void]$cpp.AppendLine("    Full = 1,")
[void]$cpp.AppendLine("    HeadOnly = 2")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("enum class PetMotionPreset : int {")
[void]$cpp.AppendLine("    None = 0, BounceHop = 1, MultiHop = 2, CuriousTilt = 3, SleepyNod = 4,")
[void]$cpp.AppendLine("    WaveRock = 5, ShyWiggle = 6, CoolSlide = 7, SurprisedPop = 8, CostumeSpring = 9,")
[void]$cpp.AppendLine("    SwayBeat = 10, PoutSink = 11, SipBounce = 12, TypeTap = 13, TickleSquirm = 14")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("enum class PetParticleColorRole : int {")
[void]$cpp.AppendLine("    Accent = 0, Gold = 1, Rose = 2, Sky = 3")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("enum class PetExpr : int {")
for ($i = 0; $i -lt $expressions.Count; $i++) {
    $comma = if ($i + 1 -lt $expressions.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    $($expressions[$i].enumName) = $([int]$expressions[$i].id)$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("enum class PetIdleFreq : int {")
for ($i = 0; $i -lt $idleFreqs.Count; $i++) {
    $comma = if ($i + 1 -lt $idleFreqs.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    $($idleFreqs[$i].enumName) = $i$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("enum class PetFestival : int {")
[void]$cpp.AppendLine("    None = -1,")
for ($i = 0; $i -lt $festivals.Count; $i++) {
    $comma = if ($i + 1 -lt $festivals.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    $($festivals[$i].enumName) = $([int]$festivals[$i].id)$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("struct PetInteractionConfig {")
[void]$cpp.AppendLine("    float fadeDurationSec;")
[void]$cpp.AppendLine("    float typingTriggerSec;")
[void]$cpp.AppendLine("    float typingCompanionMaxSec;")
[void]$cpp.AppendLine("    float typingGapContinueSec;")
[void]$cpp.AppendLine("    float typingBreakPeakSec;")
[void]$cpp.AppendLine("    float typingBreakGapSec;")
[void]$cpp.AppendLine("    float typingResetGapSec;")
[void]$cpp.AppendLine("    float poutNeglectSec;")
[void]$cpp.AppendLine("    float poutCooldownSec;")
[void]$cpp.AppendLine("    unsigned int costumeCelebrateChancePct;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr PetInteractionConfig kPetInteractionConfig {")
[void]$cpp.AppendLine("    $(Format-Float $inter.fadeDurationSec), $(Format-Float $inter.typingTriggerSec), $(Format-Float $inter.typingCompanionMaxSec), $(Format-Float $inter.typingGapContinueSec),")
[void]$cpp.AppendLine("    $(Format-Float $inter.typingBreakPeakSec), $(Format-Float $inter.typingBreakGapSec), $(Format-Float $inter.typingResetGapSec), $(Format-Float $inter.poutNeglectSec),")
[void]$cpp.AppendLine("    $(Format-Float $inter.poutCooldownSec), $([int]$inter.costumeCelebrateChancePct)u")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("struct PetIdleFreqSpec {")
[void]$cpp.AppendLine("    PetIdleFreq id;")
[void]$cpp.AppendLine("    const wchar_t* key;")
[void]$cpp.AppendLine("    const wchar_t* dropdownLabel;")
[void]$cpp.AppendLine("    const wchar_t* menuLabel;")
[void]$cpp.AppendLine("    float minWaitSec;")
[void]$cpp.AppendLine("    unsigned int jitterWaitSec;")
[void]$cpp.AppendLine("    float typingCooldownSec;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr PetIdleFreqSpec kPetIdleFreqTable[kPetIdleFreqCount] = {")
for ($i = 0; $i -lt $idleFreqs.Count; $i++) {
    $f = $idleFreqs[$i]
    $comma = if ($i + 1 -lt $idleFreqs.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    { PetIdleFreq::$($f.enumName), L`"$(Escape-QuotedString $f.key)`", L`"$(Escape-QuotedString $f.dropdownLabel)`", L`"$(Escape-QuotedString $f.menuLabel)`", $(Format-Float $f.minWaitSec), $([int]$f.jitterWaitSec)u, $(Format-Float $f.typingCooldownSec) }$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("struct PetParticleSpec {")
[void]$cpp.AppendLine("    const wchar_t* text;")
[void]$cpp.AppendLine("    float normX;")
[void]$cpp.AppendLine("    float normY;")
[void]$cpp.AppendLine("    float vx;")
[void]$cpp.AppendLine("    float vy;")
[void]$cpp.AppendLine("    float life;")
[void]$cpp.AppendLine("    PetParticleColorRole colorRole;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")

$flatParticles = New-Object System.Collections.Generic.List[object]
$exprParticleStart = @{}
$exprParticleCount = @{}
foreach ($ex in $expressions) {
    $ps = @($ex.particles)
    $exprParticleStart[$ex.id] = $flatParticles.Count
    $exprParticleCount[$ex.id] = $ps.Count
    foreach ($p in $ps) { $flatParticles.Add($p) }
}
if ($flatParticles.Count -eq 0) {
    throw "Expected at least one particle spec in pet_manifest.json"
}

[void]$cpp.AppendLine("inline constexpr PetParticleSpec kPetParticlePool[] = {")
for ($i = 0; $i -lt $flatParticles.Count; $i++) {
    $p = $flatParticles[$i]
    $comma = if ($i + 1 -lt $flatParticles.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    { L`"$(Escape-QuotedString $p.text)`", $(Format-Float $p.normX), $(Format-Float $p.normY), $(Format-Float $p.vx), $(Format-Float $p.vy), $(Format-Float $p.life), PetParticleColorRole::$(Map-ParticleColorEnum $p.colorRole) }$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("struct PetExprSpec {")
[void]$cpp.AppendLine("    PetExpr id;")
[void]$cpp.AppendLine("    const wchar_t* key;")
[void]$cpp.AppendLine("    const wchar_t* displayName;")
[void]$cpp.AppendLine("    const wchar_t* menuLabel;")
[void]$cpp.AppendLine("    bool isCostume;")
[void]$cpp.AppendLine("    bool usesRig;")
[void]$cpp.AppendLine("    int firstFrame;")
[void]$cpp.AppendLine("    int frameCount;")
[void]$cpp.AppendLine("    int frameFps;")
[void]$cpp.AppendLine("    PetColorSyncPolicy colorSync3a;")
[void]$cpp.AppendLine("    PetColorSyncPolicy colorSync3b;")
[void]$cpp.AppendLine("    float durationSec;")
[void]$cpp.AppendLine("    PetMotionPreset motionPreset;")
[void]$cpp.AppendLine("    float motionAmp;")
[void]$cpp.AppendLine("    float motionFreq;")
[void]$cpp.AppendLine("    bool emitMagicStarburst;")
[void]$cpp.AppendLine("    bool inClickPool;")
[void]$cpp.AppendLine("    bool inAutoPool;")
[void]$cpp.AppendLine("    bool inStrokePool;")
[void]$cpp.AppendLine("    int particleStart;")
[void]$cpp.AppendLine("    int particleCount;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr PetExprSpec kPetExprTable[kPetExprCount] = {")
$frameOffset = 0
$costumes = New-Object System.Collections.Generic.List[object]
for ($i = 0; $i -lt $expressions.Count; $i++) {
    $ex = $expressions[$i]
    $fCnt = @($ex.frames).Count
    $usesRigStr = if (($null -ne $ex.usesRig) -and ([bool]$ex.usesRig)) { "true" } else { "false" }
    $firstFrameVal = if ($fCnt -gt 0) { $frameOffset } else { -1 }
    $isCostumeBool = ([string]$ex.category -eq "costume")
    if ($isCostumeBool) { $costumes.Add($ex) }
    $isCostumeStr = if ($isCostumeBool) { "true" } else { "false" }
    $starStr = if ([bool]$ex.emitMagicStarburst) { "true" } else { "false" }
    $clickStr = if ([bool]$ex.inClickPool) { "true" } else { "false" }
    $autoStr = if ([bool]$ex.inAutoPool) { "true" } else { "false" }
    $strokeStr = if ([bool]$ex.inStrokePool) { "true" } else { "false" }
    $pStart = $exprParticleStart[$ex.id]
    $pCount = $exprParticleCount[$ex.id]
    $comma = if ($i + 1 -lt $expressions.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    { PetExpr::$($ex.enumName), L`"$(Escape-QuotedString $ex.key)`", L`"$(Escape-QuotedString $ex.displayName)`", L`"$(Escape-QuotedString $ex.menuLabel)`", $isCostumeStr, $usesRigStr, $firstFrameVal, $fCnt, $([int]$ex.frameFps), PetColorSyncPolicy::$(Map-SyncEnum $ex.colorSync3a), PetColorSyncPolicy::$(Map-SyncEnum $ex.colorSync3b), $(Format-Float $ex.durationSec), PetMotionPreset::$(Map-MotionEnum $ex.motionPreset), $(Format-Float $ex.motionAmp), $(Format-Float $ex.motionFreq), $starStr, $clickStr, $autoStr, $strokeStr, $pStart, $pCount }$comma")
    $frameOffset += $fCnt
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline const PetExprSpec& GetPetExprSpec(PetExpr expr) {")
[void]$cpp.AppendLine("    int idx = static_cast<int>(expr);")
[void]$cpp.AppendLine("    if (idx < 0 || idx >= kPetExprCount) idx = 0;")
[void]$cpp.AppendLine("    return kPetExprTable[idx];")
[void]$cpp.AppendLine("}")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr PetColorSyncPolicy kStripFrameSync3a[kPetStripFrameCount] = {")
[void]$cpp.Append("    ")
for ($i = 0; $i -lt $stripFrameSync3a.Count; $i++) {
    $comma = if ($i + 1 -lt $stripFrameSync3a.Count) { ", " } else { "" }
    [void]$cpp.Append("PetColorSyncPolicy::$(Map-SyncEnum $stripFrameSync3a[$i])$comma")
}
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr PetColorSyncPolicy kStripFrameSync3b[kPetStripFrameCount] = {")
[void]$cpp.Append("    ")
for ($i = 0; $i -lt $stripFrameSync3b.Count; $i++) {
    $comma = if ($i + 1 -lt $stripFrameSync3b.Count) { ", " } else { "" }
    [void]$cpp.Append("PetColorSyncPolicy::$(Map-SyncEnum $stripFrameSync3b[$i])$comma")
}
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline PetColorSyncPolicy GetStripFrameColorSyncPolicy(int frameIndex, bool is3a) {")
[void]$cpp.AppendLine("    if (frameIndex < 0 || frameIndex >= kPetStripFrameCount) return PetColorSyncPolicy::None;")
[void]$cpp.AppendLine("    return is3a ? kStripFrameSync3a[frameIndex] : kStripFrameSync3b[frameIndex];")
[void]$cpp.AppendLine("}")
[void]$cpp.AppendLine("")
if ($rigFrames.Count -gt 0) {
    [void]$cpp.AppendLine("enum class PetRigFrame : int {")
    for ($i = 0; $i -lt $rigFrames.Count; $i++) {
        $comma = if ($i + 1 -lt $rigFrames.Count) { "," } else { "" }
        [void]$cpp.AppendLine("    $($rigFrames[$i].enumName) = $([int]$rigFrames[$i].id)$comma")
    }
    [void]$cpp.AppendLine("};")
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("inline constexpr PetColorSyncPolicy kRigFrameSync3a[kPetRigFrameCount] = {")
    [void]$cpp.Append("    ")
    for ($i = 0; $i -lt $rigFrameSync3a.Count; $i++) {
        $comma = if ($i + 1 -lt $rigFrameSync3a.Count) { ", " } else { "" }
        [void]$cpp.Append("PetColorSyncPolicy::$(Map-SyncEnum $rigFrameSync3a[$i])$comma")
    }
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("};")
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("inline constexpr PetColorSyncPolicy kRigFrameSync3b[kPetRigFrameCount] = {")
    [void]$cpp.Append("    ")
    for ($i = 0; $i -lt $rigFrameSync3b.Count; $i++) {
        $comma = if ($i + 1 -lt $rigFrameSync3b.Count) { ", " } else { "" }
        [void]$cpp.Append("PetColorSyncPolicy::$(Map-SyncEnum $rigFrameSync3b[$i])$comma")
    }
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("};")
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("inline PetColorSyncPolicy GetRigFrameColorSyncPolicy(int frameIndex, bool is3a) {")
    [void]$cpp.AppendLine("    if (frameIndex < 0 || frameIndex >= kPetRigFrameCount) return PetColorSyncPolicy::None;")
    [void]$cpp.AppendLine("    return is3a ? kRigFrameSync3a[frameIndex] : kRigFrameSync3b[frameIndex];")
    [void]$cpp.AppendLine("}")
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("struct PetTypingRigGeom {")
    [void]$cpp.AppendLine("    float kbLeft, kbTop, kbRight, kbBottom;")
    [void]$cpp.AppendLine("    float kbTopLeftX, kbTopRightX, kbBotLeftX, kbBotRightX;")
    [void]$cpp.AppendLine("    float keysTopY, keysBotY;")
    [void]$cpp.AppendLine("    float leftPawX, rightPawX, pawRestY, pawTipOffY;")
    [void]$cpp.AppendLine("    float pawWristOffY, shoulderLX, shoulderRX, shoulderY;")
    [void]$cpp.AppendLine("};")
    [void]$cpp.AppendLine("")
    $t3a = $rigAtlas.typingGeom3a; $t3b = $rigAtlas.typingGeom3b
    [void]$cpp.AppendLine("inline constexpr PetTypingRigGeom kPetTypingGeom3a { $(Format-Float $t3a.kbLeft), $(Format-Float $t3a.kbTop), $(Format-Float $t3a.kbRight), $(Format-Float $t3a.kbBottom), $(Format-Float $t3a.kbTopLeftX), $(Format-Float $t3a.kbTopRightX), $(Format-Float $t3a.kbBotLeftX), $(Format-Float $t3a.kbBotRightX), $(Format-Float $t3a.keysTopY), $(Format-Float $t3a.keysBotY), $(Format-Float $t3a.leftPawX), $(Format-Float $t3a.rightPawX), $(Format-Float $t3a.pawRestY), $(Format-Float $t3a.pawTipOffY), $(Format-Float $t3a.pawWristOffY), $(Format-Float $t3a.shoulderLX), $(Format-Float $t3a.shoulderRX), $(Format-Float $t3a.shoulderY) };")
    [void]$cpp.AppendLine("inline constexpr PetTypingRigGeom kPetTypingGeom3b { $(Format-Float $t3b.kbLeft), $(Format-Float $t3b.kbTop), $(Format-Float $t3b.kbRight), $(Format-Float $t3b.kbBottom), $(Format-Float $t3b.kbTopLeftX), $(Format-Float $t3b.kbTopRightX), $(Format-Float $t3b.kbBotLeftX), $(Format-Float $t3b.kbBotRightX), $(Format-Float $t3b.keysTopY), $(Format-Float $t3b.keysBotY), $(Format-Float $t3b.leftPawX), $(Format-Float $t3b.rightPawX), $(Format-Float $t3b.pawRestY), $(Format-Float $t3b.pawTipOffY), $(Format-Float $t3b.pawWristOffY), $(Format-Float $t3b.shoulderLX), $(Format-Float $t3b.shoulderRX), $(Format-Float $t3b.shoulderY) };")
    [void]$cpp.AppendLine("")
    [void]$cpp.AppendLine("struct PetMilkTeaRigGeom {")
    [void]$cpp.AppendLine("    float strawCenterX, strawBottomY, strawTopY, strawWidth, steamY;")
    [void]$cpp.AppendLine("    float mouthX, mouthY;")
    [void]$cpp.AppendLine("};")
    [void]$cpp.AppendLine("")
    $m3a = $rigAtlas.milkTeaGeom3a; $m3b = $rigAtlas.milkTeaGeom3b
    [void]$cpp.AppendLine("inline constexpr PetMilkTeaRigGeom kPetMilkTeaGeom3a { $(Format-Float $m3a.strawCenterX), $(Format-Float $m3a.strawBottomY), $(Format-Float $m3a.strawTopY), $(Format-Float $m3a.strawWidth), $(Format-Float $m3a.steamY), $(Format-Float $m3a.mouthX), $(Format-Float $m3a.mouthY) };")
    [void]$cpp.AppendLine("inline constexpr PetMilkTeaRigGeom kPetMilkTeaGeom3b { $(Format-Float $m3b.strawCenterX), $(Format-Float $m3b.strawBottomY), $(Format-Float $m3b.strawTopY), $(Format-Float $m3b.strawWidth), $(Format-Float $m3b.steamY), $(Format-Float $m3b.mouthX), $(Format-Float $m3b.mouthY) };")
    [void]$cpp.AppendLine("")
}
[void]$cpp.AppendLine("constexpr int kPetCostumeCount = $($costumes.Count);")
[void]$cpp.AppendLine("struct PetCostumeSpec {")
[void]$cpp.AppendLine("    const wchar_t* key;")
[void]$cpp.AppendLine("    const wchar_t* displayName;")
[void]$cpp.AppendLine("    const wchar_t* menuLabel;")
[void]$cpp.AppendLine("    PetExpr restExpr;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr PetCostumeSpec kPetCostumeTable[kPetCostumeCount] = {")
for ($i = 0; $i -lt $costumes.Count; $i++) {
    $c = $costumes[$i]
    $comma = if ($i + 1 -lt $costumes.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    { L`"$(Escape-QuotedString $c.key)`", L`"$(Escape-QuotedString $c.displayName)`", L`"$(Escape-QuotedString $c.menuLabel)`", PetExpr::$($c.enumName) }$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("struct FestivalSpec {")
[void]$cpp.AppendLine("    PetFestival id;")
[void]$cpp.AppendLine("    const wchar_t* key;")
[void]$cpp.AppendLine("    const wchar_t* name;")
[void]$cpp.AppendLine("    const wchar_t* windowDesc;")
[void]$cpp.AppendLine("    const wchar_t* particleA;")
[void]$cpp.AppendLine("    const wchar_t* particleB;")
[void]$cpp.AppendLine("    COLORREF colorA;")
[void]$cpp.AppendLine("    COLORREF colorB;")
[void]$cpp.AppendLine("    PetColorSyncPolicy colorSync3a;")
[void]$cpp.AppendLine("    PetColorSyncPolicy colorSync3b;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr FestivalSpec kFestivalTable[kPetFestivalCount] = {")
for ($i = 0; $i -lt $festivals.Count; $i++) {
    $f = $festivals[$i]
    $cA = @($f.colorA)
    $cB = @($f.colorB)
    $comma = if ($i + 1 -lt $festivals.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    { PetFestival::$($f.enumName), L`"$(Escape-QuotedString $f.key)`", L`"$(Escape-QuotedString $f.name)`", L`"$(Escape-QuotedString $f.windowDesc)`", L`"$(Escape-QuotedString $f.particleA)`", L`"$(Escape-QuotedString $f.particleB)`", RGB($([int]$cA[0]), $([int]$cA[1]), $([int]$cA[2])), RGB($([int]$cB[0]), $([int]$cB[1]), $([int]$cB[2])), PetColorSyncPolicy::$(Map-SyncEnum $f.colorSync3a), PetColorSyncPolicy::$(Map-SyncEnum $f.colorSync3b) }$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("struct LunarYearSpec {")
[void]$cpp.AppendLine("    int year;")
[void]$cpp.AppendLine("    int cnyM, cnyD;")
[void]$cpp.AppendLine("    int qmD;")
[void]$cpp.AppendLine("    int duanM, duanD;")
[void]$cpp.AppendLine("    int qixiM, qixiD;")
[void]$cpp.AppendLine("    int midM, midD;")
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("inline constexpr LunarYearSpec kLunarYearTable[kPetLunarYearCount] = {")
for ($i = 0; $i -lt $lunarYears.Count; $i++) {
    $ly = $lunarYears[$i]
    $comma = if ($i + 1 -lt $lunarYears.Count) { "," } else { "" }
    [void]$cpp.AppendLine("    { $([int]$ly.year), $([int]$ly.cnyM), $([int]$ly.cnyD), $([int]$ly.qmD), $([int]$ly.duanM), $([int]$ly.duanD), $([int]$ly.qixiM), $([int]$ly.qixiD), $([int]$ly.midM), $([int]$ly.midD) }$comma")
}
[void]$cpp.AppendLine("};")
[void]$cpp.AppendLine("")
[void]$cpp.AppendLine("} // namespace rime")

# Build strict C# 5.0 file
$cs = New-Object System.Text.StringBuilder
[void]$cs.AppendLine("// Auto-generated by scripts/sync-pet-manifest.ps1 from src/Assets/Pet/pet_manifest.json.")
[void]$cs.AppendLine("// Strict C# 5.0 syntax for .NET Framework 4.x csc.exe. Do not edit manually.")
[void]$cs.AppendLine("using System;")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("namespace RimeWeaselSuite")
[void]$cs.AppendLine("{")
[void]$cs.AppendLine("    public enum PetColorSyncPolicy")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        None = 0,")
[void]$cs.AppendLine("        Full = 1,")
[void]$cs.AppendLine("        HeadOnly = 2")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public enum PetMotionPreset")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        None = 0, BounceHop = 1, MultiHop = 2, CuriousTilt = 3, SleepyNod = 4,")
[void]$cs.AppendLine("        WaveRock = 5, ShyWiggle = 6, CoolSlide = 7, SurprisedPop = 8, CostumeSpring = 9,")
[void]$cs.AppendLine("        SwayBeat = 10, PoutSink = 11, SipBounce = 12, TypeTap = 13, TickleSquirm = 14")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public enum PetParticleColorRole")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        Accent = 0, Gold = 1, Rose = 2, Sky = 3")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public enum PetExpression")
[void]$cs.AppendLine("    {")
for ($i = 0; $i -lt $expressions.Count; $i++) {
    $comma = if ($i + 1 -lt $expressions.Count) { "," } else { "" }
    [void]$cs.AppendLine("        $($expressions[$i].enumName) = $([int]$expressions[$i].id)$comma")
}
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public sealed class PetParticleSpec")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        public readonly string Text;")
[void]$cs.AppendLine("        public readonly float NormX;")
[void]$cs.AppendLine("        public readonly float NormY;")
[void]$cs.AppendLine("        public readonly float Vx;")
[void]$cs.AppendLine("        public readonly float Vy;")
[void]$cs.AppendLine("        public readonly float Life;")
[void]$cs.AppendLine("        public readonly PetParticleColorRole ColorRole;")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public PetParticleSpec(string text, float normX, float normY, float vx, float vy, float life, PetParticleColorRole colorRole)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            Text = text; NormX = normX; NormY = normY; Vx = vx; Vy = vy; Life = life; ColorRole = colorRole;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public sealed class PetExpressionMeta")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        public readonly PetExpression Id;")
[void]$cs.AppendLine("        public readonly string Key;")
[void]$cs.AppendLine("        public readonly string DisplayName;")
[void]$cs.AppendLine("        public readonly bool IsCostume;")
[void]$cs.AppendLine("        public readonly bool UsesRig;")
[void]$cs.AppendLine("        public readonly int FirstFrame;")
[void]$cs.AppendLine("        public readonly int FrameCount;")
[void]$cs.AppendLine("        public readonly int FrameFps;")
[void]$cs.AppendLine("        public readonly PetColorSyncPolicy ColorSync3a;")
[void]$cs.AppendLine("        public readonly PetColorSyncPolicy ColorSync3b;")
[void]$cs.AppendLine("        public readonly float DurationSec;")
[void]$cs.AppendLine("        public readonly PetMotionPreset MotionPreset;")
[void]$cs.AppendLine("        public readonly float MotionAmp;")
[void]$cs.AppendLine("        public readonly float MotionFreq;")
[void]$cs.AppendLine("        public readonly bool EmitMagicStarburst;")
[void]$cs.AppendLine("        public readonly bool InClickPool;")
[void]$cs.AppendLine("        public readonly bool InAutoPool;")
[void]$cs.AppendLine("        public readonly bool InStrokePool;")
[void]$cs.AppendLine("        public readonly PetParticleSpec[] Particles;")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public PetExpressionMeta(PetExpression id, string key, string displayName, bool isCostume, bool usesRig, int firstFrame, int frameCount, int frameFps, PetColorSyncPolicy colorSync3a, PetColorSyncPolicy colorSync3b, float durationSec, PetMotionPreset motionPreset, float motionAmp, float motionFreq, bool emitMagicStarburst, bool inClickPool, bool inAutoPool, bool inStrokePool, PetParticleSpec[] particles)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            Id = id; Key = key; DisplayName = displayName; IsCostume = isCostume; UsesRig = usesRig; FirstFrame = firstFrame; FrameCount = frameCount; FrameFps = frameFps;")
[void]$cs.AppendLine("            ColorSync3a = colorSync3a; ColorSync3b = colorSync3b; DurationSec = durationSec; MotionPreset = motionPreset; MotionAmp = motionAmp; MotionFreq = motionFreq;")
[void]$cs.AppendLine("            EmitMagicStarburst = emitMagicStarburst; InClickPool = inClickPool; InAutoPool = inAutoPool; InStrokePool = inStrokePool; Particles = particles;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public sealed class PetIdleFreqMeta")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        public readonly string Key;")
[void]$cs.AppendLine("        public readonly string DropdownLabel;")
[void]$cs.AppendLine("        public readonly float MinWaitSec;")
[void]$cs.AppendLine("        public readonly int JitterWaitSec;")
[void]$cs.AppendLine("        public readonly float TypingCooldownSec;")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public PetIdleFreqMeta(string key, string dropdownLabel, float minWaitSec, int jitterWaitSec, float typingCooldownSec)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            Key = key; DropdownLabel = dropdownLabel; MinWaitSec = minWaitSec; JitterWaitSec = jitterWaitSec; TypingCooldownSec = typingCooldownSec;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public sealed class PetFestivalMeta")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        public readonly int Id;")
[void]$cs.AppendLine("        public readonly string Key;")
[void]$cs.AppendLine("        public readonly string Name;")
[void]$cs.AppendLine("        public readonly string WindowDesc;")
[void]$cs.AppendLine("        public readonly string ParticleA;")
[void]$cs.AppendLine("        public readonly string ParticleB;")
[void]$cs.AppendLine("        public readonly PetColorSyncPolicy ColorSync3a;")
[void]$cs.AppendLine("        public readonly PetColorSyncPolicy ColorSync3b;")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public PetFestivalMeta(int id, string key, string name, string windowDesc, string particleA, string particleB, PetColorSyncPolicy colorSync3a, PetColorSyncPolicy colorSync3b)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            Id = id; Key = key; Name = name; WindowDesc = windowDesc; ParticleA = particleA; ParticleB = particleB; ColorSync3a = colorSync3a; ColorSync3b = colorSync3b;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public struct PetLunarYearRow")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        public int Year;")
[void]$cs.AppendLine("        public int CnyM, CnyD;")
[void]$cs.AppendLine("        public int QmD;")
[void]$cs.AppendLine("        public int DuanM, DuanD;")
[void]$cs.AppendLine("        public int QixiM, QixiD;")
[void]$cs.AppendLine("        public int MidM, MidD;")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public PetLunarYearRow(int y, int cm, int cd, int qd, int dm, int dd, int qm, int qdd, int mm, int md)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            Year = y; CnyM = cm; CnyD = cd; QmD = qd;")
[void]$cs.AppendLine("            DuanM = dm; DuanD = dd; QixiM = qm; QixiD = qdd; MidM = mm; MidD = md;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("    public static class PetManifest")
[void]$cs.AppendLine("    {")
[void]$cs.AppendLine("        public const int SchemaVersion = $([int]$manifest.schemaVersion);")
[void]$cs.AppendLine("        public const int FrameSizePx = $frameSize;")
[void]$cs.AppendLine("        public const int ExpressionCount = $($expressions.Count);")
[void]$cs.AppendLine("        public const int StripFrameCount = $($stripFrameRefs3a.Count);")
[void]$cs.AppendLine("        public const int FestivalCount = $($festivals.Count);")
[void]$cs.AppendLine("        public const float FadeDurationSec = $(Format-Float $inter.fadeDurationSec);")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetExpressionMeta[] Expressions = new PetExpressionMeta[]")
[void]$cs.AppendLine("        {")
$frameOffset = 0
for ($i = 0; $i -lt $expressions.Count; $i++) {
    $ex = $expressions[$i]
    $fCnt = @($ex.frames).Count
    $usesRigStr = if (($null -ne $ex.usesRig) -and ([bool]$ex.usesRig)) { "true" } else { "false" }
    $firstFrameVal = if ($fCnt -gt 0) { $frameOffset } else { -1 }
    $isCostumeStr = if ([string]$ex.category -eq "costume") { "true" } else { "false" }
    $starStr = if ([bool]$ex.emitMagicStarburst) { "true" } else { "false" }
    $clickStr = if ([bool]$ex.inClickPool) { "true" } else { "false" }
    $autoStr = if ([bool]$ex.inAutoPool) { "true" } else { "false" }
    $strokeStr = if ([bool]$ex.inStrokePool) { "true" } else { "false" }
    $ps = @($ex.particles)
    $pLiteral = if ($ps.Count -eq 0) {
        "new PetParticleSpec[0]"
    } else {
        $pItems = New-Object System.Collections.Generic.List[string]
        foreach ($p in $ps) {
            $pItems.Add("new PetParticleSpec(`"$(Escape-QuotedString $p.text)`", $(Format-Float $p.normX), $(Format-Float $p.normY), $(Format-Float $p.vx), $(Format-Float $p.vy), $(Format-Float $p.life), PetParticleColorRole.$(Map-ParticleColorEnum $p.colorRole))")
        }
        "new PetParticleSpec[] { " + ($pItems -join ", ") + " }"
    }
    $comma = if ($i + 1 -lt $expressions.Count) { "," } else { "" }
    [void]$cs.AppendLine("            new PetExpressionMeta(PetExpression.$($ex.enumName), `"$(Escape-QuotedString $ex.key)`", `"$(Escape-QuotedString $ex.displayName)`", $isCostumeStr, $usesRigStr, $firstFrameVal, $fCnt, $([int]$ex.frameFps), PetColorSyncPolicy.$(Map-SyncEnum $ex.colorSync3a), PetColorSyncPolicy.$(Map-SyncEnum $ex.colorSync3b), $(Format-Float $ex.durationSec), PetMotionPreset.$(Map-MotionEnum $ex.motionPreset), $(Format-Float $ex.motionAmp), $(Format-Float $ex.motionFreq), $starStr, $clickStr, $autoStr, $strokeStr, $pLiteral)$comma")
    $frameOffset += $fCnt
}
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetColorSyncPolicy[] StripFrameSync3a = new PetColorSyncPolicy[]")
[void]$cs.AppendLine("        {")
[void]$cs.Append("            ")
for ($i = 0; $i -lt $stripFrameSync3a.Count; $i++) {
    $comma = if ($i + 1 -lt $stripFrameSync3a.Count) { ", " } else { "" }
    [void]$cs.Append("PetColorSyncPolicy.$(Map-SyncEnum $stripFrameSync3a[$i])$comma")
}
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetColorSyncPolicy[] StripFrameSync3b = new PetColorSyncPolicy[]")
[void]$cs.AppendLine("        {")
[void]$cs.Append("            ")
for ($i = 0; $i -lt $stripFrameSync3b.Count; $i++) {
    $comma = if ($i + 1 -lt $stripFrameSync3b.Count) { ", " } else { "" }
    [void]$cs.Append("PetColorSyncPolicy.$(Map-SyncEnum $stripFrameSync3b[$i])$comma")
}
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly string[] CostumeKeys = new string[]")
[void]$cs.AppendLine("        {")
$cKeys = @("`"auto`"") + @($costumes | ForEach-Object { "`"$(Escape-QuotedString $_.key)`"" })
[void]$cs.AppendLine("            " + ($cKeys -join ", "))
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
$autoCostumeDrop = [string][char]0x968F + [string][char]0x673A + [string][char]0x60CA + [string][char]0x559C + [string][char]0xFF08 + [string][char]0x9ED8 + [string][char]0x8BA4 + [string][char]0xFF09
[void]$cs.AppendLine("        public static readonly string[] CostumeDropdownLabels = new string[]")
[void]$cs.AppendLine("        {")
$cDrops = @("`"$autoCostumeDrop`"") + @($costumes | ForEach-Object { "`"$(Escape-QuotedString $_.displayName)`"" })
[void]$cs.AppendLine("            " + ($cDrops -join ", "))
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetIdleFreqMeta[] IdleFreqs = new PetIdleFreqMeta[]")
[void]$cs.AppendLine("        {")
for ($i = 0; $i -lt $idleFreqs.Count; $i++) {
    $f = $idleFreqs[$i]
    $comma = if ($i + 1 -lt $idleFreqs.Count) { "," } else { "" }
    [void]$cs.AppendLine("            new PetIdleFreqMeta(`"$(Escape-QuotedString $f.key)`", `"$(Escape-QuotedString $f.dropdownLabel)`", $(Format-Float $f.minWaitSec), $([int]$f.jitterWaitSec), $(Format-Float $f.typingCooldownSec))$comma")
}
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly string[] IdleFreqKeys = new string[]")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            " + ((@($idleFreqs | ForEach-Object { "`"$(Escape-QuotedString $_.key)`"" })) -join ", "))
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly string[] IdleFreqDropdownLabels = new string[]")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            " + ((@($idleFreqs | ForEach-Object { "`"$(Escape-QuotedString $_.dropdownLabel)`"" })) -join ", "))
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetFestivalMeta[] Festivals = new PetFestivalMeta[]")
[void]$cs.AppendLine("        {")
for ($i = 0; $i -lt $festivals.Count; $i++) {
    $f = $festivals[$i]
    $comma = if ($i + 1 -lt $festivals.Count) { "," } else { "" }
    [void]$cs.AppendLine("            new PetFestivalMeta($([int]$f.id), `"$(Escape-QuotedString $f.key)`", `"$(Escape-QuotedString $f.name)`", `"$(Escape-QuotedString $f.windowDesc)`", `"$(Escape-QuotedString $f.particleA)`", `"$(Escape-QuotedString $f.particleB)`", PetColorSyncPolicy.$(Map-SyncEnum $f.colorSync3a), PetColorSyncPolicy.$(Map-SyncEnum $f.colorSync3b))$comma")
}
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetLunarYearRow[] LunarTable = new PetLunarYearRow[]")
[void]$cs.AppendLine("        {")
for ($i = 0; $i -lt $lunarYears.Count; $i++) {
    $ly = $lunarYears[$i]
    $comma = if ($i + 1 -lt $lunarYears.Count) { "," } else { "" }
    [void]$cs.AppendLine("            new PetLunarYearRow($([int]$ly.year), $([int]$ly.cnyM), $([int]$ly.cnyD), $([int]$ly.qmD), $([int]$ly.duanM), $([int]$ly.duanD), $([int]$ly.qixiM), $([int]$ly.qixiD), $([int]$ly.midM), $([int]$ly.midD))$comma")
}
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static readonly PetExpression[] PreviewCycleActions = new PetExpression[]")
[void]$cs.AppendLine("        {")
$previewOrder = @("Happy", "Wave", "Excited", "Curious", "Wink", "Shy", "Cool", "Surprised", "Cheer", "Snuggle", "RedHood", "Wizard", "Detective", "Astronaut", "Music", "Pout")
[void]$cs.AppendLine("            " + ((@($previewOrder | ForEach-Object { "PetExpression.$_" })) -join ", "))
[void]$cs.AppendLine("        };")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static PetExpressionMeta GetExpression(PetExpression expr)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            int idx = (int)expr;")
[void]$cs.AppendLine("            if (idx < 0 || idx >= Expressions.Length) idx = 0;")
[void]$cs.AppendLine("            return Expressions[idx];")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static PetColorSyncPolicy GetStripColorSyncPolicy(int stripFrameIndex, bool is3a)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            if (stripFrameIndex < 0 || stripFrameIndex >= StripFrameCount) return PetColorSyncPolicy.None;")
[void]$cs.AppendLine("            return is3a ? StripFrameSync3a[stripFrameIndex] : StripFrameSync3b[stripFrameIndex];")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static bool IsValidCostumeKey(string key)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            for (int i = 1; i < CostumeKeys.Length; i++)")
[void]$cs.AppendLine("            {")
[void]$cs.AppendLine("                if (string.Equals(CostumeKeys[i], key, StringComparison.OrdinalIgnoreCase)) return true;")
[void]$cs.AppendLine("            }")
[void]$cs.AppendLine("            return false;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("")
[void]$cs.AppendLine("        public static bool IsValidIdleFreqKey(string key)")
[void]$cs.AppendLine("        {")
[void]$cs.AppendLine("            for (int i = 0; i < IdleFreqKeys.Length; i++)")
[void]$cs.AppendLine("            {")
[void]$cs.AppendLine("                if (string.Equals(IdleFreqKeys[i], key, StringComparison.OrdinalIgnoreCase)) return true;")
[void]$cs.AppendLine("            }")
[void]$cs.AppendLine("            return false;")
[void]$cs.AppendLine("        }")
[void]$cs.AppendLine("    }")
[void]$cs.AppendLine("}")

$cppUpdated = Write-TextIfChanged $CppGenPath $cpp.ToString()
$csUpdated = Write-TextIfChanged $CsGenPath $cs.ToString()

# Compute content hash over manifest, script, and all referenced source PNGs
$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $hashInputs = New-Object System.Collections.Generic.List[string]
    $hashInputs.Add($ManifestPath)
    $hashInputs.Add($PSCommandPath)
    $hashInputs.AddRange($stripFrameRefs3a)
    $hashInputs.AddRange($stripFrameRefs3b)
    $hashInputs.AddRange($festFrameRefs3a)
    $hashInputs.AddRange($festFrameRefs3b)
    $hashInputs.AddRange($rigFrameRefs3a)
    $hashInputs.AddRange($rigFrameRefs3b)
    $fpSb = New-Object System.Text.StringBuilder
    foreach ($hp in $hashInputs) {
        $b = [System.IO.File]::ReadAllBytes($hp)
        $h = [BitConverter]::ToString($sha.ComputeHash($b)).Replace("-", "").ToLowerInvariant()
        $rel = $hp.Substring($RootDir.Length + 1).Replace('\', '/')
        [void]$fpSb.AppendLine("$h  $rel")
    }
    $fpBytes = $Utf8NoBom.GetBytes($fpSb.ToString())
    $totalFingerprint = [BitConverter]::ToString($sha.ComputeHash($fpBytes)).Replace("-", "").ToLowerInvariant()
}
finally {
    $sha.Dispose()
}

if (-not (Test-Path $AtlasOutDir)) { New-Item -ItemType Directory -Path $AtlasOutDir -Force | Out-Null }
$fpFile = Join-Path $AtlasOutDir ".manifest.sha256"
$atlasFiles = @(
    (Join-Path $AtlasOutDir "PetStrip3A.png"),
    (Join-Path $AtlasOutDir "PetStrip3B.png"),
    (Join-Path $AtlasOutDir "PetFest3A.png"),
    (Join-Path $AtlasOutDir "PetFest3B.png"),
    (Join-Path $AtlasOutDir "PetRig3A.png"),
    (Join-Path $AtlasOutDir "PetRig3B.png")
)
$allAtlasExist = ($atlasFiles | Where-Object { -not (Test-Path $_) } | Measure-Object).Count -eq 0
$prevFp = if (Test-Path $fpFile) { ([System.IO.File]::ReadAllText($fpFile, $Utf8NoBom)).Trim() } else { "" }

if (-not $Force -and $allAtlasExist -and $prevFp -eq $totalFingerprint -and -not $cppUpdated -and -not $csUpdated) {
    Write-Host "    Pet assets & manifest up to date (cached SHA256 match); skipped atlas repack." -ForegroundColor DarkGray
    exit 0
}

[PetAtlasHelper]::PackStrip($stripFrameRefs3a.ToArray(), $atlasFiles[0], $frameSize)
[PetAtlasHelper]::PackStrip($stripFrameRefs3b.ToArray(), $atlasFiles[1], $frameSize)
[PetAtlasHelper]::PackStrip($festFrameRefs3a.ToArray(), $atlasFiles[2], $frameSize)
[PetAtlasHelper]::PackStrip($festFrameRefs3b.ToArray(), $atlasFiles[3], $frameSize)
if ($rigFrameRefs3a.Count -gt 0) {
    [PetAtlasHelper]::PackStrip($rigFrameRefs3a.ToArray(), $atlasFiles[4], $frameSize)
    [PetAtlasHelper]::PackStrip($rigFrameRefs3b.ToArray(), $atlasFiles[5], $frameSize)
}
[System.IO.File]::WriteAllText($fpFile, $totalFingerprint, $Utf8NoBom)

Write-Host ("    Pet pipeline synced: {0} strip frames/skin, {1} rig frames/skin, {2} festivals, atlases packed to build\pet_atlas\" -f $stripFrameRefs3a.Count, $rigFrameRefs3a.Count, $festivals.Count) -ForegroundColor Green
exit 0
