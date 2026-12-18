// Concurrent GitHub API version checker, download fallback with mirrors, and SHA256 digest verification.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    public class UpstreamSnapshot
    {
        public bool WeaselChecked { get; set; }
        public string WeaselVersion { get; set; }
        public string WeaselAssetName { get; set; }
        public string WeaselUrl { get; set; }
        public long WeaselSize { get; set; }
        public string WeaselSha256 { get; set; }

        public bool RimeIceChecked { get; set; }
        public string RimeIceSha { get; set; }
        public string RimeIceDate { get; set; }
        public string RimeIceUrl { get; set; }

        public bool GramChecked { get; set; }
        public string GramFileName { get; set; }
        public string GramUpdatedAt { get; set; }
        public string GramUrl { get; set; }
        public long GramSize { get; set; }
        public string GramSha256 { get; set; }
    }

    public class SuiteReleaseInfo
    {
        public bool Checked { get; set; }
        public bool NotPublishedYet { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseUrl { get; set; }
        public string ReleaseNotes { get; set; }
        public string PublishedAt { get; set; }
        public string OnlineSetupAssetName { get; set; }
        public string OnlineSetupUrl { get; set; }
        public long OnlineSetupSize { get; set; }
        public string OnlineSetupSha256 { get; set; }
        public string Sha256SumsUrl { get; set; }
        public string Error { get; set; }
    }

    public static class UpstreamClient
    {
        private static readonly string[] DefaultMirrorPrefixes = new string[]
        {
            "https://ghfast.top/",
            "https://gh-proxy.com/"
        };

        public static void EnsureTls()
        {
            try
            {
                // 12288 = Tls13 (0x3000)
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            ServicePointManager.DefaultConnectionLimit = 8;
        }

        public static string ApplyMirrorPrefix(string prefix, string url)
        {
            if (string.IsNullOrWhiteSpace(prefix)) return url;
            string p = prefix.Trim();
            if (!p.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !p.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                p = "https://" + p;
            }
            if (!p.EndsWith("/")) p += "/";
            return p + url;
        }

        public static List<string> BuildCandidateUrls(string url, string mirrorMode, string customMirrorPrefix)
        {
            var list = new List<string>();
            if (string.Equals(mirrorMode, "github", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(url);
                return list;
            }
            if (string.Equals(mirrorMode, "custom", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(customMirrorPrefix))
            {
                list.Add(ApplyMirrorPrefix(customMirrorPrefix, url));
                list.Add(url);
                return list;
            }
            list.Add(url);
            for (int i = 0; i < DefaultMirrorPrefixes.Length; i++)
            {
                list.Add(ApplyMirrorPrefix(DefaultMirrorPrefixes[i], url));
            }
            return list;
        }

        private static string HttpGetString(string url, int timeoutMs)
        {
            EnsureTls();
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.UserAgent = ProductIdentity.UserAgent;
            req.Accept = "application/vnd.github+json";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static Dictionary<string, object> HttpGetJsonObject(string apiUrl, string mirrorMode, string customMirrorPrefix, int timeoutMs)
        {
            var candidates = new List<string>();
            if (string.Equals(mirrorMode, "custom", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(customMirrorPrefix))
            {
                candidates.Add(ApplyMirrorPrefix(customMirrorPrefix, apiUrl));
                candidates.Add(apiUrl);
            }
            else
            {
                candidates.Add(apiUrl);
            }

            Exception lastEx = null;
            foreach (string u in candidates)
            {
                try
                {
                    string body = HttpGetString(u, timeoutMs);
                    if (string.IsNullOrWhiteSpace(body) || !body.TrimStart().StartsWith("{", StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("返回内容不是有效的 JSON 对象");
                    }
                    var parsed = JsonHelper.DeserializeObject(body);
                    if (parsed != null) return parsed;
                }
                catch (WebException wex)
                {
                    string msg = FormatHttpError(wex);
                    try { if (wex.Response != null) wex.Response.Close(); } catch { }
                    lastEx = new IOException(msg, wex);
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }
            if (lastEx != null) throw lastEx;
            throw new InvalidOperationException("无法获取上游 API 数据");
        }

        private static string FormatHttpError(Exception ex)
        {
            var wex = ex as WebException;
            if (wex != null && wex.Response != null)
            {
                var hresp = wex.Response as HttpWebResponse;
                if (hresp != null)
                {
                    if ((int)hresp.StatusCode == 403 || (int)hresp.StatusCode == 429)
                    {
                        return "GitHub API 访问受限或触发频率限制 (HTTP " + (int)hresp.StatusCode + ")";
                    }
                    return "HTTP " + (int)hresp.StatusCode + " " + hresp.StatusDescription;
                }
            }
            return ex.Message;
        }

        public static UpstreamSnapshot CheckLatest(string mirrorMode, string customMirrorPrefix, Action<string> log)
        {
            var snap = new UpstreamSnapshot();
            EnsureTls();

            if (log != null) log("正在并发查询小狼毫、雾凇拼音与万象语法模型最新版本...");

            bool wOk = false; string wVer = ""; string wAsset = ""; string wUrl = ""; long wSize = 0; string wSha = ""; string wErr = null;
            bool iOk = false; string iSha = ""; string iDate = ""; string iErr = null;
            bool gOk = false; string gName = ""; string gUpdated = ""; string gUrl = ""; long gSize = 0; string gSha = ""; string gErr = null;

            var tWeasel = new Thread(delegate()
            {
                try
                {
                    var obj = HttpGetJsonObject("https://api.github.com/repos/rime/weasel/releases/latest", mirrorMode, customMirrorPrefix, 10000);
                    string tag = GetStr(obj, "tag_name");
                    object[] assets = GetArr(obj, "assets");
                    if (assets != null)
                    {
                        foreach (object itemObj in assets)
                        {
                            var asset = itemObj as Dictionary<string, object>;
                            if (asset == null) continue;
                            string name = GetStr(asset, "name");
                            if (name.StartsWith("weasel-", StringComparison.OrdinalIgnoreCase) &&
                                name.EndsWith("-installer.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                wOk = true;
                                wVer = tag;
                                wAsset = name;
                                wUrl = GetStr(asset, "browser_download_url");
                                wSize = GetLong(asset, "size");
                                wSha = ParseSha256Digest(GetStr(asset, "digest"));
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    wErr = FormatHttpError(ex);
                }
            });

            var tIce = new Thread(delegate()
            {
                try
                {
                    var obj = HttpGetJsonObject("https://api.github.com/repos/iDvel/rime-ice/commits/main", mirrorMode, customMirrorPrefix, 10000);
                    string sha = GetStr(obj, "sha");
                    if (!string.IsNullOrEmpty(sha) && sha.Length > 10) sha = sha.Substring(0, 10);
                    string date = "";
                    var commit = GetDict(obj, "commit");
                    var committer = GetDict(commit, "committer");
                    if (committer != null) date = GetStr(committer, "date");
                    if (!string.IsNullOrEmpty(sha))
                    {
                        iOk = true;
                        iSha = sha;
                        iDate = date;
                    }
                }
                catch (Exception ex)
                {
                    iErr = FormatHttpError(ex);
                }
            });

            var tGram = new Thread(delegate()
            {
                try
                {
                    var obj = HttpGetJsonObject("https://api.github.com/repos/amzxyz/rime-wanxiang-data/releases/tags/LTS", mirrorMode, customMirrorPrefix, 10000);
                    object[] assets = GetArr(obj, "assets");
                    if (assets != null)
                    {
                        foreach (object itemObj in assets)
                        {
                            var asset = itemObj as Dictionary<string, object>;
                            if (asset == null) continue;
                            string name = GetStr(asset, "name");
                            if (string.Equals(name, "wanxiang-lts-zh-hans.gram", StringComparison.OrdinalIgnoreCase))
                            {
                                gOk = true;
                                gName = name;
                                gUpdated = GetStr(asset, "updated_at");
                                gUrl = GetStr(asset, "browser_download_url");
                                gSize = GetLong(asset, "size");
                                gSha = ParseSha256Digest(GetStr(asset, "digest"));
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    gErr = FormatHttpError(ex);
                }
            });

            tWeasel.IsBackground = true;
            tIce.IsBackground = true;
            tGram.IsBackground = true;
            tWeasel.Start();
            tIce.Start();
            tGram.Start();
            tWeasel.Join();
            tIce.Join();
            tGram.Join();

            if (wOk)
            {
                snap.WeaselChecked = true;
                snap.WeaselVersion = wVer;
                snap.WeaselAssetName = wAsset;
                snap.WeaselUrl = wUrl;
                snap.WeaselSize = wSize;
                snap.WeaselSha256 = wSha;
            }
            else if (wErr != null && log != null)
            {
                log("查询小狼毫版本失败: " + wErr);
            }

            if (iOk)
            {
                snap.RimeIceChecked = true;
                snap.RimeIceSha = iSha;
                snap.RimeIceDate = iDate;
                snap.RimeIceUrl = "https://github.com/iDvel/rime-ice/archive/refs/heads/main.zip";
            }
            else if (iErr != null && log != null)
            {
                log("查询雾凇拼音版本失败: " + iErr);
            }

            if (gOk)
            {
                snap.GramChecked = true;
                snap.GramFileName = gName;
                snap.GramUpdatedAt = gUpdated;
                snap.GramUrl = gUrl;
                snap.GramSize = gSize;
                snap.GramSha256 = gSha;
            }
            else if (gErr != null && log != null)
            {
                log("查询万象语法模型失败: " + gErr);
            }

            return snap;
        }

        public static SuiteReleaseInfo CheckSuiteLatest(string mirrorMode, string customMirrorPrefix, Action<string> log)
        {
            var info = new SuiteReleaseInfo { ReleaseUrl = ProductIdentity.ReleasesPageUrl };
            try
            {
                EnsureTls();
                var obj = HttpGetJsonObject(ProductIdentity.LatestReleaseApiUrl, mirrorMode, customMirrorPrefix, 8000);
                string tag = GetStr(obj, "tag_name");
                string htmlUrl = GetStr(obj, "html_url");
                if (!string.IsNullOrEmpty(tag))
                {
                    info.Checked = true;
                    info.LatestVersion = tag.TrimStart('v', 'V');
                    if (!string.IsNullOrEmpty(htmlUrl)) info.ReleaseUrl = htmlUrl;
                    info.ReleaseNotes = GetStr(obj, "body");
                    info.PublishedAt = GetStr(obj, "published_at");

                    object[] assets = GetArr(obj, "assets");
                    if (assets != null)
                    {
                        foreach (object itemObj in assets)
                        {
                            var asset = itemObj as Dictionary<string, object>;
                            if (asset == null) continue;
                            string name = GetStr(asset, "name");
                            if (string.IsNullOrEmpty(name)) continue;

                            if (name.StartsWith("SongYun-Setup-Online-", StringComparison.OrdinalIgnoreCase) &&
                                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                info.OnlineSetupAssetName = name;
                                info.OnlineSetupUrl = GetStr(asset, "browser_download_url");
                                info.OnlineSetupSize = GetLong(asset, "size");
                                info.OnlineSetupSha256 = ParseSha256Digest(GetStr(asset, "digest"));
                            }
                            else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                            {
                                info.Sha256SumsUrl = GetStr(asset, "browser_download_url");
                            }
                        }
                    }
                }
            }
            catch (IOException iex)
            {
                var wex = iex.InnerException as WebException;
                var hresp = wex != null ? wex.Response as HttpWebResponse : null;
                if (hresp != null && hresp.StatusCode == HttpStatusCode.NotFound)
                {
                    info.NotPublishedYet = true;
                }
                else
                {
                    info.Error = iex.Message;
                    if (log != null) log("检查套件新版提示: " + iex.Message);
                }
            }
            catch (Exception ex)
            {
                info.Error = ex.Message;
                if (log != null) log("检查套件新版提示: " + ex.Message);
            }
            return info;
        }

        public static bool CheckWeaselLatestVersionOnly(string mirrorMode, string customMirrorPrefix, out string latestVersion, Action<string> log)
        {
            latestVersion = "";
            try
            {
                EnsureTls();
                var obj = HttpGetJsonObject("https://api.github.com/repos/rime/weasel/releases/latest", mirrorMode, customMirrorPrefix, 8000);
                string tag = GetStr(obj, "tag_name");
                if (!string.IsNullOrEmpty(tag))
                {
                    latestVersion = tag.TrimStart('v', 'V');
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("静默查询小狼毫新版提示: " + FormatHttpError(ex));
            }
            return false;
        }

        public static string ParseSha256FromSumsText(string content, string assetName)
        {
            if (string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(assetName)) return "";
            string targetFile = assetName.Trim();
            string[] lines = content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = (lines[i] ?? "").Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;

                int ws = -1;
                for (int j = 0; j < line.Length; j++)
                {
                    if (char.IsWhiteSpace(line[j]))
                    {
                        ws = j;
                        break;
                    }
                }
                if (ws <= 0 || ws >= line.Length - 1) continue;

                string digest = ParseSha256Digest(line.Substring(0, ws));
                if (string.IsNullOrEmpty(digest)) continue;

                string fileCol = line.Substring(ws).Trim();
                if (fileCol.StartsWith("*", StringComparison.Ordinal))
                {
                    fileCol = fileCol.Substring(1).Trim();
                }
                fileCol = fileCol.Trim('"', '\'').Replace('\\', '/');
                int slash = fileCol.LastIndexOf('/');
                if (slash >= 0 && slash + 1 < fileCol.Length)
                {
                    fileCol = fileCol.Substring(slash + 1);
                }
                if (string.Equals(fileCol, targetFile, StringComparison.OrdinalIgnoreCase))
                {
                    return digest;
                }
            }
            return "";
        }

        private static string HttpGetTextBounded(string url, int timeoutMs, int maxBytes)
        {
            EnsureTls();
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.UserAgent = ProductIdentity.UserAgent;
            req.Accept = "text/plain, application/octet-stream, */*";

            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.StatusCode != HttpStatusCode.OK)
                {
                    throw new IOException("HTTP " + (int)resp.StatusCode + " " + resp.StatusDescription);
                }
                using (Stream stream = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    byte[] buf = new byte[4096];
                    int total = 0;
                    int n;
                    while ((n = stream.Read(buf, 0, Math.Min(buf.Length, maxBytes - total))) > 0)
                    {
                        ms.Write(buf, 0, n);
                        total += n;
                        if (total >= maxBytes) break;
                    }
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
        }

        public static string ResolveAssetSha256FromSums(
            string sha256SumsUrl,
            string assetName,
            string mirrorMode,
            string customMirrorPrefix,
            Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(sha256SumsUrl) || string.IsNullOrWhiteSpace(assetName)) return "";
            List<string> candidates = BuildCandidateUrls(sha256SumsUrl, mirrorMode, customMirrorPrefix);
            foreach (string u in candidates)
            {
                try
                {
                    string body = HttpGetTextBounded(u, 10000, 65536);
                    string hash = ParseSha256FromSumsText(body, assetName);
                    if (!string.IsNullOrEmpty(hash)) return hash;
                }
                catch (Exception ex)
                {
                    if (log != null) log("获取校验文件 SHA256SUMS.txt 通道失败 (" + FormatHttpError(ex) + ")...");
                }
            }
            return "";
        }

        public static string FormatReleaseNotesSummary(string markdownBody, int maxLines, int maxChars)
        {
            const string fallback = "本次更新包含功能优化与稳定性改进，完整发行说明可点击下方「查看发布页」查阅。";
            if (string.IsNullOrWhiteSpace(markdownBody)) return fallback;
            if (maxLines <= 0) maxLines = 14;
            if (maxChars <= 0) maxChars = 720;

            string normalized = markdownBody.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] rawLines = normalized.Split('\n');
            var kept = new List<string>();
            bool truncatedByLine = false;

            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = (rawLines[i] ?? "").Trim();
                if (string.IsNullOrEmpty(line))
                {
                    if (kept.Count > 0 && kept[kept.Count - 1].Length > 0)
                    {
                        kept.Add("");
                    }
                    continue;
                }

                bool isHeading = line.StartsWith("#", StringComparison.Ordinal);
                if (isHeading)
                {
                    string headingText = line.TrimStart('#').Trim();
                    if (headingText.IndexOf("下载", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        headingText.IndexOf("校验", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        headingText.IndexOf("SHA256", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        headingText.IndexOf("发行包", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        headingText.IndexOf("安装包说明", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        headingText.IndexOf("资产", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        break;
                    }
                    line = headingText;
                }

                if (Regex.IsMatch(line, @"^[-*_]{3,}$")) continue;
                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                {
                    line = "• " + line.Substring(2).Trim();
                }

                line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]+\)", "$1");
                line = line.Replace("**", "").Replace("`", "").Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (kept.Count >= maxLines)
                {
                    truncatedByLine = true;
                    break;
                }
                kept.Add(line);
            }

            while (kept.Count > 0 && string.IsNullOrEmpty(kept[kept.Count - 1]))
            {
                kept.RemoveAt(kept.Count - 1);
            }
            if (kept.Count == 0) return fallback;

            string text = string.Join("\r\n", kept.ToArray());
            if (text.Length > maxChars)
            {
                int cut = Math.Max(1, maxChars - 3);
                if (cut < text.Length && char.IsLowSurrogate(text[cut])) cut--;
                text = text.Substring(0, cut).TrimEnd() + "...";
            }
            else if (truncatedByLine && !text.EndsWith("...", StringComparison.Ordinal))
            {
                text += "\r\n...";
            }
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        public static string ParseSha256Digest(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(7).Trim();
            }
            if (s.Length != 64) return "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return "";
            }
            return s.ToLowerInvariant();
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        public static bool DownloadFileWithFallback(
            string rawUrl,
            string destPath,
            long expectedSize,
            string mirrorMode,
            string customMirrorPrefix,
            Action<long, long> progress,
            Action<string> log,
            Func<string, bool> validator)
        {
            return DownloadFileWithFallback(rawUrl, destPath, expectedSize, mirrorMode, customMirrorPrefix, progress, log, validator, null);
        }

        public static bool DownloadFileWithFallback(
            string rawUrl,
            string destPath,
            long expectedSize,
            string mirrorMode,
            string customMirrorPrefix,
            Action<long, long> progress,
            Action<string> log,
            Func<string, bool> validator,
            string expectedSha256)
        {
            EnsureTls();
            string cleanExpectedSha = ParseSha256Digest(expectedSha256);
            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            List<string> urls = BuildCandidateUrls(rawUrl, mirrorMode, customMirrorPrefix);
            string tmpPath = destPath + ".downloading";

            foreach (string candidate in urls)
            {
                try
                {
                    if (log != null) log("尝试下载: " + candidate);
                    if (File.Exists(tmpPath)) File.Delete(tmpPath);

                    var req = (HttpWebRequest)WebRequest.Create(candidate);
                    req.Method = "GET";
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = true;
                    req.AutomaticDecompression = DecompressionMethods.None;
                    req.UserAgent = ProductIdentity.UserAgent;

                    using (var resp = (HttpWebResponse)req.GetResponse())
                    {
                        if (resp.StatusCode != HttpStatusCode.OK)
                        {
                            if (log != null) log("HTTP 状态异常: " + resp.StatusCode);
                            continue;
                        }
                        long totalBytes = resp.ContentLength > 0 ? resp.ContentLength : expectedSize;
                        byte[] buf = new byte[256 * 1024];
                        long received = 0;

                        using (Stream net = resp.GetResponseStream())
                        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, buf.Length))
                        {
                            int n;
                            int lastReportTick = Environment.TickCount - 1000;
                            while ((n = net.Read(buf, 0, buf.Length)) > 0)
                            {
                                fs.Write(buf, 0, n);
                                received += n;
                                if (progress != null)
                                {
                                    int now = Environment.TickCount;
                                    if (unchecked(now - lastReportTick) >= 120)
                                    {
                                        lastReportTick = now;
                                        progress(received, totalBytes);
                                    }
                                }
                            }
                            if (progress != null && received > 0)
                            {
                                progress(received, totalBytes);
                            }
                        }

                        var fi = new FileInfo(tmpPath);
                        if (fi.Length <= 1024)
                        {
                            if (log != null) log("下载文件过小，已丢弃: " + fi.Length + " bytes");
                            try { File.Delete(tmpPath); } catch { }
                            continue;
                        }
                        if (expectedSize > 0 && fi.Length != expectedSize)
                        {
                            if (log != null) log(string.Format("文件体积校验失败 (期望 {0}, 实际 {1})", expectedSize, fi.Length));
                            try { File.Delete(tmpPath); } catch { }
                            continue;
                        }
                        if (validator != null && !validator(tmpPath))
                        {
                            if (log != null) log("下载文件格式校验未通过（可能遇到镜像错误页），尝试下一通道...");
                            try { File.Delete(tmpPath); } catch { }
                            continue;
                        }
                        if (!string.IsNullOrEmpty(cleanExpectedSha))
                        {
                            string actualSha = ComputeFileSha256Hex(tmpPath);
                            if (!string.Equals(actualSha, cleanExpectedSha, StringComparison.OrdinalIgnoreCase))
                            {
                                if (log != null) log(string.Format("SHA256 摘要校验失败 (期望 {0}, 实际 {1})，尝试下一通道...", cleanExpectedSha.Substring(0, 12), actualSha.Substring(0, 12)));
                                try { File.Delete(tmpPath); } catch { }
                                continue;
                            }
                            if (log != null) log("SHA256 完整性校验通过: " + actualSha.Substring(0, 16) + "...");
                        }

                        try
                        {
                            if (File.Exists(destPath)) File.Replace(tmpPath, destPath, null);
                            else File.Move(tmpPath, destPath);
                        }
                        catch (Exception)
                        {
                            File.Copy(tmpPath, destPath, true);
                            try { File.Delete(tmpPath); } catch { }
                        }
                        return true;
                    }
                }
                catch (WebException wex)
                {
                    if (log != null) log("下载通道失败 (" + FormatHttpError(wex) + ")，尝试下一通道...");
                    try { if (wex.Response != null) wex.Response.Close(); } catch { }
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }
                catch (Exception ex)
                {
                    if (log != null) log("下载通道失败 (" + FormatHttpError(ex) + ")，尝试下一通道...");
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }
            }
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            return false;
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return "";
            object val;
            if (dict.TryGetValue(key, out val) && val != null) return val.ToString();
            return "";
        }

        private static long GetLong(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return 0;
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                long r;
                if (long.TryParse(val.ToString(), out r)) return r;
            }
            return 0;
        }

        private static object[] GetArr(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (dict.TryGetValue(key, out val))
            {
                if (val is object[]) return (object[])val;
                var list = val as System.Collections.ArrayList;
                if (list != null) return list.ToArray();
            }
            return null;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (dict.TryGetValue(key, out val)) return val as Dictionary<string, object>;
            return null;
        }
    }
}
