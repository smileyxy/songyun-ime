<#
.SYNOPSIS
    Automated repository hygiene, privacy, and PNG metadata guard for SongYun Input Suite.
.DESCRIPTION
    Fails non-zero if tracked or staged files contain forbidden internal notes,
    personal workstation paths, personal email addresses, or unstripped PNG metadata chunks.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$RootDir = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

$files = New-Object System.Collections.Generic.List[string]
$gitExe = Get-Command git -ErrorAction SilentlyContinue
if ($gitExe -and (Test-Path (Join-Path $RootDir ".git"))) {
    Push-Location $RootDir
    try {
        $rawList = & git ls-files --cached --others --exclude-standard 2>$null
        if ($LASTEXITCODE -eq 0) {
            foreach ($rel in $rawList) {
                $r = ([string]$rel).Trim().Replace('/', '\')
                if (-not [string]::IsNullOrEmpty($r)) {
                    $full = Join-Path $RootDir $r
                    if (Test-Path $full -PathType Leaf) { $files.Add($full) }
                }
            }
        }
    }
    finally {
        Pop-Location
    }
}

if ($files.Count -eq 0) {
    foreach ($f in (Get-ChildItem -Path $RootDir -Recurse -File)) {
        $rel = $f.FullName.Substring($RootDir.Length + 1).Replace('\', '/')
        if ($rel -match '^(\.git|build|cache|dist|scratch|\.agents|\.agent|\.gemini|\.claude|\.cursor|\.windsurf)/') { continue }
        if ($rel -in @('AGENTS.md', 'DESIGN.md', 'GEMINI.md', 'CLAUDE.md', 'CODEX.md')) { continue }
        $files.Add($f.FullName)
    }
}

$failures = New-Object System.Collections.Generic.List[string]
$forbiddenPathRegex = '(^|/)(\.agents|\.agent|\.gemini|\.claude|\.cursor|\.windsurf|scratch)(/|$)|(^|/)(AGENTS|DESIGN|GEMINI|CLAUDE|CODEX)\.md$'
$forbiddenTextRegex = '\b(AGENTS\.md|DESIGN\.md|GEMINI\.md|CLAUDE\.md)\b'
$personalPathRegex  = 'C:\\Users\\(?![A-Za-z0-9_.-]*(YourName|UserName|Example|runneradmin|Default|Public)<|<|[A-Za-z]*Name>)[A-Za-z0-9_.-]+'
$allowedEmails      = @('yourname@example.com', 'security@example.com', '30106710+smileyxy@users.noreply.github.com')

$textExts = @('.cs', '.cpp', '.h', '.rc', '.ps1', '.md', '.txt', '.yml', '.yaml', '.json', '.manifest')
$pngForbiddenChunks = @('tEXt', 'iTXt', 'zTXt', 'eXIf', 'tIME')

foreach ($full in $files) {
    $rel = $full.Substring($RootDir.Length + 1).Replace('\', '/')

    if ($rel -imatch $forbiddenPathRegex) {
        $failures.Add("Forbidden non-public file tracked/exposed: $rel")
        continue
    }

    $ext = [System.IO.Path]::GetExtension($full).ToLowerInvariant()
    if ($ext -eq '.png') {
        $bytes = [System.IO.File]::ReadAllBytes($full)
        if ($bytes.Length -lt 24) {
            $failures.Add("Corrupt or truncated PNG: $rel")
            continue
        }
        $pos = 8
        while ($pos + 12 -le $bytes.Length) {
            $len = ([int]$bytes[$pos] -shl 24) -bor ([int]$bytes[$pos + 1] -shl 16) -bor ([int]$bytes[$pos + 2] -shl 8) -bor [int]$bytes[$pos + 3]
            $ctype = [System.Text.Encoding]::ASCII.GetString($bytes, $pos + 4, 4)
            if ($pngForbiddenChunks -contains $ctype) {
                $failures.Add("Unstripped metadata chunk '$ctype' in PNG: $rel")
            }
            $pos += 12 + $len
            if ($ctype -eq 'IEND') { break }
        }
        continue
    }

    if ($textExts -contains $ext -or [System.IO.Path]::GetFileName($full) -in @('.gitignore', 'VERSION', 'LICENSE')) {
        $isSelf = ($rel -eq 'scripts/check-repo-hygiene.ps1')
        $content = [System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8)

        if (-not $isSelf -and ($content -imatch $forbiddenTextRegex)) {
            $failures.Add("Forbidden internal doc reference in $rel ($($Matches[0]))")
        }

        if (-not $isSelf) {
            $pathMatches = [System.Text.RegularExpressions.Regex]::Matches($content, $personalPathRegex, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
            foreach ($pm in $pathMatches) {
                $v = $pm.Value
                if ($v -notmatch '\\(YourName|UserName|Example|runneradmin|Admin|Administrator\\\.gemini\\antigravity\\scratch)' -or $v -imatch 'Administrator') {
                    if ($v -notmatch '<[^>]+>') {
                        $failures.Add("Potential personal Windows path in ${rel}: $v")
                    }
                }
            }

            $emailMatches = [System.Text.RegularExpressions.Regex]::Matches($content, '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}')
            foreach ($em in $emailMatches) {
                $ev = $em.Value.ToLowerInvariant()
                if ($allowedEmails -notcontains $ev -and $ev -notmatch '@example\.(com|org|net)$' -and $ev -notmatch '@users\.noreply\.github\.com$') {
                    $failures.Add("Potential personal email address in ${rel}: $($em.Value)")
                }
            }
        }
    }
}

Write-Host ("Repo hygiene checked {0} files, issues={1}" -f $files.Count, $failures.Count)
if ($failures.Count -gt 0) {
    foreach ($msg in $failures) {
        Write-Host ("HYGIENE_FAIL: " + $msg) -ForegroundColor Red
    }
    exit 1
}
Write-Host "HYGIENE_PASS" -ForegroundColor Green
