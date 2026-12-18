[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("patch", "minor", "major")]
    [string]$Bump,
    [switch]$AllowMajor,
    [string]$ReleaseDate = (Get-Date -Format "yyyy-MM-dd"),
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $PSScriptRoot
$StrictSemVerRegex = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$'

if ($Bump -eq "major" -and -not $AllowMajor) {
    throw "MAJOR version bump requires breaking changes / generational overhaul and explicit -AllowMajor confirmation."
}

$parsedDate = [DateTime]::MinValue
if (-not [DateTime]::TryParseExact($ReleaseDate.Trim(), "yyyy-MM-dd", [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::None, [ref]$parsedDate)) {
    throw "Invalid -ReleaseDate '$ReleaseDate'. Expected YYYY-MM-DD."
}
$ReleaseDate = $ReleaseDate.Trim()

$versionFile = Join-Path $RootDir "VERSION"
if (-not (Test-Path $versionFile)) { throw "Missing VERSION file at $versionFile" }
$curRaw = (Get-Content -Path $versionFile -Raw -Encoding UTF8).Trim()
if ($curRaw -notmatch $StrictSemVerRegex) {
    throw "Current VERSION '$curRaw' is not valid strict SemVer MAJOR.MINOR.PATCH."
}
$curMaj = [int]$Matches[1]
$curMin = [int]$Matches[2]
$curPat = [int]$Matches[3]

$gitExe = Get-Command git -ErrorAction SilentlyContinue
if ($gitExe -and (Test-Path (Join-Path $RootDir ".git"))) {
    Push-Location $RootDir
    try {
        $rawTags = & git tag -l "v*.*.*" 2>$null
        if ($LASTEXITCODE -eq 0 -and $rawTags) {
            $highestMaj = -1
            $highestMin = -1
            $highestPat = -1
            $highestStr = ""
            foreach ($t in $rawTags) {
                $tn = ([string]$t).Trim()
                if (-not $tn.StartsWith("v")) { continue }
                $tv = $tn.Substring(1)
                if ($tv -notmatch $StrictSemVerRegex) { continue }
                $tm = [int]$Matches[1]; $tnMin = [int]$Matches[2]; $tp = [int]$Matches[3]
                if ($tm -gt $highestMaj -or ($tm -eq $highestMaj -and ($tnMin -gt $highestMin -or ($tnMin -eq $highestMin -and $tp -gt $highestPat)))) {
                    $highestMaj = $tm; $highestMin = $tnMin; $highestPat = $tp; $highestStr = $tv
                }
            }
            if ($highestMaj -ge 0) {
                $curTuple = $curMaj * 1000000 + $curMin * 1000 + $curPat
                $tagTuple = $highestMaj * 1000000 + $highestMin * 1000 + $highestPat
                if ($curTuple -lt $tagTuple) {
                    throw "Current VERSION ($curRaw) is behind latest release tag v$highestStr."
                }
                if ($curTuple -gt $tagTuple) {
                    throw "Current VERSION ($curRaw) is already ahead of latest release tag v$highestStr. Tag/release v$curRaw first or reset VERSION before bumping again."
                }
            }
        }
    }
    finally {
        Pop-Location
    }
}

if ($Bump -eq "patch") {
    $nextVer = "$curMaj.$curMin.$($curPat + 1)"
}
elseif ($Bump -eq "minor") {
    $nextVer = "$curMaj.$($curMin + 1).0"
}
else {
    $nextVer = "$($curMaj + 1).0.0"
}

if ($DryRun) {
    Write-Output "DRY_RUN: $curRaw -> $nextVer (bump=$Bump, date=$ReleaseDate)"
    exit 0
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($versionFile, $nextVer, $utf8NoBom)

$pidPath = Join-Path $RootDir "src\Shared\Core\ProductIdentity.cs"
if (-not (Test-Path $pidPath)) { throw "Missing ProductIdentity.cs at $pidPath" }
$pidContent = [System.IO.File]::ReadAllText($pidPath, [System.Text.Encoding]::UTF8)
$pidUpdated = [regex]::Replace($pidContent, '(string\s+v\s*=\s*")[^"]+(";)', "`${1}$nextVer`${2}", 1)
if ($pidUpdated -eq $pidContent) {
    throw "Failed to update fallback version literal in $pidPath"
}
[System.IO.File]::WriteAllText($pidPath, $pidUpdated, $utf8NoBom)

$changelogPath = Join-Path $RootDir "CHANGELOG.md"
if (-not (Test-Path $changelogPath)) { throw "Missing CHANGELOG.md at $changelogPath" }
$clContent = [System.IO.File]::ReadAllText($changelogPath, [System.Text.Encoding]::UTF8)
$nl = if ($clContent.Contains("`r`n")) { "`r`n" } else { "`n" }

$template = @(
    "## [$nextVer] - $ReleaseDate",
    "",
    "TODO: 补充本版本中文更新概述（正式打包前请替换为真实说明并删除 TODO 占位）。",
    "",
    "### 更新内容",
    "- TODO: 补充具体变更条目",
    "",
    "### 安装包与校验说明",
    "",
    "| 安装包文件名 | 适用场景 | 说明 |",
    "| --- | --- | --- |",
    "| ``SongYun-Setup-Online-v$nextVer.exe`` | 常规联网环境 / 覆盖升级（默认） | 轻量化安装器，按需拉取小狼毫、雾凇词库与可选万象模型并校验 SHA256 |",
    "| ``SongYun-Setup-Offline-v$nextVer.exe`` | 离线 / 内网 / 批量部署 | 内置完整小狼毫、裁剪后雾凇运行时与万象 LTS 模型，断网完成全量部署 |",
    "| ``SongYun-Package-v$nextVer.zip`` | 归档与源码复用 | 包含离线安装包、校验清单、使用说明、开源协议、构建脚本与完整源码 |",
    "| ``SHA256SUMS.txt`` | 完整性校验 | 全部发行安装包 SHA256 哈希清单（同步提供 GitHub SLSA Build Provenance 构建溯源证明） |",
    ""
) -join $nl

$firstIdx = $clContent.IndexOf("## [", [System.StringComparison]::Ordinal)
if ($firstIdx -ge 0) {
    $newCl = $clContent.Substring(0, $firstIdx) + $template + $nl + $clContent.Substring($firstIdx)
}
else {
    $newCl = $clContent.TrimEnd() + $nl + $nl + $template
}
[System.IO.File]::WriteAllText($changelogPath, $newCl, $utf8NoBom)

Write-Host "Prepared release v$nextVer ($Bump bump from $curRaw):" -ForegroundColor Green
Write-Host "  1. Edit CHANGELOG.md section [$nextVer] and replace all TODO lines."
Write-Host "  2. Run: .\scripts\check-release-version.ps1"
Write-Host "  3. Run: .\build.ps1 -Mode All"
Write-Host "  4. Verify payloads, commit, tag 'v$nextVer', and push."
