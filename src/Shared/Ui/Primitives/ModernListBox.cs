// Reusable custom-drawn rounded listbox with slim scrollbar, hover/selected pills, and keyboard navigation.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public sealed class ModernListItem
    {
        public string PrimaryText;
        public string SecondaryText;
        public bool PrimaryMonospace;
        public object Tag;
    }

    public sealed class ModernListBox : Control, IThemeable, IDpiScalable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private readonly List<ModernListItem> _items = new List<ModernListItem>();
        private int _selectedIndex = -1;
        private int _hoverIndex = -1;
        private int _scrollY = 0;
        private int _itemHeight = 34;
        private int _primaryColumnWidth = 156;
        private string _emptyText = "暂无可选项";
        private bool _draggingThumb = false;
        private int _dragStartY = 0;
        private int _dragStartScrollY = 0;
        private float _cachedScale = 0f;
        private Font _boldFont;
        private Font _monoBoldFont;
        private float _monoFontPt = -1f;

        public event EventHandler SelectedIndexChanged;
        public event EventHandler ItemActivated;

        public int ItemHeight
        {
            get { return _itemHeight; }
            set
            {
                _itemHeight = Math.Max(22, value);
                ClampScroll();
                Invalidate();
            }
        }

        public int PrimaryColumnWidth
        {
            get { return _primaryColumnWidth; }
            set
            {
                _primaryColumnWidth = Math.Max(48, value);
                Invalidate();
            }
        }

        public string EmptyText
        {
            get { return _emptyText; }
            set
            {
                _emptyText = value ?? "";
                Invalidate();
            }
        }

        public int Count
        {
            get { return _items.Count; }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set { SetSelectedIndex(value, true); }
        }

        public ModernListItem SelectedItem
        {
            get
            {
                if (_selectedIndex < 0 || _selectedIndex >= _items.Count) return null;
                return _items[_selectedIndex];
            }
        }

        public int ScrollY
        {
            get { return _scrollY; }
            set
            {
                int maxScroll = MaxScrollY;
                int clamped = Math.Max(0, Math.Min(maxScroll, value));
                if (clamped != _scrollY)
                {
                    _scrollY = clamped;
                    Invalidate();
                }
            }
        }

        public int MaxScrollY
        {
            get
            {
                float s = GetCachedScale();
                int padY = GetOuterPad(s);
                int viewportH = Math.Max(1, Height - padY * 2);
                int contentH = GetContentHeight(s);
                return Math.Max(0, contentH - viewportH);
            }
        }

        public ModernListBox()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.Selectable,
                true);
            RebuildFonts();
            ApplyTheme(ThemePalette.Light);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            BackColor = _palette.Surface;
            ForeColor = _palette.Ink;
            Invalidate();
        }

        public void SetItems(IList<ModernListItem> items)
        {
            _items.Clear();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null) _items.Add(items[i]);
                }
            }
            _hoverIndex = -1;
            int prev = _selectedIndex;
            if (_items.Count == 0)
            {
                _selectedIndex = -1;
            }
            else if (_selectedIndex >= _items.Count)
            {
                _selectedIndex = _items.Count - 1;
            }
            ClampScroll();
            Invalidate();
            if (prev != _selectedIndex && SelectedIndexChanged != null)
            {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public void ClearItems()
        {
            _items.Clear();
            _hoverIndex = -1;
            _scrollY = 0;
            bool changed = (_selectedIndex != -1);
            _selectedIndex = -1;
            Invalidate();
            if (changed && SelectedIndexChanged != null)
            {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public void EnsureVisible(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            float s = GetCachedScale();
            int padY = GetOuterPad(s);
            int pitch = GetRowPitch(s);
            int rowH = GetRowHeight(s);
            int viewportH = Math.Max(1, Height - padY * 2);
            int itemTop = index * pitch;
            int itemBot = itemTop + rowH;
            if (itemTop < _scrollY)
            {
                _scrollY = itemTop;
                ClampScroll();
                Invalidate();
            }
            else if (itemBot > _scrollY + viewportH)
            {
                _scrollY = itemBot - viewportH;
                ClampScroll();
                Invalidate();
            }
        }

        private void SetSelectedIndex(int index, bool ensureVisible)
        {
            int clamped = (_items.Count == 0) ? -1 : Math.Max(-1, Math.Min(_items.Count - 1, index));
            bool changed = (clamped != _selectedIndex);
            _selectedIndex = clamped;
            if (ensureVisible && _selectedIndex >= 0)
            {
                EnsureVisible(_selectedIndex);
            }
            if (changed || ensureVisible)
            {
                Invalidate();
            }
            if (changed && SelectedIndexChanged != null)
            {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _cachedScale = 0f;
            ClampScroll();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            _cachedScale = 0f;
            RebuildFonts();
            ClampScroll();
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ClampScroll();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        private void RebuildFonts()
        {
            if (_boldFont != null) { try { _boldFont.Dispose(); } catch { } _boldFont = null; }
            Font baseFont = Font ?? SystemFonts.DefaultFont;
            _boldFont = new Font(baseFont, FontStyle.Bold);

            float monoPt = Math.Max(8.6f, baseFont.Size * 0.94f);
            if (_monoBoldFont == null || Math.Abs(_monoFontPt - monoPt) > 0.05f)
            {
                if (_monoBoldFont != null) { try { _monoBoldFont.Dispose(); } catch { } }
                _monoBoldFont = UiDraw.CreateMonoFont(monoPt, FontStyle.Bold);
                _monoFontPt = monoPt;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_boldFont != null) { try { _boldFont.Dispose(); } catch { } _boldFont = null; }
                if (_monoBoldFont != null) { try { _monoBoldFont.Dispose(); } catch { } _monoBoldFont = null; }
            }
            base.Dispose(disposing);
        }

        public void ResetDpiScale()
        {
            _cachedScale = 0f;
            RebuildFonts();
            ClampScroll();
            Invalidate();
        }

        private float GetCachedScale()
        {
            if (!IsHandleCreated)
            {
                return Math.Max(1f, UiDraw.GetControlScale(this));
            }
            if (_cachedScale > 0.5f) return _cachedScale;
            _cachedScale = UiDraw.GetControlScale(this);
            return Math.Max(1f, _cachedScale);
        }

        private static int GetOuterPad(float scale)
        {
            return Math.Max(4, (int)Math.Round(5f * scale));
        }

        private int GetRowHeight(float scale)
        {
            return Math.Max(22, (int)Math.Round(_itemHeight * scale));
        }

        private int GetRowPitch(float scale)
        {
            return GetRowHeight(scale) + Math.Max(2, (int)Math.Round(2f * scale));
        }

        private int GetContentHeight(float scale)
        {
            if (_items.Count == 0) return 0;
            int rowH = GetRowHeight(scale);
            int pitch = GetRowPitch(scale);
            return (_items.Count - 1) * pitch + rowH;
        }

        private bool NeedsScroll(float scale)
        {
            int padY = GetOuterPad(scale);
            int viewportH = Math.Max(1, Height - padY * 2);
            return GetContentHeight(scale) > viewportH;
        }

        private void ClampScroll()
        {
            int maxScroll = MaxScrollY;
            if (_scrollY < 0) _scrollY = 0;
            if (_scrollY > maxScroll) _scrollY = maxScroll;
        }

        private int ScrollBarHitWidth(float scale)
        {
            if (!NeedsScroll(scale)) return 0;
            return Math.Max(10, (int)Math.Round(13f * scale));
        }

        private void GetScrollbarGeometry(float scale, out Rectangle trackRect, out Rectangle thumbRect)
        {
            trackRect = Rectangle.Empty;
            thumbRect = Rectangle.Empty;
            if (!NeedsScroll(scale)) return;

            int padY = GetOuterPad(scale);
            int viewportH = Math.Max(1, Height - padY * 2);
            int contentH = GetContentHeight(scale);
            int maxScroll = Math.Max(1, contentH - viewportH);

            int thumbW = Math.Max(4, (int)Math.Round(4.5f * scale));
            int rightMargin = Math.Max(4, (int)Math.Round(4f * scale));
            int trackY = padY + 2;
            int trackH = Math.Max(16, Height - trackY * 2);
            int thumbH = Math.Max((int)Math.Round(22f * scale), (int)Math.Round(trackH * ((double)viewportH / Math.Max(1, contentH))));
            if (thumbH > trackH) thumbH = trackH;
            int travel = Math.Max(1, trackH - thumbH);
            int thumbY = trackY + (int)Math.Round(travel * ((double)_scrollY / maxScroll));

            trackRect = new Rectangle(Width - rightMargin - thumbW, trackY, thumbW, trackH);
            thumbRect = new Rectangle(Width - rightMargin - thumbW, thumbY, thumbW, thumbH);
        }

        private int HitTestItem(Point pt)
        {
            if (_items.Count == 0) return -1;
            float s = GetCachedScale();
            if (NeedsScroll(s) && pt.X >= Width - ScrollBarHitWidth(s)) return -1;
            int padX = GetOuterPad(s);
            int padY = padYFromScale(s);
            if (pt.X < padX || pt.X >= Width - padX - ScrollBarHitWidth(s) || pt.Y < padY || pt.Y >= Height - padY)
            {
                return -1;
            }
            int contentY = pt.Y - padY + _scrollY;
            if (contentY < 0) return -1;
            int pitch = GetRowPitch(s);
            int rowH = GetRowHeight(s);
            int idx = contentY / pitch;
            if (idx < 0 || idx >= _items.Count) return -1;
            int inRowY = contentY - idx * pitch;
            return (inRowY >= 0 && inRowY < rowH) ? idx : -1;
        }

        private static int padYFromScale(float s)
        {
            return GetOuterPad(s);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown ||
                k == Keys.Home || k == Keys.End || k == Keys.Enter)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_items.Count == 0) return;

            float s = GetCachedScale();
            int pageCount = Math.Max(1, (Height - GetOuterPad(s) * 2) / Math.Max(1, GetRowPitch(s)));

            if (e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                int next = (_selectedIndex < 0) ? 0 : Math.Min(_items.Count - 1, _selectedIndex + 1);
                SetSelectedIndex(next, true);
            }
            else if (e.KeyCode == Keys.Up)
            {
                e.Handled = true;
                int prev = (_selectedIndex < 0) ? 0 : Math.Max(0, _selectedIndex - 1);
                SetSelectedIndex(prev, true);
            }
            else if (e.KeyCode == Keys.PageDown)
            {
                e.Handled = true;
                int baseIdx = (_selectedIndex < 0) ? 0 : _selectedIndex;
                SetSelectedIndex(Math.Min(_items.Count - 1, baseIdx + pageCount), true);
            }
            else if (e.KeyCode == Keys.PageUp)
            {
                e.Handled = true;
                int baseIdx = (_selectedIndex < 0) ? 0 : _selectedIndex;
                SetSelectedIndex(Math.Max(0, baseIdx - pageCount), true);
            }
            else if (e.KeyCode == Keys.Home)
            {
                e.Handled = true;
                SetSelectedIndex(0, true);
            }
            else if (e.KeyCode == Keys.End)
            {
                e.Handled = true;
                SetSelectedIndex(_items.Count - 1, true);
            }
            else if (e.KeyCode == Keys.Enter && _selectedIndex >= 0)
            {
                e.Handled = true;
                if (ItemActivated != null) ItemActivated(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float s = GetCachedScale();
            if (!NeedsScroll(s)) return;
            int step = GetRowPitch(s) * 3;
            int deltaScroll = (e.Delta > 0) ? -step : step;
            ScrollY = _scrollY + deltaScroll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float s = GetCachedScale();
            if (_draggingThumb && NeedsScroll(s))
            {
                Rectangle trackRect, thumbRect;
                GetScrollbarGeometry(s, out trackRect, out thumbRect);
                int travel = Math.Max(1, trackRect.Height - thumbRect.Height);
                int maxScroll = Math.Max(1, MaxScrollY);
                int dy = e.Y - _dragStartY;
                int newScroll = _dragStartScrollY + (int)Math.Round((double)dy * maxScroll / travel);
                ScrollY = newScroll;
                return;
            }

            int hit = HitTestItem(e.Location);
            if (hit != _hoverIndex)
            {
                _hoverIndex = hit;
                Invalidate();
            }
            Cursor = (hit >= 0) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
            }
            if (!_draggingThumb) Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();

            float s = GetCachedScale();
            if (NeedsScroll(s) && e.X >= Width - ScrollBarHitWidth(s))
            {
                Rectangle trackRect, thumbRect;
                GetScrollbarGeometry(s, out trackRect, out thumbRect);
                Rectangle expandedThumb = Rectangle.Inflate(thumbRect, 5, 2);
                if (expandedThumb.Contains(e.Location))
                {
                    _draggingThumb = true;
                    _dragStartY = e.Y;
                    _dragStartScrollY = _scrollY;
                    Capture = true;
                    Invalidate();
                }
                else
                {
                    int targetY = e.Y - thumbRect.Height / 2;
                    int travel = Math.Max(1, trackRect.Height - thumbRect.Height);
                    double ratio = (double)(targetY - trackRect.Y) / travel;
                    ScrollY = (int)Math.Round(ratio * MaxScrollY);
                }
                return;
            }

            int hit = HitTestItem(e.Location);
            if (hit >= 0)
            {
                SetSelectedIndex(hit, true);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingThumb)
            {
                _draggingThumb = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTestItem(e.Location);
            if (hit >= 0)
            {
                SetSelectedIndex(hit, false);
                if (ItemActivated != null) ItemActivated(this, EventArgs.Empty);
            }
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

            float s = GetCachedScale();
            float rad = 8f * s;
            RectangleF boxRect = new RectangleF(0f, 0f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f));
            using (var bgPath = UiDraw.CreateRoundedRect(boxRect, rad))
            using (var bgBr = new SolidBrush(_palette.Surface))
            {
                g.FillPath(bgBr, bgPath);
            }

            int padX = GetOuterPad(s);
            int padY = GetOuterPad(s);
            int scrollReserve = NeedsScroll(s) ? (ScrollBarHitWidth(s) - 2) : 0;
            int viewportW = Math.Max(16, Width - padX * 2 - scrollReserve);
            int viewportH = Math.Max(16, Height - padY * 2);

            if (_items.Count == 0)
            {
                Rectangle emptyRect = new Rectangle(padX, padY, viewportW, viewportH);
                TextRenderer.DrawText(
                    g,
                    _emptyText,
                    Font,
                    emptyRect,
                    _palette.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            }
            else
            {
                Region prevClip = g.Clip;
                g.SetClip(new Rectangle(padX, padY, viewportW, viewportH));

                int pitch = GetRowPitch(s);
                int rowH = GetRowHeight(s);
                int textPadX = Math.Max(9, (int)Math.Round(10f * s));
                int checkReserve = Math.Max(20, (int)Math.Round(24f * s));
                int primaryColW = Math.Max(48, Math.Min(viewportW / 2, (int)Math.Round(_primaryColumnWidth * s)));
                int colGap = Math.Max(8, (int)Math.Round(10f * s));

                int firstIdx = Math.Max(0, (_scrollY / pitch) - 1);
                int lastIdx = Math.Min(_items.Count - 1, ((_scrollY + viewportH) / pitch) + 1);

                for (int i = firstIdx; i <= lastIdx; i++)
                {
                    ModernListItem item = _items[i];
                    int rowTop = padY + i * pitch - _scrollY;
                    Rectangle rowRect = new Rectangle(padX, rowTop, viewportW, rowH);
                    bool selected = (i == _selectedIndex);
                    bool hovered = (i == _hoverIndex);

                    if (selected)
                    {
                        RectangleF pillRect = new RectangleF(rowRect.X, rowRect.Y, Math.Max(2f, rowRect.Width - 1f), Math.Max(2f, rowRect.Height - 1f));
                        Color hiBorder = Color.FromArgb(_palette.IsDark ? 88 : 54, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B);
                        using (var pPath = UiDraw.CreateRoundedRect(pillRect, 6f * s))
                        using (var pBr = new SolidBrush(_palette.AccentSoft))
                        using (var pPen = new Pen(hiBorder, 1f))
                        {
                            g.FillPath(pBr, pPath);
                            g.DrawPath(pPen, pPath);
                        }
                    }
                    else if (hovered)
                    {
                        RectangleF pillRect = new RectangleF(rowRect.X, rowRect.Y, Math.Max(2f, rowRect.Width - 1f), Math.Max(2f, rowRect.Height - 1f));
                        using (var pPath = UiDraw.CreateRoundedRect(pillRect, 6f * s))
                        using (var pBr = new SolidBrush(_palette.SurfaceAlt))
                        {
                            g.FillPath(pBr, pPath);
                        }
                    }

                    int rightEdge = rowRect.Right - textPadX;
                    if (selected)
                    {
                        float ckW = 9.5f * s;
                        float ckRight = rowRect.Right - 9f * s;
                        float ckLeft = ckRight - ckW;
                        float ckMidY = rowRect.Y + rowRect.Height * 0.54f;
                        using (var ckPen = new Pen(_palette.Accent, Math.Max(1.6f, 1.85f * s)))
                        {
                            ckPen.StartCap = LineCap.Round;
                            ckPen.EndCap = LineCap.Round;
                            ckPen.LineJoin = LineJoin.Round;
                            g.DrawLines(ckPen, new PointF[]
                            {
                                new PointF(ckLeft, ckMidY - 0.5f * s),
                                new PointF(ckLeft + ckW * 0.36f, ckMidY + 3.1f * s),
                                new PointF(ckRight, ckMidY - 3.6f * s)
                            });
                        }
                        rightEdge = rowRect.Right - checkReserve;
                    }

                    Color primaryColor = selected ? _palette.AccentInk : _palette.Ink;
                    Font primaryFont = item.PrimaryMonospace
                        ? (_monoBoldFont ?? Font)
                        : (selected ? (_boldFont ?? Font) : Font);

                    int textLeft = rowRect.X + textPadX;
                    if (!string.IsNullOrEmpty(item.SecondaryText))
                    {
                        int pWidth = Math.Min(primaryColW, Math.Max(40, rightEdge - textLeft - colGap - 40));
                        Rectangle pRect = new Rectangle(textLeft, rowRect.Y, pWidth, rowRect.Height);
                        TextRenderer.DrawText(
                            g,
                            item.PrimaryText ?? "",
                            primaryFont,
                            pRect,
                            primaryColor,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                        int sLeft = pRect.Right + colGap;
                        int sWidth = rightEdge - sLeft;
                        if (sWidth > 8)
                        {
                            Rectangle sRect = new Rectangle(sLeft, rowRect.Y, sWidth, rowRect.Height);
                            TextRenderer.DrawText(
                                g,
                                item.SecondaryText,
                                Font,
                                sRect,
                                selected ? _palette.Ink : _palette.Muted,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        }
                    }
                    else
                    {
                        Rectangle pRect = new Rectangle(textLeft, rowRect.Y, Math.Max(12, rightEdge - textLeft), rowRect.Height);
                        TextRenderer.DrawText(
                            g,
                            item.PrimaryText ?? "",
                            primaryFont,
                            pRect,
                            primaryColor,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    }
                }

                g.Clip = prevClip;
            }

            if (NeedsScroll(s))
            {
                Rectangle trackRect, thumbRect;
                GetScrollbarGeometry(s, out trackRect, out thumbRect);
                Color thumbColor = _draggingThumb
                    ? _palette.Accent
                    : Color.FromArgb(_palette.IsDark ? 115 : 88, _palette.Muted.R, _palette.Muted.G, _palette.Muted.B);
                using (var tPath = UiDraw.CreateRoundedRect(new RectangleF(thumbRect.X, thumbRect.Y, thumbRect.Width, thumbRect.Height), thumbRect.Width / 2f))
                using (var tBr = new SolidBrush(thumbColor))
                {
                    g.FillPath(tBr, tPath);
                }
            }

            Color borderCol = Focused ? _palette.Accent : _palette.Hairline;
            float borderW = Focused ? 1.4f : 1f;
            RectangleF borderRect = Focused
                ? new RectangleF(0.5f, 0.5f, Math.Max(3f, Width - 2f), Math.Max(3f, Height - 2f))
                : boxRect;
            using (var borderPath = UiDraw.CreateRoundedRect(borderRect, rad))
            using (var borderPen = new Pen(borderCol, borderW))
            {
                g.DrawPath(borderPen, borderPath);
            }
        }
    }
}
