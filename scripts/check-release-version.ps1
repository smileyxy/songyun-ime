[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$ChangelogPath = "",
    [string]$ProductIdentityPath = "",
    [string]$BaselineVersion = "",
    [switch]$SkipGitTagCheck,
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $PSScriptRoot
$StrictSemVerRegex = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$'

function Parse-StrictSemVer([string]$raw, [string]$label) {
    $s = ([string]$raw).Trim()
    if ($s -notmatch $StrictSemVerRegex) {
        throw "Invalid $label '$s'. Strict SemVer MAJOR.MINOR.PATCH (no leading zeros or suffixes) is required."
    }
    return [pscustomobject]@{
        Version = $s
        Major   = [int]$Matches[1]
        Minor   = [int]$Matches[2]
        Patch   = [int]$Matches[3]
    }
}

function Compare-SemVerObj($a, $b) {
    if ($a.Major -ne $b.Major) { return $a.Major.CompareTo($b.Major) }
    if ($a.Minor -ne $b.Minor) { return $a.Minor.CompareTo($b.Minor) }
    return $a.Patch.CompareTo($b.Patch)
}

if ([string]::IsNullOrWhiteSpace($Version)) {
    $versionFile = Join-Path $RootDir "VERSION"
    if (-not (Test-Path $versionFile)) { throw "Missing VERSION file at $versionFile" }
    $Version = (Get-Content -Path $versionFile -Raw -Encoding UTF8).Trim()
}
else {
    $Version = $Version.Trim()
    if ($Version.StartsWith("v") -or $Version.StartsWith("V")) {
        $Version = $Version.Substring(1)
    }
}

$targetVer = Parse-StrictSemVer $Version "target version"

if ([string]::IsNullOrWhiteSpace($ProductIdentityPath)) {
    $ProductIdentityPath = Join-Path $RootDir "src\Shared\Core\ProductIdentity.cs"
}
if (-not (Test-Path $ProductIdentityPath)) {
    throw "Missing ProductIdentity.cs at $ProductIdentityPath"
}
$pidText = [System.IO.File]::ReadAllText($ProductIdentityPath, [System.Text.Encoding]::UTF8)
if ($pidText -notmatch 'string\s+v\s*=\s*"([^"]+)"') {
    throw "Could not find fallback version literal in $ProductIdentityPath"
}
$fallbackVer = $Matches[1].Trim()
if ($fallbackVer -ne $targetVer.Version) {
    throw "ProductIdentity.cs fallback version '$fallbackVer' does not match target version '$($targetVer.Version)'."
}

if ([string]::IsNullOrWhiteSpace($ChangelogPath)) {
    $ChangelogPath = Join-Path $RootDir "CHANGELOG.md"
}
if (-not (Test-Path $ChangelogPath)) {
    throw "Missing CHANGELOG.md at $ChangelogPath"
}

$lines = Get-Content -Path $ChangelogPath -Encoding UTF8
$sections = New-Object System.Collections.Generic.List[object]
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^##\s+\[([^\]]+)\]\s+-\s+(\d{4}-\d{2}-\d{2})\s*$') {
        $sv = Parse-StrictSemVer $Matches[1] "CHANGELOG.md section version"
        $dateStr = $Matches[2]
        $parsedDate = [DateTime]::MinValue
        if (-not [DateTime]::TryParseExact($dateStr, "yyyy-MM-dd", [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::None, [ref]$parsedDate)) {
            throw "Invalid release date '$dateStr' in CHANGELOG.md for [$($sv.Version)]. Expected YYYY-MM-DD."
        }
        $sections.Add([pscustomobject]@{
            Version = $sv.Version
            SemVer  = $sv
            Date    = $dateStr
        })
    }
    elseif ($lines[$i] -match '^##\s+\[') {
        throw "Malformed CHANGELOG.md section header at line $($i + 1): '$($lines[$i])'. Expected '## [X.Y.Z] - YYYY-MM-DD'."
    }
}

