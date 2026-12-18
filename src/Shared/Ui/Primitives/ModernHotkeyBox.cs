// Self-drawn single-line hotkey recorder control matching ModernSelect / ModernInputBox tokens (C# 5.0).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public sealed class ModernHotkeyBox : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _canonical = "";
        private string _placeholderText = "未设置";
        private bool _requireCtrlOrAlt = true;
        private bool _allowFunctionWithoutMod = false;
        private bool _allowClear = true;
        private bool _recording = false;
        private bool _hovered = false;
        private bool _clearHovered = false;
        private float _scale = 1f;
        private RectangleF _clearRect = RectangleF.Empty;

        public event EventHandler HotkeyChanged;
        public event Action<string> HotkeyRejected;

        public string HotkeyCanonical
        {
            get { return _canonical; }
            set
            {
                string next = HotkeyHelper.NormalizeCombo(value ?? "", _requireCtrlOrAlt, _allowFunctionWithoutMod, _canonical);
                if (!string.Equals(_canonical, next, StringComparison.Ordinal))
                {
                    _canonical = next;
                    Invalidate();
                }
            }
        }

        public string PlaceholderText
        {
            get { return _placeholderText; }
            set { _placeholderText = string.IsNullOrEmpty(value) ? "未设置" : value; Invalidate(); }
        }

        public bool RequireCtrlOrAlt
        {
            get { return _requireCtrlOrAlt; }
            set { _requireCtrlOrAlt = value; }
        }

        public bool AllowFunctionWithoutMod
        {
            get { return _allowFunctionWithoutMod; }
            set { _allowFunctionWithoutMod = value; }
        }

        public bool AllowClear
        {
            get { return _allowClear; }
            set { _allowClear = value; Invalidate(); }
        }

        public bool IsRecording
        {
            get { return _recording; }
        }

        public ModernHotkeyBox()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = new Size(176, 28);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        public void SetCanonicalSilent(string value)
        {
            _recording = false;
            _canonical = HotkeyHelper.NormalizeCombo(value ?? "", _requireCtrlOrAlt, _allowFunctionWithoutMod, "");
            Invalidate();
        }

        public bool TryProcessCapturedKey(Keys keyData)
        {
            Keys keyCode = keyData & Keys.KeyCode;
            if (keyCode == Keys.Escape)
            {
                _recording = false;
                Invalidate();
                return true;
            }
            if ((keyData & (Keys.Control | Keys.Alt | Keys.Shift)) == Keys.None && keyCode == Keys.Back)
            {
                if (_allowClear)
                {
                    _recording = false;
                    ApplyRecordedCanonical("");
                    return true;
                }
            }

            string parsed, err;
            if (HotkeyHelper.FromWinFormsKey(keyData, _requireCtrlOrAlt, _allowFunctionWithoutMod, out parsed, out err))
            {
                _recording = false;
                ApplyRecordedCanonical(parsed);
                return true;
            }

            bool isPureMod = (keyCode == Keys.ControlKey || keyCode == Keys.LControlKey || keyCode == Keys.RControlKey ||
                keyCode == Keys.ShiftKey || keyCode == Keys.LShiftKey || keyCode == Keys.RShiftKey ||
                keyCode == Keys.Menu || keyCode == Keys.LMenu || keyCode == Keys.RMenu ||
                keyCode == Keys.LWin || keyCode == Keys.RWin || keyCode == Keys.Capital);
            if (!isPureMod && HotkeyRejected != null && !string.IsNullOrEmpty(err))
            {
                HotkeyRejected(err);
            }
            Invalidate();
            return true;
        }

        private void ApplyRecordedCanonical(string next)
        {
            string prev = _canonical;
            if (!string.Equals(prev, next, StringComparison.Ordinal))
            {
                _canonical = next ?? "";
                Invalidate();
                if (HotkeyChanged != null) HotkeyChanged(this, EventArgs.Empty);
            }
            else
            {
                Invalidate();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_recording && Enabled)
            {
                return TryProcessCapturedKey(keyData);
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (_recording) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) _recording = false;
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _clearHovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool ch = Enabled && _allowClear && !string.IsNullOrEmpty(_canonical) && _clearRect.Contains(e.Location);
            if (ch != _clearHovered)
            {
                _clearHovered = ch;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                if (_allowClear && !string.IsNullOrEmpty(_canonical) && _clearRect.Contains(e.Location))
                {
                    _recording = false;
                    ApplyRecordedCanonical("");
                }
                else
                {
                    _recording = !_recording;
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled)
            {
                base.OnKeyDown(e);
                return;
            }
            if (!_recording && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                _recording = true;
                Invalidate();
                e.Handled = true;
                return;
            }
            if (_recording)
            {
                TryProcessCapturedKey(e.KeyData);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (_recording)
            {
                _recording = false;
                Invalidate();
            }
            base.OnLostFocus(e);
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
            _scale = UiDraw.GetScale(g, Font);

            bool active = (_recording || Focused) && Enabled;
            Color hoverBorder = _palette.IsDark ? Color.FromArgb(78, 92, 84) : Color.FromArgb(174, 178, 168);
            Color bg = !Enabled
                ? _palette.SurfaceAlt
                : (_recording ? _palette.AccentSoft : (_hovered ? _palette.SurfaceAlt : _palette.InputBg));
            Color border = !Enabled
                ? _palette.Hairline
                : (_recording ? _palette.Accent : (active ? _palette.Accent : (_hovered ? hoverBorder : _palette.InputBorder)));
            float bw = (_recording || active) ? 1.5f : 1f;
            float rad = 7.5f * _scale;

            RectangleF rect = active
                ? new RectangleF(1f, 1f, Math.Max(1f, Width - 3f), Math.Max(1f, Height - 3f))
                : new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var path = UiDraw.CreateRoundedRect(rect, rad))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, bw))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            if (active && (_recording || ShowFocusCues))
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(1f, 1f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f)), Math.Max(2f, rad - 1f), _palette.Accent);
            }

            bool showClear = Enabled && _allowClear && !_recording && !string.IsNullOrEmpty(_canonical);
            int clearZone = showClear ? (int)Math.Round(24f * _scale) : (int)Math.Round(8f * _scale);
            if (showClear)
            {
                float btnSz = Math.Max(14f, 16f * _scale);
                float bx = Width - (clearZone + btnSz) * 0.5f - 2f * _scale;
                float by = (Height - btnSz) * 0.5f;
                _clearRect = new RectangleF(bx - 3f, by - 3f, btnSz + 6f, btnSz + 6f);
                if (_clearHovered)
                {
                    using (var hbr = new SolidBrush(Color.FromArgb(_palette.IsDark ? 45 : 22, _palette.Ink)))
                    {
                        g.FillEllipse(hbr, bx, by, btnSz, btnSz);
                    }
                }
                float arm = 3.1f * _scale;
                float cx = bx + btnSz * 0.5f;
                float cy = by + btnSz * 0.5f;
                using (var xpen = new Pen(_clearHovered ? _palette.Ink : _palette.Muted, Math.Max(1.3f, 1.4f * _scale)))
                {
                    xpen.StartCap = LineCap.Round;
                    xpen.EndCap = LineCap.Round;
                    g.DrawLine(xpen, cx - arm, cy - arm, cx + arm, cy + arm);
                    g.DrawLine(xpen, cx + arm, cy - arm, cx - arm, cy + arm);
                }
            }
            else
            {
                _clearRect = RectangleF.Empty;
            }

            int padX = (int)Math.Round(10f * _scale);
            Rectangle textRc = new Rectangle(padX, 0, Math.Max(12, Width - padX - clearZone), Height);
            string display = _recording
                ? "请直接按下快捷键..."
                : (string.IsNullOrEmpty(_canonical) ? _placeholderText : HotkeyHelper.FormatDisplay(_canonical));
            Color fg = !Enabled
                ? _palette.Muted
                : (_recording ? _palette.AccentInk : (string.IsNullOrEmpty(_canonical) ? _palette.Muted : _palette.Ink));
            TextRenderer.DrawText(
                g,
                display,
                Font,
                textRc,
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}
