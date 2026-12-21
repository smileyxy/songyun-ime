using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal sealed partial class MainForm : Form
    {
        private void BuildOverviewPage(Panel page)
        {
            int curY = AddPageHeader(page, "总览与更新", "查看当前输入法版本与运行状态，检查词库和语义模型更新");

            // Card 1: Status
            _cardStatus = new ModernCard
            {
                HeaderTitle = "当前版本与安装位置",
                HeaderRightText = ProductIdentity.SuiteShortZh + " v" + ProductIdentity.SuiteVersion + " · 状态正常",
                Location = new Point(20, curY),
                Size = new Size(666, 162)
            };

            _lblWeaselVer = new Label { Location = new Point(16, 44), Size = new Size(306, 22), AutoEllipsis = true, BackColor = Color.Transparent };
            _lblIceVer = new Label { Location = new Point(342, 44), Size = new Size(308, 22), AutoEllipsis = true, BackColor = Color.Transparent };
            _lblGramVer = new Label { Location = new Point(16, 70), Size = new Size(306, 22), AutoEllipsis = true, BackColor = Color.Transparent };
            _lblLastUpdate = new Label { Location = new Point(342, 70), Size = new Size(308, 22), AutoEllipsis = true, BackColor = Color.Transparent };
            _lblPaths = new Label
            {
                Location = new Point(16, 108),
                Size = new Size(634, 42),
                Tag = "muted",
                Font = UiDraw.CreateMonoFont(8.4f, FontStyle.Regular),
                BackColor = Color.Transparent
            };
            _cardStatus.Controls.AddRange(new Control[] { _lblWeaselVer, _lblIceVer, _lblGramVer, _lblLastUpdate, _lblPaths });
            _cardStatus.AddDividerAfter(_lblGramVer);

            // Card 2: Update (Plan B: header-integrated status pill + check action + 2-row dual-line list + segmented mirror)
            _cardUpdate = new ModernCard
            {
                HeaderTitle = "在线检查与自动更新",
                Location = new Point(20, 246),
                Size = new Size(666, 156)
            };

            _pnlUpdateStatusPill = new Panel
            {
                Location = new Point(166, 7),
                Size = new Size(92, 21),
                BackColor = Color.Transparent
            };
            _pnlUpdateStatusPill.Paint += delegate(object sender, PaintEventArgs pe)
            {
                if (_pnlUpdateStatusPill == null || _pnlUpdateStatusPill.Width < 20) return;
                Graphics g = pe.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(_palette.Surface);

                float s = UiDraw.GetScale(g, _cardUpdate.Font);
                ThemePalette pal = _palette ?? ThemePalette.Light;

                Color fill;
                Color border;
                Color dotCol;
                Color txtCol;
                if (_updateStatusTone == 2)
                {
                    fill = pal.AccentSoft;
                    border = Color.FromArgb(pal.IsDark ? 110 : 82, pal.Accent);
                    dotCol = pal.Accent;
                    txtCol = pal.AccentInk;
                }
                else if (_updateStatusTone == 3)
                {
                    fill = pal.DangerSoft;
                    border = pal.DangerBorder;
                    dotCol = pal.Danger;
                    txtCol = pal.Danger;
                }
                else if (_updateStatusTone == 1)
                {
                    fill = pal.SurfaceAlt;
                    border = pal.Hairline;
                    dotCol = pal.Accent;
                    txtCol = pal.AccentInk;
                }
                else
                {
                    fill = pal.SurfaceAlt;
                    border = pal.Hairline;
                    dotCol = pal.StatusGreen;
                    txtCol = pal.Muted;
                }

                RectangleF rect = new RectangleF(0f, 0f, Math.Max(4f, _pnlUpdateStatusPill.Width - 1f), Math.Max(4f, _pnlUpdateStatusPill.Height - 1f));
                using (var p = UiDraw.CreateRoundedRect(rect, rect.Height * 0.5f))
                using (var br = new SolidBrush(fill))
                using (var pen = new Pen(border, 1f))
                {
                    g.FillPath(br, p);
                    g.DrawPath(pen, p);
                }

                float dotSz = 6f * s;
                float dotX = 8f * s;
                float dotY = (_pnlUpdateStatusPill.Height - dotSz) * 0.5f;
                using (var dBr = new SolidBrush(dotCol))
                {
                    g.FillEllipse(dBr, dotX, dotY, dotSz, dotSz);
                }

                int textX = (int)Math.Round(dotX + dotSz + 5f * s);
                Rectangle textRc = new Rectangle(textX, 0, Math.Max(8, _pnlUpdateStatusPill.Width - textX - (int)Math.Round(6f * s)), _pnlUpdateStatusPill.Height);
                Font fnt = GetUpdatePillFont(_cardUpdate.Font);
                TextRenderer.DrawText(g, _updateStatusText ?? "", fnt, textRc, txtCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            };
            _toolTip.SetToolTip(_pnlUpdateStatusPill, "就绪 · 上次检查后可随时在线检查最新词库与语法模型");
            _pnlUpdateStatusPill.Click += delegate
            {
                if (_weaselReloadPillActive && Thread.VolatileRead(ref _busyFlag) == 0)
                {
                    OpenWeaselReloadDialog();
                }
            };

            _btnUpgradeSuite = new ModernButton
            {
                Text = "升级套件",
                Variant = ModernButtonVariant.Primary,
                CornerRadius = 6,
                Location = new Point(360, 5),
                Size = new Size(102, 25),
                Visible = false
            };
            _btnUpgradeSuite.Click += OnUpgradeSuiteClick;

            _btnUpgradeWeasel = new ModernButton
            {
                Text = "升级引擎",
                Variant = ModernButtonVariant.Primary,
                CornerRadius = 6,
                Location = new Point(468, 5),
                Size = new Size(92, 25),
                Visible = false
            };
            _btnUpgradeWeasel.Click += OnUpgradeWeaselClick;

            _btnCheckUpdate = new ModernButton
            {
                Text = "立即检查",
                Variant = ModernButtonVariant.Secondary,
                CornerRadius = 6,
                Location = new Point(568, 5),
                Size = new Size(82, 25)
            };
            _btnCheckUpdate.Click += OnCheckAndUpdateClick;

            _lblWeeklyTitle = new Label
            {
                Text = "定时自动静默更新",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblWeeklySub = new Label
            {
                Text = "自动拉取最新词库与模型，发现引擎或套件新版仅气泡提示，不打断输入",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _chkWeeklyAutoUpdate = new ModernToggle
            {
                Checked = _state.AutoUpdateWeekly,
                Size = new Size(40, 22)
            };
            _chkWeeklyAutoUpdate.CheckedChanged += OnWeeklyTaskChanged;

            _chkAutoUpdateDicts = new ModernToggle
            {
                Checked = _state.AutoUpdateDictsAndModel,
                Size = new Size(34, 19)
            };
            _chkAutoUpdateDicts.CheckedChanged += delegate
            {
                if (_suppressTaskEvents) return;
                _state.AutoUpdateDictsAndModel = _chkAutoUpdateDicts.Checked;
                try { SaveStateSafe(); } catch { }
                UpdateUpdateScheduleDirtyUi();
                ShowToast(_state.AutoUpdateDictsAndModel
                    ? "已开启「自动更新词库与模型」"
                    : "已关闭「自动更新词库与模型」（仅保留检查提醒）", false);
            };
            _lblAutoUpdateDicts = new Label
            {
                Text = "自动更新词库与模型",
                Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular),
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblAutoUpdateDicts.Click += delegate
            {
                if (_chkAutoUpdateDicts != null && _chkAutoUpdateDicts.Enabled) _chkAutoUpdateDicts.Checked = !_chkAutoUpdateDicts.Checked;
            };
            _toolTip.SetToolTip(_lblAutoUpdateDicts, "按上方计划自动拉取并部署雾凇词库与万象语法模型；关闭后跳过自动拉取");

            _chkAutoUpdateSuite = new ModernToggle
            {
                Checked = _state.AutoUpdateSuiteSilent,
                Size = new Size(34, 19)
            };
            _chkAutoUpdateSuite.CheckedChanged += delegate
            {
                if (_suppressTaskEvents) return;
                _state.AutoUpdateSuiteSilent = _chkAutoUpdateSuite.Checked;
                try { SaveStateSafe(); } catch { }
                UpdateUpdateScheduleDirtyUi();
                ShowToast(_state.AutoUpdateSuiteSilent
                    ? "已开启「自动静默升级松韵套件」（仅免 UAC 且配置中心关闭时执行）"
                    : "已关闭「自动静默升级松韵套件」（发现新版将气泡提醒）", false);
            };
            _lblAutoUpdateSuite = new Label
            {
                Text = "自动静默升级松韵套件",
                Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular),
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblAutoUpdateSuite.Click += delegate
            {
                if (_chkAutoUpdateSuite != null && _chkAutoUpdateSuite.Enabled) _chkAutoUpdateSuite.Checked = !_chkAutoUpdateSuite.Checked;
            };
            _toolTip.SetToolTip(_lblAutoUpdateSuite, "仅在程序目录支持免 UAC 写入且配置中心未打开时后台原地升级；不满足条件时自动回退为气泡提醒，小狼毫引擎始终需手动确认");

            _lblUpdateSchedCap = new Label
            {
                Text = "计划：",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular),
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _cmbUpdateFreq = new ModernSelect
            {
                Size = new Size(84, 28)
            };
            _cmbUpdateFreq.AddRange(new object[] { "每天", "每周", "每月" });
            _cmbUpdateFreq.SelectedIndexChanged += delegate
            {
                if (_suppressTaskEvents) return;
                int fIdx = _cmbUpdateFreq.SelectedIndex;
                string freq = (fIdx >= 0 && fIdx < UpdateFreqKeys.Length) ? UpdateFreqKeys[fIdx] : "weekly";
                _suppressTaskEvents = true;
                try
                {
                    if (freq == "weekly") PopulateUpdateDayItems("weekly", _state != null ? _state.AutoUpdateDayOfWeek : 0);
                    else if (freq == "monthly") PopulateUpdateDayItems("monthly", _state != null ? _state.AutoUpdateDayOfMonth : 1);
                }
                finally
                {
                    _suppressTaskEvents = false;
                }
                UpdateUpdateScheduleDirtyUi();
                if (_activePageIndex == 0 && !_inLayout) LayoutActivePage();
            };

            _cmbUpdateDay = new ModernSelect
            {
                Size = new Size(84, 28)
            };
            _cmbUpdateDay.SelectedIndexChanged += delegate
            {
                if (_suppressTaskEvents) return;
                UpdateUpdateScheduleDirtyUi();
            };

            _dtpUpdateTime = new ModernTimePicker
            {
                Size = new Size(92, 28),
                TimeHHmm = InstalledState.SanitizeTimeHHmm(_state.AutoUpdateTime, "12:30")
            };
            _toolTip.SetToolTip(_dtpUpdateTime, "点击时/分直接键盘输入数字（如 1230），也可使用滚轮或上下键微调");
            _dtpUpdateTime.TimeChanged += delegate
            {
                if (_suppressTaskEvents) return;
                UpdateUpdateScheduleDirtyUi();
            };

            _btnApplyUpdateSched = new ModernButton
            {
                Text = "已生效",
                Variant = ModernButtonVariant.Secondary,
                CornerRadius = 6,
                Size = new Size(86, 28),
                Enabled = false
            };
            _btnApplyUpdateSched.Click += OnApplyUpdateScheduleClick;

            _updateDiv1 = new Panel
            {
                Tag = "hairline",
                Size = new Size(634, 1)
            };

            _lblMirrorTitle = new Label
            {
                Text = "更新下载线路",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblMirrorSub = new Label
            {
                Text = GetMirrorModeSubtitle(_state.MirrorMode),
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _segMirrorMode = new ModernSegmented
            {
                Items = new string[] { "自动优选", "官方直连", "自定义" },
                Size = new Size(228, 28)
            };
            _segMirrorMode.SelectedIndexChanged += OnMirrorChanged;

            _lblCustomMirror = new Label
            {
                Text = "镜像前缀地址：",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular),
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                Visible = false
            };
            _txtCustomMirror = new ModernInputBox
            {
                Size = new Size(512, 30),
                Text = _state.CustomMirrorPrefix ?? "",
                PlaceholderText = "https://mirror.example.com/",
                Visible = false
            };
            _txtCustomMirror.Leave += delegate
            {
                _state.CustomMirrorPrefix = _txtCustomMirror.Text.Trim();
                try { SaveStateSafe(); } catch { }
            };

            _cardUpdate.Controls.AddRange(new Control[]
            {
                _pnlUpdateStatusPill, _btnUpgradeSuite, _btnUpgradeWeasel, _btnCheckUpdate,
                _lblWeeklyTitle, _lblWeeklySub, _chkWeeklyAutoUpdate,
                _lblUpdateSchedCap, _cmbUpdateFreq, _cmbUpdateDay, _dtpUpdateTime, _btnApplyUpdateSched,
                _chkAutoUpdateDicts, _lblAutoUpdateDicts, _chkAutoUpdateSuite, _lblAutoUpdateSuite,
                _updateDiv1,
                _lblMirrorTitle, _lblMirrorSub, _segMirrorMode,
                _lblCustomMirror, _txtCustomMirror
            });
            SyncOverviewUpdateControlsFromState();

            // Card 3: Quick actions
            _cardOverviewOps = new ModernCard
            {
                HeaderTitle = "常用快捷操作",
                Location = new Point(20, 436),
                Size = new Size(666, 98)
            };

            _btnOverviewSync = new ModernButton { Text = "立即同步词库", Variant = ModernButtonVariant.Secondary, Location = new Point(16, 48), Size = new Size(150, 34) };
            _btnOverviewSync.Click += delegate { OnOverviewQuickSyncClick(); };

            _btnPhrase = new ModernButton { Text = "管理自定义短语", Variant = ModernButtonVariant.Secondary, Location = new Point(178, 48), Size = new Size(150, 34) };
            _btnPhrase.Click += delegate
            {
                SelectPage(4);
                SelectToolsSubTab(0);
            };

            _btnOverviewRestart = new ModernButton { Text = "重启小狼毫服务", Variant = ModernButtonVariant.Secondary, Location = new Point(340, 48), Size = new Size(150, 34) };
            _btnOverviewRestart.Click += delegate { ExecuteRestartWeaselAsync(); };

            _btnBackupConfig = new ModernButton { Text = "一键备份配置", Variant = ModernButtonVariant.Secondary, Location = new Point(502, 48), Size = new Size(148, 34) };
            _btnBackupConfig.Click += delegate { OnExportBackupConfigClick(); };

            _cardOverviewOps.Controls.AddRange(new Control[]
            {
                _btnOverviewSync, _btnPhrase, _btnOverviewRestart, _btnBackupConfig
            });

            page.Controls.AddRange(new Control[] { _cardStatus, _cardUpdate, _cardOverviewOps });
        }

        private static string GetMirrorModeSubtitle(string mirrorMode)
        {
            if (mirrorMode == "github") return "仅直接连接 GitHub 官方源检查并下载，不经第三方镜像";
            if (mirrorMode == "custom") return "通过下方填入的自定义镜像地址前缀代理下载词库与模型";
            return "官方 GitHub 直连优先，受阻时自动切换国内镜像备用";
        }

        private void PopulateUpdateDayItems(string freq, int selectedValue)
        {
            if (_cmbUpdateDay == null) return;
            string kind = (freq == "monthly") ? "monthly" : "weekly";
            if (_populatedUpdateDayKind != kind)
            {
                _cmbUpdateDay.ClearItems();
                if (kind == "monthly")
                {
                    var items = new object[28];
                    for (int d = 1; d <= 28; d++) items[d - 1] = "每月 " + d + " 日";
                    _cmbUpdateDay.AddRange(items);
                }
                else
                {
                    _cmbUpdateDay.AddRange(WeekdayLabelsZh);
                }
                _populatedUpdateDayKind = kind;
            }
            if (kind == "monthly")
            {
                _cmbUpdateDay.SelectedIndex = InstalledState.SanitizeDayOfMonth(selectedValue) - 1;
            }
            else
            {
                _cmbUpdateDay.SelectedIndex = InstalledState.SanitizeDayOfWeek(selectedValue);
            }
        }

        private void GetSelectedUpdateSchedule(out string freq, out int dayOfWeek, out int dayOfMonth, out string timeHHmm)
        {
            int fIdx = _cmbUpdateFreq != null ? _cmbUpdateFreq.SelectedIndex : 1;
            freq = (fIdx >= 0 && fIdx < UpdateFreqKeys.Length) ? UpdateFreqKeys[fIdx] : "weekly";
            dayOfWeek = _state != null ? InstalledState.SanitizeDayOfWeek(_state.AutoUpdateDayOfWeek) : 0;
            dayOfMonth = _state != null ? InstalledState.SanitizeDayOfMonth(_state.AutoUpdateDayOfMonth) : 1;
            if (_cmbUpdateDay != null && _cmbUpdateDay.SelectedIndex >= 0)
            {
                if (freq == "monthly") dayOfMonth = InstalledState.SanitizeDayOfMonth(_cmbUpdateDay.SelectedIndex + 1);
                else if (freq == "weekly") dayOfWeek = InstalledState.SanitizeDayOfWeek(_cmbUpdateDay.SelectedIndex);
            }
            string rawTime = _dtpUpdateTime != null ? _dtpUpdateTime.TimeHHmm : (_state != null ? _state.AutoUpdateTime : "12:30");
            timeHHmm = InstalledState.SanitizeTimeHHmm(rawTime, "12:30");
        }

        private void UpdateUpdateScheduleDirtyUi()
        {
            bool enabled = _chkWeeklyAutoUpdate != null && _chkWeeklyAutoUpdate.Checked;
            string freq;
            int dow, dom;
            string timeHHmm;
            GetSelectedUpdateSchedule(out freq, out dow, out dom, out timeHHmm);

            bool showRow = enabled;
            bool showDay = enabled && (freq == "weekly" || freq == "monthly");
            if (_lblUpdateSchedCap != null) _lblUpdateSchedCap.Visible = showRow;
            if (_cmbUpdateFreq != null) _cmbUpdateFreq.Visible = showRow;
            if (_cmbUpdateDay != null) _cmbUpdateDay.Visible = showDay;
            if (_dtpUpdateTime != null) _dtpUpdateTime.Visible = showRow;
            if (_btnApplyUpdateSched != null) _btnApplyUpdateSched.Visible = showRow;
            if (_chkAutoUpdateDicts != null) _chkAutoUpdateDicts.Visible = showRow;
            if (_lblAutoUpdateDicts != null) _lblAutoUpdateDicts.Visible = showRow;
            if (_chkAutoUpdateSuite != null) _chkAutoUpdateSuite.Visible = showRow;
            if (_lblAutoUpdateSuite != null) _lblAutoUpdateSuite.Visible = showRow;

            bool dirty = false;
            if (enabled && _state != null)
            {
                string stFreq = InstalledState.SanitizeUpdateFreq(_state.AutoUpdateFreq);
                string stTime = InstalledState.SanitizeTimeHHmm(_state.AutoUpdateTime, "12:30");
                dirty = (freq != stFreq) || (timeHHmm != stTime);
                if (!dirty && freq == "weekly") dirty = (dow != InstalledState.SanitizeDayOfWeek(_state.AutoUpdateDayOfWeek));
                if (!dirty && freq == "monthly") dirty = (dom != InstalledState.SanitizeDayOfMonth(_state.AutoUpdateDayOfMonth));
            }
            _updateSchedDirty = dirty;

            bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
            if (_chkAutoUpdateDicts != null) _chkAutoUpdateDicts.Enabled = notBusy && enabled;
            if (_chkAutoUpdateSuite != null) _chkAutoUpdateSuite.Enabled = notBusy && enabled;
            if (_cmbUpdateFreq != null) _cmbUpdateFreq.Enabled = notBusy && enabled;
            if (_cmbUpdateDay != null) _cmbUpdateDay.Enabled = notBusy && showDay;
            if (_dtpUpdateTime != null) _dtpUpdateTime.Enabled = notBusy && enabled;
            if (_btnApplyUpdateSched != null)
            {
                _btnApplyUpdateSched.Variant = dirty ? ModernButtonVariant.Primary : ModernButtonVariant.Secondary;
                _btnApplyUpdateSched.Text = dirty ? "应用计划" : "已生效";
                _btnApplyUpdateSched.Enabled = notBusy && enabled && dirty;
            }
            if (_lblWeeklySub != null)
            {
                if (!enabled)
                {
                    _lblWeeklySub.Text = "已关闭 · 开启后可按每天、每周或每月后台静默检查更新";
                }
                else
                {
                    string summary = InstalledState.FormatUpdateScheduleSummary(freq, dow, dom, timeHHmm);
                    bool dOn = _chkAutoUpdateDicts == null || _chkAutoUpdateDicts.Checked;
                    bool sOn = _chkAutoUpdateSuite == null || _chkAutoUpdateSuite.Checked;
                    string actionNote = (dOn && sOn)
                        ? "自动更新词库与静默升级套件（小狼毫仅提醒）"
                        : (dOn ? "自动更新词库，套件与小狼毫仅提醒" : (sOn ? "静默升级套件，词库与小狼毫仅提醒" : "仅检查并提醒新版"));
                    _lblWeeklySub.Text = dirty
                        ? ("待生效计划：" + summary + "（请点击右侧「应用计划」写入系统任务）")
                        : ("当前计划：" + summary + " · " + actionNote);
                }
            }
        }

        private void SyncOverviewUpdateControlsFromState()
        {
            string mode = (_state != null && !string.IsNullOrEmpty(_state.MirrorMode)) ? _state.MirrorMode : "auto";
            int segIdx = (mode == "github") ? 1 : (mode == "custom" ? 2 : 0);
            _suppressMirrorEvents = true;
            _suppressTaskEvents = true;
            try
            {
                if (_segMirrorMode != null) _segMirrorMode.SelectedIndex = segIdx;
                if (_lblMirrorSub != null) _lblMirrorSub.Text = GetMirrorModeSubtitle(mode);
                bool showCustom = (segIdx == 2);
                if (_lblCustomMirror != null) _lblCustomMirror.Visible = showCustom;
                if (_txtCustomMirror != null)
                {
                    _txtCustomMirror.Visible = showCustom;
                    _txtCustomMirror.Text = (_state != null && _state.CustomMirrorPrefix != null) ? _state.CustomMirrorPrefix : "";
                }

                if (_chkWeeklyAutoUpdate != null && _state != null)
                {
                    _chkWeeklyAutoUpdate.Checked = _state.AutoUpdateWeekly;
                }
                if (_chkAutoUpdateDicts != null && _state != null)
                {
                    _chkAutoUpdateDicts.Checked = _state.AutoUpdateDictsAndModel;
                }
                if (_chkAutoUpdateSuite != null && _state != null)
                {
                    _chkAutoUpdateSuite.Checked = _state.AutoUpdateSuiteSilent;
                }
                string freq = _state != null ? InstalledState.SanitizeUpdateFreq(_state.AutoUpdateFreq) : "weekly";
                int dow = _state != null ? InstalledState.SanitizeDayOfWeek(_state.AutoUpdateDayOfWeek) : 0;
                int dom = _state != null ? InstalledState.SanitizeDayOfMonth(_state.AutoUpdateDayOfMonth) : 1;
                string timeHHmm = _state != null ? InstalledState.SanitizeTimeHHmm(_state.AutoUpdateTime, "12:30") : "12:30";
                if (_cmbUpdateFreq != null)
                {
                    int fIdx = Array.IndexOf(UpdateFreqKeys, freq);
                    _cmbUpdateFreq.SelectedIndex = fIdx >= 0 ? fIdx : 1;
                }
                PopulateUpdateDayItems(freq, freq == "monthly" ? dom : dow);
                if (_dtpUpdateTime != null)
                {
                    _dtpUpdateTime.TimeHHmm = timeHHmm;
                }
                UpdateUpdateScheduleDirtyUi();
            }
            finally
            {
                _suppressTaskEvents = false;
                _suppressMirrorEvents = false;
            }
        }

        private void LaunchWeaselDeployerOfficial()
        {
            string resolvedDir = SystemIntegration.ResolveWeaselDir(_state.WeaselDir, _state.RootDir);
            string deployer = Path.Combine(resolvedDir, "WeaselDeployer.exe");
            if (File.Exists(deployer))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = deployer, WorkingDirectory = resolvedDir, UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    ShowMsg("无法启动小狼毫官方设定：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                ShowMsg("未找到 WeaselDeployer.exe：" + deployer, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BuildPerfPage(Panel page)
        {
            AddPageHeader(page, "性能方案", "根据电脑配置选择响应模式，或展开高级选项微调词库与联想能力");

            // Card 1: 2x2 preset cards
            _cardPerfPresets = new ModernCard
            {
                HeaderTitle = "快捷响应模式",
                Location = new Point(20, 72),
                Size = new Size(666, 250)
            };

            string[] titles = new string[] { "流畅跟手", "极速响应", "精准整句", "极简省内存" };
            string[] badges = new string[] { "默认", "低延迟", "高准度", "低占用" };
            string[] metas = new string[]
            {
                "完整词库 · 整句语义 · 长句防卡顿均衡",
                "轻量词库 · 极简管线 · 超长句极速不卡",
                "深度整句重排 · 长句首选命中率更高",
                "关闭语义大模型 · 仅约 42 MB 常驻内存"
            };
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                int idxCaptured = i;
                var pc = new ModernPresetCard
                {
                    CardTitle = titles[i],
                    BadgeText = badges[i],
                    MetaText = metas[i],
                    Location = new Point(16 + col * 323, 46 + row * 72),
                    Size = new Size(311, 64)
                };
                pc.Click += delegate { OnPerfPresetCardClicked(idxCaptured); };
                _presetCards[i] = pc;
                _cardPerfPresets.Controls.Add(pc);
            }

            _lblPresetDesc = new Label
            {
                Location = new Point(16, 192),
                Size = new Size(634, 44),
                Tag = "muted",
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            _cardPerfPresets.Controls.Add(_lblPresetDesc);

            // Card 1b: Wanxiang LTS semantic model lifecycle card (always visible)
            _cardPerfGrammar = new ModernCard
            {
                HeaderTitle = "万象语义大模型 (LTS)",
                Location = new Point(20, 334),
                Size = new Size(666, 94)
            };

            _btnGrammarInstall = new ModernButton
            {
                Text = "一键下载并启用 (~366 MB)",
                Variant = ModernButtonVariant.Primary,
                CornerRadius = 6,
                Location = new Point(464, 5),
                Size = new Size(186, 25),
                Visible = false
            };
            _btnGrammarInstall.Click += OnInstallGrammarModelClick;

            _btnGrammarRemove = new ModernButton
            {
                Text = "移除模型释放空间",
                Variant = ModernButtonVariant.Secondary,
                CornerRadius = 6,
                Location = new Point(514, 5),
                Size = new Size(136, 25),
                Visible = false
            };
            _btnGrammarRemove.Click += OnRemoveGrammarModelClick;

            _chkGrammarEnabled = new ModernToggle();
            _chkGrammarEnabled.CheckedChanged += OnGrammarToggleChanged;
            _lblGramCardTitle = MakeDualLineToggleRow(_cardPerfGrammar, 16, 44,
                "万象语义大模型（整句智能重排）",
                "结合上下文语义优化长句候选排序，切换后需点右下角部署生效",
                _chkGrammarEnabled, 666, out _lblGramCardSub);
            _cardPerfGrammar.Controls.Add(_btnGrammarInstall);
            _cardPerfGrammar.Controls.Add(_btnGrammarRemove);

            // Card 2: Collapsible advanced tuning drawer
            _cardPerfAdv = new ModernCard
            {
                HeaderTitle = "高级引擎与词库微调",
                Location = new Point(20, 440),
                Size = new Size(666, 82)
            };

            _btnTogglePerfAdv = new ModernButton
            {
                Text = "展开高级微调 ▾",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(522, 5),
                Size = new Size(128, 25)
            };
            _btnTogglePerfAdv.Click += delegate
            {
                SetAdvPerfExpandedForPreview(!_advPerfExpanded);
            };
            _cardPerfAdv.Controls.Add(_btnTogglePerfAdv);

            _lblPerfAdvCollapsed = new Label
            {
                Text = "当前使用预设参数。点击右上角「展开高级微调」可单独调整运行引擎、词库范围、简拼规则与内存预热。",
                Tag = "muted",
                Location = new Point(16, 46),
                Size = new Size(634, 22),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            _cardPerfAdv.Controls.Add(_lblPerfAdvCollapsed);

            _pnlPerfAdvBody = new Panel
            {
                Location = new Point(16, 46),
                Size = new Size(634, 710),
                Visible = false,
                Tag = "surface",
                BackColor = _palette.Surface
            };

            _lblPipelineCaption = MakeCaptionLabel("运行引擎：", 0, 2, 86, 26);
            _segEnginePipeline = new ModernSegmented
            {
                Items = new string[] { "均衡扩展引擎（支持快捷工具）", "极速精简引擎（关闭插件·极快）" },
                Location = new Point(92, 0),
                Size = new Size(542, 30)
            };
            _segEnginePipeline.SelectedIndexChanged += delegate { OnPerfKnobChanged(null, EventArgs.Empty); };

            _lblDictScaleCaption = MakeCaptionLabel("词库范围：", 0, 40, 86, 26);
            _segDictScale = new ModernSegmented
            {
                Items = new string[] { "完整词库（词汇最丰富）", "精选词库（剔除网络热词·更快）" },
                Location = new Point(92, 38),
                Size = new Size(542, 30)
            };
            _segDictScale.SelectedIndexChanged += delegate { OnPerfKnobChanged(null, EventArgs.Empty); };

            _perfDiv1 = new Panel { Location = new Point(0, 78), Size = new Size(634, 1), Tag = "hairline", BackColor = _palette.Hairline };

            _chkRadicalLookup = new ModernToggle();
            _chkRadicalLookup.CheckedChanged += OnPerfKnobChanged;
            _lblRadicalTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 88,
                "部件拆字查词",
                "支持输入 uU 用偏旁部首查生僻字，并启用辅助拆字过滤",
                _chkRadicalLookup, 634, out _lblRadicalSub);

            _chkTraditionalize = new ModernToggle();
            _chkTraditionalize.CheckedChanged += OnPerfKnobChanged;
            _lblTradTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 138,
                "简体与繁体一键切换",
                "允许通过快捷键 Ctrl+Shift+4 随时切换简体或繁体中文输出",
                _chkTraditionalize, 634, out _lblTradSub);

            _chkSuperAbbrev = new ModernToggle();
            _chkSuperAbbrev.CheckedChanged += OnPerfKnobChanged;
            _lblSuperAbbrevTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 188,
                "超级简拼输入",
                "支持首字母缩写输入长词（如输入 wsm 出「为什么」）；关闭可大幅压低长句延迟",
                _chkSuperAbbrev, 634, out _lblSuperAbbrevSub);

            _chkWordCompletion = new ModernToggle();
            _chkWordCompletion.CheckedChanged += OnPerfKnobChanged;
            _lblWordCompTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 238,
                "长词自动补全（4 字以上）",
                "开启后输入超长词可自动补全后缀，但连续快打长句易明显变卡（默认关闭）",
                _chkWordCompletion, 634, out _lblWordCompSub);

            _chkTypoTolerance = new ModernToggle();
            _chkTypoTolerance.CheckedChanged += OnPerfKnobChanged;
            _lblTypoTolTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 288,
                "拼音误触容错规则",
                "自动纠正邻键误按（如 ang/agn）；关闭可进一步压低超长句峰值延迟",
                _chkTypoTolerance, 634, out _lblTypoTolSub);

            _perfDiv2 = new Panel { Location = new Point(0, 240), Size = new Size(634, 1), Tag = "hairline", BackColor = _palette.Hairline };

            _chkContextual = new ModernToggle();
            _chkContextual.CheckedChanged += OnPerfKnobChanged;
            _lblContextualTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 250,
                "上下文智能联想",
                "结合已上屏前文与标点预测下词；默认关闭可避免「逗号+我→喔」误偏且响应更干脆",
                _chkContextual, 634, out _lblContextualSub);

            _lblCollocCaption = MakeCaptionLabel("词组搭配长度 (2~8 字)：", 0, 354, 174, 24);
            _sldCollocMax = new ModernSlider
            {
                Minimum = 2,
                Maximum = 8,
                Value = 4,
                ValueSuffix = " 字",
                ReadoutWidth = 54,
                Location = new Point(180, 352),
                Size = new Size(454, 28)
            };
            _sldCollocMax.ValueChanged += OnPerfKnobChanged;

            _lblHomoPCaption = MakeCaptionLabel("同音候选深度 (1~10)：", 0, 388, 174, 24);
            _sldMaxHomophones = new ModernSlider
            {
                Minimum = 1,
                Maximum = 10,
                Value = 5,
                ValueSuffix = " 个",
                ReadoutWidth = 54,
                Location = new Point(180, 386),
                Size = new Size(454, 28)
            };
            _sldMaxHomophones.ValueChanged += OnPerfKnobChanged;

            _lblHomoGCaption = MakeCaptionLabel("同形候选深度 (1~10)：", 0, 422, 174, 24);
            _sldMaxHomographs = new ModernSlider
            {
                Minimum = 1,
                Maximum = 10,
                Value = 5,
                ValueSuffix = " 个",
                ReadoutWidth = 54,
                Location = new Point(180, 420),
                Size = new Size(454, 28)
            };
            _sldMaxHomographs.ValueChanged += OnPerfKnobChanged;

            _perfDiv3 = new Panel { Location = new Point(0, 456), Size = new Size(634, 1), Tag = "hairline", BackColor = _palette.Hairline };

            string initDiskText = "磁盘状态：正在后台检测存储介质类型...";
            _lblDiskHint = new Label
            {
                Text = initDiskText,
                Tag = "muted",
                Location = new Point(0, 466),
                Size = new Size(634, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            _toolTip.SetToolTip(_lblDiskHint, initDiskText);

            RefreshDiskMediaHintAsync();

            _chkWarmupCache = new ModernToggle();
            _chkWarmupCache.CheckedChanged += OnPerfKnobChanged;
            _lblWarmupTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 494,
                "后台词库预热",
                "开机、唤醒及部署后自动将词库与模型读入内存，消除冷启动寻道卡顿",
                _chkWarmupCache, 634, out _lblWarmupSub);

            _chkHighPriority = new ModernToggle();
            _chkHighPriority.CheckedChanged += OnPerfKnobChanged;
            _lblHighPrioTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 544,
                "输入法服务高优先级",
                "系统高负载时优先调度打字响应（开机持续保持生效，不影响游戏显卡帧率）",
                _chkHighPriority, 634, out _lblHighPrioSub);

            _chkSlimFontChain = new ModernToggle();
            _chkSlimFontChain.CheckedChanged += OnPerfKnobChanged;
            _lblSlimFontTitle = MakeDualLineToggleRow(_pnlPerfAdvBody, 0, 594,
                "精简字体查找链",
                "优先使用微软雅黑渲染候选字形，减少生僻字跨字体查找耗时",
                _chkSlimFontChain, 634, out _lblSlimFontSub);

            _btnWarmupNow = new ModernButton
            {
                Text = "立即预热与提权",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(0, 650),
                Size = new Size(146, 30)
            };
            _btnWarmupNow.Click += OnWarmupNowClick;

            _lblWarmupBtnHint = new Label
            {
                Text = "马上将常用词库与语义模型加载进内存，并同步提升后台服务响应优先级",
                Tag = "muted",
                Location = new Point(158, 654),
                Size = new Size(476, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _pnlPerfAdvBody.Controls.AddRange(new Control[]
            {
                _lblPipelineCaption, _segEnginePipeline,
                _lblDictScaleCaption, _segDictScale,
                _perfDiv1,
                _perfDiv2,
                _lblCollocCaption, _sldCollocMax,
                _lblHomoPCaption, _sldMaxHomophones,
                _lblHomoGCaption, _sldMaxHomographs,
                _perfDiv3,
                _lblDiskHint,
                _btnWarmupNow, _lblWarmupBtnHint
            });

            _cardPerfAdv.Controls.Add(_pnlPerfAdvBody);
            page.Controls.AddRange(new Control[] { _cardPerfPresets, _cardPerfGrammar, _cardPerfAdv });
            LoadPerfControlsFromState();
        }

        private void RefreshDiskMediaHintAsync()
        {
            if (_lblDiskHint == null) return;
            string probeUserDir = _state != null ? _state.UserDataDir : "";
            var diskProbeThread = new Thread(delegate()
            {
                string mediaHint = SystemIntegration.DetectDriveMediaHint(probeUserDir);
                string diskText;
                string diskTag;
                if (mediaHint == "HDD")
                {
                    diskText = "磁盘状态：词库位于机械硬盘 — 强烈建议保持「后台词库预热」与「输入法服务高优先级」。";
                    diskTag = "accent";
                }
                else if (mediaHint == "SSD")
                {
                    diskText = "磁盘状态：词库位于固态硬盘 — 读写迅速，可自由选择「流畅跟手」或「精准整句」。";
                    diskTag = "info";
                }
                else
                {
                    diskText = "磁盘状态：已针对当前存储介质自动均衡响应速度与长句准确率。";
                    diskTag = "muted";
                }
                SafeUi(delegate
                {
                    if (_lblDiskHint != null && !_lblDiskHint.IsDisposed)
                    {
                        _lblDiskHint.Text = diskText;
                        _lblDiskHint.Tag = diskTag;
                        _toolTip.SetToolTip(_lblDiskHint, diskText);
                        UpdateDiskHintTheme();
                    }
                });
            });
            diskProbeThread.IsBackground = true;
            diskProbeThread.Start();
        }

        private void UpdateDiskHintTheme()
        {
            if (_lblDiskHint == null) return;
            string tag = _lblDiskHint.Tag as string ?? "muted";
            if (tag == "accent") _lblDiskHint.ForeColor = _palette.AccentInk;
            else if (tag == "info") _lblDiskHint.ForeColor = _palette.InfoBlue;
            else _lblDiskHint.ForeColor = _palette.Muted;
        }

        private void LoadPerfControlsFromState()
        {
            _suppressPresetEvents = true;
            try
            {
                bool hasGram = SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
                if (!hasGram)
                {
                    _state.GrammarEnabled = false;
                }
                _segEnginePipeline.SelectedIndex = InstalledState.SanitizeEnginePipelineMode(_state.EnginePipelineMode) == "cpp" ? 1 : 0;
                _segDictScale.SelectedIndex = InstalledState.SanitizeDictScale(_state.DictScale) == "slim" ? 1 : 0;
                _chkRadicalLookup.Checked = _state.RadicalLookupEnabled;
                _chkTraditionalize.Checked = _state.TraditionalizeEnabled;
                _chkSuperAbbrev.Checked = !_state.DisableSuperAbbrev;
                _chkWordCompletion.Checked = _state.WordCompletionEnabled;
                _chkTypoTolerance.Checked = _state.SpellingTypoTolerance;

                _chkGrammarEnabled.Checked = hasGram && _state.GrammarEnabled;
                _sldCollocMax.Value = Math.Max(2, Math.Min(8, _state.CollocationMaxLength));
                _sldMaxHomophones.Value = Math.Max(1, Math.Min(10, _state.MaxHomophones));
                _sldMaxHomographs.Value = Math.Max(1, Math.Min(10, _state.MaxHomographs));
                _chkContextual.Checked = _state.ContextualSuggestions;
                _chkWarmupCache.Checked = _state.WarmupCache;
                _chkHighPriority.Checked = _state.HighPriorityServer;
                _chkSlimFontChain.Checked = _state.SlimFontChain;

                string detected = _state.DetectPerfProfile();
                SelectPresetCardById(detected);
                UpdateGrammarCardUi();
                UpdateGrammarSubControlsEnabled();
                UpdatePresetDescriptionLabel(detected);
            }
            finally
            {
                _suppressPresetEvents = false;
            }
        }

        private void UpdateGrammarCardUi()
        {
            if (_cardPerfGrammar == null) return;
            bool hasGram = SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
            long sz = hasGram ? (_state.GramSize > 0 ? _state.GramSize : SystemIntegration.GetGrammarModelFileSize(_state.UserDataDir)) : 0;
            bool toggleOn = hasGram && _chkGrammarEnabled != null && _chkGrammarEnabled.Checked;

            if (_btnGrammarInstall != null) _btnGrammarInstall.Visible = !hasGram;
            if (_btnGrammarRemove != null) _btnGrammarRemove.Visible = hasGram;

            if (!hasGram)
            {
                _cardPerfGrammar.HeaderRightText = "未安装";
                if (_lblGramCardTitle != null) _lblGramCardTitle.Text = "未安装万象 LTS 语义模型（当前纯雾凇词库运行）";
                if (_lblGramCardSub != null) _lblGramCardSub.Text = "点右上角按钮在线下载（~366 MB）；未安装期间自动更新不会下载该模型。";
            }
            else if (toggleOn)
            {
                _cardPerfGrammar.HeaderRightText = string.Format("已启用 · {0:F0} MB", sz / 1048576.0);
                if (_lblGramCardTitle != null) _lblGramCardTitle.Text = "已安装万象 LTS 语义模型 — 整句重排已开启";
                if (_lblGramCardSub != null) _lblGramCardSub.Text = "关闭开关仅停用模型（保留本地文件，随时秒开）；释放空间点右上角移除。";
            }
            else
            {
                _cardPerfGrammar.HeaderRightText = string.Format("已停用 · {0:F0} MB", sz / 1048576.0);
                if (_lblGramCardTitle != null) _lblGramCardTitle.Text = "已安装万象 LTS 语义模型 — 当前已停用";
                if (_lblGramCardSub != null) _lblGramCardSub.Text = "本地模型文件已保留（关闭开关可随时秒开）；如需释放空间点右上角移除。";
            }
            if (_activePageIndex == 1 && _pageBuilt[1])
            {
                LayoutActivePage();
            }
        }

        private void OnGrammarToggleChanged(object sender, EventArgs e)
        {
            if (_suppressPresetEvents) return;
            bool hasGram = SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
            if (_chkGrammarEnabled.Checked && !hasGram)
            {
                _suppressPresetEvents = true;
                try { _chkGrammarEnabled.Checked = false; }
                finally { _suppressPresetEvents = false; }

                DialogResult ans = ShowMsg(
                    "本地尚未安装万象 LTS 语法模型（约 366 MB）。\r\n\r\n是否立即在线下载并启用整句语义模型？",
                    ProductIdentity.ManagerTitleZh,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (ans == DialogResult.Yes)
                {
                    ExecuteInstallGrammarModelAsync(false);
                }
                return;
            }
            UpdateGrammarCardUi();
            OnPerfKnobChanged(sender, e);
        }

        private void SelectPresetCardById(string profileId)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_presetCards[i] != null)
                {
                    _presetCards[i].Selected = string.Equals(PerfProfileKeys[i], profileId, StringComparison.OrdinalIgnoreCase);
                }
            }
            if (_cardPerfPresets != null)
            {
                _cardPerfPresets.HeaderRightText = "当前：" + InstalledState.GetPerfProfileDisplayName(profileId);
            }
        }

        private void OnPerfPresetCardClicked(int idx)
        {
            if (_suppressPresetEvents || idx < 0 || idx >= 4) return;
            string profileId = PerfProfileKeys[idx];
            bool hasGram = SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
            if (profileId == "accuracy" && !hasGram)
            {
                DialogResult ans = ShowMsg(
                    "「精准整句」依赖万象 LTS 语法模型（约 366 MB），当前本机尚未安装该模型。\r\n\r\n是否立即在线下载模型并切换为「精准整句」？",
                    ProductIdentity.ManagerTitleZh,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (ans == DialogResult.Yes)
                {
                    ExecuteInstallGrammarModelAsync(true);
                }
                return;
            }

            var tmp = new InstalledState();
            tmp.ApplyPerfProfile(profileId, hasGram);

            _suppressPresetEvents = true;
            try
            {
                _segEnginePipeline.SelectedIndex = tmp.EnginePipelineMode == "cpp" ? 1 : 0;
                _segDictScale.SelectedIndex = tmp.DictScale == "slim" ? 1 : 0;
                _chkRadicalLookup.Checked = tmp.RadicalLookupEnabled;
                _chkTraditionalize.Checked = tmp.TraditionalizeEnabled;
                _chkSuperAbbrev.Checked = !tmp.DisableSuperAbbrev;
                _chkWordCompletion.Checked = tmp.WordCompletionEnabled;
                _chkTypoTolerance.Checked = tmp.SpellingTypoTolerance;
                _chkGrammarEnabled.Checked = tmp.GrammarEnabled;
                _sldCollocMax.Value = tmp.CollocationMaxLength;
                _sldMaxHomophones.Value = tmp.MaxHomophones;
                _sldMaxHomographs.Value = tmp.MaxHomographs;
                _chkContextual.Checked = tmp.ContextualSuggestions;
                _chkWarmupCache.Checked = tmp.WarmupCache;
                _chkHighPriority.Checked = tmp.HighPriorityServer;
                SelectPresetCardById(profileId);
                UpdateGrammarCardUi();
                UpdateGrammarSubControlsEnabled();
                UpdatePresetDescriptionLabel(profileId);
                UpdateToolsKernelNotice();
            }
            finally
            {
                _suppressPresetEvents = false;
            }
            MarkConfigDirty();
        }

        private void OnPerfKnobChanged(object sender, EventArgs e)
        {
            if (_suppressPresetEvents) return;
            UpdateGrammarCardUi();
            UpdateGrammarSubControlsEnabled();
            UpdateToolsKernelNotice();
            var probe = new InstalledState
            {
                EnginePipelineMode = (_segEnginePipeline != null && _segEnginePipeline.SelectedIndex == 1) ? "cpp" : "fast",
                DictScale = (_segDictScale != null && _segDictScale.SelectedIndex == 1) ? "slim" : "full",
                RadicalLookupEnabled = _chkRadicalLookup != null && _chkRadicalLookup.Checked,
                TraditionalizeEnabled = _chkTraditionalize != null && _chkTraditionalize.Checked,
                DisableSuperAbbrev = _chkSuperAbbrev != null && !_chkSuperAbbrev.Checked,
                WordCompletionEnabled = _chkWordCompletion != null && _chkWordCompletion.Checked,
                SpellingTypoTolerance = _chkTypoTolerance == null || _chkTypoTolerance.Checked,
                GrammarEnabled = _chkGrammarEnabled.Checked && SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir),
                CollocationMaxLength = _sldCollocMax.Value,
                MaxHomophones = _sldMaxHomophones.Value,
                MaxHomographs = _sldMaxHomographs.Value,
                ContextualSuggestions = _chkContextual.Checked,
                WarmupCache = _chkWarmupCache.Checked,
                HighPriorityServer = _chkHighPriority.Checked
            };
            string detected = probe.DetectPerfProfile();
            _suppressPresetEvents = true;
            try
            {
                SelectPresetCardById(detected);
                UpdatePresetDescriptionLabel(detected);
            }
            finally
            {
                _suppressPresetEvents = false;
            }
            MarkConfigDirty();
        }

        private void UpdateGrammarSubControlsEnabled()
        {
            bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
            bool on = notBusy && _chkGrammarEnabled != null && _chkGrammarEnabled.Checked && SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
            if (_sldCollocMax != null) _sldCollocMax.Enabled = on;
            if (_sldMaxHomophones != null) _sldMaxHomophones.Enabled = on;
            if (_sldMaxHomographs != null) _sldMaxHomographs.Enabled = on;
            if (_chkContextual != null) _chkContextual.Enabled = on;
        }

        private void UpdatePresetDescriptionLabel(string profileId)
        {
            if (_lblPresetDesc == null) return;
            bool hasGram = SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
            string text;
            if (profileId == "smooth")
            {
                text = hasGram
                    ? "当前模式「流畅跟手」：保留完整词库、快捷工具、部件拆字与 wsm 简拼，默认关闭 4 字以上长词自动补全以大幅降低长句连打卡顿。"
                    : "当前模式「流畅跟手（未装万象模型）」：保留完整雾凇词库、快捷工具、部件拆字与 wsm 简拼，默认关闭长词自动补全以降低长句卡顿。";
            }
            else if (profileId == "extreme")
            {
                text = hasGram
                    ? "当前模式「极速响应」：精简冷门网络词与拼写纠错冗余分支（关闭超级简拼与长词自动补全），长句连打稳居极低延迟。"
                    : "当前模式「极速响应（未装万象模型）」：极简精选词库、纯 C++ 管线并关闭超级简拼与长词自动补全，超长句输入极速跟手。";
            }
            else if (profileId == "accuracy")
                text = "当前模式「精准整句」：加大语义模型联想与重排深度，适合长句写作与高精度要求。";
            else if (profileId == "lite")
                text = "当前模式「极简省内存」：关闭大型语义模型与后台附加功能，常驻内存低至约 42 MB，适合低配电脑或极简环境。";
            else
                text = "当前模式「自定义」：已调整下方高级微调选项，点击右下角「应用更改并部署」后立即生效。";
            _lblPresetDesc.Text = text;
            _toolTip.SetToolTip(_lblPresetDesc, text);
            if (_activePageIndex == 1 && _pageBuilt[1] && !_inLayout)
            {
                LayoutActivePage();
            }
        }

        private void OnWarmupNowClick(object sender, EventArgs e)
        {
            if (!TryBeginBusy()) return;
            SetFooterStatus("正在预热模型与词库进内存...");
            var t = new Thread(delegate()
            {
                try
                {
                    double mb = 0, sec = 0;
                    SystemIntegration.WarmupRimeCache(_state, AppendLog, out mb, out sec);
                    int boosted = SystemIntegration.BoostWeaselServerPriority(AppendLog);
                    SafeUi(delegate
                    {
                        string msg = string.Format("已完成预热 {0:F1} MB ({1:F1}s)，提权进程数: {2}", mb, sec, boosted);
                        SetFooterStatus(msg);
                        ShowToast(msg, false);
                        UpdateSidebarEngineStatusAsync();
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("预热过程出错: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetFooterStatus("预热出错：" + ex.Message);
                        ShowToast("预热出错：" + ex.Message, true);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void BuildStylePage(Panel page)
        {
            AddPageHeader(page, "外观样式", "所见即所得预览候选栏，点选色卡切换皮肤并直接微调排版手感");

            _candidatePreview = new LiveCandidatePreview
            {
                Location = new Point(20, 72),
                Size = new Size(666, 172),
                PreviewDarkBackdrop = _palette.IsDark,
                ShowAsciiTipBadge = false
            };

            _cardStyleSkins = new ModernCard
            {
                HeaderTitle = "",
                Location = new Point(20, 256),
                Size = new Size(666, 50)
            };

            _skinChips = ModernSkinChip.CreateStandardSkinChips();
            for (int i = 0; i < _skinChips.Length; i++)
            {
                ModernSkinChip chip = _skinChips[i];
                chip.Click += delegate
                {
                    if (_suppressConfigEvents) return;
                    ApplySkinSelectionToStyleControls(chip.SkinId, true);
                    MarkConfigDirty();
                };
                _cardStyleSkins.Controls.Add(chip);
            }

            _cardStyleVisual = new ModernCard
            {
                HeaderTitle = "排版与交互细节",
                HeaderRightText = "改动即时呈现在上方预览区",
                Location = new Point(20, 318),
                Size = new Size(666, 360)
            };

            _lblLabelFmt = MakeCaptionLabel("序号", 16, 46, 44, 26);
            _segLabelFmt = new ModernSegmented
            {
                Items = new string[] { "无点 1 词", "圆点 1. 词" },
                Location = new Point(66, 44),
                Size = new Size(241, 28)
            };
            _segLabelFmt.SelectedIndexChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _lblHoverType = MakeCaptionLabel("悬停", 343, 46, 44, 26);
            _segHoverType = new ModernSegmented
            {
                Items = new string[] { "柔光悬停", "实色高亮", "关闭" },
                Location = new Point(393, 44),
                Size = new Size(257, 28)
            };
            _segHoverType.SelectedIndexChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };
            _toolTip.SetToolTip(_segHoverType, "柔光悬停（semi_hilite）为默认配置：鼠标经过候选项时呈现半透明柔光高亮，不改变当前键盘选中项（小狼毫 0.18.0+ 已修复重绘生效；若仍停留在旧版 0.17.4，可切换为「实色高亮」或升级引擎）。");
            _toolTip.SetToolTip(_lblHoverType, "控制鼠标悬停在候选栏时的反馈方式：柔光悬停（默认，需小狼毫 0.18.0+）、实色高亮或关闭。");

            _lblOrient = MakeCaptionLabel("排列", 16, 82, 44, 26);
            _segHorizontal = new ModernSegmented
            {
                Items = new string[] { "横排", "竖排" },
                Location = new Point(66, 80),
                Size = new Size(241, 28)
            };
            _segHorizontal.SelectedIndexChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _lblPageSz = MakeCaptionLabel("候选", 343, 82, 44, 26);
            _segPageSize = new ModernSegmented
            {
                Items = new string[] { "5 个", "7 个", "9 个" },
                Location = new Point(393, 80),
                Size = new Size(257, 28)
            };
            _segPageSize.SelectedIndexChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _styleMidDivider = new Panel
            {
                Tag = "hairline",
                BackColor = _palette.Hairline,
                Location = new Point(16, 117),
                Size = new Size(634, 1)
            };

            _lblFontCaption = MakeCaptionLabel("字号", 16, 128, 44, 24);
            _sldFontPoint = new ModernSlider
            {
                Minimum = 10,
                Maximum = 24,
                Value = 13,
                ValueSuffix = " pt",
                ReadoutWidth = 44,
                Location = new Point(66, 127),
                Size = new Size(241, 26)
            };
            _sldFontPoint.ValueChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _lblCornerCaption = MakeCaptionLabel("圆角", 343, 128, 44, 24);
            _sldCornerRadius = new ModernSlider
            {
                Minimum = 0,
                Maximum = 16,
                Value = 8,
                ValueSuffix = " px",
                ReadoutWidth = 44,
                Location = new Point(393, 127),
                Size = new Size(257, 26)
            };
            _sldCornerRadius.ValueChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _lblShadowCaption = MakeCaptionLabel("阴影", 16, 160, 44, 24);
            _sldShadowRadius = new ModernSlider
            {
                Minimum = 0,
                Maximum = 16,
                Value = 0,
                ValueSuffix = " px",
                ReadoutWidth = 44,
                Location = new Point(66, 159),
                Size = new Size(241, 26)
            };
            _sldShadowRadius.ValueChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _lblPaddingCaption = MakeCaptionLabel("边距", 343, 160, 44, 26);
            _segPaddingPreset = new ModernSegmented
            {
                Items = new string[] { "精致框", "贴边", "宽松" },
                Location = new Point(393, 158),
                Size = new Size(257, 28)
            };
            _segPaddingPreset.SelectedIndexChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };
            _toolTip.SetToolTip(_lblPaddingCaption, "精致框：三边等距精致框（默认）｜贴边：零缝贴边圆角胶囊｜宽松：宽松呼吸留白");
            _toolTip.SetToolTip(_segPaddingPreset, "精致框：三边等距精致框（默认）｜贴边：零缝贴边圆角胶囊｜宽松：宽松呼吸留白");

            _styleDivider = new Panel
            {
                Tag = "hairline",
                BackColor = _palette.Hairline,
                Location = new Point(16, 195),
                Size = new Size(634, 1)
            };

            _chkInlinePreedit = new ModernToggle();
            _chkInlinePreedit.CheckedChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };
            _lblInlineTitle = MakeDualLineToggleRow(_cardStyleVisual, 16, 205,
                "光标处内嵌拼音",
                "拼音字母直接显示在当前文字输入光标处，候选栏视觉更干净紧凑",
                _chkInlinePreedit, 666, out _lblInlineSub);

            _chkEmoji = new ModernToggle();
            _chkEmoji.CheckedChanged += delegate
            {
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };
            _lblEmojiTitle = MakeDualLineToggleRow(_cardStyleVisual, 16, 253,
                "Emoji 表情候选",
                "输入情绪或物品词时在候选栏靠后附带表情，不抢占常用汉字位",
                _chkEmoji, 666, out _lblEmojiSub);

            _cardStyleVisual.Controls.AddRange(new Control[]
            {
                _lblLabelFmt, _segLabelFmt, _lblHoverType, _segHoverType,
                _lblOrient, _segHorizontal, _lblPageSz, _segPageSize,
                _styleMidDivider,
                _lblFontCaption, _sldFontPoint, _lblCornerCaption, _sldCornerRadius,
                _lblShadowCaption, _sldShadowRadius,
                _lblPaddingCaption, _segPaddingPreset, _styleDivider
            });

            page.Controls.AddRange(new Control[] { _candidatePreview, _cardStyleSkins, _cardStyleVisual });
            LoadStyleControlsFromState();
        }

        private void ApplySkinSelectionToStyleControls(string skinId, bool applyPairedDefaults)
        {
            _selectedSkinId = ModernSkinChip.SetSelectedSkinId(_skinChips, skinId);
            if (applyPairedDefaults)
            {
                string lblFmt, hType, padPreset;
                int corner, shadow;
                InstalledState.GetSkinPresetDefaults(_selectedSkinId, out lblFmt, out hType, out corner, out padPreset, out shadow);
                bool prevSupp = _suppressConfigEvents;
                _suppressConfigEvents = true;
                try
                {
                    if (_segLabelFmt != null) _segLabelFmt.SelectedIndex = (lblFmt == "nodot") ? 0 : 1;
                    if (_segHoverType != null) _segHoverType.SelectedIndex = (hType == "hilite") ? 1 : (hType == "none" ? 2 : 0);
                    if (_sldCornerRadius != null) _sldCornerRadius.Value = Math.Max(0, Math.Min(16, corner));
                    if (_segPaddingPreset != null) _segPaddingPreset.SelectedIndex = IndexOfAction(PaddingPresets, padPreset, 0);
                    if (_sldShadowRadius != null) _sldShadowRadius.Value = Math.Max(0, Math.Min(16, shadow));
                }
                finally
                {
                    _suppressConfigEvents = prevSupp;
                }
            }
            SyncCandidatePreviewFromControls();
            SyncShiftTipPreviewFromControls();
        }

        private void LoadStyleControlsFromState()
        {
            _suppressConfigEvents = true;
            try
            {
                _selectedSkinId = ModernSkinChip.SetSelectedSkinId(_skinChips, _state.ThemePreset);
                if (_segLabelFmt != null) _segLabelFmt.SelectedIndex = (InstalledState.SanitizeLabelFormatStyle(_state.LabelFormatStyle) == "nodot") ? 0 : 1;
                string hType = InstalledState.SanitizeHoverType(_state.HoverType);
                if (_segHoverType != null) _segHoverType.SelectedIndex = (hType == "hilite") ? 1 : (hType == "none" ? 2 : 0);
                _segHorizontal.SelectedIndex = _state.HorizontalLayout ? 0 : 1;
                _segPageSize.SelectedIndex = _state.PageSize == 7 ? 1 : (_state.PageSize == 9 ? 2 : 0);
                _sldFontPoint.Value = Math.Max(10, Math.Min(24, _state.FontPoint));
                _sldCornerRadius.Value = Math.Max(0, Math.Min(16, _state.CornerRadius));
                if (_sldShadowRadius != null) _sldShadowRadius.Value = Math.Max(0, Math.Min(16, _state.ShadowRadius));
                if (_segPaddingPreset != null) _segPaddingPreset.SelectedIndex = IndexOfAction(PaddingPresets, _state.PaddingPreset, 0);
                _chkInlinePreedit.Checked = _state.InlinePreedit;
                _chkEmoji.Checked = _state.EmojiEnabled;
                SyncCandidatePreviewFromControls();
            }
            finally
            {
                _suppressConfigEvents = false;
            }
        }

        private void SyncCandidatePreviewFromControls()
        {
            if (_candidatePreview == null) return;
            _candidatePreview.ThemePreset = InstalledState.SanitizeThemePreset(_selectedSkinId);
            _candidatePreview.LabelFormatStyle = (_segLabelFmt != null && _segLabelFmt.SelectedIndex == 0) ? "nodot" : "dot";
            _candidatePreview.HoverType = (_segHoverType != null && _segHoverType.SelectedIndex == 1) ? "hilite"
                : ((_segHoverType != null && _segHoverType.SelectedIndex == 2) ? "none" : "semi_hilite");
            _candidatePreview.HorizontalLayout = (_segHorizontal.SelectedIndex != 1);
            _candidatePreview.PageSize = _segPageSize.SelectedIndex == 1 ? 7 : (_segPageSize.SelectedIndex == 2 ? 9 : 5);
            _candidatePreview.FontPoint = _sldFontPoint.Value;
            _candidatePreview.CornerRadius = _sldCornerRadius.Value;
            _candidatePreview.PaddingPreset = (_segPaddingPreset != null && _segPaddingPreset.SelectedIndex >= 0 && _segPaddingPreset.SelectedIndex < PaddingPresets.Length)
                ? PaddingPresets[_segPaddingPreset.SelectedIndex] : "balanced";
            _candidatePreview.ShadowRadius = _sldShadowRadius != null ? _sldShadowRadius.Value : _state.ShadowRadius;
            _candidatePreview.InlinePreedit = _chkInlinePreedit.Checked;
            _candidatePreview.EmojiEnabled = _chkEmoji.Checked;
            if (_segAsciiTipStyle != null)
            {
                int ti = _segAsciiTipStyle.SelectedIndex;
                _candidatePreview.AsciiTipStyle = (ti >= 0 && ti < AsciiTipStyles.Length) ? AsciiTipStyles[ti] : "bilingual";
            }
            if (_sldAsciiTipDuration != null)
            {
                _candidatePreview.AsciiTipDurationMs = _sldAsciiTipDuration.Value;
            }
        }

        private void BuildKeysPage(Panel page)
        {
            AddPageHeader(page, "按键与应用", "定制中英文切换快捷键、气泡提示样式以及特定软件自动切英文");

            _cardKeysComposer = new ModernCard
            {
                HeaderTitle = "中英文切换按键与状态气泡",
                Location = new Point(20, 72),
                Size = new Size(666, 308)
            };

            _lblShiftL = MakeCaptionLabel("左 Shift 按键：", 16, 46, 130, 26);
            _cmbShiftL = new ModernSelect
            {
                Location = new Point(152, 44),
                Size = new Size(498, 30)
            };
            _cmbShiftL.AddRange(new object[]
            {
                "上屏已输入的英文字母并切换英文（左 Shift 默认）",
                "临时输入英文，回车后自动切回中文状态",
                "先上屏当前首选汉字，再切换为英文输入",
                "清空未上屏拼音并切换英文状态",
                "不执行中英文切换"
            });
            _cmbShiftL.SelectedIndexChanged += delegate { MarkConfigDirty(); };

            _lblShiftR = MakeCaptionLabel("右 Shift 按键：", 16, 84, 130, 26);
            _cmbShiftR = new ModernSelect
            {
                Location = new Point(152, 82),
                Size = new Size(498, 30)
            };
            _cmbShiftR.AddRange(new object[]
            {
                "上屏已输入的英文字母并切换英文",
                "临时输入英文，回车后自动切回中文状态",
                "先上屏当前首选汉字，再切换为英文输入",
                "清空未上屏拼音并切换英文状态",
                "不作为切换键（防打字误触，右 Shift 默认）"
            });
            _cmbShiftR.SelectedIndexChanged += delegate { MarkConfigDirty(); };

            _lblCaps = MakeCaptionLabel("CapsLock 大写键：", 16, 122, 130, 26);
            _cmbCapsLock = new ModernSelect
            {
                Location = new Point(152, 120),
                Size = new Size(498, 30)
            };
            _cmbCapsLock.AddRange(new object[]
            {
                "清空未上屏编码并切换大写锁定（默认）",
                "上屏已输入字母并切换大写锁定",
                "上屏当前首选汉字并切换大写锁定",
                "完全保持系统默认大写键行为"
            });
            _cmbCapsLock.SelectedIndexChanged += delegate { MarkConfigDirty(); };

            _lblTipStyle = MakeCaptionLabel("切换提示样式：", 16, 168, 130, 26);
            _segAsciiTipStyle = new ModernSegmented
            {
                Items = new string[] { "极简双语（默认）", "语义色点", "不显示弹窗" },
                Location = new Point(152, 166),
                Size = new Size(498, 30)
            };
            _segAsciiTipStyle.SelectedIndexChanged += delegate
            {
                if (_sldAsciiTipDuration != null)
                {
                    _sldAsciiTipDuration.Enabled = (Thread.VolatileRead(ref _busyFlag) == 0) && (_segAsciiTipStyle.SelectedIndex != 2);
                }
                SyncShiftTipPreviewFromControls();
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _lblTipDur = MakeCaptionLabel("提示停留时长：", 16, 208, 130, 24);
            _sldAsciiTipDuration = new ModernSlider
            {
                Minimum = 300,
                Maximum = 1500,
                Step = 50,
                Value = 500,
                ValueSuffix = " ms",
                ReadoutWidth = 68,
                Location = new Point(152, 206),
                Size = new Size(498, 28)
            };
            _sldAsciiTipDuration.ValueChanged += delegate
            {
                SyncShiftTipPreviewFromControls();
                SyncCandidatePreviewFromControls();
                MarkConfigDirty();
            };

            _shiftTipInlinePreview = new ShiftTipInlinePreview
            {
                Location = new Point(16, 244),
                Size = new Size(634, 48)
            };

            _cardKeysComposer.Controls.AddRange(new Control[]
            {
                _lblShiftL, _cmbShiftL, _lblShiftR, _cmbShiftR, _lblCaps, _cmbCapsLock,
                _lblTipStyle, _segAsciiTipStyle, _lblTipDur, _sldAsciiTipDuration,
                _shiftTipInlinePreview
            });
            _cardKeysComposer.AddDividerAfter(_cmbCapsLock);

            // Card 2: Customizable Hotkeys Card
            _cardKeysShortcuts = new ModernCard
            {
                HeaderTitle = "常用快捷键自定义",
                Location = new Point(20, 392),
                Size = new Size(666, 232)
            };

            _btnResetHotkeys = new ModernButton
            {
                Text = "恢复默认快捷键",
                Variant = ModernButtonVariant.Secondary,
                Size = new Size(124, 26)
            };
            _btnResetHotkeys.Click += delegate
            {
                if (Thread.VolatileRead(ref _busyFlag) != 0) return;
                var def = new InstalledState();
                def.ResetHotkeysToDefault();
                _suppressConfigEvents = true;
                try
                {
                    _hkDeleteCand.SetCanonicalSilent(def.HotkeyDeleteCandidate);
                    _hkCompanionPopover.SetCanonicalSilent(def.HotkeyCompanionPopover);
                    _cmbPagePreset.SelectedIndex = IndexOfAction(HotkeyHelper.PagePresetKeys, def.HotkeyPagePreset, 0);
                    _cmbSelectCharPreset.SelectedIndex = IndexOfAction(HotkeyHelper.SelectCharPresetKeys, def.HotkeySelectCharPreset, 0);
                    _hkTraditionalize.SetCanonicalSilent(def.HotkeyTraditionalize);
                    _hkAsciiPunct.SetCanonicalSilent(def.HotkeyAsciiPunct);
                    _hkFullShape.SetCanonicalSilent(def.HotkeyFullShape);
                    _hkSwitcher.SetCanonicalSilent(def.HotkeySwitcher);
                }
                finally
                {
                    _suppressConfigEvents = false;
                }
                MarkConfigDirty();
                ShowToast("已恢复全部默认快捷键（删除候选词 Ctrl+D），点击「应用更改并部署」生效", false);
            };
            _cardKeysShortcuts.Controls.Add(_btnResetHotkeys);

            string[] scTitles = new string[]
            {
                "删除候选词", "快捷助手面板",
                "候选词翻页", "以词定字",
                "简 / 繁切换", "中 / 英标点",
                "全 / 半角切换", "方案选单"
            };
            for (int si = 0; si < scTitles.Length; si++)
            {
                _lblShortcutCaptions[si] = MakeCaptionLabel(scTitles[si], 16, 48, 96, 26);
                _cardKeysShortcuts.Controls.Add(_lblShortcutCaptions[si]);
            }

            _hkDeleteCand = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = true, AllowClear = true };
            _hkCompanionPopover = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = false, AllowClear = true };
            _hkTraditionalize = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = true, AllowClear = true };
            _hkAsciiPunct = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = true, AllowClear = true };
            _hkFullShape = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = true, AllowClear = true };
            _hkSwitcher = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = true, AllowClear = true };

            _cmbPagePreset = new ModernSelect();
            _cmbPagePreset.AddRange(HotkeyHelper.PagePresetLabels);
            _cmbSelectCharPreset = new ModernSelect();
            _cmbSelectCharPreset.AddRange(HotkeyHelper.SelectCharPresetLabels);

            AttachHotkeyValidationHandlers(_hkDeleteCand, "删除候选词");
            AttachHotkeyValidationHandlers(_hkCompanionPopover, "快捷助手面板");
            AttachHotkeyValidationHandlers(_hkTraditionalize, "简 / 繁切换");
            AttachHotkeyValidationHandlers(_hkAsciiPunct, "中 / 英标点");
            AttachHotkeyValidationHandlers(_hkFullShape, "全 / 半角切换");
            AttachHotkeyValidationHandlers(_hkSwitcher, "方案选单");

            _cmbPagePreset.SelectedIndexChanged += delegate
            {
                if (_suppressConfigEvents) return;
                string pg = GetSelectedPairPreset(_cmbPagePreset, HotkeyHelper.PagePresetKeys, "minus_equal");
                string sc = GetSelectedPairPreset(_cmbSelectCharPreset, HotkeyHelper.SelectCharPresetKeys, "bracket");
                if (HotkeyHelper.ArePairPresetsConflicting(pg, sc))
                {
                    _suppressConfigEvents = true;
                    try
                    {
                        _cmbSelectCharPreset.SelectedIndex = IndexOfAction(HotkeyHelper.SelectCharPresetKeys, "none", 3);
                    }
                    finally
                    {
                        _suppressConfigEvents = false;
                    }
                    ShowToast("翻页与以词定字键位不可重叠，已自动关闭「以词定字」避免冲突", false);
                }
                MarkConfigDirty();
            };

            _cmbSelectCharPreset.SelectedIndexChanged += delegate
            {
                if (_suppressConfigEvents) return;
                string pg = GetSelectedPairPreset(_cmbPagePreset, HotkeyHelper.PagePresetKeys, "minus_equal");
                string sc = GetSelectedPairPreset(_cmbSelectCharPreset, HotkeyHelper.SelectCharPresetKeys, "bracket");
                if (HotkeyHelper.ArePairPresetsConflicting(pg, sc))
                {
                    _suppressConfigEvents = true;
                    try
                    {
                        _cmbPagePreset.SelectedIndex = IndexOfAction(HotkeyHelper.PagePresetKeys, "none", 4);
                    }
                    finally
                    {
                        _suppressConfigEvents = false;
                    }
                    ShowToast("以词定字与翻页键位不可重叠，已将翻页切为仅 PageUp / PageDown", false);
                }
                MarkConfigDirty();
            };

            _toolTip.SetToolTip(_hkDeleteCand, "仅在候选框出现时拦截该快捷键以删除或降权当前高亮候选，不影响未打字时的 Ctrl+D");
            _toolTip.SetToolTip(_hkCompanionPopover, "全局呼出松韵快捷面板的热键，修改后需重新部署或重启生效");
            _toolTip.SetToolTip(_cmbPagePreset, "选择输入法候选页上下翻页按键组");
            _toolTip.SetToolTip(_cmbSelectCharPreset, "选择「以词定字」（上屏词句首字或尾字）按键组");
            _toolTip.SetToolTip(_hkTraditionalize, "随心切换简体与繁体中文输出；快捷面板按钮同步联动此键位");
            _toolTip.SetToolTip(_hkAsciiPunct, "随心切换中文标点与英文半角标点；快捷面板按钮同步联动此键位");
            _toolTip.SetToolTip(_hkFullShape, "可选绑定全角 / 半角字符切换热键，默认未启用");
            _toolTip.SetToolTip(_hkSwitcher, "呼出小狼毫内置方案选单与开关面板的快捷键");

            _lblShortcutsFooter = new Label
            {
                Text = "删除候选词仅在候选框出现时生效，不影响浏览器与编辑器原本的 Ctrl+D；点击按键框即可录入，点 × 可禁用",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _cardKeysShortcuts.Controls.AddRange(new Control[]
            {
                _hkDeleteCand, _hkCompanionPopover,
                _cmbPagePreset, _cmbSelectCharPreset,
                _hkTraditionalize, _hkAsciiPunct,
                _hkFullShape, _hkSwitcher,
                _lblShortcutsFooter
            });

            // Card 3: Spacious Full-Width Per-App Default English
            _cardKeysApps = new ModernCard
            {
                HeaderTitle = "指定程序自动默认英文",
                HeaderRightText = "初始为英文 · 仍可用 Shift 切回中文",
                Location = new Point(20, 392),
                Size = new Size(666, 224)
            };

            string[] appTitles = new string[] { "命令行终端", "代码编辑器", "远程与终端" };
            string[] appMetas = new string[]
            {
                "wt · cmd · powershell · pwsh",
                "VS Code · Cursor · VS · IDEA",
                "mstsc · Xshell · PuTTY · Tabby"
            };
            for (int i = 0; i < 3; i++)
            {
                int capturedIdx = i;
                var pc = new ModernPresetCard
                {
                    CardTitle = appTitles[i],
                    BadgeText = "",
                    MetaText = appMetas[i],
                    Location = new Point(16 + i * 214, 46),
                    Size = new Size(204, 72)
                };
                pc.Click += delegate
                {
                    pc.Selected = !pc.Selected;
                    pc.BadgeText = pc.Selected ? "已开启" : "";
                    MarkConfigDirty();
                };
                _cardAppPresets[i] = pc;
                _cardKeysApps.Controls.Add(pc);
            }

            _appsDivider = new Panel
            {
                Location = new Point(16, 128),
                Size = new Size(634, 1),
                Tag = "hairline",
                BackColor = _palette.Hairline
            };
            _cardKeysApps.Controls.Add(_appsDivider);

            _txtCustomApp = new ModernInputBox
            {
                Location = new Point(16, 138),
                Size = new Size(398, 30),
                PlaceholderText = "输入进程名（如 notepad.exe）或粘贴程序路径，按回车添加"
            };
            _txtCustomApp.InnerTextBox.KeyDown += delegate(object ks, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter)
                {
                    ke.SuppressKeyPress = true;
                    AddCustomAppFromInput();
                }
            };

            _btnAddCustomApp = new ModernButton
            {
                Text = "添加",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(422, 138),
                Size = new Size(68, 30)
            };
            _btnAddCustomApp.Click += delegate { AddCustomAppFromInput(); };

            _btnPickRunningApp = new ModernButton
            {
                Text = "从运行中窗口拾取...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(498, 138),
                Size = new Size(152, 30)
            };
            _btnPickRunningApp.Click += OnPickRunningAppClick;

            _lblNoCustomApps = new Label
            {
                Text = "暂未添加自定义程序（勾选上方常见分组或手动输入软件名称即可生效）",
                Tag = "muted",
                Location = new Point(16, 180),
                Size = new Size(634, 22),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _cardKeysApps.Controls.AddRange(new Control[]
            {
                _txtCustomApp, _btnAddCustomApp, _btnPickRunningApp, _lblNoCustomApps
            });

            page.Controls.AddRange(new Control[] { _cardKeysComposer, _cardKeysShortcuts, _cardKeysApps });
            LoadKeysControlsFromState();
        }

        private void AttachHotkeyValidationHandlers(ModernHotkeyBox box, string actionName)
        {
            if (box == null) return;
            box.HotkeyRejected += delegate(string err)
            {
                ShowToast(actionName + "：" + err, true);
            };
            box.HotkeyChanged += delegate
            {
                if (_suppressConfigEvents) return;
                string cand = box.HotkeyCanonical;
                if (!string.IsNullOrEmpty(cand))
                {
                    ModernHotkeyBox[] all = new ModernHotkeyBox[]
                    {
                        _hkDeleteCand, _hkCompanionPopover, _hkTraditionalize,
                        _hkAsciiPunct, _hkFullShape, _hkSwitcher
                    };
                    string[] names = new string[]
                    {
                        "删除候选词", "快捷助手面板", "简 / 繁切换",
                        "中 / 英标点", "全 / 半角切换", "方案选单"
                    };
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && !object.ReferenceEquals(all[i], box) &&
                            string.Equals(all[i].HotkeyCanonical, cand, StringComparison.OrdinalIgnoreCase))
                        {
                            _suppressConfigEvents = true;
                            try
                            {
                                all[i].SetCanonicalSilent("");
                            }
                            finally
                            {
                                _suppressConfigEvents = false;
                            }
                            ShowToast("快捷键 " + HotkeyHelper.FormatDisplay(cand) + " 与「" + names[i] + "」冲突，已清空原绑定", false);
                            break;
                        }
                    }
                }
                MarkConfigDirty();
            };
        }

        private static string GetSelectedPairPreset(ModernSelect sel, string[] keys, string fallback)
        {
            if (sel == null || keys == null) return fallback;
            int idx = sel.SelectedIndex;
            if (idx >= 0 && idx < keys.Length) return keys[idx];
            return fallback;
        }

        private void LoadKeysControlsFromState()
        {
            _suppressConfigEvents = true;
            try
            {
                _state.NormalizeHotkeys();
                _cmbShiftL.SelectedIndex = IndexOfAction(ShiftActions, _state.ShiftLeftAction, 0);
                _cmbShiftR.SelectedIndex = IndexOfAction(ShiftActions, _state.ShiftRightAction, 4);
                _cmbCapsLock.SelectedIndex = IndexOfAction(CapsActions, _state.CapsLockAction, 0);
                _segAsciiTipStyle.SelectedIndex = IndexOfAction(AsciiTipStyles, _state.AsciiTipStyle, 0);
                _sldAsciiTipDuration.Value = InstalledState.SanitizeAsciiTipDurationMs(_state.AsciiTipDurationMs);
                _sldAsciiTipDuration.Enabled = (Thread.VolatileRead(ref _busyFlag) == 0) && (_segAsciiTipStyle.SelectedIndex != 2);

                if (_hkDeleteCand != null) _hkDeleteCand.SetCanonicalSilent(_state.HotkeyDeleteCandidate);
                if (_hkCompanionPopover != null) _hkCompanionPopover.SetCanonicalSilent(_state.HotkeyCompanionPopover);
                if (_cmbPagePreset != null) _cmbPagePreset.SelectedIndex = IndexOfAction(HotkeyHelper.PagePresetKeys, _state.HotkeyPagePreset, 0);
                if (_cmbSelectCharPreset != null) _cmbSelectCharPreset.SelectedIndex = IndexOfAction(HotkeyHelper.SelectCharPresetKeys, _state.HotkeySelectCharPreset, 0);
                if (_hkTraditionalize != null) _hkTraditionalize.SetCanonicalSilent(_state.HotkeyTraditionalize);
                if (_hkAsciiPunct != null) _hkAsciiPunct.SetCanonicalSilent(_state.HotkeyAsciiPunct);
                if (_hkFullShape != null) _hkFullShape.SetCanonicalSilent(_state.HotkeyFullShape);
                if (_hkSwitcher != null) _hkSwitcher.SetCanonicalSilent(_state.HotkeySwitcher);

                _cardAppPresets[0].Selected = _state.TerminalAsciiMode;
                _cardAppPresets[0].BadgeText = _state.TerminalAsciiMode ? "已开启" : "";
                _cardAppPresets[1].Selected = _state.EditorAsciiMode;
                _cardAppPresets[1].BadgeText = _state.EditorAsciiMode ? "已开启" : "";
                _cardAppPresets[2].Selected = _state.RemoteAsciiMode;
                _cardAppPresets[2].BadgeText = _state.RemoteAsciiMode ? "已开启" : "";

                _pendingCustomApps.Clear();
                List<string> savedApps = InstalledState.NormalizeCustomAsciiApps(_state.CustomAsciiApps);
                for (int i = 0; i < savedApps.Count; i++)
                {
                    _pendingCustomApps.Add(savedApps[i]);
                }
                RebuildCustomAppChips();
                SyncShiftTipPreviewFromControls();
            }
            finally
            {
                _suppressConfigEvents = false;
            }
        }

        private void SyncShiftTipPreviewFromControls()
        {
            if (_shiftTipInlinePreview == null) return;
            string activeSkin = _pageBuilt[2] ? _selectedSkinId : _state.ThemePreset;
            _shiftTipInlinePreview.ThemePreset = InstalledState.SanitizeThemePreset(activeSkin);
            if (_segAsciiTipStyle != null)
            {
                int ti = _segAsciiTipStyle.SelectedIndex;
                _shiftTipInlinePreview.AsciiTipStyle = (ti >= 0 && ti < AsciiTipStyles.Length) ? AsciiTipStyles[ti] : "bilingual";
            }
            if (_sldAsciiTipDuration != null)
            {
                _shiftTipInlinePreview.AsciiTipDurationMs = _sldAsciiTipDuration.Value;
            }
        }

        private void AddCustomAppFromInput()
        {
            AddCustomAppByName(_txtCustomApp != null ? _txtCustomApp.Text : "");
        }

        private void AddCustomAppByName(string rawName)
        {
            string exe = InstalledState.SanitizeExeName(rawName);
            if (string.IsNullOrEmpty(exe))
            {
                ShowToast("请输入有效的程序文件名（例如 notepad.exe）", true);
                return;
            }
            for (int i = 0; i < _pendingCustomApps.Count; i++)
            {
                if (string.Equals(_pendingCustomApps[i], exe, StringComparison.OrdinalIgnoreCase))
                {
                    if (_txtCustomApp != null) _txtCustomApp.Text = "";
                    ShowToast(exe + " 已在自定义列表中", false);
                    return;
                }
            }
            _pendingCustomApps.Add(exe);
            if (_txtCustomApp != null) _txtCustomApp.Text = "";
            RebuildCustomAppChips();
            MarkConfigDirty();
            if (_activePageIndex == 3) LayoutActivePage();
            ShowToast("已添加 " + exe + "，应用更改并部署后生效", false);
        }

        private void OnPickRunningAppClick(object sender, EventArgs e)
        {
            using (var dlg = new RunningAppPickerDialog(_palette))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedExeName))
                {
                    AddCustomAppByName(dlg.SelectedExeName);
                }
            }
        }

        private void RebuildCustomAppChips()
        {
            if (_cardKeysApps == null) return;
            for (int i = 0; i < _appChips.Count; i++)
            {
                ModernAppChip old = _appChips[i];
                if (old != null)
                {
                    _cardKeysApps.Controls.Remove(old);
                    old.Dispose();
                }
            }
            _appChips.Clear();

            for (int i = 0; i < _pendingCustomApps.Count; i++)
            {
                string exeCaptured = _pendingCustomApps[i];
                var chip = new ModernAppChip
                {
                    ExeName = exeCaptured,
                    Font = Font
                };
                chip.ApplyTheme(_palette);
                chip.RemoveClicked += delegate
                {
                    _pendingCustomApps.RemoveAll(delegate(string s)
                    {
                        return string.Equals(s, exeCaptured, StringComparison.OrdinalIgnoreCase);
                    });
                    RebuildCustomAppChips();
                    MarkConfigDirty();
                    if (_activePageIndex == 3) LayoutActivePage();
                };
                _appChips.Add(chip);
                _cardKeysApps.Controls.Add(chip);
            }
        }
    }
}
