<div align="center">

<img src="docs/images/logo.png" alt="松韵输入套件 SongYun Logo" width="96" height="96" />

# 松韵输入套件 · SongYun

**开箱即用的 Windows 现代拼音输入体验 —— 集成 RIME 小狼毫引擎、雾凇拼音词库与万象 LTS 语法模型**

[![License: GPL-3.0](https://img.shields.io/badge/License-GPL--3.0-0F7A52.svg)](LICENSE)
[![Platform: Windows 10 / 11](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-007AFF.svg)](https://github.com/smileyxy/songyun-ime/releases)
[![Release: v1.4.0](https://img.shields.io/badge/Release-v1.4.0-191C1A.svg)](https://github.com/smileyxy/songyun-ime/releases/tag/v1.4.0)
[![Telemetry: Zero](https://img.shields.io/badge/Telemetry-Zero-16A36A.svg)](#隐私与网络透明声明)

[下载安装包](https://github.com/smileyxy/songyun-ime/releases) · [功能亮点](#核心特性) · [安全校验](#下载安装与完整性校验) · [源码构建](#从源码构建与自动化自检) · [开源协议与致谢](#开源协议与上游致谢)

<br/>

<img src="docs/images/manager-style.png" alt="松韵配置中心外观样式预览" width="760" />

</div>

---

## 为什么选择松韵？

原生 RIME（小狼毫）灵活强大，但新装配置成本高：需要手动下载引擎、配置雾凇拼音、放置 360+ MB 语法模型、编写 YAML，并自行调优长句响应与候选栏外观。**松韵输入套件 (SongYun)** 将这些最佳实践整合为一站式图形化套件，同时保持底层 RIME 配置文件完全标准、透明。

| 维度 | 官方小狼毫 (Weasel) | 纯手工配雾凇拼音 | **松韵输入套件 (SongYun)** |
| --- | --- | --- | --- |
| **词库与语法模型** | 基础朙月拼音，需手动扩充 | 需自行下载与裁剪 | **雾凇全拼 + 万象 LTS 语法模型开箱即用，支持按需装卸** |
| **安装与路径管理** | 默认安装至系统目录 | 需手动配置 `RimeUserDir` | **支持词库独立存放与无损迁移，覆盖安装自动识别原路径** |
| **外观与视觉体验** | 手写 `weasel.custom.yaml` | 手工调整配色与边距 | **7 套现代主题 + 实时预览（字号/圆角/阴影/边距），支持深浅色跟随** |
| **响应速度与排序** | 默认调度 | 需自行排查长句卡顿与候选排序 | **4 档性能预设 + 长句连打优化 + Emoji 智能后置** |
| **按键与桌面效率** | 手写 `key_binder` / `editor` | 无桌面集成面板 | **常用快捷键可视化定制（默认 `Ctrl+D` 删词）+ 原生 C++17 快捷助手** |
| **同步、升级与卸载** | 手写 `installation.yaml` | 卸载易留配置残留 | **iCloud / 云盘 / WebDAV 自动同步 + 一键原地升级 + 零残留卸载** |

---

## 核心特性

### 1. 极简安装向导（在线轻量版 / 离线完整版）
- 提供 **在线安装版（约 15 MB）** 与 **离线完整版（约 408 MB）** 两种形态，按需选择。
- 安装前即可预览候选栏皮肤、自由勾选是否预装 **万象 LTS 语法模型**，并独立指定 `UserData` 个人词库目录与多端同步路径。
- 覆盖安装自动识别已有目录并完整保留个人词库、自造短语与配置偏好；安装后亦可在配置中心按需补装、移除模型或一键无损迁移词库目录。

<div align="center">
<img src="docs/images/installer-preview.png" alt="松韵输入套件安装向导" width="680" />
</div>

### 2. 7 套现代皮肤与实时调优
- 内置 **晴空磨砂**、**通透浅玻**、**深墨黑**、**暖石松绿**、**蜜桃奶芙**、**紫霞鸢尾**、**翠影清绿** 7 套皮肤，支持自动跟随 Windows 浅/深色模式。
- 实时调节横竖排、候选数量（5/7/9）、序号样式、悬停效果、字号、圆角、阴影、边距与内嵌拼音；Emoji 候选默认温和后置，不抢占高频汉字首位。

### 3. 4 档性能预设与模型管理
- **流畅跟手（默认）**：保留完整词库与语义整句，优化长句连打延迟，兼顾跟手度与准确率。
- **极速响应**：精简复杂规则，最大化降低按键延迟，适合高速盲打。
- **精准整句**：加深上下文与搭配搜索深度，适合大段长句输入。
- **极简省内存**：精简插件与大型语言模型，显著降低内存占用，适配轻量及老旧设备。
- 支持安装后通过独立控制卡片一键下载部署、开关切换或卸载 **万象语义模型**。

### 4. 常用快捷键自定义与分应用默认英文
- **候选词删除默认设为 `Ctrl+D`**：仅在候选框出现时生效，平时输入或操作浏览器/编辑器自动透传；原生 `Ctrl+Delete` 默认屏蔽，避免误操作。
- 可视化定制删除候选词、快捷面板、翻页、以词定字、简繁与标点切换、方案选单等常用快捷键，支持一键恢复默认并与桌面助手联动。
- 支持按应用组一键开启或点选当前运行窗口加入 **自动默认英文** 白名单。

<div align="center">
<img src="docs/images/manager-keys.png" alt="常用快捷键自定义与分应用默认英文" width="720" />
</div>

### 5. 可视化自定义短语与内置离线工具
- 内置 `custom_phrase.txt` 图形化编辑器：支持快速新增、搜索过滤、置顶/靠前排序及编码冲突提示。
- 内置离线工具：`rq`（日期）、`sj`（时间）、`xq`（星期）、`nl`（农历）、`R`（大写金额）、`cC`（计算器）、`uuid`（UUID 生成）、`U`（Unicode），支持独立开关与触发词定制。

<div align="center">
<img src="docs/images/manager-phrases.png" alt="自定义短语可视化编辑器" width="720" />
</div>

### 6. 原生 C++17 快捷助手与桌面萌宠
- 独立的轻量原生桌面助手 `RimeCompanion.exe`（低内存常驻，全屏与锁屏自动隐身休眠）。
- 按 **默认 `Ctrl+Alt+R`（支持自定义）** 或点击托盘/桌面助手即可呼出不抢焦点的快捷面板，一键输入各类符号或切换简繁、标点与同步。
- 提供「白霜」与「拾光」双形象可拖拽桌宠，支持皮肤配色同步、变装衣橱与 12 大节庆自动换装彩蛋。
- 内置 **新版本静默提醒**（可独立关闭）：每 24 小时空闲后台检查新版，有更新时通过桌宠轻量气泡与快捷面板顶部横幅温柔提示，支持直达升级或忽略当前版本。

<div align="center">
<img src="docs/images/manager-assistant.png" alt="桌面助手与新版本提醒设置" width="720" />
<br/><br/>
<img src="docs/images/companion-showcase.png" alt="原生 C++17 Direct2D 桌面小狼与快捷助手面板" width="720" />
</div>

### 7. 多端同步、极速原地升级与便携备份
- 支持 **iCloud Drive（适配 iOS Rime 客户端）**、OneDrive、Google 云盘、阿里云盘、自定义本地目录及 **WebDAV**（凭据经本机 Windows DPAPI 加密存储），可按小时间隔、每天或每周定时自动双向合库，并保留最近同步结果明细。
- **配置中心一键原地升级**：仅拉取约 15 MB 增量在线包完成摘要与载荷双重校验并原地更新，免重下引擎与 366 MB 模型，自动保留词库与所有偏好。
- 支持一键导出自动剔除密码与本机绝对路径的 **脱敏便携配置备份**，换机快速还原。

<div align="center">
<img src="docs/images/manager-sync.png" alt="多端同步与 WebDAV 设置" width="720" />
</div>

---

## 下载安装与完整性校验

前往 **[GitHub Releases](https://github.com/smileyxy/songyun-ime/releases)** 下载对应安装包：

| 安装包文件名 | 适用场景 | 体积 | 说明 |
| --- | --- | --- | --- |
| `SongYun-Setup-Online-v1.4.0.exe` | 常规联网环境 / 覆盖升级（默认） | ~15 MB | 轻量化安装器，支持全新/覆盖安装及配置中心内一键原地升级 |
| `SongYun-Setup-Offline-v1.4.0.exe` | 离线/内网/快速重复部署 | ~408 MB | 内置完整小狼毫、裁剪后雾凇运行时与万象 LTS 模型，断网即可完成部署 |
| `SongYun-Package-v1.4.0.zip` | 归档与源码复用 | ~414 MB | 包含离线安装包、校验清单、使用说明、协议文件、构建脚本与完整源码 |

### 静默安装参数

```powershell
# 静默安装到指定目录（/D= 必须为最后一个参数且路径不要带引号）
.\SongYun-Setup-Offline-v1.4.0.exe /S /D=D:\Program Files\Rime
```

### 关于 Windows SmartScreen 与哈希校验

由于本开源项目暂未使用付费商业 EV 代码签名证书，首次运行可执行文件时 Windows Defender SmartScreen 可能弹出「未知发布者」提示。建议在运行前通过 PowerShell 核对发行页发布的 `SHA256SUMS.txt`：

```powershell
Get-FileHash .\SongYun-Setup-Online-v1.4.0.exe -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

同时，GitHub Actions 在每次正式发布时均会自动生成 SLSA Build Provenance（`actions/attest-build-provenance`）构建溯源证明，可在 GitHub Release 或通过 `gh attestation verify` 验证二进制确由本仓库源码在官方 Runner 上直接编译产出。

---

## 隐私与网络透明声明

**松韵输入套件承诺零遥测、零统计上报、零后台静默上传个人输入习惯。**

仅在您主动使用安装、更新、WebDAV 同步，或在启用桌面助手「新版本静默提醒」后处于桌面空闲状态时，程序才会发起以下明确列出的外部网络请求：

| 目标域名 | 触发时机 | 用途 |
| --- | --- | --- |
| `api.github.com` | 检查更新 / 定时更新 / 在线安装 / 桌面助手 24 小时空闲静默检查（可在「桌面助手 → 新版本静默提醒」关闭） | 查询 `rime/weasel`、`iDvel/rime-ice`、`amzxyz/rime-wanxiang-data` 与 `smileyxy/songyun-ime` 最新版本元数据及文件摘要 |
| `github.com` / `objects.githubusercontent.com` | 执行安装或升级组件时 | 下载官方 Release 安装包、雾凇词库归档与万象语法模型 |
| `ghfast.top` / `gh-proxy.com`（可选） | 在下载线路选择「自动优选」且直连 GitHub 受阻时 | 备用加速代理；可在配置中心随时切换为「官方直连」或自定义镜像 |
| 用户自行配置的 WebDAV 地址 | 仅当用户手动启用 WebDAV 同步时 | 同步用户 `*.userdb.txt` 个人词库快照（密码经 Windows DPAPI 加密存储在本地 `state.json`） |

所有本地个人词库、输入记录与自造短语均仅存储于您选择的安装根目录（`UserData\`）或您亲自指定的同步位置。

---

## 从源码构建与自动化自检

### 环境要求
- Windows 10 / Windows 11（x64）
- .NET Framework 4.x（系统自带 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）
- Visual Studio 2022 Build Tools（C++ 桌面开发工具链，用于编译原生 Direct2D `RimeCompanion.exe`）

### 构建命令

> 日常开发与本地热部署请使用默认的 `-Mode Dev`；仅在正式发布版本且完善 `CHANGELOG.md` 发布说明后，再显式执行 `-Mode Online` 或 `-Mode All` 生成 `dist\` 发行安装包。

```powershell
# 日常开发编译（默认模式：仅生成 build\RimeManager.exe、RimeCompanion.exe、SetupStub.exe）
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode Dev

# 正式发布：构建全部发行物（需 CHANGELOG.md 已包含当前 VERSION 对应说明）
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode All

# 正式发布：仅构建轻量化在线安装版（约 15 秒，不下载 400 MB 上游离线包）
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Mode Online
```

### 运行零副作用自动化自检

```powershell
# 1. 仓库卫生与隐私元数据自检
powershell -ExecutionPolicy Bypass -File .\scripts\check-repo-hygiene.ps1

# 2. 发版版本号规则与更新日志校验
powershell -ExecutionPolicy Bypass -File .\scripts\check-release-version.ps1

# 3. 原生 C++ 桌面助手与配置中心单元测试（零系统修改）
.\build\RimeCompanion.exe --self-test
.\build\RimeManager.exe --self-test selftest.txt

# 4. 安装包内嵌 Payload 与 YAML 生成校验（零系统修改）
.\dist\SongYun-Setup-Online-v1.4.0.exe --verify-payload verify-online.txt
.\dist\SongYun-Setup-Offline-v1.4.0.exe --verify-payload verify-offline.txt
```

---

## 常见问题 (FAQ)

<details>
<summary><b>1. 我已经安装过小狼毫或旧版配置，覆盖安装或一键升级会丢失个人词库和配置吗？</b></summary>

不会。安装向导、配置中心原地升级器以及自动更新器在部署前均会先识别并保留您原有的 `Manager\state.json`、`UserData\custom_phrase.txt`、`installation.yaml` 以及所有个人自造词数据库（`*.userdb/`），仅更新引擎内核与基础词库文件。
</details>

<details>
<summary><b>2. 在线安装版与离线完整版安装完成后的功能有区别吗？</b></summary>

完全一致。区别仅在于安装包体积：离线完整版预先封装了 `weasel-*-installer.exe`、裁剪后 `rime-ice` 与 `wanxiang-lts-zh-hans.gram`（约 408 MB），在线安装版则在安装阶段联网拉取并校验同一套组件（仅约 15 MB）。
</details>

<details>
<summary><b>3. 执行「零残留彻底卸载」会删除我的 iCloud / 网盘 / WebDAV 同步文件夹吗？</b></summary>

绝不会。卸载器仅负责注销 Windows TSF 输入法服务、清除计划任务/注册表/开始菜单快捷方式以及安装根目录（可先一键备份个人习惯到桌面），任何外部云同步目录或远端 WebDAV 文件均保持原样不动。
</details>

<details>
<summary><b>4. 如何从其他开源 RIME 配置迁移或还原？</b></summary>

如果其他设备也通过 `iCloud` 或云盘同步了 RIME 的 `sync_dir`，只需在「多端同步」页面绑定同一同步目录（注意每台设备保持不同的设备标识 `installation_id`），点击「立即同步词库」即可自动双向合并个人词库。
</details>

---

## 开源协议与上游致谢

- 本项目整体以 **[GNU General Public License v3.0 (GPL-3.0)](LICENSE)** 协议开源发布。
- 完整第三方开源许可证、修改披露与声明请参阅 **[`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)**。

特别致谢以下开源项目与作者的长期贡献：

1. **[Weasel (小狼毫)](https://github.com/rime/weasel)** (`rime/weasel`) — **GNU GPL-3.0**  
   提供高质量 Windows TSF / IMM 输入法核心框架（本套件原样集成官方稳定版本，未修改上游核心二进制）。
2. **[雾凇拼音 (rime-ice)](https://github.com/iDvel/rime-ice)** (`iDvel/rime-ice`) — **GNU GPL-3.0**  
   提供精致全面的中文词库与 Lua 工具生态（本套件按 Windows 全拼场景裁剪无关方案，并添加 `UserData/lua/suite_*.lua` 及 `.custom.yaml` 调优配置）。
3. **[万象中文语言语法模型](https://github.com/amzxyz/rime-wanxiang-data)** ([`amzxyz/RIME-LMDG`](https://github.com/amzxyz/RIME-LMDG) / [`amzxyz/rime-wanxiang-data`](https://github.com/amzxyz/rime-wanxiang-data)) — **CC BY 4.0**  
   模型文件 `wanxiang-lts-zh-hans.gram` 由 **`amzxyz`** 创作并基于 [Creative Commons Attribution 4.0 International (CC BY 4.0)](https://creativecommons.org/licenses/by/4.0/) 授权分发；本套件分发之 `.gram` 模型文件**未经任何修改**，且此分发不代表原作者对本套件的背书或认可。

> [!NOTE]
> **非官方发行声明**：松韵输入套件 (`SongYun`) 为独立社区维护的集成开源项目，与 RIME / Weasel 官方团队、`iDvel` 及 `amzxyz` 等上游项目作者均无从属、合作或官方背书关系。
