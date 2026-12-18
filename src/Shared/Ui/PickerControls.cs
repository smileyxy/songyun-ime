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
    internal sealed class ModernMenuRenderer : ToolStripProfessionalRenderer
    {
        private ThemePalette _palette = ThemePalette.Light;
        public ModernMenuRenderer(ThemePalette palette) : base(new ModernMenuColorTable(palette))
        {
            _palette = palette ?? ThemePalette.Light;
        }
        public void SetPalette(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var br = new SolidBrush(_palette.Surface))
            {
                e.Graphics.FillRectangle(br, e.AffectedBounds);
            }
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(_palette.Hairline, 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            }
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(3, 1, Math.Max(1, e.Item.Width - 6), Math.Max(1, e.Item.Height - 2));
            if (e.Item.Selected)
            {
                using (var br = new SolidBrush(_palette.AccentSoft))
                {
                    e.Graphics.FillRectangle(br, r);
                }
            }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? _palette.AccentInk : _palette.Ink;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using (var pen = new Pen(_palette.Accent, 2f))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = e.ImageRectangle;
                e.Graphics.DrawLine(pen, r.X + 2, r.Y + r.Height / 2, r.X + r.Width / 2 - 1, r.Bottom - 3);
                e.Graphics.DrawLine(pen, r.X + r.Width / 2 - 1, r.Bottom - 3, r.Right - 2, r.Y + 3);
            }
        }
    }

    internal sealed class ModernMenuColorTable : ProfessionalColorTable
    {
        private readonly ThemePalette _p;
        public ModernMenuColorTable(ThemePalette p) { _p = p ?? ThemePalette.Light; }
        public override Color MenuBorder { get { return _p.Hairline; } }
        public override Color MenuItemBorder { get { return _p.AccentSoft; } }
        public override Color MenuItemSelected { get { return _p.AccentSoft; } }
        public override Color ToolStripDropDownBackground { get { return _p.Surface; } }
        public override Color ImageMarginGradientBegin { get { return _p.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return _p.Surface; } }
        public override Color ImageMarginGradientEnd { get { return _p.Surface; } }
    }

    public sealed class ModernSelect : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private readonly List<string> _items = new List<string>();
        private int _selectedIndex = -1;
        private bool _hovered = false;
        private bool _pressed = false;
        private ContextMenuStrip _menu;

        public event EventHandler SelectedIndexChanged;

        public List<string> Items { get { return _items; } }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int next = (_items.Count == 0) ? -1 : Math.Max(0, Math.Min(_items.Count - 1, value));
                if (_selectedIndex != next)
                {
                    _selectedIndex = next;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public string SelectedItem
        {
            get { return (_selectedIndex >= 0 && _selectedIndex < _items.Count) ? _items[_selectedIndex] : ""; }
        }

        public ModernSelect()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void AddRange(object[] items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
            {
                _items.Add(items[i] != null ? items[i].ToString() : "");
            }
            if (_selectedIndex < 0 && _items.Count > 0) _selectedIndex = 0;
            Invalidate();
        }

        public void ClearItems()
        {
            _items.Clear();
            _selectedIndex = -1;
            if (_menu != null) { try { _menu.Dispose(); } catch { } _menu = null; }
            Invalidate();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _menu != null)
            {
                try { _menu.Dispose(); } catch { }
                _menu = null;
            }
            base.Dispose(disposing);
        }

        private void OpenMenu()
        {
            if (!Enabled || _items.Count == 0) return;
            if (_menu != null) { try { _menu.Dispose(); } catch { } _menu = null; }
            _menu = new ContextMenuStrip();
            _menu.Renderer = new ModernMenuRenderer(_palette);
            _menu.Font = Font;
            _menu.MinimumSize = new Size(Width, 10);

            for (int i = 0; i < _items.Count; i++)
            {
                int captured = i;
                var mi = new ToolStripMenuItem(_items[i]);
                mi.Checked = (i == _selectedIndex);
                mi.Click += delegate { SelectedIndex = captured; };
                _menu.Items.Add(mi);
            }
            _menu.Show(this, new Point(0, Height + 2));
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
            if (_pressed) { _pressed = false; Invalidate(); }
            base.OnMouseUp(e);
        }
        protected override void OnClick(EventArgs e) { Focus(); OpenMenu(); base.OnClick(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && _items.Count > 0)
            {
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OpenMenu(); e.Handled = true; }
                else if (e.KeyCode == Keys.Up) { SelectedIndex = Math.Max(0, _selectedIndex - 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { SelectedIndex = Math.Min(_items.Count - 1, _selectedIndex + 1); e.Handled = true; }
            }
            base.OnKeyDown(e);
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
            float scale = UiDraw.GetScale(g, Font);

            int pressDy = (_pressed && Enabled) ? 1 : 0;
            Color bg = !Enabled ? _palette.SurfaceAlt : (_pressed ? _palette.PillTrack : (_hovered ? _palette.SurfaceAlt : _palette.InputBg));
            Color border = (Focused && Enabled) ? _palette.Accent : _palette.InputBorder;
            float bw = (Focused && Enabled) ? 1.4f : 1f;
            float rad = 7.5f * scale;

            RectangleF rect = (Focused && Enabled)
                ? new RectangleF(1f, 1f, Math.Max(1f, Width - 3f), Math.Max(1f, Height - 3f))
                : new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var path = UiDraw.CreateRoundedRect(rect, rad))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, bw))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            if (Focused && Enabled && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(1f, 1f, Math.Max(2f, Width - 3f), Math.Max(2f, Height - 3f)), Math.Max(2f, rad - 1f), _palette.Accent);
            }

            int padX = (int)Math.Round(10f * scale);
            int arrowZone = (int)Math.Round(24f * scale);
            Rectangle textRect = new Rectangle(padX, pressDy, Math.Max(10, Width - padX - arrowZone), Math.Max(1, Height - pressDy));
            TextRenderer.DrawText(g, SelectedItem, Font, textRect, Enabled ? _palette.Ink : _palette.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            float cx = Width - (arrowZone / 2f) - 2f * scale;
            float cy = Height / 2f + pressDy;
            float cw = 4f * scale;
            float ch = 2.5f * scale;
            using (var cPen = new Pen(_palette.Muted, Math.Max(1.3f, 1.5f * scale)))
            {
                cPen.StartCap = LineCap.Round;
                cPen.EndCap = LineCap.Round;
                cPen.LineJoin = LineJoin.Round;
                g.DrawLines(cPen, new PointF[]
                {
                    new PointF(cx - cw, cy - ch * 0.6f),
                    new PointF(cx, cy + ch * 0.9f),
                    new PointF(cx + cw, cy - ch * 0.6f)
                });
            }
        }
    }

    public sealed class ModernTimePicker : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private int _hour = 21;
        private int _minute = 0;
        private bool _editMinutes = false;
        private int _pendingFirstDigit = -1;
        private int _hoverZone = 0; // 1=up, 2=down

        public event EventHandler TimeChanged;

        public string TimeHHmm
        {
            get { return string.Format("{0:D2}:{1:D2}", _hour, _minute); }
            set
            {
                string safe = InstalledState.SanitizeTimeHHmm(value, "21:00");
                string[] parts = safe.Split(':');
                int h = 21, m = 0;
                if (parts.Length == 2)
                {
                    int.TryParse(parts[0], out h);
                    int.TryParse(parts[1], out m);
                }
                if (_hour != h || _minute != m)
                {
                    _hour = h;
                    _minute = m;
                    _pendingFirstDigit = -1;
                    Invalidate();
                    if (TimeChanged != null) TimeChanged(this, EventArgs.Empty);
                }
                else
                {
                    _pendingFirstDigit = -1;
                }
            }
        }

        public ModernTimePicker()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            Size = new Size(92, 30);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        private void StepValue(int delta)
        {
            if (!Enabled) return;
            _pendingFirstDigit = -1;
            if (_editMinutes)
            {
                _minute = (_minute + delta + 60) % 60;
            }
            else
            {
                _hour = (_hour + delta + 24) % 24;
            }
            Invalidate();
            if (TimeChanged != null) TimeChanged(this, EventArgs.Empty);
        }

        private int HitStepper(Point pt)
        {
            float scale = UiDraw.GetScale(null, Font);
            int btnW = (int)Math.Round(22f * scale);
            if (pt.X < Width - btnW) return 0;
            return pt.Y < Height / 2 ? 1 : 2;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = Enabled ? HitStepper(e.Location) : 0;
            if (z != _hoverZone) { _hoverZone = z; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverZone != 0) { _hoverZone = 0; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                int z = HitStepper(e.Location);
                if (z == 1) StepValue(1);
                else if (z == 2) StepValue(-1);
                else
                {
                    float scale = UiDraw.GetScale(null, Font);
                    int btnW = (int)Math.Round(22f * scale);
                    int textMid = (Width - btnW) / 2;
                    _editMinutes = (e.X >= textMid);
                    _pendingFirstDigit = -1;
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Enabled) StepValue(e.Delta > 0 ? 1 : -1);
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled)
            {
                if (e.KeyCode == Keys.Up) { StepValue(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { StepValue(-1); e.Handled = true; }
                else if (e.KeyCode == Keys.Left) { _editMinutes = false; _pendingFirstDigit = -1; Invalidate(); e.Handled = true; }
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Oem1)
                {
                    _editMinutes = true;
                    _pendingFirstDigit = -1;
                    Invalidate();
                    e.Handled = true;
                    if (e.KeyCode == Keys.Oem1) e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Back)
                {
                    _pendingFirstDigit = -1;
                    bool ch = false;
                    if (_editMinutes) { ch = (_minute != 0); _minute = 0; }
                    else { ch = (_hour != 0); _hour = 0; }
                    Invalidate();
                    if (ch && TimeChanged != null) TimeChanged(this, EventArgs.Empty);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else
                {
                    int digit = -1;
                    if (e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D9 && !e.Shift && !e.Control && !e.Alt)
                    {
                        digit = (int)(e.KeyCode - Keys.D0);
                    }
                    else if (e.KeyCode >= Keys.NumPad0 && e.KeyCode <= Keys.NumPad9 && !e.Control && !e.Alt)
                    {
                        digit = (int)(e.KeyCode - Keys.NumPad0);
                    }

                    if (digit >= 0)
                    {
                        int oldH = _hour;
                        int oldM = _minute;
                        if (!_editMinutes)
                        {
                            if (_pendingFirstDigit < 0)
                            {
                                if (digit >= 3)
                                {
                                    _hour = digit;
                                    _editMinutes = true;
                                    _pendingFirstDigit = -1;
                                }
                                else
                                {
                                    _hour = digit;
                                    _pendingFirstDigit = digit;
                                }
                            }
                            else
                            {
                                _hour = Math.Min(23, _pendingFirstDigit * 10 + digit);
                                _pendingFirstDigit = -1;
                                _editMinutes = true;
                            }
                        }
                        else
                        {
                            if (_pendingFirstDigit < 0)
                            {
                                if (digit >= 6)
                                {
                                    _minute = digit;
                                    _pendingFirstDigit = -1;
                                }
                                else
                                {
                                    _minute = digit;
                                    _pendingFirstDigit = digit;
                                }
                            }
                            else
                            {
                                _minute = Math.Min(59, _pendingFirstDigit * 10 + digit);
                                _pendingFirstDigit = -1;
                            }
                        }
                        Invalidate();
                        if ((_hour != oldH || _minute != oldM) && TimeChanged != null)
                        {
                            TimeChanged(this, EventArgs.Empty);
                        }
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { _pendingFirstDigit = -1; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { _pendingFirstDigit = -1; Invalidate(); base.OnLostFocus(e); }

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

            Color bg = Enabled ? _palette.InputBg : _palette.SurfaceAlt;
            Color border = (Focused && Enabled) ? _palette.Accent : _palette.InputBorder;
            float bw = (Focused && Enabled) ? 1.4f : 1f;

            RectangleF rect = (Focused && Enabled)
                ? new RectangleF(1f, 1f, Math.Max(1f, Width - 3f), Math.Max(1f, Height - 3f))
                : new RectangleF(0f, 0f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var path = UiDraw.CreateRoundedRect(rect, 7f * scale))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, bw))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            int btnW = (int)Math.Round(22f * scale);
            int textAreaW = Math.Max(20, Width - btnW);
            int halfH = Height / 2;

            if (Focused && Enabled)
            {
                int hlW = Math.Max(16, textAreaW / 2 - (int)Math.Round(4f * scale));
                int hlX = _editMinutes ? (textAreaW / 2 + (int)Math.Round(2f * scale)) : (int)Math.Round(4f * scale);
                using (var hlPath = UiDraw.CreateRoundedRect(new RectangleF(hlX, 4f * scale, hlW, Height - 8f * scale), 4f * scale))
                using (var hlBr = new SolidBrush(_palette.AccentSoft))
                {
                    g.FillPath(hlBr, hlPath);
                }
            }

            using (var mFont = UiDraw.CreateMonoFont(Math.Max(9f, Font.Size * 1.0f), FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g,
                    TimeHHmm,
                    mFont,
                    new Rectangle(0, 0, textAreaW, Height),
                    Enabled ? _palette.Ink : _palette.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            // Divider & Up/Down Arrows
            int divX = Width - btnW;
            using (var dPen = new Pen(_palette.Hairline, 1f))
            {
                g.DrawLine(dPen, divX, 4, divX, Height - 5);
                g.DrawLine(dPen, divX, halfH, Width - 3, halfH);
            }

            if (_hoverZone == 1 && Enabled)
            {
                using (var hb = new SolidBrush(_palette.SurfaceAlt)) { g.FillRectangle(hb, divX + 1, 2, btnW - 3, halfH - 2); }
            }
            else if (_hoverZone == 2 && Enabled)
            {
                using (var hb = new SolidBrush(_palette.SurfaceAlt)) { g.FillRectangle(hb, divX + 1, halfH + 1, btnW - 3, Height - halfH - 3); }
            }

            float ax = divX + btnW / 2f;
            float ay1 = halfH * 0.55f;
            float ay2 = halfH + (Height - halfH) * 0.45f;
            float aw = 3.2f * scale;
            float ah = 2.2f * scale;
            using (var aPen = new Pen(Enabled ? _palette.Muted : _palette.Hairline, Math.Max(1.2f, 1.4f * scale)))
            {
                aPen.StartCap = LineCap.Round; aPen.EndCap = LineCap.Round; aPen.LineJoin = LineJoin.Round;
                g.DrawLines(aPen, new PointF[] { new PointF(ax - aw, ay1 + ah), new PointF(ax, ay1 - ah * 0.6f), new PointF(ax + aw, ay1 + ah) });
                g.DrawLines(aPen, new PointF[] { new PointF(ax - aw, ay2 - ah), new PointF(ax, ay2 + ah * 0.6f), new PointF(ax + aw, ay2 - ah) });
            }
        }
    }


    public sealed class ModernAppChip : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _exeName = "";
        private bool _hovered = false;
        private bool _closeHovered = false;
        private Rectangle _closeRect;

        public event EventHandler RemoveClicked;

        public string ExeName
        {
            get { return _exeName; }
            set { _exeName = value ?? ""; UpdateSize(); Invalidate(); }
        }

        public ModernAppChip()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Default;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        public Size MeasurePreferredSize(float scale)
        {
            using (var mf = UiDraw.CreateMonoFont(Math.Max(8.5f, Font.Size * 0.92f), FontStyle.Regular))
            {
                Size sz = TextRenderer.MeasureText(string.IsNullOrEmpty(_exeName) ? "app.exe" : _exeName, mf, new Size(400, 40), TextFormatFlags.NoPadding);
                int h = (int)Math.Round(28f * scale);
                int w = sz.Width + (int)Math.Round(36f * scale);
                return new Size(Math.Max((int)Math.Round(72f * scale), w), h);
            }
        }

        public void UpdateSize()
        {
            float scale = UiDraw.GetScale(null, Font);
            Size = MeasurePreferredSize(scale);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            UpdateSize();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool ch = _closeRect.Contains(e.Location);
            if (ch != _closeHovered || !_hovered)
            {
                _hovered = true;
                _closeHovered = ch;
                Cursor = ch ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _closeHovered = false;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left && _closeRect.Contains(e.Location))
            {
                if (RemoveClicked != null) RemoveClicked(this, EventArgs.Empty);
                return;
            }
            base.OnMouseUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back || e.KeyCode == Keys.Space))
            {
                e.Handled = true;
                if (RemoveClicked != null) RemoveClicked(this, EventArgs.Empty);
            }
            base.OnKeyDown(e);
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
            float scale = UiDraw.GetScale(g, Font);

            Color bg = _closeHovered ? _palette.DangerSoft : _palette.SurfaceAlt;
            Color border = _closeHovered ? _palette.DangerBorder : (_hovered ? _palette.Muted : _palette.Hairline);
            using (var path = UiDraw.CreateRoundedRect(new RectangleF(0f, 0f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f)), (Height - 2f) / 2f))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            int padLeft = (int)Math.Round(10f * scale);
            int btnSz = (int)Math.Round(18f * scale);
            _closeRect = new Rectangle(Width - btnSz - (int)Math.Round(5f * scale), (Height - btnSz) / 2, btnSz, btnSz);

            Rectangle textRect = new Rectangle(padLeft, 0, Math.Max(10, _closeRect.Left - padLeft - (int)Math.Round(4f * scale)), Height);
            using (var mf = UiDraw.CreateMonoFont(Math.Max(8.5f, Font.Size * 0.92f), FontStyle.Regular))
            {
                TextRenderer.DrawText(g, _exeName, mf, textRect, _palette.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }

            Color xFg = _closeHovered ? _palette.Danger : _palette.Muted;
            using (var xPen = new Pen(xFg, Math.Max(1.4f, 1.5f * scale)))
            {
                xPen.StartCap = LineCap.Round;
                xPen.EndCap = LineCap.Round;
                float m = 5.2f * scale;
                g.DrawLine(xPen, _closeRect.Left + m, _closeRect.Top + m, _closeRect.Right - m, _closeRect.Bottom - m);
                g.DrawLine(xPen, _closeRect.Right - m, _closeRect.Top + m, _closeRect.Left + m, _closeRect.Bottom - m);
            }
        }
    }
}
