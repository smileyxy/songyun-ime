using System;
using System.Collections.Generic;
using System.Diagnostics;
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
            if (e.Item.Selected)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF r = new RectangleF(4f, 1.5f, Math.Max(1f, e.Item.Width - 9f), Math.Max(1f, e.Item.Height - 4f));
                using (var path = UiDraw.CreateRoundedRect(r, 5f))
                using (var br = new SolidBrush(_palette.AccentSoft))
                {
                    e.Graphics.FillPath(br, path);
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

    public sealed class ModernPopupItem
    {
        public string Text;
        public string BadgeText;
        public string ToolTipText;
        public bool IsSelected;
        public bool IsAccent;
        public bool IsSeparator;
        public Action OnClick;
    }

    public sealed class ModernDropdownListMetrics
    {
        public int PopupWidth;
        public int ViewportHeight;
        public int ContentHeight;
        public int MaxScrollY;
        public int InitialScrollY;
        public bool NeedsScroll;
        public int Pad;
        public int RowHeight;
        public int SepHeight;
        public int ItemGap;
        public int[] ItemTops;
        public int[] ItemHeights;
    }

    public sealed class ModernDropdownPopup : ToolStripDropDown
    {
        private sealed class BorderlessPopupRenderer : ToolStripProfessionalRenderer
        {
            private readonly ThemePalette _p;
            public BorderlessPopupRenderer(ThemePalette palette) : base(new ModernMenuColorTable(palette))
            {
                _p = palette ?? ThemePalette.Light;
            }
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var br = new SolidBrush(_p.Surface))
                {
                    e.Graphics.FillRectangle(br, e.AffectedBounds);
                }
            }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
            }
        }

        private sealed class ModernDropdownListPanel : Control
        {
            private readonly ModernDropdownPopup _ownerPopup;
            private readonly ModernToolTip _toolTip = new ModernToolTip();
            private ThemePalette _palette = ThemePalette.Light;
            private List<ModernPopupItem> _items = new List<ModernPopupItem>();
            private ModernDropdownListMetrics _metrics;
            private Font _boldFont;
            private Font _badgeFont;
            private int _scrollY = 0;
            private int _hoverIndex = -1;
            private int _pressedIndex = -1;
            private bool _draggingThumb = false;
            private int _dragStartY = 0;
            private int _dragStartScrollY = 0;
            private string _lastTip = "";
            private float _scale = 1f;

            public ModernDropdownListPanel(ModernDropdownPopup ownerPopup)
            {
                _ownerPopup = ownerPopup;
                DoubleBuffered = true;
                ResizeRedraw = true;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            }

            public void Configure(IList<ModernPopupItem> items, ModernDropdownListMetrics metrics, ThemePalette palette, Font font, float scale)
            {
                _items = new List<ModernPopupItem>();
                if (items != null)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i] != null) _items.Add(items[i]);
                    }
                }
                _metrics = metrics;
                _palette = palette ?? ThemePalette.Light;
                _toolTip.ApplyTheme(_palette);
                _scale = Math.Max(1f, scale);
                Font = font ?? SystemFonts.MessageBoxFont;
                RebuildCachedFonts();
                _scrollY = metrics != null ? metrics.InitialScrollY : 0;
                _hoverIndex = -1;
                for (int i = 0; i < _items.Count; i++)
                {
                    if (!_items[i].IsSeparator && _items[i].IsSelected)
                    {
                        _hoverIndex = i;
                        break;
                    }
                }
                _pressedIndex = -1;
                _draggingThumb = false;
                _lastTip = "";
                BackColor = _palette.Surface;
                ForeColor = _palette.Ink;
                if (metrics != null)
                {
                    Size = new Size(metrics.PopupWidth, metrics.ViewportHeight);
                }
                Invalidate();
            }

            private void RebuildCachedFonts()
            {
                if (_boldFont != null) { try { _boldFont.Dispose(); } catch { } _boldFont = null; }
                if (_badgeFont != null) { try { _badgeFont.Dispose(); } catch { } _badgeFont = null; }
                Font baseF = Font ?? SystemFonts.MessageBoxFont;
                _boldFont = new Font(baseF, FontStyle.Bold);
                _badgeFont = new Font(baseF.FontFamily, Math.Max(7.8f, baseF.Size * 0.85f), FontStyle.Regular);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (_boldFont != null) { try { _boldFont.Dispose(); } catch { } _boldFont = null; }
                    if (_badgeFont != null) { try { _badgeFont.Dispose(); } catch { } _badgeFont = null; }
                    try { _toolTip.Dispose(); } catch { }
                }
                base.Dispose(disposing);
            }

            private int ScrollBarHitWidth()
            {
                if (_metrics == null || !_metrics.NeedsScroll) return 0;
                return Math.Max(10, (int)Math.Round(12f * _scale));
            }

            private void GetScrollbarGeometry(out Rectangle trackRect, out Rectangle thumbRect)
            {
                trackRect = Rectangle.Empty;
                thumbRect = Rectangle.Empty;
                if (_metrics == null || !_metrics.NeedsScroll) return;

                int thumbW = Math.Max(4, (int)Math.Round(4.5f * _scale));
                int rightMargin = Math.Max(3, (int)Math.Round(3.5f * _scale));
                int trackY = _metrics.Pad + Math.Max(2, (int)Math.Round(2f * _scale));
                int trackH = Math.Max(16, Height - trackY * 2);
                int thumbH = Math.Max((int)Math.Round(22f * _scale), (int)Math.Round(trackH * ((double)_metrics.ViewportHeight / Math.Max(1, _metrics.ContentHeight))));
                if (thumbH > trackH) thumbH = trackH;
                int travel = Math.Max(1, trackH - thumbH);
                int thumbY = trackY + (int)Math.Round(travel * ((double)_scrollY / Math.Max(1, _metrics.MaxScrollY)));

                trackRect = new Rectangle(Width - rightMargin - thumbW, trackY, thumbW, trackH);
                thumbRect = new Rectangle(Width - rightMargin - thumbW, thumbY, thumbW, thumbH);
            }

            private int HitTestItem(Point pt)
            {
                if (_metrics == null || _items.Count == 0) return -1;
                if (_metrics.NeedsScroll && pt.X >= Width - ScrollBarHitWidth()) return -1;
                if (pt.X < 2 || pt.X >= Width - 2 || pt.Y < _metrics.Pad || pt.Y >= Height - _metrics.Pad) return -1;

                int contentY = pt.Y + _scrollY;
                for (int i = 0; i < _items.Count; i++)
                {
                    if (_items[i].IsSeparator) continue;
                    int top = _metrics.ItemTops[i];
                    int bot = top + _metrics.ItemHeights[i];
                    if (contentY >= top && contentY < bot) return i;
                }
                return -1;
            }

            private void UpdateHoverTooltip(int idx)
            {
                string tip = (idx >= 0 && idx < _items.Count) ? (_items[idx].ToolTipText ?? "") : "";
                if (!string.Equals(_lastTip, tip, StringComparison.Ordinal))
                {
                    _lastTip = tip;
                    try { _toolTip.SetToolTip(this, tip); } catch { }
                }
            }

            private void EnsureItemVisible(int idx)
            {
                if (_metrics == null || !_metrics.NeedsScroll || idx < 0 || idx >= _items.Count) return;
                int top = _metrics.ItemTops[idx];
                int bot = top + _metrics.ItemHeights[idx];
                int viewTop = _scrollY + _metrics.Pad;
                int viewBot = _scrollY + Height - _metrics.Pad;
                if (top < viewTop)
                {
                    _scrollY = Math.Max(0, top - _metrics.Pad);
                }
                else if (bot > viewBot)
                {
                    _scrollY = Math.Min(_metrics.MaxScrollY, bot - Height + _metrics.Pad);
                }
            }

            private void MoveHover(int delta)
            {
                if (_items.Count == 0) return;
                int start = _hoverIndex;
                int idx = start;
                for (int step = 0; step < _items.Count; step++)
                {
                    if (idx < 0) idx = (delta >= 0) ? 0 : (_items.Count - 1);
                    else idx = (idx + delta + _items.Count) % _items.Count;
                    if (!_items[idx].IsSeparator)
                    {
                        _hoverIndex = idx;
                        EnsureItemVisible(idx);
                        UpdateHoverTooltip(idx);
                        Invalidate();
                        return;
                    }
                }
            }

            private void JumpHoverEdge(bool toEnd)
            {
                if (_items.Count == 0) return;
                int start = toEnd ? (_items.Count - 1) : 0;
                int step = toEnd ? -1 : 1;
                for (int i = start; i >= 0 && i < _items.Count; i += step)
                {
                    if (!_items[i].IsSeparator)
                    {
                        _hoverIndex = i;
                        EnsureItemVisible(i);
                        UpdateHoverTooltip(i);
                        Invalidate();
                        return;
                    }
                }
            }

            private void ActivateItem(int idx)
            {
                if (idx < 0 || idx >= _items.Count) return;
                ModernPopupItem clicked = _items[idx];
                if (clicked == null || clicked.IsSeparator) return;
                _ownerPopup.Close(ToolStripDropDownCloseReason.ItemClicked);
                if (clicked.OnClick != null) clicked.OnClick();
            }

            protected override bool IsInputKey(Keys keyData)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End ||
                    k == Keys.PageUp || k == Keys.PageDown || k == Keys.Enter ||
                    k == Keys.Space || k == Keys.Escape)
                {
                    return true;
                }
                return base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.Alt && e.KeyCode == Keys.Up)
                {
                    _ownerPopup.Close(ToolStripDropDownCloseReason.Keyboard);
                    e.Handled = true;
                    return;
                }
                if (e.KeyCode == Keys.Escape)
                {
                    _ownerPopup.Close(ToolStripDropDownCloseReason.Keyboard);
                    e.Handled = true;
                    return;
                }
                if (e.KeyCode == Keys.Up) { MoveHover(-1); e.Handled = true; return; }
                if (e.KeyCode == Keys.Down) { MoveHover(1); e.Handled = true; return; }
                if (e.KeyCode == Keys.Home || e.KeyCode == Keys.PageUp) { JumpHoverEdge(false); e.Handled = true; return; }
                if (e.KeyCode == Keys.End || e.KeyCode == Keys.PageDown) { JumpHoverEdge(true); e.Handled = true; return; }
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                {
                    ActivateItem(_hoverIndex);
                    e.Handled = true;
                    return;
                }
                base.OnKeyDown(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (_draggingThumb && _metrics != null && _metrics.NeedsScroll)
                {
                    Rectangle trackRect, thumbRect;
                    GetScrollbarGeometry(out trackRect, out thumbRect);
                    int travel = Math.Max(1, trackRect.Height - thumbRect.Height);
                    int dy = e.Y - _dragStartY;
                    int nextScroll = _dragStartScrollY + (int)Math.Round(dy * ((double)_metrics.MaxScrollY / travel));
                    _scrollY = Math.Max(0, Math.Min(_metrics.MaxScrollY, nextScroll));
                    Invalidate();
                    base.OnMouseMove(e);
                    return;
                }

                int hit = HitTestItem(e.Location);
                Cursor = (_metrics != null && _metrics.NeedsScroll && e.X >= Width - ScrollBarHitWidth())
                    ? Cursors.Default
                    : Cursors.Hand;
                if (hit != _hoverIndex)
                {
                    _hoverIndex = hit;
                    UpdateHoverTooltip(hit);
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (!_draggingThumb && _hoverIndex != -1)
                {
                    _hoverIndex = -1;
                    UpdateHoverTooltip(-1);
                    Invalidate();
                }
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && _metrics != null)
                {
                    Focus();
                    if (_metrics.NeedsScroll && e.X >= Width - ScrollBarHitWidth())
                    {
                        Rectangle trackRect, thumbRect;
                        GetScrollbarGeometry(out trackRect, out thumbRect);
                        if (e.Y >= thumbRect.Top && e.Y <= thumbRect.Bottom)
                        {
                            _draggingThumb = true;
                            _dragStartY = e.Y;
                            _dragStartScrollY = _scrollY;
                            Capture = true;
                        }
                        else if (trackRect.Height > 0)
                        {
                            double ratio = Math.Max(0.0, Math.Min(1.0, (e.Y - trackRect.Top - thumbRect.Height / 2.0) / Math.Max(1, trackRect.Height - thumbRect.Height)));
                            _scrollY = Math.Max(0, Math.Min(_metrics.MaxScrollY, (int)Math.Round(ratio * _metrics.MaxScrollY)));
                        }
                        Invalidate();
                        base.OnMouseDown(e);
                        return;
                    }

                    _pressedIndex = HitTestItem(e.Location);
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (_draggingThumb)
                {
                    _draggingThumb = false;
                    Capture = false;
                    Invalidate();
                    base.OnMouseUp(e);
                    return;
                }
                if (e.Button == MouseButtons.Left)
                {
                    int hit = HitTestItem(e.Location);
                    int pressed = _pressedIndex;
                    _pressedIndex = -1;
                    if (hit >= 0 && (pressed < 0 || hit == pressed))
                    {
                        ActivateItem(hit);
                        return;
                    }
                }
                base.OnMouseUp(e);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (_metrics != null && _metrics.NeedsScroll && _metrics.MaxScrollY > 0)
                {
                    int step = Math.Max(20, _metrics.RowHeight);
                    int deltaY = -(int)Math.Round((e.Delta / 120.0) * step * 2.0);
                    int next = Math.Max(0, Math.Min(_metrics.MaxScrollY, _scrollY + deltaY));
                    if (next != _scrollY)
                    {
                        _scrollY = next;
                        _hoverIndex = HitTestItem(e.Location);
                        UpdateHoverTooltip(_hoverIndex);
                        Invalidate();
                    }
                }
                base.OnMouseWheel(e);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(_palette.Surface);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(_palette.Surface);

                if (_metrics == null) return;

                int itemPadX = Math.Max(4, (int)Math.Round(4f * _scale));
                int scrollReserve = ScrollBarHitWidth();
                int rowW = Math.Max(20, Width - itemPadX * 2 - scrollReserve);
                int textPadX = (int)Math.Round(9f * _scale);
                int checkReserve = (int)Math.Round(24f * _scale);
                int badgeGap = (int)Math.Round(8f * _scale);

                Rectangle clipRect = new Rectangle(1, _metrics.Pad, Math.Max(1, Width - 2), Math.Max(1, Height - _metrics.Pad * 2));
                g.SetClip(clipRect);

                for (int i = 0; i < _items.Count; i++)
                {
                    ModernPopupItem item = _items[i];
                    int top = _metrics.ItemTops[i] - _scrollY;
                    int h = _metrics.ItemHeights[i];
                    if (top + h < clipRect.Top || top > clipRect.Bottom) continue;

                    if (item.IsSeparator)
                    {
                        int lineY = top + h / 2;
                        int inset = (int)Math.Round(8f * _scale);
                        using (var sepPen = new Pen(_palette.Hairline, 1f))
                        {
                            g.DrawLine(sepPen, inset, lineY, Width - inset - scrollReserve, lineY);
                        }
                        continue;
                    }

                    Rectangle rowRect = new Rectangle(itemPadX, top, rowW, h);
                    bool hovered = (i == _hoverIndex);
                    bool selected = item.IsSelected;

                    if (hovered)
                    {
                        RectangleF hiRect = new RectangleF(rowRect.X, rowRect.Y, Math.Max(1f, rowRect.Width - 1f), Math.Max(1f, rowRect.Height - 1f));
                        Color hiBorder = Color.FromArgb(_palette.IsDark ? 72 : 44, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B);
                        using (var hiPath = UiDraw.CreateRoundedRect(hiRect, 6f * _scale))
                        using (var hiBr = new SolidBrush(_palette.AccentSoft))
                        using (var hiPen = new Pen(hiBorder, 1f))
                        {
                            g.FillPath(hiBr, hiPath);
                            g.DrawPath(hiPen, hiPath);
                        }
                    }

                    int rightEdge = rowRect.Right - textPadX;
                    if (selected)
                    {
                        float ckW = 9.5f * _scale;
                        float ckRight = rowRect.Right - 9f * _scale;
                        float ckLeft = ckRight - ckW;
                        float ckMidY = rowRect.Y + rowRect.Height * 0.56f;
                        using (var ckPen = new Pen(_palette.Accent, Math.Max(1.6f, 1.85f * _scale)))
                        {
                            ckPen.StartCap = LineCap.Round;
                            ckPen.EndCap = LineCap.Round;
                            ckPen.LineJoin = LineJoin.Round;
                            g.DrawLines(ckPen, new PointF[]
                            {
                                new PointF(ckLeft, ckMidY - 0.5f * _scale),
                                new PointF(ckLeft + ckW * 0.36f, ckMidY + 3.1f * _scale),
                                new PointF(ckRight, ckMidY - 3.6f * _scale)
                            });
                        }
                        rightEdge = rowRect.Right - checkReserve;
                    }

                    if (!string.IsNullOrEmpty(item.BadgeText) && _badgeFont != null)
                    {
                        Size bSz = TextRenderer.MeasureText(g, item.BadgeText, _badgeFont, new Size(600, rowRect.Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        int bW = Math.Min(Math.Max(20, rowRect.Width / 2), bSz.Width + 2);
                        Rectangle bRect = new Rectangle(rightEdge - bW, rowRect.Y, bW, rowRect.Height);
                        Color bFg = (selected || hovered) ? _palette.AccentInk : _palette.Muted;
                        TextRenderer.DrawText(g, item.BadgeText, _badgeFont, bRect, bFg, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        rightEdge = bRect.Left - badgeGap;
                    }

                    Color fg = (selected || item.IsAccent || hovered) ? _palette.AccentInk : _palette.Ink;
                    Font drawFont = (selected && _boldFont != null) ? _boldFont : Font;
                    int textLeft = rowRect.X + textPadX;
                    Rectangle textRect = new Rectangle(textLeft, rowRect.Y, Math.Max(12, rightEdge - textLeft), rowRect.Height);
                    TextRenderer.DrawText(g, item.Text ?? "", drawFont, textRect, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                g.ResetClip();

                if (_metrics.NeedsScroll)
                {
                    Rectangle trackRect, thumbRect;
                    GetScrollbarGeometry(out trackRect, out thumbRect);
                    Color thumbColor = _draggingThumb
                        ? _palette.Accent
                        : Color.FromArgb(_palette.IsDark ? 115 : 88, _palette.Muted.R, _palette.Muted.G, _palette.Muted.B);
                    using (var tPath = UiDraw.CreateRoundedRect(new RectangleF(thumbRect.X, thumbRect.Y, thumbRect.Width, thumbRect.Height), thumbRect.Width / 2f))
                    using (var tBr = new SolidBrush(thumbColor))
                    {
                        g.FillPath(tBr, tPath);
                    }
                }

                RectangleF borderRect = new RectangleF(0f, 0f, Math.Max(2f, Width - 1f), Math.Max(2f, Height - 1f));
                using (var bPath = UiDraw.CreateRoundedRect(borderRect, 8f * _scale))
                using (var bPen = new Pen(_palette.Hairline, 1f))
                {
                    g.DrawPath(bPen, bPath);
                }
            }
        }

        private readonly ModernDropdownListPanel _panel;
        private readonly ToolStripControlHost _host;
        private float _scale = 1f;

        public ModernDropdownPopup()
        {
            Padding = Padding.Empty;
            Margin = Padding.Empty;
            AutoSize = true;
            DropShadowEnabled = true;

            _panel = new ModernDropdownListPanel(this);
            _host = new ToolStripControlHost(_panel)
            {
                AutoSize = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            Items.Add(_host);
        }

        public static ModernDropdownListMetrics ComputeListMetrics(
            IList<ModernPopupItem> items,
            Font font,
            float scale,
            int minWidth,
            int maxScreenWidth,
            int maxScreenHeight,
            int selectedIndex)
        {
            float s = Math.Max(1f, scale);
            int pad = Math.Max(4, (int)Math.Round(4f * s));
            int rowH = Math.Max(26, (int)Math.Round(30f * s));
            int sepH = Math.Max(7, (int)Math.Round(9f * s));
            int itemGap = Math.Max(1, (int)Math.Round(2f * s));
            int maxVisibleRows = 8;
            int maxInnerH = pad * 2 + maxVisibleRows * rowH + (maxVisibleRows - 1) * itemGap;
            if (maxScreenHeight > 60)
            {
                maxInnerH = Math.Min(maxInnerH, maxScreenHeight);
            }

            int count = (items != null) ? items.Count : 0;
            int[] tops = new int[count];
            int[] heights = new int[count];
            int y = pad;
            for (int i = 0; i < count; i++)
            {
                if (i > 0) y += itemGap;
                bool isSep = (items[i] != null && items[i].IsSeparator);
                int h = isSep ? sepH : rowH;
                tops[i] = y;
                heights[i] = h;
                y += h;
            }
            int contentH = (count == 0) ? (pad * 2 + rowH) : (y + pad);
            bool needsScroll = contentH > maxInnerH;
            int viewportH = needsScroll ? maxInnerH : contentH;
            int maxScrollY = Math.Max(0, contentH - viewportH);

            Font baseFont = font ?? SystemFonts.MessageBoxFont;
            int maxMeasuredRowW = 0;
            int itemPadX = Math.Max(4, (int)Math.Round(4f * s));
            int textPadX = (int)Math.Round(9f * s);
            int checkReserve = (int)Math.Round(24f * s);
            int badgeGap = (int)Math.Round(10f * s);
            int scrollReserve = needsScroll ? Math.Max(10, (int)Math.Round(12f * s)) : 0;

            using (var boldFont = new Font(baseFont, FontStyle.Bold))
            using (var badgeFont = new Font(baseFont.FontFamily, Math.Max(7.8f, baseFont.Size * 0.85f), FontStyle.Regular))
            {
                for (int i = 0; i < count; i++)
                {
                    ModernPopupItem it = items[i];
                    if (it == null || it.IsSeparator) continue;
                    Size tSz = TextRenderer.MeasureText(it.Text ?? "", boldFont, new Size(2000, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int bW = 0;
                    if (!string.IsNullOrEmpty(it.BadgeText))
                    {
                        bW = TextRenderer.MeasureText(it.BadgeText, badgeFont, new Size(800, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + badgeGap;
                    }
                    int rowNeed = itemPadX * 2 + textPadX + tSz.Width + bW + checkReserve + scrollReserve + 4;
                    if (rowNeed > maxMeasuredRowW) maxMeasuredRowW = rowNeed;
                }
            }

            int popupW = Math.Max(Math.Max(40, minWidth), maxMeasuredRowW);
            if (maxScreenWidth > 80)
            {
                popupW = Math.Min(popupW, maxScreenWidth);
            }

            int initScroll = 0;
            if (needsScroll && selectedIndex >= 0 && selectedIndex < count)
            {
                int target = tops[selectedIndex] + heights[selectedIndex] / 2 - viewportH / 2;
                initScroll = Math.Max(0, Math.Min(maxScrollY, target));
            }

            return new ModernDropdownListMetrics
            {
                PopupWidth = popupW,
                ViewportHeight = viewportH,
                ContentHeight = contentH,
                MaxScrollY = maxScrollY,
                InitialScrollY = initScroll,
                NeedsScroll = needsScroll,
                Pad = pad,
                RowHeight = rowH,
                SepHeight = sepH,
                ItemGap = itemGap,
                ItemTops = tops,
                ItemHeights = heights
            };
        }

        public void ShowBelow(Control anchor, IList<ModernPopupItem> items, ThemePalette palette, Font font, int minWidth, int selectedIndex)
        {
            if (anchor == null || anchor.IsDisposed) return;
            ThemePalette pal = palette ?? ThemePalette.Light;
            Font fnt = font ?? anchor.Font ?? SystemFonts.MessageBoxFont;
            _scale = UiDraw.GetControlScale(anchor);

            Rectangle workArea = Screen.FromControl(anchor).WorkingArea;
            Rectangle anchorScreen = anchor.RectangleToScreen(anchor.ClientRectangle);
            int gap = Math.Max(2, (int)Math.Round(3f * _scale));
            int spaceBelow = workArea.Bottom - anchorScreen.Bottom - gap - 4;
            int spaceAbove = anchorScreen.Top - workArea.Top - gap - 4;
            int availMaxH = Math.Max(100, Math.Max(spaceBelow, spaceAbove));

            ModernDropdownListMetrics metrics = ComputeListMetrics(
                items,
                fnt,
                _scale,
                Math.Max(minWidth, anchor.Width),
                Math.Max(120, workArea.Width - 24),
                availMaxH,
                selectedIndex);

            bool openAbove = (metrics.ViewportHeight > spaceBelow && spaceAbove > spaceBelow);
            int chosenSpace = openAbove ? spaceAbove : spaceBelow;
            if (metrics.ViewportHeight > chosenSpace && chosenSpace >= metrics.RowHeight * 3)
            {
                metrics = ComputeListMetrics(
                    items,
                    fnt,
                    _scale,
                    Math.Max(minWidth, anchor.Width),
                    Math.Max(120, workArea.Width - 24),
                    chosenSpace,
                    selectedIndex);
            }

            Renderer = new BorderlessPopupRenderer(pal);
            BackColor = pal.Surface;
            _panel.Configure(items, metrics, pal, fnt, _scale);
            Size targetSize = new Size(metrics.PopupWidth, metrics.ViewportHeight);
            _host.Size = targetSize;
            MinimumSize = targetSize;
            MaximumSize = targetSize;

            int x = Math.Max(workArea.Left + 4, Math.Min(anchorScreen.Left, workArea.Right - metrics.PopupWidth - 4));
            int y = openAbove
                ? (anchorScreen.Top - gap - metrics.ViewportHeight)
                : (anchorScreen.Bottom + gap);
            y = Math.Max(workArea.Top + 4, Math.Min(y, workArea.Bottom - metrics.ViewportHeight - 4));

            Show(new Point(x, y));
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            if (IsHandleCreated)
            {
                bool dwmOk = DwmHelper.ApplyRoundedCorners(Handle);
                if (!dwmOk && Width > 4 && Height > 4)
                {
                    using (GraphicsPath gp = UiDraw.CreateRoundedRect(new RectangleF(0f, 0f, Width, Height), 8f * _scale))
                    {
                        Region oldReg = Region;
                        Region = new Region(gp);
                        if (oldReg != null) oldReg.Dispose();
                    }
                }
            }
            if (!_panel.IsDisposed) _panel.Focus();
        }
    }

    public sealed class ModernSelect : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private readonly List<string> _items = new List<string>();
        private int _selectedIndex = -1;
        private bool _hovered = false;
        private bool _pressed = false;
        private bool _isOpen = false;
        private bool _suppressNextOpen = false;
        private long _lastClosedStamp = 0;
        private ModernDropdownPopup _popup;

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
            DisposePopup();
            Invalidate();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        private void DisposePopup()
        {
            if (_popup != null)
            {
                try
                {
                    if (_popup.Visible) _popup.Close();
                    _popup.Dispose();
                }
                catch { }
                _popup = null;
            }
            _isOpen = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposePopup();
            }
            base.Dispose(disposing);
        }

        private bool ClosedJustNow()
        {
            if (_lastClosedStamp == 0) return false;
            double ms = (Stopwatch.GetTimestamp() - _lastClosedStamp) * 1000.0 / Stopwatch.Frequency;
            return ms >= 0.0 && ms < 240.0;
        }

        private void OpenMenu()
        {
            if (!Enabled || _items.Count == 0) return;
            DisposePopup();

            var popupItems = new List<ModernPopupItem>(_items.Count);
            for (int i = 0; i < _items.Count; i++)
            {
                int captured = i;
                popupItems.Add(new ModernPopupItem
                {
                    Text = _items[i],
                    IsSelected = (i == _selectedIndex),
                    OnClick = delegate { SelectedIndex = captured; }
                });
            }

            _popup = new ModernDropdownPopup();
            _popup.Closed += delegate
            {
                _isOpen = false;
                _lastClosedStamp = Stopwatch.GetTimestamp();
                Invalidate();
            };
            _isOpen = true;
            Invalidate();
            _popup.ShowBelow(this, popupItems, _palette, Font, Width, _selectedIndex);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled && _isOpen) DisposePopup();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                if (_isOpen || ClosedJustNow())
                {
                    _suppressNextOpen = true;
                }
                else
                {
                    _suppressNextOpen = false;
                    _pressed = true;
                    Focus();
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_pressed) { _pressed = false; Invalidate(); }
            base.OnMouseUp(e);
        }
        protected override void OnClick(EventArgs e)
        {
            Focus();
            if (_suppressNextOpen)
            {
                _suppressNextOpen = false;
                base.OnClick(e);
                return;
            }
            OpenMenu();
            base.OnClick(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Up || k == Keys.Down || k == Keys.F4) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && _items.Count > 0)
            {
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
                {
                    OpenMenu();
                    e.Handled = true;
                }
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
            bool active = (_isOpen || Focused) && Enabled;
            Color bg = !Enabled
                ? _palette.SurfaceAlt
                : (_pressed ? _palette.PillTrack : ((_hovered && !_isOpen) ? _palette.SurfaceAlt : _palette.InputBg));
            Color hoverBorder = _palette.IsDark ? Color.FromArgb(78, 92, 84) : Color.FromArgb(174, 178, 168);
            Color border = !Enabled ? _palette.Hairline : (active ? _palette.Accent : (_hovered ? hoverBorder : _palette.InputBorder));
            float bw = active ? (_isOpen ? 1.5f : 1.4f) : 1f;
            float rad = 7.5f * scale;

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

            if (active && (_isOpen || ShowFocusCues))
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
            Color chevronColor = !Enabled
                ? _palette.Muted
                : (_isOpen ? _palette.Accent : (_hovered ? _palette.Ink : _palette.Muted));
            using (var cPen = new Pen(chevronColor, Math.Max(1.3f, 1.5f * scale)))
            {
                cPen.StartCap = LineCap.Round;
                cPen.EndCap = LineCap.Round;
                cPen.LineJoin = LineJoin.Round;
                if (_isOpen)
                {
                    g.DrawLines(cPen, new PointF[]
                    {
                        new PointF(cx - cw, cy + ch * 0.6f),
                        new PointF(cx, cy - ch * 0.9f),
                        new PointF(cx + cw, cy + ch * 0.6f)
                    });
                }
                else
                {
                    g.DrawLines(cPen, new PointF[]
                    {
                        new PointF(cx - cw, cy - ch * 0.6f),
                        new PointF(cx, cy + ch * 0.9f),
                        new PointF(cx + cw, cy - ch * 0.6f)
                    });
                }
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
            float scale = UiDraw.GetControlScale(this);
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
                    float scale = UiDraw.GetControlScale(this);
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
                Size sz = UiDraw.MeasureTextForControl(
                    this,
                    string.IsNullOrEmpty(_exeName) ? "app.exe" : _exeName,
                    mf,
                    new Size(600, 80),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int h = Math.Max((int)Math.Round(28f * scale), sz.Height + (int)Math.Round(10f * scale));
                int w = sz.Width + (int)Math.Round(36f * scale);
                return new Size(Math.Max((int)Math.Round(72f * scale), w), h);
            }
        }

        public void UpdateSize()
        {
            float scale = UiDraw.GetControlScale(this);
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
