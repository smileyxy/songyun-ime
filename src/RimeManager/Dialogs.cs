// Modal dialogs and window icon helper for SongYun Manager (Uninstall, App Picker, About & Licenses).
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
    internal static class AppIconHelper
    {
        public static void Attach(Form form)
        {
            if (form == null) return;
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
                    form.Icon = managedIcon;
                }
                catch { }

                EventHandler onHandle = delegate
                {
                    SystemIntegration.SetWindowIcons(form.Handle, hBig, hSmall);
                };
                form.HandleCreated += onHandle;
                if (form.IsHandleCreated)
                {
                    SystemIntegration.SetWindowIcons(form.Handle, hBig, hSmall);
                }
                form.Disposed += delegate
                {
                    SystemIntegration.DestroyIconHandle(hBig);
                    SystemIntegration.DestroyIconHandle(hSmall);
                    if (managedIcon != null)
                    {
                        try { managedIcon.Dispose(); } catch { }
                    }
                };
                return;
            }

            Icon fallback = SystemIntegration.LoadOwnAppIcon();
            if (fallback != null)
            {
                form.Icon = fallback;
                form.Disposed += delegate
                {
                    try { fallback.Dispose(); } catch { }
                };
            }
        }
    }

    internal static class DialogCardScroll
    {
        public static Panel AttachScrollableLabel(Form owner, ModernCard card, Label lbl, Rectangle bounds, Color bgColor, bool isDark)
        {
            var pnlScroll = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AutoScroll = true,
                AutoScrollMargin = new Size(0, 4),
                BackColor = bgColor
            };
            DwmHelper.ApplyControlScrollTheme(pnlScroll, isDark);

            lbl.Location = Point.Empty;
            lbl.AutoSize = true;
            lbl.UseMnemonic = false;
            lbl.BackColor = bgColor;
            lbl.MaximumSize = new Size(Math.Max(120, bounds.Width - 2), 0);

            pnlScroll.Controls.Add(lbl);
            card.Controls.Add(pnlScroll);

            EventHandler syncWrap = delegate
            {
                if (pnlScroll.IsDisposed || lbl.IsDisposed) return;
                int targetW = Math.Max(120, pnlScroll.ClientSize.Width - 2);
                if (lbl.MaximumSize.Width != targetW)
                {
                    lbl.MaximumSize = new Size(targetW, 0);
                    int afterW = Math.Max(120, pnlScroll.ClientSize.Width - 2);
                    if (afterW < targetW)
                    {
                        lbl.MaximumSize = new Size(afterW, 0);
                    }
                }
            };

            pnlScroll.SizeChanged += syncWrap;
            if (owner != null)
            {
                owner.Load += syncWrap;
            }
            return pnlScroll;
        }
    }

    internal sealed class CleanUninstallDialog : Form
    {
        private readonly ModernPresetCard _cardClean;
        private readonly ModernPresetCard _cardBackup;
        public bool BackupToDesktop { get; private set; }

        public CleanUninstallDialog(InstalledState state) : this(state, null)
        {
        }

        public CleanUninstallDialog(InstalledState state, ThemePalette palette)
        {
            SuspendLayout();
            ThemePalette pal = palette ?? ThemePalette.Resolve(state != null ? state.UiThemeMode : "auto");
            string rootDir = (state != null && !string.IsNullOrEmpty(state.RootDir)) ? state.RootDir : @"D:\Program Files\Rime";
            string userDataDir = (state != null && !string.IsNullOrEmpty(state.UserDataDir)) ? state.UserDataDir : Path.Combine(rootDir, "UserData");
            bool isSplitUser = SystemIntegration.IsCustomSplitUserData(rootDir, userDataDir);

            int summaryH = isSplitUser ? 178 : 154;
            int yOff = summaryH - 142;

            Text = "彻底卸载" + ProductIdentity.SuiteNameZh + "（零残留清理）";
            ClientSize = new Size(540, 460 + yOff);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = pal.WindowBg;
            ForeColor = pal.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);
            HandleCreated += delegate
            {
                DwmHelper.ApplyDarkTitleBar(this, pal.IsDark);
            };

            var lblTitle = new Label
            {
                Text = "将彻底移除" + ProductIdentity.SuiteNameZh + "、小狼毫引擎及其所有本地数据",
                Font = new Font("Microsoft YaHei UI", 11.25f, FontStyle.Bold),
                ForeColor = pal.Ink,
                Location = new Point(20, 16),
                AutoSize = true
            };

            var lblSubtitle = new Label
            {
                Text = "注销系统输入法服务并清理注册表与本地目录，云盘同步文件夹不受影响。",
                Font = new Font("Microsoft YaHei UI", 8.75f),
                ForeColor = pal.Muted,
                Location = new Point(20, 42),
                AutoSize = true
            };

            var cardSummary = new ModernCard
            {
                HeaderTitle = "清理范围声明",
                IsDangerCard = true,
                Location = new Point(20, 70),
                Size = new Size(500, summaryH)
            };

            string pathBullets = isSplitUser
                ? ("• 彻底移除输入法程序目录：" + rootDir + "\r\n• 彻底移除独立词库与模型目录：" + userDataDir + "\r\n")
                : ("• 彻底移除输入法程序与本地词库目录：" + rootDir + "\r\n");

            var lblDetails = new Label
            {
                Text = "• 注销 Windows 系统输入法组件并退出后台服务\r\n" +
                       "• 清除定时计划任务、开始菜单快捷方式及系统配置项\r\n" +
                       pathBullets +
                       "• 绝不会删除 iCloud / 网盘同步文件夹或 WebDAV 远端备份",
                ForeColor = pal.Ink
            };
            DialogCardScroll.AttachScrollableLabel(this, cardSummary, lblDetails, new Rectangle(16, 44, 468, summaryH - 54), pal.DangerSoft, pal.IsDark);
            cardSummary.ApplyTheme(pal);

            var lblStrategy = new Label
            {
                Text = "选择本地词库与配置处理方式",
                Font = new Font("Microsoft YaHei UI", 8.75f, FontStyle.Bold),
                ForeColor = pal.Muted,
                Location = new Point(20, 224 + yOff),
                AutoSize = true
            };

            _cardClean = new ModernPresetCard
            {
                ShowRadioIndicator = true,
                CardTitle = "直接彻底删除全部本地文件",
                BadgeText = "默认",
                MetaText = "不留任何本地自造词与个人配置残留，适合彻底清理或全新安装",
                Selected = true,
                Location = new Point(20, 248 + yOff),
                Size = new Size(500, 68)
            };
            _cardClean.ApplyTheme(pal);

            _cardBackup = new ModernPresetCard
            {
                ShowRadioIndicator = true,
                CardTitle = "先备份个人词库与配置到桌面，再彻底卸载",
                BadgeText = "保留习惯",
                MetaText = "自动将个人自造词与偏好配置备份至桌面后再移除本机目录",
                Selected = false,
                Location = new Point(20, 324 + yOff),
                Size = new Size(500, 68)
            };
            _cardBackup.ApplyTheme(pal);

            _cardClean.Click += delegate
            {
                _cardClean.Selected = true;
                _cardBackup.Selected = false;
            };
            _cardBackup.Click += delegate
            {
                _cardClean.Selected = false;
                _cardBackup.Selected = true;
            };

            var footerDivider = new Panel
            {
                Location = new Point(0, 404 + yOff),
                Size = new Size(540, 1),
                BackColor = pal.Hairline
            };

            var btnConfirm = new ModernButton
            {
                Text = "确认彻底卸载",
                Variant = ModernButtonVariant.Danger,
                Location = new Point(272, 415 + yOff),
                Size = new Size(136, 34)
            };
            btnConfirm.ApplyTheme(pal);
            btnConfirm.Click += delegate
            {
                BackupToDesktop = _cardBackup.Selected;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnCancel = new ModernButton
            {
                Text = "取消",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(420, 415 + yOff),
                Size = new Size(100, 34),
                DialogResult = DialogResult.Cancel
            };
            btnCancel.ApplyTheme(pal);

            Controls.Add(lblTitle);
            Controls.Add(lblSubtitle);
            Controls.Add(cardSummary);
            Controls.Add(lblStrategy);
            Controls.Add(_cardClean);
            Controls.Add(_cardBackup);
            Controls.Add(footerDivider);
            Controls.Add(btnConfirm);
            Controls.Add(btnCancel);
            AcceptButton = btnCancel;
            CancelButton = btnCancel;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            Load += delegate { UiDraw.ClampFormToWorkingArea(this, 420, 300); };
        }
    }

    internal sealed class MigrateUserDataDialog : Form
    {
        private readonly InstalledState _state;
        private readonly ThemePalette _palette;
        private readonly ModernInputBox _txtTargetDir;
        private readonly ModernToggle _chkDeleteOld;
        private readonly Label _lblCurrentSize;

        public string TargetUserDataDir { get; private set; }
        public bool DeleteOldAfterSuccess { get; private set; }

        public MigrateUserDataDialog(InstalledState state, ThemePalette palette)
        {
            _state = state;
            _palette = palette ?? ThemePalette.Resolve(state != null ? state.UiThemeMode : "auto");
            SuspendLayout();

            Text = "迁移词库与模型数据目录 (UserData)";
            ClientSize = new Size(560, 416);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);
            HandleCreated += delegate { DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark); };

            var lblTitle = new Label
            {
                Text = "将个人词库、自造词与万象模型安全迁移至新目录",
                Font = new Font("Microsoft YaHei UI", 11.2f, FontStyle.Bold),
                ForeColor = _palette.Ink,
                Location = new Point(20, 16),
                AutoSize = true
            };

            var lblSub = new Label
            {
                Text = "Weasel 与配置中心程序保留在原目录，仅独立迁移 UserData 数据与 RimeUserDir 注册表。",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                ForeColor = _palette.Muted,
                Location = new Point(20, 42),
                Size = new Size(520, 19),
                AutoEllipsis = true
            };

            var cardInfo = new ModernCard
            {
                HeaderTitle = "当前数据目录与迁移保障",
                Location = new Point(20, 70),
                Size = new Size(520, 124)
            };

            string curDir = (_state != null && !string.IsNullOrEmpty(_state.UserDataDir)) ? _state.UserDataDir : "";
            var lblCurPath = new Label
            {
                Text = "当前路径：" + curDir,
                Location = new Point(16, 44),
                Size = new Size(488, 20),
                AutoEllipsis = true,
                ForeColor = _palette.Ink,
                BackColor = Color.Transparent
            };

            _lblCurrentSize = new Label
            {
                Text = "当前体积：正在后台统计文件数量与磁盘占用...",
                Tag = "muted",
                Location = new Point(16, 66),
                Size = new Size(488, 19),
                AutoEllipsis = true,
                ForeColor = _palette.Muted,
                BackColor = Color.Transparent
            };

            var lblSafety = new Label
            {
                Text = "迁移流程：停止引擎 -> 完整复制 -> 逐文件校验 -> 切换部署并自动回滚异常。",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.4f),
                Location = new Point(16, 90),
                Size = new Size(488, 20),
                AutoEllipsis = true,
                ForeColor = _palette.Muted,
                BackColor = Color.Transparent
            };
            cardInfo.Controls.AddRange(new Control[] { lblCurPath, _lblCurrentSize, lblSafety });
            cardInfo.ApplyTheme(_palette);

            var cardTarget = new ModernCard
            {
                HeaderTitle = "选择目标目录与旧目录处理",
                Location = new Point(20, 204),
                Size = new Size(520, 144)
            };

            _txtTargetDir = new ModernInputBox
            {
                Location = new Point(16, 48),
                Size = new Size(388, 30),
                Text = "",
                PlaceholderText = "可直接输入/粘贴空的迁移目标路径（支持隐藏目录与 %AppData%）"
            };
            _txtTargetDir.ApplyTheme(_palette);

            var btnBrowse = new ModernButton
            {
                Text = "选择目录...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(414, 48),
                Size = new Size(90, 30)
            };
            btnBrowse.ApplyTheme(_palette);
            btnBrowse.Click += delegate
            {
                string picked;
                if (ModernFolderPicker.TryPickFolder(this, "选择词库与模型迁移目标文件夹（可直接输入或粘贴隐藏目录路径）", _txtTargetDir.Text, out picked))
                {
                    _txtTargetDir.Text = SystemIntegration.NormalizePickedUserDataDir(picked);
                }
            };

            _chkDeleteOld = new ModernToggle
            {
                Checked = true,
                Location = new Point(464, 96),
                Size = new Size(40, 22)
            };
            _chkDeleteOld.ApplyTheme(_palette);

            var lblDelOld = new Label
            {
                Text = "迁移并验证部署成功后自动清理原目录（关闭可保留旧目录作备份）",
                Location = new Point(16, 96),
                Size = new Size(438, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Cursor = Cursors.Hand,
                ForeColor = _palette.Ink,
                BackColor = Color.Transparent
            };
            lblDelOld.Click += delegate { _chkDeleteOld.Checked = !_chkDeleteOld.Checked; };

            cardTarget.Controls.AddRange(new Control[] { _txtTargetDir, btnBrowse, lblDelOld, _chkDeleteOld });
            cardTarget.ApplyTheme(_palette);

            var divFooter = new Panel
            {
                Location = new Point(0, 360),
                Size = new Size(560, 1),
                BackColor = _palette.Hairline
            };

            var btnStart = new ModernButton
            {
                Text = "开始安全迁移",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(304, 371),
                Size = new Size(126, 34)
            };
            btnStart.ApplyTheme(_palette);
            btnStart.Click += OnConfirmClick;

            var btnCancel = new ModernButton
            {
                Text = "取消",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(440, 371),
                Size = new Size(100, 34),
                DialogResult = DialogResult.Cancel
            };
            btnCancel.ApplyTheme(_palette);

            Controls.AddRange(new Control[]
            {
                lblTitle, lblSub, cardInfo, cardTarget, divFooter, btnStart, btnCancel
            });
            AcceptButton = btnStart;
            CancelButton = btnCancel;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            Load += delegate
            {
                UiDraw.ClampFormToWorkingArea(this, 420, 300);
                var probe = new Thread(delegate()
                {
                    int files;
                    long bytes;
                    SystemIntegration.MeasureDirectoryStats(curDir, out files, out bytes);
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (!IsDisposed)
                                {
                                    _lblCurrentSize.Text = string.Format("当前体积：共 {0} 个文件，约 {1:F1} MB（需预留同等以上空间）", files, bytes / 1048576.0);
                                }
                            });
                        }
                    }
                    catch { }
                });
                probe.IsBackground = true;
                probe.Start();
            };
        }

        private void OnConfirmClick(object sender, EventArgs e)
        {
            string rawTarget = (_txtTargetDir.Text ?? "").Trim();
            string normTarget, err;
            string rootDir = _state != null ? _state.RootDir : "";
            string syncDir = _state != null ? _state.SyncDir : "";
            if (!SystemIntegration.ValidateUserDataDir(rawTarget, rootDir, syncDir, out normTarget, out err))
            {
                ModernMessageBox.Show(this, _palette, err, "目标目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string oldDir = (_state != null && !string.IsNullOrEmpty(_state.UserDataDir)) ? Path.GetFullPath(_state.UserDataDir).TrimEnd('\\') : "";
            if (!string.IsNullOrEmpty(oldDir))
            {
                string nt = normTarget.TrimEnd('\\');
                if (nt.Equals(oldDir, StringComparison.OrdinalIgnoreCase) ||
                    nt.StartsWith(oldDir + "\\", StringComparison.OrdinalIgnoreCase) ||
                    oldDir.StartsWith(nt + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    ModernMessageBox.Show(this, _palette, "目标目录不能与当前词库目录相同或互相嵌套。", "目标目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            if (Directory.Exists(normTarget) && Directory.GetFileSystemEntries(normTarget).Length > 0)
            {
                ModernMessageBox.Show(this, _palette, "目标目录非空，请选择空文件夹或新建子目录以避免覆盖无关文件。", "目标目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            TargetUserDataDir = normTarget;
            DeleteOldAfterSuccess = _chkDeleteOld.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class RunningAppPickerDialog : Form
    {
        private readonly ThemePalette _palette;
        private readonly ModernInputBox _txtFilter;
        private readonly ModernListBox _listBox;
        private readonly ModernButton _btnConfirm;
        private readonly ModernButton _btnRefresh;
        private readonly Label _lblCount;
        private List<RunningAppInfo> _allApps = new List<RunningAppInfo>();
        private readonly List<RunningAppInfo> _filteredApps = new List<RunningAppInfo>();

        public string SelectedExeName { get; private set; }

        public RunningAppPickerDialog(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            SuspendLayout();
            Text = "选择当前正在运行的程序窗口";
            ClientSize = new Size(528, 456);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);
            HandleCreated += delegate { DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark); };

            var lblHead = new Label
            {
                Text = "双击列表中任意窗口即可添加，选中程序打开时将默认处于英文状态",
                Tag = "muted",
                ForeColor = _palette.Muted,
                Location = new Point(18, 14),
                Size = new Size(492, 22),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _txtFilter = new ModernInputBox
            {
                Location = new Point(18, 44),
                Size = new Size(418, 30),
                PlaceholderText = "输入进程名或窗口标题快速筛选..."
            };
            _txtFilter.TextChanged += delegate { ApplyFilter(); };
            _txtFilter.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (_filteredApps.Count == 0) return;
                if (e.KeyCode == Keys.Down)
                {
                    e.SuppressKeyPress = true;
                    int next = (_listBox.SelectedIndex < 0) ? 0 : Math.Min(_filteredApps.Count - 1, _listBox.SelectedIndex + 1);
                    _listBox.SelectedIndex = next;
                }
                else if (e.KeyCode == Keys.Up)
                {
                    e.SuppressKeyPress = true;
                    int prev = (_listBox.SelectedIndex <= 0) ? 0 : (_listBox.SelectedIndex - 1);
                    _listBox.SelectedIndex = prev;
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    ConfirmSelection();
                }
            };

            _btnRefresh = new ModernButton
            {
                Text = "刷新",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(444, 44),
                Size = new Size(66, 30)
            };
            _btnRefresh.Click += delegate { LoadApps(); };

            _listBox = new ModernListBox
            {
                Location = new Point(18, 84),
                Size = new Size(492, 306),
                ItemHeight = 34,
                PrimaryColumnWidth = 156,
                EmptyText = "未检测到可用的图形窗口程序"
            };
            _listBox.SelectedIndexChanged += delegate
            {
                _btnConfirm.Enabled = (_listBox.SelectedIndex >= 0 && _listBox.SelectedIndex < _filteredApps.Count);
            };
            _listBox.ItemActivated += delegate { ConfirmSelection(); };

            var divFooter = new Panel
            {
                Tag = "hairline",
                Location = new Point(0, 400),
                Size = new Size(528, 1),
                BackColor = _palette.Hairline
            };

            _lblCount = new Label
            {
                Text = "",
                Tag = "muted",
                ForeColor = _palette.Muted,
                Location = new Point(18, 417),
                Size = new Size(254, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _btnConfirm = new ModernButton
            {
                Text = "添加到默认英文",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(282, 411),
                Size = new Size(134, 34),
                Enabled = false
            };
            _btnConfirm.Click += delegate { ConfirmSelection(); };

            var btnCancel = new ModernButton
            {
                Text = "取消",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(426, 411),
                Size = new Size(84, 34),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange(new Control[]
            {
                lblHead, _txtFilter, _btnRefresh, _listBox, divFooter, _lblCount, _btnConfirm, btnCancel
            });
            AcceptButton = _btnConfirm;
            CancelButton = btnCancel;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            UiDraw.ApplyThemeTree(this, _palette);

            Load += delegate
            {
                UiDraw.ClampFormToWorkingArea(this, 420, 300);
                LoadApps();
            };
        }

        private void LoadApps()
        {
            _allApps = SystemIntegration.ListRunningWindowApps() ?? new List<RunningAppInfo>();
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            string prevExe = (_listBox.SelectedIndex >= 0 && _listBox.SelectedIndex < _filteredApps.Count)
                ? (_filteredApps[_listBox.SelectedIndex].ExeName ?? "")
                : "";
            string q = (_txtFilter.Text ?? "").Trim();

            _filteredApps.Clear();
            var listItems = new List<ModernListItem>();
            int restoreIdx = 0;

            for (int i = 0; i < _allApps.Count; i++)
            {
                RunningAppInfo app = _allApps[i];
                if (app == null) continue;
                if (!string.IsNullOrEmpty(q))
                {
                    bool hitExe = !string.IsNullOrEmpty(app.ExeName) && app.ExeName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool hitTitle = !string.IsNullOrEmpty(app.WindowTitle) && app.WindowTitle.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hitExe && !hitTitle) continue;
                }
                if (!string.IsNullOrEmpty(prevExe) && string.Equals(app.ExeName, prevExe, StringComparison.OrdinalIgnoreCase))
                {
                    restoreIdx = _filteredApps.Count;
                }
                _filteredApps.Add(app);
                listItems.Add(new ModernListItem
                {
                    PrimaryText = app.ExeName ?? "",
                    SecondaryText = app.WindowTitle ?? "",
                    PrimaryMonospace = true,
                    Tag = app
                });
            }

            if (_allApps.Count == 0)
            {
                _listBox.EmptyText = "未检测到可用的图形窗口程序";
                _lblCount.Text = "未检测到可用的图形窗口程序";
            }
            else if (string.IsNullOrEmpty(q))
            {
                _listBox.EmptyText = "未检测到可用的图形窗口程序";
                _lblCount.Text = string.Format("共检测到 {0} 个运行中的窗口程序", _allApps.Count);
            }
            else
            {
                _listBox.EmptyText = "未找到匹配的程序窗口";
                _lblCount.Text = string.Format("匹配 {0} / {1} 个运行中的窗口程序", _filteredApps.Count, _allApps.Count);
            }

            _listBox.SetItems(listItems);
            if (_filteredApps.Count > 0)
            {
                _listBox.SelectedIndex = restoreIdx;
                _btnConfirm.Enabled = true;
            }
            else
            {
                _btnConfirm.Enabled = false;
            }
        }

        private void ConfirmSelection()
        {
            int idx = _listBox.SelectedIndex;
            if (idx < 0 || idx >= _filteredApps.Count) return;
            SelectedExeName = _filteredApps[idx].ExeName;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class AboutLicenseDialog : Form
    {
        private readonly InstalledState _state;
        private readonly ThemePalette _palette;
        private readonly Label _lblUpdateStatus;
        private readonly ModernButton _btnCheckSuite;
        private readonly ModernButton _btnClose;
        private SuiteReleaseInfo _foundSuiteRelease;
        private bool _checkingSuite = false;

        public SuiteReleaseInfo RequestedSuiteUpgrade { get; private set; }

        public AboutLicenseDialog(InstalledState state, ThemePalette palette)
            : this(state, palette, null)
        {
        }

        public AboutLicenseDialog(InstalledState state, ThemePalette palette, SuiteReleaseInfo cachedRelease)
        {
            _state = state;
            _palette = palette ?? ThemePalette.Resolve(state != null ? state.UiThemeMode : "auto");

            SuspendLayout();
            Text = "关于与开源许可 · " + ProductIdentity.SuiteNameZh;
            ClientSize = new Size(560, 496);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);
            HandleCreated += delegate { DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark); };

            var pnlBrand = new Panel
            {
                Location = new Point(20, 18),
                Size = new Size(44, 44),
                BackColor = Color.Transparent
            };
            pnlBrand.Paint += delegate(object s, PaintEventArgs pe)
            {
                UiDraw.PaintAppMark(pe.Graphics, pnlBrand.ClientRectangle, _palette, Font);
            };

            var lblTitle = new Label
            {
                Text = ProductIdentity.SuiteProductDisplayName,
                Font = new Font("Microsoft YaHei UI", 12.0f, FontStyle.Bold),
                ForeColor = _palette.Ink,
                Location = new Point(74, 16),
                Size = new Size(466, 24),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            var lblSub = new Label
            {
                Text = string.Format("版本 v{0}  ·  {1} 开源协议  ·  发布者：{2}",
                    ProductIdentity.SuiteVersion, ProductIdentity.LicenseName, ProductIdentity.Publisher),
                Font = new Font("Microsoft YaHei UI", 8.8f),
                ForeColor = _palette.Muted,
                Location = new Point(74, 42),
                Size = new Size(466, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            var lnkRepo = new LinkLabel
            {
                Text = "项目主页：" + ProductIdentity.RepoUrl,
                Font = new Font("Microsoft YaHei UI", 8.7f),
                LinkColor = _palette.Accent,
                ActiveLinkColor = _palette.AccentHover,
                VisitedLinkColor = _palette.Accent,
                Location = new Point(20, 74),
                Size = new Size(520, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            lnkRepo.LinkClicked += delegate { OpenUrlSafe(ProductIdentity.RepoUrl); };

            var cardUpstream = new ModernCard
            {
                HeaderTitle = "上游开源组件与致谢声明",
                HeaderRightText = "第三方源码与协议汇总",
                Location = new Point(20, 102),
                Size = new Size(520, 266)
            };

            var lblNotice = new Label
            {
                Text =
                    "• RIME 小狼毫引擎 (rime/weasel) — GNU GPL-3.0\r\n" +
                    "  官方稳定内核，未修改二进制原样集成，提供 TSF / IMM 系统输入服务。\r\n\r\n" +
                    "• 雾凇拼音词库 (iDvel/rime-ice) — GNU GPL-3.0\r\n" +
                    "  已按全拼场景裁剪非必要方案，并新增 suite_*.lua 与配置中心参数覆盖。\r\n\r\n" +
                    "• 万象中文语法模型 (amzxyz) — CC BY 4.0\r\n" +
                    "  基于 RIME-LMDG / rime-wanxiang-data 分发（model 未经修改，无背书关联）。\r\n\r\n" +
                    "• 本项目为独立社区维护的开源发行套件，与上述上游项目作者无从属或背书关联。",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                ForeColor = _palette.Ink
            };
            DialogCardScroll.AttachScrollableLabel(this, cardUpstream, lblNotice, new Rectangle(16, 44, 488, 210), _palette.Surface, _palette.IsDark);
            cardUpstream.ApplyTheme(_palette);

            _lblUpdateStatus = new Label
            {
                Text = "套件状态：本地版本 v" + ProductIdentity.SuiteVersion + "（可点击右侧检查 GitHub Releases）",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                ForeColor = _palette.Muted,
                Location = new Point(20, 380),
                Size = new Size(520, 42),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            var footerDivider = new Panel
            {
                Location = new Point(0, 436),
                Size = new Size(560, 1),
                BackColor = _palette.Hairline
            };

            var btnOpenLicense = new ModernButton
            {
                Text = "打开开源许可",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(20, 448),
                Size = new Size(122, 34)
            };
            btnOpenLicense.ApplyTheme(_palette);
            btnOpenLicense.Click += delegate
            {
                OpenDocOrUrl("LICENSE", ProductIdentity.RepoUrl + "/blob/main/LICENSE");
            };

            var btnOpenNotices = new ModernButton
            {
                Text = "打开第三方声明",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(150, 448),
                Size = new Size(126, 34)
            };
            btnOpenNotices.ApplyTheme(_palette);
            btnOpenNotices.Click += delegate
            {
                OpenDocOrUrl("THIRD_PARTY_NOTICES.md", ProductIdentity.RepoUrl + "/blob/main/THIRD_PARTY_NOTICES.md");
            };

            _btnCheckSuite = new ModernButton
            {
                Text = "检查套件新版",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(284, 448),
                Size = new Size(122, 34)
            };
            _btnCheckSuite.ApplyTheme(_palette);
            _btnCheckSuite.Click += OnCheckSuiteClick;

            _btnClose = new ModernButton
            {
                Text = "关闭",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(450, 448),
                Size = new Size(90, 34),
                DialogResult = DialogResult.OK
            };
            _btnClose.ApplyTheme(_palette);

            Controls.AddRange(new Control[]
            {
                pnlBrand, lblTitle, lblSub, lnkRepo,
                cardUpstream, _lblUpdateStatus, footerDivider,
                btnOpenLicense, btnOpenNotices, _btnCheckSuite, _btnClose
            });
            AcceptButton = _btnClose;
            CancelButton = _btnClose;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            Load += delegate
            {
                UiDraw.ClampFormToWorkingArea(this, 420, 300);
                ResizeCheckSuiteButton();
            };

            if (cachedRelease != null && cachedRelease.Checked)
            {
                ApplySuiteReleaseResult(cachedRelease);
            }
        }

        private void ResizeCheckSuiteButton()
        {
            if (_btnCheckSuite == null || _btnClose == null) return;
            float s = UiDraw.GetControlScale(this);
            int btnH = Math.Max((int)Math.Round(34f * s), _btnClose.Height);
            int minW = (int)Math.Round(122f * s);
            int needW;
            using (var drawF = (_btnCheckSuite.Variant == ModernButtonVariant.Primary) ? new Font(_btnCheckSuite.Font, FontStyle.Bold) : _btnCheckSuite.Font)
            {
                needW = UiDraw.MeasureTextForControl(_btnCheckSuite, _btnCheckSuite.Text ?? "", drawF, new Size(400, btnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(26f * s);
            }
            int nextW = Math.Max(minW, needW);
            int gap = (int)Math.Round(10f * s);
            int maxRight = _btnClose.Left - gap;
            int minLeft = (int)Math.Round(20f * s);
            int finalW = Math.Min(nextW, Math.Max(60, maxRight - minLeft));
            _btnCheckSuite.Bounds = new Rectangle(maxRight - finalW, _btnClose.Top, finalW, btnH);
        }

        private void OnCheckSuiteClick(object sender, EventArgs e)
        {
            if (_foundSuiteRelease != null)
            {
                if (!string.IsNullOrEmpty(_foundSuiteRelease.OnlineSetupUrl))
                {
                    RequestedSuiteUpgrade = _foundSuiteRelease;
                    DialogResult = DialogResult.Retry;
                    Close();
                }
                else
                {
                    OpenUrlSafe(_foundSuiteRelease.ReleaseUrl);
                }
                return;
            }

            if (_checkingSuite) return;
            _checkingSuite = true;
            _btnCheckSuite.Enabled = false;
            _lblUpdateStatus.ForeColor = _palette.AccentInk;
            _lblUpdateStatus.Text = "正在查询 GitHub Releases (" + ProductIdentity.RepoOwner + "/" + ProductIdentity.RepoName + ")...";

            string mirMode = _state != null ? _state.MirrorMode : "auto";
            string mirPrefix = _state != null ? _state.CustomMirrorPrefix : "";
            var t = new Thread(delegate()
            {
                SuiteReleaseInfo info = UpstreamClient.CheckSuiteLatest(mirMode, mirPrefix, null);
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed) return;
                            _checkingSuite = false;
                            _btnCheckSuite.Enabled = true;
                            ApplySuiteReleaseResult(info);
                        });
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void ApplySuiteReleaseResult(SuiteReleaseInfo info)
        {
            if (info == null) return;
            if (info.Checked && !string.IsNullOrEmpty(info.LatestVersion))
            {
                int cmp = SystemIntegration.CompareVersions(info.LatestVersion, ProductIdentity.SuiteVersion);
                if (cmp > 0)
                {
                    _foundSuiteRelease = info;
                    if (!string.IsNullOrEmpty(info.OnlineSetupUrl))
                    {
                        double sizeMb = info.OnlineSetupSize > 0 ? (info.OnlineSetupSize / 1048576.0) : 15.0;
                        _lblUpdateStatus.ForeColor = _palette.AccentInk;
                        _lblUpdateStatus.Text = string.Format("发现松韵套件新版 v{0}（当前 v{1}，约 {2:F1} MB），点击下方按钮即可一键原地升级。",
                            info.LatestVersion, ProductIdentity.SuiteVersion, sizeMb);
                        _btnCheckSuite.Text = "一键升级 v" + info.LatestVersion;
                        _btnCheckSuite.Variant = ModernButtonVariant.Primary;
                        _btnClose.Variant = ModernButtonVariant.Secondary;
                        _btnCheckSuite.ApplyTheme(_palette);
                        _btnClose.ApplyTheme(_palette);
                        ResizeCheckSuiteButton();
                    }
                    else
                    {
                        _lblUpdateStatus.ForeColor = _palette.AccentInk;
                        _lblUpdateStatus.Text = string.Format("发现新版 v{0}（当前 v{1}），可点击下方按钮前往 GitHub 发布页下载更新。",
                            info.LatestVersion, ProductIdentity.SuiteVersion);
                        _btnCheckSuite.Text = "前往发布页";
                        _btnCheckSuite.Variant = ModernButtonVariant.Primary;
                        _btnClose.Variant = ModernButtonVariant.Secondary;
                        _btnCheckSuite.ApplyTheme(_palette);
                        _btnClose.ApplyTheme(_palette);
                        ResizeCheckSuiteButton();
                    }
                }
                else
                {
                    _foundSuiteRelease = null;
                    _lblUpdateStatus.ForeColor = _palette.StatusGreen;
                    _lblUpdateStatus.Text = string.Format("当前已是最新发行版 v{0}（远端：{1}）。",
                        ProductIdentity.SuiteVersion, info.LatestVersion);
                }
            }
            else if (info.NotPublishedYet)
            {
                _foundSuiteRelease = null;
                _lblUpdateStatus.ForeColor = _palette.Muted;
                _lblUpdateStatus.Text = "当前为 v" + ProductIdentity.SuiteVersion + "，远端尚未发布新 Release tag。";
            }
            else
            {
                _foundSuiteRelease = null;
                _lblUpdateStatus.ForeColor = _palette.Danger;
                _lblUpdateStatus.Text = "检查失败：" + (string.IsNullOrEmpty(info.Error) ? "网络超时或 API 受限" : info.Error);
            }
        }

        private void OpenDocOrUrl(string fileName, string fallbackUrl)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? "";
            string mgrDir = (_state != null && !string.IsNullOrEmpty(_state.ManagerDir)) ? _state.ManagerDir : "";
            string[] candidates = new string[]
            {
                string.IsNullOrEmpty(baseDir) ? "" : Path.Combine(baseDir, fileName),
                string.IsNullOrEmpty(mgrDir) ? "" : Path.Combine(mgrDir, fileName),
                string.IsNullOrEmpty(baseDir) ? "" : Path.Combine(Path.GetFullPath(Path.Combine(baseDir, "..")), fileName)
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i]))
                {
                    try
                    {
                        Process.Start("notepad.exe", "\"" + candidates[i] + "\"");
                        return;
                    }
                    catch { }
                }
            }
            OpenUrlSafe(fallbackUrl);
        }

        private static void OpenUrlSafe(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch { }
        }
    }

    internal sealed class SuiteUpgradeConfirmDialog : Form
    {
        private readonly ThemePalette _palette;

        public SuiteUpgradeConfirmDialog(SuiteReleaseInfo info, ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            string latestVer = (info != null && !string.IsNullOrEmpty(info.LatestVersion)) ? info.LatestVersion : "新版";
            double sizeMb = (info != null && info.OnlineSetupSize > 0) ? (info.OnlineSetupSize / 1048576.0) : 15.0;
            string releaseUrl = (info != null && !string.IsNullOrEmpty(info.ReleaseUrl)) ? info.ReleaseUrl : ProductIdentity.ReleasesPageUrl;
            string dateRight = "v" + latestVer;
            if (info != null && !string.IsNullOrEmpty(info.PublishedAt) && info.PublishedAt.Length >= 10)
            {
                dateRight = "发布于 " + info.PublishedAt.Substring(0, 10);
            }

            SuspendLayout();
            Text = "升级" + ProductIdentity.SuiteNameZh + " · v" + latestVer;
            ClientSize = new Size(560, 466);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);
            HandleCreated += delegate { DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark); };

            var pnlBrand = new Panel
            {
                Location = new Point(20, 18),
                Size = new Size(44, 44),
                BackColor = Color.Transparent
            };
            pnlBrand.Paint += delegate(object s, PaintEventArgs pe)
            {
                UiDraw.PaintAppMark(pe.Graphics, pnlBrand.ClientRectangle, _palette, Font);
            };

            var lblTitle = new Label
            {
                Text = "发现" + ProductIdentity.SuiteNameZh + "新版本 v" + latestVer,
                Font = new Font("Microsoft YaHei UI", 11.6f, FontStyle.Bold),
                ForeColor = _palette.Ink,
                Location = new Point(74, 16),
                Size = new Size(466, 24),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            var lblSub = new Label
            {
                Text = string.Format("当前版本 v{0}  ·  极速升级包约 {1:F1} MB（不重下词库与语法模型）",
                    ProductIdentity.SuiteVersion, sizeMb),
                Font = new Font("Microsoft YaHei UI", 8.7f),
                ForeColor = _palette.Muted,
                Location = new Point(74, 42),
                Size = new Size(466, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            var cardNotes = new ModernCard
            {
                HeaderTitle = "版本更新说明",
                HeaderRightText = dateRight,
                Location = new Point(20, 74),
                Size = new Size(520, 274)
            };

            var lblNotes = new Label
            {
                Text = UpstreamClient.FormatReleaseNotesSummary(info != null ? info.ReleaseNotes : "", 14, 720),
                Font = new Font("Microsoft YaHei UI", 8.8f),
                ForeColor = _palette.Ink
            };
            DialogCardScroll.AttachScrollableLabel(this, cardNotes, lblNotes, new Rectangle(16, 44, 488, 218), _palette.Surface, _palette.IsDark);
            cardNotes.ApplyTheme(_palette);

            var lblSafe = new Label
            {
                Text = "安全保障：下载后自动校验 SHA-256 与内嵌签名结构；支持标准用户免 UAC 原地替换程序并自动迁移配置重新部署，完整保留个人词库、自造词与万象模型。",
                Font = new Font("Microsoft YaHei UI", 8.4f),
                ForeColor = _palette.Muted,
                Location = new Point(20, 358),
                Size = new Size(520, 40),
                BackColor = Color.Transparent
            };

            var footerDivider = new Panel
            {
                Location = new Point(0, 408),
                Size = new Size(560, 1),
                BackColor = _palette.Hairline
            };

            var btnReleasePage = new ModernButton
            {
                Text = "查看发布页",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(20, 420),
                Size = new Size(108, 34)
            };
            btnReleasePage.ApplyTheme(_palette);
            btnReleasePage.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo { FileName = releaseUrl, UseShellExecute = true }); } catch { }
            };

            var btnLater = new ModernButton
            {
                Text = "稍后再说",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(312, 420),
                Size = new Size(92, 34),
                DialogResult = DialogResult.Cancel
            };
            btnLater.ApplyTheme(_palette);

            var btnUpgrade = new ModernButton
            {
                Text = "立即下载并升级",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(412, 420),
                Size = new Size(128, 34),
                DialogResult = DialogResult.OK
            };
            btnUpgrade.ApplyTheme(_palette);

            Controls.AddRange(new Control[]
            {
                pnlBrand, lblTitle, lblSub, cardNotes, lblSafe, footerDivider,
                btnReleasePage, btnLater, btnUpgrade
            });
            AcceptButton = btnUpgrade;
            CancelButton = btnLater;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            Load += delegate { UiDraw.ClampFormToWorkingArea(this, 420, 300); };
        }
    }

    internal sealed class WeaselDllReloadDialog : Form
    {
        private readonly string _weaselVersion;
        private readonly ThemePalette _palette;
        private readonly bool _enableAutoRefresh;

        private readonly Label _lblTitle;
        private readonly Label _lblSub;
        private readonly Label _lblSummary;
        private readonly ModernCard _cardList;
        private readonly ModernListBox _listHolders;
        private readonly ModernButton _btnRestartShell;
        private readonly ModernButton _btnLogoff;
        private readonly ModernButton _btnRefresh;
        private readonly ModernButton _btnClose;

        private System.Windows.Forms.Timer _refreshTimer;
        private int _scanningFlag = 0;
        private bool _restartingShell = false;
        private string _lastSnapshotKey = null;

        public WeaselDllReloadDialog(string weaselVersion, ThemePalette palette)
            : this(weaselVersion, palette, null, true)
        {
        }

        public WeaselDllReloadDialog(
            string weaselVersion,
            ThemePalette palette,
            WeaselDllReloadReport initialReport,
            bool enableAutoRefresh)
        {
            _weaselVersion = weaselVersion ?? "";
            _palette = palette ?? ThemePalette.Light;
            _enableAutoRefresh = enableAutoRefresh;

            SuspendLayout();
            Text = "输入法模块刷新引导";
            ClientSize = new Size(580, 504);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);
            HandleCreated += delegate { DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark); };

            _lblTitle = new Label
            {
                Text = "正在检测旧版输入法模块占用...",
                Font = new Font("Microsoft YaHei UI", 11.2f, FontStyle.Bold),
                ForeColor = _palette.Ink,
                Location = new Point(20, 16),
                Size = new Size(540, 24),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _lblSub = new Label
            {
                Text = "新打开的软件已可立即正常使用；只需刷新桌面外壳并重开下方旧软件即可消除 IPC 报错，无需重启电脑或注销。",
                Font = new Font("Microsoft YaHei UI", 8.7f),
                ForeColor = _palette.Muted,
                Location = new Point(20, 44),
                Size = new Size(540, 34),
                BackColor = Color.Transparent
            };

            _lblSummary = new Label
            {
                Text = "常用软件：0 个  ·  桌面外壳：0 个  ·  后台组件：0 个（每 2 秒自动检测）",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                ForeColor = _palette.Muted,
                Location = new Point(20, 82),
                Size = new Size(540, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _cardList = new ModernCard
            {
                HeaderTitle = "仍在占用旧版输入法模块的程序",
                HeaderRightText = "检测中",
                Location = new Point(20, 108),
                Size = new Size(540, 326)
            };

            _listHolders = new ModernListBox
            {
                Location = new Point(12, 46),
                Size = new Size(516, 268),
                ItemHeight = 36,
                PrimaryColumnWidth = 196,
                EmptyText = "常用软件与桌面外壳已全部切换至新版输入法模块。"
            };
            _listHolders.ApplyTheme(_palette);
            _cardList.Controls.Add(_listHolders);
            _cardList.ApplyTheme(_palette);

            var footerDivider = new Panel
            {
                Location = new Point(0, 446),
                Size = new Size(580, 1),
                BackColor = _palette.Hairline
            };

            _btnRestartShell = new ModernButton
            {
                Text = "刷新桌面外壳",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(20, 458),
                Size = new Size(122, 34),
                Enabled = false
            };
            _btnRestartShell.ApplyTheme(_palette);
            _btnRestartShell.Click += OnRestartShellClick;

            _btnLogoff = new ModernButton
            {
                Text = "注销重登",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(150, 458),
                Size = new Size(96, 34)
            };
            _btnLogoff.ApplyTheme(_palette);
            _btnLogoff.Click += OnLogoffClick;

            _btnRefresh = new ModernButton
            {
                Text = "立即刷新",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(358, 458),
                Size = new Size(96, 34)
            };
            _btnRefresh.ApplyTheme(_palette);
            _btnRefresh.Click += delegate { TriggerScanAsync(); };

            _btnClose = new ModernButton
            {
                Text = "稍后处理",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(464, 458),
                Size = new Size(96, 34),
                DialogResult = DialogResult.OK
            };
            _btnClose.ApplyTheme(_palette);

            Controls.AddRange(new Control[]
            {
                _lblTitle, _lblSub, _lblSummary, _cardList, footerDivider,
                _btnRestartShell, _btnLogoff, _btnRefresh, _btnClose
            });
            AcceptButton = _btnClose;
            CancelButton = _btnClose;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            Load += delegate { UiDraw.ClampFormToWorkingArea(this, 420, 300); };

            if (initialReport != null)
            {
                ApplyReport(initialReport);
            }

            if (_enableAutoRefresh)
            {
                _refreshTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                _refreshTimer.Tick += delegate { TriggerScanAsync(); };
                Shown += delegate
                {
                    if (initialReport == null) TriggerScanAsync();
                    if (_refreshTimer != null && !IsDisposed) _refreshTimer.Start();
                };
            }

            FormClosing += delegate { StopRefreshTimer(); };
            Disposed += delegate { StopRefreshTimer(); };
        }

        private void StopRefreshTimer()
        {
            if (_refreshTimer != null)
            {
                try { _refreshTimer.Stop(); _refreshTimer.Dispose(); } catch { }
                _refreshTimer = null;
            }
        }

        private void TriggerScanAsync()
        {
            if (_restartingShell || IsDisposed) return;
            if (Interlocked.CompareExchange(ref _scanningFlag, 1, 0) != 0) return;

            var t = new Thread(delegate()
            {
                try
                {
                    WeaselDllReloadReport report = SystemIntegration.QueryWeaselDllHolders(true);
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (!IsDisposed) ApplyReport(report);
                            });
                        }
                        catch { }
                    }
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _scanningFlag, 0);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnRestartShellClick(object sender, EventArgs e)
        {
            if (_restartingShell) return;
            _restartingShell = true;
            _btnRestartShell.Enabled = false;
            _btnRefresh.Enabled = false;
            _lblSummary.Text = "正在刷新 Windows 桌面外壳与任务栏（约 2 秒恢复，不会关闭您的软件）...";

            var t = new Thread(delegate()
            {
                try
                {
                    SystemIntegration.RestartWindowsShellSmoothly(null);
                }
                catch { }
                WeaselDllReloadReport report = null;
                try
                {
                    report = SystemIntegration.QueryWeaselDllHolders(true);
                }
                catch { }

                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed) return;
                            _restartingShell = false;
                            _btnRefresh.Enabled = true;
                            if (report != null) ApplyReport(report);
                        });
                    }
                    catch { }
                }
                else
                {
                    _restartingShell = false;
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnLogoffClick(object sender, EventArgs e)
        {
            DialogResult confirm = ModernMessageBox.Show(
                this,
                _palette,
                "立即注销将关闭当前所有已打开的应用程序。\r\n请确认重要文档已保存，确定现在注销 Windows 会话吗？",
                "确认立即注销",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2,
                true);
            if (confirm == DialogResult.Yes)
            {
                if (!SystemIntegration.LogoffCurrentSession())
                {
                    ModernMessageBox.Show(
                        this,
                        _palette,
                        "发起系统注销失败，请通过开始菜单手动注销或重启。",
                        "输入法模块刷新引导",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button1,
                        false);
                }
            }
        }

        private static string BuildSnapshotKey(WeaselDllReloadReport report)
        {
            if (report == null) return "EMPTY";
            var sb = new StringBuilder();
            AppendBucketKey(sb, "F", report.ForegroundApps);
            AppendBucketKey(sb, "S", report.ShellProcesses);
            AppendBucketKey(sb, "B", report.BackgroundApps);
            return sb.ToString();
        }

        private static void AppendBucketKey(StringBuilder sb, string tag, List<WeaselDllHolderItem> list)
        {
            sb.Append(tag).Append(':').Append(list.Count).Append('|');
            for (int i = 0; i < list.Count; i++)
            {
                sb.Append(list[i].DisplayName).Append('#').Append(list[i].InstanceCount).Append(';');
            }
        }

        private void ApplyReport(WeaselDllReloadReport report)
        {
            if (report == null) report = new WeaselDllReloadReport();
            string key = BuildSnapshotKey(report);
            if (string.Equals(key, _lastSnapshotKey, StringComparison.Ordinal))
            {
                return;
            }
            _lastSnapshotKey = key;

            int fgCount = report.ForegroundApps.Count;
            int shCount = report.ShellProcesses.Count;
            int bgCount = report.BackgroundApps.Count;
            bool needsAction = (fgCount > 0 || shCount > 0);
            string verSuffix = string.IsNullOrEmpty(_weaselVersion) ? "" : (" " + _weaselVersion);

            if (needsAction)
            {
                _lblTitle.Text = "小狼毫" + verSuffix + " 已安装，尚有旧软件待刷新";
                _lblSub.Text = "新打开的软件已可立即正常使用；只需刷新桌面外壳并重开下方旧软件即可消除 IPC 报错，无需重启电脑或注销。";
                _cardList.HeaderTitle = "仍在占用旧版输入法模块的程序";
                _cardList.HeaderRightText = (fgCount + shCount) + " 项待处理";
                _btnClose.Text = "稍后处理";
            }
            else
            {
                _lblTitle.Text = "常用软件已全部切换至新版输入法";
                _lblSub.Text = "当前无需重启电脑或注销重登，可安心继续使用。";
                _cardList.HeaderTitle = "已全部就绪";
                _cardList.HeaderRightText = "0 项待处理";
                _btnClose.Text = "完成";
            }

            _lblSummary.Text = string.Format("常用软件：{0} 个  ·  桌面外壳：{1} 个  ·  后台组件：{2} 个（每 2 秒自动检测）",
                fgCount, shCount, bgCount);
            _btnRestartShell.Enabled = !_restartingShell && (shCount > 0);

            var listItems = new List<ModernListItem>(fgCount + shCount + bgCount);
            for (int i = 0; i < fgCount; i++)
            {
                WeaselDllHolderItem it = report.ForegroundApps[i];
                listItems.Add(new ModernListItem
                {
                    PrimaryText = it.DisplayName + (it.InstanceCount > 1 ? (" (" + it.InstanceCount + ")") : ""),
                    SecondaryText = "[需重开] 常用软件 · 保存工作后关闭重开即可切换新版",
                    PrimaryMonospace = false,
                    Tag = it
                });
            }
            for (int i = 0; i < shCount; i++)
            {
                WeaselDllHolderItem it = report.ShellProcesses[i];
                listItems.Add(new ModernListItem
                {
                    PrimaryText = it.DisplayName + (it.InstanceCount > 1 ? (" (" + it.InstanceCount + ")") : ""),
                    SecondaryText = "[桌面外壳] Windows 桌面与任务栏 · 点「刷新桌面外壳」约 2 秒恢复",
                    PrimaryMonospace = false,
                    Tag = it
                });
            }
            for (int i = 0; i < bgCount; i++)
            {
                WeaselDllHolderItem it = report.BackgroundApps[i];
                listItems.Add(new ModernListItem
                {
                    PrimaryText = it.DisplayName + (it.InstanceCount > 1 ? (" (" + it.InstanceCount + ")") : ""),
                    SecondaryText = "[后台组件] 后台/托盘组件 · 日常打字一般不受影响",
                    PrimaryMonospace = false,
                    Tag = it
                });
            }

            int prevScroll = _listHolders.ScrollY;
            _listHolders.SetItems(listItems);
            _listHolders.ScrollY = prevScroll;
            _cardList.Invalidate();
        }
    }
}
