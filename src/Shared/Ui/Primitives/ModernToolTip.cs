// Owner-drawn theme-matched surface tooltip matching SongYun Visual Tokens.
using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public sealed class ModernToolTip : ToolTip, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private Font _font;

        public ThemePalette Palette
        {
            get { return _palette; }
        }

        public ModernToolTip()
        {
            OwnerDraw = true;
            InitialDelay = 360;
            ReshowDelay = 120;
            AutoPopDelay = 9000;
            ShowAlways = true;
            UseAnimation = false;
            UseFading = false;
            _font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            Popup += OnPopup;
            Draw += OnDraw;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
        }

        public static Size MeasureTooltipSize(string text, Font font, float scale)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new Size(1, 1);
            }
            float s = Math.Max(1f, scale);
            Font useFont = font ?? SystemFonts.DefaultFont;
            int padX = Math.Max(8, (int)Math.Round(10f * s));
            int padY = Math.Max(6, (int)Math.Round(7f * s));
            int maxTextW = Math.Max(180, (int)Math.Round(310f * s));
            Size sz = TextRenderer.MeasureText(
                text,
                useFont,
                new Size(maxTextW, 2000),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(
                Math.Max(28, sz.Width + padX * 2 + 2),
                Math.Max(22, sz.Height + padY * 2 + 2));
        }

        private void OnPopup(object sender, PopupEventArgs e)
        {
            try
            {
                string text = e.AssociatedControl != null ? GetToolTip(e.AssociatedControl) : "";
                float scale = UiDraw.GetControlScale(e.AssociatedControl);
                e.ToolTipSize = MeasureTooltipSize(text, _font, scale);
            }
            catch
            {
                e.ToolTipSize = new Size(120, 28);
            }
        }

        private void OnDraw(object sender, DrawToolTipEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _palette ?? ThemePalette.Light;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle bounds = e.Bounds;
            using (var bgBr = new SolidBrush(pal.Surface))
            using (var borderPen = new Pen(pal.InputBorder, 1f))
            {
                g.FillRectangle(bgBr, bounds);
                g.DrawRectangle(borderPen, bounds.X, bounds.Y, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 1));
            }

            string text = e.ToolTipText ?? "";
            if (!string.IsNullOrEmpty(text))
            {
                float scale = UiDraw.GetControlScale(e.AssociatedControl);
                int padX = Math.Max(8, (int)Math.Round(10f * scale));
                int padY = Math.Max(6, (int)Math.Round(7f * scale));
                Rectangle textRect = new Rectangle(
                    bounds.X + padX,
                    bounds.Y + padY,
                    Math.Max(10, bounds.Width - padX * 2),
                    Math.Max(10, bounds.Height - padY * 2));
                Font useFont = _font ?? e.Font ?? SystemFonts.DefaultFont;
                TextRenderer.DrawText(
                    g,
                    text,
                    useFont,
                    textRect,
                    pal.Ink,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_font != null)
                {
                    try { _font.Dispose(); } catch { }
                    _font = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
