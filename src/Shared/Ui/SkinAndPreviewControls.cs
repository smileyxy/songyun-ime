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
    public sealed class LiveCandidatePreview : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _themePreset = "wechat";
        private bool _horizontalLayout = true;
        private int _pageSize = 5;
        private int _fontPoint = 13;
        private int _cornerRadius = 8;
        private string _paddingPreset = "balanced";
        private int _shadowRadius = 0;
        private bool _inlinePreedit = true;
        private bool _emojiEnabled = true;
        private bool _previewDarkBackdrop = false;
        private string _asciiTipStyle = "bilingual";
        private int _asciiTipDurationMs = 500;
        private bool _showAsciiTipBadge = false;
        private string _labelFormatStyle = "dot";
        private string _hoverType = "semi_hilite";
        private bool _compactMode = false;
        private int _hoverIndex = -1;
        private int _lastCandidateBottom = 0;
        private int _minAdjacentPillGap = 999;
        private Rectangle[] _itemRects = new Rectangle[0];
        private static int _pingFangAvailable = -1;

        private Rectangle _backdropBtnLightRect;
        private Rectangle _backdropBtnDarkRect;
        private bool _backdropHoverLight = false;
        private bool _backdropHoverDark = false;

        public string ThemePreset { get { return _themePreset; } set { _themePreset = InstalledState.SanitizeThemePreset(value); Invalidate(); } }
        public bool HorizontalLayout { get { return _horizontalLayout; } set { _horizontalLayout = value; Invalidate(); } }
        public int PageSize { get { return _pageSize; } set { _pageSize = Math.Max(3, Math.Min(9, value)); Invalidate(); } }
        public int FontPoint { get { return _fontPoint; } set { _fontPoint = Math.Max(10, Math.Min(24, value)); Invalidate(); } }
        public int CornerRadius { get { return _cornerRadius; } set { _cornerRadius = Math.Max(0, Math.Min(16, value)); Invalidate(); } }
        public string PaddingPreset { get { return _paddingPreset; } set { _paddingPreset = InstalledState.SanitizePaddingPreset(value); Invalidate(); } }
        public int ShadowRadius { get { return _shadowRadius; } set { _shadowRadius = Math.Max(0, Math.Min(16, value)); Invalidate(); } }
        public bool InlinePreedit { get { return _inlinePreedit; } set { _inlinePreedit = value; Invalidate(); } }
        public bool EmojiEnabled { get { return _emojiEnabled; } set { _emojiEnabled = value; Invalidate(); } }
        public bool PreviewDarkBackdrop { get { return _previewDarkBackdrop; } set { _previewDarkBackdrop = value; Invalidate(); } }
        public string AsciiTipStyle { get { return _asciiTipStyle; } set { _asciiTipStyle = InstalledState.SanitizeAsciiTipStyle(value); Invalidate(); } }
        public int AsciiTipDurationMs { get { return _asciiTipDurationMs; } set { _asciiTipDurationMs = InstalledState.SanitizeAsciiTipDurationMs(value); Invalidate(); } }
        public bool ShowAsciiTipBadge { get { return _showAsciiTipBadge; } set { _showAsciiTipBadge = value; Invalidate(); } }
        public string LabelFormatStyle { get { return _labelFormatStyle; } set { _labelFormatStyle = InstalledState.SanitizeLabelFormatStyle(value); Invalidate(); } }
        public string HoverType { get { return _hoverType; } set { _hoverType = InstalledState.SanitizeHoverType(value); Invalidate(); } }
        public bool CompactMode { get { return _compactMode; } set { _compactMode = value; Invalidate(); } }
        public int LastCandidateBottom { get { return _lastCandidateBottom; } }
        public int MinAdjacentPillGap { get { return _minAdjacentPillGap; } }

        private static string ResolveCandidateFontName(bool isAppleSkin)
        {
            if (isAppleSkin)
            {
                if (_pingFangAvailable < 0)
                {
                    try
                    {
                        using (var cols = new InstalledFontCollection())
                        {
                            bool found = false;
                            FontFamily[] fams = cols.Families;
                            for (int i = 0; i < fams.Length; i++)
                            {
                                string n = fams[i].Name;
                                if (string.Equals(n, "PingFang SC", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(n, "苹方-简", StringComparison.OrdinalIgnoreCase))
                                {
                                    found = true;
                                    break;
                                }
                            }
                            _pingFangAvailable = found ? 1 : 0;
                        }
                    }
                    catch { _pingFangAvailable = 0; }
                }
                if (_pingFangAvailable == 1) return "PingFang SC";
            }
            return "Microsoft YaHei UI";
        }

        public LiveCandidatePreview()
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_backdropBtnLightRect.Contains(e.Location)) { _previewDarkBackdrop = false; Invalidate(); }
                else if (_backdropBtnDarkRect.Contains(e.Location)) { _previewDarkBackdrop = true; Invalidate(); }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int nextHover = -1;
            bool overLight = _backdropBtnLightRect.Contains(e.Location);
            bool overDark = !overLight && _backdropBtnDarkRect.Contains(e.Location);
            bool overToggle = overLight || overDark;
            if (!overToggle && _itemRects != null)
            {
                for (int i = 0; i < _itemRects.Length; i++)
                {
                    if (_itemRects[i].Contains(e.Location))
                    {
                        nextHover = i;
                        break;
                    }
                }
            }
            Cursor = (overToggle || nextHover >= 0) ? Cursors.Hand : Cursors.Default;
            if (nextHover != _hoverIndex || overLight != _backdropHoverLight || overDark != _backdropHoverDark)
            {
                _hoverIndex = nextHover;
                _backdropHoverLight = overLight;
                _backdropHoverDark = overDark;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            Cursor = Cursors.Default;
            if (_hoverIndex != -1 || _backdropHoverLight || _backdropHoverDark)
            {
                _hoverIndex = -1;
                _backdropHoverLight = false;
                _backdropHoverDark = false;
                Invalidate();
            }
            base.OnMouseLeave(e);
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

            Color stageInk = _previewDarkBackdrop ? Color.FromArgb(236, 239, 244) : Color.FromArgb(30, 33, 38);
            Color stageMuted = _previewDarkBackdrop ? Color.FromArgb(156, 163, 175) : Color.FromArgb(100, 106, 114);
            RectangleF stageRect = new RectangleF(0f, 0f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f));

            Color baseTop = _previewDarkBackdrop ? Color.FromArgb(23, 26, 31) : Color.FromArgb(251, 251, 249);
            Color baseBot = _previewDarkBackdrop ? Color.FromArgb(17, 19, 23) : Color.FromArgb(240, 241, 236);
            Color auraA, auraB;
            if (_themePreset == "apple_sequoia" || _themePreset == "apple_glass")
            {
                auraA = _previewDarkBackdrop ? Color.FromArgb(42, 10, 132, 255) : Color.FromArgb(38, 116, 176, 255);
                auraB = _previewDarkBackdrop ? Color.FromArgb(28, 94, 92, 230) : Color.FromArgb(38, 186, 214, 248);
            }
            else if (_themePreset == "apple_graphite")
            {
                auraA = _previewDarkBackdrop ? Color.FromArgb(30, 108, 110, 120) : Color.FromArgb(26, 148, 152, 162);
                auraB = _previewDarkBackdrop ? Color.FromArgb(24, 68, 70, 78) : Color.FromArgb(30, 210, 214, 224);
            }
            else if (_themePreset == "peach_blossom")
            {
                auraA = _previewDarkBackdrop ? Color.FromArgb(42, 255, 122, 107) : Color.FromArgb(44, 255, 166, 142);
                auraB = _previewDarkBackdrop ? Color.FromArgb(28, 186, 118, 144) : Color.FromArgb(46, 255, 220, 200);
            }
            else if (_themePreset == "lilac_mist")
            {
                auraA = _previewDarkBackdrop ? Color.FromArgb(42, 139, 108, 246) : Color.FromArgb(40, 182, 162, 252);
                auraB = _previewDarkBackdrop ? Color.FromArgb(28, 212, 146, 224) : Color.FromArgb(44, 232, 206, 248);
            }
            else
            {
                auraA = _previewDarkBackdrop ? Color.FromArgb(30, 35, 181, 124) : Color.FromArgb(24, 15, 122, 82);
                auraB = _previewDarkBackdrop ? Color.FromArgb(24, 38, 62, 50) : Color.FromArgb(34, 196, 212, 198);
            }

            using (var sp = UiDraw.CreateRoundedRect(stageRect, 10f * scale))
            using (var baseBr = new LinearGradientBrush(stageRect, baseTop, baseBot, 135f))
            using (var sPen = new Pen(_previewDarkBackdrop ? Color.FromArgb(44, 48, 54) : _palette.Hairline, 1f))
            {
                g.FillPath(baseBr, sp);
                g.SetClip(sp);
                DrawFeatheredAura(g, new RectangleF(-Width * 0.14f, Height * 0.20f, Width * 0.72f, Height * 1.15f), auraA);
                DrawFeatheredAura(g, new RectangleF(Width * 0.44f, -Height * 0.30f, Width * 0.70f, Height * 1.05f), auraB);
                g.ResetClip();
                g.DrawPath(sPen, sp);
            }

            int padX = (int)Math.Round((_compactMode ? 14f : 16f) * scale);
            int padTop = (int)Math.Round((_compactMode ? 8f : 9f) * scale);
            int headerH = (int)Math.Round((_compactMode ? 22f : 24f) * scale);

            // Top-right light/dark backdrop toggle pill
            int toggleW = (int)Math.Round(112f * scale);
            int toggleH = (int)Math.Round(22f * scale);
            Rectangle toggleRect = new Rectangle(Width - padX - toggleW, padTop, toggleW, toggleH);
            Color toggleTrack = _previewDarkBackdrop ? Color.FromArgb(35, 42, 54) : Color.FromArgb(224, 230, 234);
            RectangleF toggleRectF = new RectangleF(toggleRect.X, toggleRect.Y, Math.Max(4f, toggleRect.Width - 1f), Math.Max(4f, toggleRect.Height - 1f));
            using (var tp = UiDraw.CreateRoundedRect(toggleRectF, 6f * scale))
            using (var tb = new SolidBrush(toggleTrack))
            using (var tPen = new Pen(_previewDarkBackdrop ? Color.FromArgb(54, 63, 78) : Color.FromArgb(208, 214, 218), 1f))
            {
                g.FillPath(tb, tp);
                g.DrawPath(tPen, tp);
            }
            int halfW = toggleW / 2 - 2;
            _backdropBtnLightRect = new Rectangle(toggleRect.X + 2, toggleRect.Y + 2, halfW, toggleH - 4);
            _backdropBtnDarkRect = new Rectangle(toggleRect.X + 2 + halfW, toggleRect.Y + 2, halfW, toggleH - 4);

            if ((_previewDarkBackdrop && _backdropHoverLight) || (!_previewDarkBackdrop && _backdropHoverDark))
            {
                Rectangle hRect = _previewDarkBackdrop ? _backdropBtnLightRect : _backdropBtnDarkRect;
                using (var hp = UiDraw.CreateRoundedRect(hRect, 4f * scale))
                using (var hBr = new SolidBrush(Color.FromArgb(_previewDarkBackdrop ? 24 : 18, _previewDarkBackdrop ? 255 : 0, _previewDarkBackdrop ? 255 : 0, _previewDarkBackdrop ? 255 : 0)))
                {
                    g.FillPath(hBr, hp);
                }
            }

            Rectangle activePill = _previewDarkBackdrop ? _backdropBtnDarkRect : _backdropBtnLightRect;
            RectangleF activePillF = new RectangleF(activePill.X, activePill.Y, Math.Max(2f, activePill.Width - 1f), Math.Max(2f, activePill.Height - 1f));
            using (var ap = UiDraw.CreateRoundedRect(activePillF, 4f * scale))
            using (var ab = new SolidBrush(_previewDarkBackdrop ? Color.FromArgb(51, 65, 85) : Color.White))
            using (var aPen = new Pen(_previewDarkBackdrop ? Color.FromArgb(72, 88, 112) : Color.FromArgb(206, 211, 218), 1f))
            {
                g.FillPath(ab, ap);
                g.DrawPath(aPen, ap);
            }
            TextRenderer.DrawText(g, "浅色底", Font, _backdropBtnLightRect, (!_previewDarkBackdrop || _backdropHoverLight) ? stageInk : stageMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "深色底", Font, _backdropBtnDarkRect, (_previewDarkBackdrop || _backdropHoverDark) ? stageInk : stageMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            // S1 subtle macOS window bar: 3 traffic dots + context caption + subtle bottom rule
            float dotD = (_compactMode ? 6.5f : 7.5f) * scale;
            float dotGap = 4.5f * scale;
            float dotY = padTop + (headerH - dotD) / 2f;
            Color[] dotColors = new Color[]
            {
                Color.FromArgb(215, 255, 95, 87),
                Color.FromArgb(215, 254, 188, 46),
                Color.FromArgb(215, 40, 200, 64)
            };
            float dx = padX;
            for (int dIdx = 0; dIdx < dotColors.Length; dIdx++)
            {
                using (var dBr = new SolidBrush(dotColors[dIdx]))
                {
                    g.FillEllipse(dBr, dx, dotY, dotD, dotD);
                }
                dx += dotD + dotGap;
            }

            string fmtDesc = _labelFormatStyle == "nodot" ? "无点序号" : "圆点序号";
            string skinDisplay = GetSkinDisplayName(_themePreset);
            string summary = _compactMode
                ? string.Format("备忘录 · {0} · 悬停第 2~5 词测试反馈", skinDisplay)
                : string.Format("备忘录 · {0} · {1}pt · 圆角 {2}px · {3} · 阴影 {4}", skinDisplay, _fontPoint, _cornerRadius, fmtDesc, _shadowRadius);
            int capLeft = (int)Math.Ceiling(dx + 6f * scale);
            Rectangle capRect = new Rectangle(capLeft, padTop, Math.Max(20, toggleRect.Left - capLeft - (int)Math.Round(10f * scale)), headerH);
            TextRenderer.DrawText(g, summary, Font, capRect, stageMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            int barLineY = padTop + headerH + (int)Math.Round(3f * scale);
            if (!_compactMode)
            {
                using (var sepPen = new Pen(Color.FromArgb(_previewDarkBackdrop ? 26 : 18, 128, 132, 140), 1f))
                {
                    g.DrawLine(sepPen, padX, barLineY, Width - padX, barLineY);
                }
            }

            // Resolve candidate bar colors matching RimeCore.cs schemes
            Color winBg, winBorder, winText, hlBg, hlText, labelText, hlLabelText;
            if (_themePreset == "apple_sequoia")
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(237, 36, 36, 38); winBorder = Color.FromArgb(58, 58, 61);
                    winText = Color.FromArgb(245, 245, 247); hlBg = Color.FromArgb(10, 132, 255); hlText = Color.White;
                    labelText = Color.FromArgb(152, 152, 157); hlLabelText = Color.FromArgb(222, 255, 255, 255);
                }
                else
                {
                    winBg = Color.FromArgb(237, 245, 245, 247); winBorder = Color.FromArgb(210, 210, 215);
                    winText = Color.FromArgb(29, 29, 31); hlBg = Color.FromArgb(0, 122, 255); hlText = Color.White;
                    labelText = Color.FromArgb(134, 134, 139); hlLabelText = Color.FromArgb(222, 255, 255, 255);
                }
            }
            else if (_themePreset == "apple_glass")
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(219, 28, 28, 30); winBorder = Color.FromArgb(204, 72, 72, 74);
                    winText = Color.FromArgb(245, 245, 247); hlBg = Color.FromArgb(235, 10, 132, 255); hlText = Color.White;
                    labelText = Color.FromArgb(152, 152, 157); hlLabelText = Color.FromArgb(230, 255, 255, 255);
                }
                else
                {
                    winBg = Color.FromArgb(219, 255, 255, 255); winBorder = Color.FromArgb(204, 209, 213, 219);
                    winText = Color.FromArgb(29, 29, 31); hlBg = Color.FromArgb(235, 0, 122, 255); hlText = Color.White;
                    labelText = Color.FromArgb(110, 110, 115); hlLabelText = Color.FromArgb(230, 255, 255, 255);
                }
            }
            else if (_themePreset == "apple_graphite")
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(242, 28, 28, 30); winBorder = Color.FromArgb(56, 56, 58);
                    winText = Color.FromArgb(229, 229, 234); hlBg = Color.FromArgb(58, 58, 62); hlText = Color.White;
                    labelText = Color.FromArgb(142, 142, 147); hlLabelText = Color.FromArgb(191, 255, 255, 255);
                }
                else
                {
                    winBg = Color.FromArgb(240, 244, 244, 246); winBorder = Color.FromArgb(209, 209, 214);
                    winText = Color.FromArgb(29, 29, 31); hlBg = Color.FromArgb(58, 58, 62); hlText = Color.White;
                    labelText = Color.FromArgb(142, 142, 147); hlLabelText = Color.FromArgb(204, 255, 255, 255);
                }
            }
            else if (_themePreset == "warm_stone")
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(20, 23, 21); winBorder = Color.FromArgb(45, 51, 47);
                    winText = Color.FromArgb(243, 243, 238); hlBg = Color.FromArgb(22, 163, 106); hlText = Color.White;
                    labelText = Color.FromArgb(161, 161, 160); hlLabelText = Color.FromArgb(217, 255, 255, 255);
                }
                else
                {
                    winBg = Color.FromArgb(249, 249, 246); winBorder = Color.FromArgb(226, 226, 218);
                    winText = Color.FromArgb(24, 24, 27); hlBg = Color.FromArgb(15, 122, 82); hlText = Color.White;
                    labelText = Color.FromArgb(113, 113, 122); hlLabelText = Color.FromArgb(217, 255, 255, 255);
                }
            }
            else if (_themePreset == "peach_blossom")
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(242, 38, 30, 29); winBorder = Color.FromArgb(75, 56, 53);
                    winText = Color.FromArgb(250, 240, 236); hlBg = Color.FromArgb(255, 138, 122); hlText = Color.FromArgb(40, 21, 18);
                    labelText = Color.FromArgb(185, 154, 146); hlLabelText = Color.FromArgb(200, 40, 21, 18);
                }
                else
                {
                    winBg = Color.FromArgb(245, 255, 249, 245); winBorder = Color.FromArgb(242, 221, 209);
                    winText = Color.FromArgb(59, 40, 35); hlBg = Color.FromArgb(255, 122, 107); hlText = Color.White;
                    labelText = Color.FromArgb(181, 147, 136); hlLabelText = Color.FromArgb(224, 255, 255, 255);
                }
            }
            else if (_themePreset == "lilac_mist")
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(242, 30, 27, 41); winBorder = Color.FromArgb(59, 52, 82);
                    winText = Color.FromArgb(242, 238, 250); hlBg = Color.FromArgb(167, 139, 250); hlText = Color.FromArgb(27, 20, 43);
                    labelText = Color.FromArgb(159, 150, 184); hlLabelText = Color.FromArgb(200, 27, 20, 43);
                }
                else
                {
                    winBg = Color.FromArgb(245, 251, 249, 255); winBorder = Color.FromArgb(229, 221, 245);
                    winText = Color.FromArgb(43, 35, 56); hlBg = Color.FromArgb(139, 108, 246); hlText = Color.White;
                    labelText = Color.FromArgb(152, 141, 176); hlLabelText = Color.FromArgb(224, 255, 255, 255);
                }
            }
            else
            {
                if (_previewDarkBackdrop)
                {
                    winBg = Color.FromArgb(38, 38, 38); winBorder = Color.FromArgb(60, 60, 60);
                    winText = Color.FromArgb(229, 231, 235); hlBg = Color.FromArgb(7, 193, 96); hlText = Color.White;
                    labelText = Color.FromArgb(142, 146, 153); hlLabelText = Color.FromArgb(217, 255, 255, 255);
                }
                else
                {
                    winBg = Color.White; winBorder = Color.FromArgb(220, 223, 228);
                    winText = Color.FromArgb(31, 41, 55); hlBg = Color.FromArgb(7, 193, 96); hlText = Color.White;
                    labelText = Color.FromArgb(138, 143, 153); hlLabelText = Color.FromArgb(217, 255, 255, 255);
                }
            }

            bool isAppleSkin = InstalledState.IsAppleThemePreset(_themePreset);
            string candFontName = ResolveCandidateFontName(isAppleSkin);
            string labelSep = (_labelFormatStyle == "nodot") ? " " : ". ";

            float candFontPt = Math.Max(9f, Math.Min(16f, _fontPoint * (_compactMode ? 0.80f : 0.85f)));
            string[] words = new string[] { "温柔", "温润如玉", "文字排版", _emojiEnabled ? "晚风 🌸" : "晚风清凉", "微光", "味道", "温度", "文雅", "午后" };
            int showCount = _horizontalLayout ? Math.Min(Math.Min(_pageSize, 5), words.Length) : Math.Min(3, Math.Min(_pageSize, words.Length));

            int mx = (_paddingPreset == "flush") ? 8 : ((_paddingPreset == "spacious") ? 14 : 10);
            int my = (_paddingPreset == "flush") ? 6 : ((_paddingPreset == "spacious") ? (_compactMode ? 8 : 10) : (_compactMode ? 6 : 8));
            int px = (_paddingPreset == "flush") ? 8 : 6;
            int py = (_paddingPreset == "flush") ? 5 : 4;
            mx = (int)Math.Round(mx * scale); my = (int)Math.Round(my * scale);
            px = (int)Math.Round(px * scale); py = (int)Math.Round(py * scale);
            int baseCandSpacing = (_paddingPreset == "flush") ? 20 : ((_paddingPreset == "spacious") ? 18 : 16);
            int candSpacing = Math.Max(px * 2 + (int)Math.Round(4f * scale), (int)Math.Round(baseCandSpacing * scale));
            int vertSpacing = Math.Max(py * 2 + (int)Math.Round(4f * scale), (int)Math.Round(12f * scale));

            int curY = (_compactMode ? (padTop + headerH + (int)Math.Round(6f * scale)) : (barLineY + (int)Math.Round(9f * scale)));
            if (_inlinePreedit)
            {
                using (var preFont = UiDraw.CreateMonoFont(Math.Max(8.5f, Font.Size * (_compactMode ? 0.86f : 0.92f)), FontStyle.Regular))
                {
                    string prefix = _compactMode ? "" : "今天想挑一套 ";
                    int textX = padX;
                    int preH = (int)Math.Round(20f * scale);
                    if (!string.IsNullOrEmpty(prefix))
                    {
                        Size pfxSz = TextRenderer.MeasureText(g, prefix, Font, new Size(200, 40), TextFormatFlags.NoPadding);
                        Rectangle pfxRect = new Rectangle(textX, curY, pfxSz.Width, preH);
                        TextRenderer.DrawText(g, prefix, Font, pfxRect, stageMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        textX += pfxSz.Width;
                    }
                    Size preSz = TextRenderer.MeasureText(g, "w e n r o u", preFont, new Size(240, 40), TextFormatFlags.NoPadding);
                    Rectangle preRect = new Rectangle(textX, curY, preSz.Width + 4, preH);
                    TextRenderer.DrawText(g, "w e n r o u", preFont, preRect, stageInk, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    using (var uPen = new Pen(hlBg, 1.5f))
                    {
                        uPen.DashStyle = DashStyle.Dash;
                        g.DrawLine(uPen, preRect.Left, preRect.Bottom, preRect.Right - 2, preRect.Bottom);
                    }
                    using (var caretBr = new SolidBrush(hlBg))
                    {
                        g.FillRectangle(caretBr, preRect.Right + 2f, curY + 2f * scale, Math.Max(1.8f, 2f * scale), preH - 4f * scale);
                    }
                    curY = preRect.Bottom + (int)Math.Round((_compactMode ? 7f : 8f) * scale);
                }
            }

            if (_itemRects == null || _itemRects.Length != showCount) _itemRects = new Rectangle[showCount];
            using (var candFont = new Font(candFontName, candFontPt))
            {
                int lineH = TextRenderer.MeasureText(g, "1" + labelSep + "发达", candFont, new Size(400, 100), TextFormatFlags.NoPadding).Height;
                int preLineH = _inlinePreedit ? 0 : (lineH + (int)Math.Round(6f * scale));

                int candWinW = 0;
                int candWinH = 0;
                int[] itemWs = new int[showCount];
                int[] lblWs = new int[showCount];

                if (_horizontalLayout)
                {
                    int sumW = 0;
                    for (int i = 0; i < showCount; i++)
                    {
                        string lStr = (i + 1) + labelSep;
                        Size ls = TextRenderer.MeasureText(g, lStr, candFont, new Size(200, 100), TextFormatFlags.NoPadding);
                        Size s = TextRenderer.MeasureText(g, lStr + words[i], candFont, new Size(400, 100), TextFormatFlags.NoPadding);
                        lblWs[i] = ls.Width;
                        itemWs[i] = s.Width;
                        sumW += s.Width;
                        if (i > 0) sumW += candSpacing;
                    }
                    candWinW = Math.Min(Width - padX * 2, sumW + mx * 2);
                    candWinH = my * 2 + lineH + preLineH;
                }
                else
                {
                    int widest = 0;
                    for (int i = 0; i < showCount; i++)
                    {
                        string lStr = (i + 1) + labelSep;
                        Size ls = TextRenderer.MeasureText(g, lStr, candFont, new Size(200, 100), TextFormatFlags.NoPadding);
                        Size s = TextRenderer.MeasureText(g, lStr + words[i], candFont, new Size(400, 100), TextFormatFlags.NoPadding);
                        lblWs[i] = ls.Width;
                        itemWs[i] = s.Width;
                        if (s.Width > widest) widest = s.Width;
                    }
                    candWinW = Math.Min(Width - padX * 2, widest + mx * 2 + (int)Math.Round(18f * scale));
                    candWinH = my * 2 + preLineH + showCount * lineH + (showCount - 1) * vertSpacing;
                }

                // Clamp inside stage
                int bottomReserve = (int)Math.Round((_compactMode ? 12f : 10f) * scale);
                int availH = Math.Max(28, Height - curY - bottomReserve);
                if (candWinH > availH) candWinH = availH;
                Rectangle candWinRect = new Rectangle(padX, curY, candWinW, candWinH);
                _lastCandidateBottom = candWinRect.Bottom;

                if (_shadowRadius > 0)
                {
                    int rings = Math.Min(4, Math.Max(1, _shadowRadius / 2));
                    for (int r = rings; r >= 1; r--)
                    {
                        int alpha = (_previewDarkBackdrop ? 55 : 22) / r;
                        RectangleF sr = new RectangleF(candWinRect.X + r * 0.6f, candWinRect.Y + r * 1.2f, candWinRect.Width, candWinRect.Height);
                        using (var sp2 = UiDraw.CreateRoundedRect(sr, _cornerRadius * scale))
                        using (var sb2 = new SolidBrush(Color.FromArgb(Math.Max(6, alpha), 0, 0, 0)))
                        {
                            g.FillPath(sb2, sp2);
                        }
                    }
                }

                using (var wp = UiDraw.CreateRoundedRect(new RectangleF(candWinRect.X, candWinRect.Y, candWinRect.Width - 1f, candWinRect.Height - 1f), _cornerRadius * scale))
                using (var wb = new SolidBrush(winBg))
                using (var wPen = new Pen(winBorder, 1f))
                {
                    g.FillPath(wb, wp);
                    g.DrawPath(wPen, wp);
                }

                g.SetClip(candWinRect);
                try
                {
                    int contentY = candWinRect.Y + my;
                    if (!_inlinePreedit)
                    {
                        Rectangle inPreRect = new Rectangle(candWinRect.X + mx, contentY, candWinRect.Width - mx * 2, lineH);
                        TextRenderer.DrawText(g, "w e n r o u", candFont, inPreRect, labelText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        contentY += preLineH;
                    }

                    int innerRad = (_paddingPreset == "flush") ? _cornerRadius : Math.Max(0, _cornerRadius - 2);
                    int activeIdx = (_hoverType == "hilite" && _hoverIndex >= 0 && _hoverIndex < showCount) ? _hoverIndex : 0;
                    int minGap = 999;
                    int curX = candWinRect.X + mx;
                    for (int i = 0; i < showCount; i++)
                    {
                        int textW = itemWs[i];
                        int itemX = _horizontalLayout ? curX : (candWinRect.X + mx);
                        int itemY = _horizontalLayout ? contentY : (contentY + i * (lineH + vertSpacing));
                        Rectangle hitRect = new Rectangle(itemX - px, itemY - py, textW + px * 2, lineH + py * 2);
                        _itemRects[i] = hitRect;
                        if (i > 0)
                        {
                            int gapPx = _horizontalLayout ? (hitRect.Left - _itemRects[i - 1].Right) : (hitRect.Top - _itemRects[i - 1].Bottom);
                            if (gapPx < minGap) minGap = gapPx;
                        }

                        bool isActive = (i == activeIdx);
                        bool isSemiHover = (!isActive && _hoverType == "semi_hilite" && i == _hoverIndex);
                        if (isActive)
                        {
                            RectangleF pillRect = (i == 0 && _paddingPreset == "flush" && _horizontalLayout)
                                ? new RectangleF(candWinRect.X, candWinRect.Y + preLineH, textW + mx + px, candWinRect.Height - preLineH - 1)
                                : new RectangleF(itemX - px, itemY - py, textW + px * 2, lineH + py * 2);
                            using (var hp = UiDraw.CreateRoundedRect(pillRect, innerRad * scale))
                            using (var hb = new SolidBrush(hlBg))
                            {
                                g.FillPath(hb, hp);
                            }
                        }
                        else if (isSemiHover)
                        {
                            // Match Weasel 0.17.4 WeaselPanel.cpp (L802, L862): HALF_ALPHA_COLOR(hilited_candidate_back_color) + active text colors, no extra dark outline
                            RectangleF hoverPill = new RectangleF(itemX - px, itemY - py, textW + px * 2, lineH + py * 2);
                            int semiA = Math.Max(1, (hlBg.A > 0 ? hlBg.A : 255) / 2);
                            Color hoverFill = Color.FromArgb(semiA, hlBg.R, hlBg.G, hlBg.B);
                            using (var hp = UiDraw.CreateRoundedRect(hoverPill, innerRad * scale))
                            using (var hb = new SolidBrush(hoverFill))
                            {
                                g.FillPath(hb, hp);
                            }
                        }

                        bool useActiveText = isActive || isSemiHover;
                        Color cLbl = useActiveText ? hlLabelText : labelText;
                        Color cFg = useActiveText ? hlText : winText;
                        string lStr = (i + 1) + labelSep;
                        Rectangle lRect = new Rectangle(itemX, itemY, lblWs[i] + 4, lineH);
                        Rectangle wRect = new Rectangle(itemX + lblWs[i], itemY, Math.Max(8, textW - lblWs[i] + 8), lineH);
                        TextRenderer.DrawText(g, lStr, candFont, lRect, cLbl, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, words[i], candFont, wRect, cFg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        if (_horizontalLayout) curX += textW + candSpacing;
                    }
                    _minAdjacentPillGap = minGap;
                }
                finally
                {
                    g.ResetClip();
                }
            }

            if (_showAsciiTipBadge)
            {
                DrawAsciiTipPreviewBadge(g, scale, padX, stageMuted, winBg, winBorder);
            }
        }

        private void DrawAsciiTipPreviewBadge(Graphics g, float scale, int padX, Color mutedColor, Color winBg, Color winBorder)
        {
            int rightEdge = Width - padX;
            int bottomMargin = (int)Math.Round(10f * scale);

            if (_asciiTipStyle == "hidden")
            {
                string hiddenTxt = "Shift 提示：不弹窗（仅隐藏中英）";
                Size hSz = TextRenderer.MeasureText(g, hiddenTxt, Font, new Size(400, 50), TextFormatFlags.NoPadding);
                int boxW = hSz.Width + (int)Math.Round(18f * scale);
                int boxH = (int)Math.Round(26f * scale);
                int boxX = Math.Max(padX, rightEdge - boxW);
                int boxY = Math.Max(padX, Height - bottomMargin - boxH);
                Rectangle boxRect = new Rectangle(boxX, boxY, boxW, boxH);
                using (var bp = UiDraw.CreateRoundedRect(new RectangleF(boxRect.X, boxRect.Y, boxRect.Width - 1f, boxRect.Height - 1f), 6f * scale))
                using (var bPen = new Pen(mutedColor, 1f))
                {
                    bPen.DashStyle = DashStyle.Dash;
                    g.DrawPath(bPen, bp);
                }
                TextRenderer.DrawText(g, hiddenTxt, Font, boxRect, mutedColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                return;
            }

            int boxSz = (int)Math.Round(28f * scale);
            int boxGap = (int)Math.Round(6f * scale);
            int boxYTop = Math.Max(padX, Height - bottomMargin - boxSz);
            Rectangle enFrame = new Rectangle(rightEdge - boxSz, boxYTop, boxSz, boxSz);
            Rectangle cnFrame = new Rectangle(enFrame.X - boxGap - boxSz, boxYTop, boxSz, boxSz);

            string cap = string.Format("Shift 提示 · {0}ms", _asciiTipDurationMs);
            Size capSz = TextRenderer.MeasureText(g, cap, Font, new Size(300, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            Rectangle capRect = new Rectangle(Math.Max(padX, cnFrame.X - (int)Math.Round(10f * scale) - capSz.Width), boxYTop, capSz.Width + 2, boxSz);
            TextRenderer.DrawText(g, cap, Font, capRect, mutedColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            Color cnGrad = Color.FromArgb(7, 193, 96);
            if (_themePreset == "peach_blossom") cnGrad = Color.FromArgb(255, 122, 107);
            else if (_themePreset == "lilac_mist") cnGrad = Color.FromArgb(139, 108, 246);
            else if (_themePreset == "apple_sequoia" || _themePreset == "apple_glass") cnGrad = Color.FromArgb(0, 122, 255);
            else if (_themePreset == "apple_graphite") cnGrad = Color.FromArgb(58, 58, 62);
            else if (_themePreset == "warm_stone") cnGrad = Color.FromArgb(15, 122, 82);

            DrawMiniTipSquare(g, cnFrame, scale, winBg, winBorder, cnGrad, _asciiTipStyle, false);
            DrawMiniTipSquare(g, enFrame, scale, winBg, winBorder, cnGrad, _asciiTipStyle, true);
        }

        private static void DrawFeatheredAura(Graphics g, RectangleF bounds, Color centerColor)
        {
            if (bounds.Width < 16f || bounds.Height < 16f || centerColor.A <= 0) return;
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(bounds);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterPoint = new PointF(bounds.X + bounds.Width * 0.5f, bounds.Y + bounds.Height * 0.5f);
                    pgb.CenterColor = centerColor;
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B) };
                    pgb.FocusScales = new PointF(0.15f, 0.15f);
                    g.FillPath(pgb, gp);
                }
            }
        }

        private static string GetSkinDisplayName(string preset)
        {
            return SkinCatalog.GetDisplayName(preset);
        }

        internal static void DrawMiniTipSquare(Graphics g, Rectangle frame, float scale, Color winBg, Color winBorder, Color cnAccent, string tipStyle, bool isEn)
        {
            using (var fp = UiDraw.CreateRoundedRect(new RectangleF(frame.X, frame.Y, frame.Width - 1f, frame.Height - 1f), 6f * scale))
            using (var fBr = new SolidBrush(winBg))
            using (var fPen = new Pen(winBorder, 1f))
            {
                g.FillPath(fBr, fp);
                g.DrawPath(fPen, fp);
            }

            float m = 3f * scale;
            RectangleF sq = new RectangleF(frame.X + m, frame.Y + m, frame.Width - m * 2f - 1f, frame.Height - m * 2f - 1f);
            float rad = 5f * scale;
            string glyph = isEn ? "En" : "中";

            if (tipStyle == "dot")
            {
                using (var sp = UiDraw.CreateRoundedRect(sq, rad))
                using (var sBr = new SolidBrush(Color.FromArgb(28, 37, 50)))
                {
                    g.FillPath(sBr, sp);
                }
                float dotD = Math.Max(3.5f, 4f * scale);
                float fontPx = Math.Max(7.5f, (isEn ? 8.5f : 9f) * scale);
                using (var fnt = new Font(isEn ? "Segoe UI" : "Microsoft YaHei UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    Size gs = TextRenderer.MeasureText(g, glyph, fnt, new Size(50, 30), TextFormatFlags.NoPadding);
                    float gap = 1.5f * scale;
                    float totalW = dotD + gap + gs.Width;
                    float sx = sq.X + (sq.Width - totalW) / 2f;
                    float dotY = sq.Y + (sq.Height - dotD) / 2f;
                    using (var dBr = new SolidBrush(isEn ? Color.FromArgb(148, 163, 184) : Color.FromArgb(16, 185, 129)))
                    {
                        g.FillEllipse(dBr, sx, dotY, dotD, dotD);
                    }
                    Rectangle tr = new Rectangle((int)Math.Round(sx + dotD + gap), (int)Math.Round(sq.Y), gs.Width + 2, (int)Math.Round(sq.Height));
                    TextRenderer.DrawText(g, glyph, fnt, tr, Color.FromArgb(248, 250, 252), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }
            else
            {
                Color sqBg = isEn ? Color.FromArgb(75, 86, 102) : cnAccent;
                using (var sp = UiDraw.CreateRoundedRect(sq, rad))
                using (var sBr = new SolidBrush(sqBg))
                {
                    g.FillPath(sBr, sp);
                }
                float fontPx = Math.Max(8f, (isEn ? 10.5f : 11.5f) * scale);
                using (var fnt = new Font(isEn ? "Segoe UI" : "Microsoft YaHei UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    TextRenderer.DrawText(g, glyph, fnt, Rectangle.Round(sq), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }
        }
    }

    public sealed class ShiftTipInlinePreview : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _asciiTipStyle = "bilingual";
        private int _asciiTipDurationMs = 500;
        private string _themePreset = "wechat";

        public string AsciiTipStyle { get { return _asciiTipStyle; } set { _asciiTipStyle = InstalledState.SanitizeAsciiTipStyle(value); Invalidate(); } }
        public int AsciiTipDurationMs { get { return _asciiTipDurationMs; } set { _asciiTipDurationMs = InstalledState.SanitizeAsciiTipDurationMs(value); Invalidate(); } }
        public string ThemePreset { get { return _themePreset; } set { _themePreset = value ?? "wechat"; Invalidate(); } }

        public ShiftTipInlinePreview()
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
            float scale = UiDraw.GetScale(g, Font);

            RectangleF bgRect = new RectangleF(0f, 0f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f));
            using (var bp = UiDraw.CreateRoundedRect(bgRect, 8f * scale))
            using (var bBr = new SolidBrush(_palette.SurfaceAlt))
            using (var bPen = new Pen(_palette.Hairline, 1f))
            {
                g.FillPath(bBr, bp);
                g.DrawPath(bPen, bp);
            }

            int padX = (int)Math.Round(12f * scale);
            Color tipWinBg = _palette.IsDark ? Color.FromArgb(32, 39, 36) : Color.White;
            Color tipBorder = _palette.Hairline;
            Color cnAccent = _palette.Accent;
            if (_themePreset == "peach_blossom") cnAccent = Color.FromArgb(255, 122, 107);
            else if (_themePreset == "lilac_mist") cnAccent = Color.FromArgb(139, 108, 246);
            else if (_themePreset == "apple_sequoia" || _themePreset == "apple_glass") cnAccent = Color.FromArgb(0, 122, 255);
            else if (_themePreset == "apple_graphite") cnAccent = Color.FromArgb(58, 58, 62);
            else if (_themePreset == "warm_stone") cnAccent = Color.FromArgb(15, 122, 82);
            else if (_themePreset == "wechat") cnAccent = Color.FromArgb(7, 193, 96);

            int rightEdge = Width - padX;
            int rightReserve = 0;

            if (_asciiTipStyle == "hidden")
            {
                string pill = "不显示切换弹窗";
                Size pSz = TextRenderer.MeasureText(g, pill, Font, new Size(260, 40), TextFormatFlags.NoPadding);
                int pW = pSz.Width + (int)Math.Round(18f * scale);
                int pH = (int)Math.Round(24f * scale);
                Rectangle pRect = new Rectangle(Math.Max(padX, rightEdge - pW), (Height - pH) / 2, pW, pH);
                using (var dp = UiDraw.CreateRoundedRect(new RectangleF(pRect.X, pRect.Y, pRect.Width - 1f, pRect.Height - 1f), 6f * scale))
                using (var dPen = new Pen(_palette.Muted, 1f))
                {
                    dPen.DashStyle = DashStyle.Dash;
                    g.DrawPath(dPen, dp);
                }
                TextRenderer.DrawText(g, pill, Font, pRect, _palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                rightReserve = pW + (int)Math.Round(12f * scale);
            }
            else
            {
                int boxSz = (int)Math.Round(28f * scale);
                int boxGap = (int)Math.Round(8f * scale);
                int boxY = (Height - boxSz) / 2;
                Rectangle enFrame = new Rectangle(rightEdge - boxSz, boxY, boxSz, boxSz);
                Rectangle cnFrame = new Rectangle(enFrame.X - boxGap - boxSz, boxY, boxSz, boxSz);
                LiveCandidatePreview.DrawMiniTipSquare(g, cnFrame, scale, tipWinBg, tipBorder, cnAccent, _asciiTipStyle, false);
                LiveCandidatePreview.DrawMiniTipSquare(g, enFrame, scale, tipWinBg, tipBorder, cnAccent, _asciiTipStyle, true);
                rightReserve = boxSz * 2 + boxGap + (int)Math.Round(12f * scale);
            }

            string badge = "实时样式预览";
            Size bSz = TextRenderer.MeasureText(g, badge, Font, new Size(200, 30), TextFormatFlags.NoPadding);
            int badgeW = bSz.Width + (int)Math.Round(14f * scale);
            int badgeH = (int)Math.Round(20f * scale);
            Rectangle bRect = new Rectangle(padX, (Height - badgeH) / 2, badgeW, badgeH);
            using (var tagPath = UiDraw.CreateRoundedRect(bRect, badgeH / 2f))
            using (var tagBr = new SolidBrush(_palette.AccentSoft))
            {
                g.FillPath(tagBr, tagPath);
            }
            using (var tagFont = new Font(Font.FontFamily, Math.Max(7.8f, Font.Size * 0.85f), FontStyle.Bold))
            {
                TextRenderer.DrawText(g, badge, tagFont, bRect, _palette.AccentInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }

            string desc = _asciiTipStyle == "hidden"
                ? "仅切换输入法中英文状态，不弹出浮动提示方标"
                : (_asciiTipStyle == "dot"
                    ? string.Format("切换时展示语义色点胶囊 · 停留 {0} 毫秒后自动消失", _asciiTipDurationMs)
                    : string.Format("切换时展示极简双色方标 · 停留 {0} 毫秒后自动消失", _asciiTipDurationMs));
            int textX = bRect.Right + (int)Math.Round(10f * scale);
            Rectangle descRect = new Rectangle(textX, 0, Math.Max(20, rightEdge - rightReserve - textX), Height);
            TextRenderer.DrawText(g, desc, Font, descRect, _palette.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    public sealed class ModernSkinChip : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _skinId = "apple_sequoia";
        private string _title = "";
        private Color _dotColor = Color.FromArgb(0, 122, 255);
        private Color _dotBorderColor = Color.FromArgb(0, 96, 204);
        private bool _selected = false;
        private bool _hover = false;
        private bool _pressed = false;
        private int _lastTextRight = 0;

        public string SkinId { get { return _skinId; } set { _skinId = value ?? ""; } }
        public string Title { get { return _title; } set { _title = value ?? ""; AccessibleName = _title; Invalidate(); } }
        public Color DotColor { get { return _dotColor; } set { _dotColor = value; Invalidate(); } }
        public Color DotBorderColor { get { return _dotBorderColor; } set { _dotBorderColor = value; Invalidate(); } }
        public bool Selected { get { return _selected; } set { _selected = value; Invalidate(); } }
        public int LastTextRight { get { return _lastTextRight; } }

        public ModernSkinChip()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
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

        public int MeasurePreferredWidth(Font refFont, float scale)
        {
            Font baseF = refFont ?? Font;
            using (var boldF = new Font(baseF.FontFamily, Math.Max(8.2f, baseF.Size * 0.90f), FontStyle.Bold))
            {
                Size sz = TextRenderer.MeasureText(_title ?? "", boldF, new Size(500, 50), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int padL = (int)Math.Ceiling(7f * scale);
                int dotD = (int)Math.Ceiling(9f * scale);
                int gap = (int)Math.Ceiling(4f * scale);
                int padR = (int)Math.Ceiling(6f * scale);
                return padL + dotD + gap + sz.Width + padR;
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
            float scale = UiDraw.GetScale(g, Font);

            Color bg = _selected ? _palette.AccentSoft : (_pressed ? _palette.PillTrack : (_hover ? _palette.SurfaceAlt : _palette.Surface));
            Color border = _selected ? _palette.Accent : (_hover ? _palette.Muted : _palette.Hairline);
            float bw = _selected ? 1.6f : 1f;
            float rad = 8f * scale;
            RectangleF rect = _selected
                ? new RectangleF(0.8f, 0.8f, Math.Max(4f, Width - 2.6f), Math.Max(4f, Height - 2.6f))
                : new RectangleF(0.5f, 0.5f, Math.Max(4f, Width - 2f), Math.Max(4f, Height - 2f));

            using (var path = UiDraw.CreateRoundedRect(rect, rad))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, bw))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            if (Focused && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(1.5f, 1.5f, Math.Max(2f, Width - 4f), Math.Max(2f, Height - 4f)), Math.Max(2f, rad - 1.5f), _palette.Accent);
            }

            float dotD = 9f * scale;
            float dotX = 7f * scale;
            float dotY = (Height - dotD) * 0.5f;
            using (var dBr = new SolidBrush(_dotColor))
            using (var dPen = new Pen(_dotBorderColor, 1f))
            {
                g.FillEllipse(dBr, dotX, dotY, dotD, dotD);
                g.DrawEllipse(dPen, dotX, dotY, dotD, dotD);
            }

            int txtX = (int)Math.Round(dotX + dotD + 4f * scale);
            int rightPad = (int)Math.Round(4f * scale);
            int txtW = Math.Max(10, Width - txtX - rightPad);
            using (var txtFont = new Font(Font.FontFamily, Math.Max(8.2f, Font.Size * 0.90f), _selected ? FontStyle.Bold : FontStyle.Regular))
            {
                Size mSz = TextRenderer.MeasureText(g, _title, txtFont, new Size(500, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                _lastTextRight = txtX + mSz.Width;
                Rectangle txtRect = new Rectangle(txtX, 0, txtW, Height);
                TextRenderer.DrawText(
                    g,
                    _title,
                    txtFont,
                    txtRect,
                    _selected ? _palette.AccentInk : _palette.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        public static ModernSkinChip[] CreateStandardSkinChips()
        {
            SkinDescriptor[] catalog = SkinCatalog.GetAll();
            ModernSkinChip[] chips = new ModernSkinChip[catalog.Length];
            for (int i = 0; i < catalog.Length; i++)
            {
                chips[i] = new ModernSkinChip
                {
                    SkinId = catalog[i].Id,
                    Title = catalog[i].DisplayName,
                    DotColor = catalog[i].DotColor,
                    DotBorderColor = catalog[i].DotBorderColor
                };
            }
            return chips;
        }

        public static string SetSelectedSkinId(ModernSkinChip[] chips, string skinId)
        {
            string target = InstalledState.SanitizeThemePreset(skinId);
            if (chips == null) return target;
            for (int i = 0; i < chips.Length; i++)
            {
                if (chips[i] != null)
                {
                    chips[i].Selected = string.Equals(chips[i].SkinId, target, StringComparison.OrdinalIgnoreCase);
                }
            }
            return target;
        }
    }
}
