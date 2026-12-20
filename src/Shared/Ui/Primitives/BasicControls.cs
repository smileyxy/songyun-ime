using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    public sealed class ModernCard : Panel, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _headerTitle = "";
        private string _headerRightText = "";
        private Color? _headerRightColor;
        private bool _isDangerCard = false;
        private int _cornerRadius = 10;
        private readonly List<Control> _dividerAfter = new List<Control>();

        public string HeaderTitle
        {
            get { return _headerTitle; }
            set { _headerTitle = value ?? ""; Invalidate(); }
        }

        public string HeaderRightText
        {
            get { return _headerRightText; }
            set { _headerRightText = value ?? ""; Invalidate(); }
        }

        public Color? HeaderRightColor
        {
            get { return _headerRightColor; }
            set { _headerRightColor = value; Invalidate(); }
        }

        public bool IsDangerCard
        {
            get { return _isDangerCard; }
            set { _isDangerCard = value; UpdateBack(); Invalidate(); }
        }

        public static int GetHeaderHeight(float scale)
        {
            return (int)Math.Round(34f * scale);
        }

        public static void ComputeHeaderControlLayout(int headerH, int desiredH, out int ctrlY, out int ctrlH)
        {
            int interiorH = Math.Max(18, headerH - 1);
            ctrlH = Math.Min(interiorH - 4, Math.Max(18, desiredH));
            if (((interiorH - ctrlH) & 1) != 0)
            {
                if (ctrlH + 1 <= interiorH - 4) ctrlH++;
                else if (ctrlH - 1 >= 18) ctrlH--;
            }
            ctrlY = 1 + (interiorH - ctrlH) / 2;
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public ModernCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            UpdateBack();
        }

        public void AddDividerAfter(Control c)
        {
            if (c != null && !_dividerAfter.Contains(c))
            {
                _dividerAfter.Add(c);
                Invalidate();
            }
        }

        private void UpdateBack()
        {
            BackColor = _isDangerCard ? _palette.DangerSoft : _palette.Surface;
            ForeColor = _palette.Ink;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            UpdateBack();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Paint parent color cleanly at rounded corners, then draw rounded card
            Color parentBg = Parent != null ? Parent.BackColor : _palette.WindowBg;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float scale = UiDraw.GetScale(g, Font);

            RectangleF rect = new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            float rad = _cornerRadius * scale;
            Color bg = _isDangerCard ? _palette.DangerSoft : _palette.Surface;
            Color border = _isDangerCard ? _palette.DangerBorder : _palette.Hairline;

            using (var path = UiDraw.CreateRoundedRect(rect, rad))
            using (var fillBr = new SolidBrush(bg))
            using (var borderPen = new Pen(border, 1f))
            {
                g.FillPath(fillBr, path);
                g.DrawPath(borderPen, path);
            }

            if (!string.IsNullOrEmpty(_headerTitle))
            {
                int headerH = GetHeaderHeight(scale);
                int padX = (int)Math.Round(16f * scale);
                int innerHdrW = Math.Max(40, Width - padX * 2);
                int hdrGap = (int)Math.Round(12f * scale);
                int rightW = 0;

                Color titleColor = _isDangerCard ? _palette.Danger : _palette.Muted;
                using (var titleFont = new Font(Font.FontFamily, Font.Size * 0.92f, FontStyle.Bold))
                {
                    if (!string.IsNullOrEmpty(_headerRightText))
                    {
                        int titleNeedW = TextRenderer.MeasureText(g, _headerTitle, titleFont, new Size(innerHdrW, headerH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                        int rightNeedW = TextRenderer.MeasureText(g, _headerRightText, Font, new Size(innerHdrW, headerH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(4f * scale);
                        int maxRightW = Math.Max(Math.Min(rightNeedW, innerHdrW / 2), innerHdrW - titleNeedW - hdrGap);
                        rightW = Math.Min(rightNeedW, Math.Max(0, maxRightW));
                    }

                    Rectangle titleRect = new Rectangle(padX, 1, Math.Max(20, innerHdrW - rightW - (rightW > 0 ? hdrGap : 0)), Math.Max(16, headerH - 1));
                    TextRenderer.DrawText(
                        g,
                        _headerTitle,
                        titleFont,
                        titleRect,
                        titleColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                if (rightW > 0 && !string.IsNullOrEmpty(_headerRightText))
                {
                    Color rColor = _headerRightColor.HasValue ? _headerRightColor.Value : _palette.Muted;
                    Rectangle rightRect = new Rectangle(Math.Max(padX, Width - padX - rightW), 1, rightW, Math.Max(16, headerH - 1));
                    TextRenderer.DrawText(
                        g,
                        _headerRightText,
                        Font,
                        rightRect,
                        rColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                using (var linePen = new Pen(_isDangerCard ? _palette.DangerBorder : _palette.Hairline, 1f))
                {
                    g.DrawLine(linePen, 1, headerH, Width - 2, headerH);
                }
            }

            if (_dividerAfter.Count > 0)
            {
                using (var divPen = new Pen(_palette.Hairline, 1f))
                {
                    int inset = (int)Math.Round(14f * scale);
                    for (int i = 0; i < _dividerAfter.Count; i++)
                    {
                        Control target = _dividerAfter[i];
                        if (target == null || !target.Visible) continue;
                        int nextTop = Height;
                        foreach (Control sibling in Controls)
                        {
                            if (!sibling.Visible || sibling.Top <= target.Bottom) continue;
                            if (sibling.Top < nextTop) nextTop = sibling.Top;
                        }
                        if (nextTop < Height)
                        {
                            int yLine = (target.Bottom + nextTop) / 2;
                            g.DrawLine(divPen, inset, yLine, Width - inset, yLine);
                        }
                    }
                }
            }
        }
    }

    public enum ModernButtonVariant
    {
        Primary,
        Secondary,
        Danger,
        Ghost
    }

    public sealed class ModernButton : Control, IButtonControl, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private ModernButtonVariant _variant = ModernButtonVariant.Secondary;
        private int _cornerRadius = 8;
        private bool _hovered = false;
        private bool _pressed = false;
        private DialogResult _dialogResult = DialogResult.None;
        private string _rightSubText = "";
        private bool _rightSubAccent = false;
        private bool _textAlignLeft = false;

        public ModernButtonVariant Variant
        {
            get { return _variant; }
            set { _variant = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public string RightSubText
        {
            get { return _rightSubText; }
            set { _rightSubText = value ?? ""; Invalidate(); }
        }

        public bool RightSubAccent
        {
            get { return _rightSubAccent; }
            set { _rightSubAccent = value; Invalidate(); }
        }

        public bool TextAlignLeft
        {
            get { return _textAlignLeft; }
            set { _textAlignLeft = value; Invalidate(); }
        }

        public DialogResult DialogResult
        {
            get { return _dialogResult; }
            set { _dialogResult = value; }
        }

        public ModernButton()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void NotifyDefault(bool value)
        {
        }

        public void PerformClick()
        {
            if (CanSelect && Enabled)
            {
                Form f = FindForm();
                if (f != null && _dialogResult != DialogResult.None)
                {
                    f.DialogResult = _dialogResult;
                }
                OnClick(EventArgs.Empty);
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled) { _pressed = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool wasPressed = _pressed;
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
            if (wasPressed && Enabled && ClientRectangle.Contains(e.Location) && _dialogResult != DialogResult.None)
            {
                Form f = FindForm();
                if (f != null) f.DialogResult = _dialogResult;
            }
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                PerformClick();
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : _palette.WindowBg;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float scale = UiDraw.GetScale(g, Font);
            int pressDy = (_pressed && Enabled) ? 1 : 0;

            Color bg, fg, border;

            if (!Enabled)
            {
                bg = _palette.SurfaceAlt;
                fg = _palette.Muted;
                border = _palette.Hairline;
            }
            else if (_variant == ModernButtonVariant.Primary)
            {
                if (_palette.IsDark)
                {
                    bg = _pressed ? Color.FromArgb(11, 94, 63) : (_hovered ? Color.FromArgb(19, 143, 96) : Color.FromArgb(15, 122, 82));
                }
                else
                {
                    bg = _pressed ? _palette.AccentPressed : (_hovered ? _palette.AccentHover : _palette.Accent);
                }
                fg = Color.White;
                border = bg;
            }
            else if (_variant == ModernButtonVariant.Danger)
            {
                if (_palette.IsDark)
                {
                    bg = _pressed ? Color.FromArgb(43, 19, 20) : (_hovered ? Color.FromArgb(68, 32, 34) : _palette.DangerSoft);
                    fg = Color.FromArgb(255, 156, 156);
                }
                else
                {
                    bg = _pressed ? Color.FromArgb(244, 201, 197) : (_hovered ? Color.FromArgb(249, 220, 217) : _palette.DangerSoft);
                    fg = Color.FromArgb(161, 29, 29);
                }
                border = _palette.DangerBorder;
            }
            else if (_variant == ModernButtonVariant.Ghost)
            {
                if (_pressed)
                {
                    bg = _palette.IsDark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(22, 24, 27, 25);
                }
                else if (_hovered)
                {
                    bg = _palette.IsDark ? Color.FromArgb(16, 255, 255, 255) : Color.FromArgb(12, 24, 27, 25);
                }
                else
                {
                    bg = Color.Transparent;
                }
                fg = _palette.Ink;
                border = Color.Transparent;
            }
            else
            {
                if (_palette.IsDark)
                {
                    bg = _pressed ? Color.FromArgb(30, 36, 33) : (_hovered ? Color.FromArgb(44, 53, 48) : Color.FromArgb(36, 44, 40));
                    border = _hovered ? Color.FromArgb(74, 88, 80) : Color.FromArgb(58, 69, 63);
                }
                else
                {
                    bg = _pressed ? Color.FromArgb(236, 237, 231) : (_hovered ? Color.FromArgb(248, 249, 246) : _palette.Surface);
                    border = _hovered ? Color.FromArgb(182, 186, 175) : _palette.InputBorder;
                }
                fg = _palette.Ink;
            }

            RectangleF rect = new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            float rad = _cornerRadius * scale;

            using (var path = UiDraw.CreateRoundedRect(rect, rad))
            {
                if (bg != Color.Transparent)
                {
                    using (var br = new SolidBrush(bg))
                    {
                        g.FillPath(br, path);
                    }
                }
                if (border != Color.Transparent)
                {
                    using (var pen = new Pen(border, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (Focused && ShowFocusCues)
            {
                RectangleF focusRect = new RectangleF(1f, 1f, Math.Max(1f, Width - 3f), Math.Max(1f, Height - 3f));
                Color fColor = (_variant == ModernButtonVariant.Danger) ? _palette.Danger : _palette.Accent;
                UiDraw.DrawSoftFocusRing(g, focusRect, Math.Max(2f, rad - 1f), fColor);
            }

            Font drawFont = (_variant == ModernButtonVariant.Primary)
                ? new Font(Font, FontStyle.Bold)
                : Font;
            try
            {
                int padX = (int)Math.Round(10f * scale);
                int textH = Math.Max(1, Height - pressDy);
                if (!string.IsNullOrEmpty(_rightSubText))
                {
                    Size subSz = TextRenderer.MeasureText(g, _rightSubText, Font, new Size(int.MaxValue, Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int subW = Math.Min(Width / 2, subSz.Width + padX);
                    Rectangle mainRect = new Rectangle(padX, pressDy, Math.Max(10, Width - padX * 2 - subW), textH);
                    Rectangle subRect = new Rectangle(Width - padX - subW, pressDy, subW, textH);
                    TextRenderer.DrawText(g, Text, drawFont, mainRect, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    Color subColor = !Enabled ? _palette.Muted : (_rightSubAccent ? _palette.AccentInk : _palette.Muted);
                    TextRenderer.DrawText(g, _rightSubText, Font, subRect, subColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                else
                {
                    TextFormatFlags flags = (_textAlignLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter)
                        | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
                    Rectangle textRect = _textAlignLeft
                        ? new Rectangle(padX, pressDy, Math.Max(10, Width - padX * 2), textH)
                        : new Rectangle(0, pressDy, Width, textH);
                    TextRenderer.DrawText(g, Text, drawFont, textRect, fg, flags);
                }
            }
            finally
            {
                if (!ReferenceEquals(drawFont, Font)) drawFont.Dispose();
            }
        }
    }

    public sealed class ModernToggle : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private bool _checked = false;
        private bool _hovered = false;
        private bool _pressed = false;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModernToggle()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            Size = new Size(40, 22);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled) { Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
        }
        protected override void OnClick(EventArgs e)
        {
            if (Enabled)
            {
                Focus();
                Checked = !Checked;
            }
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                Checked = !Checked;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : _palette.Surface;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Math.Max(14f, Height - 3f);
            float w = Math.Max(h + 8f, Width - 3f);
            float x = 1f;
            float y = (float)Math.Round((Height - 1f - h) / 2f);

            Color trackBg;
            Color trackBorder;
            if (!Enabled)
            {
                trackBg = _palette.SurfaceAlt;
                trackBorder = _palette.Hairline;
            }
            else if (_checked)
            {
                trackBg = _hovered ? (_palette.IsDark ? Color.FromArgb(19, 143, 96) : _palette.AccentHover) : Color.FromArgb(15, 122, 82);
                trackBorder = _palette.IsDark ? Color.FromArgb(11, 88, 59) : trackBg;
            }
            else
            {
                trackBg = _hovered ? _palette.Hairline : _palette.PillTrack;
                trackBorder = _palette.InputBorder;
            }

            RectangleF trackRect = new RectangleF(x, y, w, h);
            using (var path = UiDraw.CreateRoundedRect(trackRect, h / 2f))
            using (var br = new SolidBrush(trackBg))
            using (var pen = new Pen(trackBorder, 1f))
            {
                g.FillPath(br, path);
                if (!_checked && Enabled)
                {
                    float grooveInset = h * 0.5f;
                    if (w > grooveInset * 2f + 2f)
                    {
                        using (var groovePen = new Pen(Color.FromArgb(_palette.IsDark ? 45 : 18, 0, 0, 0), 1f))
                        {
                            g.DrawLine(groovePen, trackRect.X + grooveInset, trackRect.Y + 1f, trackRect.Right - grooveInset, trackRect.Y + 1f);
                        }
                    }
                }
                g.DrawPath(pen, path);
            }

            float knobPad = Math.Max(2f, h * 0.12f);
            float knobDia = h - knobPad * 2f;
            float stretch = (_pressed && Enabled) ? Math.Min(4.5f, Math.Max(3f, knobDia * 0.24f)) : 0f;
            float knobW = knobDia + stretch;
            float knobX = _checked ? (trackRect.Right - knobPad - knobW) : (trackRect.X + knobPad);
            float knobY = trackRect.Y + knobPad;
            Color knobColor = Enabled ? (_palette.IsDark ? Color.FromArgb(245, 247, 246) : Color.White) : _palette.Muted;

            if (Enabled)
            {
                using (var ksPath = UiDraw.CreateRoundedRect(new RectangleF(knobX, knobY + 0.8f, knobW, knobDia), knobDia / 2f))
                using (var ksBr = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
                {
                    g.FillPath(ksBr, ksPath);
                }
            }
            using (var kPath = UiDraw.CreateRoundedRect(new RectangleF(knobX, knobY, knobW, knobDia), knobDia / 2f))
            using (var kBr = new SolidBrush(knobColor))
            using (var kPen = new Pen(Color.FromArgb(24, 0, 0, 0), 1f))
            {
                g.FillPath(kBr, kPath);
                g.DrawPath(kPen, kPath);
            }

            if (Focused && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, trackRect, h / 2f, _palette.Accent);
            }
        }
    }

    public sealed class ModernSegmented : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string[] _items = new string[0];
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;
        private int _pressedIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public string[] Items
        {
            get { return _items; }
            set
            {
                _items = value ?? new string[0];
                if (_items.Length == 0) _selectedIndex = -1;
                else if (_selectedIndex < 0 || _selectedIndex >= _items.Length) _selectedIndex = 0;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int clamped = (_items.Length == 0) ? -1 : Math.Max(0, Math.Min(_items.Length - 1, value));
                if (_selectedIndex != clamped)
                {
                    _selectedIndex = clamped;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModernSegmented()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        private int HitTestIndex(Point pt)
        {
            if (_items == null || _items.Length == 0 || Width <= 6) return -1;
            float scale = UiDraw.GetControlScale(this);
            float pad = Math.Max(2.5f, 3f * scale);
            float segW = (Width - pad * 2f) / _items.Length;
            if (segW <= 1f) return -1;
            int idx = (int)((pt.X - pad) / segW);
            if (idx < 0 || idx >= _items.Length) return -1;
            return idx;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = Enabled ? HitTestIndex(e.Location) : -1;
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverIndex != -1 || _pressedIndex != -1) { _hoverIndex = -1; _pressedIndex = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                int idx = HitTestIndex(e.Location);
                _pressedIndex = idx;
                if (idx >= 0) SelectedIndex = idx;
                else Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_pressedIndex != -1) { _pressedIndex = -1; Invalidate(); }
            base.OnMouseUp(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && _items.Length > 0)
            {
                if (e.KeyCode == Keys.Left) { SelectedIndex = Math.Max(0, _selectedIndex - 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Right) { SelectedIndex = Math.Min(_items.Length - 1, _selectedIndex + 1); e.Handled = true; }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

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
            float scale = UiDraw.GetScale(g, Font);
            float rad = 8f * scale;

            RectangleF outerRect = new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var outerPath = UiDraw.CreateRoundedRect(outerRect, rad))
            using (var trackBr = new SolidBrush(_palette.PillTrack))
            using (var trackPen = new Pen(_palette.Hairline, 1f))
            {
                g.FillPath(trackBr, outerPath);
                float recessInset = Math.Max(2f, rad * 0.65f);
                if (outerRect.Width > recessInset * 2f + 2f)
                {
                    using (var rPen = new Pen(Color.FromArgb(_palette.IsDark ? 42 : 14, 0, 0, 0), 1f))
                    {
                        g.DrawLine(rPen, outerRect.X + recessInset, outerRect.Y + 1f, outerRect.Right - recessInset, outerRect.Y + 1f);
                    }
                }
                g.DrawPath(trackPen, outerPath);
            }

            if (_items == null || _items.Length == 0) return;

            float pad = Math.Max(2.5f, 3f * scale);
            float segW = (Width - pad * 2f) / _items.Length;
            float innerH = Math.Max(4f, Height - pad * 2f);
            float innerRad = Math.Max(3f, 5.5f * scale);

            // Apple smart 1px vertical dividers between adjacent unselected segments
            using (var divPen = new Pen(Color.FromArgb(_palette.IsDark ? 95 : 135, _palette.InputBorder.R, _palette.InputBorder.G, _palette.InputBorder.B), 1f))
            {
                float divH = innerH * 0.54f;
                float divTop = pad + (innerH - divH) / 2f;
                for (int i = 1; i < _items.Length; i++)
                {
                    if (i != _selectedIndex && (i - 1) != _selectedIndex && i != _hoverIndex && (i - 1) != _hoverIndex)
                    {
                        float dx = (float)Math.Round(pad + i * segW);
                        g.DrawLine(divPen, dx, divTop, dx, divTop + divH);
                    }
                }
            }

            for (int i = 0; i < _items.Length; i++)
            {
                RectangleF segRect = new RectangleF(pad + i * segW, pad, segW, innerH);
                bool active = (i == _selectedIndex);
                bool segPressed = (_pressedIndex == i && Enabled);
                if (active)
                {
                    Color pillBg = Enabled ? (_palette.IsDark ? Color.FromArgb(43, 52, 47) : _palette.Surface) : _palette.SurfaceAlt;
                    Color pillBorder = _palette.IsDark ? Color.FromArgb(64, 77, 70) : Color.FromArgb(209, 212, 203);
                    float px0 = (float)Math.Round(segRect.X);
                    float py0 = (float)Math.Round(segRect.Y);
                    float px1 = (float)Math.Round(segRect.Right) - 1f;
                    float py1 = (float)Math.Round(segRect.Bottom) - 1f;
                    RectangleF pillRect = new RectangleF(px0, py0, Math.Max(1f, px1 - px0), Math.Max(1f, py1 - py0));
                    using (var p = UiDraw.CreateRoundedRect(pillRect, innerRad))
                    using (var br = new SolidBrush(pillBg))
                    using (var pen = new Pen(pillBorder, 1f))
                    {
                        g.FillPath(br, p);
                        g.DrawPath(pen, p);
                    }
                }
                else if (i == _hoverIndex && Enabled)
                {
                    Color hoverFill = _palette.IsDark ? Color.FromArgb(16, 255, 255, 255) : Color.FromArgb(12, 24, 27, 25);
                    using (var p = UiDraw.CreateRoundedRect(segRect, innerRad))
                    using (var br = new SolidBrush(hoverFill))
                    {
                        g.FillPath(br, p);
                    }
                }

                Color txtColor = !Enabled ? _palette.Muted : (active ? _palette.Ink : (_hoverIndex == i ? _palette.Ink : _palette.Muted));
                Font drawFont = active ? new Font(Font, FontStyle.Bold) : Font;
                try
                {
                    int textOffsetY = (active && segPressed) ? 1 : 0;
                    Rectangle tRect = new Rectangle((int)Math.Round(segRect.X), (int)Math.Round(segRect.Y) + textOffsetY, Math.Max(1, (int)Math.Round(segRect.Width)), Math.Max(1, (int)Math.Round(segRect.Height) - textOffsetY));
                    TextRenderer.DrawText(g, _items[i] ?? "", drawFont, tRect, txtColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                finally
                {
                    if (!ReferenceEquals(drawFont, Font)) drawFont.Dispose();
                }
            }

            if (Focused && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(1f, 1f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f)), Math.Max(2f, rad - 0.5f), _palette.Accent);
            }
        }
    }

    public enum ModernNavIcon
    {
        Overview,
        Perf,
        Style,
        Keys,
        Tools,
        Sync,
        Assistant,
        Diag
    }

    public sealed class ModernNavButton : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private ModernNavIcon _iconKind = ModernNavIcon.Overview;
        private bool _selected = false;
        private bool _hovered = false;
        private bool _pressed = false;

        public ModernNavIcon IconKind
        {
            get { return _iconKind; }
            set { _iconKind = value; Invalidate(); }
        }

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        public ModernNavButton()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled) { Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : _palette.SidebarBg;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float scale = UiDraw.GetScale(g, Font);
            int pressDy = (_pressed && Enabled) ? 1 : 0;
            float pillRad = 8f * scale;
            RectangleF pillRect = new RectangleF(0f, 0f, Math.Max(2f, Width - 1f), Math.Max(2f, Height - 1f));

            if (_selected)
            {
                Color capBorder = Color.FromArgb(_palette.IsDark ? 88 : 56, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B);
                using (var path = UiDraw.CreateRoundedRect(pillRect, pillRad))
                using (var br = new SolidBrush(_palette.AccentSoft))
                using (var pen = new Pen(capBorder, 1f))
                {
                    g.FillPath(br, path);
                    if (_pressed && Enabled)
                    {
                        using (var pressBr = new SolidBrush(Color.FromArgb(_palette.IsDark ? 20 : 12, 0, 0, 0)))
                        {
                            g.FillPath(pressBr, path);
                        }
                    }
                    g.DrawPath(pen, path);
                }

                float barW = Math.Max(3f, 3f * scale);
                float barX = Math.Max(4.5f, 5f * scale);
                float barH = Math.Max(12f, Math.Min(16f * scale, Height - 14f * scale));
                float barY = (Height - barH) / 2f + pressDy * 0.5f;
                using (var barPath = UiDraw.CreateRoundedRect(new RectangleF(barX, barY, barW, barH), barW / 2f))
                using (var barBr = new SolidBrush(_palette.Accent))
                {
                    g.FillPath(barBr, barPath);
                }
            }
            else if (_pressed && Enabled)
            {
                Color pressFill = _palette.IsDark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(20, 24, 27, 25);
                using (var path = UiDraw.CreateRoundedRect(pillRect, pillRad))
                using (var br = new SolidBrush(pressFill))
                {
                    g.FillPath(br, path);
                }
            }
            else if (_hovered)
            {
                Color hoverFill = _palette.IsDark ? Color.FromArgb(15, 255, 255, 255) : Color.FromArgb(11, 24, 27, 25);
                using (var path = UiDraw.CreateRoundedRect(pillRect, pillRad))
                using (var br = new SolidBrush(hoverFill))
                {
                    g.FillPath(br, path);
                }
            }

            Color fg = _selected ? _palette.AccentInk : (_hovered ? _palette.Ink : _palette.Muted);
            Color iconColor = _selected ? _palette.AccentInk : fg;

            float iconSize = 15f * scale;
            float iconX = 15f * scale;
            float iconY = (Height - iconSize) / 2f + pressDy;
            DrawNavGlyph(g, _iconKind, new RectangleF(iconX, iconY, iconSize, iconSize), iconColor, Math.Max(1.4f, 1.6f * scale));

            int textLeft = (int)Math.Round(iconX + iconSize + 9f * scale);
            Rectangle textRect = new Rectangle(textLeft, pressDy, Math.Max(10, Width - textLeft - (int)Math.Round(8f * scale)), Math.Max(1, Height - pressDy));
            Font drawFont = _selected ? new Font(Font, FontStyle.Bold) : Font;
            try
            {
                TextRenderer.DrawText(g, Text, drawFont, textRect, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
            finally
            {
                if (!ReferenceEquals(drawFont, Font)) drawFont.Dispose();
            }

            if (Focused && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(1f, 1f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f)), Math.Max(2f, pillRad - 0.5f), _palette.Accent);
            }
        }

        private static void DrawNavGlyph(Graphics g, ModernNavIcon kind, RectangleF r, Color color, float strokeW)
        {
            using (var pen = new Pen(color, strokeW))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                float u = r.Width / 16f;
                if (kind == ModernNavIcon.Overview)
                {
                    float s = 5.8f * u;
                    using (var p1 = UiDraw.CreateRoundedRect(new RectangleF(r.X + 1 * u, r.Y + 1 * u, s, s), 1.4f * u))
                    using (var p2 = UiDraw.CreateRoundedRect(new RectangleF(r.X + 9.2f * u, r.Y + 1 * u, s, s), 1.4f * u))
                    using (var p3 = UiDraw.CreateRoundedRect(new RectangleF(r.X + 1 * u, r.Y + 9.2f * u, s, s), 1.4f * u))
                    using (var p4 = UiDraw.CreateRoundedRect(new RectangleF(r.X + 9.2f * u, r.Y + 9.2f * u, s, s), 1.4f * u))
                    {
                        g.DrawPath(pen, p1); g.DrawPath(pen, p2); g.DrawPath(pen, p3); g.DrawPath(pen, p4);
                    }
                }
                else if (kind == ModernNavIcon.Perf)
                {
                    PointF[] pts = new PointF[]
                    {
                        new PointF(r.X + 9.5f * u, r.Y + 1 * u),
                        new PointF(r.X + 2.5f * u, r.Y + 9.2f * u),
                        new PointF(r.X + 8.0f * u, r.Y + 9.2f * u),
                        new PointF(r.X + 6.5f * u, r.Y + 15 * u),
                        new PointF(r.X + 13.5f * u, r.Y + 6.8f * u),
                        new PointF(r.X + 8.0f * u, r.Y + 6.8f * u)
                    };
                    g.DrawPolygon(pen, pts);
                }
                else if (kind == ModernNavIcon.Style)
                {
                    g.DrawEllipse(pen, r.X + 1.5f * u, r.Y + 1.5f * u, 13 * u, 13 * u);
                    using (var br = new SolidBrush(color))
                    {
                        float d = 2.2f * u;
                        g.FillEllipse(br, r.X + 5.0f * u, r.Y + 5.2f * u, d, d);
                        g.FillEllipse(br, r.X + 9.2f * u, r.Y + 4.8f * u, d, d);
                        g.FillEllipse(br, r.X + 10.2f * u, r.Y + 9.0f * u, d, d);
                        g.FillEllipse(br, r.X + 5.2f * u, r.Y + 9.5f * u, d, d);
                    }
                }
                else if (kind == ModernNavIcon.Keys)
                {
                    using (var kb = UiDraw.CreateRoundedRect(new RectangleF(r.X + 1.2f * u, r.Y + 3.2f * u, 13.6f * u, 9.6f * u), 1.8f * u))
                    {
                        g.DrawPath(pen, kb);
                    }
                    using (var br = new SolidBrush(color))
                    {
                        float d = 1.6f * u;
                        g.FillEllipse(br, r.X + 3.4f * u, r.Y + 5.6f * u, d, d);
                        g.FillEllipse(br, r.X + 7.2f * u, r.Y + 5.6f * u, d, d);
                        g.FillEllipse(br, r.X + 11.0f * u, r.Y + 5.6f * u, d, d);
                    }
                    g.DrawLine(pen, r.X + 4.4f * u, r.Y + 10.2f * u, r.X + 11.6f * u, r.Y + 10.2f * u);
                }
                else if (kind == ModernNavIcon.Tools)
                {
                    using (var box = UiDraw.CreateRoundedRect(new RectangleF(r.X + 1.4f * u, r.Y + 2.0f * u, 13.2f * u, 12.0f * u), 2.4f * u))
                    {
                        g.DrawPath(pen, box);
                    }
                    g.DrawLine(pen, r.X + 4.2f * u, r.Y + 5.4f * u, r.X + 7.0f * u, r.Y + 8.0f * u);
                    g.DrawLine(pen, r.X + 4.2f * u, r.Y + 10.6f * u, r.X + 7.0f * u, r.Y + 8.0f * u);
                    g.DrawLine(pen, r.X + 8.6f * u, r.Y + 10.6f * u, r.X + 11.8f * u, r.Y + 10.6f * u);
                }
                else if (kind == ModernNavIcon.Sync)
                {
                    g.DrawArc(pen, r.X + 1.5f * u, r.Y + 2 * u, 13 * u, 12 * u, 200f, 145f);
                    g.DrawArc(pen, r.X + 1.5f * u, r.Y + 2 * u, 13 * u, 12 * u, 20f, 145f);
                    g.DrawLine(pen, r.X + 12.2f * u, r.Y + 4.2f * u, r.X + 14.3f * u, r.Y + 4.5f * u);
                    g.DrawLine(pen, r.X + 13.8f * u, r.Y + 2.2f * u, r.X + 14.3f * u, r.Y + 4.5f * u);
                    g.DrawLine(pen, r.X + 1.7f * u, r.Y + 11.5f * u, r.X + 3.8f * u, r.Y + 11.8f * u);
                    g.DrawLine(pen, r.X + 1.7f * u, r.Y + 11.5f * u, r.X + 2.2f * u, r.Y + 13.8f * u);
                }
                else if (kind == ModernNavIcon.Assistant)
                {
                    PointF[] head = new PointF[]
                    {
                        new PointF(r.X + 2.4f * u, r.Y + 8.6f * u),
                        new PointF(r.X + 3.1f * u, r.Y + 1.9f * u),
                        new PointF(r.X + 6.2f * u, r.Y + 5.1f * u),
                        new PointF(r.X + 9.8f * u, r.Y + 5.1f * u),
                        new PointF(r.X + 12.9f * u, r.Y + 1.9f * u),
                        new PointF(r.X + 13.6f * u, r.Y + 8.6f * u),
                        new PointF(r.X + 8.0f * u, r.Y + 14.2f * u)
                    };
                    g.DrawPolygon(pen, head);
                    using (var noseBr = new SolidBrush(color))
                    {
                        float d = 2.1f * u;
                        g.FillEllipse(noseBr, r.X + 8.0f * u - d * 0.5f, r.Y + 10.3f * u - d * 0.5f, d, d);
                    }
                }
                else
                {
                    g.DrawLine(pen, r.X + 3 * u, r.Y + 13 * u, r.X + 12.5f * u, r.Y + 3.5f * u);
                    g.DrawEllipse(pen, r.X + 9.5f * u, r.Y + 1.5f * u, 5 * u, 5 * u);
                    g.DrawEllipse(pen, r.X + 1.5f * u, r.Y + 10.5f * u, 4 * u, 4 * u);
                }
            }
        }
    }

    public sealed class ModernPresetCard : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _title = "";
        private string _badgeText = "";
        private string _metaText = "";
        private bool _selected = false;
        private bool _hovered = false;
        private bool _showRadioIndicator = false;
        private int _lastContentBottom = 0;

        public string CardTitle { get { return _title; } set { _title = value ?? ""; Invalidate(); } }
        public string BadgeText { get { return _badgeText; } set { _badgeText = value ?? ""; Invalidate(); } }
        public string MetaText { get { return _metaText; } set { _metaText = value ?? ""; Invalidate(); } }
        public bool Selected { get { return _selected; } set { _selected = value; Invalidate(); } }
        public bool ShowRadioIndicator { get { return _showRadioIndicator; } set { _showRadioIndicator = value; Invalidate(); } }
        public int LastContentBottom { get { return _lastContentBottom; } }

        public int MeasurePreferredHeight(int cardWidth, float scale)
        {
            float s = Math.Max(1f, scale);
            int padX = (int)Math.Round(13f * s);
            int padY = (int)Math.Round(10f * s);
            int titleLeft = padX;
            if (_showRadioIndicator)
            {
                titleLeft = padX + (int)Math.Round(14f * s + 8f * s);
            }
            int titleH = (int)Math.Round(22f * s);
            using (var tFont = new Font(Font, FontStyle.Bold))
            {
                Size tSz = UiDraw.MeasureTextForControl(
                    this,
                    string.IsNullOrEmpty(_title) ? "Ag" : _title,
                    tFont,
                    new Size(Math.Max(40, cardWidth - titleLeft - padX), 200),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                if (tSz.Height + 2 > titleH) titleH = tSz.Height + 2;
            }
            int totalH = padY + titleH;
            if (!string.IsNullOrEmpty(_metaText))
            {
                int metaW = Math.Max(40, cardWidth - titleLeft - padX);
                using (var mFont = UiDraw.CreateMonoFont(Math.Max(8f, Font.Size * 0.88f), FontStyle.Regular))
                {
                    Size mSz = UiDraw.MeasureTextForControl(
                        this,
                        _metaText,
                        mFont,
                        new Size(metaW, 400),
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    totalH += (int)Math.Round(2f * s) + mSz.Height + 2;
                }
            }
            return totalH + padY;
        }

        public ModernPresetCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled) { Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : _palette.WindowBg;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float scale = UiDraw.GetScale(g, Font);

            Color bg = _selected ? _palette.AccentSoft : (_hovered ? _palette.SurfaceAlt : _palette.Surface);
            Color border = _selected ? _palette.Accent : (_hovered ? _palette.Muted : _palette.Hairline);
            float borderW = _selected ? 1.6f : 1f;

            RectangleF rect = _selected
                ? new RectangleF(1f, 1f, Math.Max(1f, Width - 3f), Math.Max(1f, Height - 3f))
                : new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var path = UiDraw.CreateRoundedRect(rect, 9f * scale))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, borderW))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            int padX = (int)Math.Round(13f * scale);
            int padY = (int)Math.Round(10f * scale);
            int titleLeft = padX;

            if (_showRadioIndicator)
            {
                float rSize = 14f * scale;
                float rY = padY + 2f * scale;
                RectangleF rRect = new RectangleF(padX, rY, rSize, rSize);
                using (var rPen = new Pen(_selected ? _palette.Accent : _palette.InputBorder, 1.5f))
                {
                    g.DrawEllipse(rPen, rRect);
                }
                if (_selected)
                {
                    float dotInset = 3.5f * scale;
                    using (var dotBr = new SolidBrush(_palette.Accent))
                    {
                        g.FillEllipse(dotBr, rRect.X + dotInset, rRect.Y + dotInset, rSize - dotInset * 2f, rSize - dotInset * 2f);
                    }
                }
                titleLeft = padX + (int)Math.Round(rSize + 8f * scale);
            }

            int badgeReserve = 0;
            if (!string.IsNullOrEmpty(_badgeText))
            {
                using (var bFont = new Font(Font.FontFamily, Font.Size * 0.85f, FontStyle.Bold))
                {
                    Size bSz = TextRenderer.MeasureText(g, _badgeText, bFont, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding);
                    int bPadX = (int)Math.Round(8f * scale);
                    int bW = bSz.Width + bPadX * 2;
                    int bH = bSz.Height + (int)Math.Round(4f * scale);
                    RectangleF bRect = new RectangleF(Width - padX - bW, padY, bW, bH);
                    badgeReserve = bW + (int)Math.Round(8f * scale);

                    Color bBg = _selected ? _palette.Accent : _palette.PillTrack;
                    Color bFg = _selected ? Color.White : _palette.Muted;
                    using (var bp = UiDraw.CreateRoundedRect(bRect, bH / 2f))
                    using (var bBr = new SolidBrush(bBg))
                    {
                        g.FillPath(bBr, bp);
                    }
                    TextRenderer.DrawText(g, _badgeText, bFont, Rectangle.Round(bRect), bFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }

            int titleH = (int)Math.Round(22f * scale);
            using (var tFont = new Font(Font, FontStyle.Bold))
            {
                int titleAvailW = Math.Max(10, Width - titleLeft - padX - badgeReserve);
                Size tSz = TextRenderer.MeasureText(g, string.IsNullOrEmpty(_title) ? "Ag" : _title, tFont, new Size(titleAvailW, 200), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                if (tSz.Height + 2 > titleH) titleH = tSz.Height + 2;
                Rectangle tRect = new Rectangle(titleLeft, padY, titleAvailW, titleH);
                TextRenderer.DrawText(g, _title, tFont, tRect, _palette.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
            _lastContentBottom = padY + titleH;

            if (!string.IsNullOrEmpty(_metaText))
            {
                using (var mFont = UiDraw.CreateMonoFont(Math.Max(8f, Font.Size * 0.88f), FontStyle.Regular))
                {
                    int metaTop = padY + titleH + (int)Math.Round(2f * scale);
                    int metaW = Math.Max(10, Width - titleLeft - padX);
                    Size mSz = TextRenderer.MeasureText(g, _metaText, mFont, new Size(metaW, 400), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    Rectangle mRect = new Rectangle(titleLeft, metaTop, metaW, Math.Max(12, Height - metaTop - padY + 2));
                    TextRenderer.DrawText(g, _metaText, mFont, mRect, _palette.Muted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    _lastContentBottom = metaTop + mSz.Height;
                }
            }

            if (Focused && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(2.5f, 2.5f, Math.Max(2f, Width - 6f), Math.Max(2f, Height - 6f)), 7.5f * scale, _palette.Accent);
            }
        }
    }

    public sealed class ModernSlider : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private int _min = 0;
        private int _max = 10;
        private int _value = 5;
        private int _step = 1;
        private string _suffix = "";
        private int _readoutWidth = 48;
        private bool _dragging = false;
        private bool _hovered = false;

        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return _min; }
            set { _min = value; if (_max < _min) _max = _min; Value = _value; Invalidate(); }
        }

        public int Maximum
        {
            get { return _max; }
            set { _max = Math.Max(_min, value); Value = _value; Invalidate(); }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if (_value != clamped)
                {
                    _value = clamped;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public int Step
        {
            get { return _step; }
            set { _step = Math.Max(1, value); Invalidate(); }
        }

        public string ValueSuffix
        {
            get { return _suffix; }
            set { _suffix = value ?? ""; Invalidate(); }
        }

        public int ReadoutWidth
        {
            get { return _readoutWidth; }
            set { _readoutWidth = Math.Max(28, value); Invalidate(); }
        }

        public ModernSlider()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        private RectangleF GetTrackGeometry(float scale, out float knobDia)
        {
            knobDia = 15f * scale;
            float rWidth = _readoutWidth * scale;
            float padLeft = knobDia / 2f + 2f;
            float trackW = Math.Max(24f, Width - rWidth - padLeft - knobDia / 2f - 4f);
            float trackH = Math.Max(4f, 5f * scale);
            return new RectangleF(padLeft, (Height - trackH) / 2f, trackW, trackH);
        }

        private void UpdateValueFromX(int mouseX)
        {
            float scale = UiDraw.GetControlScale(this);
            float knobDia;
            RectangleF tr = GetTrackGeometry(scale, out knobDia);
            if (tr.Width <= 1f || _max == _min) return;
            float ratio = (mouseX - tr.X) / tr.Width;
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            int raw = _min + (int)Math.Round(ratio * (_max - _min));
            int next = (_step <= 1) ? raw : (_min + (int)Math.Round((raw - _min) / (double)_step) * _step);
            Value = next;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                _dragging = true;
                UpdateValueFromX(e.X);
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && Enabled) UpdateValueFromX(e.X);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            Invalidate();
            base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                Invalidate();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Home || keyData == Keys.End) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled)
            {
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value = _value - _step; e.Handled = true; }
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value = _value + _step; e.Handled = true; }
                else if (e.KeyCode == Keys.Home) { Value = _min; e.Handled = true; }
                else if (e.KeyCode == Keys.End) { Value = _max; e.Handled = true; }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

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
            float scale = UiDraw.GetScale(g, Font);
            float knobDia;
            RectangleF tr = GetTrackGeometry(scale, out knobDia);

            using (var p = UiDraw.CreateRoundedRect(tr, tr.Height / 2f))
            using (var br = new SolidBrush(_palette.PillTrack))
            {
                g.FillPath(br, p);
            }

            float ratio = (_max > _min) ? (float)(_value - _min) / (_max - _min) : 0f;
            float fillW = Math.Max(0f, tr.Width * ratio);
            if (fillW > 1f)
            {
                using (var fp = UiDraw.CreateRoundedRect(new RectangleF(tr.X, tr.Y, fillW, tr.Height), tr.Height / 2f))
                using (var fBr = new SolidBrush(Enabled ? _palette.Accent : _palette.Muted))
                {
                    g.FillPath(fBr, fp);
                }
            }

            float cx = tr.X + fillW;
            float cy = Height / 2f;
            float kx = cx - knobDia / 2f;
            float ky = cy - knobDia / 2f;
            Color rimColor = Enabled ? ((_hovered || _dragging) ? _palette.AccentHover : _palette.Accent) : _palette.Muted;
            using (var kFill = new SolidBrush(Enabled ? Color.White : _palette.SurfaceAlt))
            using (var kPen = new Pen(rimColor, Math.Max(1.8f, 2f * scale)))
            {
                g.FillEllipse(kFill, kx, ky, knobDia, knobDia);
                g.DrawEllipse(kPen, kx, ky, knobDia, knobDia);
            }

            string txt = _value.ToString() + _suffix;
            using (var mFont = UiDraw.CreateMonoFont(Math.Max(8.5f, Font.Size * 0.94f), FontStyle.Bold))
            {
                Rectangle rRect = new Rectangle((int)Math.Ceiling(tr.Right + knobDia / 2f + 2f), 0, (int)Math.Floor(_readoutWidth * scale), Height);
                TextRenderer.DrawText(g, txt, mFont, rRect, Enabled ? _palette.Ink : _palette.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            if (Focused && ShowFocusCues)
            {
                using (var fPen = new Pen(_palette.Accent, 1f))
                {
                    fPen.DashStyle = DashStyle.Dot;
                    g.DrawRectangle(fPen, 0, 0, Width - 1, Height - 1);
                }
            }
        }
    }

    public sealed class ModernInputBox : Panel, IThemeable, IDpiScalable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private readonly TextBox _tb;
        private readonly Label _placeholderLbl;
        private string _placeholderText = "";
        private bool _focused = false;

        public TextBox InnerTextBox { get { return _tb; } }

        public new event EventHandler TextChanged;

        public override string Text
        {
            get { return _tb.Text; }
            set { _tb.Text = value ?? ""; UpdatePlaceholderVisibility(); }
        }

        public bool UseSystemPasswordChar
        {
            get { return _tb.UseSystemPasswordChar; }
            set { _tb.UseSystemPasswordChar = value; }
        }

        public bool ReadOnly
        {
            get { return _tb.ReadOnly; }
            set { _tb.ReadOnly = value; ApplyTheme(_palette); }
        }

        public string PlaceholderText
        {
            get { return _placeholderText; }
            set { _placeholderText = value ?? ""; _placeholderLbl.Text = _placeholderText; UpdatePlaceholderVisibility(); }
        }

        public ModernInputBox()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.IBeam;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);

            _tb = new TextBox
            {
                AutoSize = false,
                BorderStyle = BorderStyle.None,
                Margin = new Padding(0)
            };
            _tb.TextChanged += delegate
            {
                UpdatePlaceholderVisibility();
                if (TextChanged != null) TextChanged(this, EventArgs.Empty);
            };
            _tb.GotFocus += delegate
            {
                _focused = true;
                UpdatePlaceholderVisibility();
                Invalidate();
            };
            _tb.LostFocus += delegate
            {
                _focused = false;
                UpdatePlaceholderVisibility();
                Invalidate();
                OnLeave(EventArgs.Empty);
            };

            _placeholderLbl = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.IBeam,
                Visible = false
            };
            _placeholderLbl.Click += delegate { FocusInput(); };
            _placeholderLbl.MouseDown += delegate { FocusInput(); };

            Controls.Add(_tb);
            Controls.Add(_placeholderLbl);
            _placeholderLbl.BringToFront();

            Size = new Size(200, 30);
            ApplyTheme(ThemePalette.Light);
            UpdatePlaceholderVisibility();
        }

        public void FocusInput()
        {
            if (!Enabled) return;
            _focused = true;
            UpdatePlaceholderVisibility();
            _tb.Focus();
        }

        private void UpdatePlaceholderVisibility()
        {
            bool showPh = !string.IsNullOrEmpty(_placeholderText) && string.IsNullOrEmpty(_tb.Text) && !_focused;
            _placeholderLbl.Visible = showPh;
            _tb.Visible = !showPh;
            _tb.TabStop = !showPh;
            TabStop = showPh;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Color bg = Enabled ? _palette.InputBg : _palette.SurfaceAlt;
            BackColor = bg;
            _tb.BackColor = bg;
            _tb.ForeColor = Enabled ? _palette.Ink : _palette.Muted;
            _placeholderLbl.BackColor = bg;
            _placeholderLbl.ForeColor = _palette.Muted;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _tb.Enabled = Enabled;
            ApplyTheme(_palette);
        }

        public void ResetDpiScale()
        {
            LayoutInner();
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LayoutInner();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            _tb.Font = Font;
            _placeholderLbl.Font = Font;
            LayoutInner();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            LayoutInner();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            FocusInput();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) FocusInput();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            FocusInput();
        }

        private void LayoutInner()
        {
            float scale = UiDraw.GetControlScale(this);
            int padX = (int)Math.Round(10f * scale);
            int measuredH = UiDraw.MeasureTextForControl(this, "Ag中文Py", Font, new Size(400, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
            int minTbH = Math.Max(measuredH + 2, _tb.PreferredHeight + 2);
            int maxTbH = Math.Max(14, Height - 4);
            int tbH = Math.Min(maxTbH, Math.Max(16, minTbH));
            int y = Math.Max(2, (Height - tbH) / 2);
            int w = Math.Max(10, Width - padX * 2);
            _tb.AutoSize = false;
            _tb.Bounds = new Rectangle(padX, y, w, tbH);
            _placeholderLbl.Bounds = new Rectangle(padX, 2, w, Math.Max(14, Height - 4));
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
            float scale = UiDraw.GetScale(g, Font);
            Color bg = Enabled ? _palette.InputBg : _palette.SurfaceAlt;
            Color border = _focused && Enabled ? _palette.Accent : _palette.InputBorder;
            float bw = (_focused && Enabled) ? 1.5f : 1f;

            RectangleF r = (_focused && Enabled)
                ? new RectangleF(1f, 1f, Math.Max(1f, Width - 3f), Math.Max(1f, Height - 3f))
                : new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var path = UiDraw.CreateRoundedRect(r, 7f * scale))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, bw))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }
        }
    }

    public sealed class ModernProgressBar : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private int _minimum = 0;
        private int _maximum = 100;
        private int _value = 0;

        public int Minimum { get { return _minimum; } set { _minimum = value; Invalidate(); } }
        public int Maximum { get { return _maximum; } set { _maximum = Math.Max(_minimum + 1, value); Invalidate(); } }
        public int Value
        {
            get { return _value; }
            set { _value = Math.Max(_minimum, Math.Min(_maximum, value)); Invalidate(); }
        }

        public ModernProgressBar()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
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
            RectangleF tr = new RectangleF(0f, 0f, Math.Max(2f, Width - 1f), Math.Max(2f, Height - 1f));
            float rad = tr.Height / 2f;
            using (var tp = UiDraw.CreateRoundedRect(tr, rad))
            using (var tBr = new SolidBrush(_palette.PillTrack))
            {
                g.FillPath(tBr, tp);
            }
            float pct = (float)(_value - _minimum) / (_maximum - _minimum);
            float fw = tr.Width * pct;
            if (fw > 1f)
            {
                using (var fp = UiDraw.CreateRoundedRect(new RectangleF(tr.X, tr.Y, fw, tr.Height), rad))
                using (var fBr = new SolidBrush(_palette.Accent))
                {
                    g.FillPath(fBr, fp);
                }
            }
        }
    }

    public sealed class ModernToast : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private readonly Timer _timer;
        private string _message = "";
        private bool _isError = false;

        public ModernToast()
        {
            DoubleBuffered = true;
            Visible = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _timer = new Timer();
            _timer.Interval = 2600;
            _timer.Tick += delegate
            {
                _timer.Stop();
                Visible = false;
            };
        }

        public void ShowToast(string message, bool isError, int durationMs)
        {
            _message = message ?? "";
            _isError = isError;
            _timer.Stop();
            _timer.Interval = Math.Max(800, durationMs);
            Control scaleHost = Parent ?? (Control)this;
            float scale = UiDraw.GetControlScale(scaleHost);
            Size sz = UiDraw.MeasureTextForControl(scaleHost, _message, Font, new Size(2000, 200), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int maxW = Parent != null ? Math.Max(180, Parent.ClientSize.Width - (int)Math.Round(40f * scale)) : (int)Math.Round(440f * scale);
            Width = Math.Min(maxW, sz.Width + (int)Math.Round(46f * scale));
            Height = Math.Max((int)Math.Round(36f * scale), sz.Height + (int)Math.Round(14f * scale));
            Reposition();
            Visible = true;
            BringToFront();
            Invalidate();
            _timer.Start();
        }

        public void Reposition()
        {
            if (Parent == null) return;
            float scale = UiDraw.GetControlScale(Parent);
            int marginX = (int)Math.Round(18f * scale);
            int bottomOffset = (int)Math.Round(64f * scale);
            Location = new Point(Math.Max(8, Parent.ClientSize.Width - Width - marginX), Math.Max(8, Parent.ClientSize.Height - Height - bottomOffset));
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            BackColor = _palette.WindowBg;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : _palette.WindowBg;
            e.Graphics.Clear(parentBg);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnClick(EventArgs e)
        {
            _timer.Stop();
            Visible = false;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float scale = UiDraw.GetScale(g, Font);

            Color bg = _isError ? _palette.Danger : _palette.ToastBg;
            Color fg = _isError ? Color.White : _palette.ToastFg;
            Color accentBadge = _isError ? Color.White : _palette.StatusGreen;

            using (var path = UiDraw.CreateRoundedRect(new RectangleF(0f, 0f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f)), 8f * scale))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(_isError ? _palette.DangerBorder : _palette.Hairline, 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            float dotD = 8f * scale;
            float dotX = 14f * scale;
            float dotY = (Height - dotD) / 2f;
            using (var dBr = new SolidBrush(accentBadge))
            {
                g.FillEllipse(dBr, dotX, dotY, dotD, dotD);
            }

            int textX = (int)Math.Round(dotX + dotD + 10f * scale);
            Rectangle textRect = new Rectangle(textX, 0, Math.Max(10, Width - textX - (int)Math.Round(12f * scale)), Height);
            TextRenderer.DrawText(g, _message, Font, textRect, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}
