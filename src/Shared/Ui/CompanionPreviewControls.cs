using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public enum PetExpression
    {
        Idle = 0,
        Happy = 1,
        Curious = 2,
        Sleepy = 3,
        Wink = 4,
        Excited = 5,
        Wave = 6,
        Shy = 7,
        Cool = 8,
        Surprised = 9,
        Cheer = 10,
        Snuggle = 11,
        RedHood = 12,
        Wizard = 13,
        Detective = 14,
        Astronaut = 15,
        Music = 16,
        Pout = 17,
        MilkTea = 18,
        Typing = 19
    }

    public static class PetFestivalCalendar
    {
        public const int FestivalCount = 12;

        private struct LunarYearRow
        {
            public int Year;
            public int CnyM, CnyD;
            public int QmD;
            public int DuanM, DuanD;
            public int QixiM, QixiD;
            public int MidM, MidD;

            public LunarYearRow(int y, int cm, int cd, int qd, int dm, int dd, int qm, int qdd, int mm, int md)
            {
                Year = y; CnyM = cm; CnyD = cd; QmD = qd;
                DuanM = dm; DuanD = dd; QixiM = qm; QixiD = qdd; MidM = mm; MidD = md;
            }
        }

        private static readonly LunarYearRow[] LunarTable = new LunarYearRow[]
        {
            new LunarYearRow(2025, 1, 29, 4, 5, 31, 8, 29, 10,  6),
            new LunarYearRow(2026, 2, 17, 5, 6, 19, 8, 19,  9, 25),
            new LunarYearRow(2027, 2,  6, 5, 6,  9, 8,  8,  9, 15),
            new LunarYearRow(2028, 1, 26, 4, 5, 28, 8, 26, 10,  3),
            new LunarYearRow(2029, 2, 13, 4, 6, 16, 8, 16,  9, 22),
            new LunarYearRow(2030, 2,  3, 5, 6,  5, 8,  5,  9, 12),
            new LunarYearRow(2031, 1, 23, 5, 6, 24, 8, 24, 10,  1),
            new LunarYearRow(2032, 2, 11, 4, 6, 12, 8, 12,  9, 19),
            new LunarYearRow(2033, 1, 31, 4, 6,  1, 8,  1,  9,  8),
            new LunarYearRow(2034, 2, 19, 5, 6, 20, 8, 20,  9, 27),
            new LunarYearRow(2035, 2,  8, 5, 6, 10, 8, 10,  9, 16),
            new LunarYearRow(2036, 1, 28, 4, 5, 30, 8, 28, 10,  4),
            new LunarYearRow(2037, 2, 15, 4, 6, 18, 8, 17,  9, 24),
            new LunarYearRow(2038, 2,  4, 5, 6,  7, 8,  7,  9, 13),
            new LunarYearRow(2039, 1, 24, 5, 5, 27, 8, 26, 10,  2),
            new LunarYearRow(2040, 2, 12, 4, 6, 14, 8, 14,  9, 20)
        };

        private static readonly string[] Names = new string[]
        {
            "圣诞暖冬季", "元旦迎新季", "春节大年季", "元宵灯会季",
            "浪漫情人季", "清明踏青季", "五一春游季", "端午安康季",
            "七夕鹊桥季", "中秋团圆季", "国庆欢庆季", "万圣奇幻夜"
        };

        private static readonly string[] Windows = new string[]
        {
            "12/12–12/28", "12/29–01/04", "除夕前5–正月十一", "正月十二–十七",
            "02/11–02/16", "清明前3–后3", "04/28–05/06", "五月初一–初八",
            "七月初五–初十", "八月十一–十九", "09/26–10/08", "10/24–11/02"
        };

        private static int ToJdn(int y, int m, int d)
        {
            int a = (14 - m) / 12;
            int y2 = y + 4800 - a;
            int m2 = m + 12 * a - 3;
            return d + (153 * m2 + 2) / 5 + 365 * y2 + y2 / 4 - y2 / 100 + y2 / 400 - 32045;
        }

        public static string GetFestivalName(int festIndex)
        {
            if (festIndex < 0 || festIndex >= FestivalCount) return "日常";
            return Names[festIndex];
        }

        public static string GetFestivalWindow(int festIndex)
        {
            if (festIndex < 0 || festIndex >= FestivalCount) return "";
            return Windows[festIndex];
        }

        public static int ResolveFestivalForDate(int year, int month, int day)
        {
            if (month < 1 || month > 12 || day < 1 || day > 31) return -1;
            int jdn = ToJdn(year, month, day);
            LunarYearRow? found = null;
            for (int i = 0; i < LunarTable.Length; i++)
            {
                if (LunarTable[i].Year == year)
                {
                    found = LunarTable[i];
                    break;
                }
            }

            int cnyJdn = found.HasValue ? ToJdn(year, found.Value.CnyM, found.Value.CnyD) : -1;
            int qmDay = found.HasValue ? found.Value.QmD : ((year >= 2000 && year <= 2099) ? ((int)((year % 100) * 0.2422 + 4.81) - ((year % 100) / 4)) : 5);
            int qmJdn = ToJdn(year, 4, qmDay);
            int duanJdn = found.HasValue ? ToJdn(year, found.Value.DuanM, found.Value.DuanD) : -1;
            int qixiJdn = found.HasValue ? ToJdn(year, found.Value.QixiM, found.Value.QixiD) : -1;
            int midJdn = found.HasValue ? ToJdn(year, found.Value.MidM, found.Value.MidD) : -1;

            if (cnyJdn > 0 && jdn >= cnyJdn - 1 && jdn <= cnyJdn + 3) return 2;
            if (month == 10 && day == 1) return 10;
            if (midJdn > 0 && jdn >= midJdn - 1 && jdn <= midJdn + 1) return 9;
            if (month == 2 && day == 14) return 4;

            if (cnyJdn > 0 && jdn >= cnyJdn - 6 && jdn <= cnyJdn + 10) return 2;
            if (cnyJdn > 0 && jdn >= cnyJdn + 11 && jdn <= cnyJdn + 16) return 3;
            if (midJdn > 0 && jdn >= midJdn - 4 && jdn <= midJdn + 4) return 9;
            if (jdn >= ToJdn(year, 9, 26) && jdn <= ToJdn(year, 10, 8)) return 10;
            if (month == 12 && day >= 12 && day <= 28) return 0;
            if ((month == 12 && day >= 29) || (month == 1 && day <= 4)) return 1;
            if (duanJdn > 0 && jdn >= duanJdn - 4 && jdn <= duanJdn + 3) return 7;
            if (qixiJdn > 0 && jdn >= qixiJdn - 2 && jdn <= qixiJdn + 3) return 8;
            if (jdn >= qmJdn - 3 && jdn <= qmJdn + 3) return 5;
            if (jdn >= ToJdn(year, 4, 28) && jdn <= ToJdn(year, 5, 6)) return 6;
            if (month == 2 && day >= 11 && day <= 16) return 4;
            if (jdn >= ToJdn(year, 10, 24) && jdn <= ToJdn(year, 11, 2)) return 11;

            return -1;
        }

        public static int ResolveTodayFestival()
        {
            DateTime now = DateTime.Now;
            return ResolveFestivalForDate(now.Year, now.Month, now.Day);
        }
    }

    public static class PetSpriteBank
    {
        public const int FrameCount = 20;
        public const int FestivalCount = 12;
        private static readonly object _syncLock = new object();
        private static readonly Dictionary<string, Bitmap[]> _cache = new Dictionary<string, Bitmap[]>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Bitmap> _festCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);

        public static string GetSkinDisplayName(string themePreset)
        {
            return SkinCatalog.GetDisplayName(themePreset);
        }

        public static Color GetSkinAccentColor(string themePreset, bool isDark)
        {
            string p = InstalledState.SanitizeThemePreset(themePreset);
            if (p == "apple_sequoia") return isDark ? Color.FromArgb(10, 132, 255) : Color.FromArgb(0, 122, 255);
            if (p == "apple_glass") return isDark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(14, 165, 233);
            if (p == "apple_graphite") return isDark ? Color.FromArgb(130, 138, 148) : Color.FromArgb(75, 85, 99);
            if (p == "peach_blossom") return isDark ? Color.FromArgb(255, 138, 122) : Color.FromArgb(244, 108, 92);
            if (p == "lilac_mist") return isDark ? Color.FromArgb(167, 139, 250) : Color.FromArgb(139, 108, 246);
            if (p == "wechat") return isDark ? Color.FromArgb(34, 204, 114) : Color.FromArgb(7, 193, 96);
            return isDark ? Color.FromArgb(35, 181, 124) : Color.FromArgb(15, 122, 82);
        }

        private static bool TryGetSyncSpec(string themePreset, bool syncEnabled, out float targetH, out float satMul, out float baseL, out float slope)
        {
            targetH = 155f; satMul = 1f; baseL = 0.32f; slope = 1f;
            if (!syncEnabled) return false;
            string p = InstalledState.SanitizeThemePreset(themePreset);
            if (p == "apple_sequoia") { targetH = 211f; satMul = 1.28f; baseL = 0.46f; slope = 0.90f; return true; }
            if (p == "apple_glass") { targetH = 198f; satMul = 1.18f; baseL = 0.52f; slope = 0.88f; return true; }
            if (p == "apple_graphite") { targetH = 220f; satMul = 0.08f; baseL = 0.30f; slope = 1.00f; return true; }
            if (p == "peach_blossom") { targetH = 7f; satMul = 1.32f; baseL = 0.62f; slope = 0.78f; return true; }
            if (p == "lilac_mist") { targetH = 254f; satMul = 1.26f; baseL = 0.61f; slope = 0.80f; return true; }
            if (p == "wechat") { targetH = 149f; satMul = 1.24f; baseL = 0.38f; slope = 0.94f; return true; }
            return false;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - e0) / (e1 - e0)));
            return t * t * (3f - 2f * t);
        }

        private static void RgbFloatToHsl(float r, float g, float b, out float hDeg, out float s, out float l, out float chroma)
        {
            float mx = Math.Max(r, Math.Max(g, b));
            float mn = Math.Min(r, Math.Min(g, b));
            chroma = mx - mn;
            l = (mx + mn) * 0.5f;
            hDeg = 0f;
            s = 0f;
            if (chroma > 1e-5f)
            {
                s = (l > 0.5f) ? (chroma / (2f - mx - mn)) : (chroma / (mx + mn));
                if (mx == r) hDeg = ((g - b) / chroma + (g < b ? 6f : 0f)) * 60f;
                else if (mx == g) hDeg = ((b - r) / chroma + 2f) * 60f;
                else hDeg = ((r - g) / chroma + 4f) * 60f;
            }
        }

        private static float Hue2Rgb(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }

        private static void HslToRgbFloat(float hDeg, float s, float l, out float r, out float g, out float b)
        {
            float h = (((hDeg % 360f) + 360f) % 360f) / 360f;
            if (s <= 1e-5f)
            {
                r = l; g = l; b = l;
                return;
            }
            float q = (l < 0.5f) ? (l * (1f + s)) : (l + s - l * s);
            float p = 2f * l - q;
            r = Hue2Rgb(p, q, h + 1f / 3f);
            g = Hue2Rgb(p, q, h);
            b = Hue2Rgb(p, q, h - 1f / 3f);
        }

        private static void RecolorBitmapAccessories(Bitmap bmp, float targetH, float satMul, float baseL, float slope)
        {
            if (bmp == null) return;
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int len = bd.Stride * bmp.Height;
                byte[] px = new byte[len];
                Marshal.Copy(bd.Scan0, px, 0, len);
                for (int y = 0; y < bmp.Height; y++)
                {
                    int rowOff = y * bd.Stride;
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int o = rowOff + x * 4;
                        byte aByte = px[o + 3];
                        if (aByte < 6) continue;
                        float af = aByte / 255f;
                        float rf = Math.Min(1f, px[o + 2] / (float)aByte);
                        float gf = Math.Min(1f, px[o + 1] / (float)aByte);
                        float bf = Math.Min(1f, px[o] / (float)aByte);

                        float h, s, l, chroma;
                        RgbFloatToHsl(rf, gf, bf, out h, out s, out l, out chroma);
                        float w = SmoothStep(95f, 118f, h) * (1f - SmoothStep(182f, 208f, h)) *
                                  SmoothStep(0.08f, 0.17f, s) * SmoothStep(0.025f, 0.08f, chroma);
                        if (w <= 0.005f) continue;

                        float ns = Math.Max(0f, Math.Min(1f, s * satMul));
                        float nl = baseL + (l - 0.32f) * slope;
                        if (l < 0.23f) nl = Math.Min(nl, 0.22f + (l - 0.14f) * 1.1f);
                        nl = Math.Max(0.07f, Math.Min(0.95f, nl));

                        float nrf, ngf, nbf;
                        HslToRgbFloat(targetH, ns, nl, out nrf, out ngf, out nbf);
                        rf = rf + (nrf - rf) * w;
                        gf = gf + (ngf - gf) * w;
                        bf = bf + (nbf - bf) * w;

                        px[o + 2] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, rf * af)) * 255f);
                        px[o + 1] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, gf * af)) * 255f);
                        px[o] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, bf * af)) * 255f);
                    }
                }
                Marshal.Copy(px, 0, bd.Scan0, len);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static void RecolorBitmapHeadFeatures(Bitmap bmp, float targetH, float satMul, float baseL, float slope)
        {
            if (bmp == null) return;
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int len = bd.Stride * bmp.Height;
                byte[] px = new byte[len];
                Marshal.Copy(bd.Scan0, px, 0, len);
                float hPx = Math.Max(1f, bmp.Height);
                for (int y = 0; y < bmp.Height; y++)
                {
                    float yNorm = y / hPx;
                    float wY = 1f - SmoothStep(0.56f, 0.63f, yNorm);
                    if (wY <= 0.005f) break;
                    int rowOff = y * bd.Stride;
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int o = rowOff + x * 4;
                        byte aByte = px[o + 3];
                        if (aByte < 6) continue;
                        float af = aByte / 255f;
                        float rf = Math.Min(1f, px[o + 2] / (float)aByte);
                        float gf = Math.Min(1f, px[o + 1] / (float)aByte);
                        float bf = Math.Min(1f, px[o] / (float)aByte);

                        float h, s, l, chroma;
                        RgbFloatToHsl(rf, gf, bf, out h, out s, out l, out chroma);
                        float w = wY *
                                  SmoothStep(126f, 138f, h) * (1f - SmoothStep(170f, 184f, h)) *
                                  SmoothStep(0.08f, 0.17f, s) * SmoothStep(0.025f, 0.08f, chroma);
                        if (w <= 0.005f) continue;

                        float ns = Math.Max(0f, Math.Min(1f, s * satMul));
                        float nl = baseL + (l - 0.32f) * slope;
                        if (l < 0.23f) nl = Math.Min(nl, 0.22f + (l - 0.14f) * 1.1f);
                        nl = Math.Max(0.07f, Math.Min(0.95f, nl));

                        float nrf, ngf, nbf;
                        HslToRgbFloat(targetH, ns, nl, out nrf, out ngf, out nbf);
                        rf = rf + (nrf - rf) * w;
                        gf = gf + (ngf - gf) * w;
                        bf = bf + (nbf - bf) * w;

                        px[o + 2] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, rf * af)) * 255f);
                        px[o + 1] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, gf * af)) * 255f);
                        px[o] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, bf * af)) * 255f);
                    }
                }
                Marshal.Copy(px, 0, bd.Scan0, len);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static Bitmap[] LoadStripFrames(string resourceName, bool is3a, bool applyRecolor, float targetH, float satMul, float baseL, float slope)
        {
            var frames = new Bitmap[FrameCount];
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream(resourceName))
                {
                    if (st == null) return frames;
                    using (var strip = new Bitmap(st))
                    {
                        int frameW = Math.Max(1, strip.Width / FrameCount);
                        int frameH = Math.Max(1, strip.Height);
                        for (int i = 0; i < FrameCount; i++)
                        {
                            var bmp = new Bitmap(frameW, frameH, PixelFormat.Format32bppPArgb);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.Clear(Color.Transparent);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                Rectangle src = new Rectangle(i * frameW, 0, frameW, frameH);
                                Rectangle dst = new Rectangle(0, 0, frameW, frameH);
                                g.DrawImage(strip, dst, src, GraphicsUnit.Pixel);
                            }
                            if (applyRecolor)
                            {
                                if (i < 12 || i >= 16)
                                {
                                    RecolorBitmapAccessories(bmp, targetH, satMul, baseL, slope);
                                }
                                else if (is3a)
                                {
                                    RecolorBitmapHeadFeatures(bmp, targetH, satMul, baseL, slope);
                                }
                            }
                            frames[i] = bmp;
                        }
                    }
                }
            }
            catch { }
            return frames;
        }

        public static Bitmap[] GetFrames(string petSkin)
        {
            return GetFrames(petSkin, "warm_stone", false);
        }

        public static Bitmap[] GetFrames(string petSkin, string themePreset, bool syncSkinColor)
        {
            string skin = InstalledState.SanitizePetSkin(petSkin);
            float tH, sMul, bL, sl;
            bool doRecolor = TryGetSyncSpec(themePreset, syncSkinColor, out tH, out sMul, out bL, out sl);
            string cacheKey = skin + "|" + (doRecolor ? InstalledState.SanitizeThemePreset(themePreset) : "orig");
            lock (_syncLock)
            {
                Bitmap[] existing;
                if (_cache.TryGetValue(cacheKey, out existing))
                {
                    return existing;
                }
                string resName = (skin == "3b") ? "PetStrip3B.png" : "PetStrip3A.png";
                Bitmap[] created = LoadStripFrames(resName, skin == "3a", doRecolor, tH, sMul, bL, sl);
                _cache[cacheKey] = created;
                return created;
            }
        }

        public static Bitmap GetFestivalFrame(string petSkin, int festIndex)
        {
            return GetFestivalFrame(petSkin, festIndex, "warm_stone", false);
        }

        public static Bitmap GetFestivalFrame(string petSkin, int festIndex, string themePreset, bool syncSkinColor)
        {
            if (festIndex < 0 || festIndex >= FestivalCount) return null;
            string skin = InstalledState.SanitizePetSkin(petSkin);
            float tH, sMul, bL, sl;
            bool doRecolor = TryGetSyncSpec(themePreset, syncSkinColor, out tH, out sMul, out bL, out sl);
            bool applyHeadSync = (skin == "3a") && doRecolor;
            string cacheKey = skin + "|fest|" + festIndex + "|" + (applyHeadSync ? InstalledState.SanitizeThemePreset(themePreset) : "orig");
            lock (_syncLock)
            {
                Bitmap cached;
                if (_festCache.TryGetValue(cacheKey, out cached))
                {
                    return cached;
                }
                Bitmap result = null;
                try
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    string resName = (skin == "3b") ? "PetFest3B.png" : "PetFest3A.png";
                    using (Stream st = asm.GetManifestResourceStream(resName))
                    {
                        if (st != null)
                        {
                            using (var strip = new Bitmap(st))
                            {
                                int frameW = Math.Max(1, strip.Width / FestivalCount);
                                int frameH = Math.Max(1, strip.Height);
                                result = new Bitmap(frameW, frameH, PixelFormat.Format32bppPArgb);
                                using (Graphics g = Graphics.FromImage(result))
                                {
                                    g.Clear(Color.Transparent);
                                    g.DrawImage(strip, new Rectangle(0, 0, frameW, frameH), new Rectangle(festIndex * frameW, 0, frameW, frameH), GraphicsUnit.Pixel);
                                }
                                if (applyHeadSync)
                                {
                                    RecolorBitmapHeadFeatures(result, tH, sMul, bL, sl);
                                }
                            }
                        }
                    }
                }
                catch { result = null; }
                if (result != null)
                {
                    _festCache[cacheKey] = result;
                }
                return result;
            }
        }

        public static bool AreBothSkinsLoaded()
        {
            Bitmap[] a = GetFrames("3a");
            Bitmap[] b = GetFrames("3b");
            if (a == null || b == null || a.Length < FrameCount || b.Length < FrameCount) return false;
            for (int i = 0; i < FrameCount; i++)
            {
                if (a[i] == null || b[i] == null) return false;
            }
            return true;
        }
    }

    internal sealed class PetParticle
    {
        public string Text;
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Age;
        public float Life;
        public Color Color;
    }

    public sealed class PetMotionEngine
    {
        private PetExpression _curExpr = PetExpression.Idle;
        private PetExpression _prevExpr = PetExpression.Idle;
        private float _fadeElapsed = 0.2f;
        private const float FadeDuration = 0.15f;

        private float _breathT = 0f;
        private PetExpression? _actionExpr;
        private float _actionElapsed = 0f;
        private float _actionDuration = 0f;
        private float _tiltDeg = 0f;
        private float _targetTiltDeg = 0f;
        private float _peekProgress = 0f;
        private float _idleSinceAction = 0f;
        private readonly Random _rng = new Random();
        private readonly List<PetParticle> _particles = new List<PetParticle>();

        public bool IsBurstActive
        {
            get
            {
                if (_fadeElapsed < FadeDuration) return true;
                if (_actionExpr.HasValue) return true;
                if (Math.Abs(_tiltDeg) > 0.2f || Math.Abs(_targetTiltDeg) > 0.2f) return true;
                if (_particles.Count > 0) return true;
                return false;
            }
        }

        public PetExpression CurrentExpression
        {
            get { return _curExpr; }
        }

        public void SetDragTilt(float velocityX)
        {
            float clamped = Math.Max(-14f, Math.Min(14f, velocityX * 0.65f));
            _targetTiltDeg = clamped;
        }

        public void TriggerAction(PetExpression expr, ThemePalette pal, bool emitParticles)
        {
            _idleSinceAction = 0f;
            if (expr != _curExpr)
            {
                _prevExpr = _curExpr;
                _curExpr = expr;
                _fadeElapsed = 0f;
            }

            _actionExpr = expr;
            _actionElapsed = 0f;
            if (expr == PetExpression.Sleepy) _actionDuration = 2.6f;
            else if (expr == PetExpression.Excited) _actionDuration = 1.45f;
            else if (expr == PetExpression.Wave) _actionDuration = 1.35f;
            else if (expr == PetExpression.Curious) _actionDuration = 1.3f;
            else if (expr == PetExpression.Shy) _actionDuration = 1.45f;
            else if (expr == PetExpression.Wink) _actionDuration = 1.1f;
            else if (expr == PetExpression.Cool) _actionDuration = 1.4f;
            else if (expr == PetExpression.Surprised) _actionDuration = 1.2f;
            else if (expr == PetExpression.Cheer) _actionDuration = 1.5f;
            else if (expr == PetExpression.Snuggle) _actionDuration = 1.65f;
            else if (expr == PetExpression.RedHood || expr == PetExpression.Wizard || expr == PetExpression.Detective || expr == PetExpression.Astronaut) _actionDuration = 1.85f;
            else if (expr == PetExpression.Music) _actionDuration = 1.75f;
            else if (expr == PetExpression.Pout) _actionDuration = 1.65f;
            else if (expr == PetExpression.MilkTea) _actionDuration = 1.70f;
            else if (expr == PetExpression.Typing) _actionDuration = 1.55f;
            else _actionDuration = 1.25f;

            if (emitParticles)
            {
                Color accent = (pal != null) ? pal.Accent : Color.FromArgb(15, 122, 82);
                Color gold = Color.FromArgb(245, 158, 11);
                Color rose = Color.FromArgb(244, 114, 182);
                Color sky = Color.FromArgb(56, 189, 248);

                if (expr == PetExpression.Happy)
                {
                    AddParticle("✦", 0.72f, 0.25f, 8f, -26f, 0.95f, gold);
                    AddParticle("✦", 0.28f, 0.30f, -8f, -24f, 0.9f, accent);
                }
                else if (expr == PetExpression.Curious)
                {
                    AddParticle("?", 0.76f, 0.22f, 4f, -22f, 1.0f, sky);
                }
                else if (expr == PetExpression.Sleepy)
                {
                    AddParticle("z", 0.72f, 0.28f, 6f, -18f, 1.1f, sky);
                    AddParticle("Z", 0.80f, 0.20f, 8f, -20f, 1.3f, sky);
                }
                else if (expr == PetExpression.Wink)
                {
                    AddParticle("★", 0.74f, 0.24f, 9f, -24f, 0.95f, gold);
                }
                else if (expr == PetExpression.Excited)
                {
                    AddParticle("★", 0.24f, 0.24f, -10f, -28f, 1.05f, gold);
                    AddParticle("✦", 0.76f, 0.22f, 10f, -30f, 1.05f, accent);
                }
                else if (expr == PetExpression.Wave)
                {
                    AddParticle("Hi~", 0.74f, 0.24f, 6f, -20f, 1.05f, accent);
                }
                else if (expr == PetExpression.Shy)
                {
                    AddParticle("♥", 0.74f, 0.25f, 6f, -22f, 1.0f, rose);
                }
                else if (expr == PetExpression.Cool)
                {
                    AddParticle("Cool", 0.68f, 0.20f, 6f, -22f, 1.05f, accent);
                    AddParticle("✦", 0.26f, 0.26f, -8f, -20f, 0.95f, gold);
                }
                else if (expr == PetExpression.Surprised)
                {
                    AddParticle("!", 0.76f, 0.20f, 4f, -26f, 0.95f, gold);
                }
                else if (expr == PetExpression.Cheer)
                {
                    AddParticle("♥", 0.24f, 0.24f, -10f, -28f, 1.1f, rose);
                    AddParticle("★", 0.76f, 0.22f, 10f, -30f, 1.1f, gold);
                    AddParticle("✦", 0.50f, 0.16f, 0f, -32f, 1.05f, accent);
                }
                else if (expr == PetExpression.Snuggle)
                {
                    AddParticle("♥", 0.72f, 0.25f, 6f, -20f, 1.15f, rose);
                    AddParticle("~", 0.26f, 0.28f, -6f, -18f, 1.0f, accent);
                }
                else if (expr == PetExpression.RedHood || expr == PetExpression.Wizard || expr == PetExpression.Detective || expr == PetExpression.Astronaut)
                {
                    AddParticle("✦", 0.24f, 0.24f, -12f, -28f, 1.05f, accent);
                    AddParticle("★", 0.76f, 0.24f, 12f, -28f, 1.05f, gold);
                    AddParticle("✧", 0.50f, 0.16f, 0f, -32f, 1.0f, rose);
                }
                else if (expr == PetExpression.Music)
                {
                    AddParticle("♪", 0.74f, 0.24f, 8f, -24f, 1.15f, accent);
                    AddParticle("♫", 0.24f, 0.26f, -6f, -22f, 1.15f, sky);
                }
                else if (expr == PetExpression.Pout)
                {
                    AddParticle("...", 0.74f, 0.24f, 4f, -16f, 1.1f, sky);
                }
                else if (expr == PetExpression.MilkTea)
                {
                    AddParticle("♥", 0.74f, 0.24f, 6f, -22f, 1.1f, rose);
                    AddParticle("✦", 0.26f, 0.28f, -6f, -20f, 1.0f, gold);
                }
                else if (expr == PetExpression.Typing)
                {
                    AddParticle("✦", 0.76f, 0.24f, 10f, -26f, 1.0f, accent);
                    AddParticle("★", 0.24f, 0.26f, -10f, -24f, 1.0f, gold);
                }
            }
        }

        private void AddParticle(string text, float normX, float normY, float vx, float vy, float life, Color color)
        {
            if (_particles.Count >= 6) _particles.RemoveAt(0);
            _particles.Add(new PetParticle
            {
                Text = text,
                X = normX,
                Y = normY,
                Vx = vx,
                Vy = vy,
                Age = 0f,
                Life = life,
                Color = color
            });
        }

        public void SetStaticForAudit(PetExpression expr)
        {
            _curExpr = expr;
            _prevExpr = expr;
            _fadeElapsed = FadeDuration;
            _actionExpr = null;
            _breathT = 0.2f;
            _tiltDeg = 0f;
            _targetTiltDeg = 0f;
            _particles.Clear();
        }

        public void Step(float dt, bool allowAutoIdles, ThemePalette pal)
        {
            if (dt <= 0f) dt = 0.03f;
            if (dt > 0.15f) dt = 0.15f;

            _breathT = (_breathT + dt) % 6283.1853f;
            if (_fadeElapsed < FadeDuration)
            {
                _fadeElapsed = Math.Min(FadeDuration, _fadeElapsed + dt);
            }

            _tiltDeg += (_targetTiltDeg - _tiltDeg) * Math.Min(1f, dt * 14f);
            _targetTiltDeg *= (float)Math.Max(0.0, 1.0 - dt * 10.0);

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                PetParticle p = _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    _particles.RemoveAt(i);
                }
            }

            if (_actionExpr.HasValue)
            {
                _actionElapsed += dt;
                if (_actionElapsed >= _actionDuration)
                {
                    _actionExpr = null;
                    if (_curExpr != PetExpression.Idle)
                    {
                        _prevExpr = _curExpr;
                        _curExpr = PetExpression.Idle;
                        _fadeElapsed = 0f;
                    }
                }
            }
            else if (allowAutoIdles)
            {
                _idleSinceAction += dt;
                if (_idleSinceAction > 20f)
                {
                    _idleSinceAction = -(_rng.Next(0, 10));
                    PetExpression[] pool = new PetExpression[]
                    {
                        PetExpression.Wink,
                        PetExpression.Curious,
                        PetExpression.Wave,
                        PetExpression.Happy,
                        PetExpression.Sleepy,
                        PetExpression.Cool,
                        PetExpression.Snuggle
                    };
                    TriggerAction(pool[_rng.Next(pool.Length)], pal, false);
                }
            }
        }

        public void UpdateEdgePeek(bool peeking, float dt)
        {
            float target = peeking ? 1f : 0f;
            _peekProgress += (target - _peekProgress) * Math.Min(1f, dt * 10f);
        }

        public float PeekProgress
        {
            get { return _peekProgress; }
        }

        private void ComputePose(out float offsetX, out float offsetY, out float scaleX, out float scaleY, out float rotDeg)
        {
            float slow = (float)Math.Sin(_breathT * 2.2);
            scaleX = 1f + 0.018f * slow;
            scaleY = 1f - 0.022f * slow;
            offsetX = 0f;
            offsetY = 0f;
            rotDeg = _tiltDeg + 1.1f * (float)Math.Sin(_breathT * 1.4);

            if (_actionExpr.HasValue && _actionDuration > 0f)
            {
                float u = Math.Max(0f, Math.Min(1f, _actionElapsed / _actionDuration));
                PetExpression act = _actionExpr.Value;

                if (act == PetExpression.Happy || act == PetExpression.Wink)
                {
                    float arc = (float)Math.Sin(u * Math.PI);
                    offsetY = -arc * (act == PetExpression.Happy ? 13f : 8f);
                    float sq = (u > 0.72f) ? (float)Math.Sin((u - 0.72f) / 0.28f * Math.PI) : 0f;
                    scaleX = 1f + 0.08f * sq - 0.04f * arc;
                    scaleY = 1f - 0.08f * sq + 0.05f * arc;
                    rotDeg += (act == PetExpression.Wink ? 5.5f : 3.5f) * (float)Math.Sin(u * Math.PI * 2.0);
                }
                else if (act == PetExpression.Excited || act == PetExpression.Cheer ||
                         act == PetExpression.RedHood || act == PetExpression.Wizard ||
                         act == PetExpression.Detective || act == PetExpression.Astronaut)
                {
                    float hops = Math.Abs((float)Math.Sin(u * Math.PI * 3.0));
                    offsetY = -hops * (act == PetExpression.Cheer ? 16f : 14f);
                    scaleX = 1f - 0.055f * hops;
                    scaleY = 1f + 0.065f * hops;
                    rotDeg += (act == PetExpression.Cheer ? 6.5f : 5f) * (float)Math.Sin(u * Math.PI * 6.0);
                }
                else if (act == PetExpression.Music || act == PetExpression.MilkTea || act == PetExpression.Typing)
                {
                    float env = (float)Math.Sin(u * Math.PI);
                    rotDeg += 6.5f * (float)Math.Sin(u * Math.PI * 4.0) * env;
                    offsetY = -4.5f * Math.Abs((float)Math.Sin(u * Math.PI * 4.0)) * env;
                }
                else if (act == PetExpression.Pout)
                {
                    float d = (float)Math.Sin(u * Math.PI);
                    scaleX = 1f + 0.04f * d;
                    scaleY = 1f - 0.045f * d;
                    offsetY = 3f * d;
                    rotDeg += -5f * d;
                }
                else if (act == PetExpression.Curious)
                {
                    float env = (float)Math.Sin(u * Math.PI);
                    rotDeg += 11f * env;
                    offsetX = 2.5f * env;
                    scaleX = 1f + 0.02f * env;
                }
                else if (act == PetExpression.Wave)
                {
                    float env = (float)Math.Sin(u * Math.PI);
                    rotDeg += 7.5f * (float)Math.Sin(u * Math.PI * 4.0) * env;
                    offsetY = -2.5f * Math.Abs((float)Math.Sin(u * Math.PI * 2.0));
                }
                else if (act == PetExpression.Shy || act == PetExpression.Snuggle)
                {
                    float env = (float)Math.Sin(u * Math.PI);
                    offsetX = 3.5f * (float)Math.Sin(u * Math.PI * 5.0) * env;
                    scaleX = 1f + (act == PetExpression.Snuggle ? 0.055f : 0.03f) * env;
                    scaleY = 1f - (act == PetExpression.Snuggle ? 0.055f : 0.03f) * env;
                    offsetY = (act == PetExpression.Snuggle ? 3.5f : 1f) * env;
                }
                else if (act == PetExpression.Cool)
                {
                    float env = (float)Math.Sin(u * Math.PI);
                    rotDeg += -7f * env + 3f * (float)Math.Sin(u * Math.PI * 4.0) * env;
                    offsetY = -5f * Math.Abs((float)Math.Sin(u * Math.PI * 2.0));
                }
                else if (act == PetExpression.Surprised)
                {
                    float pop = (float)Math.Sin(Math.Min(1.0, u * 3.0) * Math.PI);
                    offsetY = -11f * pop;
                    scaleX = 1f - 0.07f * pop;
                    scaleY = 1f + 0.09f * pop;
                    offsetX = 2.5f * (float)Math.Sin(u * Math.PI * 10.0) * (1f - u);
                }
                else if (act == PetExpression.Sleepy)
                {
                    float d = (float)Math.Sin(u * Math.PI);
                    scaleX = 1f + 0.035f * d;
                    scaleY = 1f - 0.04f * d;
                    offsetY = 2.5f * d;
                    rotDeg += 3.5f * (float)Math.Sin(u * Math.PI * 2.0);
                }
            }
        }

        public void Render(Graphics g, RectangleF bounds, string petSkin, ThemePalette pal, bool drawShadow)
        {
            Render(g, bounds, petSkin, "warm_stone", false, pal, drawShadow);
        }

        public void Render(Graphics g, RectangleF bounds, string petSkin, string themePreset, bool syncSkinColor, ThemePalette pal, bool drawShadow)
        {
            if (g == null || bounds.Width <= 2f || bounds.Height <= 2f) return;
            Bitmap[] frames = PetSpriteBank.GetFrames(petSkin, themePreset, syncSkinColor);
            if (frames == null || frames.Length < PetSpriteBank.FrameCount) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float offX, offY, sx, sy, rotDeg;
            ComputePose(out offX, out offY, out sx, out sy, out rotDeg);

            float unitScale = Math.Max(0.35f, bounds.Width / 108f);
            float padTop = 10f * unitScale;
            float padBot = 8f * unitScale;
            float spriteSize = Math.Min(bounds.Width - 10f * unitScale, bounds.Height - padTop - padBot);
            float spriteX = bounds.X + (bounds.Width - spriteSize) * 0.5f;
            float spriteY = bounds.Bottom - padBot - spriteSize;

            if (drawShadow)
            {
                float jumpFactor = Math.Max(0.45f, 1f - (-offY / 28f));
                float sw = spriteSize * 0.56f * jumpFactor;
                float sh = Math.Max(3f, spriteSize * 0.085f * jumpFactor);
                float sx0 = bounds.X + (bounds.Width - sw) * 0.5f + offX * unitScale * 0.4f;
                float sy0 = bounds.Bottom - padBot - sh * 0.45f;
                int shadowAlpha = (int)Math.Round(((pal != null && pal.IsDark) ? 95 : 46) * jumpFactor);
                using (var sBr = new SolidBrush(Color.FromArgb(shadowAlpha, 12, 18, 15)))
                {
                    g.FillEllipse(sBr, sx0, sy0, sw, sh);
                }
            }

            float pivotX = spriteX + spriteSize * 0.5f;
            float pivotY = spriteY + spriteSize * 0.92f;

            GraphicsState savedState = g.Save();
            try
            {
                g.TranslateTransform(pivotX + offX * unitScale, pivotY + offY * unitScale);
                g.RotateTransform(rotDeg);
                g.ScaleTransform(sx, sy);
                g.TranslateTransform(-pivotX, -pivotY);

                float alpha = (_fadeElapsed >= FadeDuration) ? 1f : Math.Max(0f, Math.Min(1f, _fadeElapsed / FadeDuration));
                Bitmap curBmp = frames[(int)_curExpr] ?? frames[0];
                Bitmap prevBmp = frames[(int)_prevExpr] ?? curBmp;
                RectangleF destRect = new RectangleF(spriteX, spriteY, spriteSize, spriteSize);

                if (alpha < 0.99f && prevBmp != null && prevBmp != curBmp)
                {
                    DrawBitmapWithAlpha(g, prevBmp, destRect, 1f - alpha);
                    if (curBmp != null) DrawBitmapWithAlpha(g, curBmp, destRect, alpha);
                }
                else if (curBmp != null)
                {
                    g.DrawImage(curBmp, destRect, new RectangleF(0f, 0f, curBmp.Width, curBmp.Height), GraphicsUnit.Pixel);
                }
            }
            finally
            {
                g.Restore(savedState);
            }

            if (_particles.Count > 0)
            {
                using (var pFont = new Font("Microsoft YaHei UI", Math.Max(7.5f, 10f * unitScale), FontStyle.Bold))
                {
                    for (int i = 0; i < _particles.Count; i++)
                    {
                        PetParticle pt = _particles[i];
                        float u = Math.Max(0f, Math.Min(1f, pt.Age / Math.Max(0.1f, pt.Life)));
                        float fade = (u < 0.25f) ? (u / 0.25f) : (1f - (u - 0.25f) / 0.75f);
                        int a = Math.Max(0, Math.Min(255, (int)Math.Round(255f * fade)));
                        float px = bounds.X + pt.X * bounds.Width + pt.Vx * u * unitScale;
                        float py = bounds.Y + pt.Y * bounds.Height + pt.Vy * u * unitScale;
                        using (var br = new SolidBrush(Color.FromArgb(a, pt.Color)))
                        {
                            g.DrawString(pt.Text, pFont, br, px - 8f * unitScale, py - 8f * unitScale);
                        }
                    }
                }
            }
        }

        private static void DrawBitmapWithAlpha(Graphics g, Bitmap bmp, RectangleF destRect, float alpha)
        {
            if (bmp == null || alpha <= 0.01f) return;
            var cm = new ColorMatrix();
            cm.Matrix33 = alpha;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                PointF[] pts = new PointF[]
                {
                    new PointF(destRect.Left, destRect.Top),
                    new PointF(destRect.Right, destRect.Top),
                    new PointF(destRect.Left, destRect.Bottom)
                };
                g.DrawImage(bmp, pts, new RectangleF(0f, 0f, bmp.Width, bmp.Height), GraphicsUnit.Pixel, ia);
            }
        }
    }

    public sealed class PetPreviewBox : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _displayMode = "tray";
        private string _themePreset = "warm_stone";
        private bool _syncSkinColor = true;
        private readonly PetMotionEngine _engine = new PetMotionEngine();
        private readonly System.Windows.Forms.Timer _timer;
        private readonly string[] _cycleActions = new string[]
        {
            "happy", "wave", "excited", "curious", "wink", "shy", "cool", "surprised", "cheer", "snuggle",
            "redhood", "wizard", "detective", "astronaut", "music", "pout", "milktea", "typing"
        };
        private int _actionCursor = 0;
        private int _idleTicks = 0;
        private bool _staticAudit = false;

        public string ThemePreset
        {
            get { return _themePreset; }
            set { _themePreset = InstalledState.SanitizeThemePreset(value); Invalidate(); }
        }

        public bool SyncSkinColor
        {
            get { return _syncSkinColor; }
            set { _syncSkinColor = value; Invalidate(); }
        }

        public string DisplayMode
        {
            get { return _displayMode; }
            set
            {
                string next = (value ?? "tray").Trim().ToLowerInvariant();
                if (_displayMode != next)
                {
                    _displayMode = next;
                    UpdateTimerState();
                    Invalidate();
                }
            }
        }

        public PetPreviewBox()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(108, 108);

            _timer = new System.Windows.Forms.Timer { Interval = 90 };
            _timer.Tick += OnAnimTick;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        public void TriggerPlayfulBounce()
        {
            if (_displayMode != "pet_3a" && _displayMode != "pet_3b") return;
            string act = _cycleActions[_actionCursor % _cycleActions.Length];
            _actionCursor++;
            PetExpression expr = PetExpression.Happy;
            if (act == "wave") expr = PetExpression.Wave;
            else if (act == "excited") expr = PetExpression.Excited;
            else if (act == "curious") expr = PetExpression.Curious;
            else if (act == "wink") expr = PetExpression.Wink;
            else if (act == "shy") expr = PetExpression.Shy;
            else if (act == "cool") expr = PetExpression.Cool;
            else if (act == "surprised") expr = PetExpression.Surprised;
            else if (act == "cheer") expr = PetExpression.Cheer;
            else if (act == "snuggle") expr = PetExpression.Snuggle;
            else if (act == "redhood") expr = PetExpression.RedHood;
            else if (act == "wizard") expr = PetExpression.Wizard;
            else if (act == "detective") expr = PetExpression.Detective;
            else if (act == "astronaut") expr = PetExpression.Astronaut;
            else if (act == "music") expr = PetExpression.Music;
            else if (act == "pout") expr = PetExpression.Pout;
            else if (act == "milktea") expr = PetExpression.MilkTea;
            else if (act == "typing") expr = PetExpression.Typing;

            _engine.TriggerAction(expr, _palette, true);
            _idleTicks = 0;
            if (!_staticAudit)
            {
                _timer.Interval = 30;
                if (Visible && IsHandleCreated && !_timer.Enabled) _timer.Start();
            }
            Invalidate();
        }

        public void SetStaticForAudit()
        {
            _staticAudit = true;
            _timer.Stop();
            _engine.SetStaticForAudit(PetExpression.Idle);
            Invalidate();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            if (_staticAudit || IsDisposed || !Visible || !IsHandleCreated)
            {
                _timer.Stop();
                return;
            }
            if (_displayMode != "pet_3a" && _displayMode != "pet_3b")
            {
                _timer.Stop();
                return;
            }

            float dt = _timer.Interval / 1000f;
            _engine.Step(dt, true, _palette);

            if (_engine.IsBurstActive)
            {
                _timer.Interval = 30;
                _idleTicks = 0;
                Invalidate();
            }
            else
            {
                _timer.Interval = 95;
                _idleTicks++;
                if ((_idleTicks % 2) == 0) Invalidate();
            }
        }

        private void UpdateTimerState()
        {
            if (_staticAudit || IsDisposed || DesignMode)
            {
                _timer.Stop();
                return;
            }
            bool isPet = (_displayMode == "pet_3a" || _displayMode == "pet_3b");
            if (Visible && IsHandleCreated && isPet)
            {
                _timer.Interval = _engine.IsBurstActive ? 30 : 95;
                if (!_timer.Enabled) _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateTimerState();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateTimerState();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (_displayMode == "pet_3a" || _displayMode == "pet_3b")
            {
                TriggerPlayfulBounce();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
            }
            base.Dispose(disposing);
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

            RectangleF cardRect = new RectangleF(0f, 0f, Math.Max(8f, Width - 1f), Math.Max(8f, Height - 1f));
            using (var path = UiDraw.CreateRoundedRect(cardRect, 10f * s))
            using (var bgBr = new SolidBrush(_palette.SurfaceAlt))
            using (var borderPen = new Pen(_palette.Hairline, 1f))
            {
                g.FillPath(bgBr, path);
                g.DrawPath(borderPen, path);
            }

            if (_displayMode == "pet_3a" || _displayMode == "pet_3b")
            {
                string skin = (_displayMode == "pet_3b") ? "3b" : "3a";
                _engine.Render(g, new RectangleF(2f * s, 2f * s, Math.Max(10f, Width - 4f * s), Math.Max(10f, Height - 4f * s)), skin, _themePreset, _syncSkinColor, _palette, true);
                return;
            }

            if (_displayMode == "tray")
            {
                if (Width < (int)Math.Round(56f * s))
                {
                    int inset = Math.Max(3, (int)Math.Round(4f * s));
                    UiDraw.PaintAppMark(g, new Rectangle(inset, inset, Math.Max(8, Width - inset * 2), Math.Max(8, Height - inset * 2)), _palette, Font);
                    return;
                }
                float barH = Math.Max(22f * s, Height * 0.25f);
                RectangleF bar = new RectangleF(8f * s, Height - barH - 8f * s, Math.Max(20f, Width - 16f * s), barH);
                using (var bp = UiDraw.CreateRoundedRect(bar, 6f * s))
                using (var bBr = new SolidBrush(_palette.Surface))
                using (var bPen = new Pen(_palette.Hairline, 1f))
                {
                    g.FillPath(bBr, bp);
                    g.DrawPath(bPen, bp);
                }
                float mk = barH * 0.68f;
                RectangleF mkRect = new RectangleF(bar.Right - mk - 6f * s, bar.Y + (bar.Height - mk) * 0.5f, mk, mk);
                UiDraw.PaintAppMark(g, Rectangle.Round(mkRect), _palette, Font);

                RectangleF pill = new RectangleF(14f * s, 14f * s, Math.Max(20f, Width - 28f * s), Math.Max(24f * s, Height * 0.34f));
                using (var pp = UiDraw.CreateRoundedRect(pill, 7f * s))
                using (var pBr = new SolidBrush(_palette.AccentSoft))
                using (var pPen = new Pen(_palette.Accent, 1f))
                {
                    g.FillPath(pBr, pp);
                    g.DrawPath(pPen, pp);
                }
                using (var fnt = new Font(Font.FontFamily, Math.Max(7.8f, Font.Size * 0.86f), FontStyle.Bold))
                {
                    TextRenderer.DrawText(g, "Ctrl+Alt+R", fnt, Rectangle.Round(pill), _palette.AccentInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
                return;
            }

            using (var offFnt = new Font(Font.FontFamily, Math.Max(8f, Font.Size * 0.9f), FontStyle.Regular))
            {
                TextRenderer.DrawText(g, "按需启动\r\n零后台常驻", offFnt, ClientRectangle, _palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    public sealed class ModernCompanionCard : Control, IThemeable
    {
        private ThemePalette _palette = ThemePalette.Light;
        private string _choiceKey = "tray";
        private string _themePreset = "warm_stone";
        private bool _syncSkinColor = true;
        private string _petCostume = "auto";
        private bool _petFestivalEggEnabled = true;
        private string _cardTitle = "";
        private string _subtitle = "";
        private string _cornerTag = "";
        private bool _selected = false;
        private bool _compactMode = false;
        private bool _hover = false;
        private bool _pressed = false;
        private bool _staticAudit = false;
        private int _lastContentBottom = 0;
        private int _bounceStep = 0;
        private System.Windows.Forms.Timer _bounceTimer;

        public string ChoiceKey { get { return _choiceKey; } set { _choiceKey = value ?? "tray"; Invalidate(); } }
        public string ThemePreset { get { return _themePreset; } set { _themePreset = InstalledState.SanitizeThemePreset(value); Invalidate(); } }
        public bool SyncSkinColor { get { return _syncSkinColor; } set { _syncSkinColor = value; Invalidate(); } }
        public string PetCostume { get { return _petCostume; } set { _petCostume = InstalledState.SanitizePetCostume(value); Invalidate(); } }
        public bool PetFestivalEggEnabled { get { return _petFestivalEggEnabled; } set { _petFestivalEggEnabled = value; Invalidate(); } }
        public string CardTitle { get { return _cardTitle; } set { _cardTitle = value ?? ""; AccessibleName = _cardTitle; Invalidate(); } }
        public string Subtitle { get { return _subtitle; } set { _subtitle = value ?? ""; Invalidate(); } }
        public string CornerTag { get { return _cornerTag; } set { _cornerTag = value ?? ""; Invalidate(); } }
        public bool Selected { get { return _selected; } set { _selected = value; Invalidate(); } }
        public bool CompactMode { get { return _compactMode; } set { _compactMode = value; Invalidate(); } }
        public int LastContentBottom { get { return _lastContentBottom; } }

        public ModernCompanionCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _bounceTimer = new System.Windows.Forms.Timer { Interval = 45 };
            _bounceTimer.Tick += OnBounceTick;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            Invalidate();
        }

        public void SetStaticForAudit()
        {
            _staticAudit = true;
            _bounceStep = 0;
            if (_bounceTimer != null) _bounceTimer.Stop();
            Invalidate();
        }

        public void TriggerBounce()
        {
            if (_staticAudit || IsDisposed || !Visible || !IsHandleCreated) return;
            if (_choiceKey != "pet_3a" && _choiceKey != "pet_3b") return;
            _bounceStep = 14;
            if (_bounceTimer != null && !_bounceTimer.Enabled) _bounceTimer.Start();
            Invalidate();
        }

        private void OnBounceTick(object sender, EventArgs e)
        {
            if (_staticAudit || IsDisposed || !Visible)
            {
                _bounceStep = 0;
                if (_bounceTimer != null) _bounceTimer.Stop();
                return;
            }
            _bounceStep--;
            if (_bounceStep <= 0)
            {
                _bounceStep = 0;
                if (_bounceTimer != null) _bounceTimer.Stop();
            }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _bounceTimer != null)
            {
                _bounceTimer.Stop();
                _bounceTimer.Dispose();
                _bounceTimer = null;
            }
            base.Dispose(disposing);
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

            Color bg = _selected ? _palette.AccentSoft : (_pressed ? _palette.PillTrack : (_hover ? _palette.SurfaceAlt : _palette.Surface));
            Color border = _selected ? _palette.Accent : (_hover ? _palette.Muted : _palette.Hairline);
            float bw = _selected ? 1.8f : 1f;
            float rad = 10f * scale;
            RectangleF cardRect = _selected
                ? new RectangleF(1f, 1f, Math.Max(4f, Width - 3f), Math.Max(4f, Height - 3f))
                : new RectangleF(0.5f, 0.5f, Math.Max(4f, Width - 2f), Math.Max(4f, Height - 2f));

            using (var path = UiDraw.CreateRoundedRect(cardRect, rad))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, bw))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            if (Focused && ShowFocusCues)
            {
                UiDraw.DrawSoftFocusRing(g, new RectangleF(2f, 2f, Math.Max(2f, Width - 5f), Math.Max(2f, Height - 5f)), Math.Max(2f, rad - 2f), _palette.Accent);
            }

            int pad = (int)Math.Round(7f * scale);
            int rightReserve = 0;
            if (!string.IsNullOrEmpty(_cornerTag))
            {
                using (var tagFnt = new Font(Font.FontFamily, Math.Max(6.9f, Font.Size * 0.74f), FontStyle.Regular))
                {
                    Size tSz = TextRenderer.MeasureText(g, _cornerTag, tagFnt, new Size(100, 30), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int bW = tSz.Width + (int)Math.Round(9f * scale);
                    int bH = (int)Math.Round(16f * scale);
                    int tagY = _compactMode ? (int)Math.Round(8f * scale) : pad;
                    Rectangle bRect = new Rectangle(Width - pad - bW, tagY, bW, bH);
                    using (var bp = UiDraw.CreateRoundedRect(bRect, 4f * scale))
                    using (var bBr = new SolidBrush(_palette.SurfaceAlt))
                    using (var bPen = new Pen(_palette.Hairline, 1f))
                    {
                        g.FillPath(bBr, bp);
                        g.DrawPath(bPen, bp);
                    }
                    TextRenderer.DrawText(g, _cornerTag, tagFnt, bRect, _palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    rightReserve = bW + (int)Math.Round(4f * scale);
                }
            }

            if (_compactMode)
            {
                int titleY = (int)Math.Round(7f * scale);
                int titleH = (int)Math.Round(20f * scale);
                using (var titleFont = new Font(Font.FontFamily, Math.Max(8.6f, Font.Size * 0.94f), FontStyle.Bold))
                {
                    int measuredW = TextRenderer.MeasureText(g, _cardTitle, titleFont, new Size(400, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                    bool fitsCentered = rightReserve == 0 || ((Width + measuredW) * 0.5f + 4f < Width - pad - rightReserve);
                    Rectangle titleRect = fitsCentered
                        ? new Rectangle(pad, titleY, Math.Max(20, Width - pad * 2), titleH)
                        : new Rectangle(pad, titleY, Math.Max(20, Width - pad * 2 - rightReserve), titleH);
                    TextFormatFlags alignFlag = fitsCentered ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
                    TextRenderer.DrawText(
                        g,
                        _cardTitle,
                        titleFont,
                        titleRect,
                        _selected ? _palette.AccentInk : _palette.Ink,
                        alignFlag | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                int subY = titleY + titleH + (int)Math.Round(2f * scale);
                int subH = Math.Max(14, Height - subY - (int)Math.Round(5f * scale));
                using (var subFont = new Font(Font.FontFamily, Math.Max(7.3f, Font.Size * 0.80f), FontStyle.Regular))
                {
                    int subMeasuredH = TextRenderer.MeasureText(g, _subtitle, subFont, new Size(Math.Max(20, Width - pad * 2), 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
                    Rectangle subRect = new Rectangle(pad, subY, Math.Max(20, Width - pad * 2), subH);
                    TextRenderer.DrawText(
                        g,
                        _subtitle,
                        subFont,
                        subRect,
                        _palette.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    _lastContentBottom = subY + (subH + subMeasuredH) / 2;
                }
                return;
            }

            float picSz = 50f * scale;
            float picX = (Width - picSz) * 0.5f;
            float picY = 10f * scale;

            if (_choiceKey == "pet_3a" || _choiceKey == "pet_3b")
            {
                string skin = (_choiceKey == "pet_3b") ? "3b" : "3a";
                Bitmap[] frames = PetSpriteBank.GetFrames(skin, _themePreset, _syncSkinColor);
                Bitmap bmp = null;
                if (_bounceStep > 0)
                {
                    bmp = (frames != null && frames.Length > 10) ? (frames[10] ?? frames[0]) : null;
                }
                else
                {
                    string costume = InstalledState.SanitizePetCostume(_petCostume);
                    int restIdx = 0;
                    if (costume == "redhood") restIdx = 12;
                    else if (costume == "wizard") restIdx = 13;
                    else if (costume == "detective") restIdx = 14;
                    else if (costume == "astronaut") restIdx = 15;

                    if (restIdx > 0)
                    {
                        bmp = (frames != null && frames.Length > restIdx) ? frames[restIdx] : null;
                    }
                    else if (_petFestivalEggEnabled)
                    {
                        int todayFest = PetFestivalCalendar.ResolveTodayFestival();
                        if (todayFest >= 0)
                        {
                            bmp = PetSpriteBank.GetFestivalFrame(skin, todayFest, _themePreset, _syncSkinColor);
                        }
                    }
                    if (bmp == null && frames != null && frames.Length > 0)
                    {
                        bmp = frames[0];
                    }
                }
                float hop = 0f;
                if (_bounceStep > 0)
                {
                    float p = 1f - (_bounceStep / 14f);
                    hop = (float)(Math.Sin(Math.PI * p) * 5.0 * scale);
                }
                if (bmp != null)
                {
                    InterpolationMode prevInterp = g.InterpolationMode;
                    PixelOffsetMode prevOffset = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(bmp, new RectangleF(picX, picY - hop, picSz, picSz));
                    g.InterpolationMode = prevInterp;
                    g.PixelOffsetMode = prevOffset;
                }
            }
            else if (_choiceKey == "tray")
            {
                using (var kFnt = new Font(Font.FontFamily, Math.Max(6.5f, Font.Size * 0.68f), FontStyle.Bold))
                {
                    Size kSz = TextRenderer.MeasureText(g, "Ctrl+Alt+R", kFnt, new Size(200, 30), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    float boxW = Math.Min(Width - pad * 2f, Math.Max(74f * scale, kSz.Width + 16f * scale));
                    float boxX = (Width - boxW) * 0.5f;
                    RectangleF iconBox = new RectangleF(boxX, picY + 2f * scale, boxW, picSz - 4f * scale);
                    using (var ibPath = UiDraw.CreateRoundedRect(iconBox, 9f * scale))
                    using (var ibBr = new SolidBrush(_palette.SurfaceAlt))
                    using (var ibPen = new Pen(_palette.Hairline, 1f))
                    {
                        g.FillPath(ibBr, ibPath);
                        g.DrawPath(ibPen, ibPath);
                    }
                    RectangleF keyPill = new RectangleF(iconBox.X + 4f * scale, iconBox.Y + 8f * scale, iconBox.Width - 8f * scale, 20f * scale);
                    using (var kp = UiDraw.CreateRoundedRect(keyPill, 5f * scale))
                    using (var kBr = new SolidBrush(_palette.AccentSoft))
                    using (var kPen = new Pen(_palette.Accent, 1f))
                    {
                        g.FillPath(kBr, kp);
                        g.DrawPath(kPen, kp);
                    }
                    TextRenderer.DrawText(g, "Ctrl+Alt+R", kFnt, Rectangle.Round(keyPill), _palette.AccentInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    RectangleF bar = new RectangleF(iconBox.X + 14f * scale, iconBox.Bottom - 10f * scale, iconBox.Width - 28f * scale, 4f * scale);
                    using (var bPath = UiDraw.CreateRoundedRect(bar, 2f * scale))
                    using (var bBr = new SolidBrush(_palette.Muted))
                    {
                        g.FillPath(bBr, bPath);
                    }
                }
            }
            else
            {
                RectangleF iconBox = new RectangleF(picX, picY + 2f * scale, picSz, picSz - 4f * scale);
                using (var ibPath = UiDraw.CreateRoundedRect(iconBox, 9f * scale))
                using (var ibBr = new SolidBrush(_palette.SurfaceAlt))
                using (var ibPen = new Pen(_palette.Hairline, 1f))
                {
                    g.FillPath(ibBr, ibPath);
                    g.DrawPath(ibPen, ibPath);
                }
                using (var offFnt = new Font(Font.FontFamily, Math.Max(7.8f, Font.Size * 0.84f), FontStyle.Regular))
                {
                    TextRenderer.DrawText(g, "零驻留", offFnt, Rectangle.Round(iconBox), _palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }

            int fullTitleY = (int)Math.Round(picY + picSz + 5f * scale);
            int fullTitleH = (int)Math.Round(20f * scale);
            using (var titleFont = new Font(Font.FontFamily, Math.Max(8.8f, Font.Size * 0.96f), FontStyle.Bold))
            {
                Rectangle tRect = new Rectangle(pad, fullTitleY, Math.Max(20, Width - pad * 2), fullTitleH);
                TextRenderer.DrawText(g, _cardTitle, titleFont, tRect, _selected ? _palette.AccentInk : _palette.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            int fullSubY = fullTitleY + fullTitleH + (int)Math.Round(2f * scale);
            int fullSubH = Math.Max(15, (int)Math.Round(17f * scale));
            using (var subFont = new Font(Font.FontFamily, Math.Max(7.5f, Font.Size * 0.82f), FontStyle.Regular))
            {
                int subMeasuredH = TextRenderer.MeasureText(g, _subtitle, subFont, new Size(Math.Max(20, Width - pad * 2), 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
                Rectangle sRect = new Rectangle(pad, fullSubY, Math.Max(20, Width - pad * 2), fullSubH);
                TextRenderer.DrawText(g, _subtitle, subFont, sRect, _palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                _lastContentBottom = fullSubY + subMeasuredH;
            }
        }
    }

    public static class NativeCompanionInterop
    {
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int WM_HOTKEY = 0x0312;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;
        public const uint VK_R = 0x52;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;

        private const byte ULW_ALPHA = 0x02;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd,
            IntPtr hdcDst,
            ref POINT pptDst,
            ref SIZE psize,
            IntPtr hdcSrc,
            ref POINT pptSrc,
            int crKey,
            ref BLENDFUNCTION pblend,
            uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        public static int GetInputStructSize()
        {
            return Marshal.SizeOf(typeof(INPUT));
        }

        public static void BringWindowToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                ShowWindow(hwnd, 9); // SW_RESTORE
                SetForegroundWindow(hwnd);
            }
            catch { }
        }

        public static bool IsKeyDown(int vKey)
        {
            return (GetAsyncKeyState(vKey) & 0x8000) != 0;
        }

        public static bool IsFullscreenAppActive()
        {
            try
            {
                int state;
                if (SHQueryUserNotificationState(out state) == 0)
                {
                    // 2 = QUNS_BUSY, 3 = QUNS_RUNNING_D3D_FULL_SCREEN, 4 = QUNS_PRESENTATION_MODE
                    return state == 2 || state == 3 || state == 4;
                }
            }
            catch { }
            return false;
        }

        public static void ApplyLayeredBitmap(IntPtr hwnd, Bitmap bmp, Point screenLocation, byte opacity)
        {
            if (hwnd == IntPtr.Zero || bmp == null) return;
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                SIZE size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                POINT topPos = new POINT { x = screenLocation.X, y = screenLocation.Y };
                POINT pointSource = new POINT { x = 0, y = 0 };
                BLENDFUNCTION blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = opacity,
                    AlphaFormat = AC_SRC_ALPHA
                };

                UpdateLayeredWindow(hwnd, screenDc, ref topPos, ref size, memDc, ref pointSource, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBitmap != IntPtr.Zero)
                {
                    if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                    DeleteObject(hBitmap);
                }
                DeleteDC(memDc);
            }
        }

        public static bool SendUnicodeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var list = new List<INPUT>(text.Length * 2);
            for (int i = 0; i < text.Length; i++)
            {
                ushort ch = text[i];
                var down = new INPUT { type = INPUT_KEYBOARD };
                down.u.ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE };
                list.Add(down);

                var up = new INPUT { type = INPUT_KEYBOARD };
                up.u.ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP };
                list.Add(up);
            }
            INPUT[] arr = list.ToArray();
            return SendInput((uint)arr.Length, arr, GetInputStructSize()) > 0;
        }

        public static bool SendCtrlShiftKey(ushort vkKey)
        {
            const ushort VK_LCONTROL = 0xA2;
            const ushort VK_LSHIFT = 0xA0;
            INPUT[] inputs = new INPUT[6];
            inputs[0] = new INPUT { type = INPUT_KEYBOARD };
            inputs[0].u.ki = new KEYBDINPUT { wVk = VK_LCONTROL, dwFlags = 0 };
            inputs[1] = new INPUT { type = INPUT_KEYBOARD };
            inputs[1].u.ki = new KEYBDINPUT { wVk = VK_LSHIFT, dwFlags = 0 };
            inputs[2] = new INPUT { type = INPUT_KEYBOARD };
            inputs[2].u.ki = new KEYBDINPUT { wVk = vkKey, dwFlags = 0 };

            inputs[3] = new INPUT { type = INPUT_KEYBOARD };
            inputs[3].u.ki = new KEYBDINPUT { wVk = vkKey, dwFlags = KEYEVENTF_KEYUP };
            inputs[4] = new INPUT { type = INPUT_KEYBOARD };
            inputs[4].u.ki = new KEYBDINPUT { wVk = VK_LSHIFT, dwFlags = KEYEVENTF_KEYUP };
            inputs[5] = new INPUT { type = INPUT_KEYBOARD };
            inputs[5].u.ki = new KEYBDINPUT { wVk = VK_LCONTROL, dwFlags = KEYEVENTF_KEYUP };

            return SendInput((uint)inputs.Length, inputs, GetInputStructSize()) == (uint)inputs.Length;
        }
    }
}
