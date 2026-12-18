// Managed WinForms fallback for the quick assistant tray host and pet window.
// Used only when running via --companion (native RimeCompanion.exe is the default runtime).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    internal sealed class SymbolCanvas : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string[] _symbols = new string[0];
        private int _cols = 6;
        private int _rows = 3;
        private int _hoverIdx = -1;
        private int _pressedIdx = -1;

        public event Action<string> SymbolClicked;

        public string[] Symbols
        {
            get { return _symbols; }
            set
            {
                _symbols = value ?? new string[0];
                _hoverIdx = -1;
                _pressedIdx = -1;
                Invalidate();
            }
        }

        public int Columns
        {
            get { return _cols; }
            set { _cols = Math.Max(1, value); Invalidate(); }
        }

        public int Rows
        {
            get { return _rows; }
            set { _rows = Math.Max(1, value); Invalidate(); }
        }

        public SymbolCanvas()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        private int HitTest(Point pt)
        {
            if (_symbols == null || _symbols.Length == 0 || Width <= 0 || Height <= 0) return -1;
            int gap = 5;
            float cw = Math.Max(8f, (Width - gap * (_cols - 1)) / (float)_cols);
            float ch = Math.Max(8f, (Height - gap * (_rows - 1)) / (float)_rows);
            for (int r = 0; r < _rows; r++)
            {
                for (int c = 0; c < _cols; c++)
                {
                    int idx = r * _cols + c;
                    if (idx >= _symbols.Length) return -1;
                    RectangleF cell = new RectangleF(c * (cw + gap), r * (ch + gap), cw, ch);
                    if (cell.Contains(pt)) return idx;
                }
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTest(e.Location);
            if (idx != _hoverIdx)
            {
                _hoverIdx = idx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIdx = -1;
            _pressedIdx = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressedIdx = HitTest(e.Location);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                int upIdx = HitTest(e.Location);
                int downIdx = _pressedIdx;
                _pressedIdx = -1;
                Invalidate();
                if (upIdx >= 0 && upIdx == downIdx && upIdx < _symbols.Length && SymbolClicked != null)
                {
                    SymbolClicked(_symbols[upIdx]);
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : _palette.Surface;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = UiDraw.GetScale(g, Font);

            int gap = 5;
            float cw = Math.Max(8f, (Width - gap * (_cols - 1)) / (float)_cols);
            float ch = Math.Max(8f, (Height - gap * (_rows - 1)) / (float)_rows);

            using (var symFont = new Font("Microsoft YaHei UI", Math.Max(9.5f, Font.Size * 1.05f), FontStyle.Regular))
            {
                for (int r = 0; r < _rows; r++)
                {
                    for (int c = 0; c < _cols; c++)
                    {
                        int idx = r * _cols + c;
                        if (_symbols == null || idx >= _symbols.Length) return;

                        bool isHov = (idx == _hoverIdx);
                        bool isPrs = (idx == _pressedIdx);
                        RectangleF cell = new RectangleF(c * (cw + gap), r * (ch + gap), Math.Max(4f, cw - 1f), Math.Max(4f, ch - 1f));
                        if (isPrs) cell.Y += 1f;

                        Color fill = isPrs ? _palette.Accent : (isHov ? _palette.AccentSoft : _palette.SurfaceAlt);
                        Color border = (isHov || isPrs) ? _palette.Accent : _palette.Hairline;
                        Color fg = isPrs ? Color.White : (isHov ? _palette.AccentInk : _palette.Ink);

                        using (var path = UiDraw.CreateRoundedRect(cell, 6f * s))
                        using (var br = new SolidBrush(fill))
                        using (var pen = new Pen(border, 1f))
                        {
                            g.FillPath(br, path);
                            g.DrawPath(pen, path);
                        }

                        TextRenderer.DrawText(
                            g,
                            _symbols[idx],
                            symFont,
                            Rectangle.Round(cell),
                            fg,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    }
                }
            }
        }
    }

    public sealed class QuickPopoverForm : Form
    {
        private static readonly string[] CategoryNames = new string[] { "常用", "数学", "箭头", "序号", "括号", "货币" };
        private static readonly string[][] CategorySymbols = new string[][]
        {
            new string[] { "—", "…", "·", "、", "※", "✓", "✕", "★", "☆", "•", "°", "℃", "‰", "№", "§", "¶", "©", "®" },
            new string[] { "±", "×", "÷", "≈", "≠", "≤", "≥", "∞", "√", "∑", "∏", "∫", "∆", "π", "α", "β", "λ", "Ω" },
            new string[] { "→", "←", "↑", "↓", "↔", "↕", "⇒", "⇐", "⇔", "↗", "↘", "↙", "↖", "➜", "➤", "▶", "◀", "↩" },
            new string[] { "①", "②", "③", "④", "⑤", "⑥", "⑦", "⑧", "⑨", "⑩", "⑴", "⑵", "⑶", "㈠", "㈡", "㈢", "Ⅰ", "Ⅱ" },
            new string[] { "「", "」", "『", "』", "【", "】", "《", "》", "〈", "〉", "〔", "〕", "（", "）", "“", "”", "‘", "’" },
            new string[] { "¥", "￥", "$", "€", "£", "₩", "₽", "฿", "¢", "㎡", "㎥", "㎏", "㎞", "㎜", "㎎", "ℓ", "℉", "™" }
        };

        private InstalledState _state;
        private readonly string _statePath;
        private ThemePalette _palette = ThemePalette.Light;

        private readonly Panel _brandMark;
        private readonly Label _lblTitle;
        private readonly Label _lblShortcutHint;
        private readonly ModernButton _btnClose;

        private readonly ModernButton _btnTradToggle;
        private readonly ModernButton _btnPunctToggle;
        private readonly ModernButton _btnDeployNow;
        private readonly ModernButton _btnSyncNow;
        private readonly Panel _div1;

        private readonly Label _lblRecentCaption;
        private readonly SymbolCanvas _recentCanvas;
        private readonly ModernSegmented _segCategories;
        private readonly SymbolCanvas _gridCanvas;

        private readonly Label _lblFeedback;
        private readonly Panel _div2;
        private readonly ModernButton _btnTogglePet;
        private readonly ModernButton _btnOpenManager;

        private readonly System.Windows.Forms.Timer _watchTimer;
        private bool _prevLmbDown;
        private bool _prevRmbDown;
        private bool _prevEscDown;
        private bool _auditMode;

        public event Action OpenManagerRequested;
        public event Action TogglePetRequested;

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeCompanionInterop.WS_EX_TOOLWINDOW |
                              NativeCompanionInterop.WS_EX_TOPMOST |
                              NativeCompanionInterop.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public QuickPopoverForm(InstalledState state, string statePath)
        {
            _state = state ?? InstalledState.CreateDefault(null);
            _statePath = statePath ?? "";
            _palette = ThemePalette.Resolve(_state.UiThemeMode);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Font = new Font("Microsoft YaHei UI", 9.0f);
            ClientSize = new Size(324, 384);
            BackColor = _palette.Surface;
            ForeColor = _palette.Ink;

            _brandMark = new Panel { BackColor = Color.Transparent };
            _brandMark.Paint += delegate(object s, PaintEventArgs pe)
            {
                UiDraw.PaintAppMark(pe.Graphics, _brandMark.ClientRectangle, _palette, Font);
            };

            _lblTitle = new Label
            {
                Text = ProductIdentity.CompanionNameZh,
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Bold),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _lblShortcutHint = new Label
            {
                Text = GetPopoverHotkeyLabel(_state),
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = Color.Transparent
            };

            _btnClose = new ModernButton
            {
                Text = "×",
                Variant = ModernButtonVariant.Ghost
            };
            _btnClose.Click += delegate { Hide(); };

            _btnTradToggle = new ModernButton { Text = "简 / 繁切换", Variant = ModernButtonVariant.Secondary };
            _btnTradToggle.Click += delegate
            {
                string hk = (_state != null) ? _state.HotkeyTraditionalize : "Control+Shift+4";
                uint mods, vk;
                if (!HotkeyHelper.TryParseToWin32(hk, out mods, out vk))
                {
                    SetFeedback("当前未绑定简繁切换快捷键，请在配置中心设置");
                    return;
                }
                NativeCompanionInterop.SendKeyChord(mods, vk);
                SetFeedback("已发送简繁切换热键 (" + HotkeyHelper.FormatDisplay(hk) + ")");
            };

            _btnPunctToggle = new ModernButton { Text = "中 / 英标点", Variant = ModernButtonVariant.Secondary };
            _btnPunctToggle.Click += delegate
            {
                string hk = (_state != null) ? _state.HotkeyAsciiPunct : "Control+Shift+3";
                uint mods, vk;
                if (!HotkeyHelper.TryParseToWin32(hk, out mods, out vk))
                {
                    SetFeedback("当前未绑定标点切换快捷键，请在配置中心设置");
                    return;
                }
                NativeCompanionInterop.SendKeyChord(mods, vk);
                SetFeedback("已发送标点切换热键 (" + HotkeyHelper.FormatDisplay(hk) + ")");
            };

            _btnDeployNow = new ModernButton { Text = "重新部署", Variant = ModernButtonVariant.Secondary };
            _btnDeployNow.Click += delegate { RunQuickDeployAsync(); };

            _btnSyncNow = new ModernButton { Text = "立即同步", Variant = ModernButtonVariant.Secondary };
            _btnSyncNow.Click += delegate { RunQuickSyncAsync(); };

            _div1 = new Panel { Tag = "hairline", BackColor = _palette.Hairline };

            _lblRecentCaption = new Label
            {
                Text = "最近：",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _recentCanvas = new SymbolCanvas { Columns = 6, Rows = 1, Font = Font };
            _recentCanvas.SymbolClicked += InsertSymbol;

            _segCategories = new ModernSegmented
            {
                Items = CategoryNames,
                SelectedIndex = 0
            };
            _segCategories.SelectedIndexChanged += delegate { RefreshCategoryGrid(); };

            _gridCanvas = new SymbolCanvas { Columns = 6, Rows = 3, Font = Font };
            _gridCanvas.SymbolClicked += InsertSymbol;

            _lblFeedback = new Label
            {
                Text = "点击任意符号直接上屏，不抢当前窗口焦点",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _div2 = new Panel { Tag = "hairline", BackColor = _palette.Hairline };

            _btnTogglePet = new ModernButton
            {
                Text = "桌宠：显示/收起",
                Variant = ModernButtonVariant.Secondary
            };
            _btnTogglePet.Click += delegate
            {
                if (TogglePetRequested != null) TogglePetRequested();
            };

            _btnOpenManager = new ModernButton
            {
                Text = "打开" + ProductIdentity.ManagerTitleZh,
                Variant = ModernButtonVariant.Primary
            };
            _btnOpenManager.Click += delegate
            {
                Hide();
                if (OpenManagerRequested != null) OpenManagerRequested();
            };

            Controls.AddRange(new Control[]
            {
                _brandMark, _lblTitle, _lblShortcutHint, _btnClose,
                _btnTradToggle, _btnPunctToggle, _btnDeployNow, _btnSyncNow,
                _div1, _lblRecentCaption, _recentCanvas, _segCategories, _gridCanvas,
                _lblFeedback, _div2, _btnTogglePet, _btnOpenManager
            });

            _watchTimer = new System.Windows.Forms.Timer { Interval = 55 };
            _watchTimer.Tick += OnWatchTick;

            LayoutContent();
            RefreshRecentSymbols();
            RefreshCategoryGrid();
            UpdatePetToggleButtonText();
            ApplyTheme(_palette);
        }

        public static QuickPopoverForm CreateForAudit(InstalledState state, ThemePalette pal)
        {
            var frm = new QuickPopoverForm(state, null);
            frm._auditMode = true;
            frm._watchTimer.Stop();
            frm.ApplyTheme(pal);
            return frm;
        }

        public void SyncState(InstalledState state)
        {
            if (state == null) return;
            _state = state;
            if (_lblShortcutHint != null) _lblShortcutHint.Text = GetPopoverHotkeyLabel(_state);
            ApplyTheme(ThemePalette.Resolve(_state.UiThemeMode));
            RefreshRecentSymbols();
            UpdatePetToggleButtonText();
        }

        private static string GetPopoverHotkeyLabel(InstalledState st)
        {
            if (st == null) return "Ctrl+Alt+R";
            string d = HotkeyHelper.FormatDisplay(st.HotkeyCompanionPopover);
            return (d == "未设置") ? "" : d;
        }

        public void UpdatePetToggleButtonText()
        {
            if (_btnTogglePet == null || _state == null) return;
            string mode = InstalledState.SanitizeCompanionMode(_state.CompanionMode);
            _btnTogglePet.Text = (mode == "pet") ? "收起桌宠到托盘" : "唤出桌面小狼";
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            UiDraw.ApplyThemeTree(this, _palette);
            BackColor = _palette.Surface;
            if (_brandMark != null) _brandMark.Invalidate();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeCompanionInterop.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(NativeCompanionInterop.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var pen = new Pen(_palette.Hairline, 1f))
            {
                g.DrawRectangle(pen, r);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutContent();
        }

        private void LayoutContent()
        {
            if (_btnOpenManager == null) return;
            float s = UiDraw.GetControlScale(this);
            int pad = (int)Math.Round(12f * s);
            int innerW = Math.Max(220, ClientSize.Width - pad * 2);

            int markSz = (int)Math.Round(20f * s);
            int closeW = (int)Math.Round(32f * s);
            int hintW = (int)Math.Round(68f * s);
            int hdrY = (int)Math.Round(10f * s);
            int hdrH = (int)Math.Round(24f * s);

            _brandMark.Bounds = new Rectangle(pad, hdrY + (hdrH - markSz) / 2, markSz, markSz);
            _btnClose.Bounds = new Rectangle(ClientSize.Width - pad - closeW, hdrY, closeW, hdrH);
            _lblShortcutHint.Bounds = new Rectangle(_btnClose.Left - hintW - (int)Math.Round(4f * s), hdrY, hintW, hdrH);
            int titleX = _brandMark.Right + (int)Math.Round(8f * s);
            _lblTitle.Bounds = new Rectangle(titleX, hdrY, Math.Max(60, _lblShortcutHint.Left - titleX - 4), hdrH);

            int y = hdrY + hdrH + (int)Math.Round(10f * s);
            int btnGap = (int)Math.Round(8f * s);
            int colW = (innerW - btnGap) / 2;
            int rightColW = innerW - colW - btnGap;
            int btnH = (int)Math.Round(28f * s);
            _btnTradToggle.Bounds = new Rectangle(pad, y, colW, btnH);
            _btnPunctToggle.Bounds = new Rectangle(pad + colW + btnGap, y, rightColW, btnH);
            y += btnH + (int)Math.Round(6f * s);
            _btnDeployNow.Bounds = new Rectangle(pad, y, colW, btnH);
            _btnSyncNow.Bounds = new Rectangle(pad + colW + btnGap, y, rightColW, btnH);

            y += btnH + (int)Math.Round(8f * s);
            _div1.Bounds = new Rectangle(pad, y, innerW, 1);
            y += (int)Math.Round(7f * s);

            int recLblW = (int)Math.Round(44f * s);
            int recH = (int)Math.Round(28f * s);
            _lblRecentCaption.Bounds = new Rectangle(pad, y, recLblW, recH);
            _recentCanvas.Bounds = new Rectangle(pad + recLblW + (int)Math.Round(4f * s), y, innerW - recLblW - (int)Math.Round(4f * s), recH);

            y += recH + (int)Math.Round(7f * s);
            int segH = (int)Math.Round(28f * s);
            _segCategories.Bounds = new Rectangle(pad, y, innerW, segH);

            y += segH + (int)Math.Round(7f * s);
            int gridH = (int)Math.Round(108f * s);
            _gridCanvas.Bounds = new Rectangle(pad, y, innerW, gridH);

            y += gridH + (int)Math.Round(6f * s);
            int fbH = (int)Math.Round(18f * s);
            _lblFeedback.Bounds = new Rectangle(pad, y, innerW, fbH);

            y += fbH + (int)Math.Round(6f * s);
            _div2.Bounds = new Rectangle(pad, y, innerW, 1);

            y += (int)Math.Round(8f * s);
            int ftrH = (int)Math.Round(30f * s);
            int petBtnW = (int)Math.Round(114f * s);
            int mgrBtnW = innerW - petBtnW - btnGap;
            _btnTogglePet.Bounds = new Rectangle(pad, y, petBtnW, ftrH);
            _btnOpenManager.Bounds = new Rectangle(pad + petBtnW + btnGap, y, mgrBtnW, ftrH);
        }

        private void SetFeedback(string msg)
        {
            if (_lblFeedback != null) _lblFeedback.Text = msg ?? "";
        }

        private void RefreshRecentSymbols()
        {
            if (_state == null || _recentCanvas == null) return;
            _state.RecentSymbols = InstalledState.NormalizeRecentSymbols(_state.RecentSymbols);
            var list = new List<string>();
            for (int i = 0; i < _state.RecentSymbols.Count && i < 6; i++)
            {
                list.Add(_state.RecentSymbols[i]);
            }
            _recentCanvas.Symbols = list.ToArray();
        }

        private void RefreshCategoryGrid()
        {
            int idx = (_segCategories != null) ? _segCategories.SelectedIndex : 0;
            if (idx < 0 || idx >= CategorySymbols.Length) idx = 0;
            _gridCanvas.Symbols = CategorySymbols[idx];
        }

        private void InsertSymbol(string sym)
        {
            if (string.IsNullOrEmpty(sym)) return;
            NativeCompanionInterop.SendUnicodeText(sym);
            SetFeedback("已插入「" + sym + "」");

            if (_state != null)
            {
                var updated = new List<string>();
                updated.Add(sym);
                if (_state.RecentSymbols != null)
                {
                    for (int i = 0; i < _state.RecentSymbols.Count && updated.Count < 6; i++)
                    {
                        string s = _state.RecentSymbols[i];
                        if (!string.Equals(s, sym, StringComparison.Ordinal)) updated.Add(s);
                    }
                }
                _state.RecentSymbols = InstalledState.NormalizeRecentSymbols(updated);
                RefreshRecentSymbols();
                if (!string.IsNullOrEmpty(_statePath))
                {
                    try { JsonHelper.SaveState(_statePath, _state); } catch { }
                }
            }
        }

        private void RunQuickDeployAsync()
        {
            if (_state == null) return;
            _btnDeployNow.Enabled = false;
            SetFeedback("正在后台触发小狼毫部署...");
            var t = new Thread(delegate()
            {
                bool ok = SystemIntegration.DeployWeasel(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, null);
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _btnDeployNow.Enabled = true;
                            SetFeedback(ok ? "小狼毫重新部署已完成" : "部署返回非零或未找到程序");
                        });
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void RunQuickSyncAsync()
        {
            if (_state == null) return;
            if (!_state.IsSyncConfigured())
            {
                SetFeedback("尚未配置云盘或 WebDAV 同步，即将打开设置...");
                Hide();
                if (OpenManagerRequested != null) OpenManagerRequested();
                return;
            }
            _btnSyncNow.Enabled = false;
            SetFeedback("正在执行多端词库同步...");
            var t = new Thread(delegate()
            {
                string summary, compactSummary = "";
                bool ok = false;
                string mode = InstalledState.SanitizeSyncMode(_state.SyncMode, _state.SyncDir);
                if (mode == "webdav")
                {
                    ok = WebDavSyncClient.ExecuteFullWebDavSync(_state, null, out summary, out compactSummary);
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(_state.SyncDir))
                    {
                        CloudSyncDetector.PinCloudFolderLocally(_state.SyncDir, null);
                    }
                    ok = SystemIntegration.SyncWeasel(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, null);
                    if (ok)
                    {
                        compactSummary = CloudSyncDetector.BuildFolderSyncSummary(_state.SyncDir, _state.InstallationId);
                        summary = "多端目录同步已完成（" + compactSummary + "）";
                    }
                    else
                    {
                        summary = "同步返回非零";
                    }
                }
                if (ok)
                {
                    _state.LastSyncUtc = DateTime.UtcNow.ToString("o");
                    _state.LastSyncSummary = compactSummary ?? "";
                    if (!string.IsNullOrEmpty(_statePath))
                    {
                        try { JsonHelper.SaveState(_statePath, _state); } catch { }
                    }
                }
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _btnSyncNow.Enabled = true;
                            SetFeedback(summary);
                        });
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public void ShowAnchored(Point anchorCenter, Rectangle avoidRect)
        {
            UpdatePetToggleButtonText();
            RefreshRecentSymbols();
            Rectangle work = Screen.FromPoint(anchorCenter).WorkingArea;

            int x = anchorCenter.X - Width / 2;
            int y = (avoidRect.IsEmpty ? anchorCenter.Y : avoidRect.Top) - Height - 10;
            if (y < work.Top + 8 && !avoidRect.IsEmpty)
            {
                y = avoidRect.Bottom + 10;
            }
            if (x + Width > work.Right - 8) x = work.Right - Width - 8;
            if (x < work.Left + 8) x = work.Left + 8;
            if (y + Height > work.Bottom - 8) y = work.Bottom - Height - 8;
            if (y < work.Top + 8) y = work.Top + 8;

            Location = new Point(x, y);
            _prevLmbDown = NativeCompanionInterop.IsKeyDown(0x01);
            _prevRmbDown = NativeCompanionInterop.IsKeyDown(0x02);
            _prevEscDown = NativeCompanionInterop.IsKeyDown(0x1B);
            Show();
            if (!_auditMode) _watchTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && _watchTimer != null)
            {
                _watchTimer.Stop();
            }
        }

        private void OnWatchTick(object sender, EventArgs e)
        {
            if (!Visible || _auditMode || IsDisposed)
            {
                _watchTimer.Stop();
                return;
            }
            bool escDown = NativeCompanionInterop.IsKeyDown(0x1B);
            if (escDown && !_prevEscDown)
            {
                _prevEscDown = true;
                Hide();
                return;
            }
            _prevEscDown = escDown;

            bool lDown = NativeCompanionInterop.IsKeyDown(0x01);
            bool rDown = NativeCompanionInterop.IsKeyDown(0x02);
            bool pressedOutside = ((lDown && !_prevLmbDown) || (rDown && !_prevRmbDown)) && !Bounds.Contains(Cursor.Position);
            _prevLmbDown = lDown;
            _prevRmbDown = rDown;

            if (pressedOutside)
            {
                Hide();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _watchTimer != null)
            {
                _watchTimer.Stop();
                _watchTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class WolfPetForm : Form
    {
        private InstalledState _state;
        private readonly string _statePath;
        private ThemePalette _palette = ThemePalette.Light;
        private readonly PetMotionEngine _engine = new PetMotionEngine();
        private readonly System.Windows.Forms.Timer _animTimer;
        private Bitmap _surfaceBmp;

        private bool _dragging = false;
        private bool _movedDuringDrag = false;
        private Point _dragStartScreen;
        private Point _dragStartFormLoc;
        private int _lastDragX;
        private bool _mouseHover = false;
        private bool _hiddenByFullscreen = false;
        private int _idlePaintSkip = 0;

        private ContextMenuStrip _menu;
        private ModernMenuRenderer _menuRenderer;
        private ToolStripMenuItem _miPop;
        private ToolStripMenuItem _miSkin3A;
        private ToolStripMenuItem _miSkin3B;
        private ToolStripMenuItem _miEdgeDock;

        public event Action PopoverRequested;
        public event Action OpenManagerRequested;
        public event Action HideToTrayRequested;
        public event Action ExitAppRequested;

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeCompanionInterop.WS_EX_LAYERED |
                              NativeCompanionInterop.WS_EX_TOOLWINDOW |
                              NativeCompanionInterop.WS_EX_NOACTIVATE |
                              NativeCompanionInterop.WS_EX_TOPMOST;
                return cp;
            }
        }

        public WolfPetForm(InstalledState state, string statePath)
        {
            _state = state ?? InstalledState.CreateDefault(null);
            _statePath = statePath ?? "";
            _palette = ThemePalette.Resolve(_state.UiThemeMode);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(108, 114);
            Cursor = Cursors.Hand;

            BuildContextMenu();

            _animTimer = new System.Windows.Forms.Timer { Interval = 110 };
            _animTimer.Tick += OnAnimTick;

            MouseEnter += delegate { _mouseHover = true; _animTimer.Interval = 30; };
            MouseLeave += delegate { _mouseHover = false; };
            MouseDown += OnPetMouseDown;
            MouseMove += OnPetMouseMove;
            MouseUp += OnPetMouseUp;
            DoubleClick += delegate
            {
                if (OpenManagerRequested != null) OpenManagerRequested();
            };

            RestoreSavedPosition();
        }

        private void BuildContextMenu()
        {
            _menuRenderer = new ModernMenuRenderer(_palette);
            _menu = new ContextMenuStrip { Renderer = _menuRenderer, ShowImageMargin = true };

            _miPop = new ToolStripMenuItem(FormatPopoverMenuText("快捷符号与开关面板", _state));
            _miPop.Click += delegate { if (PopoverRequested != null) PopoverRequested(); };

            var miOpen = new ToolStripMenuItem("打开" + ProductIdentity.ManagerTitleZh);
            miOpen.Font = new Font(miOpen.Font, FontStyle.Bold);
            miOpen.Click += delegate { if (OpenManagerRequested != null) OpenManagerRequested(); };

            _miSkin3A = new ToolStripMenuItem("白霜 · 温润白毛小狼");
            _miSkin3A.Click += delegate { SwitchSkin("3a"); };

            _miSkin3B = new ToolStripMenuItem("拾光 · 手绘兜帽小狼");
            _miSkin3B.Click += delegate { SwitchSkin("3b"); };

            _miEdgeDock = new ToolStripMenuItem("贴近屏幕边缘自动半隐藏");
            _miEdgeDock.Click += delegate
            {
                _state.PetEdgeDock = !_state.PetEdgeDock;
                SaveStateQuiet();
                SyncMenuChecks();
                ClampAndApplyPosition();
            };

            var miHide = new ToolStripMenuItem("收起到系统托盘");
            miHide.Click += delegate { if (HideToTrayRequested != null) HideToTrayRequested(); };

            var miExit = new ToolStripMenuItem("退出快捷助手");
            miExit.Click += delegate { if (ExitAppRequested != null) ExitAppRequested(); };

            _menu.Items.AddRange(new ToolStripItem[]
            {
                _miPop,
                miOpen,
                new ToolStripSeparator(),
                _miSkin3A,
                _miSkin3B,
                _miEdgeDock,
                new ToolStripSeparator(),
                miHide,
                miExit
            });
            SyncMenuChecks();
        }

        private void SyncMenuChecks()
        {
            if (_state == null) return;
            if (_miPop != null) _miPop.Text = FormatPopoverMenuText("快捷符号与开关面板", _state);
            string skin = InstalledState.SanitizePetSkin(_state.PetSkin);
            if (_miSkin3A != null) _miSkin3A.Checked = (skin == "3a");
            if (_miSkin3B != null) _miSkin3B.Checked = (skin == "3b");
            if (_miEdgeDock != null) _miEdgeDock.Checked = _state.PetEdgeDock;
        }

        private static string FormatPopoverMenuText(string baseLabel, InstalledState st)
        {
            string hk = st != null ? HotkeyHelper.FormatDisplay(st.HotkeyCompanionPopover) : "Ctrl+Alt+R";
            return (hk == "未设置") ? baseLabel : (baseLabel + " (" + hk + ")");
        }

        private void SwitchSkin(string skin)
        {
            if (_state == null) return;
            _state.PetSkin = InstalledState.SanitizePetSkin(skin);
            SaveStateQuiet();
            SyncMenuChecks();
            _engine.TriggerAction(PetExpression.Wave, _palette, true);
            RenderLayeredFrame();
        }

        public void SyncState(InstalledState state)
        {
            if (state == null) return;
            _state = state;
            _palette = ThemePalette.Resolve(_state.UiThemeMode);
            if (_menuRenderer != null) _menuRenderer.SetPalette(_palette);
            SyncMenuChecks();
            RestoreSavedPosition();
            RenderLayeredFrame();
        }

        private void RestoreSavedPosition()
        {
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            bool hasSaved = (_state != null && !(_state.PetPosX == -1 && _state.PetPosY == -1));
            int x = hasSaved ? _state.PetPosX : (work.Right - Width - 22);
            int y = hasSaved ? _state.PetPosY : (work.Bottom - Height - 18);
            Location = ClampPointToWorkingArea(new Point(x, y));
        }

        private Point ClampPointToWorkingArea(Point raw)
        {
            Rectangle work = Screen.FromPoint(raw).WorkingArea;
            int x = raw.X;
            int y = raw.Y;
            if (x < work.Left) x = work.Left;
            if (y < work.Top) y = work.Top;
            if (x > work.Right - Width) x = work.Right - Width;
            if (y > work.Bottom - Height) y = work.Bottom - Height;
            return new Point(x, y);
        }

        private void ClampAndApplyPosition()
        {
            Point clamped = ClampPointToWorkingArea(Location);
            Location = clamped;
            if (_state != null)
            {
                _state.PetPosX = clamped.X;
                _state.PetPosY = clamped.Y;
                SaveStateQuiet();
            }
        }

        private void SaveStateQuiet()
        {
            if (_state != null && !string.IsNullOrEmpty(_statePath))
            {
                try { JsonHelper.SaveState(_statePath, _state); } catch { }
            }
        }

        public void StartPetVisible()
        {
            if (!IsHandleCreated) CreateHandle();
            RestoreSavedPosition();
            Show();
            RenderLayeredFrame();
            _animTimer.Interval = 32;
            _animTimer.Start();
        }

        public void StopPetHidden()
        {
            _animTimer.Stop();
            if (Visible) Hide();
        }

        private void OnPetMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _movedDuringDrag = false;
                _dragStartScreen = Cursor.Position;
                _dragStartFormLoc = Location;
                _lastDragX = _dragStartScreen.X;
                _animTimer.Interval = 28;
            }
            else if (e.Button == MouseButtons.Right)
            {
                SyncMenuChecks();
                if (_menu != null) _menu.Show(Cursor.Position);
            }
        }

        private void OnPetMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point cur = Cursor.Position;
            int dxTotal = cur.X - _dragStartScreen.X;
            int dyTotal = cur.Y - _dragStartScreen.Y;
            if (Math.Abs(dxTotal) >= 5 || Math.Abs(dyTotal) >= 5) _movedDuringDrag = true;

            int stepDx = cur.X - _lastDragX;
            _lastDragX = cur.X;
            _engine.SetDragTilt(stepDx);

            Point nextLoc = ClampPointToWorkingArea(new Point(_dragStartFormLoc.X + dxTotal, _dragStartFormLoc.Y + dyTotal));
            Location = nextLoc;
            RenderLayeredFrame();
        }

        private void OnPetMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !_dragging) return;
            _dragging = false;
            if (_movedDuringDrag)
            {
                ClampAndApplyPosition();
                _engine.TriggerAction(PetExpression.Curious, _palette, false);
                RenderLayeredFrame();
            }
            else
            {
                PetExpression[] clicks = new PetExpression[]
                {
                    PetExpression.Happy, PetExpression.Wave, PetExpression.Wink,
                    PetExpression.Excited, PetExpression.Shy
                };
                int idx = ((int)_engine.CurrentExpression + 1) % clicks.Length;
                _engine.TriggerAction(clicks[idx], _palette, true);
                RenderLayeredFrame();
                if (PopoverRequested != null) PopoverRequested();
            }
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                _animTimer.Stop();
                return;
            }

            if (!_dragging && NativeCompanionInterop.IsFullscreenAppActive())
            {
                if (!_hiddenByFullscreen && Visible)
                {
                    _hiddenByFullscreen = true;
                    Hide();
                }
                _animTimer.Interval = 1500;
                return;
            }

            if (_hiddenByFullscreen)
            {
                _hiddenByFullscreen = false;
                Show();
                RenderLayeredFrame();
            }

            if (!Visible)
            {
                _animTimer.Stop();
                return;
            }

            float dt = _animTimer.Interval / 1000f;
            _engine.Step(dt, !_dragging, _palette);

            bool shouldHalfHide = (_state != null && _state.PetEdgeDock && !_dragging && !_mouseHover);
            if (shouldHalfHide)
            {
                _engine.UpdateEdgePeek(true, dt);
            }
            else
            {
                _engine.UpdateEdgePeek(false, dt);
            }

            if (_engine.IsBurstActive || _dragging || _mouseHover)
            {
                _animTimer.Interval = 32;
                _idlePaintSkip = 0;
                RenderLayeredFrame();
            }
            else
            {
                _animTimer.Interval = 115;
                _idlePaintSkip++;
                if ((_idlePaintSkip % 2) == 0) RenderLayeredFrame();
            }
        }

        private void RenderLayeredFrame()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (_surfaceBmp == null || _surfaceBmp.Width != Width || _surfaceBmp.Height != Height)
            {
                if (_surfaceBmp != null) _surfaceBmp.Dispose();
                _surfaceBmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            }

            using (Graphics g = Graphics.FromImage(_surfaceBmp))
            {
                g.Clear(Color.Transparent);
                string skin = (_state != null) ? InstalledState.SanitizePetSkin(_state.PetSkin) : "3a";
                _engine.Render(g, new RectangleF(0f, 0f, Width, Height), skin, _palette, true);
            }

            Point drawLoc = Location;
            if (_state != null && _state.PetEdgeDock && !_dragging && _engine.PeekProgress > 0.02f)
            {
                Rectangle work = Screen.FromPoint(Location).WorkingArea;
                int slide = (int)Math.Round(Width * 0.34f * _engine.PeekProgress);
                if (Location.X <= work.Left + 24) drawLoc.X -= slide;
                else if (Location.X >= work.Right - Width - 24) drawLoc.X += slide;
            }

            NativeCompanionInterop.ApplyLayeredBitmap(Handle, _surfaceBmp, drawLoc, 255);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_animTimer != null)
                {
                    _animTimer.Stop();
                    _animTimer.Dispose();
                }
                if (_surfaceBmp != null)
                {
                    _surfaceBmp.Dispose();
                    _surfaceBmp = null;
                }
                if (_menu != null)
                {
                    _menu.Dispose();
                    _menu = null;
                }
            }
            base.Dispose(disposing);
        }
    }

    public sealed class CompanionHost : ApplicationContext
    {
        private sealed class HotkeyWindow : NativeWindow, IDisposable
        {
            private const int HotkeyId = 0x5249;
            private bool _registered = false;
            public event Action HotkeyPressed;

            public HotkeyWindow(string canonicalCombo)
            {
                CreateHandle(new CreateParams());
                UpdateHotkey(canonicalCombo);
            }

            public void UpdateHotkey(string canonicalCombo)
            {
                if (Handle == IntPtr.Zero) return;
                if (_registered)
                {
                    NativeCompanionInterop.UnregisterHotKey(Handle, HotkeyId);
                    _registered = false;
                }
                uint mods, vk;
                if (HotkeyHelper.TryParseToWin32(canonicalCombo, out mods, out vk))
                {
                    _registered = NativeCompanionInterop.RegisterHotKey(
                        Handle,
                        HotkeyId,
                        mods | NativeCompanionInterop.MOD_NOREPEAT,
                        vk);
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == NativeCompanionInterop.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
                {
                    if (HotkeyPressed != null) HotkeyPressed();
                    return;
                }
                base.WndProc(ref m);
            }

            public void Dispose()
            {
                if (Handle != IntPtr.Zero)
                {
                    if (_registered)
                    {
                        NativeCompanionInterop.UnregisterHotKey(Handle, HotkeyId);
                        _registered = false;
                    }
                    DestroyHandle();
                }
            }
        }

        private InstalledState _state;
        private readonly string _statePath;
        private readonly SynchronizationContext _uiCtx;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ModernMenuRenderer _menuRenderer;
        private readonly HotkeyWindow _hotkeyWnd;
        private readonly QuickPopoverForm _popover;
        private readonly WolfPetForm _petForm;

        private readonly ToolStripMenuItem _miPop;
        private readonly ToolStripMenuItem _miModeTray;
        private readonly ToolStripMenuItem _miModePet3A;
        private readonly ToolStripMenuItem _miModePet3B;
        private readonly ToolStripMenuItem _miEdgeDock;
        private readonly ToolStripMenuItem _miAutoStart;

        private readonly EventWaitHandle _reloadEv;
        private readonly EventWaitHandle _exitEv;
        private readonly EventWaitHandle _popoverEv;
        private readonly Icon _trayIconHandle;
        private volatile bool _stopping = false;

        public static int Run(InstalledState initialState, string statePath)
        {
            bool createdNew = false;
            Mutex mutex = null;
            try
            {
                mutex = new Mutex(true, SystemIntegration.CompanionMutexName, out createdNew);
            }
            catch (UnauthorizedAccessException)
            {
                SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                return 0;
            }
            using (mutex)
            {
                if (!createdNew)
                {
                    SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                    return 0;
                }

                string mode = (initialState != null) ? InstalledState.SanitizeCompanionMode(initialState.CompanionMode) : "tray";
                if (mode == "off")
                {
                    return 0;
                }

                using (var host = new CompanionHost(initialState, statePath))
                {
                    Application.Run(host);
                    return 0;
                }
            }
        }

        private CompanionHost(InstalledState initialState, string statePath)
        {
            _state = initialState ?? InstalledState.CreateDefault(null);
            _statePath = statePath ?? "";
            _uiCtx = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            ThemePalette pal = ThemePalette.Resolve(_state.UiThemeMode);
            _menuRenderer = new ModernMenuRenderer(pal);
            _trayMenu = new ContextMenuStrip { Renderer = _menuRenderer, ShowImageMargin = true };

            var miOpen = new ToolStripMenuItem("打开" + ProductIdentity.ManagerTitleZh);
            miOpen.Font = new Font(miOpen.Font, FontStyle.Bold);
            miOpen.Click += delegate { OpenOrFocusManager(); };

            _miPop = new ToolStripMenuItem("快捷符号与简繁切换面板");
            _miPop.Click += delegate { TogglePopoverNearTray(); };

            _miModeTray = new ToolStripMenuItem("托盘与热键（零桌面悬浮）");
            _miModeTray.Click += delegate { ApplyModeAndSkin("tray", _state.PetSkin); };

            _miModePet3A = new ToolStripMenuItem("桌面小狼 · 白霜");
            _miModePet3A.Click += delegate { ApplyModeAndSkin("pet", "3a"); };

            _miModePet3B = new ToolStripMenuItem("桌面小狼 · 拾光");
            _miModePet3B.Click += delegate { ApplyModeAndSkin("pet", "3b"); };

            _miEdgeDock = new ToolStripMenuItem("桌宠贴边半隐藏");
            _miEdgeDock.Click += delegate
            {
                _state.PetEdgeDock = !_state.PetEdgeDock;
                SaveState();
                SyncUiWithState();
            };

            _miAutoStart = new ToolStripMenuItem("开机自动启动快捷助手");
            _miAutoStart.Click += delegate
            {
                _state.CompanionAutoStart = !_state.CompanionAutoStart;
                SaveState();
                SystemIntegration.SetCompanionAutoStart(Assembly.GetExecutingAssembly().Location, _state.CompanionAutoStart, null);
                SyncUiWithState();
            };

            var miDeploy = new ToolStripMenuItem("立即重新部署小狼毫");
            miDeploy.Click += delegate
            {
                var t = new Thread(delegate()
                {
                    SystemIntegration.DeployWeasel(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, null);
                });
                t.IsBackground = true;
                t.Start();
            };

            var miExit = new ToolStripMenuItem("退出快捷助手");
            miExit.Click += delegate { ShutdownHost(); };

            _trayMenu.Items.AddRange(new ToolStripItem[]
            {
                miOpen,
                _miPop,
                new ToolStripSeparator(),
                _miModeTray,
                _miModePet3A,
                _miModePet3B,
                _miEdgeDock,
                new ToolStripSeparator(),
                _miAutoStart,
                miDeploy,
                new ToolStripSeparator(),
                miExit
            });

            _trayIconHandle = SystemIntegration.LoadOwnSmallAppIcon();
            _tray = new NotifyIcon
            {
                Icon = _trayIconHandle ?? SystemIcons.Application,
                Text = ProductIdentity.CompanionNameZh,
                ContextMenuStrip = _trayMenu,
                Visible = true
            };
            _tray.MouseClick += delegate(object s, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Left)
                {
                    TogglePopoverNearTray();
                }
            };
            _tray.DoubleClick += delegate { OpenOrFocusManager(); };

            _popover = new QuickPopoverForm(_state, _statePath);
            _popover.OpenManagerRequested += OpenOrFocusManager;
            _popover.TogglePetRequested += TogglePetModeFromPopover;

            _petForm = new WolfPetForm(_state, _statePath);
            _petForm.PopoverRequested += TogglePopoverNearPetOrTray;
            _petForm.OpenManagerRequested += OpenOrFocusManager;
            _petForm.HideToTrayRequested += delegate { ApplyModeAndSkin("tray", _state.PetSkin); };
            _petForm.ExitAppRequested += ShutdownHost;

            _hotkeyWnd = new HotkeyWindow(_state.HotkeyCompanionPopover);
            _hotkeyWnd.HotkeyPressed += TogglePopoverAtSmartAnchor;

            _reloadEv = new EventWaitHandle(false, EventResetMode.AutoReset, SystemIntegration.CompanionReloadEventName);
            _exitEv = new EventWaitHandle(false, EventResetMode.AutoReset, SystemIntegration.CompanionExitEventName);
            _popoverEv = new EventWaitHandle(false, EventResetMode.AutoReset, SystemIntegration.CompanionTogglePopoverEventName);

            var ipcThread = new Thread(IpcWaitLoop);
            ipcThread.IsBackground = true;
            ipcThread.Start();

            SyncUiWithState();
        }

        private void IpcWaitLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _reloadEv, _exitEv, _popoverEv };
            while (!_stopping)
            {
                try
                {
                    int idx = WaitHandle.WaitAny(handles);
                    if (_stopping) break;
                    if (idx == 0)
                    {
                        _uiCtx.Post(delegate { ReloadStateFromDisk(); }, null);
                    }
                    else if (idx == 1)
                    {
                        _uiCtx.Post(delegate { ShutdownHost(); }, null);
                        break;
                    }
                    else if (idx == 2)
                    {
                        _uiCtx.Post(delegate { TogglePopoverAtSmartAnchor(); }, null);
                    }
                }
                catch
                {
                    break;
                }
            }
        }

        private void ReloadStateFromDisk()
        {
            if (_stopping || string.IsNullOrEmpty(_statePath)) return;
            InstalledState fresh = JsonHelper.LoadState(_statePath);
            if (fresh != null) _state = fresh;
            if (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "off")
            {
                ShutdownHost();
                return;
            }
            SyncUiWithState();
        }

        private void ApplyModeAndSkin(string mode, string skin)
        {
            _state.CompanionMode = InstalledState.SanitizeCompanionMode(mode);
            _state.PetSkin = InstalledState.SanitizePetSkin(skin);
            SaveState();
            SyncUiWithState();
        }

        private void TogglePetModeFromPopover()
        {
            string cur = InstalledState.SanitizeCompanionMode(_state.CompanionMode);
            string next = (cur == "pet") ? "tray" : "pet";
            ApplyModeAndSkin(next, _state.PetSkin);
        }

        private void SyncUiWithState()
        {
            if (_state == null) return;
            string mode = InstalledState.SanitizeCompanionMode(_state.CompanionMode);
            string skin = InstalledState.SanitizePetSkin(_state.PetSkin);
            ThemePalette pal = ThemePalette.Resolve(_state.UiThemeMode);
            _menuRenderer.SetPalette(pal);

            string hkDisp = HotkeyHelper.FormatDisplay(_state.HotkeyCompanionPopover);
            if (_miPop != null) _miPop.Text = (hkDisp == "未设置") ? "快捷符号与简繁切换面板" : ("快捷符号与简繁切换面板 (" + hkDisp + ")");
            string tip = (hkDisp == "未设置") ? ProductIdentity.CompanionNameZh : (ProductIdentity.CompanionNameZh + " (" + hkDisp + ")");
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            if (_tray != null) _tray.Text = tip;
            if (_hotkeyWnd != null) _hotkeyWnd.UpdateHotkey(_state.HotkeyCompanionPopover);

            _miModeTray.Checked = (mode == "tray");
            _miModePet3A.Checked = (mode == "pet" && skin == "3a");
            _miModePet3B.Checked = (mode == "pet" && skin == "3b");
            _miEdgeDock.Checked = _state.PetEdgeDock;
            _miAutoStart.Checked = _state.CompanionAutoStart;

            _popover.SyncState(_state);
            _petForm.SyncState(_state);
            if (mode == "pet")
            {
                _petForm.StartPetVisible();
            }
            else
            {
                _petForm.StopPetHidden();
            }
        }

        private void SaveState()
        {
            if (_state != null && !string.IsNullOrEmpty(_statePath))
            {
                try { JsonHelper.SaveState(_statePath, _state); } catch { }
            }
        }

        private void TogglePopoverNearTray()
        {
            if (_popover.Visible)
            {
                _popover.Hide();
                return;
            }
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Point pt = Cursor.Position;
            if (!work.Contains(pt) && !Screen.PrimaryScreen.Bounds.Contains(pt))
            {
                pt = new Point(work.Right - 140, work.Bottom - 8);
            }
            _popover.ShowAnchored(new Point(pt.X, work.Bottom - 6), new Rectangle(pt.X - 16, work.Bottom, 32, 40));
        }

        private void TogglePopoverNearPetOrTray()
        {
            if (_popover.Visible)
            {
                _popover.Hide();
                return;
            }
            if (_petForm.Visible)
            {
                Point center = new Point(_petForm.Left + _petForm.Width / 2, _petForm.Top);
                _popover.ShowAnchored(center, _petForm.Bounds);
            }
            else
            {
                TogglePopoverNearTray();
            }
        }

        private void TogglePopoverAtSmartAnchor()
        {
            if (_popover.Visible)
            {
                _popover.Hide();
                return;
            }
            if (_petForm.Visible)
            {
                Point center = new Point(_petForm.Left + _petForm.Width / 2, _petForm.Top);
                _popover.ShowAnchored(center, _petForm.Bounds);
            }
            else
            {
                Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
                _popover.ShowAnchored(new Point(work.Right - 180, work.Bottom - 16), Rectangle.Empty);
            }
        }

        private void OpenOrFocusManager()
        {
            try { _popover.Hide(); } catch { }
            if (SystemIntegration.IsNamedMutexRunning(SystemIntegration.ManagerGuiMutexName))
            {
                SystemIntegration.SignalNamedEvent(SystemIntegration.ManagerShowEventName);
                return;
            }
            string selfExe = Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrEmpty(selfExe) && File.Exists(selfExe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = selfExe,
                        WorkingDirectory = Path.GetDirectoryName(selfExe),
                        UseShellExecute = true
                    });
                }
                catch { }
            }
        }

        private void ShutdownHost()
        {
            if (_stopping) return;
            _stopping = true;
            try { _exitEv.Set(); } catch { }
            try { _tray.Visible = false; } catch { }
            try { _petForm.StopPetHidden(); } catch { }
            try { _popover.Hide(); } catch { }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _stopping = true;
                try { _exitEv.Set(); } catch { }
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
                if (_trayIconHandle != null) { try { _trayIconHandle.Dispose(); } catch { } }
                try { _trayMenu.Dispose(); } catch { }
                try { _hotkeyWnd.Dispose(); } catch { }
                try { _popover.Dispose(); } catch { }
                try { _petForm.Dispose(); } catch { }
                try { _reloadEv.Dispose(); } catch { }
                try { _exitEv.Dispose(); } catch { }
                try { _popoverEv.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
