using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    internal sealed class SuiteUpgradeDialog : Form
    {
        private readonly ThemePalette _palette;
        private readonly Label _lblTitle;
        private readonly Label _lblSub;
        private readonly ModernProgressBar _prog;
        private readonly ModernCard _cardLog;
        private readonly TextBox _box;
        private readonly Label _lblFooterHint;
        private readonly ModernButton _btnClose;
        private readonly bool _relaunchManager;
        private readonly Action<Action<int, string>, Action<string>> _worker;

        private System.Windows.Forms.Timer _autoCloseTimer;
        private int _curPct = 6;
        private bool _completed = false;
        private bool _succeeded = false;

        public bool Succeeded { get { return _succeeded; } }
        public string ErrorMessage { get; private set; }

        public SuiteUpgradeDialog(
            string themeMode,
            string fromVersion,
            string toVersion,
            bool relaunchManager,
            Action<Action<int, string>, Action<string>> worker)
        {
            _palette = ThemePalette.Resolve(themeMode);
            _relaunchManager = relaunchManager;
            _worker = worker;
            ErrorMessage = "";

            SuspendLayout();
            Text = "更新" + ProductIdentity.SuiteNameZh;
            ClientSize = new Size(520, 326);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AttachOwnIcon();

            string titleText = "正在升级" + ProductIdentity.SuiteNameZh;
            if (!string.IsNullOrWhiteSpace(fromVersion) && !string.IsNullOrWhiteSpace(toVersion))
            {
                titleText = string.Format("正在升级{0} (v{1} → v{2})", ProductIdentity.SuiteNameZh, fromVersion, toVersion);
            }
            else if (!string.IsNullOrWhiteSpace(toVersion))
            {
                titleText = string.Format("正在升级{0} (v{1})", ProductIdentity.SuiteNameZh, toVersion);
            }

            _lblTitle = new Label
            {
                Text = titleText,
                Font = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold),
                Location = new Point(18, 14),
                Size = new Size(484, 24),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _lblSub = new Label
            {
                Text = "极速原地升级 · 自动迁移配置并重新部署，保留个人词库与语法模型",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.8f),
                Location = new Point(18, 40),
                Size = new Size(484, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _prog = new ModernProgressBar
            {
                Location = new Point(18, 66),
                Size = new Size(484, 10),
                Minimum = 0,
                Maximum = 100,
                Value = _curPct
            };

            _cardLog = new ModernCard
            {
                HeaderTitle = "升级执行日志",
                HeaderRightText = _curPct + "%",
                Location = new Point(18, 86),
                Size = new Size(484, 172),
                Padding = new Padding(12)
            };

            _box = new TextBox
            {
                Location = new Point(12, 44),
                Size = new Size(460, 116),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical,
                Font = UiDraw.CreateMonoFont(9f, FontStyle.Regular),
                Tag = "log"
            };
            _cardLog.Controls.Add(_box);

            var divFooter = new Panel
            {
                Tag = "hairline",
                Location = new Point(0, 270),
                Size = new Size(520, 1)
            };

            _lblFooterHint = new Label
            {
                Text = "升级过程中将自动重新部署小狼毫服务，请稍候...",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Location = new Point(18, 288),
                Size = new Size(370, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _btnClose = new ModernButton
            {
                Text = "关闭",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(402, 281),
                Size = new Size(100, 34),
                Enabled = (_worker == null)
            };
            _btnClose.Click += delegate { Close(); };

            Controls.AddRange(new Control[]
            {
                _lblTitle, _lblSub, _prog, _cardLog, divFooter, _lblFooterHint, _btnClose
            });
            AcceptButton = _btnClose;
            CancelButton = _btnClose;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            Load += delegate { UiDraw.ClampFormToWorkingArea(this, 420, 260); };

            UiDraw.ApplyThemeTree(this, _palette);
            HandleCreated += delegate
            {
                DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark);
                DwmHelper.ApplyControlScrollTheme(_box, _palette.IsDark);
            };
            _box.HandleCreated += delegate
            {
                DwmHelper.ApplyControlScrollTheme(_box, _palette.IsDark);
            };

            FormClosing += delegate(object s, FormClosingEventArgs ev)
            {
                if (_worker != null && !_completed)
                {
                    ev.Cancel = true;
                }
            };

            Disposed += delegate
            {
                if (_autoCloseTimer != null)
                {
                    try { _autoCloseTimer.Stop(); _autoCloseTimer.Dispose(); } catch { }
                    _autoCloseTimer = null;
                }
            };

            if (_worker == null)
            {
                _box.Text = "• 正在等待退出旧版松韵配置中心...\r\n• 正在原子替换 RimeManager.exe 与 RimeCompanion.exe...\r\n• 正在执行配置迁移与小狼毫重新部署...\r\n";
                return;
            }

            Shown += delegate { StartUpgradeWorker(toVersion); };
        }

        private void StartUpgradeWorker(string toVersion)
        {
            var t = new Thread(delegate()
            {
                Action<int, string> reportProgress = delegate(int pct, string status)
                {
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (IsDisposed) return;
                                int clamped = Math.Max(0, Math.Min(100, pct));
                                if (clamped > _curPct)
                                {
                                    _curPct = clamped;
                                    _prog.Value = _curPct;
                                    _cardLog.HeaderRightText = _curPct + "%";
                                }
                                if (!string.IsNullOrEmpty(status))
                                {
                                    _lblFooterHint.Text = status;
                                }
                            });
                        }
                    }
                    catch { }
                };

                Action<string> appendLog = delegate(string msg)
                {
                    if (string.IsNullOrEmpty(msg)) return;
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (IsDisposed) return;
                                _box.AppendText("• " + msg + "\r\n");
                            });
                        }
                    }
                    catch { }
                };

                try
                {
                    _worker(reportProgress, appendLog);
                    _succeeded = true;
                    _completed = true;
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (IsDisposed) return;
                                _curPct = 100;
                                _prog.Value = 100;
                                _cardLog.HeaderTitle = "升级完成";
                                _cardLog.HeaderRightText = "100%";
                                _lblTitle.Text = string.IsNullOrWhiteSpace(toVersion)
                                    ? (ProductIdentity.SuiteNameZh + "升级已完成")
                                    : (ProductIdentity.SuiteNameZh + "已升级至 v" + toVersion);
                                _lblSub.Text = _relaunchManager
                                    ? "配置已迁移并重新部署生效，即将打开新版配置中心。"
                                    : "配置已迁移并重新部署生效。";
                                _lblFooterHint.Text = _relaunchManager
                                    ? "升级完成，正在打开新版配置中心..."
                                    : "升级完成，请点击「完成」关闭窗口。";
                                _btnClose.Text = "完成";
                                _btnClose.Enabled = true;
                                if (_relaunchManager)
                                {
                                    _autoCloseTimer = new System.Windows.Forms.Timer { Interval = 1200 };
                                    _autoCloseTimer.Tick += delegate
                                    {
                                        if (_autoCloseTimer != null) _autoCloseTimer.Stop();
                                        if (!IsDisposed) Close();
                                    };
                                    _autoCloseTimer.Start();
                                }
                            });
                        }
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    ErrorMessage = ex.Message;
                    _succeeded = false;
                    _completed = true;
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (IsDisposed) return;
                                _cardLog.HeaderTitle = "升级未完成";
                                _lblTitle.Text = ProductIdentity.SuiteNameZh + "升级失败";
                                _lblSub.Text = "已尝试保留原有程序与全部个人词库配置，详情请查看下方日志。";
                                _lblFooterHint.Text = "升级失败：" + ex.Message;
                                _box.AppendText("\r\n[错误] " + ex.Message + "\r\n");
                                _btnClose.Enabled = true;
                            });
                        }
                    }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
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
    }
}
