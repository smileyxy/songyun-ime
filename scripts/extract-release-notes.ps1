[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$ChangelogPath = "",
    [string]$OutFile = "",
    [string]$ShaSumsPath = "",
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Version)) {
    $versionFile = Join-Path $RootDir "VERSION"
    if (-not (Test-Path $versionFile)) { throw "Missing VERSION file at $versionFile" }
    $Version = (Get-Content -Path $versionFile -Raw -Encoding UTF8).Trim()
}
if ($Version.StartsWith("v") -or $Version.StartsWith("V")) {
    $Version = $Version.Substring(1)
}
if ($Version -notmatch '^\d+\.\d+\.\d+(?:[-+].*)?$') {
    throw "Invalid version format '$Version' (expected SemVer X.Y.Z)."
}

if ([string]::IsNullOrWhiteSpace($ChangelogPath)) {
    $ChangelogPath = Join-Path $RootDir "CHANGELOG.md"
}
if (-not (Test-Path $ChangelogPath)) {
    throw "Missing CHANGELOG.md at $ChangelogPath"
}

$lines = Get-Content -Path $ChangelogPath -Encoding UTF8
$escapedVer = [regex]::Escape($Version)
$headerPattern = "^##\s+\[$escapedVer\]\s+-\s+(\d{4}-\d{2}-\d{2})\s*$"

$startIndex = -1
$releaseDate = ""
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match $headerPattern) {
        $startIndex = $i + 1
        $releaseDate = $Matches[1]
        break
    }
}

if ($startIndex -lt 0) {
    throw "Release notes for v$Version not found in CHANGELOG.md. Expected a dated section header: '## [$Version] - YYYY-MM-DD'."
}

$bodyLines = New-Object System.Collections.Generic.List[string]
for ($j = $startIndex; $j -lt $lines.Count; $j++) {
    if ($lines[$j] -match '^##\s+\[') { break }
    $bodyLines.Add($lines[$j])
}

while ($bodyLines.Count -gt 0 -and [string]::IsNullOrWhiteSpace($bodyLines[0])) {
    $bodyLines.RemoveAt(0)
}
while ($bodyLines.Count -gt 0 -and [string]::IsNullOrWhiteSpace($bodyLines[$bodyLines.Count - 1])) {
    $bodyLines.RemoveAt($bodyLines.Count - 1)
}

$bodyText = ($bodyLines -join "`r`n").Trim()
if ([string]::IsNullOrWhiteSpace($bodyText)) {
    throw "Release notes section '## [$Version] - $releaseDate' in CHANGELOG.md is empty."
}
if ($bodyText -notmatch '(?m)^-\s+\S+') {
    throw "Release notes section '## [$Version] - $releaseDate' in CHANGELOG.md must include at least one itemized bullet ('- ...')."
}
if ($bodyText -match '(?i)\b(TODO|TBD|FIXME|WIP)\b' -or $bodyText -match '待补充|暂无说明') {
    throw "Release notes section '## [$Version] - $releaseDate' contains placeholder text (TODO/TBD/FIXME/WIP)."
}

$docLines = New-Object System.Collections.Generic.List[string]
$docLines.Add("## 松韵输入套件 v$Version ($releaseDate)")
$docLines.Add("")
$docLines.Add($bodyText)

if (-not [string]::IsNullOrWhiteSpace($ShaSumsPath)) {
    if (-not (Test-Path $ShaSumsPath)) {
        throw "Requested SHA256SUMS file not found at $ShaSumsPath"
    }
    $shaContent = (Get-Content -Path $ShaSumsPath -Raw -Encoding UTF8).Trim()
    if (-not [string]::IsNullOrWhiteSpace($shaContent)) {
        $docLines.Add("")
        $docLines.Add("### 安装包校验和 (SHA256SUMS)")
        $docLines.Add("")
        $docLines.Add('```text')
        $docLines.Add($shaContent)
        $docLines.Add('```')
    }
}

$finalNotes = ($docLines -join "`r`n") + "`r`n"

if (-not [string]::IsNullOrWhiteSpace($OutFile)) {
    $outDir = Split-Path -Parent $OutFile
    if (-not [string]::IsNullOrWhiteSpace($outDir) -and -not (Test-Path $outDir)) {
        New-Item -ItemType Directory -Path $outDir -Force | Out-Null
    }
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($OutFile, $finalNotes, $utf8NoBom)
}

if (-not $Quiet) {
    try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch {}
    Write-Output $finalNotes
}
