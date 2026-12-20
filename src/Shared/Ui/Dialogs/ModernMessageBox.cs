// Borderless self-drawn rounded card message dialog matching SongYun Visual Tokens.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public static class ModernMessageBox
    {
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return Show(null, null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, false);
        }

        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return Show(owner, null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, false);
        }

        public static DialogResult Show(
            IWin32Window owner,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
        {
            return Show(owner, null, text, caption, buttons, icon, defaultButton, false);
        }

        public static DialogResult Show(
            IWin32Window owner,
            ThemePalette palette,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon)
        {
            return Show(owner, palette, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, false);
        }

        public static DialogResult Show(
            IWin32Window owner,
            ThemePalette palette,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
        {
            return Show(owner, palette, text, caption, buttons, icon, defaultButton, false);
        }

        public static DialogResult Show(
            IWin32Window owner,
            ThemePalette palette,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary)
        {
            ThemePalette resolved = ResolvePalette(owner, palette);
            using (var dlg = new ModernMessageBoxForm(owner, resolved, text, caption, buttons, icon, defaultButton, destructivePrimary))
            {
                return owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            }
        }

        public static DialogResult ShowCustom(
            IWin32Window owner,
            ThemePalette palette,
            string text,
            string caption,
            string primaryButtonText,
            string secondaryButtonText,
            MessageBoxIcon icon,
            bool destructivePrimary)
        {
            ThemePalette resolved = ResolvePalette(owner, palette);
            using (var dlg = new ModernMessageBoxForm(
                owner, resolved, text, caption, MessageBoxButtons.OKCancel, icon,
                MessageBoxDefaultButton.Button1, destructivePrimary, primaryButtonText, secondaryButtonText))
            {
                return owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            }
        }

        internal static Form CreateDialog(
            ThemePalette palette,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary)
        {
            ThemePalette resolved = palette ?? (ThemePalette.IsSystemDarkMode() ? ThemePalette.Dark : ThemePalette.Light);
            return new ModernMessageBoxForm(null, resolved, text, caption, buttons, icon, defaultButton, destructivePrimary);
        }

        internal static Form CreateCustomDialog(
            ThemePalette palette,
            string text,
            string caption,
            string primaryButtonText,
            string secondaryButtonText,
            MessageBoxIcon icon,
            bool destructivePrimary)
        {
            ThemePalette resolved = palette ?? (ThemePalette.IsSystemDarkMode() ? ThemePalette.Dark : ThemePalette.Light);
            return new ModernMessageBoxForm(
                null, resolved, text, caption, MessageBoxButtons.OKCancel, icon,
                MessageBoxDefaultButton.Button1, destructivePrimary, primaryButtonText, secondaryButtonText);
        }

        private static ThemePalette ResolvePalette(IWin32Window owner, ThemePalette explicitPalette)
        {
            if (explicitPalette != null) return explicitPalette;
            Control ownerCtrl = owner as Control;
            if (ownerCtrl != null && !ownerCtrl.IsDisposed)
            {
                try
                {
                    if (ownerCtrl.BackColor.GetBrightness() < 0.35f) return ThemePalette.Dark;
                    return ThemePalette.Light;
                }
                catch { }
            }
            return ThemePalette.IsSystemDarkMode() ? ThemePalette.Dark : ThemePalette.Light;
        }
    }

    internal sealed class ModernMessageBoxForm : Form
    {
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        private sealed class CloseGlyphButton : Control
        {
            private ThemePalette _palette;
            private bool _hovered;
            private bool _pressed;

            public CloseGlyphButton(ThemePalette palette)
            {
                _palette = palette ?? ThemePalette.Light;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                _pressed = false;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left)
                {
                    _pressed = true;
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                _pressed = false;
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(_palette.Surface);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float scale = Math.Max(1f, Height / 26f);

                if (_hovered || _pressed)
                {
                    RectangleF pill = new RectangleF(1f, 1f, Math.Max(4f, Width - 3f), Math.Max(4f, Height - 3f));
                    using (var path = UiDraw.CreateRoundedRect(pill, 6f * scale))
                    using (var br = new SolidBrush(_pressed ? _palette.Hairline : _palette.PillTrack))
                    {
                        g.FillPath(br, path);
                    }
                }

                float r = 4.2f * scale;
                float cx = Width / 2f;
                float cy = Height / 2f;
                Color fg = _hovered ? _palette.Ink : _palette.Muted;
                using (var pen = new Pen(fg, Math.Max(1.4f, 1.55f * scale)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                    g.DrawLine(pen, cx + r, cy - r, cx - r, cy + r);
                }
            }
        }

        private readonly ThemePalette _palette;
        private readonly MessageBoxButtons _buttons;
        private readonly MessageBoxIcon _icon;
        private readonly string _caption;
        private readonly string _rawText;
        private readonly float _scale;
        private readonly Rectangle _iconRect;
        private readonly int _footerTop;
        private readonly DialogResult _dismissResult;
        private readonly Label _lblCopyHint;
        private readonly TextBox _scrollBody;
        private readonly ModernButton _defaultBtn;
        private Font _captionFont;
        private Font _bodyFont;
        private Font _hintFont;
        private bool _dwmRounded = false;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        public ModernMessageBoxForm(
            IWin32Window owner,
            ThemePalette palette,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary)
            : this(owner, palette, text, caption, buttons, icon, defaultButton, destructivePrimary, null, null)
        {
        }

        public ModernMessageBoxForm(
            IWin32Window owner,
            ThemePalette palette,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary,
            string customPrimaryText,
            string customSecondaryText)
        {
            _palette = palette ?? ThemePalette.Light;
            _buttons = buttons;
            _icon = icon;
            _caption = string.IsNullOrWhiteSpace(caption) ? ProductIdentity.SuiteNameZh : caption.Trim();
            _rawText = text ?? "";

            Control ownerCtrl = owner as Control;
            float s = (ownerCtrl != null && !ownerCtrl.IsDisposed) ? UiDraw.GetControlScale(ownerCtrl) : GetDesktopScale();
            _scale = Math.Max(1f, s);
            float basePt = (ownerCtrl != null && ownerCtrl.Font != null && ownerCtrl.Font.Size > 9.5f)
                ? ownerCtrl.Font.Size
                : 9.5f;

            _captionFont = new Font("Microsoft YaHei UI", basePt + 1.0f, FontStyle.Bold);
            _bodyFont = new Font("Microsoft YaHei UI", basePt, FontStyle.Regular);
            _hintFont = new Font("Microsoft YaHei UI", Math.Max(8.0f, basePt - 1.3f), FontStyle.Regular);

            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = (owner != null) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = _palette.Surface;
            ForeColor = _palette.Ink;
            Font = _bodyFont;
            Text = _caption;

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            if (ownerCtrl != null && !ownerCtrl.IsDisposed)
            {
                try { workArea = Screen.FromControl(ownerCtrl).WorkingArea; } catch { }
            }

            int padX = (int)Math.Round(20f * _scale);
            int padTop = (int)Math.Round(18f * _scale);
            int padBodyBottom = (int)Math.Round(18f * _scale);
            int iconSz = (int)Math.Round(36f * _scale);
            int iconGap = (int)Math.Round(14f * _scale);
            int closeSz = (int)Math.Round(26f * _scale);
            int closeGap = (int)Math.Round(8f * _scale);
            int footerH = (int)Math.Round(54f * _scale);

            int textLeft = padX + iconSz + iconGap;
            int minFormW = (int)Math.Round(396f * _scale);
            int maxFormW = Math.Min((int)Math.Round(512f * _scale), Math.Max(340, workArea.Width - 40));

            Size capSz = TextRenderer.MeasureText(_caption, _captionFont, new Size(2000, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int capNeedFormW = textLeft + capSz.Width + closeGap + closeSz + padX;

            string normText = NormalizeLineEndings(_rawText);
            Size naturalBodySz = TextRenderer.MeasureText(
                string.IsNullOrEmpty(normText) ? " " : normText,
                _bodyFont,
                new Size(Math.Max(200, maxFormW - textLeft - padX), 4000),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);

            // Compute button strip width first so footer never crowds copy hint
            List<ModernButton> footerBtns = BuildButtons(
                buttons, defaultButton, destructivePrimary, customPrimaryText, customSecondaryText,
                out _defaultBtn, out _dismissResult);
            int btnGap = (int)Math.Round(8f * _scale);
            int btnH = (int)Math.Round(32f * _scale);
            int totalBtnsW = 0;
            for (int i = 0; i < footerBtns.Count; i++)
            {
                if (i > 0) totalBtnsW += btnGap;
                totalBtnsW += footerBtns[i].Width;
            }
            Size copyHintSz = TextRenderer.MeasureText("已复制提示正文", _hintFont, new Size(400, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int footerMinW = padX + copyHintSz.Width + (int)Math.Round(16f * _scale) + totalBtnsW + padX;

            int desiredFormW = Math.Max(minFormW, Math.Max(capNeedFormW, Math.Max(footerMinW, textLeft + naturalBodySz.Width + padX + 8)));
            int formW = Math.Min(maxFormW, desiredFormW);

            int bodyW = Math.Max(140, formW - textLeft - padX);
            Size wrappedBodySz = TextRenderer.MeasureText(
                string.IsNullOrEmpty(normText) ? " " : normText,
                _bodyFont,
                new Size(bodyW, 4000),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);

            int capH = Math.Max((int)Math.Round(22f * _scale), capSz.Height + 2);
            int bodyTop = padTop + capH + (int)Math.Round(6f * _scale);
            int maxBodyH = Math.Min((int)Math.Round(260f * _scale), Math.Max(120, workArea.Height - bodyTop - padBodyBottom - footerH - 48));
            int neededBodyH = wrappedBodySz.Height + (int)Math.Round(4f * _scale);
            bool needsScroll = neededBodyH > maxBodyH;
            int bodyH = needsScroll ? maxBodyH : Math.Max((int)Math.Round(22f * _scale), neededBodyH);

            int bodySectionBottom = Math.Max(padTop + iconSz, bodyTop + bodyH) + padBodyBottom;
            _footerTop = bodySectionBottom;
            int formH = _footerTop + footerH;

            ClientSize = new Size(formW, formH);
            _iconRect = new Rectangle(padX, padTop, iconSz, iconSz);

            var btnClose = new CloseGlyphButton(_palette)
            {
                Location = new Point(formW - padX + (int)Math.Round(4f * _scale) - closeSz, padTop - (int)Math.Round(2f * _scale)),
                Size = new Size(closeSz, closeSz)
            };
            btnClose.Click += delegate
            {
                DialogResult = _dismissResult;
                Close();
            };

            int capW = Math.Max(40, btnClose.Left - closeGap - textLeft);
            var lblCaption = new Label
            {
                Text = _caption,
                Font = _captionFont,
                ForeColor = _palette.Ink,
                BackColor = _palette.Surface,
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = new Point(textLeft, padTop),
                Size = new Size(capW, capH),
                TextAlign = ContentAlignment.MiddleLeft
            };
            lblCaption.MouseDown += OnDragSurfaceMouseDown;

            Control bodyCtrl;
            if (needsScroll)
            {
                _scrollBody = new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    BorderStyle = BorderStyle.None,
                    ScrollBars = ScrollBars.Vertical,
                    WordWrap = true,
                    TabStop = false,
                    Font = _bodyFont,
                    BackColor = _palette.Surface,
                    ForeColor = _palette.Ink,
                    Location = new Point(textLeft, bodyTop),
                    Size = new Size(bodyW, bodyH),
                    Text = normText
                };
                DwmHelper.ApplyControlScrollTheme(_scrollBody, _palette.IsDark);
                bodyCtrl = _scrollBody;
            }
            else
            {
                _scrollBody = null;
                var lblBody = new Label
                {
                    Text = normText,
                    Font = _bodyFont,
                    ForeColor = _palette.Muted,
                    BackColor = _palette.Surface,
                    UseMnemonic = false,
                    Location = new Point(textLeft, bodyTop),
                    Size = new Size(bodyW, bodyH),
                    TextAlign = ContentAlignment.TopLeft
                };
                lblBody.MouseDown += OnDragSurfaceMouseDown;
                bodyCtrl = lblBody;
            }

            _lblCopyHint = new Label
            {
                Text = "Ctrl+C 复制",
                Font = _hintFont,
                ForeColor = _palette.Muted,
                BackColor = _palette.SurfaceAlt,
                Cursor = Cursors.Hand,
                UseMnemonic = false,
                Location = new Point(padX, _footerTop + (footerH - (int)Math.Round(20f * _scale)) / 2),
                Size = new Size(Math.Max(92, copyHintSz.Width + 6), (int)Math.Round(20f * _scale)),
                TextAlign = ContentAlignment.MiddleLeft
            };
            _lblCopyHint.Click += delegate { CopyMessageToClipboard(); };

            int bx = formW - padX;
            int by = _footerTop + (footerH - btnH) / 2;
            for (int i = footerBtns.Count - 1; i >= 0; i--)
            {
                ModernButton b = footerBtns[i];
                bx -= b.Width;
                b.Location = new Point(bx, by);
                bx -= btnGap;
                Controls.Add(b);
            }

            Controls.Add(btnClose);
            Controls.Add(lblCaption);
            Controls.Add(bodyCtrl);
            Controls.Add(_lblCopyHint);

            if (_defaultBtn != null)
            {
                AcceptButton = _defaultBtn;
            }

            ResumeLayout(false);
            PerformLayout();
        }

        private static float GetDesktopScale()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    if (g.DpiX > 0f) return Math.Max(1f, g.DpiX / 96f);
                }
            }
            catch { }
            return 1f;
        }

        private static string NormalizeLineEndings(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
        }

        private List<ModernButton> BuildButtons(
            MessageBoxButtons buttons,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary,
            string customPrimaryText,
            string customSecondaryText,
            out ModernButton acceptBtn,
            out DialogResult dismissResult)
        {
            var list = new List<ModernButton>();
            ModernButtonVariant primaryVar = destructivePrimary ? ModernButtonVariant.Danger : ModernButtonVariant.Primary;

            if (!string.IsNullOrEmpty(customPrimaryText))
            {
                if (!string.IsNullOrEmpty(customSecondaryText))
                {
                    ModernButton btnSec = MakeButton(customSecondaryText, DialogResult.No, ModernButtonVariant.Secondary);
                    ModernButton btnPri = MakeButton(customPrimaryText, DialogResult.OK, primaryVar);
                    list.Add(btnSec);
                    list.Add(btnPri);
                    acceptBtn = btnPri;
                    dismissResult = DialogResult.Cancel;
                }
                else
                {
                    ModernButton btnPri = MakeButton(customPrimaryText, DialogResult.OK, primaryVar);
                    list.Add(btnPri);
                    acceptBtn = btnPri;
                    dismissResult = DialogResult.OK;
                }
                return list;
            }

            if (buttons == MessageBoxButtons.OKCancel)
            {
                ModernButton btnCancel = MakeButton("取消", DialogResult.Cancel, ModernButtonVariant.Secondary);
                ModernButton btnOk = MakeButton("确定", DialogResult.OK, primaryVar);
                list.Add(btnCancel);
                list.Add(btnOk);
                acceptBtn = (defaultButton == MessageBoxDefaultButton.Button2) ? btnCancel : btnOk;
                dismissResult = DialogResult.Cancel;
            }
            else if (buttons == MessageBoxButtons.YesNo)
            {
                ModernButton btnNo = MakeButton("否", DialogResult.No, ModernButtonVariant.Secondary);
                ModernButton btnYes = MakeButton("是", DialogResult.Yes, primaryVar);
                list.Add(btnNo);
                list.Add(btnYes);
                acceptBtn = (defaultButton == MessageBoxDefaultButton.Button2) ? btnNo : btnYes;
                dismissResult = DialogResult.No;
            }
            else if (buttons == MessageBoxButtons.YesNoCancel)
            {
                ModernButton btnCancel = MakeButton("取消", DialogResult.Cancel, ModernButtonVariant.Secondary);
                ModernButton btnNo = MakeButton("否", DialogResult.No, ModernButtonVariant.Secondary);
                ModernButton btnYes = MakeButton("是", DialogResult.Yes, primaryVar);
                list.Add(btnCancel);
                list.Add(btnNo);
                list.Add(btnYes);
                if (defaultButton == MessageBoxDefaultButton.Button2) acceptBtn = btnNo;
                else if (defaultButton == MessageBoxDefaultButton.Button3) acceptBtn = btnCancel;
                else acceptBtn = btnYes;
                dismissResult = DialogResult.Cancel;
            }
            else
            {
                ModernButton btnOk = MakeButton("确定", DialogResult.OK, primaryVar);
                list.Add(btnOk);
                acceptBtn = btnOk;
                dismissResult = DialogResult.OK;
            }
            return list;
        }

        private ModernButton MakeButton(string text, DialogResult result, ModernButtonVariant variant)
        {
            Size sz = TextRenderer.MeasureText(text, _bodyFont, new Size(400, 50), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int w = Math.Max((int)Math.Round(78f * _scale), sz.Width + (int)Math.Round(30f * _scale));
            int h = (int)Math.Round(32f * _scale);
            var btn = new ModernButton
            {
                Text = text,
                Variant = variant,
                DialogResult = result,
                Size = new Size(w, h),
                Font = _bodyFont
            };
            btn.ApplyTheme(_palette);
            btn.Click += delegate
            {
                DialogResult = result;
                Close();
            };
            return btn;
        }

        private void CopyMessageToClipboard()
        {
            try
            {
                string payload = _caption + "\r\n\r\n" + NormalizeLineEndings(_rawText);
                Clipboard.SetText(payload);
                _lblCopyHint.Text = "已复制提示正文";
                _lblCopyHint.ForeColor = _palette.AccentInk;
            }
            catch { }
        }

        private void OnDragSurfaceMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            try
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            OnDragSurfaceMouseDown(this, e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _dwmRounded = DwmHelper.ApplyRoundedCorners(Handle);
            if (!_dwmRounded)
            {
                ApplyRegionFallback();
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (IsHandleCreated && !_dwmRounded)
            {
                ApplyRegionFallback();
            }
        }

        private void ApplyRegionFallback()
        {
            try
            {
                if (Width <= 4 || Height <= 4) return;
                using (var path = UiDraw.CreateRoundedRect(new RectangleF(0f, 0f, Width, Height), 8f * _scale))
                {
                    Region prev = Region;
                    Region = new Region(path);
                    if (prev != null) prev.Dispose();
                }
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                if (_icon == MessageBoxIcon.Error) SystemSounds.Hand.Play();
                else if (_icon == MessageBoxIcon.Warning) SystemSounds.Exclamation.Play();
                else if (_icon == MessageBoxIcon.Information || _icon == MessageBoxIcon.Question) SystemSounds.Asterisk.Play();
            }
            catch { }

            if (_scrollBody != null)
            {
                _scrollBody.SelectionStart = 0;
                _scrollBody.SelectionLength = 0;
            }
            if (_defaultBtn != null && _defaultBtn.CanFocus)
            {
                _defaultBtn.Focus();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                DialogResult = _dismissResult;
                Close();
                return;
            }
            if (e.Control && e.KeyCode == Keys.C)
            {
                if (_scrollBody == null || !_scrollBody.Focused || _scrollBody.SelectionLength == 0)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    CopyMessageToClipboard();
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            g.Clear(_palette.Surface);

            if (_footerTop > 0 && _footerTop < Height)
            {
                using (var fBr = new SolidBrush(_palette.SurfaceAlt))
                using (var divPen = new Pen(_palette.Hairline, 1f))
                {
                    g.FillRectangle(fBr, 0, _footerTop, Width, Height - _footerTop);
                    g.DrawLine(divPen, 1, _footerTop, Math.Max(2, Width - 2), _footerTop);
                }
            }

            PaintSemanticIcon(g);

            float rad = 8f * _scale;
            RectangleF borderRect = new RectangleF(0f, 0f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f));
            using (var bPath = UiDraw.CreateRoundedRect(borderRect, rad))
            using (var bPen = new Pen(_palette.InputBorder, 1f))
            {
                g.DrawPath(bPen, bPath);
            }
        }

        private void PaintSemanticIcon(Graphics g)
        {
            if (_iconRect.Width <= 0 || _iconRect.Height <= 0) return;

            if (_icon == MessageBoxIcon.None)
            {
                UiDraw.PaintAppMark(g, _iconRect, _palette, Font);
                return;
            }

            Color fg;
            Color bg;
            if (_icon == MessageBoxIcon.Warning)
            {
                fg = _palette.IsDark ? Color.FromArgb(245, 158, 11) : Color.FromArgb(180, 83, 9);
                bg = _palette.IsDark ? Color.FromArgb(51, 38, 17) : Color.FromArgb(254, 243, 199);
            }
            else if (_icon == MessageBoxIcon.Error)
            {
                fg = _palette.Danger;
                bg = _palette.DangerSoft;
            }
            else if (_icon == MessageBoxIcon.Question)
            {
                fg = _palette.Accent;
                bg = _palette.AccentSoft;
            }
            else
            {
                fg = _palette.InfoBlue;
                bg = _palette.IsDark ? Color.FromArgb(23, 37, 59) : Color.FromArgb(239, 246, 255);
            }

            using (var bgBr = new SolidBrush(bg))
            {
                g.FillEllipse(bgBr, _iconRect);
            }

            float cx = _iconRect.X + _iconRect.Width * 0.5f;
            float cy = _iconRect.Y + _iconRect.Height * 0.5f;
            float sw = Math.Max(1.7f, _iconRect.Width * 0.056f);

            using (var pen = new Pen(fg, sw))
            using (var fillBr = new SolidBrush(fg))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (_icon == MessageBoxIcon.Warning)
                {
                    float w = _iconRect.Width * 0.44f;
                    float topY = cy - _iconRect.Height * 0.21f;
                    float botY = cy + _iconRect.Height * 0.19f;
                    g.DrawPolygon(pen, new PointF[]
                    {
                        new PointF(cx, topY),
                        new PointF(cx + w * 0.5f, botY),
                        new PointF(cx - w * 0.5f, botY)
                    });
                    g.DrawLine(pen, cx, cy - _iconRect.Height * 0.06f, cx, cy + _iconRect.Height * 0.045f);
                    float dotR = sw * 0.58f;
                    g.FillEllipse(fillBr, cx - dotR, cy + _iconRect.Height * 0.115f - dotR, dotR * 2f, dotR * 2f);
                }
                else if (_icon == MessageBoxIcon.Error)
                {
                    float r = _iconRect.Width * 0.155f;
                    float cr = _iconRect.Width * 0.26f;
                    g.DrawEllipse(pen, cx - cr, cy - cr, cr * 2f, cr * 2f);
                    g.DrawLine(pen, cx - r * 0.72f, cy - r * 0.72f, cx + r * 0.72f, cy + r * 0.72f);
                    g.DrawLine(pen, cx + r * 0.72f, cy - r * 0.72f, cx - r * 0.72f, cy + r * 0.72f);
                }
                else if (_icon == MessageBoxIcon.Question)
                {
                    float arcR = _iconRect.Width * 0.115f;
                    g.DrawArc(pen, cx - arcR, cy - _iconRect.Height * 0.19f, arcR * 2f, arcR * 1.9f, 190f, 240f);
                    g.DrawLine(pen, cx, cy + _iconRect.Height * 0.01f, cx, cy + _iconRect.Height * 0.06f);
                    float dotR = sw * 0.62f;
                    g.FillEllipse(fillBr, cx - dotR, cy + _iconRect.Height * 0.155f - dotR, dotR * 2f, dotR * 2f);
                }
                else
                {
                    float cr = _iconRect.Width * 0.26f;
                    g.DrawEllipse(pen, cx - cr, cy - cr, cr * 2f, cr * 2f);
                    g.DrawLine(pen, cx, cy - _iconRect.Height * 0.02f, cx, cy + _iconRect.Height * 0.125f);
                    float dotR = sw * 0.58f;
                    g.FillEllipse(fillBr, cx - dotR, cy - _iconRect.Height * 0.115f - dotR, dotR * 2f, dotR * 2f);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_captionFont != null) { try { _captionFont.Dispose(); } catch { } _captionFont = null; }
                if (_bodyFont != null) { try { _bodyFont.Dispose(); } catch { } _bodyFont = null; }
                if (_hintFont != null) { try { _hintFont.Dispose(); } catch { } _hintFont = null; }
            }
            base.Dispose(disposing);
        }
    }
}
