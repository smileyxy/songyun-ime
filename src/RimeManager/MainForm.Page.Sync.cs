// Multi-device Sync page: iCloud / cloud folder detection, WebDAV sync, and schedule settings.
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
        private void BuildSyncPage(Panel page)
        {
            AddPageHeader(page, "多端同步", "通过 iCloud、本地云盘或 WebDAV 与 iPhone / iPad Rime 输入法及多台电脑双向合并个人词库");
            _cloudTargets = CloudSyncDetector.DetectCloudTargets();

            // Card 1: Device ID + Mode segmented
            _cardSyncDevice = new ModernCard
            {
                HeaderTitle = "本机设备标识与同步方式",
                Location = new Point(20, 72),
                Size = new Size(666, 128)
            };

            var lblId = MakeCaptionLabel("本机设备标识：", 16, 46, 108, 26);
            _txtInstallId = new ModernInputBox
            {
                Location = new Point(128, 44),
                Size = new Size(220, 30),
                Text = _state.InstallationId
            };
            var lblIdTip = new Label
            {
                Text = "每台电脑或手机需不同名称，避免覆盖彼此自造词",
                Tag = "muted",
                Location = new Point(358, 48),
                Size = new Size(292, 22),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };

            var lblMode = MakeCaptionLabel("同步方式：", 16, 86, 82, 26);
            _segSyncMode = new ModernSegmented
            {
                Items = new string[] { "纯本地（不同步）", "本地云盘 (iCloud/多盘)", "WebDAV (坚果云/NAS)" },
                Location = new Point(102, 84),
                Size = new Size(548, 30),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _segSyncMode.SelectedIndexChanged += OnSyncModeChanged;

            _cardSyncDevice.Controls.AddRange(new Control[] { lblId, _txtInstallId, lblIdTip, lblMode, _segSyncMode });

            // Card 2a: Local only
            _cardSyncLocal = new ModernCard
            {
                HeaderTitle = "纯本地模式说明",
                Location = new Point(20, 212),
                Size = new Size(666, 244)
            };
            var lblLocalDesc = new Label
            {
                Text = "当前处于「纯本地模式」：您的个人词频与自造词仅保存在本机，不会上传或读取任何网盘与远端服务器。\r\n\r\n" +
                       "如果您希望和 iPhone / iPad Rime（紫毫、仓、元书、iRime）、Mac 鼠须管或其他 Windows 电脑双向合并个人词库：\r\n" +
                       "  • 电脑装有 iCloud Drive / OneDrive / Google 云盘 / 阿里云盘同步盘：请选择「本地云盘」。\r\n" +
                       "  • 没有本地客户端或希望通过坚果云 / Alist / 群晖 NAS 同步：请选择「WebDAV」。\r\n\r\n" +
                       "提示：切回纯本地模式仅暂停自动同步，原有的云盘或服务器备份不会被删除。",
                Tag = "muted",
                Location = new Point(16, 46),
                Size = new Size(634, 184),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };
            _cardSyncLocal.Controls.Add(lblLocalDesc);

            // Card 2b: Local cloud folder
            _cardSyncFolder = new ModernCard
            {
                HeaderTitle = "本地云盘文件夹设置（iCloud / iOS Rime 与多盘）",
                Location = new Point(20, 212),
                Size = new Size(666, 360)
            };

            var lblDir = MakeCaptionLabel("同步目录：", 16, 46, 86, 26);
            _txtSyncDir = new ModernInputBox
            {
                Location = new Point(106, 44),
                Size = new Size(444, 30),
                Text = _state.SyncDir ?? "",
                PlaceholderText = "可直接输入/粘贴同步路径（支持隐藏目录与 %AppData%），或点右侧「浏览...」",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtSyncDir.TextChanged += delegate { UpdateSyncSummaryLabel(); };

            _btnBrowseSyncDir = new ModernButton
            {
                Text = "浏览...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(558, 44),
                Size = new Size(92, 30),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnBrowseSyncDir.Click += delegate
            {
                string picked;
                if (ModernFolderPicker.TryPickFolder(this, "选择多端同步云盘文件夹（可直接输入或粘贴隐藏目录路径）", _txtSyncDir.Text, out picked))
                {
                    _txtSyncDir.Text = picked;
                }
            };

            var lblCloudsTitle = new Label
            {
                Text = "一键选择本机已安装的云盘目录：",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                Location = new Point(16, 86),
                Size = new Size(634, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };

            _cardSyncFolder.Controls.AddRange(new Control[] { lblDir, _txtSyncDir, _btnBrowseSyncDir, lblCloudsTitle });
            _cardSyncFolder.AddDividerAfter(_txtSyncDir);

            int cy = 112;
            Control lastCloudCtrl = lblCloudsTitle;
            ModernDropdownPopup activeIcloudPopup = null;
            long lastIcloudClosedStamp = 0;
            bool suppressIcloudOpen = false;
            foreach (CloudTarget target in _cloudTargets)
            {
                CloudTarget captured = target;
                bool hasIcloudMenu = (captured.ProviderId == "icloud" && captured.IsAvailable);
                var btn = new ModernButton
                {
                    Text = hasIcloudMenu ? (captured.DisplayName + " ▾") : captured.DisplayName,
                    Variant = ModernButtonVariant.Secondary,
                    Location = new Point(16, cy),
                    Size = new Size(238, 28)
                };
                var lbl = new Label
                {
                    Text = captured.Note,
                    Tag = captured.IsAvailable ? "accent" : "muted",
                    Location = new Point(264, cy + 4),
                    Size = new Size(386, 22),
                    AutoEllipsis = true,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    BackColor = Color.Transparent
                };
                _toolTip.SetToolTip(lbl, captured.Note);
                if (hasIcloudMenu)
                {
                    btn.Disposed += delegate
                    {
                        if (activeIcloudPopup != null)
                        {
                            try
                            {
                                if (activeIcloudPopup.Visible) activeIcloudPopup.Close();
                                activeIcloudPopup.Dispose();
                            }
                            catch { }
                            activeIcloudPopup = null;
                        }
                    };
                    btn.MouseDown += delegate(object ms, MouseEventArgs me)
                    {
                        if (me.Button == MouseButtons.Left)
                        {
                            bool closedRecently = (lastIcloudClosedStamp != 0) &&
                                ((Stopwatch.GetTimestamp() - lastIcloudClosedStamp) * 1000.0 / Stopwatch.Frequency < 240.0);
                            suppressIcloudOpen = (activeIcloudPopup != null && activeIcloudPopup.Visible) || closedRecently;
                        }
                    };
                }
                btn.Click += delegate
                {
                    if (hasIcloudMenu)
                    {
                        if (suppressIcloudOpen)
                        {
                            suppressIcloudOpen = false;
                            return;
                        }
                        if (activeIcloudPopup != null)
                        {
                            try
                            {
                                if (activeIcloudPopup.Visible) activeIcloudPopup.Close();
                                activeIcloudPopup.Dispose();
                            }
                            catch { }
                            activeIcloudPopup = null;
                        }

                        var menuItems = new List<ModernPopupItem>();
                        string curSync = SystemIntegration.ExpandUserPath(_txtSyncDir != null ? _txtSyncDir.Text : "").TrimEnd('\\', '/');
                        int selIdx = -1;
                        List<ICloudSyncOption> opts = captured.SubOptions ?? new List<ICloudSyncOption>();
                        bool markedDefault = false;
                        for (int oi = 0; oi < opts.Count; oi++)
                        {
                            ICloudSyncOption opt = opts[oi];
                            if (opt == null || string.IsNullOrEmpty(opt.SyncDir)) continue;
                            string suffix = opt.Exists
                                ? (!markedDefault ? "已检测到 · 默认" : "已检测到")
                                : "新建默认目录";
                            if (opt.Exists) markedDefault = true;
                            string optClean = SystemIntegration.ExpandUserPath(opt.SyncDir).TrimEnd('\\', '/');
                            bool isSel = !string.IsNullOrEmpty(curSync) && string.Equals(curSync, optClean, StringComparison.OrdinalIgnoreCase);
                            if (isSel && selIdx < 0) selIdx = menuItems.Count;

                            ICloudSyncOption capturedOpt = opt;
                            menuItems.Add(new ModernPopupItem
                            {
                                Text = opt.AppName,
                                BadgeText = suffix,
                                ToolTipText = opt.SyncDir,
                                IsSelected = isSel,
                                OnClick = delegate
                                {
                                    _txtSyncDir.Text = capturedOpt.SyncDir;
                                    ShowToast("已填入「" + capturedOpt.AppName + "」同步目录", false);
                                }
                            });
                        }
                        if (menuItems.Count > 0)
                        {
                            menuItems.Add(new ModernPopupItem { IsSeparator = true });
                        }
                        menuItems.Add(new ModernPopupItem
                        {
                            Text = "浏览 iCloud Drive 其他目录...",
                            IsAccent = true,
                            ToolTipText = "打开现代资源管理器选择 iCloud Drive 任意子文件夹",
                            OnClick = delegate
                            {
                                string initIcloudDir = (!string.IsNullOrEmpty(captured.DetectedRoot) && Directory.Exists(captured.DetectedRoot))
                                    ? captured.DetectedRoot
                                    : _txtSyncDir.Text;
                                string picked;
                                if (ModernFolderPicker.TryPickFolder(this, "选择 iCloud Drive 同步文件夹（可直接输入或粘贴隐藏目录路径）", initIcloudDir, out picked))
                                {
                                    _txtSyncDir.Text = picked;
                                    ShowToast("已填入自定义 iCloud 同步目录", false);
                                }
                            }
                        });

                        var popup = new ModernDropdownPopup();
                        popup.Closed += delegate
                        {
                            lastIcloudClosedStamp = Stopwatch.GetTimestamp();
                        };
                        activeIcloudPopup = popup;
                        int minMenuW = Math.Max(btn.Width, (int)Math.Round(310f * UiDraw.GetControlScale(btn)));
                        popup.ShowBelow(btn, menuItems, _palette, Font, minMenuW, selIdx);
                    }
                    else if (!string.IsNullOrEmpty(captured.SuggestedSyncDir))
                    {
                        _txtSyncDir.Text = captured.SuggestedSyncDir;
                        ShowToast("已填入 " + captured.DisplayName + " 目录", false);
                    }
                    else
                    {
                        ShowMsg(
                            captured.DisplayName + " 尚未在默认路径检测到本地目录。\r\n" +
                            "请确认已安装并登录对应客户端（阿里云盘需开启「同步盘」），或点击「浏览...」手动选择对应文件夹。",
                            "未检测到默认云盘路径",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                };
                _cloudBtns.Add(btn);
                _cloudLabels.Add(lbl);
                _cardSyncFolder.Controls.Add(btn);
                _cardSyncFolder.Controls.Add(lbl);
                lastCloudCtrl = btn;
                cy += 34;
            }

            _lblFolderGuide = new Label
            {
                Text = "iPhone / iPad Rime iCloud 联动提示：\r\n" +
                       "1) 电脑安装微软商店版「iCloud for Windows」并勾选 iCloud 云盘。\r\n" +
                       "2) 点上方「iCloud Drive（iOS Rime / 通用） ▾」按钮可一键切换紫毫、仓输入法、元书、iRime 或浏览 iCloud 任意子目录（切勿选进子目录 iOS-xxx）。\r\n" +
                       "3) 同步时会自动为目录启用「始终保留在此设备上」，防止仅云端占位导致新词读不到。",
                Tag = "muted",
                Location = new Point(16, cy + 12),
                Size = new Size(634, 108),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };
            _cardSyncFolder.Controls.Add(_lblFolderGuide);
            _cardSyncFolder.AddDividerAfter(lastCloudCtrl);
            _cardSyncFolder.Height = _lblFolderGuide.Bottom + 16;

            // Card 2c: WebDAV
            _cardSyncWebDav = new ModernCard
            {
                HeaderTitle = "WebDAV 连接设置（兼容标准 Rime <目录>/<设备ID>/ 多端结构）",
                Location = new Point(20, 212),
                Size = new Size(666, 396)
            };

            var lblPreset = MakeCaptionLabel("服务预设：", 16, 46, 86, 26);
            _cmbWebDavPreset = new ModernSelect
            {
                Location = new Point(106, 44),
                Size = new Size(254, 30)
            };
            _cmbWebDavPreset.AddRange(new object[]
            {
                "坚果云 (Nutstore)",
                "Alist / OpenList",
                "Nextcloud / 群晖 NAS",
                "自定义 WebDAV"
            });
            _cmbWebDavPreset.SelectedIndexChanged += OnWebDavPresetChanged;

            _btnWebDavTest = new ModernButton
            {
                Text = "测试连接",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(534, 44),
                Size = new Size(116, 30),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnWebDavTest.Click += OnTestWebDavClick;

            var lblUrl = MakeCaptionLabel("服务器地址：", 16, 84, 86, 26);
            _txtWebDavUrl = new ModernInputBox
            {
                Location = new Point(106, 82),
                Size = new Size(544, 30),
                PlaceholderText = "https://dav.jianguoyun.com/dav/",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtWebDavUrl.TextChanged += delegate { UpdateWebDavPreviewAndSummary(); };

            var lblRemoteDir = MakeCaptionLabel("远端目录：", 16, 122, 86, 26);
            _txtWebDavRemoteDir = new ModernInputBox
            {
                Location = new Point(106, 120),
                Size = new Size(170, 30),
                PlaceholderText = "RimeSync"
            };
            _txtWebDavRemoteDir.TextChanged += delegate { UpdateWebDavPreviewAndSummary(); };

            _lblWebDavPreview = new Label
            {
                Location = new Point(286, 124),
                Size = new Size(364, 22),
                AutoEllipsis = true,
                Tag = "info",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };

            var lblUser = MakeCaptionLabel("用户名：", 16, 160, 86, 26);
            _txtWebDavUser = new ModernInputBox
            {
                Location = new Point(106, 158),
                Size = new Size(170, 30),
                PlaceholderText = "账号或邮箱"
            };

            var lblPass = MakeCaptionLabel("密码：", 286, 160, 48, 26);
            _txtWebDavPass = new ModernInputBox
            {
                Location = new Point(338, 158),
                Size = new Size(216, 30),
                UseSystemPasswordChar = true,
                PlaceholderText = "应用专用密码",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtWebDavPass.TextChanged += delegate
            {
                if (!_suppressSyncEvents) _webDavDecryptFailed = false;
            };

            _chkShowWebDavPass = new ModernToggle
            {
                Location = new Point(564, 162),
                Size = new Size(40, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _chkShowWebDavPass.CheckedChanged += delegate
            {
                _txtWebDavPass.UseSystemPasswordChar = !_chkShowWebDavPass.Checked;
            };
            var lblShowPass = new Label
            {
                Text = "显示",
                Tag = "muted",
                Location = new Point(608, 162),
                Size = new Size(42, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = Color.Transparent
            };
            lblShowPass.Click += delegate { _chkShowWebDavPass.Checked = !_chkShowWebDavPass.Checked; };

            _chkWebDavInsecure = new ModernToggle();
            MakeRightToggleRow(_cardSyncWebDav, 198, "允许自签名 HTTPS 证书（仅限局域网 NAS / Alist 内网测试，公网盘保持关闭）", _chkWebDavInsecure, 666);

            _lblWebDavHint = new Label
            {
                Location = new Point(16, 234),
                Size = new Size(634, 148),
                Tag = "muted",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };

            _cardSyncWebDav.Controls.AddRange(new Control[]
            {
                lblPreset, _cmbWebDavPreset, _btnWebDavTest,
                lblUrl, _txtWebDavUrl,
                lblRemoteDir, _txtWebDavRemoteDir, _lblWebDavPreview,
                lblUser, _txtWebDavUser, lblPass, _txtWebDavPass, _chkShowWebDavPass, lblShowPass,
                _lblWebDavHint
            });
            _cardSyncWebDav.AddDividerAfter(_chkWebDavInsecure);

            // Card 3: Schedule & status
            _cardSyncSchedule = new ModernCard
            {
                HeaderTitle = "定时静默同步与状态总览",
                Location = new Point(20, 590),
                Size = new Size(666, 206)
            };

            _lblDailySyncTitle = new Label
            {
                Text = "定时自动静默同步",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _lblDailySyncSub = new Label
            {
                Text = "开启后按计划后台合并各端词库；断网自动跳过，关机错过将在下次开机自动补跑",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };

            _chkDailySync = new ModernToggle
            {
                Location = new Point(610, 51),
                Size = new Size(40, 22),
                Checked = _state.AutoSyncDaily
            };
            _chkDailySync.CheckedChanged += delegate { UpdateSyncModeUi(); };

            _lblSyncSchedCap = new Label
            {
                Text = "计划：",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular),
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _cmbSyncFreq = new ModernSelect
            {
                Size = new Size(116, 28)
            };
            _cmbSyncFreq.AddRange(new object[] { "按小时间隔", "每天", "每周" });
            _cmbSyncFreq.SelectedIndexChanged += delegate
            {
                if (_suppressSyncEvents) return;
                UpdateSyncModeUi();
            };

            _cmbSyncInterval = new ModernSelect
            {
                Size = new Size(108, 28)
            };
            _cmbSyncInterval.AddRange(new object[] { "每 1 小时", "每 2 小时", "每 4 小时", "每 6 小时", "每 12 小时" });
            _cmbSyncInterval.SelectedIndexChanged += delegate
            {
                if (_suppressSyncEvents) return;
                UpdateSyncSummaryLabel();
            };

            _cmbSyncWeekday = new ModernSelect
            {
                Size = new Size(84, 28)
            };
            _cmbSyncWeekday.AddRange(WeekdayLabelsZh);
            _cmbSyncWeekday.SelectedIndexChanged += delegate
            {
                if (_suppressSyncEvents) return;
                UpdateSyncSummaryLabel();
            };

            _dtpSyncTime = new ModernTimePicker
            {
                Location = new Point(244, 88),
                Size = new Size(92, 28),
                TimeHHmm = InstalledState.SanitizeTimeHHmm(_state.AutoSyncTime, "21:00")
            };
            _toolTip.SetToolTip(_dtpSyncTime, "点击时/分直接键盘输入数字（如 2100），也可使用滚轮或上下键微调");
            _dtpSyncTime.TimeChanged += delegate { UpdateSyncSummaryLabel(); };

            _lblSyncTimeTip = new Label
            {
                Text = "修改后请点击底部保存按钮生效",
                Tag = "muted",
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _toolTip.SetToolTip(_lblSyncTimeTip, _lblSyncTimeTip.Text);

            _syncSchedDiv1 = new Panel
            {
                Tag = "hairline",
                Size = new Size(634, 1)
            };

            _lblSyncStatus = new Label
            {
                Location = new Point(16, 134),
                Size = new Size(634, 22),
                AutoEllipsis = true,
                Text = FormatSyncStatusDisplay(false),
                BackColor = Color.Transparent
            };
            _toolTip.SetToolTip(_lblSyncStatus, _lblSyncStatus.Text);

            _lblSyncSummary = new Label
            {
                Location = new Point(16, 160),
                Size = new Size(634, 40),
                Tag = "muted",
                BackColor = Color.Transparent
            };

            _cardSyncSchedule.Controls.AddRange(new Control[]
            {
                _lblDailySyncTitle, _lblDailySyncSub, _chkDailySync,
                _lblSyncSchedCap, _cmbSyncFreq, _cmbSyncInterval, _cmbSyncWeekday, _dtpSyncTime, _lblSyncTimeTip,
                _syncSchedDiv1, _lblSyncStatus, _lblSyncSummary
            });

            page.Controls.AddRange(new Control[]
            {
                _cardSyncDevice, _cardSyncLocal, _cardSyncFolder, _cardSyncWebDav, _cardSyncSchedule
            });

            LoadSyncControlsFromState();
        }

        private void LoadSyncControlsFromState()
        {
            _suppressSyncEvents = true;
            try
            {
                string mode = InstalledState.SanitizeSyncMode(_state.SyncMode, _state.SyncDir);
                _segSyncMode.SelectedIndex = mode == "folder" ? 1 : (mode == "webdav" ? 2 : 0);

                _txtSyncDir.Text = _state.SyncDir ?? "";

                string preset = InstalledState.SanitizeWebDavPreset(_state.WebDavPreset);
                int pIdx = Array.IndexOf(WebDavPresetKeys, preset);
                _cmbWebDavPreset.SelectedIndex = pIdx >= 0 ? pIdx : 0;
                _txtWebDavUrl.Text = _state.WebDavUrl ?? "";
                _txtWebDavRemoteDir.Text = _state.WebDavRemoteDir ?? "RimeSync";
                _txtWebDavUser.Text = _state.WebDavUsername ?? "";

                bool decOk;
                _txtWebDavPass.Text = SecretStore.UnprotectString(_state.WebDavPasswordEncrypted, out decOk);
                _webDavDecryptFailed = !decOk && !string.IsNullOrEmpty(_state.WebDavPasswordEncrypted);
                _chkWebDavInsecure.Checked = _state.WebDavAllowInsecureCert;

                string syncFreq = InstalledState.SanitizeSyncFreq(_state.AutoSyncFreq);
                int fIdx = Array.IndexOf(SyncFreqKeys, syncFreq);
                if (_cmbSyncFreq != null) _cmbSyncFreq.SelectedIndex = fIdx >= 0 ? fIdx : 1;

                int syncHours = InstalledState.SanitizeSyncIntervalHours(_state.AutoSyncIntervalHours);
                int hIdx = Array.IndexOf(SyncIntervalHourValues, syncHours);
                if (_cmbSyncInterval != null) _cmbSyncInterval.SelectedIndex = hIdx >= 0 ? hIdx : 2;

                if (_cmbSyncWeekday != null) _cmbSyncWeekday.SelectedIndex = InstalledState.SanitizeDayOfWeek(_state.AutoSyncDayOfWeek);

                _dtpSyncTime.TimeHHmm = InstalledState.SanitizeTimeHHmm(_state.AutoSyncTime, "21:00");
                _chkDailySync.Checked = _state.AutoSyncDaily && (mode != "local");

                UpdateWebDavPresetHint(preset);
                UpdateWebDavPreviewAndSummary();
                UpdateSyncModeUi();
                if (_lblSyncStatus != null)
                {
                    _lblSyncStatus.Text = FormatSyncStatusDisplay(false);
                    _toolTip.SetToolTip(_lblSyncStatus, _lblSyncStatus.Text);
                }
            }
            finally
            {
                _suppressSyncEvents = false;
            }
        }

        private string FormatSyncStatusDisplay(bool justSucceeded)
        {
            if (_state == null || string.IsNullOrEmpty(_state.LastSyncUtc))
            {
                return "尚未执行过同步";
            }
            string prefix = justSucceeded ? "同步成功：" : "上次同步：";
            string baseText = prefix + FormatLocalTime(_state.LastSyncUtc);
            if (!string.IsNullOrWhiteSpace(_state.LastSyncSummary))
            {
                return baseText + " · " + _state.LastSyncSummary.Trim();
            }
            return baseText;
        }

        private void GetSelectedSyncSchedule(out string freq, out int intervalHours, out int dayOfWeek, out string timeHHmm)
        {
            int fIdx = _cmbSyncFreq != null ? _cmbSyncFreq.SelectedIndex : 1;
            freq = (fIdx >= 0 && fIdx < SyncFreqKeys.Length) ? SyncFreqKeys[fIdx] : "daily";
            int hIdx = _cmbSyncInterval != null ? _cmbSyncInterval.SelectedIndex : 2;
            intervalHours = (hIdx >= 0 && hIdx < SyncIntervalHourValues.Length) ? SyncIntervalHourValues[hIdx] : 4;
            dayOfWeek = (_cmbSyncWeekday != null && _cmbSyncWeekday.SelectedIndex >= 0)
                ? InstalledState.SanitizeDayOfWeek(_cmbSyncWeekday.SelectedIndex)
                : 0;
            timeHHmm = InstalledState.SanitizeTimeHHmm(_dtpSyncTime != null ? _dtpSyncTime.TimeHHmm : "21:00", "21:00");
        }

        private string GetSelectedSyncMode()
        {
            if (_segSyncMode == null) return "local";
            int idx = _segSyncMode.SelectedIndex;
            if (idx >= 0 && idx < SyncModeKeys.Length) return SyncModeKeys[idx];
            return "local";
        }

        private static string GetWebDavPresetTemplateUrl(string presetKey)
        {
            if (presetKey == "nutstore") return "https://dav.jianguoyun.com/dav/";
            if (presetKey == "alist") return "http://127.0.0.1:5244/dav/";
            if (presetKey == "nextcloud") return "https://nas.example.com/remote.php/dav/files/用户名/";
            return "";
        }

        private static bool IsKnownWebDavTemplateUrl(string url)
        {
            string u = (url ?? "").Trim();
            if (string.IsNullOrEmpty(u)) return true;
            for (int i = 0; i < WebDavPresetKeys.Length; i++)
            {
                string tpl = GetWebDavPresetTemplateUrl(WebDavPresetKeys[i]);
                if (!string.IsNullOrEmpty(tpl) && string.Equals(u, tpl, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void OnWebDavPresetChanged(object sender, EventArgs e)
        {
            int idx = _cmbWebDavPreset.SelectedIndex;
            string presetKey = (idx >= 0 && idx < WebDavPresetKeys.Length) ? WebDavPresetKeys[idx] : "custom";
            UpdateWebDavPresetHint(presetKey);
            if (_suppressSyncEvents) return;

            string tpl = GetWebDavPresetTemplateUrl(presetKey);
            if (!string.IsNullOrEmpty(tpl) && IsKnownWebDavTemplateUrl(_txtWebDavUrl.Text))
            {
                _txtWebDavUrl.Text = tpl;
            }
            if (presetKey == "nutstore" && string.IsNullOrWhiteSpace(_txtWebDavRemoteDir.Text))
            {
                _txtWebDavRemoteDir.Text = "RimeSync";
            }
            UpdateWebDavPreviewAndSummary();
        }

        private void UpdateWebDavPresetHint(string presetKey)
        {
            if (_lblWebDavHint == null) return;
            string hint;
            if (presetKey == "nutstore")
            {
                hint = "坚果云提示：\r\n" +
                       "1) 登录坚果云网页版 →「账户信息 → 安全选项 → 第三方应用管理」生成专用「应用密码」，不能填登录密码。\r\n" +
                       "2) 服务器填 https://dav.jianguoyun.com/dav/ ，并在「远端目录」填写子目录（如 RimeSync），坚果云不允许直接在 /dav/ 根目录建文件。\r\n" +
                       "3) 同步遵循标准 Rime 多端结构，自动拉取各端 *.userdb.txt 合并并上传本机词库与 custom 配置（密码经本机 DPAPI 加密保存）。";
            }
            else if (presetKey == "alist")
            {
                hint = "Alist / OpenList 提示：\r\n" +
                       "1) 服务器地址通常为 http://主机:5244/dav/，账号需在 Alist 后台勾选「WebDAV 读取 / 管理」权限。\r\n" +
                       "2) 若为本机或局域网 HTTPS 自签名测试环境，可按需勾选上方「允许自签名 HTTPS 证书」。\r\n" +
                       "3) 同步只读写各设备 *.userdb.txt 及本机配置备份，绝不上传 366 MB 语法模型或 build 缓存。";
            }
            else if (presetKey == "nextcloud")
            {
                hint = "Nextcloud / 群晖 NAS 提示：\r\n" +
                       "1) Nextcloud 地址一般为 https://域名/remote.php/dav/files/你的用户名/ ；群晖 NAS WebDAV 一般为 https://NAS地址:5006。\r\n" +
                       "2) 若 NAS 使用内网自签名证书导致报错，可勾选上方「允许自签名 HTTPS 证书」。\r\n" +
                       "3) 建议先点右上角「测试连接」，确认远端目录自动创建与设备列举正常后再保存同步。";
            }
            else
            {
                hint = "自定义 WebDAV 提示：\r\n" +
                       "1) 请输入支持 RFC 4918 标准（PROPFIND / MKCOL / GET / PUT）的 HTTP/HTTPS WebDAV 服务地址。\r\n" +
                       "2) 系统会拉取远端各设备目录下的 *.userdb.txt 并调用小狼毫原生合并，同时仅上传本机同步目录的文本/配置产物。\r\n" +
                       "3) 密码使用 Windows DPAPI（CurrentUser）加密存储在 state.json 中，不以明文落盘。";
            }
            _lblWebDavHint.Text = hint;
        }

        private void OnSyncModeChanged(object sender, EventArgs e)
        {
            if (_suppressSyncEvents) return;
            UpdateSyncModeUi();
        }

        private void UpdateSyncModeUi()
        {
            string mode = GetSelectedSyncMode();
            if (_cardSyncLocal != null) _cardSyncLocal.Visible = (mode == "local");
            if (_cardSyncFolder != null) _cardSyncFolder.Visible = (mode == "folder");
            if (_cardSyncWebDav != null) _cardSyncWebDav.Visible = (mode == "webdav");

            bool isLocal = (mode == "local");
            bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
            bool syncOn = (_chkDailySync != null && _chkDailySync.Checked);
            bool schedEnabled = notBusy && !isLocal && syncOn;
            string freq;
            int intervalHours, dow;
            string timeHHmm;
            GetSelectedSyncSchedule(out freq, out intervalHours, out dow, out timeHHmm);

            if (_chkDailySync != null) _chkDailySync.Enabled = notBusy && !isLocal;
            if (_cmbSyncFreq != null) _cmbSyncFreq.Enabled = schedEnabled;
            if (_cmbSyncInterval != null)
            {
                _cmbSyncInterval.Visible = (freq == "hourly");
                _cmbSyncInterval.Enabled = schedEnabled;
            }
            if (_cmbSyncWeekday != null)
            {
                _cmbSyncWeekday.Visible = (freq == "weekly");
                _cmbSyncWeekday.Enabled = schedEnabled;
            }
            if (_dtpSyncTime != null)
            {
                _dtpSyncTime.Visible = (freq == "daily" || freq == "weekly");
                _dtpSyncTime.Enabled = schedEnabled;
            }

            if (_activePageIndex == 5 && _btnFooterPrimary != null)
            {
                _btnFooterPrimary.Text = isLocal ? "保存并切回纯本地模式" : "保存配置并立即同步";
            }
            UpdateSyncSummaryLabel();
            if (_activePageIndex == 5 && !_inLayout)
            {
                LayoutActivePage();
            }
        }

        private void UpdateCloudTargetRowColors()
        {
            if (_cloudTargets == null) return;
            for (int i = 0; i < _cloudTargets.Count && i < _cloudLabels.Count; i++)
            {
                _cloudLabels[i].ForeColor = _cloudTargets[i].IsAvailable ? _palette.AccentInk : _palette.Muted;
            }
        }

        private void UpdateWebDavPreviewAndSummary()
        {
            if (_lblWebDavPreview != null && _txtWebDavUrl != null && _txtWebDavRemoteDir != null)
            {
                Uri bUri, rUri;
                string err;
                if (string.IsNullOrWhiteSpace(_txtWebDavUrl.Text))
                {
                    _lblWebDavPreview.Text = "目标：请填写 WebDAV 服务器地址";
                    _lblWebDavPreview.Tag = "muted";
                    _lblWebDavPreview.ForeColor = _palette.Muted;
                }
                else if (WebDavSyncClient.BuildEffectiveRootUri(_txtWebDavUrl.Text, _txtWebDavRemoteDir.Text, out bUri, out rUri, out err))
                {
                    _lblWebDavPreview.Text = "目标：" + rUri.AbsoluteUri;
                    _lblWebDavPreview.Tag = "info";
                    _lblWebDavPreview.ForeColor = _palette.InfoBlue;
                    _toolTip.SetToolTip(_lblWebDavPreview, rUri.AbsoluteUri);
                }
                else
                {
                    _lblWebDavPreview.Text = "地址提示：" + err;
                    _lblWebDavPreview.Tag = "danger";
                    _lblWebDavPreview.ForeColor = _palette.Danger;
                    _toolTip.SetToolTip(_lblWebDavPreview, err);
                }
            }
            UpdateSyncSummaryLabel();
        }

        private void UpdateSyncSummaryLabel()
        {
            if (_lblSyncSummary == null) return;
            string mode = GetSelectedSyncMode();
            string freq;
            int intervalHours, dow;
            string timeStr;
            GetSelectedSyncSchedule(out freq, out intervalHours, out dow, out timeStr);
            string schedSummary = InstalledState.FormatSyncScheduleSummary(freq, intervalHours, dow, timeStr);
            string schedLine = (_chkDailySync != null && _chkDailySync.Checked && mode != "local")
                ? "自动同步计划：" + schedSummary + " 后台静默执行（断网跳过，关机错过下次开机补跑）。"
                : "自动同步计划：未启用（仅在您点击同步按钮时手动同步）。";

            if (mode == "local")
            {
                _lblSyncSummary.Text =
                    "生效同步目录：纯本地（installation.yaml 不设置 sync_dir，所有词库仅存本机）\r\n" +
                    "自动同步计划：已停用。";
            }
            else if (mode == "folder")
            {
                string dirText = (_txtSyncDir != null && !string.IsNullOrWhiteSpace(_txtSyncDir.Text))
                    ? _txtSyncDir.Text.Trim()
                    : "（尚未选择本地云盘目录）";
                _lblSyncSummary.Text =
                    "生效本地目录：" + dirText + "\r\n" +
                    schedLine;
            }
            else
            {
                string staging = WebDavSyncClient.GetLocalStagingDir(_state.ManagerDir);
                _lblSyncSummary.Text =
                    "WebDAV 本地暂存目录 (sync_dir)：" + staging + "\r\n" +
                    schedLine;
            }
        }
    }
}
