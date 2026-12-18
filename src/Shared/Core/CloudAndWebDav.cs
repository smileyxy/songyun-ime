// Cloud drive auto-detection, WebDAV sync client, and DPAPI credential storage.
// Note: SecretStore.Entropy is frozen so existing state.json WebDAV passwords stay decryptable.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml;

namespace RimeWeaselSuite
{
    public static class CloudSyncDetector
    {
        public static List<CloudTarget> DetectCloudTargets()
        {
            var results = new List<CloudTarget>();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // 1. iCloud Drive (iOS Rime apps + generic RimeSync)
            string icloudRoot = FindFirstExistingDir(new string[]
            {
                Path.Combine(userProfile, "iCloudDrive"),
                Path.Combine(userProfile, "iCloud Drive"),
                @"D:\iCloudDrive",
                @"E:\iCloudDrive"
            });
            List<ICloudSyncOption> icloudOptions = new List<ICloudSyncOption>();
            string icloudSuggested = "";
            string icloudNote = "未检测到本地 iCloud Drive 目录（需安装微软商店 iCloud for Windows）";
            if (!string.IsNullOrEmpty(icloudRoot))
            {
                icloudOptions = ProbeICloudRimeOptions(icloudRoot);
                ICloudSyncOption firstExisting = null;
                for (int i = 0; i < icloudOptions.Count; i++)
                {
                    if (icloudOptions[i] != null && icloudOptions[i].Exists)
                    {
                        firstExisting = icloudOptions[i];
                        break;
                    }
                }
                icloudSuggested = (firstExisting != null) ? firstExisting.SyncDir : Path.Combine(icloudRoot, "RimeSync");
                icloudNote = (firstExisting != null)
                    ? ("已检测到 iCloud（默认：" + firstExisting.AppName + "）· 点左侧按钮可切换其他 iOS 输入法或目录")
                    : ("已检测到 iCloud Drive：" + icloudSuggested + "（点左侧按钮可自选子目录）");
            }
            results.Add(new CloudTarget
            {
                ProviderId = "icloud",
                DisplayName = "iCloud Drive（iOS Rime / 通用）",
                DetectedRoot = icloudRoot ?? "",
                SuggestedSyncDir = icloudSuggested,
                IsAvailable = !string.IsNullOrEmpty(icloudRoot),
                Note = icloudNote,
                SubOptions = icloudOptions
            });

            // 2. OneDrive
            string oneDriveRoot = FindFirstExistingDir(new string[]
            {
                Environment.GetEnvironmentVariable("OneDrive"),
                Environment.GetEnvironmentVariable("OneDriveConsumer"),
                Environment.GetEnvironmentVariable("OneDriveCommercial"),
                Path.Combine(userProfile, "OneDrive")
            });
            results.Add(new CloudTarget
            {
                ProviderId = "onedrive",
                DisplayName = "Microsoft OneDrive",
                DetectedRoot = oneDriveRoot ?? "",
                SuggestedSyncDir = string.IsNullOrEmpty(oneDriveRoot) ? "" : Path.Combine(oneDriveRoot, "RimeSync"),
                IsAvailable = !string.IsNullOrEmpty(oneDriveRoot),
                Note = string.IsNullOrEmpty(oneDriveRoot) ? "未检测到 OneDrive 本地同步目录" : "已检测到 OneDrive：" + Path.Combine(oneDriveRoot, "RimeSync")
            });

            // 3. Google Drive
            var gdriveCandidates = new List<string>
            {
                Path.Combine(userProfile, "Google Drive", "My Drive"),
                Path.Combine(userProfile, "Google Drive", "我的云端硬盘"),
                Path.Combine(userProfile, "Google Drive")
            };
            foreach (DriveInfo di in DriveInfo.GetDrives())
            {
                try
                {
                    if ((di.DriveType == DriveType.Fixed || di.DriveType == DriveType.Ram) && di.IsReady)
                    {
                        gdriveCandidates.Add(Path.Combine(di.RootDirectory.FullName, "My Drive"));
                        gdriveCandidates.Add(Path.Combine(di.RootDirectory.FullName, "我的云端硬盘"));
                    }
                }
                catch { }
            }
            string gdriveRoot = FindFirstExistingDir(gdriveCandidates.ToArray());
            results.Add(new CloudTarget
            {
                ProviderId = "gdrive",
                DisplayName = "Google 云端硬盘",
                DetectedRoot = gdriveRoot ?? "",
                SuggestedSyncDir = string.IsNullOrEmpty(gdriveRoot) ? "" : Path.Combine(gdriveRoot, "RimeSync"),
                IsAvailable = !string.IsNullOrEmpty(gdriveRoot),
                Note = string.IsNullOrEmpty(gdriveRoot) ? "未检测到 Google 云端硬盘桌面客户端目录" : "已检测到 Google 云端硬盘：" + Path.Combine(gdriveRoot, "RimeSync")
            });

            // 4. 阿里云盘同步盘
            var aliCandidates = new List<string>
            {
                Path.Combine(userProfile, "阿里云盘"),
                Path.Combine(userProfile, "AliyunDrive"),
                @"D:\阿里云盘",
                @"E:\阿里云盘",
                @"D:\AliyunDrive"
            };
            string aliRoot = FindFirstExistingDir(aliCandidates.ToArray());
            results.Add(new CloudTarget
            {
                ProviderId = "aliyundrive",
                DisplayName = "阿里云盘（同步盘）",
                DetectedRoot = aliRoot ?? "",
                SuggestedSyncDir = string.IsNullOrEmpty(aliRoot) ? "" : Path.Combine(aliRoot, "RimeSync"),
                IsAvailable = !string.IsNullOrEmpty(aliRoot),
                Note = string.IsNullOrEmpty(aliRoot) ? "未在默认位置检测到阿里云盘，请用「浏览目录」选择同步盘文件夹" : "已检测到阿里云盘：" + Path.Combine(aliRoot, "RimeSync")
            });

            return results;
        }

        private static string ResolveAppSyncSubDir(string appDir, bool checkRimeSync)
        {
            if (checkRimeSync)
            {
                string rimeSync = Path.Combine(appDir, "RIME", "sync");
                if (Directory.Exists(rimeSync)) return rimeSync;
            }
            string subSync = Path.Combine(appDir, "sync");
            if (Directory.Exists(subSync)) return subSync;
            return appDir;
        }

