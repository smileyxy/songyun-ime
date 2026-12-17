## Summary

<!-- Describe what this PR changes and why -->

## Verification Checklist

- [ ] Built cleanly with `build.ps1` (C# 5.0 compatible, zero C++ `/W3` warnings)
- [ ] `RimeManager.exe --self-test` passes (exit 0)
- [ ] `RimeCompanion.exe --self-test` passes (exit 0)
- [ ] Setup `--verify-payload` passes (exit 0)
- [ ] `scripts\check-repo-hygiene.ps1` passes (`HYGIENE_PASS`)
- [ ] Existing `state.json` / `custom_phrase.txt` backward compatibility preserved
