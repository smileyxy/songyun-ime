// Embedded installer payload ZIP reader/writer (RIMEPAK1 trailer) and safe rime-ice extraction filter.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace RimeWeaselSuite
{
    public sealed class SliceStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _offset;
        private readonly long _length;
        private readonly bool _ownsInner;
        private long _position;
        private bool _disposed;

        public SliceStream(Stream inner, long offset, long length, bool ownsInner)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            if (offset < 0 || length < 0) throw new ArgumentOutOfRangeException("offset");
            _inner = inner;
            _offset = offset;
            _length = length;
            _ownsInner = ownsInner;
            _position = 0;
            _inner.Seek(_offset, SeekOrigin.Begin);
        }

        public override bool CanRead { get { return !_disposed; } }
        public override bool CanSeek { get { return !_disposed && _inner.CanSeek; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _length; } }

        public override long Position
        {
            get { return _position; }
            set { Seek(value, SeekOrigin.Begin); }
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_disposed) throw new ObjectDisposedException("SliceStream");
            long remaining = _length - _position;
            if (remaining <= 0 || count <= 0) return 0;
            int toRead = (int)Math.Min(count, remaining);
            if (_inner.Position != _offset + _position)
            {
                _inner.Seek(_offset + _position, SeekOrigin.Begin);
            }
            int read = _inner.Read(buffer, offset, toRead);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            if (_disposed) throw new ObjectDisposedException("SliceStream");
            long target;
            if (origin == SeekOrigin.Begin) target = offset;
            else if (origin == SeekOrigin.Current) target = _position + offset;
            else target = _length + offset;

            if (target < 0) target = 0;
            if (target > _length) target = _length;
            _position = target;
            _inner.Seek(_offset + _position, SeekOrigin.Begin);
            return _position;
        }

        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing && _ownsInner)
                {
                    _inner.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }

    public static class PayloadArchive
    {
        public static readonly byte[] MagicBytes = Encoding.ASCII.GetBytes("RIMEPAK1");
        public const int TrailerSize = 24;

        private static readonly string[] ProtectedRootNames = new string[]
        {
            "custom_phrase.txt",
            "installation.yaml",
            "user.yaml",
            "rime_ice_slim.dict.yaml"
        };

        private static readonly string[] IgnoredTopPrefixes = new string[]
        {
            ".git",
            ".github",
            ".gitignore",
            ".gitattributes",
            ".DS_Store"
        };

        public static bool TryReadTrailer(string exePath, out long offset, out long length)
        {
            offset = 0;
            length = 0;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;

            using (var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length < TrailerSize) return false;
                fs.Seek(-TrailerSize, SeekOrigin.End);
                byte[] buf = new byte[TrailerSize];
                int total = 0;
                while (total < TrailerSize)
                {
                    int n = fs.Read(buf, total, TrailerSize - total);
                    if (n <= 0) return false;
                    total += n;
                }
                for (int i = 0; i < 8; i++)
                {
                    if (buf[i] != MagicBytes[i]) return false;
                }
                offset = BitConverter.ToInt64(buf, 8);
                length = BitConverter.ToInt64(buf, 16);
                return offset > 0 && length > 0 && (offset + length + TrailerSize == fs.Length);
            }
        }

        public static ZipArchive OpenEmbeddedZip(string exePath)
        {
            long offset;
            long length;
            if (!TryReadTrailer(exePath, out offset, out length))
            {
                throw new InvalidDataException("Embedded RIMEPAK1 payload not found or corrupted.");
            }
            var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var slice = new SliceStream(fs, offset, length, true);
            return new ZipArchive(slice, ZipArchiveMode.Read, false);
        }

        public static PackageManifest ReadManifest(ZipArchive archive)
        {
            ZipArchiveEntry entry = archive.GetEntry("manifest.json");
            if (entry == null) throw new InvalidDataException("manifest.json missing in payload.");
            using (var sr = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                return JsonHelper.Deserialize<PackageManifest>(sr.ReadToEnd());
            }
        }

        public static void ExtractEntryToFile(ZipArchive archive, string entryName, string destPath, Action<long, long> progress)
        {
            ZipArchiveEntry entry = archive.GetEntry(entryName);
            if (entry == null) throw new FileNotFoundException("Entry missing from payload: " + entryName);

            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmp = destPath + ".extracting";
            byte[] buffer = new byte[1024 * 1024];
            long totalLen = entry.Length;
            long copied = 0;
            int lastReportTick = Environment.TickCount - 1000;
            try
            {
                using (Stream src = entry.Open())
                using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, buffer.Length))
                {
                    int read;
                    while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        dst.Write(buffer, 0, read);
                        copied += read;
                        if (progress != null)
                        {
                            int now = Environment.TickCount;
                            if (unchecked(now - lastReportTick) >= 100 || copied >= totalLen)
                            {
                                lastReportTick = now;
                                progress(copied, totalLen);
                            }
                        }
                    }
                }
                Exception lastReplaceEx = null;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try
                    {
                        if (File.Exists(destPath)) File.Delete(destPath);
                        File.Move(tmp, destPath);
                        lastReplaceEx = null;
                        break;
                    }
                    catch (Exception ex)
                    {
                        lastReplaceEx = ex;
                        Thread.Sleep(250);
                    }
                }
                if (lastReplaceEx != null) throw lastReplaceEx;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        public static bool IsProtectedUserPath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return true;
            string norm = relPath.Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrEmpty(norm)) return true;

            string[] parts = norm.Split('/');
            string first = parts[0];
            string fileName = parts[parts.Length - 1];

            for (int i = 0; i < IgnoredTopPrefixes.Length; i++)
            {
                if (string.Equals(first, IgnoredTopPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (string.Equals(first, "sync", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(first, "build", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(first, "icons", StringComparison.OrdinalIgnoreCase))
                return true;

            if (parts.Length == 2 &&
                string.Equals(first, "lua", StringComparison.OrdinalIgnoreCase) &&
                fileName.StartsWith("suite_", StringComparison.OrdinalIgnoreCase) &&
                fileName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase))
                return true;

            if (first.EndsWith(".userdb", StringComparison.OrdinalIgnoreCase))
                return true;

            if (parts.Length == 1)
            {
                if (fileName.EndsWith(".custom.yaml", StringComparison.OrdinalIgnoreCase))
                    return true;
                for (int i = 0; i < ProtectedRootNames.Length; i++)
                {
                    if (string.Equals(fileName, ProtectedRootNames[i], StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static readonly string[] RequiredRootFiles = new string[]
        {
            "default.yaml",
            "weasel.yaml",
            "rime_ice.schema.yaml",
            "rime_ice.dict.yaml",
            "melt_eng.schema.yaml",
            "melt_eng.dict.yaml",
            "radical_pinyin.schema.yaml",
            "radical_pinyin.dict.yaml",
            "symbols_v.yaml",
            "symbols_caps_v.yaml"
        };

        public static bool IsRequiredRimeIceRuntimePath(string relPath)
        {
            if (IsProtectedUserPath(relPath)) return false;

            string norm = (relPath ?? "").Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrEmpty(norm)) return false;

            string[] parts = norm.Split('/');
            if (parts.Length == 1)
            {
                for (int i = 0; i < RequiredRootFiles.Length; i++)
                {
                    if (string.Equals(parts[0], RequiredRootFiles[i], StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }

            string dir0 = parts[0];
            if (string.Equals(dir0, "cn_dicts", StringComparison.OrdinalIgnoreCase))
            {
                return norm.EndsWith(".dict.yaml", StringComparison.OrdinalIgnoreCase);
            }
            if (string.Equals(dir0, "en_dicts", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(norm, "en_dicts/en.dict.yaml", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(norm, "en_dicts/en_ext.dict.yaml", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(norm, "en_dicts/cn_en.txt", StringComparison.OrdinalIgnoreCase);
            }
            if (string.Equals(dir0, "opencc", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(dir0, "lua", StringComparison.OrdinalIgnoreCase))
            {
                if (norm.StartsWith("lua/cold_word_drop/", StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(norm, "lua/t9_preedit.lua", StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(norm, "lua/debuger.lua", StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }
            return false;
        }

        public static bool ValidateRimeIceZip(string zipPath)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) return false;
            try
            {
                using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var archive = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    if (archive.Entries.Count < 10) return false;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                        if (string.Equals(norm, "rime_ice.schema.yaml", StringComparison.OrdinalIgnoreCase) ||
                            norm.EndsWith("/rime_ice.schema.yaml", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool ValidatePeExecutable(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;
            try
            {
                using (var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length < 65536) return false;
                    int b0 = fs.ReadByte();
                    int b1 = fs.ReadByte();
                    return b0 == 0x4D && b1 == 0x5A; // 'M', 'Z'
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool ValidateSongYunSuiteStub(
            string exePath,
            string expectedMinVersion,
            out string packageVersion,
            out string error)
        {
            packageVersion = "";
            error = "";
            if (!ValidatePeExecutable(exePath))
            {
                error = "安装包不是有效的 Windows 可执行文件 (PE)。";
                return false;
            }
            try
            {
                long offset, length;
                if (!TryReadTrailer(exePath, out offset, out length))
                {
                    error = "安装包缺少有效的 RIMEPAK1 内嵌载荷标记。";
                    return false;
                }
                using (ZipArchive zip = OpenEmbeddedZip(exePath))
                {
                    PackageManifest manifest = ReadManifest(zip);
                    if (manifest == null || string.IsNullOrWhiteSpace(manifest.PackageVersion))
                    {
                        error = "安装包清单缺少有效的套件版本号。";
                        return false;
                    }
                    packageVersion = manifest.PackageVersion.Trim();
                    if (!string.IsNullOrEmpty(expectedMinVersion) &&
                        SystemIntegration.CompareVersions(packageVersion, expectedMinVersion) < 0)
                    {
                        error = string.Format("下载的安装包版本 (v{0}) 低于目标版本 (v{1})。", packageVersion, expectedMinVersion);
                        return false;
                    }

                    string[] requiredEntries = new string[]
                    {
                        "manifest.json",
                        "RimeManager.exe",
                        "RimeCompanion.exe",
                        "LICENSE",
                        "THIRD_PARTY_NOTICES.md"
                    };
                    for (int i = 0; i < requiredEntries.Length; i++)
                    {
                        string entryName = requiredEntries[i];
                        ZipArchiveEntry entry = zip.GetEntry(entryName);
                        if (entry == null || entry.Length <= 0)
                        {
                            error = "安装包缺少必要组件：" + entryName;
                            return false;
                        }
                        if (entryName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            if (entry.Length < 65536)
                            {
                                error = "内嵌程序体积异常：" + entryName;
                                return false;
                            }
                            using (Stream es = entry.Open())
                            {
                                int b0 = es.ReadByte();
                                int b1 = es.ReadByte();
                                if (b0 != 0x4D || b1 != 0x5A)
                                {
                                    error = "内嵌程序不是有效的 PE 可执行文件：" + entryName;
                                    return false;
                                }
                            }
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                packageVersion = "";
                error = "校验安装包载荷失败：" + ex.Message;
                return false;
            }
        }

        public static int ExtractRimeIceZipProtected(string zipPath, string userDataDir, Action<string> log)
        {
            if (!Directory.Exists(userDataDir)) Directory.CreateDirectory(userDataDir);

            string fullBaseDir = Path.GetFullPath(userDataDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            int count = 0;
            using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                string stripPrefix = DetectArchiveRootPrefix(archive);
                if (!string.IsNullOrEmpty(stripPrefix) && log != null)
                {
                    log("检测到归档前缀 " + stripPrefix + "，自动扁平化解压...");
                }

                byte[] buf = new byte[256 * 1024];
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string full = entry.FullName.Replace('\\', '/');
                    if (full.EndsWith("/")) continue;

                    string rel = full;
                    if (!string.IsNullOrEmpty(stripPrefix) && rel.StartsWith(stripPrefix, StringComparison.Ordinal))
                    {
                        rel = rel.Substring(stripPrefix.Length);
                    }
                    rel = rel.TrimStart('/');
                    if (string.IsNullOrEmpty(rel)) continue;
                    if (rel.IndexOf("..", StringComparison.Ordinal) >= 0) continue;

                    if (!IsRequiredRimeIceRuntimePath(rel))
                    {
                        continue;
                    }

                    string target = Path.GetFullPath(Path.Combine(userDataDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(fullBaseDir, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string targetDir = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                    {
                        Directory.CreateDirectory(targetDir);
                    }

                    if (File.Exists(target))
                    {
                        try { File.SetAttributes(target, FileAttributes.Normal); } catch { }
                    }

                    string tmpTarget = target + ".updating";
                    try
                    {
                        using (Stream s = entry.Open())
                        using (var outFs = new FileStream(tmpTarget, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            int read;
                            while ((read = s.Read(buf, 0, buf.Length)) > 0)
                            {
                                outFs.Write(buf, 0, read);
                            }
                        }
                        if (File.Exists(target))
                        {
                            try
                            {
                                File.Replace(tmpTarget, target, null);
                            }
                            catch (UnauthorizedAccessException)
                            {
                                File.Copy(tmpTarget, target, true);
                                try { File.Delete(tmpTarget); } catch { }
                            }
                            catch (IOException)
                            {
                                File.Copy(tmpTarget, target, true);
                                try { File.Delete(tmpTarget); } catch { }
                            }
                        }
                        else
                        {
                            File.Move(tmpTarget, target);
                        }
                    }
                    catch
                    {
                        try { if (File.Exists(tmpTarget)) File.Delete(tmpTarget); } catch { }
                        throw;
                    }
                    count++;
                }
            }
            return count;
        }

        private static string DetectArchiveRootPrefix(ZipArchive archive)
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (string.Equals(norm, "rime_ice.schema.yaml", StringComparison.OrdinalIgnoreCase))
                {
                    return "";
                }
                int idx = norm.IndexOf('/');
                if (idx > 0)
                {
                    string rest = norm.Substring(idx + 1);
                    if (string.Equals(rest, "rime_ice.schema.yaml", StringComparison.OrdinalIgnoreCase))
                    {
                        return norm.Substring(0, idx + 1);
                    }
                }
            }
            return "";
        }
    }
}