if ($sections.Count -eq 0) {
    throw "CHANGELOG.md contains no versioned sections ('## [X.Y.Z] - YYYY-MM-DD')."
}
if ($sections[0].Version -ne $targetVer.Version) {
    throw "Top CHANGELOG.md section [$($sections[0].Version)] does not match target version '$($targetVer.Version)'."
}
for ($k = 1; $k -lt $sections.Count; $k++) {
    $cmp = Compare-SemVerObj $sections[$k - 1].SemVer $sections[$k].SemVer
    if ($cmp -le 0) {
        throw "CHANGELOG.md versions must be strictly descending without duplicates: [$($sections[$k - 1].Version)] followed by [$($sections[$k].Version)]."
    }
}

$baselineObj = $null
if (-not [string]::IsNullOrWhiteSpace($BaselineVersion)) {
    $bv = $BaselineVersion.Trim()
    if ($bv.StartsWith("v") -or $bv.StartsWith("V")) { $bv = $bv.Substring(1) }
    $baselineObj = Parse-StrictSemVer $bv "baseline version"
}
elseif (-not $SkipGitTagCheck) {
    $gitExe = Get-Command git -ErrorAction SilentlyContinue
    if ($gitExe -and (Test-Path (Join-Path $RootDir ".git"))) {
        Push-Location $RootDir
        try {
            $headSha = (& git rev-parse HEAD 2>$null)
            if ($LASTEXITCODE -ne 0) { $headSha = "" } else { $headSha = $headSha.Trim() }

            $rawTags = & git tag -l "v*.*.*" 2>$null
            if ($LASTEXITCODE -eq 0 -and $rawTags) {
                $otherTags = New-Object System.Collections.Generic.List[object]
                foreach ($t in $rawTags) {
                    $tn = ([string]$t).Trim()
                    if ([string]::IsNullOrEmpty($tn) -or -not $tn.StartsWith("v")) { continue }
                    $tv = $tn.Substring(1)
                    if ($tv -notmatch $StrictSemVerRegex) { continue }
                    $sv = Parse-StrictSemVer $tv "git tag $tn"
                    $tagSha = (& git rev-list -n 1 $tn 2>$null)
                    if ($LASTEXITCODE -eq 0) { $tagSha = ([string]$tagSha).Trim() } else { $tagSha = "" }

                    if ($sv.Version -eq $targetVer.Version) {
                        if (-not [string]::IsNullOrEmpty($headSha) -and -not [string]::IsNullOrEmpty($tagSha) -and $tagSha -ne $headSha) {
                            throw "Tag '$tn' already exists on commit $tagSha (HEAD is $headSha). Cannot reuse a published version; bump with scripts\prepare-release.ps1."
                        }
                        continue
                    }
                    $otherTags.Add($sv)
                }

                foreach ($cand in $otherTags) {
                    if ($null -eq $baselineObj -or (Compare-SemVerObj $cand $baselineObj) -gt 0) {
                        $baselineObj = $cand
                    }
                }
            }
        }
        finally {
            Pop-Location
        }
    }
}

if ($null -ne $baselineObj) {
    $legalPatch = "$($baselineObj.Major).$($baselineObj.Minor).$($baselineObj.Patch + 1)"
    $legalMinor = "$($baselineObj.Major).$($baselineObj.Minor + 1).0"
    $legalMajor = "$($baselineObj.Major + 1).0.0"

    if ($targetVer.Version -notin @($legalPatch, $legalMinor, $legalMajor)) {
        throw "Version '$($targetVer.Version)' violates single-step SemVer policy relative to baseline 'v$($baselineObj.Version)'. Allowed next versions: $legalPatch (patch), $legalMinor (minor), $legalMajor (major)."
    }
}

if (-not $Quiet) {
    $baseLabel = if ($null -ne $baselineObj) { "v$($baselineObj.Version)" } else { "initial" }
    Write-Host "RELEASE_VERSION_POLICY_PASS: v$($targetVer.Version) (baseline=$baseLabel, changelog_sections=$($sections.Count))" -ForegroundColor Green
}
