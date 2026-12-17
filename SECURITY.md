# Security Policy

## Supported Versions

| Version | Supported |
| --- | --- |
| `1.0.x` | Yes |

## Reporting a Vulnerability

Please do **not** open a public GitHub issue for security vulnerabilities (such as credential handling, arbitrary code execution via updater/installer archives, or privilege escalation in UAC tasks).

Instead, please use GitHub's **Private Vulnerability Reporting** feature under the repository's **Security** tab (`https://github.com/smileyxy/songyun-ime/security/advisories/new`) with:

- Steps to reproduce or proof-of-concept
- Affected binary (`SongYun-Setup`, `RimeManager.exe`, or `RimeCompanion.exe`) and version
- Impact assessment

## Security Design Highlights

- WebDAV passwords are encrypted at rest using Windows DPAPI (`DataProtectionScope.CurrentUser` + fixed entropy) inside `state.json`.
- Downloaded upstream binaries (`weasel-*-installer.exe`, `wanxiang-lts-zh-hans.gram`) validate magic headers, expected byte sizes, and GitHub Releases SHA256 digests when supplied by the upstream API.
- Portable configuration exports strip machine-specific paths and encrypted WebDAV credentials by design.
