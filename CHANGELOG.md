# 版本与发布记录 (Changelog)

本项目遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 与 [语义化版本 (SemVer)](https://semver.org/lang/zh-CN/) 维护每个正式发行版本。

## [1.0.0] - 2026-12-17

**松韵输入套件 (SongYun) v1.0.0 正式首发！** 面向 Windows 10 / 11 的开箱即用现代 RIME 输入体验，一站式集成小狼毫引擎、雾凇拼音词库与万象 LTS 语法模型，全程零遥测、零商业捆绑，遵循 GNU GPL-3.0 协议开源。

### 首发核心能力
- **开箱即用引擎与词库模型**：集成小狼毫 (Weasel)、`rime-ice` 雾凇全拼方案与万象 LTS 中文语法模型 (`wanxiang-lts-zh-hans.gram`)，支持安装前联网拉取最新上游版本及镜像回退，统一收拢部署于独立目录（默认 `D:\Program Files\Rime\`，无 D 盘时自动切换至 `C:\Program Files\Rime\`），覆盖安装保留个人词库与配置，支持零残留一键卸载。
- **可视化配置中心 (`RimeManager.exe`)**：提供「总览与更新」「性能方案」「外观样式」「按键与应用」「快捷工具」「多端同步」「维护与卸载」全流程图形化控制台。
- **4 档性能预设与引擎调优**：内置「流畅跟手（默认）」「极速响应」「精准整句」「极简省内存」4 套方案，支持分应用默认英文白名单、引擎服务优先级调优与内存热启动预热。
- **7 套原生美学皮肤与所见即所得实时预览**：内置晴空磨砂、通透浅玻、深墨黑、暖石松绿、蜜桃奶芙、紫霞鸢尾、翠影清绿，支持 Windows 浅/深色自动适配、柔光悬停、横竖排、字号/圆角/阴影/边距精细调节与 Emoji 防抖。
- **原生轻量桌面助手 (`RimeCompanion.exe`)**：基于 Win32 / C++17 / Direct2D 实现，极低内存常驻；支持「托盘与热键（默认）」与「白霜」「拾光」桌面小狼互动形态、皮肤配色同步、12 大节庆换装彩蛋与 `Ctrl+Alt+R` 不抢焦点快捷面板。
- **自定义短语与多端词库同步**：内置 `custom_phrase.txt` 可视化编辑器与常用离线工具；支持 iCloud Drive（适配 iOS Rime）、常见云盘目录与 WebDAV 定时自动同步，以及一键脱敏便携配置备份与恢复。

### 安装包选择指南

| 安装包文件名 | 适用场景 | 体积 | 说明 |
| --- | --- | --- | --- |
| `SongYun-Setup-Online-v1.0.0.exe` | 常规联网环境（推荐） | ~15 MB | 轻量化安装器，安装时自动拉取最新小狼毫、雾凇词库与万象模型并校验 SHA256 |
| `SongYun-Setup-Offline-v1.0.0.exe` | 离线 / 内网 / 批量部署 | ~408 MB | 内置完整小狼毫、裁剪后雾凇运行时与万象 LTS 模型，断网即可完成全量部署 |
| `SongYun-Package-v1.0.0.zip` | 归档与源码复用 | ~414 MB | 包含离线安装包、校验清单、使用说明、开源协议、构建脚本与完整源码 |
| `SHA256SUMS.txt` | 完整性校验 | < 1 KB | 全部发行安装包 SHA256 哈希清单（同步提供 GitHub SLSA Build Provenance 构建溯源证明） |

### 环境要求与开源许可
- 系统支持：Windows 10 / Windows 11 (x64)。首次运行若触发 Windows SmartScreen 未知发布者提示，可先核对下方 SHA256 校验和或使用 `gh attestation verify` 验证官方构建溯源。
- 开源协议：遵循 GNU GPL-3.0 协议开源，上游项目署名与合规声明详见仓库 [`LICENSE`](LICENSE) 与 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)。
