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

## Release Process (Maintainers Only)

Release installers (`dist\`) must **only** be built and published when cutting a formal versioned release:

1. Bump the version in [`VERSION`](VERSION) (`X.Y.Z`).
2. Add a dated release section `## [X.Y.Z] - YYYY-MM-DD` to [`CHANGELOG.md`](CHANGELOG.md) summarizing all user-facing features, fixes, and upgrade notes (no `TODO`/`TBD` placeholders).
3. Build release artifacts explicitly (`build.ps1` automatically validates `CHANGELOG.md` before packaging):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode All
   .\dist\SongYun-Setup-Online-vX.Y.Z.exe --verify-payload
   powershell -ExecutionPolicy Bypass -File .\scripts\extract-release-notes.ps1 -Version X.Y.Z -ShaSumsPath .\dist\SHA256SUMS.txt
   ```
4. Tag and push `vX.Y.Z` to trigger `.github/workflows/release.yml`, which attaches the installers, `SHA256SUMS.txt`, provenance attestations, and the extracted changelog notes to the GitHub Release.

## License

All contributions are licensed under the GNU General Public License v3.0 (`LICENSE`).
