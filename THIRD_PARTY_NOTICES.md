# Third-Party Notices & Attributions

**松韵输入套件 (SongYun)** is distributed under the GNU General Public License v3.0 ([`LICENSE`](LICENSE)).  
This suite integrates and distributes works from the open-source RIME community. Full license terms and modification notices for each component follow below.

---

## 1. Weasel (小狼毫)

- **Repository**: https://github.com/rime/weasel
- **Author / Project**: Rime Input Method Engine / Weasel Contributors
- **License**: GNU General Public License v3.0 (GPL-3.0) — https://github.com/rime/weasel/blob/master/LICENSE.txt
- **Usage & Redistribution**:
  - The offline installer bundles an **unmodified** official Weasel installer binary (`weasel-*-installer.exe`), and the online installer downloads the official release directly from `rime/weasel`.
  - Upstream Weasel itself includes third-party libraries (such as librime, Boost, OpenCC, LevelDB, marisa-trie, yaml-cpp, lua, etc.) under their respective permissive/GPL-compatible licenses as documented in the upstream `rime/weasel` repository.

---

## 2. 雾凇拼音 (rime-ice)

- **Repository**: https://github.com/iDvel/rime-ice
- **Author**: iDvel & Contributors
- **License**: GNU General Public License v3.0 (GPL-3.0) — https://github.com/iDvel/rime-ice/blob/main/LICENSE
- **Notice of Modifications** *(per GPL-3.0 Section 5)*:
  - To provide a focused, fast Windows full-pinyin runtime, the SongYun build and setup pipeline prunes upstream non-full-pinyin schemas (`double_pinyin*.schema.yaml`, `t9*.schema.yaml`, `squirrel.yaml`, `others/`, platform-unrelated dictionaries such as `en_dicts/cn_en_flypy.txt`, and `lua/debuger.lua` / `lua/t9_preedit.lua` / `lua/cold_word_drop/`).
  - Generated Lua wrapper modules (`UserData/lua/suite_*.lua`) are added by `ConfigGenerator` (`src/Shared/Core/ConfigGenerator.Lua.cs`) to expose fast C++ short-circuiting and UI-configurable quick tools while delegating core logic cleanly to `rime-ice` Lua modules (`date_translator`, `lunar`, `number_translator`, `calculator`, `uuid`, `unicode`, `select_character`, `autocap_filter`, `v_filter`, `pin_cand_filter`, `long_word_filter`, `reduce_english_filter`, `search`, etc.).
  - Declarative configuration overrides are generated in `default.custom.yaml`, `rime_ice.custom.yaml`, `rime_ice_slim.dict.yaml` (when streamlined vocabulary mode is selected), and `weasel.custom.yaml`.

---

## 3. 万象中文语言语法模型 (Wanxiang LTS Grammar Model)

- **Repositories**:
  - https://github.com/amzxyz/RIME-LMDG
  - https://github.com/amzxyz/rime-wanxiang-data
- **Author**: `amzxyz`
- **License**: Creative Commons Attribution 4.0 International (CC BY 4.0) — https://creativecommons.org/licenses/by/4.0/
- **Required Attribution & Redistribution Statement**:
  - Model artifact: `wanxiang-lts-zh-hans.gram` by **amzxyz**.
  - **No modifications made**: The distributed `wanxiang-lts-zh-hans.gram` binary model file is redistributed **verbatim and unmodified** from upstream releases (downloaded from `amzxyz/rime-wanxiang-data` / `amzxyz/RIME-LMDG`, verified via asset digest when available).
  - **No endorsement**: Inclusion or redistribution of this model does not imply that `amzxyz` endorses or sponsors 松韵输入套件 (SongYun).

---

## 4. SongYun Original Artwork & Companion Resources

- **Work**: Original SongYun application icon (`src/Assets/RimeManager.ico`, `src/Assets/RimeSetup.ico`, `src/Assets/RimeBrandMark.png`) and desktop companion sprite sheets (`src/Assets/PetStrip3A.png`, `PetStrip3B.png`, `PetFest3A.png`, `PetFest3B.png`).
- **Copyright**: Copyright (c) 2026 smileyxy
- **License**: GNU General Public License v3.0 (GPL-3.0)

---

## 5. Non-Affiliation & Trademark Notice

松韵输入套件 (SongYun) is an independent community-maintained Windows suite and is **not** an official release of, nor affiliated with or endorsed by, the RIME / Weasel authors, `iDvel/rime-ice`, `amzxyz`, Apple Inc., or Tencent / WeChat. Any visual theme palette inspired by common desktop aesthetics is an independent color scheme definition without external brand claims or affiliation.
