# Contributing to 松韵输入套件 (SongYun)

Thank you for helping improve **松韵输入套件 (SongYun)**!

## Architecture Overview

- `src\Shared\Core\` — `ProductIdentity`, `SkinCatalog`, settings models, YAML/Lua config generator, Windows integration helpers, GitHub upstream updater, WebDAV/cloud sync, and `RIMEPAK1` payload archive handler.
- `src\Shared\Ui\` — Custom-painted DPI-aware WinForms theme palette, controls, live candidate preview, and desktop assistant preview widgets.
- `src\RimeManager\` — `RimeManager.exe` entry point, headless CLI tasks (`--auto-update`, `--auto-sync`, `--warmup`, `--uninstall`), offline `--self-test`, and 8-page configuration UI.
- `src\SetupStub\` — `SetupStub.exe` installer UI and pipeline packed into `SongYun-Setup-Online` / `SongYun-Setup-Offline`.
- `src\Companion\` — Native Win32 C++17 / Direct2D `RimeCompanion.exe` tray host, hotkey popover, and desktop companion.

## Compiler & Style Constraints

- **C# 5.0 compatibility**: `build.ps1` compiles with the built-in .NET Framework 4.x `csc.exe` (C# 5.0). Avoid C# 6+ syntax (`?.`, `$"..."`, `nameof`, inline `out var`, `=>` expression-bodied members).
- **C++17 zero warnings**: Keep `src\Companion` warning-free under MSVC `/std:c++17 /W3`.
- **Single-source constants**: Put product metadata/URLs in `ProductIdentity.cs` / `product_identity.h`, and candidate skins in `SkinCatalog.cs`. Keep `state.json` schema keys and `SecretStore` DPAPI entropy backward-compatible.

## Local Verification Before Opening a PR

1. Run the repository hygiene check:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\check-repo-hygiene.ps1
   ```
2. Build in developer mode (`-Mode Dev`, outputs `build\*.exe` without creating release packages in `dist\`) and run automated self-tests:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode Dev
   .\build\RimeManager.exe --self-test
   .\build\RimeCompanion.exe --self-test
   ```
3. Clean temporary report files before staging commits (`git status` should be clean).

## Versioning Policy (Strict SemVer)

All formal releases strictly follow **Semantic Versioning (`MAJOR.MINOR.PATCH`)** with **single-step monotonic increments** relative to the latest release tag (no skipped numbers, no downgrades, and no suffix tags):

| Bump Level | Format (`A.B.C` ->) | When to Use |
| --- | --- | --- |
| `PATCH` | `A.B.(C+1)` | Bug fixes, UI/interaction polish, performance tuning, documentation, or upstream asset/compatibility updates |
| `MINOR` | `A.(B+1).0` | Backward-compatible new features, new configuration options, or installer/sync capabilities |
| `MAJOR` | `(A+1).0.0` | Breaking architecture/data-format changes or generational redesigns (requires explicit `-AllowMajor` confirmation) |

## Release Process (Maintainers Only)

Release installers (`dist\`) must **only** be built and published when cutting a formal versioned release:

1. Prepare the version bump using [`scripts\prepare-release.ps1`](scripts/prepare-release.ps1) (automatically updates [`VERSION`](VERSION), the fallback version in [`ProductIdentity.cs`](src/Shared/Core/ProductIdentity.cs), and prepends a dated [`CHANGELOG.md`](CHANGELOG.md) template):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\prepare-release.ps1 -Bump patch
   # Or for backward-compatible new features:
   powershell -ExecutionPolicy Bypass -File .\scripts\prepare-release.ps1 -Bump minor
   # MAJOR bumps require explicit approval:
   powershell -ExecutionPolicy Bypass -File .\scripts\prepare-release.ps1 -Bump major -AllowMajor
   ```
2. Edit the generated `## [X.Y.Z] - YYYY-MM-DD` section in [`CHANGELOG.md`](CHANGELOG.md) summarizing all user-facing features, fixes, and upgrade notes (remove all `TODO` placeholders).
3. Validate version policy & build release artifacts (`build.ps1` automatically runs `scripts\check-release-version.ps1` and `scripts\extract-release-notes.ps1` before packaging):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\check-release-version.ps1
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode All
   .\dist\SongYun-Setup-Online-vX.Y.Z.exe --verify-payload
   .\dist\SongYun-Setup-Offline-vX.Y.Z.exe --verify-payload
   powershell -ExecutionPolicy Bypass -File .\scripts\extract-release-notes.ps1 -Version X.Y.Z -ShaSumsPath .\dist\SHA256SUMS.txt
   ```
4. Tag and push `vX.Y.Z` to trigger `.github/workflows/release.yml`, which enforces the version policy, runs `--self-test` / `--verify-payload`, and attaches the installers, `SHA256SUMS.txt`, provenance attestations, and extracted changelog notes to the GitHub Release.

## License

All contributions are licensed under the GNU General Public License v3.0 (`LICENSE`).
