using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    public static class DwmHelper
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);

        private sealed class ScrollThemeState
        {
            public bool IsDark;
            public bool Hooked;
        }

        private static readonly ConditionalWeakTable<Control, ScrollThemeState> _scrollStates = new ConditionalWeakTable<Control, ScrollThemeState>();

        public static void ApplyDarkTitleBar(Form form, bool isDark)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int val = isDark ? 1 : 0;
                int hr = DwmSetWindowAttribute(form.Handle, 20, ref val, sizeof(int));
                if (hr != 0)
                {
                    DwmSetWindowAttribute(form.Handle, 19, ref val, sizeof(int));
                }
            }
            catch { }
        }

        public static bool ApplyRoundedCorners(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                int pref = 2; // DWMWCP_ROUND
                int hr = DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
                return hr == 0;
            }
            catch
            {
                return false;
            }
        }

        public static void ApplyControlScrollTheme(Control ctrl, bool isDark)
        {
            if (ctrl == null || ctrl.IsDisposed) return;
            try
            {
                ScrollThemeState st = _scrollStates.GetOrCreateValue(ctrl);
                st.IsDark = isDark;
                if (!st.Hooked)
                {
                    st.Hooked = true;
                    ctrl.HandleCreated += delegate
                    {
                        if (!ctrl.IsDisposed && ctrl.IsHandleCreated)
                        {
                            try
                            {
                                SetWindowTheme(ctrl.Handle, st.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                            }
                            catch { }
                        }
                    };
                }
                if (ctrl.IsHandleCreated)
                {
                    SetWindowTheme(ctrl.Handle, isDark ? "DarkMode_Explorer" : "Explorer", null);
                }
            }
            catch { }
        }
    }

    public sealed class ThemePalette
    {
        public bool IsDark;
        public Color WindowBg;
        public Color SidebarBg;
        public Color Surface;
        public Color SurfaceAlt;
        public Color Hairline;
        public Color InputBg;
        public Color InputBorder;
        public Color Ink;
        public Color Muted;
        public Color Accent;
        public Color AccentHover;
        public Color AccentPressed;
        public Color AccentSoft;
        public Color AccentInk;
        public Color Danger;
        public Color DangerHover;
        public Color DangerSoft;
        public Color DangerBorder;
        public Color PillTrack;
        public Color LogBg;
        public Color ToastBg;
        public Color ToastFg;
        public Color StatusGreen;
        public Color InfoBlue;

        public static readonly ThemePalette Light = new ThemePalette
        {
            IsDark = false,
            WindowBg = Color.FromArgb(246, 246, 243),      // #F6F6F3 Warm Stone
            SidebarBg = Color.FromArgb(239, 239, 234),     // #EFEFEA
            Surface = Color.FromArgb(255, 255, 255),       // #FFFFFF
            SurfaceAlt = Color.FromArgb(249, 249, 247),    // #F9F9F7
            Hairline = Color.FromArgb(227, 228, 222),      // #E3E4DE
            InputBg = Color.FromArgb(255, 255, 255),       // #FFFFFF
            InputBorder = Color.FromArgb(207, 209, 200),   // #CFD1C8
            Ink = Color.FromArgb(25, 28, 26),              // #191C1A
            Muted = Color.FromArgb(95, 102, 97),           // #5F6661
            Accent = Color.FromArgb(15, 122, 82),          // #0F7A52 Pine Green
            AccentHover = Color.FromArgb(12, 102, 68),     // #0C6644
            AccentPressed = Color.FromArgb(9, 82, 55),     // #095237
            AccentSoft = Color.FromArgb(232, 244, 238),    // #E8F4EE
            AccentInk = Color.FromArgb(11, 95, 63),        // #0B5F3F
            Danger = Color.FromArgb(198, 54, 58),          // #C6363A
            DangerHover = Color.FromArgb(172, 42, 46),     // #AC2A2E
            DangerSoft = Color.FromArgb(253, 242, 242),    // #FDF2F2
            DangerBorder = Color.FromArgb(239, 186, 188),  // #EFBABC
            PillTrack = Color.FromArgb(229, 230, 223),     // #E5E6DF
            LogBg = Color.FromArgb(244, 244, 240),         // #F4F4F0
            ToastBg = Color.FromArgb(25, 28, 26),          // #191C1A
            ToastFg = Color.FromArgb(255, 255, 255),       // #FFFFFF
            StatusGreen = Color.FromArgb(16, 163, 106),    // #10A36A
            InfoBlue = Color.FromArgb(37, 99, 235)         // #2563EB
        };

        public static readonly ThemePalette Dark = new ThemePalette
        {
            IsDark = true,
            WindowBg = Color.FromArgb(18, 21, 20),         // #121514
            SidebarBg = Color.FromArgb(22, 27, 25),        // #161B19
            Surface = Color.FromArgb(27, 33, 30),          // #1B211E
            SurfaceAlt = Color.FromArgb(33, 40, 36),       // #212824
            Hairline = Color.FromArgb(44, 53, 48),         // #2C3530
            InputBg = Color.FromArgb(20, 25, 23),          // #141917
            InputBorder = Color.FromArgb(56, 66, 60),      // #38423C
            Ink = Color.FromArgb(238, 241, 239),           // #EEF1EF
            Muted = Color.FromArgb(148, 159, 153),         // #949F99
            Accent = Color.FromArgb(35, 181, 124),         // #23B57C
            AccentHover = Color.FromArgb(44, 201, 139),    // #2CC98B
            AccentPressed = Color.FromArgb(28, 150, 102),  // #1C9666
            AccentSoft = Color.FromArgb(22, 49, 39),       // #163127
            AccentInk = Color.FromArgb(95, 224, 169),      // #5FE0A9
            Danger = Color.FromArgb(229, 83, 87),          // #E55357
            DangerHover = Color.FromArgb(240, 106, 110),   // #F06A6E
            DangerSoft = Color.FromArgb(44, 24, 27),       // #2C181B
            DangerBorder = Color.FromArgb(110, 44, 51),    // #6E2C33
            PillTrack = Color.FromArgb(37, 45, 41),        // #252D29
            LogBg = Color.FromArgb(15, 18, 17),            // #0F1211
            ToastBg = Color.FromArgb(33, 40, 36),          // #212824
            ToastFg = Color.FromArgb(238, 241, 239),       // #EEF1EF
            StatusGreen = Color.FromArgb(45, 207, 139),    // #2DCF8B
            InfoBlue = Color.FromArgb(96, 165, 250)        // #60A5FA
        };

        public static bool IsSystemDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static ThemePalette Resolve(string uiThemeMode)
        {
            string m = InstalledState.SanitizeUiThemeMode(uiThemeMode);
            if (m == "dark") return Dark;
            if (m == "light") return Light;
            return IsSystemDarkMode() ? Dark : Light;
        }
    }

    public interface IThemeable
    {
        void ApplyTheme(ThemePalette palette);
    }

    public interface IDpiScalable
    {
        void ResetDpiScale();
    }

    public static class UiDraw
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private static string _cachedMonoFamily;

        public static float GetScale(Graphics g, Font f)
        {
            float dpiScale = (g != null && g.DpiX > 0f) ? (g.DpiX / 96f) : 1f;
            float fontScale = (f != null && f.Size > 0f) ? (f.Size / 9.5f) : 1f;
            return Math.Max(1f, Math.Max(dpiScale, fontScale));
        }

        private static Control FindCreatedAncestor(Control ctrl)
        {
            Control cur = ctrl;
            while (cur != null && !cur.IsDisposed)
            {
                if (cur.IsHandleCreated) return cur;
                cur = cur.Parent;
            }
            return null;
        }

        public static float GetControlScale(Control ctrl)
        {
            float fontScale = 1f;
            if (ctrl != null && !ctrl.IsDisposed)
            {
                if (ctrl.Font != null && ctrl.Font.Size > 0f)
                {
                    fontScale = ctrl.Font.Size / 9.5f;
                }
                Form frm = ctrl as Form;
                if (frm == null)
                {
                    try { frm = ctrl.FindForm(); } catch { frm = null; }
                }
                if (frm != null && !frm.IsDisposed && frm.Font != null && frm.Font.Size > 0f)
                {
                    float frmScale = frm.Font.Size / 9.5f;
                    if (frmScale > fontScale) fontScale = frmScale;
                }
            }

            float dpiScale = 1f;
            Control host = FindCreatedAncestor(ctrl);
            if (host != null)
            {
                try
                {
                    uint winDpi = GetDpiForWindow(host.Handle);
                    if (winDpi > 0) dpiScale = winDpi / 96f;
                }
                catch { }
                if (dpiScale <= 1.0f)
                {
                    try
                    {
                        using (Graphics g = host.CreateGraphics())
                        {
                            if (g.DpiX > 0f) dpiScale = g.DpiX / 96f;
                        }
                    }
                    catch { }
                }
            }
            else
            {
                try
                {
                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    {
                        if (g.DpiX > 0f) dpiScale = g.DpiX / 96f;
                    }
                }
                catch { }
            }
            return Math.Max(1f, Math.Max(dpiScale, fontScale));
        }

        public static Size MeasureTextForControl(Control ctrl, string text, Font font, Size proposedSize, TextFormatFlags flags)
        {
            string safeText = text ?? "";
            Font safeFont = font ?? (ctrl != null && !ctrl.IsDisposed ? ctrl.Font : SystemFonts.MessageBoxFont);
            Control host = FindCreatedAncestor(ctrl);
            if (host != null)
            {
                try
                {
                    using (Graphics g = host.CreateGraphics())
                    {
                        return TextRenderer.MeasureText(g, safeText, safeFont, proposedSize, flags);
                    }
                }
                catch { }
            }
            return TextRenderer.MeasureText(safeText, safeFont, proposedSize, flags);
        }

        public static int MeasureLineHeight(Control ctrl, Font font, int minPx)
        {
            Size sz = MeasureTextForControl(ctrl, "Ag中文Py", font, new Size(4000, 400), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            return Math.Max(minPx, sz.Height + 2);
        }

        public static int MeasureWrappedHeight(Control ctrl, string text, Font font, int width, int minPx)
        {
            int safeW = Math.Max(40, width);
            string safeText = string.IsNullOrEmpty(text) ? " " : text;
            Size sz = MeasureTextForControl(
                ctrl,
                safeText,
                font,
                new Size(safeW, 4000),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            return Math.Max(minPx, sz.Height + 4);
        }

        public static void ClampFormToWorkingArea(Form form, int desiredMinW96, int desiredMinH96)
        {
            if (form == null || form.IsDisposed) return;
            try
            {
                float s = GetControlScale(form);
                Rectangle work = Screen.FromControl(form).WorkingArea;
                int margin = 16;
                int availW = Math.Max(320, work.Width - margin);
                int availH = Math.Max(260, work.Height - margin);

                if (form.FormBorderStyle == FormBorderStyle.Sizable || form.FormBorderStyle == FormBorderStyle.SizableToolWindow)
                {
                    int minW = Math.Min(availW, Math.Max(320, (int)Math.Round(desiredMinW96 * s)));
                    int minH = Math.Min(availH, Math.Max(260, (int)Math.Round(desiredMinH96 * s)));
                    if (form.Width > availW) form.Width = availW;
                    if (form.Height > availH) form.Height = availH;
                    if (form.Width < minW && minW <= availW) minW = form.Width;
                    if (form.Height < minH && minH <= availH) minH = form.Height;
                    form.MinimumSize = new Size(minW, minH);
                }
                else
                {
                    if (form.Width > availW || form.Height > availH)
                    {
                        if (form.Width > availW) form.Width = availW;
                        if (form.Height > availH) form.Height = availH;
                        form.AutoScroll = true;
                    }
                }

                int nx = form.Left;
                int ny = form.Top;
                if (nx + form.Width > work.Right) nx = work.Right - form.Width;
                if (ny + form.Height > work.Bottom) ny = work.Bottom - form.Height;
                if (nx < work.Left) nx = work.Left;
                if (ny < work.Top) ny = work.Top;
                if (nx != form.Left || ny != form.Top)
                {
                    form.Location = new Point(nx, ny);
                }
            }
            catch { }
        }

        public static void ResetDpiScaleTree(Control root)
        {
            if (root == null || root.IsDisposed) return;
            IDpiScalable ds = root as IDpiScalable;
            if (ds != null)
            {
                try { ds.ResetDpiScale(); } catch { }
            }
            if (root.Controls != null && root.Controls.Count > 0)
            {
                foreach (Control c in root.Controls)
                {
                    ResetDpiScaleTree(c);
                }
            }
        }

        public static Font CreateMonoFont(float sizePt, FontStyle style)
        {
            if (_cachedMonoFamily == null)
            {
                _cachedMonoFamily = "Consolas";
                try
                {
                    using (var ifc = new InstalledFontCollection())
                    {
                        for (int i = 0; i < ifc.Families.Length; i++)
                        {
                            if (string.Equals(ifc.Families[i].Name, "Cascadia Mono", StringComparison.OrdinalIgnoreCase))
                            {
                                _cachedMonoFamily = "Cascadia Mono";
                                break;
                            }
                        }
                    }
                }
                catch { }
            }
            try
            {
                return new Font(_cachedMonoFamily, sizePt, style);
            }
            catch
            {
                return new Font(FontFamily.GenericMonospace, sizePt, style);
            }
        }

        public static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (r.Width <= 0.5f || r.Height <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            float maxR = Math.Min(r.Width, r.Height) / 2f;
            float rad = Math.Max(0f, Math.Min(radius, maxR));
            if (rad < 0.8f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = rad * 2f;
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void DrawSoftFocusRing(Graphics g, RectangleF rect, float radius, Color accentColor)
        {
            if (g == null || rect.Width <= 2f || rect.Height <= 2f) return;
            using (var fPath = CreateRoundedRect(rect, radius))
            using (var fPen = new Pen(Color.FromArgb(115, accentColor.R, accentColor.G, accentColor.B), 1.8f))
            {
                g.DrawPath(fPen, fPath);
            }
        }

        public static void PaintSkinMiniSwatch(
            Graphics g,
            RectangleF miniRect,
            Font baseFont,
            float scale,
            Color swatchBg,
            Color swatchBorder,
            Color swatchAccent,
            Color swatchAccentText,
            Color swatchText,
            bool noDotLabel)
        {
            if (g == null || miniRect.Width < 8f || miniRect.Height < 8f) return;

            RectangleF snapRect = new RectangleF(
                (float)Math.Round(miniRect.X),
                (float)Math.Round(miniRect.Y),
                Math.Max(4f, (float)Math.Round(miniRect.Width)),
                Math.Max(4f, (float)Math.Round(miniRect.Height)));

            using (var mp = CreateRoundedRect(snapRect, 5f * scale))
            using (var mBr = new SolidBrush(swatchBg))
            using (var mPen = new Pen(swatchBorder, 1f))
            {
                g.FillPath(mBr, mp);
                g.DrawPath(mPen, mp);
            }

            int pillPad = Math.Max(2, (int)Math.Round(2.5f * scale));
            int innerTop = (int)Math.Round(snapRect.Y) + pillPad;
            int innerH = Math.Max(12, (int)Math.Round(snapRect.Height) - pillPad * 2);
            string cand1 = noDotLabel ? "1 词" : "1.词";
            string cand2 = noDotLabel ? "2 选" : "2.选";
            using (var miniFnt = new Font(baseFont.FontFamily, Math.Max(7.2f, baseFont.Size * 0.78f), FontStyle.Regular))
            {
                TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                Size c1Sz = TextRenderer.MeasureText(g, cand1, miniFnt, new Size(80, 30), measureFlags);
                int pW = Math.Min((int)(snapRect.Width * 0.55f), c1Sz.Width + (int)Math.Round(10f * scale));
                int pillX = (int)Math.Round(snapRect.X) + pillPad;
                Rectangle pIntRect = new Rectangle(pillX, innerTop, Math.Max(14, pW), innerH);
                using (var pp = CreateRoundedRect(new RectangleF(pIntRect.X, pIntRect.Y, pIntRect.Width, pIntRect.Height), 3.5f * scale))
                using (var pBr = new SolidBrush(swatchAccent))
                {
                    g.FillPath(pBr, pp);
                }
                TextRenderer.DrawText(
                    g,
                    cand1,
                    miniFnt,
                    pIntRect,
                    swatchAccentText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                int c2X = pIntRect.Right + (int)Math.Round(4f * scale);
                int c2W = (int)Math.Round(snapRect.Right) - c2X - pillPad;
                if (c2W > 6)
                {
                    Rectangle c2Rect = new Rectangle(c2X, innerTop, c2W, innerH);
                    TextRenderer.DrawText(
                        g,
                        cand2,
                        miniFnt,
                        c2Rect,
                        swatchText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }
        }

        private static Image _cachedBrandMark;
        private static bool _brandMarkLoaded;
        private static readonly object _brandMarkLock = new object();

        private static Image GetBrandMarkImage()
        {
            if (_brandMarkLoaded) return _cachedBrandMark;
            lock (_brandMarkLock)
            {
                if (_brandMarkLoaded) return _cachedBrandMark;
                _brandMarkLoaded = true;
                try
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    using (Stream s = asm.GetManifestResourceStream("RimeBrandMark.png"))
                    {
                        if (s != null)
                        {
                            using (Image raw = Image.FromStream(s))
                            {
                                _cachedBrandMark = new Bitmap(raw);
                            }
                        }
                    }
                }
                catch
                {
                    _cachedBrandMark = null;
                }
                return _cachedBrandMark;
            }
        }

        public static void PaintAppMark(Graphics g, Rectangle bounds, ThemePalette palette, Font refFont)
        {
            ThemePalette p = palette ?? ThemePalette.Light;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Image mark = GetBrandMarkImage();
            if (mark != null)
            {
                InterpolationMode prevInterp = g.InterpolationMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(mark, bounds);
                g.InterpolationMode = prevInterp;
                g.PixelOffsetMode = prevOffset;
                return;
            }
            float rad = Math.Min(bounds.Width, bounds.Height) * 0.24f;
            using (var path = CreateRoundedRect(new RectangleF(bounds.X, bounds.Y, bounds.Width - 1f, bounds.Height - 1f), rad))
            using (var br = new SolidBrush(p.Accent))
            {
                g.FillPath(br, path);
            }
            float em = Math.Max(8f, bounds.Height * 0.52f);
            using (var markFont = new Font("Microsoft YaHei UI", em, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(
                    g,
                    "韵",
                    markFont,
                    bounds,
                    Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        public static void PaintSetupBrandMark(Graphics g, Rectangle bounds, ThemePalette palette, Font refFont)
        {
            PaintAppMark(g, bounds, palette, refFont);
            int sz = Math.Min(bounds.Width, bounds.Height);
            if (sz < 18) return;
            float badgeD = Math.Max(10f, sz * 0.37f);
            float margin = Math.Max(1.0f, sz * 0.03f);
            float bx = bounds.Right - badgeD - margin;
            float by = bounds.Bottom - badgeD - margin;
            float ringW = Math.Max(1.2f, sz * 0.048f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var ringBr = new SolidBrush(palette != null ? palette.WindowBg : Color.White))
            {
                g.FillEllipse(ringBr, bx - ringW * 0.65f, by - ringW * 0.65f, badgeD + ringW * 1.3f, badgeD + ringW * 1.3f);
            }
            using (var pineBr = new SolidBrush(Color.FromArgb(14, 112, 75)))
            {
                g.FillEllipse(pineBr, bx, by, badgeD, badgeD);
            }
            float cx = bx + badgeD * 0.5f;
            float cy = by + badgeD * 0.5f;
            float sw = Math.Max(1.15f, badgeD * 0.105f);
            using (var pen = new Pen(Color.White, sw))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLine(pen, cx, cy - badgeD * 0.21f, cx, cy + badgeD * 0.19f);
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - badgeD * 0.18f, cy + badgeD * 0.03f),
                    new PointF(cx, cy + badgeD * 0.21f),
                    new PointF(cx + badgeD * 0.18f, cy + badgeD * 0.03f)
                });
            }
        }

        public static void ApplyThemeTree(Control root, ThemePalette palette)
        {
            if (root == null || palette == null) return;
            Form frm = root as Form;
            if (frm != null)
            {
                frm.BackColor = palette.WindowBg;
                frm.ForeColor = palette.Ink;
                DwmHelper.ApplyDarkTitleBar(frm, palette.IsDark);
            }
            ScrollableControl rootSc = root as ScrollableControl;
            if (rootSc != null && rootSc.AutoScroll)
            {
                DwmHelper.ApplyControlScrollTheme(rootSc, palette.IsDark);
            }
            ApplyThemeRecursive(root, palette);
        }

        private static void ApplyThemeRecursive(Control parent, ThemePalette palette)
        {
            foreach (Control c in parent.Controls)
            {
                var themeable = c as IThemeable;
                if (themeable != null)
                {
                    themeable.ApplyTheme(palette);
                }
                else
                {
                    string tag = c.Tag as string ?? "";
                    if (c is Label)
                    {
                        if (tag == "muted") c.ForeColor = palette.Muted;
                        else if (tag == "accent") c.ForeColor = palette.AccentInk;
                        else if (tag == "danger") c.ForeColor = palette.Danger;
                        else if (tag == "info") c.ForeColor = palette.InfoBlue;
                        else c.ForeColor = palette.Ink;
                    }
                    else if (c is TextBox)
                    {
                        c.BackColor = tag == "log" ? palette.LogBg : palette.InputBg;
                        c.ForeColor = tag == "log" ? palette.Muted : palette.Ink;
                        TextBox tb = (TextBox)c;
                        if (tb.Multiline || tb.ScrollBars != ScrollBars.None)
                        {
                            DwmHelper.ApplyControlScrollTheme(tb, palette.IsDark);
                        }
                    }
                    else if (c is Panel)
                    {
                        if (tag == "sidebar") c.BackColor = palette.SidebarBg;
                        else if (tag == "surface") c.BackColor = palette.Surface;
                        else if (tag == "hairline") c.BackColor = palette.Hairline;
                        else if (tag == "window") c.BackColor = palette.WindowBg;
                        else if (tag == "log") c.BackColor = palette.LogBg;
                    }
                }
                ScrollableControl sc = c as ScrollableControl;
                if (sc != null && sc.AutoScroll)
                {
                    DwmHelper.ApplyControlScrollTheme(sc, palette.IsDark);
                }
                if (c.Controls.Count > 0 && !(c is ModernInputBox))
                {
                    ApplyThemeRecursive(c, palette);
                }
            }
        }
    }
}
