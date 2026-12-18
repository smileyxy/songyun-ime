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

            Text = "彻底卸载" + ProductIdentity.SuiteNameZh + "（零残留清理）";
            ClientSize = new Size(540, isSplitUser ? 482 : 460);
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

            int summaryH = isSplitUser ? 164 : 142;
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
                Location = new Point(16, 44),
                Size = new Size(468, summaryH - 54),
                ForeColor = pal.Ink,
                BackColor = Color.Transparent
            };
            cardSummary.Controls.Add(lblDetails);
            cardSummary.ApplyTheme(pal);

            int yOff = isSplitUser ? 22 : 0;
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
                PlaceholderText = "请选择或输入空的迁移目标路径，如 E:\\RimeData\\UserData"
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
                using (var fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "选择用于存放词库与模型（UserData）的目标文件夹（建议空文件夹）";
                    string cur = (_txtTargetDir.Text ?? "").Trim();
                    if (!string.IsNullOrEmpty(cur) && Directory.Exists(cur)) fbd.SelectedPath = cur;
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        string sel = fbd.SelectedPath.Trim();
                        string trimmed = sel.TrimEnd('\\');
                        string baseForCombine = (trimmed.Length == 2 && trimmed[1] == ':') ? (trimmed + "\\") : trimmed;
                        if (!trimmed.EndsWith("\\UserData", StringComparison.OrdinalIgnoreCase) &&
                            !trimmed.EndsWith("\\RimeUserData", StringComparison.OrdinalIgnoreCase))
                        {
                            if (Directory.Exists(trimmed) && Directory.GetFileSystemEntries(trimmed).Length == 0)
                            {
                                sel = trimmed;
                            }
                            else
                            {
                                sel = Path.Combine(baseForCombine, "UserData");
                            }
                        }
                        else
                        {
                            sel = trimmed;
                        }
                        _txtTargetDir.Text = sel;
                    }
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
                MessageBox.Show(err, "目标目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    MessageBox.Show("目标目录不能与当前词库目录相同或互相嵌套。", "目标目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            if (Directory.Exists(normTarget) && Directory.GetFileSystemEntries(normTarget).Length > 0)
            {
                MessageBox.Show("目标目录非空，请选择空文件夹或新建子目录以避免覆盖无关文件。", "目标目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        private readonly ListBox _listBox;
        private readonly ModernButton _btnConfirm;
        private readonly ModernButton _btnRefresh;
        private readonly Label _lblCount;
        private List<RunningAppInfo> _apps = new List<RunningAppInfo>();

        public string SelectedExeName { get; private set; }

        public RunningAppPickerDialog(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            SuspendLayout();
            Text = "选择当前正在运行的程序窗口";
            ClientSize = new Size(520, 412);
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
                Size = new Size(390, 22),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _btnRefresh = new ModernButton
            {
                Text = "刷新",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(442, 11),
                Size = new Size(60, 26)
            };
            _btnRefresh.ApplyTheme(_palette);
            _btnRefresh.Click += delegate { LoadApps(); };

            _listBox = new ListBox
            {
                Location = new Point(18, 44),
                Size = new Size(484, 304),
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 32,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = _palette.Surface,
                ForeColor = _palette.Ink,
                IntegralHeight = false
            };
            _listBox.DrawItem += OnDrawAppItem;
            _listBox.SelectedIndexChanged += delegate
            {
                _btnConfirm.Enabled = (_listBox.SelectedIndex >= 0 && _listBox.SelectedIndex < _apps.Count);
            };
            _listBox.DoubleClick += delegate { ConfirmSelection(); };

            _lblCount = new Label
            {
                Text = "",
                Tag = "muted",
                ForeColor = _palette.Muted,
                Location = new Point(18, 366),
                Size = new Size(240, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _btnConfirm = new ModernButton
            {
                Text = "添加到默认英文",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(268, 362),
                Size = new Size(134, 32),
                Enabled = false
            };
            _btnConfirm.ApplyTheme(_palette);
            _btnConfirm.Click += delegate { ConfirmSelection(); };

            var btnCancel = new ModernButton
            {
                Text = "取消",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(412, 362),
                Size = new Size(90, 32),
                DialogResult = DialogResult.Cancel
            };
            btnCancel.ApplyTheme(_palette);

            Controls.AddRange(new Control[]
            {
                lblHead, _btnRefresh, _listBox, _lblCount, _btnConfirm, btnCancel
            });
            AcceptButton = _btnConfirm;
            CancelButton = btnCancel;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            Load += delegate
            {
                float s = UiDraw.GetControlScale(this);
                _listBox.ItemHeight = (int)Math.Round(32f * s);
                LoadApps();
            };
        }

        private void LoadApps()
        {
            _apps = SystemIntegration.ListRunningWindowApps();
            _listBox.BeginUpdate();
            _listBox.Items.Clear();
            for (int i = 0; i < _apps.Count; i++)
            {
                _listBox.Items.Add(_apps[i]);
            }
            _listBox.EndUpdate();
            _lblCount.Text = _apps.Count > 0 ? string.Format("共检测到 {0} 个运行中的窗口程序", _apps.Count) : "未检测到可用的图形窗口程序";
            if (_apps.Count > 0) _listBox.SelectedIndex = 0;
            _btnConfirm.Enabled = (_apps.Count > 0);
        }

        private void ConfirmSelection()
        {
            int idx = _listBox.SelectedIndex;
            if (idx < 0 || idx >= _apps.Count) return;
            SelectedExeName = _apps[idx].ExeName;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void OnDrawAppItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _apps.Count) return;
            RunningAppInfo item = _apps[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bg = selected ? _palette.AccentSoft : _palette.Surface;
            using (var br = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(br, e.Bounds);
            }
            using (var pen = new Pen(_palette.Hairline, 1f))
            {
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
            float s = UiDraw.GetScale(e.Graphics, Font);
            int pad = (int)Math.Round(10f * s);
            int exeW = (int)Math.Round(156f * s);
            Rectangle exeRect = new Rectangle(e.Bounds.Left + pad, e.Bounds.Top, exeW, e.Bounds.Height);
            Rectangle titleRect = new Rectangle(exeRect.Right + pad, e.Bounds.Top, Math.Max(40, e.Bounds.Width - exeRect.Right - pad * 2), e.Bounds.Height);
            using (var mf = UiDraw.CreateMonoFont(Math.Max(8.8f, Font.Size * 0.94f), FontStyle.Bold))
            {
                TextRenderer.DrawText(e.Graphics, item.ExeName, mf, exeRect, selected ? _palette.AccentInk : _palette.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
            TextRenderer.DrawText(e.Graphics, item.WindowTitle, Font, titleRect, _palette.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    internal sealed class AboutLicenseDialog : Form
    {
        private readonly InstalledState _state;
        private readonly ThemePalette _palette;
        private readonly Label _lblUpdateStatus;
        private readonly ModernButton _btnCheckSuite;
        private bool _checkingSuite = false;

        public AboutLicenseDialog(InstalledState state, ThemePalette palette)
        {
            _state = state;
            _palette = palette ?? ThemePalette.Resolve(state != null ? state.UiThemeMode : "auto");

            SuspendLayout();
            Text = "关于与开源许可 · " + ProductIdentity.SuiteNameZh;
            ClientSize = new Size(560, 444);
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
                Size = new Size(520, 214)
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
                    "• 本项目为独立开源发行套件，与上游作者、Apple 或腾讯/微信无从属关联。",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                ForeColor = _palette.Ink,
                Location = new Point(16, 44),
                Size = new Size(488, 158),
                BackColor = Color.Transparent
            };
            cardUpstream.Controls.Add(lblNotice);
            cardUpstream.ApplyTheme(_palette);

            _lblUpdateStatus = new Label
            {
                Text = "套件状态：本地版本 v" + ProductIdentity.SuiteVersion + "（可点击右侧检查 GitHub Releases）",
                Font = new Font("Microsoft YaHei UI", 8.6f),
                ForeColor = _palette.Muted,
                Location = new Point(20, 328),
                Size = new Size(520, 42),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            var footerDivider = new Panel
            {
                Location = new Point(0, 384),
                Size = new Size(560, 1),
                BackColor = _palette.Hairline
            };

            var btnOpenLicense = new ModernButton
            {
                Text = "打开开源许可",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(20, 396),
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
                Location = new Point(150, 396),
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
                Location = new Point(284, 396),
                Size = new Size(122, 34)
            };
            _btnCheckSuite.ApplyTheme(_palette);
            _btnCheckSuite.Click += OnCheckSuiteClick;

            var btnClose = new ModernButton
            {
                Text = "关闭",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(450, 396),
                Size = new Size(90, 34),
                DialogResult = DialogResult.OK
            };
            btnClose.ApplyTheme(_palette);

            Controls.AddRange(new Control[]
            {
                pnlBrand, lblTitle, lblSub, lnkRepo,
                cardUpstream, _lblUpdateStatus, footerDivider,
                btnOpenLicense, btnOpenNotices, _btnCheckSuite, btnClose
            });
            AcceptButton = btnClose;
            CancelButton = btnClose;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
        }

        private void OnCheckSuiteClick(object sender, EventArgs e)
        {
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
                            if (info.Checked && !string.IsNullOrEmpty(info.LatestVersion))
                            {
                                int cmp = SystemIntegration.CompareVersions(info.LatestVersion, ProductIdentity.SuiteVersion);
                                if (cmp > 0)
                                {
                                    _lblUpdateStatus.ForeColor = _palette.AccentInk;
                                    _lblUpdateStatus.Text = string.Format("发现新版 {0}（当前 v{1}），可前往发布页下载更新：\r\n{2}",
                                        info.LatestVersion, ProductIdentity.SuiteVersion, info.ReleaseUrl);
                                }
                                else
                                {
                                    _lblUpdateStatus.ForeColor = _palette.StatusGreen;
                                    _lblUpdateStatus.Text = string.Format("当前已是最新发行版 v{0}（远端：{1}）。",
                                        ProductIdentity.SuiteVersion, info.LatestVersion);
                                }
                            }
                            else if (info.NotPublishedYet)
                            {
                                _lblUpdateStatus.ForeColor = _palette.Muted;
                                _lblUpdateStatus.Text = "当前为 v" + ProductIdentity.SuiteVersion + "，远端尚未发布新 Release tag。";
                            }
                            else
                            {
                                _lblUpdateStatus.ForeColor = _palette.Danger;
                                _lblUpdateStatus.Text = "检查失败：" + (string.IsNullOrEmpty(info.Error) ? "网络超时或 API 受限" : info.Error);
                            }
                        });
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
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
}
