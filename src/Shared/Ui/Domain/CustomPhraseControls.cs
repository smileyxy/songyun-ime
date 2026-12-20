using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public sealed class PhraseCandidateStrip : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _previewCode = "";
        private string _previewText = "";
        private int _rankIndex = 0; // 0 = 置顶, 1 = 靠前, 2 = 普通
        private bool _hasConflict = false;
        private string _conflictToolName = "";

        public string PreviewCode
        {
            get { return _previewCode; }
            set { _previewCode = value ?? ""; Invalidate(); }
        }

        public string PreviewText
        {
            get { return _previewText; }
            set { _previewText = value ?? ""; Invalidate(); }
        }

        public int RankIndex
        {
            get { return _rankIndex; }
            set { _rankIndex = Math.Max(0, Math.Min(2, value)); Invalidate(); }
        }

        public bool HasConflict
        {
            get { return _hasConflict; }
            set { _hasConflict = value; Invalidate(); }
        }

        public string ConflictToolName
        {
            get { return _conflictToolName; }
            set { _conflictToolName = value ?? ""; Invalidate(); }
        }

        public PhraseCandidateStrip()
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
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = UiDraw.GetScale(g, Font);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(4f, Width - 2f), Math.Max(4f, Height - 2f));
            float rad = 8f * s;
            using (var bgPath = UiDraw.CreateRoundedRect(rect, rad))
            using (var bgBr = new SolidBrush(_palette.SurfaceAlt))
            using (var bdPen = new Pen(_hasConflict ? _palette.DangerBorder : _palette.Hairline, 1f))
            {
                g.FillPath(bgBr, bgPath);
                g.DrawPath(bdPen, bgPath);
            }

            int padX = (int)Math.Round(12f * s);
            int padY = (int)Math.Round(5f * s);
            int innerH = Math.Max(16, Height - padY * 2);
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            TextFormatFlags drawFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

            using (var smallFont = new Font(Font.FontFamily, Math.Max(8.2f, Font.Size * 0.9f), FontStyle.Regular))
            using (var boldFont = new Font(Font.FontFamily, Math.Max(8.2f, Font.Size * 0.9f), FontStyle.Bold))
            using (var monoFont = UiDraw.CreateMonoFont(Math.Max(8.4f, Font.Size * 0.92f), FontStyle.Bold))
            {
                string hintText = _hasConflict
                    ? ("与「" + (string.IsNullOrEmpty(_conflictToolName) ? "内置工具" : _conflictToolName) + "」冲突")
                    : (_rankIndex == 0 ? "置顶优先第 1 位" : (_rankIndex == 1 ? "靠前候选排序" : "随词频自然排序"));
                Font hintFont = _hasConflict ? boldFont : smallFont;
                Size hintSz = TextRenderer.MeasureText(g, hintText, hintFont, new Size(400, innerH), measureFlags);
                int hintW = Math.Min(Width / 3, hintSz.Width + (int)Math.Round(6f * s));
                Rectangle hintRect = new Rectangle(Width - padX - hintW, padY, hintW, innerH);
                TextRenderer.DrawText(
                    g,
                    hintText,
                    hintFont,
                    hintRect,
                    _hasConflict ? _palette.Danger : _palette.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                int rightLimit = hintRect.Left - (int)Math.Round(10f * s);

                string prefixCap = "候选栏效果：";
                Size capSz = TextRenderer.MeasureText(g, prefixCap, smallFont, new Size(200, innerH), measureFlags);
                Rectangle capRect = new Rectangle(padX, padY, capSz.Width, innerH);
                TextRenderer.DrawText(g, prefixCap, smallFont, capRect, _palette.Muted, TextFormatFlags.Left | drawFlags);

                string codeRaw = string.IsNullOrWhiteSpace(_previewCode) ? "yx" : _previewCode.Trim();
                bool codeIsPlaceholder = string.IsNullOrWhiteSpace(_previewCode);
                if (codeRaw.Length > 10) codeRaw = codeRaw.Substring(0, 10) + "..";
                Size codeSz = TextRenderer.MeasureText(g, codeRaw, monoFont, new Size(140, innerH), measureFlags);
                int codePadX = (int)Math.Round(7f * s);
                int codeW = Math.Max((int)Math.Round(28f * s), codeSz.Width + codePadX * 2);
                int pillH = Math.Max(18, innerH - (int)Math.Round(2f * s));
                int pillY = (Height - pillH) / 2;
                Rectangle codeRect = new Rectangle(capRect.Right + (int)Math.Round(4f * s), pillY, codeW, pillH);

                if (codeRect.Right + 24 < rightLimit)
                {
                    Color cBg = _hasConflict ? _palette.DangerSoft : _palette.Surface;
                    Color cBd = _hasConflict ? _palette.DangerBorder : _palette.InputBorder;
                    Color cFg = _hasConflict ? _palette.Danger : (codeIsPlaceholder ? _palette.Muted : _palette.Ink);
                    using (var cp = UiDraw.CreateRoundedRect(new RectangleF(codeRect.X, codeRect.Y, codeRect.Width, codeRect.Height), 5f * s))
                    using (var cBr = new SolidBrush(cBg))
                    using (var cPen = new Pen(cBd, 1f))
                    {
                        g.FillPath(cBr, cp);
                        g.DrawPath(cPen, cp);
                    }
                    TextRenderer.DrawText(g, codeRaw, monoFont, codeRect, cFg, TextFormatFlags.HorizontalCenter | drawFlags);

                    int arrowW = (int)Math.Round(16f * s);
                    Rectangle arrowRect = new Rectangle(codeRect.Right + (int)Math.Round(4f * s), padY, arrowW, innerH);
                    TextRenderer.DrawText(g, "→", smallFont, arrowRect, _palette.Muted, TextFormatFlags.HorizontalCenter | drawFlags);

                    int curX = arrowRect.Right + (int)Math.Round(4f * s);
                    string textRaw = string.IsNullOrWhiteSpace(_previewText) ? "yourname@example.com" : _previewText.Trim();
                    bool textIsPlaceholder = string.IsNullOrWhiteSpace(_previewText);
                    if (textRaw.Length > 18) textRaw = textRaw.Substring(0, 17) + "…";

                    string[] labels = new string[3];
                    bool[] isUserTarget = new bool[3];
                    if (_rankIndex == 0)
                    {
                        labels[0] = "1. " + textRaw; isUserTarget[0] = true;
                        labels[1] = "2. 常用词"; isUserTarget[1] = false;
                        labels[2] = "3. 候选"; isUserTarget[2] = false;
                    }
                    else if (_rankIndex == 1)
                    {
                        labels[0] = "1. 常用词"; isUserTarget[0] = false;
                        labels[1] = "2. " + textRaw; isUserTarget[1] = true;
                        labels[2] = "3. 候选"; isUserTarget[2] = false;
                    }
                    else
                    {
                        labels[0] = "1. 常用词"; isUserTarget[0] = false;
                        labels[1] = "2. 候选"; isUserTarget[1] = false;
                        labels[2] = "3. " + textRaw; isUserTarget[2] = true;
                    }

                    int candPad = (int)Math.Round(8f * s);
                    int candGap = (int)Math.Round(8f * s);
                    for (int i = 0; i < 3; i++)
                    {
                        int remain = rightLimit - curX;
                        if (remain < (int)Math.Round(34f * s)) break;

                        Font fUse = (i == 0 || isUserTarget[i]) ? boldFont : smallFont;
                        Size lSz = TextRenderer.MeasureText(g, labels[i], fUse, new Size(remain, innerH), measureFlags);
                        int drawW = Math.Min(remain, lSz.Width + (isUserTarget[i] || i == 0 ? candPad * 2 : (int)Math.Round(4f * s)));
                        Rectangle candRect = new Rectangle(curX, pillY, drawW, pillH);

                        if (i == 0 && isUserTarget[0])
                        {
                            Color pBg = _hasConflict ? _palette.Danger : _palette.Accent;
                            if (textIsPlaceholder && !_hasConflict)
                            {
                                pBg = Color.FromArgb(185, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B);
                            }
                            using (var pp = UiDraw.CreateRoundedRect(new RectangleF(candRect.X, candRect.Y, candRect.Width, candRect.Height), 5f * s))
                            using (var pBr = new SolidBrush(pBg))
                            {
                                g.FillPath(pBr, pp);
                            }
                            TextRenderer.DrawText(g, labels[i], fUse, candRect, Color.White,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | drawFlags);
                        }
                        else if (i == 0)
                        {
                            using (var pp = UiDraw.CreateRoundedRect(new RectangleF(candRect.X, candRect.Y, candRect.Width, candRect.Height), 5f * s))
                            using (var pBr = new SolidBrush(_palette.PillTrack))
                            {
                                g.FillPath(pBr, pp);
                            }
                            TextRenderer.DrawText(g, labels[i], fUse, candRect, _palette.Muted,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | drawFlags);
                        }
                        else if (isUserTarget[i])
                        {
                            Color tBg = _hasConflict ? _palette.DangerSoft : (_rankIndex == 1 ? _palette.AccentSoft : _palette.Surface);
                            Color tBd = _hasConflict ? _palette.DangerBorder : (_rankIndex == 1 ? _palette.Accent : _palette.InputBorder);
                            Color tFg = _hasConflict ? _palette.Danger : (_rankIndex == 1 ? _palette.AccentInk : (textIsPlaceholder ? _palette.Muted : _palette.Ink));
                            using (var pp = UiDraw.CreateRoundedRect(new RectangleF(candRect.X, candRect.Y, candRect.Width, candRect.Height), 5f * s))
                            using (var pBr = new SolidBrush(tBg))
                            using (var pPen = new Pen(tBd, 1f))
                            {
                                g.FillPath(pBr, pp);
                                g.DrawPath(pPen, pp);
                            }
                            TextRenderer.DrawText(g, labels[i], fUse, candRect, tFg,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | drawFlags);
                        }
                        else
                        {
                            TextRenderer.DrawText(g, labels[i], fUse, candRect, _palette.Muted,
                                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | drawFlags);
                        }

                        curX = candRect.Right + candGap;
                    }
                }
            }
        }
    }

    public sealed class CustomPhraseListControl : Panel, IThemeable, IDpiScalable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private List<CustomPhraseEntry> _allEntries = new List<CustomPhraseEntry>();
        private readonly List<CustomPhraseEntry> _visibleEntries = new List<CustomPhraseEntry>();
        private readonly List<string> _visibleConflicts = new List<string>();
        private string _searchQuery = "";
        private Func<string, string> _conflictResolver;

        private int _scrollY = 0;
        private int _hoverRow = -1;
        private int _hoverAction = 0; // 0 = none, 1 = edit, 2 = delete
        private int _hoverStarter = -1;
        private bool _draggingThumb = false;
        private int _dragStartMouseY = 0;
        private int _dragStartScrollY = 0;

        private Rectangle[] _starterRects = new Rectangle[3];
        private static readonly string[] StarterCodes = new string[] { "yx", "sjh", "dz" };
        private static readonly string[] StarterTexts = new string[] { "yourname@example.com", "13800138000", "北京市朝阳区某某路" };
        private static readonly string[] StarterLabels = new string[] { "+ 常用邮箱 (yx)", "+ 手机号码 (sjh)", "+ 收货地址 (dz)" };

        private CustomPhraseEntry _editingEntry;
        private readonly Panel _editRowHost;
        private readonly ModernInputBox _editCode;
        private readonly ModernInputBox _editText;
        private readonly ModernSelect _editRank;
        private readonly ModernButton _btnEditSave;
        private readonly ModernButton _btnEditCancel;
        private readonly ModernToolTip _toolTip = new ModernToolTip();
        private string _lastTip = "";
        private Font _cachedEditFont;
        private Font _cachedEditMonoFont;
        private float _cachedEditFontSize = -1f;
        private float _cachedScale = 0f;
        private Font _cachedRowMonoFont;
        private float _cachedRowMonoPt = -1f;

        public event Action<CustomPhraseEntry, string, string, int> EntryEdited;
        public event Action<CustomPhraseEntry> EntryDeleted;
        public event Action<string, string> StarterChipClicked;

        public CustomPhraseListControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);

            _editRowHost = new Panel
            {
                Visible = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _editCode = new ModernInputBox { Visible = true, PlaceholderText = "编码" };
            _editText = new ModernInputBox { Visible = true, PlaceholderText = "短语内容" };
            _editRank = new ModernSelect { Visible = true };
            _editRank.AddRange(new object[] { "置顶 · 第1位", "靠前 · 前排", "普通 · 随词频" });
            _btnEditSave = new ModernButton { Visible = true, Text = "保存", Variant = ModernButtonVariant.Primary };
            _btnEditCancel = new ModernButton { Visible = true, Text = "取消", Variant = ModernButtonVariant.Secondary };

            _editCode.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    _editText.FocusInput();
                    _editText.InnerTextBox.SelectAll();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    CancelInlineEdit();
                }
            };
            _editText.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitInlineEdit();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    CancelInlineEdit();
                }
            };
            _btnEditSave.Click += delegate { CommitInlineEdit(); };
            _btnEditCancel.Click += delegate { CancelInlineEdit(); };

            _editRowHost.Controls.AddRange(new Control[] { _editCode, _editText, _editRank, _btnEditSave, _btnEditCancel });
            Controls.Add(_editRowHost);
            ApplyTheme(ThemePalette.Light);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _toolTip.Dispose(); } catch { }
                try { if (_cachedEditFont != null) _cachedEditFont.Dispose(); } catch { }
                try { if (_cachedEditMonoFont != null) _cachedEditMonoFont.Dispose(); } catch { }
                try { if (_cachedRowMonoFont != null) _cachedRowMonoFont.Dispose(); } catch { }
                _cachedEditFont = null;
                _cachedEditMonoFont = null;
                _cachedRowMonoFont = null;
            }
            base.Dispose(disposing);
        }

        public void ResetDpiScale()
        {
            _cachedScale = 0f;
            if (_cachedRowMonoFont != null) { try { _cachedRowMonoFont.Dispose(); } catch { } _cachedRowMonoFont = null; _cachedRowMonoPt = -1f; }
            if (_cachedEditFont != null) { try { _cachedEditFont.Dispose(); } catch { } _cachedEditFont = null; _cachedEditFontSize = -1f; }
            if (_cachedEditMonoFont != null) { try { _cachedEditMonoFont.Dispose(); } catch { } _cachedEditMonoFont = null; }
            ClampScroll();
            PositionInlineControls();
            Invalidate();
        }

        private float GetCachedScale()
        {
            if (!IsHandleCreated)
            {
                return Math.Max(1f, UiDraw.GetControlScale(this));
            }
            if (_cachedScale <= 0f)
            {
                _cachedScale = UiDraw.GetControlScale(this);
            }
            return _cachedScale;
        }

        private Font GetRowMonoFont()
        {
            float pt = Math.Max(8.5f, Font.Size * 0.92f);
            if (_cachedRowMonoFont == null || Math.Abs(_cachedRowMonoPt - pt) > 0.05f)
            {
                if (_cachedRowMonoFont != null) { try { _cachedRowMonoFont.Dispose(); } catch { } }
                _cachedRowMonoFont = UiDraw.CreateMonoFont(pt, FontStyle.Bold);
                _cachedRowMonoPt = pt;
            }
            return _cachedRowMonoFont;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _cachedScale = 0f;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            _toolTip.ApplyTheme(_palette);
            BackColor = _palette.Surface;
            ForeColor = _palette.Ink;
            _editRowHost.BackColor = _palette.AccentSoft;
            _editRowHost.ForeColor = _palette.Ink;
            _editCode.ApplyTheme(_palette);
            _editText.ApplyTheme(_palette);
            _editRank.ApplyTheme(_palette);
            _btnEditSave.ApplyTheme(_palette);
            _btnEditCancel.ApplyTheme(_palette);
            _editRowHost.Invalidate(true);
            Invalidate();
        }

        public void SetEnabledState(bool enabled)
        {
            Enabled = enabled;
            if (!enabled) CancelInlineEdit();
            _editCode.Enabled = enabled;
            _editText.Enabled = enabled;
            _editRank.Enabled = enabled;
            _btnEditSave.Enabled = enabled;
            _btnEditCancel.Enabled = enabled;
            Invalidate();
        }

        public void SetData(List<CustomPhraseEntry> allEntries, string searchQuery, Func<string, string> conflictResolver)
        {
            _allEntries = allEntries ?? new List<CustomPhraseEntry>();
            _searchQuery = (searchQuery ?? "").Trim();
            _conflictResolver = conflictResolver;

            _visibleEntries.Clear();
            _visibleConflicts.Clear();
            bool hasQuery = !string.IsNullOrEmpty(_searchQuery);
            for (int i = 0; i < _allEntries.Count; i++)
            {
                CustomPhraseEntry entry = _allEntries[i];
                if (entry == null) continue;
                if (hasQuery)
                {
                    bool matchCode = !string.IsNullOrEmpty(entry.Code) &&
                        entry.Code.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool matchText = !string.IsNullOrEmpty(entry.Text) &&
                        entry.Text.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!matchCode && !matchText) continue;
                }
                _visibleEntries.Add(entry);
                string conflict = _conflictResolver != null ? _conflictResolver(entry.Code) : null;
                _visibleConflicts.Add(conflict ?? "");
            }

            if (_editingEntry != null && !_visibleEntries.Contains(_editingEntry))
            {
                CancelInlineEdit();
            }
            else
            {
                ClampScroll();
                PositionInlineControls();
            }
            Invalidate();
        }

        public void CancelInlineEdit()
        {
            _editingEntry = null;
            _editRowHost.Visible = false;
            Invalidate();
        }

        public void StartInlineEditForAudit(int rowIdx)
        {
            StartInlineEdit(rowIdx);
        }

        private void StartInlineEdit(int rowIdx)
        {
            if (!Enabled || rowIdx < 0 || rowIdx >= _visibleEntries.Count) return;
            CustomPhraseEntry entry = _visibleEntries[rowIdx];
            _editingEntry = entry;
            _editCode.Text = entry.Code ?? "";
            _editText.Text = entry.Text ?? "";
            _editRank.SelectedIndex = CustomPhraseStore.WeightToRankIndex(entry.Weight);

            float s = GetCachedScale();
            int rowH = GetRowHeight(s);
            int rowTop = rowIdx * rowH;
            if (rowTop < _scrollY)
            {
                _scrollY = rowTop;
            }
            else if (rowTop + rowH > _scrollY + ClientSize.Height)
            {
                _scrollY = Math.Max(0, rowTop + rowH - ClientSize.Height + 4);
            }
            ClampScroll();
            PositionInlineControls();
            if (_editRowHost.Visible)
            {
                _editText.FocusInput();
                _editText.InnerTextBox.SelectAll();
            }
            Invalidate();
        }

        private void CommitInlineEdit()
        {
            if (_editingEntry == null) return;
            CustomPhraseEntry target = _editingEntry;
            string newCode = CustomPhraseStore.SanitizeField(_editCode.Text);
            string newText = CustomPhraseStore.SanitizeField(_editText.Text);
            int newRank = Math.Max(0, Math.Min(2, _editRank.SelectedIndex));

            if (string.IsNullOrEmpty(newCode))
            {
                _editCode.FocusInput();
                return;
            }
            if (string.IsNullOrEmpty(newText))
            {
                _editText.FocusInput();
                return;
            }

            CancelInlineEdit();
            if (EntryEdited != null)
            {
                EntryEdited(target, newCode, newText, newRank);
            }
        }

        private int GetRowHeight(float s)
        {
            return (int)Math.Round(42f * s);
        }

        private int GetTotalContentHeight(float s)
        {
            return _visibleEntries.Count * GetRowHeight(s);
        }

        private bool NeedsScrollbar(float s)
        {
            return GetTotalContentHeight(s) > Math.Max(1, ClientSize.Height - 2);
        }

        private void ClampScroll()
        {
            float s = GetCachedScale();
            int maxScroll = Math.Max(0, GetTotalContentHeight(s) - Math.Max(1, ClientSize.Height - 4));
            if (_scrollY < 0) _scrollY = 0;
            if (_scrollY > maxScroll) _scrollY = maxScroll;
        }

        private Rectangle GetScrollbarThumbRect(float s, out Rectangle trackRect)
        {
            int sbW = (int)Math.Round(10f * s);
            int pad = (int)Math.Round(4f * s);
            trackRect = new Rectangle(Math.Max(0, ClientSize.Width - sbW - 2), pad, sbW, Math.Max(16, ClientSize.Height - pad * 2));
            int totalH = GetTotalContentHeight(s);
            int viewH = Math.Max(1, ClientSize.Height - 4);
            if (totalH <= viewH) return Rectangle.Empty;

            int thumbH = Math.Max((int)Math.Round(26f * s), (int)Math.Round(trackRect.Height * (double)viewH / totalH));
            int maxTravel = Math.Max(1, trackRect.Height - thumbH);
            int maxScroll = Math.Max(1, totalH - viewH);
            int thumbY = trackRect.Y + (int)Math.Round(maxTravel * (double)_scrollY / maxScroll);
            return new Rectangle(trackRect.X + (int)Math.Round(2f * s), thumbY, Math.Max(4, trackRect.Width - (int)Math.Round(4f * s)), thumbH);
        }

        private void GetRowRects(int rowIdx, float s, int contentW, out Rectangle rowRect, out Rectangle codeRect, out Rectangle textRect, out Rectangle rankRect, out Rectangle editRect, out Rectangle delRect)
        {
            int rowH = GetRowHeight(s);
            int y = 2 + rowIdx * rowH - _scrollY;
            rowRect = new Rectangle(2, y, Math.Max(40, contentW - 4), rowH);

            int insetX = (int)Math.Round(12f * s);
            int btnW = (int)Math.Round(44f * s);
            int btnH = (int)Math.Round(24f * s);
            int gap = (int)Math.Round(6f * s);
            int btnY = y + (rowH - btnH) / 2;

            delRect = new Rectangle(Math.Max(insetX, contentW - insetX - btnW), btnY, btnW, btnH);
            editRect = new Rectangle(Math.Max(insetX, delRect.Left - gap - btnW), btnY, btnW, btnH);

            int rankW = (int)Math.Round(78f * s);
            int rankH = (int)Math.Round(22f * s);
            rankRect = new Rectangle(Math.Max(insetX, editRect.Left - (int)Math.Round(10f * s) - rankW), y + (rowH - rankH) / 2, rankW, rankH);

            CustomPhraseEntry entry = _visibleEntries[rowIdx];
            string conflict = (rowIdx < _visibleConflicts.Count) ? _visibleConflicts[rowIdx] : "";
            string codeDisp = (!string.IsNullOrEmpty(conflict) ? "! " : "") + (entry.Code ?? "");
            int minCodeW = (int)Math.Round(54f * s);
            int maxCodeW = (int)Math.Round(114f * s);
            int codeW = minCodeW;
            Font mf = GetRowMonoFont();
            Size cs = TextRenderer.MeasureText(codeDisp, mf, new Size(200, rowH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            codeW = Math.Max(minCodeW, Math.Min(maxCodeW, cs.Width + (int)Math.Round(14f * s)));
            int codeH = (int)Math.Round(24f * s);
            codeRect = new Rectangle(insetX, y + (rowH - codeH) / 2, codeW, codeH);

            int textX = codeRect.Right + (int)Math.Round(10f * s);
            int textW = Math.Max(30, rankRect.Left - (int)Math.Round(10f * s) - textX);
            textRect = new Rectangle(textX, y + 2, textW, rowH - 4);
        }

        private void PositionInlineControls()
        {
            if (_editingEntry == null)
            {
                _editRowHost.Visible = false;
                return;
            }
            int idx = _visibleEntries.IndexOf(_editingEntry);
            if (idx < 0)
            {
                CancelInlineEdit();
                return;
            }

            float s = GetCachedScale();
            int rowH = GetRowHeight(s);
            int sbW = NeedsScrollbar(s) ? (int)Math.Round(14f * s) : 0;
            int contentW = Math.Max(120, ClientSize.Width - sbW);
            int y = 2 + idx * rowH - _scrollY;
            bool inView = (y >= -4 && y + rowH <= ClientSize.Height + 4);

            if (!inView)
            {
                _editRowHost.Visible = false;
                return;
            }

            int hostH = rowH - (idx < _visibleEntries.Count - 1 ? 1 : 0);
            int hostW = Math.Max(40, contentW - 4);
            _editRowHost.BackColor = _palette.AccentSoft;
            _editRowHost.Bounds = new Rectangle(2, y, hostW, Math.Max(20, hostH));

            int insetX = (int)Math.Round(10f * s);
            int leftPad = Math.Max(4, insetX - 2);
            int ctrlH = (int)Math.Round(28f * s);
            int ctrlY = Math.Max(0, (_editRowHost.Height - ctrlH) / 2);
            int gap = (int)Math.Round(6f * s);

            int btnW = (int)Math.Round(48f * s);
            int cancelX = _editRowHost.Width - leftPad - btnW;
            int saveX = cancelX - gap - btnW;
            int rankW = (int)Math.Round(108f * s);
            int rankX = saveX - gap - rankW;
            int codeW = (int)Math.Round(80f * s);
            int textX = leftPad + codeW + gap;
            int textW = Math.Max((int)Math.Round(80f * s), rankX - gap - textX);

            float editPt = Math.Max(8.6f, Font.Size * 0.94f);
            if (_cachedEditFont == null || Math.Abs(_cachedEditFontSize - editPt) > 0.05f)
            {
                if (_cachedEditFont != null) { try { _cachedEditFont.Dispose(); } catch { } }
                if (_cachedEditMonoFont != null) { try { _cachedEditMonoFont.Dispose(); } catch { } }
                _cachedEditFont = new Font(Font.FontFamily, editPt, FontStyle.Regular);
                _cachedEditMonoFont = UiDraw.CreateMonoFont(editPt, FontStyle.Bold);
                _cachedEditFontSize = editPt;
            }
            _editCode.Font = _cachedEditMonoFont;
            _editText.Font = _cachedEditFont;
            _editRank.Font = _cachedEditFont;
            _btnEditSave.Font = _cachedEditFont;
            _btnEditCancel.Font = _cachedEditFont;

            _editCode.Bounds = new Rectangle(leftPad, ctrlY, codeW, ctrlH);
            _editText.Bounds = new Rectangle(textX, ctrlY, textW, ctrlH);
            _editRank.Bounds = new Rectangle(rankX, ctrlY, rankW, ctrlH);
            _btnEditSave.Bounds = new Rectangle(saveX, ctrlY, btnW, ctrlH);
            _btnEditCancel.Bounds = new Rectangle(cancelX, ctrlY, btnW, ctrlH);
            _editRowHost.Visible = true;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            _cachedScale = 0f;
            PositionInlineControls();
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            ClampScroll();
            PositionInlineControls();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float s = GetCachedScale();
            if (!NeedsScrollbar(s)) return;
            int step = Math.Max(20, GetRowHeight(s));
            _scrollY -= (e.Delta > 0 ? step : -step);
            ClampScroll();
            PositionInlineControls();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverRow = -1;
            _hoverAction = 0;
            _hoverStarter = -1;
            Cursor = Cursors.Default;
            SetToolTipSafe("");
            Invalidate();
        }

        private void SetToolTipSafe(string tip)
        {
            string clean = tip ?? "";
            if (_lastTip != clean)
            {
                _lastTip = clean;
                _toolTip.SetToolTip(this, clean);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float s = GetCachedScale();

            if (_draggingThumb)
            {
                Rectangle trackR;
                Rectangle thumbR = GetScrollbarThumbRect(s, out trackR);
                int totalH = GetTotalContentHeight(s);
                int viewH = Math.Max(1, ClientSize.Height - 4);
                int maxScroll = Math.Max(1, totalH - viewH);
                int maxTravel = Math.Max(1, trackR.Height - thumbR.Height);
                int dy = e.Y - _dragStartMouseY;
                _scrollY = _dragStartScrollY + (int)Math.Round(dy * (double)maxScroll / maxTravel);
                ClampScroll();
                PositionInlineControls();
                Invalidate();
                return;
            }

            if (_visibleEntries.Count == 0 && _allEntries.Count == 0)
            {
                int nextStarter = -1;
                for (int i = 0; i < _starterRects.Length; i++)
                {
                    if (_starterRects[i].Contains(e.Location))
                    {
                        nextStarter = i;
                        break;
                    }
                }
                if (_hoverStarter != nextStarter)
                {
                    _hoverStarter = nextStarter;
                    Invalidate();
                }
                Cursor = (Enabled && nextStarter >= 0) ? Cursors.Hand : Cursors.Default;
                SetToolTipSafe(nextStarter >= 0 ? "点击填入此短语模板，填写后按回车或点击添加" : "");
                return;
            }

            bool hasSb = NeedsScrollbar(s);
            int sbW = hasSb ? (int)Math.Round(14f * s) : 0;
            int contentW = Math.Max(120, ClientSize.Width - sbW);

            int nextRow = -1;
            int nextAct = 0;
            string tip = "";

            if (e.X < contentW && e.Y >= 2 && e.Y < ClientSize.Height - 2)
            {
                int rowH = GetRowHeight(s);
                int idx = (e.Y - 2 + _scrollY) / rowH;
                if (idx >= 0 && idx < _visibleEntries.Count)
                {
                    nextRow = idx;
                    if (_editingEntry == null || !object.ReferenceEquals(_editingEntry, _visibleEntries[idx]))
                    {
                        Rectangle rowR, codeR, textR, rankR, editR, delR;
                        GetRowRects(idx, s, contentW, out rowR, out codeR, out textR, out rankR, out editR, out delR);
                        if (editR.Contains(e.Location)) nextAct = 1;
                        else if (delR.Contains(e.Location)) nextAct = 2;
                        else
                        {
                            string conflict = (idx < _visibleConflicts.Count) ? _visibleConflicts[idx] : "";
                            if (codeR.Contains(e.Location) && !string.IsNullOrEmpty(conflict))
                            {
                                tip = string.Format("编码「{0}」与已启用的内置工具「{1}」重名，可能优先触发内置工具", _visibleEntries[idx].Code, conflict);
                            }
                            else if (textR.Contains(e.Location))
                            {
                                tip = _visibleEntries[idx].Text ?? "";
                            }
                        }
                    }
                }
            }

            if (_hoverRow != nextRow || _hoverAction != nextAct)
            {
                _hoverRow = nextRow;
                _hoverAction = nextAct;
                Invalidate();
            }
            Cursor = (Enabled && (nextAct > 0 || nextRow >= 0)) ? Cursors.Hand : Cursors.Default;
            SetToolTipSafe(tip);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();

            float s = GetCachedScale();
            if (NeedsScrollbar(s))
            {
                Rectangle trackR;
                Rectangle thumbR = GetScrollbarThumbRect(s, out trackR);
                if (thumbR.Contains(e.Location))
                {
                    _draggingThumb = true;
                    _dragStartMouseY = e.Y;
                    _dragStartScrollY = _scrollY;
                    Capture = true;
                    return;
                }
                if (trackR.Contains(e.Location))
                {
                    int step = Math.Max(40, ClientSize.Height - GetRowHeight(s));
                    _scrollY += (e.Y < thumbR.Y ? -step : step);
                    ClampScroll();
                    PositionInlineControls();
                    Invalidate();
                    return;
                }
            }

            if (_visibleEntries.Count == 0 && _allEntries.Count == 0)
            {
                for (int i = 0; i < _starterRects.Length; i++)
                {
                    if (_starterRects[i].Contains(e.Location))
                    {
                        if (StarterChipClicked != null)
                        {
                            StarterChipClicked(StarterCodes[i], StarterTexts[i]);
                        }
                        return;
                    }
                }
                return;
            }

            bool hasSb = NeedsScrollbar(s);
            int sbW = hasSb ? (int)Math.Round(14f * s) : 0;
            int contentW = Math.Max(120, ClientSize.Width - sbW);
            int rowH = GetRowHeight(s);
            int idx = (e.Y - 2 + _scrollY) / rowH;
            if (idx < 0 || idx >= _visibleEntries.Count)
            {
                if (_editingEntry != null) CancelInlineEdit();
                return;
            }

            CustomPhraseEntry clickedEntry = _visibleEntries[idx];
            if (_editingEntry != null && object.ReferenceEquals(_editingEntry, clickedEntry))
            {
                return;
            }

            Rectangle rowR, codeR, textR, rankR, editR, delR;
            GetRowRects(idx, s, contentW, out rowR, out codeR, out textR, out rankR, out editR, out delR);
            if (delR.Contains(e.Location))
            {
                if (object.ReferenceEquals(_editingEntry, clickedEntry)) CancelInlineEdit();
                if (EntryDeleted != null) EntryDeleted(clickedEntry);
                return;
            }
            if (editR.Contains(e.Location) || rowR.Contains(e.Location))
            {
                StartInlineEdit(idx);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingThumb)
            {
                _draggingThumb = false;
                Capture = false;
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_draggingThumb)
            {
                _draggingThumb = false;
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

            RectangleF outerRect = new RectangleF(0.5f, 0.5f, Math.Max(4f, Width - 2f), Math.Max(4f, Height - 2f));
            using (var outerPath = UiDraw.CreateRoundedRect(outerRect, 8f * s))
            using (var outerBr = new SolidBrush(_palette.Surface))
            using (var outerPen = new Pen(_palette.Hairline, 1f))
            {
                g.FillPath(outerBr, outerPath);
                g.DrawPath(outerPen, outerPath);
            }

            if (_visibleEntries.Count == 0)
            {
                PaintEmptyState(g, s);
                return;
            }

            Region prevClip = g.Clip;
            try
            {
                g.SetClip(new Rectangle(2, 2, Math.Max(1, ClientSize.Width - 4), Math.Max(1, ClientSize.Height - 4)));

            bool hasSb = NeedsScrollbar(s);
            int sbW = hasSb ? (int)Math.Round(14f * s) : 0;
            int contentW = Math.Max(120, ClientSize.Width - sbW);
            int rowH = GetRowHeight(s);
            int firstIdx = Math.Max(0, _scrollY / rowH);
            int lastIdx = Math.Min(_visibleEntries.Count - 1, (_scrollY + ClientSize.Height) / rowH + 1);
            int sepInset = (int)Math.Round(12f * s);

            Font monoFont = GetRowMonoFont();
            using (var textFont = new Font(Font.FontFamily, Math.Max(8.8f, Font.Size * 0.96f), FontStyle.Regular))
            using (var smallFont = new Font(Font.FontFamily, Math.Max(7.8f, Font.Size * 0.84f), FontStyle.Regular))
            using (var smallBold = new Font(Font.FontFamily, Math.Max(7.8f, Font.Size * 0.84f), FontStyle.Bold))
            using (var sepPen = new Pen(_palette.Hairline, 1f))
            {
                TextFormatFlags drawCenter = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                TextFormatFlags drawLeft = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

                for (int i = firstIdx; i <= lastIdx; i++)
                {
                    CustomPhraseEntry entry = _visibleEntries[i];
                    bool isEditing = (_editingEntry != null && object.ReferenceEquals(_editingEntry, entry));
                    Rectangle rowR, codeR, textR, rankR, editR, delR;
                    GetRowRects(i, s, contentW, out rowR, out codeR, out textR, out rankR, out editR, out delR);

                    if (isEditing)
                    {
                        using (var edBr = new SolidBrush(_palette.AccentSoft))
                        {
                            g.FillRectangle(edBr, new Rectangle(2, rowR.Y, contentW - 4, rowR.Height));
                        }
                    }
                    else if (i == _hoverRow)
                    {
                        using (var hovBr = new SolidBrush(_palette.SurfaceAlt))
                        {
                            g.FillRectangle(hovBr, new Rectangle(2, rowR.Y, contentW - 4, rowR.Height));
                        }
                    }

                    if (!isEditing)
                    {
                        string conflict = (i < _visibleConflicts.Count) ? _visibleConflicts[i] : "";
                        bool hasConf = !string.IsNullOrEmpty(conflict);
                        string codeDisp = (hasConf ? "! " : "") + (entry.Code ?? "");
                        Color cBg = hasConf ? _palette.DangerSoft : _palette.AccentSoft;
                        Color cBd = hasConf ? _palette.DangerBorder : Color.FromArgb(45, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B);
                        Color cFg = hasConf ? _palette.Danger : _palette.AccentInk;
                        using (var cp = UiDraw.CreateRoundedRect(new RectangleF(codeR.X, codeR.Y, codeR.Width, codeR.Height), 5f * s))
                        using (var cBr = new SolidBrush(cBg))
                        using (var cPen = new Pen(cBd, 1f))
                        {
                            g.FillPath(cBr, cp);
                            g.DrawPath(cPen, cp);
                        }
                        TextRenderer.DrawText(g, codeDisp, monoFont, codeR, cFg, drawCenter);

                        TextRenderer.DrawText(g, entry.Text ?? "", textFont, textR, _palette.Ink, drawLeft);

                        int rankIdx = CustomPhraseStore.WeightToRankIndex(entry.Weight);
                        string rankText = CustomPhraseStore.RankIndexToLabel(rankIdx) + " · " + entry.Weight;
                        Color rBg = (rankIdx == 0) ? _palette.AccentSoft : (rankIdx == 1 ? _palette.PillTrack : _palette.SurfaceAlt);
                        Color rBd = (rankIdx == 0) ? Color.FromArgb(65, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B) : _palette.Hairline;
                        Color rFg = (rankIdx == 0) ? _palette.AccentInk : (rankIdx == 1 ? _palette.Ink : _palette.Muted);
                        using (var rp = UiDraw.CreateRoundedRect(new RectangleF(rankR.X, rankR.Y, rankR.Width, rankR.Height), rankR.Height / 2f))
                        using (var rBr = new SolidBrush(rBg))
                        using (var rPen = new Pen(rBd, 1f))
                        {
                            g.FillPath(rBr, rp);
                            g.DrawPath(rPen, rp);
                        }
                        TextRenderer.DrawText(g, rankText, rankIdx == 0 ? smallBold : smallFont, rankR, rFg, drawCenter);

                        bool hovEdit = (i == _hoverRow && _hoverAction == 1);
                        Color eBg = hovEdit ? _palette.AccentSoft : _palette.Surface;
                        Color eBd = hovEdit ? _palette.Accent : _palette.Hairline;
                        Color eFg = hovEdit ? _palette.AccentInk : _palette.Muted;
                        using (var ep = UiDraw.CreateRoundedRect(new RectangleF(editR.X, editR.Y, editR.Width, editR.Height), 5f * s))
                        using (var eBr = new SolidBrush(eBg))
                        using (var ePen = new Pen(eBd, 1f))
                        {
                            g.FillPath(eBr, ep);
                            g.DrawPath(ePen, ep);
                        }
                        TextRenderer.DrawText(g, "编辑", smallFont, editR, eFg, drawCenter);

                        bool hovDel = (i == _hoverRow && _hoverAction == 2);
                        Color dBg = hovDel ? _palette.DangerSoft : _palette.Surface;
                        Color dBd = hovDel ? _palette.DangerBorder : _palette.Hairline;
                        Color dFg = hovDel ? _palette.Danger : _palette.Muted;
                        using (var dp = UiDraw.CreateRoundedRect(new RectangleF(delR.X, delR.Y, delR.Width, delR.Height), 5f * s))
                        using (var dBr = new SolidBrush(dBg))
                        using (var dPen = new Pen(dBd, 1f))
                        {
                            g.FillPath(dBr, dp);
                            g.DrawPath(dPen, dp);
                        }
                        TextRenderer.DrawText(g, "删除", smallFont, delR, dFg, drawCenter);
                    }

                    if (i < _visibleEntries.Count - 1)
                    {
                        g.DrawLine(sepPen, sepInset, rowR.Bottom - 1, contentW - sepInset, rowR.Bottom - 1);
                    }
                }
            }

            if (hasSb)
            {
                Rectangle trackR;
                Rectangle thumbR = GetScrollbarThumbRect(s, out trackR);
                if (!thumbR.IsEmpty)
                {
                    Color thumbColor = Color.FromArgb(_palette.IsDark ? 120 : 95, _palette.Muted.R, _palette.Muted.G, _palette.Muted.B);
                    using (var tp = UiDraw.CreateRoundedRect(new RectangleF(thumbR.X, thumbR.Y, thumbR.Width, thumbR.Height), thumbR.Width / 2f))
                    using (var tBr = new SolidBrush(thumbColor))
                    {
                        g.FillPath(tBr, tp);
                    }
                }
            }

            }
            finally
            {
                g.Clip = prevClip;
                if (prevClip != null) prevClip.Dispose();
            }
        }

        private void PaintEmptyState(Graphics g, float s)
        {
            bool isSearchEmpty = (_allEntries.Count > 0 && !string.IsNullOrEmpty(_searchQuery));
            string title = isSearchEmpty ? "未找到匹配的自定义短语" : "还没有添加自定义短语";
            string sub = isSearchEmpty
                ? "请尝试清空搜索关键词或更换编码关键字"
                : "把常用邮箱、手机号或地址配成短编码，打字时一键上屏；也可点击下方模板快速试用：";

            using (var titleFont = new Font(Font.FontFamily, Math.Max(9.6f, Font.Size * 1.06f), FontStyle.Bold))
            using (var subFont = new Font(Font.FontFamily, Math.Max(8.4f, Font.Size * 0.9f), FontStyle.Regular))
            using (var chipFont = new Font(Font.FontFamily, Math.Max(8.4f, Font.Size * 0.9f), FontStyle.Regular))
            {
                int blockH = isSearchEmpty ? (int)Math.Round(56f * s) : (int)Math.Round(102f * s);
                int topY = Math.Max((int)Math.Round(18f * s), (Height - blockH) / 2);

                Rectangle titleR = new Rectangle(16, topY, Math.Max(80, Width - 32), (int)Math.Round(24f * s));
                TextRenderer.DrawText(g, title, titleFont, titleR, _palette.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                Rectangle subR = new Rectangle(16, titleR.Bottom + (int)Math.Round(4f * s), Math.Max(80, Width - 32), (int)Math.Round(20f * s));
                TextRenderer.DrawText(g, sub, subFont, subR, _palette.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                if (isSearchEmpty)
                {
                    for (int i = 0; i < _starterRects.Length; i++) _starterRects[i] = Rectangle.Empty;
                    return;
                }

                int chipH = (int)Math.Round(30f * s);
                int chipGap = (int)Math.Round(10f * s);
                int chipPad = (int)Math.Round(12f * s);
                int[] chipWidths = new int[StarterLabels.Length];
                int totalW = 0;
                for (int i = 0; i < StarterLabels.Length; i++)
                {
                    Size sz = TextRenderer.MeasureText(g, StarterLabels[i], chipFont, new Size(300, chipH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    chipWidths[i] = sz.Width + chipPad * 2;
                    totalW += chipWidths[i];
                }
                totalW += chipGap * (StarterLabels.Length - 1);

                int curX = Math.Max(12, (Width - totalW) / 2);
                int chipY = subR.Bottom + (int)Math.Round(14f * s);
                for (int i = 0; i < StarterLabels.Length; i++)
                {
                    Rectangle r = new Rectangle(curX, chipY, chipWidths[i], chipH);
                    _starterRects[i] = r;
                    bool hov = (_hoverStarter == i);
                    Color cBg = hov ? _palette.AccentSoft : _palette.SurfaceAlt;
                    Color cBd = hov ? _palette.Accent : _palette.Hairline;
                    Color cFg = hov ? _palette.AccentInk : _palette.Ink;
                    using (var cp = UiDraw.CreateRoundedRect(new RectangleF(r.X, r.Y, r.Width, r.Height), chipH / 2f))
                    using (var cBr = new SolidBrush(cBg))
                    using (var cPen = new Pen(cBd, 1f))
                    {
                        g.FillPath(cBr, cp);
                        g.DrawPath(cPen, cp);
                    }
                    TextRenderer.DrawText(g, StarterLabels[i], chipFont, r, cFg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    curX = r.Right + chipGap;
                }
            }
        }
    }
}
