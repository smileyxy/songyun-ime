using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal sealed class InstallerForm : Form
    {
        private const int WM_DPICHANGED = 0x02E0;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct NATIVE_RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private bool _inDpiChange = false;
        private string _themeMode = "auto";
        private ThemePalette _palette = ThemePalette.Resolve("auto");
        private UserPreferenceChangedEventHandler _userPrefHandler;

        private readonly Panel _headerBar;
        private readonly Panel _brandMark;
        private readonly Label _lblHero;
        private readonly Label _lblManifestInfo;
        private readonly ModernSegmented _segUiTheme;

        private readonly Panel _bodyScroll;
        private readonly ModernCard _cardSetup;
        private readonly ModernButton _btnCollapsePath;
        private readonly ModernInputBox _txtInstallRoot;
        private readonly ModernButton _btnBrowseRoot;
        private readonly Label _lblSubDirs;
        private readonly Label _lblCustomUserDataTitle;
        private readonly ModernToggle _chkCustomUserData;
        private readonly ModernInputBox _txtCustomUserData;
        private readonly ModernButton _btnBrowseUserData;
        private readonly Label _lblInstallGrammarTitle;
        private readonly ModernToggle _chkInstallGrammar;
        private readonly Label _lblOnlineTitle;
        private readonly ModernToggle _chkOnlineLatest;
        private readonly Label _lblWeeklyTitle;
        private readonly ModernToggle _chkWeeklyAutoUpdate;

        private readonly ModernCard _cardSkin;
        private readonly ModernSkinChip[] _skinChips;
        private readonly Label _lblSkinUpgradeHint;
        private readonly LiveCandidatePreview _preview;
        private string _selectedSkinId = "apple_sequoia";

        private readonly ModernCard _cardCompanion;
        private readonly ModernButton _btnCollapseCompanion;
        private readonly ModernCompanionCard[] _companionCards;
        private readonly PetPreviewBox _petPreview;
        private readonly Label _lblCompanionTitle;
        private readonly Label _lblCompanionDesc;
        private readonly ModernButton _btnPreviewPetAct;
        private readonly Label _lblCompanionAutoTitle;
        private readonly ModernToggle _chkCompanionAutoStart;

        private readonly ModernCard _cardCompanionSummary;
        private readonly PetPreviewBox _petMiniBadge;
        private readonly Label _lblCompanionSumText;
        private readonly ModernButton _btnExpandCompanion;

        private string _selectedCompanionMode = "tray";
        private string _selectedPetSkin = "3a";
        private bool _companionAutoStart = true;
        private bool _companionUserChanged = false;

        private readonly ModernCard _cardPathSummary;
        private readonly Label _lblPathSumTitle;
        private readonly Label _lblPathSumDetail;
        private readonly ModernButton _btnExpandPath;

        private readonly ModernCard _cardSkinSummary;
        private readonly Panel _pnlMiniSwatch;
        private readonly Label _lblSkinSumText;
        private readonly ModernButton _btnExpandSkin;

        private readonly ModernCard _cardSync;
        private readonly ModernSelect _cmbSyncPreset;
        private readonly ModernInputBox _txtCustomSyncDir;
        private readonly ModernButton _btnBrowseSync;

        private readonly ModernCard _cardLog;
        private readonly Panel _pnlStepStrip;
        private readonly ModernProgressBar _progressBar;
        private readonly Label _lblStatus;
        private readonly TextBox _txtLog;
        private string _viewMode = "skin";
        private int _installPercent = 0;

        private readonly Panel _footerBar;
        private readonly ModernButton _btnInstall;
        private readonly ModernButton _btnBackToConfig;
        private readonly ModernToggle _chkLaunchManager;
        private readonly Label _lblLaunch;

        private readonly List<CloudTarget> _clouds;
        private readonly ExistingInstallationInfo _detectedExisting;
        private string _installedManagerExe = "";
        private volatile bool _isInstalling = false;
        private bool _isOnlineInstaller = false;
        private bool _suppressEvents = false;
        private bool _isLayingOut = false;
        private bool _skinUserChanged = false;
        private bool _syncUserChanged = false;
        private string _existingSyncMode = "";

        public InstallerForm() : this(null, false)
        {
        }

        internal InstallerForm(ExistingInstallationInfo overrideExisting, bool skipHostProbe)
        {
            _detectedExisting = skipHostProbe ? overrideExisting : SystemIntegration.DetectExistingSongYunInstallation();
            SuspendLayout();
            Text = ProductIdentity.SetupTitleZh;
            ClientSize = new Size(740, 628);
            MinimumSize = new Size(680, 560);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AttachOwnIcon();

            HandleCreated += delegate
            {
                DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark);
            };

            _headerBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                Tag = "window",
                BackColor = _palette.WindowBg
            };
            _headerBar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (var pen = new Pen(_palette.Hairline, 1f))
                {
                    pe.Graphics.DrawLine(pen, 0, _headerBar.Height - 1, _headerBar.Width, _headerBar.Height - 1);
                }
            };

            _brandMark = new Panel
            {
                Location = new Point(20, 11),
                Size = new Size(38, 38),
                BackColor = Color.Transparent
            };
            _brandMark.Paint += delegate(object s, PaintEventArgs pe)
            {
                UiDraw.PaintSetupBrandMark(pe.Graphics, _brandMark.ClientRectangle, _palette, Font);
            };

            _lblHero = new Label
            {
                Text = ProductIdentity.SetupHeroZh,
                Font = new Font("Microsoft YaHei UI", 12.2f, FontStyle.Bold),
                Location = new Point(66, 9),
                Size = new Size(480, 24),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _lblManifestInfo = new Label
            {
                Text = "正在读取内置离线快照信息...",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Location = new Point(66, 34),
                Size = new Size(490, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _segUiTheme = new ModernSegmented
            {
                Items = new string[] { "浅色", "深色", "自动" },
                SelectedIndex = 2,
                Location = new Point(574, 17),
                Size = new Size(154, 26)
            };
            _segUiTheme.SelectedIndexChanged += delegate
            {
                if (_suppressEvents) return;
                string mode = _segUiTheme.SelectedIndex == 0 ? "light" : (_segUiTheme.SelectedIndex == 1 ? "dark" : "auto");
                ApplyUiThemeMode(mode);
            };

            _headerBar.Controls.AddRange(new Control[] { _brandMark, _lblHero, _lblManifestInfo, _segUiTheme });

            _bodyScroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Tag = "window",
                BackColor = _palette.WindowBg
            };

            // Card 1: Install path & update options
            _cardSetup = new ModernCard
            {
                HeaderTitle = "安装位置与更新策略",
                Location = new Point(18, 70),
                Size = new Size(704, 164),
                Visible = false
            };

            _btnCollapsePath = new ModernButton
            {
                Text = "收起并回皮肤 ▴",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(566, 5),
                Size = new Size(124, 25)
            };
            _btnCollapsePath.Click += delegate
            {
                if (!_isInstalling) SetViewMode("skin");
            };

            _txtInstallRoot = new ModernInputBox
            {
                Location = new Point(14, 44),
                Size = new Size(580, 28),
                Text = SystemIntegration.GetDefaultInstallRoot(),
                PlaceholderText = "可直接输入/粘贴安装目录（支持隐藏目录与 %LocalAppData%），或点「更改目录...」"
            };
            _txtInstallRoot.TextChanged += delegate
            {
                UpdateSubdirPreview();
                UpdatePathSummaryText();
                UpdateExistingInstallIndicators();
            };

            _btnBrowseRoot = new ModernButton
            {
                Text = "更改目录...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(608, 44),
                Size = new Size(90, 28)
            };
            _btnBrowseRoot.Click += delegate
            {
                string picked;
                if (ModernFolderPicker.TryPickFolder(this, "选择安装根目录（可直接输入或粘贴隐藏目录路径）", _txtInstallRoot.Text, out picked))
                {
                    string sel = picked.Trim();
                    string trimmed = sel.TrimEnd('\\');
                    string baseForCombine = (trimmed.Length == 2 && trimmed[1] == ':') ? (trimmed + "\\") : trimmed;
                    bool isExistingSongYun = File.Exists(Path.Combine(baseForCombine, "Manager", "state.json")) ||
                                             File.Exists(Path.Combine(baseForCombine, "Manager", "RimeManager.exe"));
                    bool isEmptyDir = false;
                    try { isEmptyDir = Directory.Exists(baseForCombine) && Directory.GetFileSystemEntries(baseForCombine).Length == 0; } catch { }
                    if (!trimmed.EndsWith("\\Rime", StringComparison.OrdinalIgnoreCase) && !isExistingSongYun && !isEmptyDir)
                    {
                        sel = Path.Combine(baseForCombine, "Rime");
                    }
                    else
                    {
                        sel = (trimmed.Length == 2 && trimmed[1] == ':') ? (trimmed + "\\") : trimmed;
                    }
                    _txtInstallRoot.Text = sel;
                }
            };

            _lblSubDirs = new Label
            {
                Location = new Point(14, 68),
                Size = new Size(684, 18),
                Tag = "muted",
                AutoEllipsis = true,
                Font = UiDraw.CreateMonoFont(8.1f, FontStyle.Regular),
                BackColor = Color.Transparent
            };

            _lblCustomUserDataTitle = new Label
            {
                Text = "独立指定词库与模型数据目录（UserData，默认跟随安装根目录）",
                Location = new Point(14, 96),
                Size = new Size(630, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkCustomUserData = new ModernToggle
            {
                Checked = false,
                Location = new Point(658, 96),
                Size = new Size(40, 22)
            };
            _lblCustomUserDataTitle.Click += delegate
            {
                if (_chkCustomUserData.Enabled) _chkCustomUserData.Checked = !_chkCustomUserData.Checked;
            };

            _txtCustomUserData = new ModernInputBox
            {
                Location = new Point(14, 122),
                Size = new Size(580, 28),
                Text = "",
                PlaceholderText = "可直接输入/粘贴独立词库路径（支持隐藏目录与 %AppData%），或点「更改目录...」",
                Visible = false
            };
            _txtCustomUserData.TextChanged += delegate
            {
                UpdateSubdirPreview();
                UpdatePathSummaryText();
            };

            _btnBrowseUserData = new ModernButton
            {
                Text = "更改目录...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(608, 122),
                Size = new Size(90, 28),
                Visible = false
            };
            _btnBrowseUserData.Click += delegate
            {
                string picked;
                if (ModernFolderPicker.TryPickFolder(this, "选择独立词库与模型数据目录（可直接输入或粘贴隐藏目录路径）", _txtCustomUserData.Text, out picked))
                {
                    _txtCustomUserData.Text = SystemIntegration.NormalizePickedUserDataDir(picked);
                }
            };

            _chkCustomUserData.CheckedChanged += delegate
            {
                bool showSplit = _chkCustomUserData.Checked;
                if (_txtCustomUserData != null) _txtCustomUserData.Visible = showSplit;
                if (_btnBrowseUserData != null) _btnBrowseUserData.Visible = showSplit;
                UpdateSubdirPreview();
                UpdatePathSummaryText();
                LayoutContent();
            };

            _lblInstallGrammarTitle = new Label
            {
                Text = "安装万象 LTS 语法模型（约 366 MB，可后续在配置中心补装或移除）",
                Location = new Point(14, 122),
                Size = new Size(630, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkInstallGrammar = new ModernToggle
            {
                Checked = true,
                Location = new Point(658, 122),
                Size = new Size(40, 22)
            };
            _chkInstallGrammar.CheckedChanged += delegate
            {
                UpdateGrammarOptionLabels();
                UpdatePathSummaryText();
            };
            _lblInstallGrammarTitle.Click += delegate
            {
                if (_chkInstallGrammar.Enabled) _chkInstallGrammar.Checked = !_chkInstallGrammar.Checked;
            };

            _lblOnlineTitle = new Label
            {
                Text = "安装前联网检查最新版词库与模型（断网或超时自动切换至内置离线快照）",
                Location = new Point(14, 148),
                Size = new Size(630, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkOnlineLatest = new ModernToggle
            {
                Checked = true,
                Location = new Point(658, 148),
                Size = new Size(40, 22)
            };
            _chkOnlineLatest.CheckedChanged += delegate { UpdatePathSummaryText(); };
            _lblOnlineTitle.Click += delegate
            {
                if (_chkOnlineLatest.Enabled) _chkOnlineLatest.Checked = !_chkOnlineLatest.Checked;
            };

            _lblWeeklyTitle = new Label
            {
                Text = "启用每周自动静默增量更新雾凇词库与万象模型（可在配置中心随时开关）",
                Location = new Point(14, 174),
                Size = new Size(630, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkWeeklyAutoUpdate = new ModernToggle
            {
                Checked = true,
                Location = new Point(658, 174),
                Size = new Size(40, 22)
            };
            _chkWeeklyAutoUpdate.CheckedChanged += delegate { UpdatePathSummaryText(); };
            _lblWeeklyTitle.Click += delegate
            {
                if (_chkWeeklyAutoUpdate.Enabled) _chkWeeklyAutoUpdate.Checked = !_chkWeeklyAutoUpdate.Checked;
            };

            _cardSetup.Controls.AddRange(new Control[]
            {
                _btnCollapsePath, _txtInstallRoot, _btnBrowseRoot, _lblSubDirs,
                _lblCustomUserDataTitle, _chkCustomUserData, _txtCustomUserData, _btnBrowseUserData,
                _lblInstallGrammarTitle, _chkInstallGrammar,
                _lblOnlineTitle, _chkOnlineLatest, _lblWeeklyTitle, _chkWeeklyAutoUpdate
            });
            _cardSetup.AddDividerAfter(_lblSubDirs);

            // Card 2: Initial candidate bar skin selector + compact live preview
            _cardSkin = new ModernCard
            {
                HeaderTitle = "初始候选栏皮肤（可点击实时预览效果）",
                Location = new Point(18, 10),
                Size = new Size(704, 334)
            };

            _skinChips = ModernSkinChip.CreateStandardSkinChips();
            for (int i = 0; i < _skinChips.Length; i++)
            {
                ModernSkinChip chip = _skinChips[i];
                chip.Click += delegate
                {
                    _skinUserChanged = true;
                    SelectSkin(chip.SkinId);
                };
                _cardSkin.Controls.Add(chip);
            }

            _lblSkinUpgradeHint = new Label
            {
                Text = "提示：若本机已安装过小狼毫，本次覆盖将自动保留您原有的外观配置。",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f),
                Location = new Point(14, 260),
                Size = new Size(676, 20),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _preview = new LiveCandidatePreview
            {
                Location = new Point(14, 80),
                Size = new Size(676, 172),
                CompactMode = false,
                PreviewDarkBackdrop = _palette.IsDark,
                ShowAsciiTipBadge = false
            };

            _cardSkin.Controls.Add(_lblSkinUpgradeHint);
            _cardSkin.Controls.Add(_preview);

            // Companion selector & live mini-preview card (visible in "companion" mode)
            _cardCompanion = new ModernCard
            {
                HeaderTitle = "桌面助手与快捷入口（安装后可在「桌面助手」页随时切换）",
                Location = new Point(18, 62),
                Size = new Size(704, 266),
                Visible = false
            };

            _btnCollapseCompanion = new ModernButton
            {
                Text = "收起并回皮肤 ▴",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(566, 5),
                Size = new Size(124, 25)
            };
            _btnCollapseCompanion.Click += delegate
            {
                if (!_isInstalling) SetViewMode("skin");
            };

            _companionCards = new ModernCompanionCard[]
            {
                new ModernCompanionCard
                {
                    ChoiceKey = "tray",
                    CardTitle = "托盘与热键",
                    CornerTag = "默认",
                    Subtitle = "系统托盘 + Ctrl+Alt+R",
                    CompactMode = true,
                    ThemePreset = _selectedSkinId,
                    SyncSkinColor = true
                },
                new ModernCompanionCard
                {
                    ChoiceKey = "pet_3a",
                    CardTitle = "白霜",
                    CornerTag = "",
                    Subtitle = "温润白毛小狼",
                    CompactMode = true,
                    ThemePreset = _selectedSkinId,
                    SyncSkinColor = true
                },
                new ModernCompanionCard
                {
                    ChoiceKey = "pet_3b",
                    CardTitle = "拾光",
                    CornerTag = "",
                    Subtitle = "手绘兜帽小狼",
                    CompactMode = true,
                    ThemePreset = _selectedSkinId,
                    SyncSkinColor = true
                },
                new ModernCompanionCard
                {
                    ChoiceKey = "off",
                    CardTitle = "暂不开启",
                    CornerTag = "",
                    Subtitle = "仅从开始菜单进入",
                    CompactMode = true,
                    ThemePreset = _selectedSkinId,
                    SyncSkinColor = true
                }
            };

            for (int i = 0; i < _companionCards.Length; i++)
            {
                ModernCompanionCard card = _companionCards[i];
                card.Click += delegate
                {
                    if (_suppressEvents) return;
                    _companionUserChanged = true;
                    if (card.ChoiceKey == "pet_3a")
                    {
                        _selectedCompanionMode = "pet";
                        _selectedPetSkin = "3a";
                    }
                    else if (card.ChoiceKey == "pet_3b")
                    {
                        _selectedCompanionMode = "pet";
                        _selectedPetSkin = "3b";
                    }
                    else if (card.ChoiceKey == "off")
                    {
                        _selectedCompanionMode = "off";
                    }
                    else
                    {
                        _selectedCompanionMode = "tray";
                    }
                    SyncCompanionUi();
                    if (card.ChoiceKey == "pet_3a" || card.ChoiceKey == "pet_3b")
                    {
                        _petPreview.TriggerPlayfulBounce();
                    }
                };
                _cardCompanion.Controls.Add(card);
            }

            _petPreview = new PetPreviewBox
            {
                Location = new Point(14, 107),
                Size = new Size(110, 110),
                DisplayMode = "tray",
                ThemePreset = _selectedSkinId,
                SyncSkinColor = true
            };

            _lblCompanionTitle = new Label
            {
                Text = "",
                Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold),
                Location = new Point(140, 109),
                Size = new Size(548, 22),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _lblCompanionDesc = new Label
            {
                Text = "",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular),
                Location = new Point(140, 134),
                Size = new Size(548, 44),
                BackColor = Color.Transparent
            };

            _btnPreviewPetAct = new ModernButton
            {
                Text = "点小狼互动看看",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(140, 184),
                Size = new Size(148, 28),
                Visible = false
            };
            _btnPreviewPetAct.Click += delegate
            {
                if (_petPreview != null) _petPreview.TriggerPlayfulBounce();
            };

            _lblCompanionAutoTitle = new Label
            {
                Text = "开机静默开启快捷入口（托盘图标 + Ctrl+Alt+R 快捷面板，近零占用）",
                Location = new Point(14, 229),
                Size = new Size(630, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkCompanionAutoStart = new ModernToggle
            {
                Checked = true,
                Location = new Point(658, 229),
                Size = new Size(40, 22)
            };
            _chkCompanionAutoStart.CheckedChanged += delegate
            {
                if (_suppressEvents) return;
                _companionUserChanged = true;
                _companionAutoStart = _chkCompanionAutoStart.Checked;
                UpdateCompanionSummaryText();
            };
            _lblCompanionAutoTitle.Click += delegate
            {
                if (_chkCompanionAutoStart.Enabled) _chkCompanionAutoStart.Checked = !_chkCompanionAutoStart.Checked;
            };

            _cardCompanion.Controls.AddRange(new Control[]
            {
                _btnCollapseCompanion, _petPreview,
                _lblCompanionTitle, _lblCompanionDesc, _btnPreviewPetAct,
                _lblCompanionAutoTitle, _chkCompanionAutoStart
            });
            _cardCompanion.AddDividerAfter(_petPreview);

            // Collapsed Companion summary bar (visible in "skin" and "path" modes)
            _cardCompanionSummary = new ModernCard
            {
                HeaderTitle = "",
                Location = new Point(18, 340),
                Size = new Size(704, 44),
                Cursor = Cursors.Hand
            };
            _petMiniBadge = new PetPreviewBox
            {
                Location = new Point(14, 7),
                Size = new Size(30, 30),
                DisplayMode = "tray",
                Cursor = Cursors.Hand
            };
            _lblCompanionSumText = new Label
            {
                Text = "",
                Font = new Font("Microsoft YaHei UI", 8.8f),
                Location = new Point(54, 11),
                Size = new Size(492, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _btnExpandCompanion = new ModernButton
            {
                Text = "选择桌宠与预览 ▾",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(554, 8),
                Size = new Size(136, 28)
            };
            EventHandler openCompHandler = delegate { if (!_isInstalling) SetViewMode("companion"); };
            _cardCompanionSummary.Click += openCompHandler;
            _petMiniBadge.Click += openCompHandler;
            _lblCompanionSumText.Click += openCompHandler;
            _btnExpandCompanion.Click += openCompHandler;
            _cardCompanionSummary.Controls.AddRange(new Control[] { _petMiniBadge, _lblCompanionSumText, _btnExpandCompanion });

            // Collapsed Path & Sync summary bar (visible in "skin" and "companion" modes)
            _cardPathSummary = new ModernCard
            {
                HeaderTitle = "",
                Location = new Point(18, 392),
                Size = new Size(704, 44),
                Cursor = Cursors.Hand
            };
            _lblPathSumTitle = new Label
            {
                Text = "安装路径与同步",
                Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold),
                Location = new Point(14, 15),
                Size = new Size(106, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblPathSumDetail = new Label
            {
                Text = "",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                Location = new Point(124, 15),
                Size = new Size(412, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _btnExpandPath = new ModernButton
            {
                Text = "自定义路径与同步 ▾",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(544, 12),
                Size = new Size(146, 28)
            };
            EventHandler openPathHandler = delegate { if (!_isInstalling) SetViewMode("path"); };
            _cardPathSummary.Click += openPathHandler;
            _lblPathSumTitle.Click += openPathHandler;
            _lblPathSumDetail.Click += openPathHandler;
            _btnExpandPath.Click += openPathHandler;
            _cardPathSummary.Controls.AddRange(new Control[] { _lblPathSumTitle, _lblPathSumDetail, _btnExpandPath });

            // Collapsed Skin summary bar (visible when in "path" mode)
            _cardSkinSummary = new ModernCard
            {
                HeaderTitle = "",
                Location = new Point(18, 10),
                Size = new Size(704, 50),
                Cursor = Cursors.Hand,
                Visible = false
            };
            _pnlMiniSwatch = new Panel
            {
                Location = new Point(14, 13),
                Size = new Size(84, 24),
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _pnlMiniSwatch.Paint += PaintMiniSwatch;
            _lblSkinSumText = new Label
            {
                Text = "",
                Font = new Font("Microsoft YaHei UI", 9.0f),
                Location = new Point(108, 14),
                Size = new Size(444, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _btnExpandSkin = new ModernButton
            {
                Text = "展开皮肤预览 ▾",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(564, 11),
                Size = new Size(126, 28)
            };
            EventHandler openSkinHandler = delegate { if (!_isInstalling) SetViewMode("skin"); };
            _cardSkinSummary.Click += openSkinHandler;
            _pnlMiniSwatch.Click += openSkinHandler;
            _lblSkinSumText.Click += openSkinHandler;
            _btnExpandSkin.Click += openSkinHandler;
            _cardSkinSummary.Controls.AddRange(new Control[] { _pnlMiniSwatch, _lblSkinSumText, _btnExpandSkin });

            // Card 3: Multi-device sync (compact 1-line when local, expands cleanly when folder chosen)
            _cardSync = new ModernCard
            {
                HeaderTitle = "多端词库同步（可选 · 支持 iCloud / iOS Rime 与常见云盘）",
                Location = new Point(18, 244),
                Size = new Size(704, 86),
                Visible = false
            };

            _cmbSyncPreset = new ModernSelect
            {
                Location = new Point(14, 46),
                Size = new Size(684, 28)
            };
            _clouds = CloudSyncDetector.DetectCloudTargets();
            _cmbSyncPreset.Items.Add("仅本地运行（安装后可随时在「" + ProductIdentity.ManagerTitleZh + "」开启云同步或 WebDAV）");
            foreach (CloudTarget c in _clouds)
            {
                string label = c.IsAvailable
                    ? ((c.ProviderId == "icloud" && c.SubOptions != null && c.SubOptions.Count > 1)
                        ? (c.DisplayName + " — 默认：" + c.SuggestedSyncDir + "（点下方浏览可改其他目录）")
                        : (c.DisplayName + " — " + c.SuggestedSyncDir))
                    : c.DisplayName + "（本机未检测到客户端，选择后可手动浏览目录）";
                _cmbSyncPreset.Items.Add(label);
            }
            _cmbSyncPreset.Items.Add("手动指定自定义云盘同步目录...");
            _cmbSyncPreset.SelectedIndex = 0;

            _txtCustomSyncDir = new ModernInputBox
            {
                Location = new Point(14, 70),
                Size = new Size(588, 28),
                PlaceholderText = "可直接输入/粘贴云盘同步目录（支持隐藏目录与 %UserProfile%），或点「浏览...」",
                Visible = false
            };
            _txtCustomSyncDir.TextChanged += delegate
            {
                if (_suppressEvents) return;
                _syncUserChanged = true;
                UpdatePathSummaryText();
            };
            _btnBrowseSync = new ModernButton
            {
                Text = "浏览...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(608, 70),
                Size = new Size(90, 28),
                Visible = false
            };
            _btnBrowseSync.Click += delegate
            {
                string initDir = _txtCustomSyncDir.Text;
                if (string.IsNullOrWhiteSpace(initDir))
                {
                    int selIdx = _cmbSyncPreset.SelectedIndex;
                    if (selIdx >= 1 && selIdx <= _clouds.Count)
                    {
                        initDir = _clouds[selIdx - 1].DetectedRoot;
                    }
                }
                string picked;
                if (ModernFolderPicker.TryPickFolder(this, "选择多端同步云盘文件夹（可直接输入或粘贴隐藏目录路径）", initDir, out picked))
                {
                    _txtCustomSyncDir.Text = picked;
                }
            };
            _cmbSyncPreset.SelectedIndexChanged += OnSyncSelectionChanged;

            _cardSync.Controls.AddRange(new Control[]
            {
                _cmbSyncPreset, _txtCustomSyncDir, _btnBrowseSync
            });

            // Card 4: Dedicated progress & log view (shown after starting install)
            _cardLog = new ModernCard
            {
                HeaderTitle = "正在安装" + ProductIdentity.SuiteNameZh,
                HeaderRightText = "0%",
                Location = new Point(18, 10),
                Size = new Size(704, 400),
                Visible = false
            };

            _pnlStepStrip = new Panel
            {
                Location = new Point(14, 46),
                Size = new Size(676, 34),
                BackColor = Color.Transparent
            };
            _pnlStepStrip.Paint += PaintInstallStepStrip;

            _progressBar = new ModernProgressBar
            {
                Location = new Point(14, 92),
                Size = new Size(676, 9)
            };
            _lblStatus = new Label
            {
                Text = "准备就绪：将部署全拼输入方案、万象语义模型及配置中心",
                Tag = "muted",
                Location = new Point(14, 109),
                Size = new Size(676, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _txtLog = new TextBox
            {
                Location = new Point(14, 137),
                Size = new Size(676, 248),
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical,
                Visible = true,
                Tag = "log",
                Font = UiDraw.CreateMonoFont(8.3f, FontStyle.Regular)
            };

            _cardLog.Controls.AddRange(new Control[] { _pnlStepStrip, _progressBar, _lblStatus, _txtLog });
            _bodyScroll.Controls.AddRange(new Control[]
            {
                _cardSkin, _cardCompanionSummary, _cardPathSummary, _cardSkinSummary, _cardCompanion, _cardSetup, _cardSync, _cardLog
            });

            // Sticky footer bar
            _footerBar = new Panel
            {
                Size = new Size(740, 52),
                Dock = DockStyle.Bottom,
                Tag = "surface",
                BackColor = _palette.Surface
            };
            _footerBar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (var pen = new Pen(_palette.Hairline, 1f))
                {
                    pe.Graphics.DrawLine(pen, 0, 0, _footerBar.Width, 0);
                }
            };

            _chkLaunchManager = new ModernToggle
            {
                Checked = true,
                Location = new Point(20, 15),
                Size = new Size(40, 22)
            };
            _lblLaunch = new Label
            {
                Text = "安装完成后打开「" + ProductIdentity.ManagerTitleZh + "」",
                Location = new Point(68, 15),
                Size = new Size(340, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblLaunch.Click += delegate
            {
                if (_chkLaunchManager.Enabled) _chkLaunchManager.Checked = !_chkLaunchManager.Checked;
            };

            _btnBackToConfig = new ModernButton
            {
                Text = "返回修改配置",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(416, 9),
                Size = new Size(116, 34),
                Visible = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnBackToConfig.Click += delegate
            {
                if (_isInstalling) return;
                _btnBackToConfig.Visible = false;
                UpdateExistingInstallIndicators();
                SetViewMode("path");
            };

            _btnInstall = new ModernButton
            {
                Text = "一键安装" + ProductIdentity.SuiteShortZh,
                Variant = ModernButtonVariant.Primary,
                Location = new Point(544, 9),
                Size = new Size(176, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnInstall.Click += OnInstallClick;

            _footerBar.Controls.AddRange(new Control[] { _chkLaunchManager, _lblLaunch, _btnBackToConfig, _btnInstall });

            Controls.AddRange(new Control[]
            {
                _bodyScroll, _footerBar, _headerBar
            });

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            SelectSkin(_selectedSkinId);
            ApplyThemePalette(_palette);

            _userPrefHandler = delegate
            {
                if (!string.Equals(_themeMode, "auto", StringComparison.OrdinalIgnoreCase)) return;
                SafeUi(delegate
                {
                    ApplyThemePalette(ThemePalette.Resolve("auto"));
                });
            };
            try { SystemEvents.UserPreferenceChanged += _userPrefHandler; } catch { }

            Load += delegate
            {
                UiDraw.ClampFormToWorkingArea(this, 680, 500);
                try { CenterToScreen(); } catch { }
                LayoutContent();
            };

            Resize += delegate { LayoutContent(); };
            _bodyScroll.Resize += delegate { LayoutContent(); };

            Disposed += delegate
            {
                if (_userPrefHandler != null)
                {
                    try { SystemEvents.UserPreferenceChanged -= _userPrefHandler; } catch { }
                    _userPrefHandler = null;
                }
            };

            FormClosing += delegate(object s, FormClosingEventArgs ev)
            {
                if (_isInstalling)
                {
                    ShowMsg("安装正在进行中，请等待安装完成后再关闭窗口。", "正在安装", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    ev.Cancel = true;
                }
            };

            ApplyDetectedExistingInstallation();
            UpdateSubdirPreview();
            UpdatePathSummaryText();
            UpdateSkinSummaryText();
            SyncCompanionUi();
            LoadManifestLabel();
            SetViewMode("skin");
        }

        private DialogResult ShowMsg(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return ModernMessageBox.Show(this, _palette, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, false);
        }

        private DialogResult ShowMsg(
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary)
        {
            return ModernMessageBox.Show(this, _palette, text, caption, buttons, icon, defaultButton, destructivePrimary);
        }

        private bool IsTargetingExistingInstall()
        {
            if (_detectedExisting == null || string.IsNullOrEmpty(_detectedExisting.RootDir)) return false;
            string cur = SystemIntegration.ExpandUserPath(_txtInstallRoot != null ? _txtInstallRoot.Text : "");
            if (string.IsNullOrEmpty(cur)) return false;
            try
            {
                cur = Path.GetFullPath(cur).TrimEnd('\\', '/');
            }
            catch
            {
                cur = cur.TrimEnd('\\', '/');
            }
            return string.Equals(cur, _detectedExisting.RootDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        private void UpdateExistingInstallIndicators()
        {
            bool isUpgrade = IsTargetingExistingInstall();
            if (_cardSetup != null)
            {
                _cardSetup.HeaderTitle = isUpgrade ? "安装位置与更新策略（覆盖升级）" : "安装位置与更新策略";
            }
            if (_lblSkinUpgradeHint != null)
            {
                if (isUpgrade)
                {
                    _lblSkinUpgradeHint.Text = "已检测到现有安装（" + _detectedExisting.RootDir + "），本次将原地覆盖升级并保留个人词库与配置。";
                }
                else if (_detectedExisting != null)
                {
                    _lblSkinUpgradeHint.Text = "当前目录与已安装目录（" + _detectedExisting.RootDir + "）不同，将在新路径执行全新安装。";
                }
                else
                {
                    _lblSkinUpgradeHint.Text = "提示：若本机已安装过小狼毫，本次覆盖将自动保留您原有的外观配置。";
                }
            }
            if (_btnInstall != null && !_isInstalling && string.IsNullOrEmpty(_installedManagerExe))
            {
                _btnInstall.Text = (isUpgrade ? "覆盖升级" : "一键安装") + ProductIdentity.SuiteShortZh;
            }
        }

        private int MatchCloudPresetIndex(string syncDir)
        {
            string normTarget = SystemIntegration.ExpandUserPath(syncDir).TrimEnd('\\', '/');
            if (string.IsNullOrEmpty(normTarget)) return 0;
            if (_clouds != null)
            {
                for (int i = 0; i < _clouds.Count; i++)
                {
                    CloudTarget ct = _clouds[i];
                    if (ct == null) continue;
                    if (!string.IsNullOrEmpty(ct.SuggestedSyncDir) &&
                        string.Equals(normTarget, ct.SuggestedSyncDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    {
                        return i + 1;
                    }
                    if (ct.SubOptions != null)
                    {
                        for (int si = 0; si < ct.SubOptions.Count; si++)
                        {
                            ICloudSyncOption opt = ct.SubOptions[si];
                            if (opt != null && !string.IsNullOrEmpty(opt.SyncDir) &&
                                string.Equals(normTarget, opt.SyncDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                            {
                                return i + 1;
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(ct.DetectedRoot))
                    {
                        string root = ct.DetectedRoot.TrimEnd('\\', '/');
                        if (normTarget.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                            normTarget.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                        {
                            return i + 1;
                        }
                    }
                }
            }
            return (_cmbSyncPreset != null && _cmbSyncPreset.Items.Count > 1) ? (_cmbSyncPreset.Items.Count - 1) : 0;
        }

        private void ApplyDetectedExistingInstallation()
        {
            if (_detectedExisting == null)
            {
                UpdateExistingInstallIndicators();
                return;
            }

            _suppressEvents = true;
            try
            {
                if (!string.IsNullOrEmpty(_detectedExisting.RootDir))
                {
                    _txtInstallRoot.Text = _detectedExisting.RootDir;
                }
                if (_detectedExisting.HasSplitUserData && !string.IsNullOrEmpty(_detectedExisting.UserDataDir))
                {
                    if (_chkCustomUserData != null) _chkCustomUserData.Checked = true;
                    if (_txtCustomUserData != null)
                    {
                        _txtCustomUserData.Visible = true;
                        _txtCustomUserData.Text = _detectedExisting.UserDataDir;
                    }
                    if (_btnBrowseUserData != null) _btnBrowseUserData.Visible = true;
                }

                InstalledState ps = _detectedExisting.LoadedState;
                if (ps != null)
                {
                    string prevSkin = InstalledState.SanitizeThemePreset(ps.ThemePreset);
                    SelectSkin(prevSkin);
                    _skinUserChanged = false;

                    _selectedCompanionMode = InstalledState.SanitizeCompanionMode(ps.CompanionMode);
                    _selectedPetSkin = InstalledState.SanitizePetSkin(ps.PetSkin);
                    _companionAutoStart = ps.CompanionAutoStart;
                    _companionUserChanged = false;

                    if (_chkInstallGrammar != null)
                    {
                        _chkInstallGrammar.Checked = SystemIntegration.IsGrammarModelInstalled(_detectedExisting.UserDataDir);
                    }
                    if (_chkWeeklyAutoUpdate != null)
                    {
                        _chkWeeklyAutoUpdate.Checked = ps.AutoUpdateWeekly;
                    }

                    string prevSyncMode = InstalledState.SanitizeSyncMode(ps.SyncMode, ps.SyncDir);
                    _existingSyncMode = prevSyncMode;
                    if (prevSyncMode == "folder" && !string.IsNullOrWhiteSpace(ps.SyncDir))
                    {
                        int matchedIdx = MatchCloudPresetIndex(ps.SyncDir);
                        if (_cmbSyncPreset != null && matchedIdx >= 0 && matchedIdx < _cmbSyncPreset.Items.Count)
                        {
                            _cmbSyncPreset.SelectedIndex = matchedIdx;
                        }
                        if (_txtCustomSyncDir != null)
                        {
                            _txtCustomSyncDir.Text = ps.SyncDir;
                            _txtCustomSyncDir.Visible = true;
                        }
                        if (_btnBrowseSync != null) _btnBrowseSync.Visible = true;
                    }
                    else if (_cmbSyncPreset != null)
                    {
                        _cmbSyncPreset.SelectedIndex = 0;
                        if (_txtCustomSyncDir != null)
                        {
                            _txtCustomSyncDir.Text = "";
                            _txtCustomSyncDir.Visible = false;
                        }
                        if (_btnBrowseSync != null) _btnBrowseSync.Visible = false;
                    }
                    _syncUserChanged = false;
                }
            }
            finally
            {
                _suppressEvents = false;
            }

            UpdateExistingInstallIndicators();
        }

        private static void GetSkinVisualMeta(
            string skinId,
            out string title,
            out string subtitle,
            out bool noDot,
            out Color bg,
            out Color border,
            out Color accent,
            out Color text,
            out Color accentText)
        {
            string s = InstalledState.SanitizeThemePreset(skinId);
            accentText = Color.White;
            if (s == "apple_glass")
            {
                accent = Color.FromArgb(0, 122, 255);
                bg = Color.FromArgb(252, 253, 255); border = Color.FromArgb(196, 208, 224);
                text = Color.FromArgb(29, 29, 31);
            }
            else if (s == "apple_graphite")
            {
                accent = Color.FromArgb(64, 64, 70);
                bg = Color.FromArgb(30, 30, 34); border = Color.FromArgb(62, 62, 68);
                text = Color.FromArgb(229, 229, 234);
            }
            else if (s == "warm_stone")
            {
                accent = Color.FromArgb(15, 122, 82);
                bg = Color.FromArgb(249, 249, 246); border = Color.FromArgb(222, 222, 214);
                text = Color.FromArgb(24, 24, 27);
            }
            else if (s == "peach_blossom")
            {
                accent = Color.FromArgb(255, 122, 107);
                bg = Color.FromArgb(255, 249, 245); border = Color.FromArgb(242, 221, 209);
                text = Color.FromArgb(59, 40, 35);
            }
            else if (s == "lilac_mist")
            {
                accent = Color.FromArgb(139, 108, 246);
                bg = Color.FromArgb(251, 249, 255); border = Color.FromArgb(229, 221, 245);
                text = Color.FromArgb(43, 35, 56);
            }
            else if (s == "wechat")
            {
                accent = Color.FromArgb(7, 193, 96);
                bg = Color.White; border = Color.FromArgb(220, 223, 228);
                text = Color.FromArgb(31, 41, 55);
            }
            else
            {
                accent = Color.FromArgb(0, 122, 255);
                bg = Color.FromArgb(245, 245, 247); border = Color.FromArgb(210, 210, 215);
                text = Color.FromArgb(29, 29, 31);
            }
            SkinDescriptor desc = SkinCatalog.Find(s);
            title = desc.DisplayName;
            subtitle = desc.Subtitle;
            noDot = desc.DefaultNoDot;
        }

        private void PaintMiniSwatch(object sender, PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(_palette.Surface);

            string title, subtitle;
            bool noDot;
            Color bg, border, accent, text, accentText;
            GetSkinVisualMeta(_selectedSkinId, out title, out subtitle, out noDot, out bg, out border, out accent, out text, out accentText);
            float ps = UiDraw.GetScale(g, Font);
            RectangleF mr = new RectangleF(0f, 0f, Math.Max(4f, _pnlMiniSwatch.Width - 1f), Math.Max(4f, _pnlMiniSwatch.Height - 1f));
            UiDraw.PaintSkinMiniSwatch(g, mr, Font, ps, bg, border, accent, accentText, text, noDot);
        }

        private void PaintInstallStepStrip(object sender, PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(_palette.Surface);

            float ps = UiDraw.GetScale(g, Font);
            string[] names = new string[] { "1. 获取组件", "2. 写入词库", "3. 安装本体", "4. 部署编译" };
            int activeStep = (_installPercent >= 100) ? 4 : (_installPercent >= 91 ? 3 : (_installPercent >= 73 ? 2 : (_installPercent >= 55 ? 1 : 0)));
            int gap = (int)Math.Round(8f * ps);
            int w = Math.Max(60, (_pnlStepStrip.Width - gap * 3) / 4);
            int h = Math.Max(22, _pnlStepStrip.Height - 2);

            for (int i = 0; i < names.Length; i++)
            {
                int x = i * (w + gap);
                int pillW = (i == 3) ? (_pnlStepStrip.Width - x - 1) : w;
                bool isDoneStep = (i < activeStep);
                bool isCurrentStep = (i == activeStep && activeStep < 4);
                bool lit = isDoneStep || isCurrentStep;

                Color fill = lit ? _palette.AccentSoft : _palette.SurfaceAlt;
                Color border = lit ? _palette.Accent : _palette.Hairline;
                Color fg = lit ? _palette.AccentInk : _palette.Muted;
                float bw = isCurrentStep ? 1.5f : 1f;

                RectangleF rr = isCurrentStep
                    ? new RectangleF(x + 1f, 1f, Math.Max(10f, pillW - 3f), Math.Max(10f, h - 2f))
                    : new RectangleF(x, 0f, Math.Max(10f, pillW - 1f), Math.Max(10f, h - 1f));
                using (var path = UiDraw.CreateRoundedRect(rr, 7f * ps))
                using (var br = new SolidBrush(fill))
                using (var pen = new Pen(border, bw))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }

                float d = 16f * ps;
                float cx = rr.X + 8f * ps;
                float cy = rr.Y + (rr.Height - d) / 2f;
                using (var cBr = new SolidBrush(lit ? _palette.Accent : _palette.Muted))
                {
                    g.FillEllipse(cBr, cx, cy, d, d);
                }
                string mark = isDoneStep ? "✓" : (i + 1).ToString();
                using (var badgeFnt = new Font(Font.FontFamily, Math.Max(7.2f, Font.Size * 0.78f), FontStyle.Bold))
                {
                    TextRenderer.DrawText(g, mark, badgeFnt, new Rectangle((int)Math.Round(cx), (int)Math.Round(cy), (int)Math.Round(d) + 1, (int)Math.Round(d) + 1), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }

                int tx = (int)Math.Round(cx + d + 6f * ps);
                Rectangle tr = new Rectangle(tx, (int)rr.Y, Math.Max(10, (int)Math.Round(rr.Right - tx - 6f * ps)), (int)rr.Height);
                string stepTxt = names[i].Substring(3);
                using (var stepFnt = new Font(Font.FontFamily, Math.Max(8.2f, Font.Size * 0.88f), lit ? FontStyle.Bold : FontStyle.Regular))
                {
                    TextRenderer.DrawText(g, stepTxt, stepFnt, tr, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }
        }

        private void UpdateSkinSummaryText()
        {
            if (_lblSkinSumText != null)
            {
                string title, subtitle;
                bool noDot;
                Color bg, border, accent, text, accentText;
                GetSkinVisualMeta(_selectedSkinId, out title, out subtitle, out noDot, out bg, out border, out accent, out text, out accentText);
                _lblSkinSumText.Text = string.Format("初始候选栏皮肤：已选 {0}（{1}）", title, subtitle);
            }
            if (_pnlMiniSwatch != null) _pnlMiniSwatch.Invalidate();
        }

        private void UpdatePathSummaryText()
        {
            if (_lblPathSumDetail == null) return;
            string root = (_txtInstallRoot != null) ? SystemIntegration.ExpandUserPath(_txtInstallRoot.Text).TrimEnd('\\') : "";
            if (string.IsNullOrEmpty(root) && _txtInstallRoot != null) root = _txtInstallRoot.Text.Trim().TrimEnd('\\');
            bool isUpgrade = IsTargetingExistingInstall();
            string prefix = isUpgrade ? "覆盖升级 · " : "";
            string online = (_chkOnlineLatest != null && _chkOnlineLatest.Checked) ? "联网拉新" : "离线安装";
            string syncTxt = "仅本地词库";
            if (_cmbSyncPreset != null && _cmbSyncPreset.SelectedIndex > 0)
            {
                if (_cmbSyncPreset.SelectedIndex <= _clouds.Count)
                {
                    syncTxt = _clouds[_cmbSyncPreset.SelectedIndex - 1].DisplayName + " 同步";
                }
                else
                {
                    syncTxt = "自定义云盘目录";
                }
            }
            else if (isUpgrade && string.Equals(_existingSyncMode, "webdav", StringComparison.OrdinalIgnoreCase))
            {
                syncTxt = "WebDAV 同步（沿用）";
            }
            _lblPathSumDetail.Text = string.Format("{0}{1} · {2} · {3} · {4} · {5}",
                prefix,
                root,
                (_chkCustomUserData != null && _chkCustomUserData.Checked) ? "独立数据目录" : "统一目录",
                (_chkInstallGrammar == null || _chkInstallGrammar.Checked) ? "含万象模型" : "纯雾凇词库",
                online,
                syncTxt);
        }

        private void SelectSkin(string skinId)
        {
            _selectedSkinId = ModernSkinChip.SetSelectedSkinId(_skinChips, skinId);
            if (_preview != null)
            {
                string lblFmt, hType, padPreset;
                int corner, shadow;
                InstalledState.GetSkinPresetDefaults(_selectedSkinId, out lblFmt, out hType, out corner, out padPreset, out shadow);
                _preview.ThemePreset = _selectedSkinId;
                _preview.LabelFormatStyle = lblFmt;
                _preview.HoverType = hType;
                _preview.CornerRadius = corner;
                _preview.PaddingPreset = padPreset;
                _preview.ShadowRadius = shadow;
                _preview.FontPoint = 13;
                _preview.HorizontalLayout = true;
                _preview.PageSize = 5;
                _preview.InlinePreedit = true;
                _preview.EmojiEnabled = true;
            }
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null)
                    {
                        _companionCards[i].ThemePreset = _selectedSkinId;
                        _companionCards[i].SyncSkinColor = true;
                    }
                }
            }
            if (_petPreview != null)
            {
                _petPreview.ThemePreset = _selectedSkinId;
                _petPreview.SyncSkinColor = true;
            }
            if (_petMiniBadge != null)
            {
                _petMiniBadge.ThemePreset = _selectedSkinId;
                _petMiniBadge.SyncSkinColor = true;
            }
            UpdateSkinSummaryText();
        }

        private void SyncCompanionUi()
        {
            string mode = InstalledState.SanitizeCompanionMode(_selectedCompanionMode);
            string skin = InstalledState.SanitizePetSkin(_selectedPetSkin);
            string displayKey = (mode == "pet") ? ("pet_" + skin) : mode;

            string activeKey = (mode == "off") ? "off" : (mode == "pet" ? ("pet_" + skin) : "tray");
            _suppressEvents = true;
            try
            {
                if (_companionCards != null)
                {
                    for (int i = 0; i < _companionCards.Length; i++)
                    {
                        if (_companionCards[i] != null)
                        {
                            _companionCards[i].Selected = string.Equals(_companionCards[i].ChoiceKey, activeKey, StringComparison.OrdinalIgnoreCase);
                            _companionCards[i].ThemePreset = _selectedSkinId;
                            _companionCards[i].SyncSkinColor = true;
                        }
                    }
                }
                if (_chkCompanionAutoStart != null)
                {
                    _chkCompanionAutoStart.Enabled = (mode != "off") && !_isInstalling;
                    _chkCompanionAutoStart.Checked = _companionAutoStart && (mode != "off");
                }
            }
            finally { _suppressEvents = false; }

            if (_petPreview != null)
            {
                _petPreview.ThemePreset = _selectedSkinId;
                _petPreview.SyncSkinColor = true;
                _petPreview.DisplayMode = displayKey;
            }
            if (_petMiniBadge != null)
            {
                _petMiniBadge.ThemePreset = _selectedSkinId;
                _petMiniBadge.SyncSkinColor = true;
                _petMiniBadge.DisplayMode = displayKey;
            }
            if (_btnPreviewPetAct != null) _btnPreviewPetAct.Visible = (mode == "pet");

            if (_lblCompanionTitle != null && _lblCompanionDesc != null)
            {
                if (mode == "pet" && skin == "3b")
                {
                    _lblCompanionTitle.Text = "拾光 · 手绘兜帽小狼（触摸互动 + 单击面板）";
                    _lblCompanionDesc.Text = "灵动手绘兜帽小狼可随皮肤自动同步配色；支持移入、摸头、挠痒、转两圈等触摸互动，单击呼出快捷面板，双击打开配置中心。";
                }
                else if (mode == "pet")
                {
                    _lblCompanionTitle.Text = "白霜 · 温润白毛小狼（触摸互动 + 单击面板）";
                    _lblCompanionDesc.Text = "圆润可爱的白毛小狼陪伴桌面，支持移入、摸头、挠痒、转两圈等触摸互动；单击直达快捷面板，双击直开配置中心。";
                }
                else if (mode == "off")
                {
                    _lblCompanionTitle.Text = "暂不开启后台常驻助手";
                    _lblCompanionDesc.Text = "安装后完全零后台进程，需要调整输入法配置时可随时从 Windows 开始菜单打开「" + ProductIdentity.ManagerTitleZh + "」。";
                }
                else
                {
                    _lblCompanionTitle.Text = "托盘与热键（默认）";
                    _lblCompanionDesc.Text = "安装后常驻系统托盘图标并开启 Ctrl+Alt+R 热键，桌面无悬浮遮挡、无动画占用。";
                }
            }
            UpdateCompanionSummaryText();
        }

        private void UpdateCompanionSummaryText()
        {
            if (_lblCompanionSumText == null) return;
            string mode = InstalledState.SanitizeCompanionMode(_selectedCompanionMode);
            string skin = InstalledState.SanitizePetSkin(_selectedPetSkin);
            if (mode == "pet")
            {
                _lblCompanionSumText.Text = (skin == "3b")
                    ? "桌面助手：已选「拾光」桌面小狼（含托盘与 Ctrl+Alt+R）"
                    : "桌面助手：已选「白霜」桌面小狼（含托盘与 Ctrl+Alt+R）";
            }
            else if (mode == "off")
            {
                _lblCompanionSumText.Text = "桌面助手：暂不开启后台常驻（可从开始菜单进入配置中心）";
            }
            else
            {
                _lblCompanionSumText.Text = "桌面助手：托盘与热键（默认 · 零桌面悬浮遮挡）";
            }
        }

        private void SetViewMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            string next = (m == "path" || m == "companion" || m == "progress") ? m : "skin";
            _viewMode = next;

            bool isSkin = next == "skin";
            bool isComp = next == "companion";
            bool isPath = next == "path";
            bool isProg = next == "progress";

            if (_cardSkin != null) _cardSkin.Visible = isSkin;
            if (_cardCompanionSummary != null) _cardCompanionSummary.Visible = isSkin || isPath;
            if (_cardPathSummary != null) _cardPathSummary.Visible = isSkin || isComp;
            if (_cardSkinSummary != null) _cardSkinSummary.Visible = isComp || isPath;
            if (_cardCompanion != null) _cardCompanion.Visible = isComp;
            if (_cardSetup != null) _cardSetup.Visible = isPath;
            if (_cardSync != null) _cardSync.Visible = isPath;
            if (_cardLog != null) _cardLog.Visible = isProg;
            if (_txtLog != null) _txtLog.Visible = isProg;

            if (_bodyScroll != null)
            {
                try { _bodyScroll.AutoScrollPosition = Point.Empty; } catch { }
            }
            LayoutContent();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DPICHANGED && !_inDpiChange && IsHandleCreated)
            {
                _inDpiChange = true;
                try
                {
                    NATIVE_RECT suggested = (NATIVE_RECT)Marshal.PtrToStructure(m.LParam, typeof(NATIVE_RECT));
                    Rectangle rawRect = Rectangle.FromLTRB(suggested.Left, suggested.Top, suggested.Right, suggested.Bottom);
                    Rectangle work = Screen.FromRectangle(rawRect).WorkingArea;
                    int nw = Math.Min(Math.Max(320, rawRect.Width), Math.Max(320, work.Width - 16));
                    int nh = Math.Min(Math.Max(260, rawRect.Height), Math.Max(260, work.Height - 16));
                    int nx = Math.Max(work.Left, Math.Min(rawRect.Left, work.Right - nw));
                    int ny = Math.Max(work.Top, Math.Min(rawRect.Top, work.Bottom - nh));
                    SetWindowPos(Handle, IntPtr.Zero, nx, ny, nw, nh, SWP_NOZORDER | SWP_NOACTIVATE);

                    UiDraw.ResetDpiScaleTree(this);
                    UiDraw.ClampFormToWorkingArea(this, 680, 500);
                    LayoutContent();
                    Invalidate(true);
                }
                catch { }
                finally
                {
                    _inDpiChange = false;
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        private void LayoutContent()
        {
            if (_isLayingOut || _headerBar == null || _bodyScroll == null || _footerBar == null) return;
            _isLayingOut = true;
            try
            {
                float s = UiDraw.GetControlScale(this);

                // Header layout
                int hdrH = (int)Math.Round(60f * s);
                _headerBar.Height = hdrH;
                int hPad = (int)Math.Round(20f * s);
                int markSz = (int)Math.Round(38f * s);
                _brandMark.Location = new Point(hPad, (hdrH - markSz) / 2);
                _brandMark.Size = new Size(markSz, markSz);

                int segW = (int)Math.Round(154f * s);
                int segH = (int)Math.Round(26f * s);
                _segUiTheme.Size = new Size(segW, segH);
                _segUiTheme.Location = new Point(Math.Max(hPad + markSz + 100, _headerBar.ClientSize.Width - hPad - segW), (hdrH - segH) / 2);

                int textLeft = _brandMark.Right + (int)Math.Round(12f * s);
                int textW = Math.Max(140, _segUiTheme.Left - textLeft - (int)Math.Round(12f * s));
                _lblHero.Location = new Point(textLeft, (int)Math.Round(9f * s));
                _lblHero.Size = new Size(textW, (int)Math.Round(24f * s));
                _lblManifestInfo.Location = new Point(textLeft, (int)Math.Round(34f * s));
                _lblManifestInfo.Size = new Size(textW, (int)Math.Round(20f * s));

                // Footer layout
                int ftrH = (int)Math.Round(52f * s);
                _footerBar.Height = ftrH;
                int instW = (int)Math.Round(176f * s);
                int instH = (int)Math.Round(34f * s);
                _btnInstall.Size = new Size(instW, instH);
                _btnInstall.Location = new Point(Math.Max(220, _footerBar.ClientSize.Width - hPad - instW), (ftrH - instH) / 2);
                int rightBound = _btnInstall.Left;
                if (_btnBackToConfig != null && _btnBackToConfig.Visible)
                {
                    int backW = (int)Math.Round(116f * s);
                    _btnBackToConfig.Size = new Size(backW, instH);
                    _btnBackToConfig.Location = new Point(_btnInstall.Left - (int)Math.Round(10f * s) - backW, (ftrH - instH) / 2);
                    rightBound = _btnBackToConfig.Left;
                }
                int togW = (int)Math.Round(40f * s);
                int togH = (int)Math.Round(22f * s);
                _chkLaunchManager.Size = new Size(togW, togH);
                _chkLaunchManager.Location = new Point(hPad, (ftrH - togH) / 2);
                _lblLaunch.Location = new Point(_chkLaunchManager.Right + (int)Math.Round(8f * s), (ftrH - togH) / 2);
                _lblLaunch.Size = new Size(Math.Max(140, rightBound - _lblLaunch.Left - (int)Math.Round(12f * s)), togH);

                // Two-pass vertical layout inside _bodyScroll so scrollbar reservation never introduces horizontal scroll
                Point savedScroll = new Point(-_bodyScroll.AutoScrollPosition.X, -_bodyScroll.AutoScrollPosition.Y);
                if (savedScroll.X != 0 || savedScroll.Y != 0)
                {
                    _bodyScroll.AutoScrollPosition = Point.Empty;
                }
                int lastBottom = LayoutBodyCards(s, 0);
                int neededH = lastBottom + (int)Math.Round(12f * s);
                bool needVert = neededH > _bodyScroll.ClientSize.Height && _bodyScroll.ClientSize.Height > 0;
                if (needVert)
                {
                    LayoutBodyCards(s, SystemInformation.VerticalScrollBarWidth);
                }
                _bodyScroll.PerformLayout();
                if (needVert && (savedScroll.X != 0 || savedScroll.Y != 0))
                {
                    _bodyScroll.AutoScrollPosition = savedScroll;
                }
            }
            finally
            {
                _isLayingOut = false;
            }
        }

        private int LayoutBodyCards(float s, int scrollReserve)
        {
            int padX = (int)Math.Round(18f * s);
            int padTop = (int)Math.Round(10f * s);
            int gap = (int)Math.Round(8f * s);
            int availW = Math.Max(460, _bodyScroll.ClientSize.Width - scrollReserve);
            int cardW = Math.Max(420, availW - padX * 2);
            int inPad = (int)Math.Round(14f * s);
            int innerW = cardW - inPad * 2;
            int sumH = (int)Math.Round(44f * s);
            int curY = padTop;

            Action<int> layoutSkinSummaryBar = delegate(int topY)
            {
                _cardSkinSummary.Location = new Point(padX, topY);
                _cardSkinSummary.Size = new Size(cardW, sumH);
                int swW = (int)Math.Round(84f * s);
                int swH = (int)Math.Round(24f * s);
                int expSkinW = (int)Math.Round(126f * s);
                int expSkinH = (int)Math.Round(28f * s);
                _pnlMiniSwatch.Location = new Point(inPad, (sumH - swH) / 2);
                _pnlMiniSwatch.Size = new Size(swW, swH);
                _btnExpandSkin.Size = new Size(expSkinW, expSkinH);
                _btnExpandSkin.Location = new Point(cardW - inPad - expSkinW, (sumH - expSkinH) / 2);
                int sumLeft = _pnlMiniSwatch.Right + (int)Math.Round(10f * s);
                _lblSkinSumText.Location = new Point(sumLeft, (sumH - (int)Math.Round(22f * s)) / 2);
                _lblSkinSumText.Size = new Size(Math.Max(100, _btnExpandSkin.Left - sumLeft - (int)Math.Round(10f * s)), (int)Math.Round(22f * s));
            };

            Action<int> layoutCompanionSummaryBar = delegate(int topY)
            {
                _cardCompanionSummary.Location = new Point(padX, topY);
                _cardCompanionSummary.Size = new Size(cardW, sumH);
                int bSz = (int)Math.Round(30f * s);
                int expCompW = (int)Math.Round(136f * s);
                int expCompH = (int)Math.Round(28f * s);
                _petMiniBadge.Location = new Point(inPad, (sumH - bSz) / 2);
                _petMiniBadge.Size = new Size(bSz, bSz);
                _btnExpandCompanion.Size = new Size(expCompW, expCompH);
                _btnExpandCompanion.Location = new Point(cardW - inPad - expCompW, (sumH - expCompH) / 2);
                int cLeft = _petMiniBadge.Right + (int)Math.Round(10f * s);
                _lblCompanionSumText.Location = new Point(cLeft, (sumH - (int)Math.Round(22f * s)) / 2);
                _lblCompanionSumText.Size = new Size(Math.Max(100, _btnExpandCompanion.Left - cLeft - (int)Math.Round(10f * s)), (int)Math.Round(22f * s));
            };

            Action<int> layoutPathSummaryBar = delegate(int topY)
            {
                _cardPathSummary.Location = new Point(padX, topY);
                _cardPathSummary.Size = new Size(cardW, sumH);
                int expPathW = (int)Math.Round(146f * s);
                int expPathH = (int)Math.Round(28f * s);
                int sumTitleW = (int)Math.Round(106f * s);
                _lblPathSumTitle.Location = new Point(inPad, (sumH - (int)Math.Round(22f * s)) / 2);
                _lblPathSumTitle.Size = new Size(sumTitleW, (int)Math.Round(22f * s));
                _btnExpandPath.Size = new Size(expPathW, expPathH);
                _btnExpandPath.Location = new Point(cardW - inPad - expPathW, (sumH - expPathH) / 2);
                int detailLeft = _lblPathSumTitle.Right + (int)Math.Round(6f * s);
                _lblPathSumDetail.Location = new Point(detailLeft, (sumH - (int)Math.Round(22f * s)) / 2);
                _lblPathSumDetail.Size = new Size(Math.Max(80, _btnExpandPath.Left - detailLeft - (int)Math.Round(10f * s)), (int)Math.Round(22f * s));
            };

            if (_viewMode == "skin")
            {
                _cardSkin.Location = new Point(padX, curY);
                _cardSkin.Width = cardW;
                int chipX = inPad;
                int chipY = (int)Math.Round(42f * s);
                int chipGap = (int)Math.Round(6f * s);
                int chipH = (int)Math.Round(28f * s);
                if (_skinChips != null)
                {
                    for (int i = 0; i < _skinChips.Length; i++)
                    {
                        int cw = _skinChips[i].MeasurePreferredWidth(Font, s);
                        if (i > 0 && chipX + cw > cardW - inPad)
                        {
                            chipX = inPad;
                            chipY += chipH + chipGap;
                        }
                        _skinChips[i].Location = new Point(chipX, chipY);
                        _skinChips[i].Size = new Size(cw, chipH);
                        chipX += cw + chipGap;
                    }
                }

                int prevY = chipY + chipH + (int)Math.Round(10f * s);
                _preview.Location = new Point(inPad, prevY);
                _preview.Size = new Size(innerW, (int)Math.Round(168f * s));

                int hintY = _preview.Bottom + (int)Math.Round(8f * s);
                _lblSkinUpgradeHint.Location = new Point(inPad, hintY);
                _lblSkinUpgradeHint.Size = new Size(innerW, (int)Math.Round(20f * s));

                _cardSkin.Height = _lblSkinUpgradeHint.Bottom + (int)Math.Round(10f * s);
                curY = _cardSkin.Bottom + gap;

                layoutCompanionSummaryBar(curY);
                curY = _cardCompanionSummary.Bottom + gap;

                layoutPathSummaryBar(curY);
                return _cardPathSummary.Bottom;
            }
            else if (_viewMode == "companion")
            {
                layoutSkinSummaryBar(curY);
                curY = _cardSkinSummary.Bottom + gap;

                _cardCompanion.Location = new Point(padX, curY);
                _cardCompanion.Width = cardW;
                int colBtnW = (int)Math.Round(124f * s);
                int colBtnY, colBtnH;
                ModernCard.ComputeHeaderControlLayout(ModernCard.GetHeaderHeight(s), (int)Math.Round(25f * s), out colBtnY, out colBtnH);
                _btnCollapseCompanion.Bounds = new Rectangle(cardW - inPad - colBtnW, colBtnY, colBtnW, colBtnH);

                int cTop = (int)Math.Round(43f * s);
                int cGap = (int)Math.Round(8f * s);
                int cW = Math.Max(100, (innerW - cGap * 3) / 4);
                int cH = (int)Math.Round(54f * s);
                if (_companionCards != null)
                {
                    for (int i = 0; i < _companionCards.Length; i++)
                    {
                        int x = inPad + i * (cW + cGap);
                        int w = (i == _companionCards.Length - 1) ? (cardW - inPad - x) : cW;
                        _companionCards[i].Location = new Point(x, cTop);
                        _companionCards[i].Size = new Size(w, cH);
                    }
                }

                int pY = cTop + cH + (int)Math.Round(10f * s);
                int pSz = (int)Math.Round(110f * s);
                _petPreview.Location = new Point(inPad, pY);
                _petPreview.Size = new Size(pSz, pSz);

                int rLeft = _petPreview.Right + (int)Math.Round(16f * s);
                int rW = Math.Max(140, cardW - inPad - rLeft);
                _lblCompanionTitle.Location = new Point(rLeft, pY + (int)Math.Round(2f * s));
                _lblCompanionTitle.Size = new Size(rW, (int)Math.Round(22f * s));
                _lblCompanionDesc.Location = new Point(rLeft, _lblCompanionTitle.Bottom + (int)Math.Round(3f * s));
                _lblCompanionDesc.Size = new Size(rW, (int)Math.Round(44f * s));
                _btnPreviewPetAct.Location = new Point(rLeft, _lblCompanionDesc.Bottom + (int)Math.Round(6f * s));
                _btnPreviewPetAct.Size = new Size((int)Math.Round(148f * s), (int)Math.Round(28f * s));

                int togW = (int)Math.Round(40f * s);
                int togH = (int)Math.Round(22f * s);
                int autoY = _petPreview.Bottom + (int)Math.Round(12f * s);
                _lblCompanionAutoTitle.Location = new Point(inPad, autoY);
                _lblCompanionAutoTitle.Size = new Size(Math.Max(180, innerW - togW - (int)Math.Round(12f * s)), togH);
                _chkCompanionAutoStart.Size = new Size(togW, togH);
                _chkCompanionAutoStart.Location = new Point(cardW - inPad - togW, autoY);
                _cardCompanion.Height = _lblCompanionAutoTitle.Bottom + (int)Math.Round(12f * s);
                curY = _cardCompanion.Bottom + gap;

                layoutPathSummaryBar(curY);
                return _cardPathSummary.Bottom;
            }
            else if (_viewMode == "path")
            {
                layoutSkinSummaryBar(curY);
                curY = _cardSkinSummary.Bottom + gap;

                layoutCompanionSummaryBar(curY);
                curY = _cardCompanionSummary.Bottom + gap;

                _cardSetup.Location = new Point(padX, curY);
                _cardSetup.Width = cardW;
                int colBtnW = (int)Math.Round(124f * s);
                int colBtnY, colBtnH;
                ModernCard.ComputeHeaderControlLayout(ModernCard.GetHeaderHeight(s), (int)Math.Round(25f * s), out colBtnY, out colBtnH);
                _btnCollapsePath.Bounds = new Rectangle(cardW - inPad - colBtnW, colBtnY, colBtnW, colBtnH);

                int btnBrowseW = (int)Math.Round(96f * s);
                int inputH = (int)Math.Round(30f * s);
                int inputGap = (int)Math.Round(8f * s);
                int y = (int)Math.Round(42f * s);
                _txtInstallRoot.Location = new Point(inPad, y);
                _txtInstallRoot.Size = new Size(Math.Max(180, innerW - btnBrowseW - inputGap), inputH);
                _btnBrowseRoot.Size = new Size(btnBrowseW, inputH);
                _btnBrowseRoot.Location = new Point(cardW - inPad - btnBrowseW, y);
                y = _txtInstallRoot.Bottom + (int)Math.Round(4f * s);
                _lblSubDirs.Location = new Point(inPad, y);
                _lblSubDirs.Size = new Size(innerW, (int)Math.Round(19f * s));
                y = _lblSubDirs.Bottom + (int)Math.Round(10f * s);

                int togW = (int)Math.Round(40f * s);
                int togH = (int)Math.Round(22f * s);
                int lblTogW = Math.Max(180, innerW - togW - (int)Math.Round(12f * s));

                _lblCustomUserDataTitle.Location = new Point(inPad, y);
                _lblCustomUserDataTitle.Size = new Size(lblTogW, togH);
                _chkCustomUserData.Size = new Size(togW, togH);
                _chkCustomUserData.Location = new Point(cardW - inPad - togW, y);
                y += togH + (int)Math.Round(4f * s);

                if (_txtCustomUserData != null && _txtCustomUserData.Visible)
                {
                    _txtCustomUserData.Location = new Point(inPad, y);
                    _txtCustomUserData.Size = new Size(Math.Max(180, innerW - btnBrowseW - inputGap), inputH);
                    _btnBrowseUserData.Size = new Size(btnBrowseW, inputH);
                    _btnBrowseUserData.Location = new Point(cardW - inPad - btnBrowseW, y);
                    y = _txtCustomUserData.Bottom + (int)Math.Round(6f * s);
                }

                _lblInstallGrammarTitle.Location = new Point(inPad, y);
                _lblInstallGrammarTitle.Size = new Size(lblTogW, togH);
                _chkInstallGrammar.Size = new Size(togW, togH);
                _chkInstallGrammar.Location = new Point(cardW - inPad - togW, y);
                y += togH + (int)Math.Round(4f * s);

                _lblOnlineTitle.Location = new Point(inPad, y);
                _lblOnlineTitle.Size = new Size(lblTogW, togH);
                _chkOnlineLatest.Size = new Size(togW, togH);
                _chkOnlineLatest.Location = new Point(cardW - inPad - togW, y);
                y += togH + (int)Math.Round(4f * s);

                _lblWeeklyTitle.Location = new Point(inPad, y);
                _lblWeeklyTitle.Size = new Size(lblTogW, togH);
                _chkWeeklyAutoUpdate.Size = new Size(togW, togH);
                _chkWeeklyAutoUpdate.Location = new Point(cardW - inPad - togW, y);
                _cardSetup.Height = _lblWeeklyTitle.Bottom + (int)Math.Round(10f * s);
                curY = _cardSetup.Bottom + gap;

                _cardSync.Location = new Point(padX, curY);
                _cardSync.Width = cardW;
                int cy = (int)Math.Round(44f * s);
                _cmbSyncPreset.Location = new Point(inPad, cy);
                _cmbSyncPreset.Size = new Size(innerW, inputH);
                if (_txtCustomSyncDir.Visible)
                {
                    int customY = _cmbSyncPreset.Bottom + (int)Math.Round(8f * s);
                    _txtCustomSyncDir.Location = new Point(inPad, customY);
                    _txtCustomSyncDir.Size = new Size(Math.Max(180, innerW - btnBrowseW - inputGap), inputH);
                    _btnBrowseSync.Size = new Size(btnBrowseW, inputH);
                    _btnBrowseSync.Location = new Point(cardW - inPad - btnBrowseW, customY);
                    _cardSync.Height = _txtCustomSyncDir.Bottom + (int)Math.Round(10f * s);
                }
                else
                {
                    _cardSync.Height = _cmbSyncPreset.Bottom + (int)Math.Round(10f * s);
                }
                return _cardSync.Bottom;
            }
            else
            {
                _cardLog.Location = new Point(padX, curY);
                _cardLog.Width = cardW;
                int padBottom = (int)Math.Round(12f * s);
                int availCardH = _bodyScroll.ClientSize.Height > 0 ? (_bodyScroll.ClientSize.Height - padTop - padBottom - 2) : (int)Math.Round(400f * s);
                _cardLog.Height = Math.Max((int)Math.Round(340f * s), availCardH);

                _pnlStepStrip.Location = new Point(inPad, (int)Math.Round(46f * s));
                _pnlStepStrip.Size = new Size(innerW, (int)Math.Round(34f * s));

                _progressBar.Location = new Point(inPad, _pnlStepStrip.Bottom + (int)Math.Round(12f * s));
                _progressBar.Size = new Size(innerW, (int)Math.Round(9f * s));
                _lblStatus.Location = new Point(inPad, _progressBar.Bottom + (int)Math.Round(8f * s));
                _lblStatus.Size = new Size(innerW, (int)Math.Round(20f * s));
                int logTop = _lblStatus.Bottom + (int)Math.Round(8f * s);
                _txtLog.Location = new Point(inPad, logTop);
                _txtLog.Size = new Size(innerW, Math.Max((int)Math.Round(120f * s), _cardLog.Height - logTop - (int)Math.Round(14f * s)));
                return _cardLog.Bottom;
            }
        }

        private void ApplyUiThemeMode(string mode)
        {
            _themeMode = InstalledState.SanitizeUiThemeMode(mode);
            ApplyThemePalette(ThemePalette.Resolve(_themeMode));
            _suppressEvents = true;
            try
            {
                int idx = _themeMode == "light" ? 0 : (_themeMode == "dark" ? 1 : 2);
                if (_segUiTheme.SelectedIndex != idx) _segUiTheme.SelectedIndex = idx;
            }
            finally { _suppressEvents = false; }
        }

        private void ApplyThemePalette(ThemePalette pal)
        {
            _palette = pal ?? ThemePalette.Light;
            UiDraw.ApplyThemeTree(this, _palette);
            if (_preview != null) _preview.PreviewDarkBackdrop = _palette.IsDark;
            if (_brandMark != null) _brandMark.Invalidate();
            if (_headerBar != null) _headerBar.Invalidate();
            if (_footerBar != null) _footerBar.Invalidate();
            if (_pnlMiniSwatch != null) _pnlMiniSwatch.Invalidate();
            if (_pnlStepStrip != null) _pnlStepStrip.Invalidate();
        }

        public void SetUiThemeModeForPreview(string mode)
        {
            ApplyUiThemeMode(mode);
        }

        public void SetViewModeForAudit(string mode)
        {
            SetViewMode(mode);
        }

        public void SetSyncPresetForAudit(int idx)
        {
            if (_cmbSyncPreset != null && idx >= 0 && idx < _cmbSyncPreset.Items.Count)
            {
                _cmbSyncPreset.SelectedIndex = idx;
            }
        }

        public void SetProgressSampleForAudit(int pct, string status, string logLine)
        {
            _installPercent = Math.Max(0, Math.Min(100, pct));
            if (_progressBar != null) _progressBar.Value = _installPercent;
            if (_lblStatus != null && status != null) _lblStatus.Text = status;
            if (_cardLog != null)
            {
                _cardLog.HeaderTitle = _installPercent >= 100 ? "安装完成" : ("正在安装" + ProductIdentity.SuiteNameZh);
                _cardLog.HeaderRightText = _installPercent + "%";
            }
            if (_txtLog != null && !string.IsNullOrEmpty(logLine))
            {
                _txtLog.Text = "• " + logLine + "\r\n";
            }
            if (_pnlStepStrip != null) _pnlStepStrip.Invalidate();
        }

        public void SetCustomUserDataForAudit(bool enabled, string path)
        {
            if (_chkCustomUserData != null) _chkCustomUserData.Checked = enabled;
            if (_txtCustomUserData != null) _txtCustomUserData.Text = path ?? "";
            UpdateSubdirPreview();
            UpdatePathSummaryText();
            LayoutContent();
        }

        public void SetInstallGrammarForAudit(bool enabled)
        {
            if (_chkInstallGrammar != null) _chkInstallGrammar.Checked = enabled;
            UpdateGrammarOptionLabels();
            UpdatePathSummaryText();
        }

        public void SelectSkinForAudit(string skinId)
        {
            SelectSkin(skinId);
        }

        public void SetCompanionChoiceForAudit(string mode, string skin)
        {
            _selectedCompanionMode = InstalledState.SanitizeCompanionMode(mode);
            _selectedPetSkin = InstalledState.SanitizePetSkin(skin);
            SyncCompanionUi();
            if (_petPreview != null) _petPreview.SetStaticForAudit();
            if (_petMiniBadge != null) _petMiniBadge.SetStaticForAudit();
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null) _companionCards[i].SetStaticForAudit();
                }
            }
        }

        private void AttachOwnIcon()
        {
            IntPtr hBig, hSmall;
            if (SystemIntegration.TryExtractOwnAppIconHandles(out hBig, out hSmall))
            {
                Icon managedIcon = null;
                try
                {
                    IntPtr primary = hBig != IntPtr.Zero ? hBig : hSmall;
                    using (Icon tmp = Icon.FromHandle(primary))
                    {
                        managedIcon = (Icon)tmp.Clone();
                    }
                    Icon = managedIcon;
                }
                catch { }

                HandleCreated += delegate { SystemIntegration.SetWindowIcons(Handle, hBig, hSmall); };
                if (IsHandleCreated) SystemIntegration.SetWindowIcons(Handle, hBig, hSmall);
                Disposed += delegate
                {
                    SystemIntegration.DestroyIconHandle(hBig);
                    SystemIntegration.DestroyIconHandle(hSmall);
                    if (managedIcon != null) { try { managedIcon.Dispose(); } catch { } }
                };
                return;
            }
            Icon fallback = SystemIntegration.LoadOwnAppIcon();
            if (fallback != null)
            {
                Icon = fallback;
                Disposed += delegate { try { fallback.Dispose(); } catch { } };
            }
        }

        private void LoadManifestLabel()
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                using (ZipArchive zip = PayloadArchive.OpenEmbeddedZip(exePath))
                {
                    PackageManifest m = PayloadArchive.ReadManifest(zip);
                    _isOnlineInstaller = string.Equals(m.InstallerMode, "online", StringComparison.OrdinalIgnoreCase);
                    if (_isOnlineInstaller)
                    {
                        _lblManifestInfo.Text = string.Format(
                            "在线安装版 v{0} · 安装时联网拉取小狼毫、雾凇词库与可选万象模型",
                            ProductIdentity.SuiteVersion);
                        if (_chkOnlineLatest != null)
                        {
                            _chkOnlineLatest.Checked = true;
                            _chkOnlineLatest.Enabled = false;
                        }
                    }
                    else
                    {
                        _lblManifestInfo.Text = string.Format(
                            "离线版 v{0} · 小狼毫 {1} · 雾凇 {2} ({3}) · 万象 {4:F0} MB",
                            ProductIdentity.SuiteVersion,
                            m.WeaselVersion,
                            m.RimeIceSha,
                            m.RimeIceDate != null && m.RimeIceDate.Length >= 10 ? m.RimeIceDate.Substring(0, 10) : "latest",
                            m.GramSize / 1048576.0);
                    }
                    UpdateGrammarOptionLabels();
                    UpdatePathSummaryText();
                }
            }
            catch
            {
                _lblManifestInfo.Text = ProductIdentity.SuiteNameZh + " v" + ProductIdentity.SuiteVersion + " · 雾凇拼音 + 万象语义模型";
            }
        }

        private void UpdateGrammarOptionLabels()
        {
            bool withGram = (_chkInstallGrammar == null || _chkInstallGrammar.Checked);
            if (_lblOnlineTitle != null)
            {
                if (_isOnlineInstaller)
                {
                    _lblOnlineTitle.Text = withGram
                        ? "在线安装模式：安装时自动获取最新版小狼毫、雾凇词库与万象模型"
                        : "在线安装模式：安装时自动获取最新版小狼毫与雾凇词库（约 20 MB，跳过模型）";
                }
                else
                {
                    _lblOnlineTitle.Text = withGram
                        ? "安装前联网检查最新版词库与模型（断网或超时自动切换至内置离线快照）"
                        : "安装前联网检查最新版雾凇词库与引擎（断网或超时自动切换至内置离线快照）";
                }
            }
            if (_lblWeeklyTitle != null)
            {
                _lblWeeklyTitle.Text = withGram
                    ? "启用每周自动静默增量更新雾凇词库与万象模型（可在配置中心随时开关）"
                    : "启用每周自动静默增量更新雾凇词库（未安装模型期间不会自动下载万象大模型）";
            }
            if (_lblStatus != null && !_isInstalling && string.IsNullOrEmpty(_installedManagerExe))
            {
                _lblStatus.Text = withGram
                    ? "准备就绪：将部署全拼输入方案、万象语义模型及配置中心"
                    : "准备就绪：将部署纯雾凇全拼方案与配置中心（未包含万象模型）";
            }
        }

        private void UpdateSubdirPreview()
        {
            string r = SystemIntegration.ExpandUserPath(_txtInstallRoot.Text).TrimEnd('\\');
            if (string.IsNullOrEmpty(r)) r = _txtInstallRoot.Text.Trim().TrimEnd('\\');
            bool isUpgrade = IsTargetingExistingInstall();
            string modeHint = isUpgrade
                ? "覆盖升级 · 保留现有配置与个人词库"
                : (_detectedExisting != null
                    ? ("新目录安装 · 不清理原目录 " + _detectedExisting.RootDir)
                    : "支持零残留卸载");
            if (_chkCustomUserData != null && _chkCustomUserData.Checked)
            {
                string u = (_txtCustomUserData != null ? SystemIntegration.ExpandUserPath(_txtCustomUserData.Text).TrimEnd('\\') : "");
                string dispU = string.IsNullOrEmpty(u) ? "请在下方指定独立 UserData 目录" : u;
                _lblSubDirs.Text = string.Format("程序：{0}（Weasel / Manager） | 词库：{1}（{2}）", r, dispU, isUpgrade ? "覆盖升级" : "独立目录");
            }
            else
            {
                _lblSubDirs.Text = string.Format("将部署至：{0}（包含 Weasel、UserData、Manager，{1}）", r, modeHint);
            }
        }

        private void OnSyncSelectionChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            _syncUserChanged = true;
            int idx = _cmbSyncPreset.SelectedIndex;
            if (idx <= 0)
            {
                _txtCustomSyncDir.Visible = false;
                _btnBrowseSync.Visible = false;
                _txtCustomSyncDir.Text = "";
                UpdatePathSummaryText();
                LayoutContent();
                return;
            }
            if (idx <= _clouds.Count)
            {
                CloudTarget ct = _clouds[idx - 1];
                _txtCustomSyncDir.Text = ct.SuggestedSyncDir ?? "";
            }
            _txtCustomSyncDir.Visible = true;
            _btnBrowseSync.Visible = true;
            UpdatePathSummaryText();
            LayoutContent();
        }

        private void SafeUi(Action action)
        {
            if (action == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (!IsDisposed) action();
                    });
                }
                else
                {
                    action();
                }
            }
            catch { }
        }

        private void AppendLog(string msg)
        {
            SafeUi(delegate { _txtLog.AppendText("• " + msg + "\r\n"); });
        }

        private void SetProgress(int pct, string text)
        {
            SafeUi(delegate
            {
                _installPercent = Math.Max(0, Math.Min(100, pct));
                _progressBar.Value = _installPercent;
                _lblStatus.Text = text;
                if (_cardLog != null)
                {
                    _cardLog.HeaderRightText = _installPercent + "%";
                }
                if (_pnlStepStrip != null) _pnlStepStrip.Invalidate();
            });
        }

        private void SetInputsEnabled(bool enabled)
        {
            _txtInstallRoot.Enabled = enabled;
            _btnBrowseRoot.Enabled = enabled;
            if (_chkCustomUserData != null) _chkCustomUserData.Enabled = enabled;
            if (_txtCustomUserData != null) _txtCustomUserData.Enabled = enabled;
            if (_btnBrowseUserData != null) _btnBrowseUserData.Enabled = enabled;
            if (_chkInstallGrammar != null) _chkInstallGrammar.Enabled = enabled;
            _chkOnlineLatest.Enabled = enabled && !_isOnlineInstaller;
            _chkWeeklyAutoUpdate.Enabled = enabled;
            if (_skinChips != null)
            {
                for (int i = 0; i < _skinChips.Length; i++)
                {
                    if (_skinChips[i] != null) _skinChips[i].Enabled = enabled;
                }
            }
            _cmbSyncPreset.Enabled = enabled;
            _txtCustomSyncDir.Enabled = enabled;
            _btnBrowseSync.Enabled = enabled;
            if (_btnExpandPath != null) _btnExpandPath.Enabled = enabled;
            if (_btnExpandSkin != null) _btnExpandSkin.Enabled = enabled;
            if (_btnCollapsePath != null) _btnCollapsePath.Enabled = enabled;
            if (_btnExpandCompanion != null) _btnExpandCompanion.Enabled = enabled;
            if (_btnCollapseCompanion != null) _btnCollapseCompanion.Enabled = enabled;
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null) _companionCards[i].Enabled = enabled;
                }
            }
            if (_chkCompanionAutoStart != null) _chkCompanionAutoStart.Enabled = enabled && (_selectedCompanionMode != "off");
            if (_btnPreviewPetAct != null) _btnPreviewPetAct.Enabled = enabled;
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_installedManagerExe))
            {
                if (_chkLaunchManager.Checked && File.Exists(_installedManagerExe))
                {
                    SystemIntegration.StartProcessNonElevatedIfPossible(_installedManagerExe, "", Path.GetDirectoryName(_installedManagerExe));
                }
                Close();
                return;
            }

            string rootDir, rootErr;
            if (!SystemIntegration.ValidateInstallRoot(_txtInstallRoot.Text, out rootDir, out rootErr))
            {
                SetViewMode("path");
                ShowMsg(rootErr, "安装目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_detectedExisting != null && !IsTargetingExistingInstall())
            {
                DialogResult changeAsk = ShowMsg(
                    "检测到本机已安装" + ProductIdentity.SuiteNameZh + "：\r\n" +
                    _detectedExisting.RootDir + "\r\n\r\n" +
                    "当前选择的目标安装目录为：\r\n" +
                    rootDir + "\r\n\r\n" +
                    "安装到新目录不会自动清理旧目录。建议保持原目录原地覆盖升级，或先彻底卸载后再更换目录。\r\n\r\n" +
                    "仍要继续安装到新目录吗？",
                    "确认更改安装目录",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2,
                    true);
                if (changeAsk != DialogResult.Yes)
                {
                    SetViewMode("path");
                    return;
                }
            }

            string customUserData = "";
            string effectiveUserData = Path.Combine(rootDir, "UserData");
            if (_chkCustomUserData != null && _chkCustomUserData.Checked)
            {
                string userDirErr;
                if (!SystemIntegration.ValidateUserDataDir(_txtCustomUserData.Text, rootDir, "", out customUserData, out userDirErr))
                {
                    SetViewMode("path");
                    ShowMsg(userDirErr, "词库数据目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                effectiveUserData = customUserData;
            }
            else if (_detectedExisting != null && _detectedExisting.HasSplitUserData && IsTargetingExistingInstall())
            {
                customUserData = effectiveUserData;
            }

            string rawSync = (_cmbSyncPreset.SelectedIndex > 0) ? _txtCustomSyncDir.Text.Trim() : "";
            string normSync, syncErr;
            if (!SystemIntegration.ValidateSyncDir(rawSync, effectiveUserData, out normSync, out syncErr))
            {
                SetViewMode("path");
                ShowMsg(syncErr, "同步目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool installGrammar = (_chkInstallGrammar == null || _chkInstallGrammar.Checked);
            bool checkOnline = _chkOnlineLatest.Checked;
            bool weeklyAuto = _chkWeeklyAutoUpdate.Checked;
            string skinChoice = _selectedSkinId;
            string compMode = _selectedCompanionMode;
            string compSkin = _selectedPetSkin;
            bool compAuto = _companionAutoStart;
            bool compChanged = _companionUserChanged;
            bool skinChanged = _skinUserChanged;
            bool syncChanged = _syncUserChanged;

            _isInstalling = true;
            _installPercent = 0;
            _progressBar.Value = 0;
            _lblStatus.Text = "正在启动一键部署流程...";
            if (_cardLog != null)
            {
                _cardLog.HeaderTitle = "正在安装" + ProductIdentity.SuiteNameZh;
                _cardLog.HeaderRightText = "0%";
            }
            if (_pnlStepStrip != null) _pnlStepStrip.Invalidate();
            if (_btnBackToConfig != null) _btnBackToConfig.Visible = false;
            _btnInstall.Text = "正在部署...";
            _btnInstall.Enabled = false;
            SetInputsEnabled(false);
            _txtLog.Clear();
            SetViewMode("progress");

            var t = new Thread(delegate()
            {
                try
                {
                    InstalledState installed = SetupProgram.ExecuteInstallPipeline(
                        rootDir,
                        checkOnline,
                        weeklyAuto,
                        normSync,
                        SetProgress,
                        AppendLog,
                        skinChoice,
                        compMode,
                        compSkin,
                        compAuto,
                        compChanged,
                        customUserData,
                        installGrammar,
                        skinChanged,
                        syncChanged);

                    _installedManagerExe = Path.Combine(installed.ManagerDir, "RimeManager.exe");
                    _isInstalling = false;
                    SafeUi(delegate
                    {
                        _installPercent = 100;
                        _progressBar.Value = 100;
                        if (_cardLog != null)
                        {
                            _cardLog.HeaderTitle = "安装完成";
                            _cardLog.HeaderRightText = "100%";
                        }
                        if (_pnlStepStrip != null) _pnlStepStrip.Invalidate();
                        if (_btnBackToConfig != null) _btnBackToConfig.Visible = false;
                        _btnInstall.Text = "完成";
                        _btnInstall.Enabled = true;
                        LayoutContent();
                        ShowMsg(
                            ProductIdentity.SuiteNameZh + "已安装并完成首次部署！\r\n" +
                            "如在输入法列表中暂未看到小狼毫引擎，按 Win+Space 切换一次即可生效。",
                            "安装成功",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    _isInstalling = false;
                    AppendLog("安装失败：" + ex.Message);
                    SafeUi(delegate
                    {
                        _lblStatus.Text = "安装出现错误，请查看下方详细日志。";
                        if (_cardLog != null) _cardLog.HeaderTitle = "安装出现错误";
                        if (_btnBackToConfig != null) _btnBackToConfig.Visible = true;
                        _btnInstall.Text = "重试安装";
                        _btnInstall.Enabled = true;
                        SetInputsEnabled(true);
                        LayoutContent();
                        ShowMsg("安装未完成：" + ex.Message, "安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