        public static List<ICloudSyncOption> ProbeICloudRimeOptions(string icloudRoot)
        {
            var options = new List<ICloudSyncOption>();
            if (string.IsNullOrWhiteSpace(icloudRoot) || !Directory.Exists(icloudRoot)) return options;
            try
            {
                string[] dirs = Directory.GetDirectories(icloudRoot);
                ICloudSyncOption zihaoOpt = null;
                ICloudSyncOption hamsterOpt = null;
                ICloudSyncOption hamster3Opt = null;
                ICloudSyncOption irimeOpt = null;
                ICloudSyncOption genericOpt = null;

                foreach (string d in dirs)
                {
                    string name = Path.GetFileName(d) ?? "";
                    bool isZihao =
                        name.IndexOf("hareime", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("紫毫", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(name, "Hare", StringComparison.OrdinalIgnoreCase);
                    if (isZihao)
                    {
                        if (zihaoOpt == null)
                        {
                            zihaoOpt = new ICloudSyncOption
                            {
                                AppId = "zihao",
                                AppName = "紫毫输入法 (Hare)",
                                SyncDir = ResolveAppSyncSubDir(d, false),
                                Exists = true
                            };
                        }
                        continue;
                    }

                    bool isHamster3 =
                        name.IndexOf("hamster3", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("元书", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isHamster3)
                    {
                        if (hamster3Opt == null)
                        {
                            hamster3Opt = new ICloudSyncOption
                            {
                                AppId = "hamster3",
                                AppName = "元书输入法 (Hamster3)",
                                SyncDir = ResolveAppSyncSubDir(d, true),
                                Exists = true
                            };
                        }
                        continue;
                    }

                    bool isHamster =
                        name.IndexOf("hamster", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(name, "仓输入法", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "仓", StringComparison.OrdinalIgnoreCase);
                    if (isHamster)
                    {
                        if (hamsterOpt == null)
                        {
                            hamsterOpt = new ICloudSyncOption
                            {
                                AppId = "hamster",
                                AppName = "仓输入法 (Hamster)",
                                SyncDir = ResolveAppSyncSubDir(d, true),
                                Exists = true
                            };
                        }
                        continue;
                    }

                    bool isIrime = name.IndexOf("irime", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isIrime)
                    {
                        if (irimeOpt == null)
                        {
                            irimeOpt = new ICloudSyncOption
                            {
                                AppId = "irime",
                                AppName = "iRime 输入法",
                                SyncDir = ResolveAppSyncSubDir(d, false),
                                Exists = true
                            };
                        }
                        continue;
                    }

                    bool isGeneric =
                        string.Equals(name, "RimeSync", StringComparison.OrdinalIgnoreCase) ||
                        name.IndexOf("RimeSync", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isGeneric && genericOpt == null)
                    {
                        genericOpt = new ICloudSyncOption
                        {
                            AppId = "generic",
                            AppName = "通用 iCloud 目录 (RimeSync)",
                            SyncDir = ResolveAppSyncSubDir(d, false),
                            Exists = true
                        };
                    }
                }

                if (zihaoOpt != null) options.Add(zihaoOpt);
                if (hamsterOpt != null) options.Add(hamsterOpt);
                if (hamster3Opt != null) options.Add(hamster3Opt);
                if (irimeOpt != null) options.Add(irimeOpt);
                if (genericOpt != null)
                {
                    options.Add(genericOpt);
                }
                else
                {
                    options.Add(new ICloudSyncOption
                    {
                        AppId = "generic",
                        AppName = "通用 iCloud 目录 (RimeSync)",
                        SyncDir = Path.Combine(icloudRoot, "RimeSync"),
                        Exists = false
                    });
                }
            }
            catch { }
            return options;
        }

        public static string ProbeDefaultICloudSyncDir(string icloudRoot)
        {
            List<ICloudSyncOption> opts = ProbeICloudRimeOptions(icloudRoot);
            for (int i = 0; i < opts.Count; i++)
            {
                if (opts[i] != null && opts[i].Exists && !string.IsNullOrWhiteSpace(opts[i].SyncDir))
                {
                    return opts[i].SyncDir;
                }
            }
            return null;
        }

        public static string ProbeZihaoSyncDir(string icloudRoot)
        {
            return ProbeDefaultICloudSyncDir(icloudRoot);
        }

        private static string FindFirstExistingDir(string[] candidates)
        {
            if (candidates == null) return null;
            foreach (string c in candidates)
            {
                if (!string.IsNullOrWhiteSpace(c) && Directory.Exists(c))
                {
                    return c.TrimEnd('\\');
                }
            }
            return null;
        }

        public static void PinCloudFolderLocally(string syncDir, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(syncDir)) return;
            try
            {
                if (!Directory.Exists(syncDir)) Directory.CreateDirectory(syncDir);
                int c1 = SystemIntegration.RunCommandHidden("attrib.exe", "+P -U \"" + syncDir + "\"", 8000, Path.GetTempPath());
                int c2 = 0;
                if (Directory.GetFileSystemEntries(syncDir).Length > 0)
                {
                    c2 = SystemIntegration.RunCommandHidden("attrib.exe", "+P -U \"" + Path.Combine(syncDir, "*.*") + "\" /S /D", 20000, Path.GetTempPath());
                }
                if (log != null)
                {
                    if (c1 == 0 && c2 == 0)
                    {
                        log("已对云同步目录应用本地常驻固定属性 (+P -U)。");
                    }
                    else
                    {
                        log("当前同步目录非按需云盘占位符卷（跳过 +P -U 属性，不影响同步）。");
                    }
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("设置云盘固定属性时跳过: " + ex.Message);
            }
        }

        public static string BuildFolderSyncSummary(string syncDir, string installationId)
        {
            if (string.IsNullOrWhiteSpace(syncDir) || !Directory.Exists(syncDir))
            {
                return "本地云盘目录同步完成";
            }

            string safeId = (installationId ?? "").Trim();
            int exportedFiles = 0;
            int peerDevices = 0;

            try
            {
                if (!string.IsNullOrEmpty(safeId))
                {
                    string localSub = Path.Combine(syncDir, safeId);
                    if (Directory.Exists(localSub))
                    {
                        string[] files = Directory.GetFiles(localSub);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fn = Path.GetFileName(files[i]);
                            if (string.Equals(fn, ".DS_Store", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(fn, "Thumbs.db", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(fn, "desktop.ini", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                            exportedFiles++;
                        }
                    }
                }
            }
            catch { }

            try
            {
                string[] subDirs = Directory.GetDirectories(syncDir);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string dirName = Path.GetFileName(subDirs[i].TrimEnd('\\', '/'));
                    if (string.IsNullOrEmpty(dirName) || dirName.StartsWith(".", StringComparison.Ordinal)) continue;
                    if (!string.IsNullOrEmpty(safeId) && string.Equals(dirName, safeId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    try
                    {
                        string[] peerDbs = Directory.GetFiles(subDirs[i], "*.userdb.txt");
                        if (peerDbs != null && peerDbs.Length > 0)
                        {
                            peerDevices++;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            if (exportedFiles > 0 && peerDevices > 0)
            {
                return string.Format("导出 {0} 个文件，合并 {1} 台他端设备", exportedFiles, peerDevices);
            }
            if (exportedFiles > 0)
            {
                return string.Format("导出 {0} 个文件，暂未发现他端设备", exportedFiles);
            }
            if (peerDevices > 0)
            {
                return string.Format("合并 {0} 台他端设备", peerDevices);
            }
            return "本地云盘目录同步完成";
        }
    }

    public static class SecretStore
    {
        // Frozen for backward-compatible DPAPI decryption of existing state.json credentials.
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RimeWeaselOneClickSuite-WebDAV-v1");

        public static string ProtectString(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] data = Encoding.UTF8.GetBytes(plain);
            byte[] protectedBytes = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }

        public static string UnprotectString(string encryptedBase64, out bool ok)
        {
            if (string.IsNullOrWhiteSpace(encryptedBase64))
            {
                ok = true;
                return "";
            }
            try
            {
                byte[] protectedBytes = Convert.FromBase64String(encryptedBase64.Trim());
                byte[] data = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                ok = true;
                return Encoding.UTF8.GetString(data);
            }
            catch
            {
                ok = false;
                return "";
            }
        }
    }

    public static class WebDavSyncClient
    {
        private const string CacheFileName = ".webdav-cache.json";
        private const long MaxDownloadBytes = 64L * 1024 * 1024;
        private const long MaxUploadBytes = 32L * 1024 * 1024;

        private static readonly byte[] PropFindBody = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<d:propfind xmlns:d=\"DAV:\"><d:prop>" +
            "<d:resourcetype/><d:getcontentlength/><d:getetag/><d:getlastmodified/>" +
            "</d:prop></d:propfind>");

        public sealed class WebDavEntry
        {
            public string HrefPath { get; set; }
            public string Name { get; set; }
            public bool IsCollection { get; set; }
            public long ContentLength { get; set; }
            public string ETag { get; set; }
            public string LastModified { get; set; }
        }

        private sealed class WebDavResponse
        {
            public int StatusCode;
            public byte[] Body;
            public WebHeaderCollection Headers;
        }

        public static string GetLocalStagingDir(string managerDir)
        {
            if (string.IsNullOrWhiteSpace(managerDir)) return "";
            return Path.Combine(managerDir, "WebDavSync");
        }

        public static bool NormalizeRemoteDir(string remoteDir, out string normalized, out string error)
        {
            normalized = "";
            error = "";
            string raw = (remoteDir ?? "").Trim().Replace('\\', '/');
            raw = raw.Trim('/');
            if (string.IsNullOrEmpty(raw))
            {
                return true;
            }

            string[] rawParts = raw.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var cleanParts = new List<string>();
            foreach (string part in rawParts)
            {
                string seg = part.Trim();
                if (string.IsNullOrEmpty(seg)) continue;
                if (seg == "." || seg == ".." || seg.IndexOf("..", StringComparison.Ordinal) >= 0)
                {
                    error = "远端目录不能包含 \".\" 或 \"..\" 路径段。";
                    return false;
                }
                for (int i = 0; i < seg.Length; i++)
                {
                    char ch = seg[i];
                    if (ch < 0x20 || ch == '<' || ch == '>' || ch == ':' || ch == '"' || ch == '|' || ch == '?' || ch == '*')
                    {
                        error = "远端目录包含非法字符（如 < > : \" | ? * 或控制字符）。";
                        return false;
                    }
                }
                cleanParts.Add(seg);
            }

            normalized = string.Join("/", cleanParts.ToArray());
            return true;
        }

        public static bool BuildEffectiveRootUri(
            string serverUrl,
            string remoteDir,
            out Uri baseUri,
            out Uri effectiveRootUri,
            out string error)
        {
            baseUri = null;
            effectiveRootUri = null;
            error = "";

            string url = (serverUrl ?? "").Trim();
            if (string.IsNullOrEmpty(url))
            {
                error = "请填写 WebDAV 服务器地址。";
                return false;
            }

            Uri rawUri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out rawUri) ||
                (!rawUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
                 !rawUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) ||
                string.IsNullOrWhiteSpace(rawUri.Host))
            {
                error = "WebDAV 服务器地址无效，请使用以 http:// 或 https:// 开头的完整地址。";
                return false;
            }

            string normDir, dirErr;
            if (!NormalizeRemoteDir(remoteDir, out normDir, out dirErr))
            {
                error = dirErr;
                return false;
            }

            var ub = new UriBuilder(rawUri);
            ub.Query = "";
            ub.Fragment = "";
            string basePath = string.IsNullOrEmpty(ub.Path) ? "/" : ub.Path;
            if (!basePath.EndsWith("/", StringComparison.Ordinal)) basePath += "/";
            ub.Path = basePath;
            baseUri = ub.Uri;

            if (string.IsNullOrEmpty(normDir))
            {
                effectiveRootUri = baseUri;
                return true;
            }

            string[] segs = normDir.Split('/');
            var escaped = new string[segs.Length];
            for (int i = 0; i < segs.Length; i++)
            {
                escaped[i] = Uri.EscapeDataString(segs[i]);
            }
            string fullUriStr = baseUri.AbsoluteUri;
            if (!fullUriStr.EndsWith("/", StringComparison.Ordinal)) fullUriStr += "/";
            fullUriStr += string.Join("/", escaped) + "/";
            effectiveRootUri = new Uri(fullUriStr, UriKind.Absolute);
            return true;
        }

        private static Uri CombineChildUri(Uri parentCollectionUri, string segment, bool asCollection)
        {
            string baseStr = parentCollectionUri.AbsoluteUri;
            if (!baseStr.EndsWith("/", StringComparison.Ordinal)) baseStr += "/";
            string full = baseStr + Uri.EscapeDataString(segment) + (asCollection ? "/" : "");
            return new Uri(full, UriKind.Absolute);
        }

        private static bool TryGetParentCollectionUri(Uri collectionUri, out Uri parentUri)
        {
            parentUri = null;
            string abs = collectionUri.AbsoluteUri.TrimEnd('/');
            int slash = abs.LastIndexOf('/');
            int schemeEnd = abs.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0) return false;
            int hostSlash = abs.IndexOf('/', schemeEnd + 3);
            if (hostSlash < 0 || slash < hostSlash) return false;
            string parentStr = abs.Substring(0, slash + 1);
            return Uri.TryCreate(parentStr, UriKind.Absolute, out parentUri);
        }

        private static string NormalizeEscapedOrRawPath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath)) return "/";
            string s = rawPath.Trim();
            int q = s.IndexOf('?');
            if (q >= 0) s = s.Substring(0, q);
            int f = s.IndexOf('#');
            if (f >= 0) s = s.Substring(0, f);

            Uri parsed;
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(s, UriKind.Absolute, out parsed))
                {
                    s = parsed.AbsolutePath;
                }
            }
            try
            {
                s = Uri.UnescapeDataString(s);
            }
            catch { }
            s = s.Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrEmpty(s)) s = "/";
            return s;
        }

        private static WebDavResponse SendRequest(
            Uri uri,
            string method,
            string username,
            string password,
            bool allowInsecureCert,
            string depthHeader,
            byte[] body,
            string contentType,
            int timeoutMs)
        {
            UpstreamClient.EnsureTls();

            Uri currentUri = uri;
            bool allowAuth = !string.IsNullOrEmpty(username) || !string.IsNullOrEmpty(password);
            bool useDigestFallback = false;

            for (int hop = 0; hop <= 3; hop++)
            {
                var req = (HttpWebRequest)WebRequest.Create(currentUri);
                req.Method = method;
                req.AllowAutoRedirect = false;
                req.KeepAlive = false;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.UserAgent = "RimeWeaselSuite-WebDAV/1.0";

                if (allowInsecureCert && currentUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                {
                    req.ServerCertificateValidationCallback = delegate { return true; };
                }

                if (!string.IsNullOrEmpty(depthHeader))
                {
                    req.Headers["Depth"] = depthHeader;
                }

                if (allowAuth)
                {
                    if (useDigestFallback)
                    {
                        var cache = new CredentialCache();
                        cache.Add(currentUri, "Digest", new NetworkCredential(username ?? "", password ?? ""));
                        req.Credentials = cache;
                        req.PreAuthenticate = false;
                    }
                    else
                    {
                        string token = Convert.ToBase64String(Encoding.UTF8.GetBytes((username ?? "") + ":" + (password ?? "")));
                        req.Headers["Authorization"] = "Basic " + token;
                    }
                }

                if (body != null)
                {
                    req.ContentLength = body.Length;
                    if (!string.IsNullOrEmpty(contentType)) req.ContentType = contentType;
                    using (Stream reqStream = req.GetRequestStream())
                    {
                        if (body.Length > 0) reqStream.Write(body, 0, body.Length);
                    }
                }
                else if (string.Equals(method, "MKCOL", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(method, "PUT", StringComparison.OrdinalIgnoreCase))
                {
                    req.ContentLength = 0;
                }

                WebDavResponse res = null;
                try
                {
                    using (var httpResp = (HttpWebResponse)req.GetResponse())
                    {
                        res = ReadHttpWebResponse(httpResp);
                    }
                }
                catch (WebException wex)
                {
                    var httpErr = wex.Response as HttpWebResponse;
                    if (httpErr != null)
                    {
                        using (httpErr)
                        {
                            res = ReadHttpWebResponse(httpErr);
                        }
                    }
                    else
                    {
                        string errDetail = wex.Message;
                        if (!allowInsecureCert &&
                            (wex.Status == WebExceptionStatus.TrustFailure ||
                             (errDetail != null && (errDetail.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                   errDetail.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                   errDetail.IndexOf("信任", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                   errDetail.IndexOf("证书", StringComparison.OrdinalIgnoreCase) >= 0))))
                        {
                            throw new IOException("TLS/SSL 证书验证失败（若是局域网 NAS 自签名证书，可勾选「允许自签名 HTTPS 证书」后再试）：" + errDetail, wex);
                        }
                        throw new IOException("WebDAV 网络请求失败 (" + wex.Status + ")：" + errDetail, wex);
                    }
                }

                if (res.StatusCode == 401 && allowAuth && !useDigestFallback && res.Headers != null)
                {
                    string wwwAuth = res.Headers["WWW-Authenticate"] ?? "";
                    if (wwwAuth.IndexOf("Digest", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        useDigestFallback = true;
                        continue;
                    }
                }

                if ((res.StatusCode == 301 || res.StatusCode == 302 || res.StatusCode == 307 || res.StatusCode == 308) &&
                    hop < 3 && res.Headers != null)
                {
                    string loc = res.Headers["Location"];
                    if (!string.IsNullOrWhiteSpace(loc))
                    {
                        Uri nextUri;
                        if (Uri.TryCreate(currentUri, loc.Trim(), out nextUri) &&
                            (nextUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                             nextUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
                        {
                            if (currentUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                                nextUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
                            {
                                throw new IOException("出于凭据安全考虑，WebDAV 不允许从 HTTPS 重定向降级为 HTTP (" + nextUri.Host + ")。");
                            }
                            bool sameAuthority = nextUri.Host.Equals(currentUri.Host, StringComparison.OrdinalIgnoreCase) &&
                                                 nextUri.Port == currentUri.Port;
                            if (!sameAuthority) allowAuth = false;
                            currentUri = nextUri;
                            continue;
                        }
                    }
                }

                return res;
            }

            throw new IOException("WebDAV 重定向次数过多，请检查服务器地址是否包含完整目录前缀。");
        }

        private static WebDavResponse ReadHttpWebResponse(HttpWebResponse resp)
        {
            var r = new WebDavResponse();
            r.StatusCode = (int)resp.StatusCode;
            r.Headers = resp.Headers;
            using (Stream s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                if (s != null)
                {
                    byte[] buf = new byte[16384];
                    int n;
                    long total = 0;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > MaxDownloadBytes)
                        {
                            throw new IOException("WebDAV 响应体积超过 64 MB 上限，已中止读取。");
                        }
                        ms.Write(buf, 0, n);
                    }
                }
                r.Body = ms.ToArray();
            }
            return r;
        }

        private static List<WebDavEntry> ParseMultiStatus(byte[] xmlBytes, Uri requestUri)
        {
            var entries = new List<WebDavEntry>();
            if (xmlBytes == null || xmlBytes.Length == 0) return entries;

            var doc = new XmlDocument();
            doc.XmlResolver = null;
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using (var ms = new MemoryStream(xmlBytes))
            using (var xr = XmlReader.Create(ms, settings))
            {
                doc.Load(xr);
            }

            string reqPathNorm = NormalizeEscapedOrRawPath(requestUri.AbsolutePath);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            XmlNodeList allNodes = doc.GetElementsByTagName("*");
            foreach (XmlNode node in allNodes)
            {
                if (!string.Equals(node.LocalName, "response", StringComparison.OrdinalIgnoreCase))
                    continue;

                string hrefRaw = "";
                XmlNode okPropNode = null;
                XmlNode fallbackPropNode = null;

                foreach (XmlNode child in node.ChildNodes)
                {
                    if (child.NodeType != XmlNodeType.Element) continue;
                    if (string.Equals(child.LocalName, "href", StringComparison.OrdinalIgnoreCase))
                    {
                        hrefRaw = (child.InnerText ?? "").Trim();
                    }
                    else if (string.Equals(child.LocalName, "propstat", StringComparison.OrdinalIgnoreCase))
                    {
                        XmlNode propChild = null;
                        string statusText = "";
                        foreach (XmlNode psChild in child.ChildNodes)
                        {
                            if (psChild.NodeType != XmlNodeType.Element) continue;
                            if (string.Equals(psChild.LocalName, "prop", StringComparison.OrdinalIgnoreCase))
                            {
                                propChild = psChild;
                            }
                            else if (string.Equals(psChild.LocalName, "status", StringComparison.OrdinalIgnoreCase))
                            {
                                statusText = (psChild.InnerText ?? "").Trim();
                            }
                        }
                        if (propChild != null)
                        {
                            if (statusText.IndexOf(" 200 ", StringComparison.Ordinal) >= 0 || statusText.EndsWith(" 200", StringComparison.Ordinal))
                            {
                                okPropNode = propChild;
                                break;
                            }
                            if (string.IsNullOrEmpty(statusText) && fallbackPropNode == null)
                            {
                                fallbackPropNode = propChild;
                            }
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(hrefRaw)) continue;
                string entryPathNorm = NormalizeEscapedOrRawPath(hrefRaw);
                if (string.Equals(entryPathNorm, reqPathNorm, StringComparison.OrdinalIgnoreCase))
                    continue;

                int lastSlash = entryPathNorm.LastIndexOf('/');
                string segName = lastSlash >= 0 ? entryPathNorm.Substring(lastSlash + 1) : entryPathNorm;
                if (string.IsNullOrWhiteSpace(segName) || segName == "." || segName == "..")
                    continue;

                if (!seen.Add(entryPathNorm)) continue;

                XmlNode prop = okPropNode ?? fallbackPropNode;
                bool isCol = hrefRaw.TrimEnd().EndsWith("/", StringComparison.Ordinal);
                long contentLen = -1;
                string etag = "";
                string lastMod = "";

                if (prop != null)
                {
                    foreach (XmlNode p in prop.ChildNodes)
                    {
                        if (p.NodeType != XmlNodeType.Element) continue;
                        if (string.Equals(p.LocalName, "resourcetype", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (XmlNode rt in p.ChildNodes)
                            {
                                if (rt.NodeType == XmlNodeType.Element &&
                                    string.Equals(rt.LocalName, "collection", StringComparison.OrdinalIgnoreCase))
                                {
                                    isCol = true;
                                    break;
                                }
                            }
                        }
                        else if (string.Equals(p.LocalName, "getcontentlength", StringComparison.OrdinalIgnoreCase))
                        {
                            long parsedLen;
                            if (long.TryParse((p.InnerText ?? "").Trim(), out parsedLen)) contentLen = parsedLen;
                        }
                        else if (string.Equals(p.LocalName, "getetag", StringComparison.OrdinalIgnoreCase))
                        {
                            etag = (p.InnerText ?? "").Trim();
                        }
                        else if (string.Equals(p.LocalName, "getlastmodified", StringComparison.OrdinalIgnoreCase))
                        {
                            lastMod = (p.InnerText ?? "").Trim();
                        }
                    }
                }

                entries.Add(new WebDavEntry
                {
                    HrefPath = entryPathNorm,
                    Name = segName,
                    IsCollection = isCol,
                    ContentLength = contentLen,
                    ETag = etag,
                    LastModified = lastMod
                });
            }

            return entries;
        }

        private static string FormatHttpStatusHint(int statusCode, string context)
        {
            if (statusCode == 401)
                return context + "失败 (HTTP 401 未授权)：请检查用户名与密码（坚果云请务必使用网页端生成的「第三方应用密码」）。";
            if (statusCode == 403)
                return context + "失败 (HTTP 403 拒绝访问)：当前目录无权限或服务端禁止在根目录操作（坚果云请确保「远端目录」填写子目录，如 RimeSync）。";
            if (statusCode == 404)
                return context + "失败 (HTTP 404 路径不存在)：请检查服务器地址路径前缀是否正确。";
            if (statusCode == 405)
                return context + "失败 (HTTP 405 方法不支持)：请确认服务器已开启 WebDAV 写入权限。";
            if (statusCode == 409)
                return context + "失败 (HTTP 409 冲突)：父级远端目录不存在，创建失败。";
            return string.Format("{0}失败 (HTTP {1})", context, statusCode);
        }

        private static bool PropFind(
            Uri collectionUri,
            int depth,
            string username,
            string password,
            bool allowInsecureCert,
            out List<WebDavEntry> entries,
            out int statusCode,
            out string error)
        {
            entries = new List<WebDavEntry>();
            statusCode = 0;
            error = "";
            WebDavResponse res = SendRequest(
                collectionUri,
                "PROPFIND",
                username,
                password,
                allowInsecureCert,
                depth == 0 ? "0" : "1",
                PropFindBody,
                "application/xml; charset=utf-8",
                15000);
            statusCode = res.StatusCode;
            if (res.StatusCode == 207 || res.StatusCode == 200)
            {
                if (depth > 0 && res.Body != null && res.Body.Length > 0)
                {
                    entries = ParseMultiStatus(res.Body, collectionUri);
                }
                return true;
            }
            error = FormatHttpStatusHint(res.StatusCode, "WebDAV 查询目录");
            return false;
        }

        private static bool EnsureRemoteCollection(
            Uri targetUri,
            Uri stopAtUri,
            string username,
            string password,
            bool allowInsecureCert,
            Action<string> log,
            out string error)
        {
            error = "";
            List<WebDavEntry> unused;
            int status;
            string pfErr;
            if (PropFind(targetUri, 0, username, password, allowInsecureCert, out unused, out status, out pfErr))
            {
                return true;
            }
            if (status != 404)
            {
                error = pfErr;
                return false;
            }

            WebDavResponse mkRes = SendRequest(
                targetUri,
                "MKCOL",
                username,
                password,
                allowInsecureCert,
                null,
                null,
                null,
                15000);

            if (mkRes.StatusCode == 201 || mkRes.StatusCode == 200 || mkRes.StatusCode == 204 || mkRes.StatusCode == 405)
            {
                if (log != null) log("已在 WebDAV 远端创建目录: " + targetUri.AbsoluteUri);
                return true;
            }

            if (mkRes.StatusCode == 409)
            {
                Uri parentUri;
                if (TryGetParentCollectionUri(targetUri, out parentUri))
                {
                    string parentNorm = NormalizeEscapedOrRawPath(parentUri.AbsolutePath);
                    string stopNorm = NormalizeEscapedOrRawPath(stopAtUri.AbsolutePath);
                    if (!string.Equals(parentNorm, "/", StringComparison.Ordinal) &&
                        parentNorm.StartsWith(stopNorm, StringComparison.OrdinalIgnoreCase) &&
                        parentNorm.Length > stopNorm.Length)
                    {
                        if (!EnsureRemoteCollection(parentUri, stopAtUri, username, password, allowInsecureCert, log, out error))
                        {
                            return false;
                        }
                        WebDavResponse retryRes = SendRequest(
                            targetUri,
                            "MKCOL",
                            username,
                            password,
                            allowInsecureCert,
                            null,
                            null,
                            null,
                            15000);
                        if (retryRes.StatusCode == 201 || retryRes.StatusCode == 200 || retryRes.StatusCode == 204 || retryRes.StatusCode == 405)
                        {
                            if (log != null) log("已在 WebDAV 远端创建目录: " + targetUri.AbsoluteUri);
                            return true;
                        }
                        error = FormatHttpStatusHint(retryRes.StatusCode, "创建远端目录");
                        return false;
                    }
                }
            }

            error = FormatHttpStatusHint(mkRes.StatusCode, "创建远端目录");
            return false;
        }

        private static bool IsSafeSingleSegment(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string n = name.Trim();
            if (n == "." || n == "..") return false;
            if (n.IndexOf('/') >= 0 || n.IndexOf('\\') >= 0 || n.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++)
            {
                if (n.IndexOf(bad[i]) >= 0) return false;
            }
            return true;
        }

        public static bool TestConnection(
            string serverUrl,
            string remoteDir,
            string username,
            string password,
            bool allowInsecureCert,
            out string message)
        {
            try
            {
                Uri baseUri, rootUri;
                string urlErr;
                if (!BuildEffectiveRootUri(serverUrl, remoteDir, out baseUri, out rootUri, out urlErr))
                {
                    message = urlErr;
                    return false;
                }

                string ensureErr;
                if (!EnsureRemoteCollection(rootUri, baseUri, username, password, allowInsecureCert, null, out ensureErr))
                {
                    message = ensureErr;
                    return false;
                }

                List<WebDavEntry> children;
                int status;
                string pfErr;
                if (!PropFind(rootUri, 1, username, password, allowInsecureCert, out children, out status, out pfErr))
                {
                    message = pfErr;
                    return false;
                }

                var devNames = new List<string>();
                foreach (WebDavEntry e in children)
                {
                    if (e.IsCollection && IsSafeSingleSegment(e.Name))
                    {
                        devNames.Add(e.Name);
                    }
                }

                string listSummary;
                if (devNames.Count == 0)
                {
                    listSummary = "远端同步目录已就绪（暂无设备子目录，首次同步后将自动上传）。";
                }
                else
                {
                    int take = Math.Min(5, devNames.Count);
                    var sample = new List<string>();
                    for (int i = 0; i < take; i++) sample.Add(devNames[i]);
                    string tail = devNames.Count > 5 ? string.Format(" 等共 {0} 个设备目录", devNames.Count) : string.Format("（共 {0} 个设备目录）", devNames.Count);
                    listSummary = "已检测到设备目录：" + string.Join("、", sample.ToArray()) + tail;
                }

                message = "WebDAV 连接成功！\r\n目标地址：" + rootUri.AbsoluteUri + "\r\n" + listSummary;
                return true;
            }
            catch (Exception ex)
            {
                message = "WebDAV 连接测试失败：" + ex.Message;
                return false;
            }
        }

        private static Dictionary<string, string> LoadMetadataCache(string stagingDir)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string cachePath = Path.Combine(stagingDir, CacheFileName);
                if (!File.Exists(cachePath)) return dict;
                string json = File.ReadAllText(cachePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return dict;
                Dictionary<string, string> loaded = JsonHelper.Deserialize<Dictionary<string, string>>(json);
                if (loaded != null)
                {
                    foreach (KeyValuePair<string, string> kv in loaded)
                    {
                        if (!string.IsNullOrEmpty(kv.Key)) dict[kv.Key] = kv.Value ?? "";
                    }
                }
            }
            catch { }
            return dict;
        }

        private static void SaveMetadataCache(string stagingDir, Dictionary<string, string> cache)
        {
            try
            {
                if (!Directory.Exists(stagingDir)) Directory.CreateDirectory(stagingDir);
                string cachePath = Path.Combine(stagingDir, CacheFileName);
                string tmp = cachePath + ".tmp";
                File.WriteAllText(tmp, JsonHelper.Serialize(cache), new UTF8Encoding(false));
                if (File.Exists(cachePath))
                {
                    try { File.Replace(tmp, cachePath, null); }
                    catch
                    {
                        File.Copy(tmp, cachePath, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, cachePath);
                }
            }
            catch { }
        }

        public static bool PullPeerUserDbs(
            Uri baseUri,
            Uri effectiveRootUri,
            string stagingDir,
            string ownInstallationId,
            string username,
            string password,
            bool allowInsecureCert,
            Action<string> log,
            out int pulledCount,
            out int skippedCount,
            out string error)
        {
            pulledCount = 0;
            skippedCount = 0;
            error = "";

            if (!Directory.Exists(stagingDir)) Directory.CreateDirectory(stagingDir);
            Dictionary<string, string> cache = LoadMetadataCache(stagingDir);

            if (!EnsureRemoteCollection(effectiveRootUri, baseUri, username, password, allowInsecureCert, log, out error))
            {
                return false;
            }

            List<WebDavEntry> rootChildren;
            int rootStatus;
            string rootErr;
            if (!PropFind(effectiveRootUri, 1, username, password, allowInsecureCert, out rootChildren, out rootStatus, out rootErr))
            {
                error = rootErr;
                return false;
            }

            foreach (WebDavEntry devCol in rootChildren)
            {
                if (!devCol.IsCollection || !IsSafeSingleSegment(devCol.Name)) continue;
                if (!string.IsNullOrEmpty(ownInstallationId) && string.Equals(devCol.Name, ownInstallationId, StringComparison.OrdinalIgnoreCase)) continue;

                Uri devUri = CombineChildUri(effectiveRootUri, devCol.Name, true);
                List<WebDavEntry> devFiles;
                int devStatus;
                string devErr;
                if (!PropFind(devUri, 1, username, password, allowInsecureCert, out devFiles, out devStatus, out devErr))
                {
                    if (log != null) log("列举设备目录 [" + devCol.Name + "] 时跳过：" + devErr);
                    continue;
                }

                foreach (WebDavEntry file in devFiles)
                {
                    if (file.IsCollection || !IsSafeSingleSegment(file.Name)) continue;
                    if (!file.Name.EndsWith(".userdb.txt", StringComparison.OrdinalIgnoreCase)) continue;
                    if (file.ContentLength > MaxDownloadBytes)
                    {
                        if (log != null) log("跳过超大远端文件 (" + file.ContentLength + " bytes): " + devCol.Name + "/" + file.Name);
                        continue;
                    }

                    string localDevDir = Path.Combine(stagingDir, devCol.Name);
                    if (!Directory.Exists(localDevDir)) Directory.CreateDirectory(localDevDir);
                    string localFilePath = Path.Combine(localDevDir, file.Name);
                    string cacheKey = devCol.Name + "/" + file.Name;
                    string token = (file.ETag ?? "") + "|" + (file.LastModified ?? "") + "|" + file.ContentLength.ToString(CultureInfo.InvariantCulture);
                    bool hasStrongValidator = !string.IsNullOrEmpty(file.ETag) || !string.IsNullOrEmpty(file.LastModified);

                    string prevToken;
                    if (hasStrongValidator &&
                        File.Exists(localFilePath) &&
                        cache.TryGetValue(cacheKey, out prevToken) &&
                        string.Equals(prevToken, token, StringComparison.Ordinal))
                    {
                        skippedCount++;
                        continue;
                    }

                    Uri fileUri = CombineChildUri(devUri, file.Name, false);
                    WebDavResponse getRes = SendRequest(fileUri, "GET", username, password, allowInsecureCert, null, null, null, 30000);
                    if (getRes.StatusCode < 200 || getRes.StatusCode >= 300)
                    {
                        error = FormatHttpStatusHint(getRes.StatusCode, "下载远端词库 " + cacheKey);
                        return false;
                    }

                    string dlTmp = localFilePath + ".downloading";
                    try
                    {
                        File.WriteAllBytes(dlTmp, getRes.Body ?? new byte[0]);
                        if (File.Exists(localFilePath))
                        {
                            File.Copy(dlTmp, localFilePath, true);
                            try { File.Delete(dlTmp); } catch { }
                        }
                        else
                        {
                            File.Move(dlTmp, localFilePath);
                        }
                    }
                    finally
                    {
                        try { if (File.Exists(dlTmp)) File.Delete(dlTmp); } catch { }
                    }

                    string newEtag = file.ETag;
                    string newLastMod = file.LastModified;
                    if (getRes.Headers != null)
                    {
                        if (string.IsNullOrEmpty(newEtag)) newEtag = (getRes.Headers["ETag"] ?? "").Trim();
                        if (string.IsNullOrEmpty(newLastMod)) newLastMod = (getRes.Headers["Last-Modified"] ?? "").Trim();
                    }
                    long actualLen = getRes.Body != null ? getRes.Body.Length : 0;
                    cache[cacheKey] = (newEtag ?? "") + "|" + (newLastMod ?? "") + "|" + actualLen.ToString(CultureInfo.InvariantCulture);
                    pulledCount++;
                }
            }

            SaveMetadataCache(stagingDir, cache);
            return true;
        }

        public static bool PushLocalDeviceArtifacts(
            Uri baseUri,
            Uri effectiveRootUri,
            string stagingDir,
            string installationId,
            string username,
            string password,
            bool allowInsecureCert,
            Action<string> log,
            out int pushedCount,
            out string error)
        {
            pushedCount = 0;
            error = "";

            if (!IsSafeSingleSegment(installationId))
            {
                error = "本机设备标识 (installation_id) 无效，无法作为 WebDAV 子目录名。";
                return false;
            }

            string localDevDir = Path.Combine(stagingDir, installationId);
            if (!Directory.Exists(localDevDir))
            {
                error = "未找到本机同步导出目录：" + localDevDir;
                return false;
            }

            Uri remoteDevUri = CombineChildUri(effectiveRootUri, installationId, true);
            if (!EnsureRemoteCollection(remoteDevUri, baseUri, username, password, allowInsecureCert, log, out error))
            {
                return false;
            }

            Dictionary<string, string> cache = LoadMetadataCache(stagingDir);
            string[] files = Directory.GetFiles(localDevDir, "*", SearchOption.TopDirectoryOnly);
            foreach (string filePath in files)
            {
                string ext = (Path.GetExtension(filePath) ?? "").ToLowerInvariant();
                if (ext != ".txt" && ext != ".yaml" && ext != ".yml") continue;

                var fi = new FileInfo(filePath);
                if (fi.Length > MaxUploadBytes)
                {
                    if (log != null) log("跳过超过 32 MB 的本地文件: " + fi.Name);
                    continue;
                }

                byte[] bytes = File.ReadAllBytes(filePath);
                Uri dstFileUri = CombineChildUri(remoteDevUri, fi.Name, false);
                WebDavResponse putRes = SendRequest(
                    dstFileUri,
                    "PUT",
                    username,
                    password,
                    allowInsecureCert,
                    null,
                    bytes,
                    "application/octet-stream",
                    30000);

                if (putRes.StatusCode < 200 || putRes.StatusCode >= 300)
                {
                    error = FormatHttpStatusHint(putRes.StatusCode, "上传本机文件 " + fi.Name);
                    return false;
                }

                string newEtag = "";
                string newLastMod = "";
                if (putRes.Headers != null)
                {
                    newEtag = (putRes.Headers["ETag"] ?? "").Trim();
                    newLastMod = (putRes.Headers["Last-Modified"] ?? "").Trim();
                }
                if (!string.IsNullOrEmpty(newEtag) || !string.IsNullOrEmpty(newLastMod))
                {
                    cache[installationId + "/" + fi.Name] = newEtag + "|" + newLastMod + "|" + bytes.Length.ToString(CultureInfo.InvariantCulture);
                }
                pushedCount++;
            }

            SaveMetadataCache(stagingDir, cache);
            return true;
        }

        public static bool ExecuteFullWebDavSync(InstalledState state, Action<string> log, out string summary)
        {
            string unusedCompact;
            return ExecuteFullWebDavSync(state, log, out summary, out unusedCompact);
        }

        public static bool ExecuteFullWebDavSync(InstalledState state, Action<string> log, out string summary, out string compactSummary)
        {
            summary = "";
            compactSummary = "";
            if (state == null)
            {
                summary = "内部状态为空，无法执行 WebDAV 同步。";
                return false;
            }

            bool decryptOk;
            string password = SecretStore.UnprotectString(state.WebDavPasswordEncrypted, out decryptOk);
            if (!decryptOk)
            {
                summary = "无法解密已保存的 WebDAV 密码（请重新输入密码并保存）。";
                if (log != null) log(summary);
                return false;
            }

            Uri baseUri, rootUri;
            string urlErr;
            if (!BuildEffectiveRootUri(state.WebDavUrl, state.WebDavRemoteDir, out baseUri, out rootUri, out urlErr))
            {
                summary = urlErr;
                if (log != null) log(summary);
                return false;
            }

            string stagingDir = GetLocalStagingDir(state.ManagerDir);
            if (string.IsNullOrWhiteSpace(stagingDir))
            {
                summary = "管理器目录无效，无法创建本地 WebDAV 暂存目录。";
                if (log != null) log(summary);
                return false;
            }

            if (log != null) log("正在连接 WebDAV 拉取他端词库 (" + rootUri.AbsoluteUri + ")...");
            int pulled, skipped;
            string pullErr;
            if (!PullPeerUserDbs(
                baseUri,
                rootUri,
                stagingDir,
                state.InstallationId,
                state.WebDavUsername ?? "",
                password,
                state.WebDavAllowInsecureCert,
                log,
                out pulled,
                out skipped,
                out pullErr))
            {
                summary = pullErr;
                if (log != null) log("WebDAV 拉取失败: " + pullErr);
                return false;
            }
            if (log != null) log(string.Format("WebDAV 拉取完成：新增/更新 {0} 个，未变跳过 {1} 个。", pulled, skipped));

            ConfigGenerator.WriteInstallationYaml(state.UserDataDir, state.InstallationId, stagingDir, state.WeaselVersion);
            if (!SystemIntegration.SyncWeasel(state.WeaselDir, state.RootDir, log))
            {
                summary = "本地小狼毫词库合并与导出 (WeaselDeployer /sync) 未成功，已取消上传以保护远端数据。";
                if (log != null) log(summary);
                return false;
            }

            int pushed;
            string pushErr;
            if (log != null) log("正在上传本机最新词库与配置备份到 WebDAV [" + state.InstallationId + "]...");
            if (!PushLocalDeviceArtifacts(
                baseUri,
                rootUri,
                stagingDir,
                state.InstallationId,
                state.WebDavUsername ?? "",
                password,
                state.WebDavAllowInsecureCert,
                log,
                out pushed,
                out pushErr))
            {
                summary = pushErr;
                if (log != null) log("WebDAV 上传失败: " + pushErr);
                return false;
            }

            compactSummary = string.Format("拉取 {0} 个，跳过 {1} 个，上传 {2} 个文件", pulled, skipped, pushed);
            summary = string.Format("WebDAV 同步完成（{0}）", compactSummary);
            if (log != null) log(summary);
            return true;
        }
    }
}
