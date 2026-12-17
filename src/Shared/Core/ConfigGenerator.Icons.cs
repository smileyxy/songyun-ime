// HiDPI tray status icon synthesis (bilingual and semantic-dot modes) written into UserData\icons.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace RimeWeaselSuite
{
    public static partial class ConfigGenerator
    {
        public static void EnsureAsciiTipIcons(string userDataDir, string themePreset, string asciiTipStyle)
        {
            if (string.IsNullOrWhiteSpace(userDataDir)) return;
            if (InstalledState.SanitizeAsciiTipStyle(asciiTipStyle) == "hidden") return;

            string preset = InstalledState.SanitizeThemePreset(themePreset);
            string iconsDir = Path.Combine(userDataDir, "icons");
            if (!Directory.Exists(iconsDir))
            {
                Directory.CreateDirectory(iconsDir);
            }
            string stampPath = Path.Combine(iconsDir, ".tip_stamp");
            string stampExpected = preset + "|v1";
            string[] tipFiles = new string[]
            {
                "tip_bilingual_cn.ico", "tip_bilingual_en.ico", "tip_dot_cn.ico", "tip_dot_en.ico"
            };
            try
            {
                if (File.Exists(stampPath) &&
                    string.Equals(File.ReadAllText(stampPath, Utf8NoBom).Trim(), stampExpected, StringComparison.Ordinal))
                {
                    bool allPresent = true;
                    for (int i = 0; i < tipFiles.Length; i++)
                    {
                        if (!File.Exists(Path.Combine(iconsDir, tipFiles[i])))
                        {
                            allPresent = false;
                            break;
                        }
                    }
                    if (allPresent) return;
                }
            }
            catch { }

            int[] sizes = new int[] { 24, 32, 48, 64 };
            SaveAsciiTipIcoFile(Path.Combine(iconsDir, "tip_bilingual_cn.ico"), sizes, themePreset, "bilingual", false);
            SaveAsciiTipIcoFile(Path.Combine(iconsDir, "tip_bilingual_en.ico"), sizes, themePreset, "bilingual", true);
            SaveAsciiTipIcoFile(Path.Combine(iconsDir, "tip_dot_cn.ico"), sizes, themePreset, "dot", false);
            SaveAsciiTipIcoFile(Path.Combine(iconsDir, "tip_dot_en.ico"), sizes, themePreset, "dot", true);
            try { File.WriteAllText(stampPath, stampExpected + "\n", Utf8NoBom); } catch { }
        }

        private static void SaveAsciiTipIcoFile(string outPath, int[] sizes, string themePreset, string tipStyle, bool isEnglish)
        {
            var bitmaps = new List<Bitmap>();
            try
            {
                for (int i = 0; i < sizes.Length; i++)
                {
                    bitmaps.Add(RenderAsciiTipBitmap(sizes[i], themePreset, tipStyle, isEnglish));
                }
                WriteMultiResPngIco(outPath, bitmaps.ToArray());
            }
            finally
            {
                for (int i = 0; i < bitmaps.Count; i++)
                {
                    if (bitmaps[i] != null) bitmaps[i].Dispose();
                }
            }
        }

        private static GraphicsPath CreateTipRoundedRectPath(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float maxR = Math.Min(rect.Width, rect.Height) / 2f;
            float r = Math.Max(0f, Math.Min(radius, maxR));
            if (r < 0.8f)
            {
                path.AddRectangle(rect);
                return path;
            }
            float d = r * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private static Bitmap RenderAsciiTipBitmap(int size, string themePreset, string tipStyle, bool isEnglish)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                float sz = size;
                float inset = Math.Max(0.8f, sz * 0.04f);
                RectangleF rect = new RectangleF(inset, inset, sz - inset * 2f - 0.5f, sz - inset * 2f - 0.5f);
                float rad = sz * 0.28f;

                string preset = (themePreset ?? "wechat").Trim().ToLowerInvariant();
                Color cnTop = Color.FromArgb(14, 207, 107);
                Color cnBot = Color.FromArgb(5, 166, 81);
                if (preset == "peach_blossom")
                {
                    cnTop = Color.FromArgb(255, 134, 118);
                    cnBot = Color.FromArgb(238, 96, 82);
                }
                else if (preset == "lilac_mist")
                {
                    cnTop = Color.FromArgb(151, 122, 250);
                    cnBot = Color.FromArgb(116, 84, 232);
                }
                else if (preset == "apple_sequoia" || preset == "apple_glass")
                {
                    cnTop = Color.FromArgb(10, 132, 255);
                    cnBot = Color.FromArgb(0, 102, 224);
                }
                else if (preset == "apple_graphite")
                {
                    cnTop = Color.FromArgb(68, 68, 74);
                    cnBot = Color.FromArgb(44, 44, 48);
                }
                else if (preset == "warm_stone")
                {
                    cnTop = Color.FromArgb(15, 122, 82);
                    cnBot = Color.FromArgb(10, 94, 62);
                }

                if (tipStyle == "dot")
                {
                    Color slateTop = Color.FromArgb(35, 45, 61);
                    Color slateBot = Color.FromArgb(22, 30, 42);
                    Color slateBorder = Color.FromArgb(62, 75, 95);
                    using (var path = CreateTipRoundedRectPath(rect, rad))
                    using (var br = new LinearGradientBrush(rect, slateTop, slateBot, LinearGradientMode.Vertical))
                    using (var pen = new Pen(slateBorder, Math.Max(1f, sz / 32f)))
                    {
                        g.FillPath(br, path);
                        g.DrawPath(pen, path);
                    }

                    string glyph = isEnglish ? "En" : "中";
                    string fontName = isEnglish ? "Segoe UI" : "Microsoft YaHei UI";
                    float fontPx = isEnglish ? sz * 0.37f : sz * 0.39f;
                    float dotD = sz * 0.19f;
                    float gap = isEnglish ? sz * 0.04f : sz * 0.055f;

                    using (var fnt = new Font(fontName, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat(StringFormat.GenericTypographic))
                    {
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        SizeF txtSz = g.MeasureString(glyph, fnt, new PointF(0f, 0f), sf);
                        float totalW = dotD + gap + txtSz.Width;
                        float startX = (sz - totalW) / 2f;
                        float dotY = (sz - dotD) / 2f;
                        Color dotColor = isEnglish ? Color.FromArgb(148, 163, 184) : Color.FromArgb(16, 185, 129);
                        using (var dBr = new SolidBrush(dotColor))
                        {
                            g.FillEllipse(dBr, startX, dotY, dotD, dotD);
                        }
                        float txtY = (sz - txtSz.Height) / 2f + (isEnglish ? 0f : -sz * 0.02f);
                        using (var tBr = new SolidBrush(Color.FromArgb(248, 250, 252)))
                        {
                            g.DrawString(glyph, fnt, tBr, startX + dotD + gap, txtY, sf);
                        }
                    }
                }
                else
                {
                    Color topCol = isEnglish ? Color.FromArgb(91, 102, 120) : cnTop;
                    Color botCol = isEnglish ? Color.FromArgb(63, 72, 87) : cnBot;
                    Color rimCol = Color.FromArgb(46, 255, 255, 255);
                    using (var path = CreateTipRoundedRectPath(rect, rad))
                    using (var br = new LinearGradientBrush(rect, topCol, botCol, LinearGradientMode.Vertical))
                    using (var pen = new Pen(rimCol, Math.Max(1f, sz / 32f)))
                    {
                        g.FillPath(br, path);
                        g.DrawPath(pen, path);
                    }

                    string glyph = isEnglish ? "En" : "中";
                    string fontName = isEnglish ? "Segoe UI" : "Microsoft YaHei UI";
                    float fontPx = isEnglish ? sz * 0.48f : sz * 0.52f;
                    RectangleF textRect = new RectangleF(0f, isEnglish ? 0f : -sz * 0.025f, sz, sz);
                    using (var fnt = new Font(fontName, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat(StringFormat.GenericTypographic))
                    using (var tBr = new SolidBrush(Color.White))
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        g.DrawString(glyph, fnt, tBr, textRect, sf);
                    }
                }
            }
            return bmp;
        }

        private static void WriteMultiResPngIco(string outPath, Bitmap[] bitmaps)
        {
            var pngBlobs = new List<byte[]>();
            for (int i = 0; i < bitmaps.Length; i++)
            {
                using (var ms = new MemoryStream())
                {
                    bitmaps[i].Save(ms, ImageFormat.Png);
                    pngBlobs.Add(ms.ToArray());
                }
            }

            using (var fs = new MemoryStream())
            using (var bw = new BinaryWriter(fs))
            {
                // ICONDIR header (6 bytes)
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)bitmaps.Length);

                int offset = 6 + 16 * bitmaps.Length;
                for (int i = 0; i < bitmaps.Length; i++)
                {
                    int w = bitmaps[i].Width;
                    int h = bitmaps[i].Height;
                    bw.Write((byte)(w >= 256 ? 0 : w));
                    bw.Write((byte)(h >= 256 ? 0 : h));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngBlobs[i].Length);
                    bw.Write((uint)offset);
                    offset += pngBlobs[i].Length;
                }
                for (int i = 0; i < pngBlobs.Count; i++)
                {
                    bw.Write(pngBlobs[i]);
                }
                bw.Flush();
                File.WriteAllBytes(outPath, fs.ToArray());
            }
        }
    }
}
