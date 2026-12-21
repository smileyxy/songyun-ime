// Weasel installation/deploy helpers, IFEO priority, scheduled tasks, cache warmup, and clean uninstall.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    public enum ScheduledTaskQueryState
    {
        Enabled = 0,
        Disabled = 1,
        NotFound = 2,
        AccessDenied = 3
    }

    public static partial class SystemIntegration
    {
        public static int CompareVersions(string a, string b)
        {
            int[] va = ParseVersionParts(a);
            int[] vb = ParseVersionParts(b);
            int max = Math.Max(va.Length, vb.Length);
            for (int i = 0; i < max; i++)
            {
                int pa = i < va.Length ? va[i] : 0;
                int pb = i < vb.Length ? vb[i] : 0;
                if (pa != pb) return pa.CompareTo(pb);
            }
            return 0;
        }

        private static int[] ParseVersionParts(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new int[] { 0 };
            string s = raw.Trim();
            if (s.StartsWith("weasel-", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring("weasel-".Length);
            }
            s = s.TrimStart('v', 'V');
            Match m = Regex.Match(s, @"\d+(?:\.\d+)*");
            if (!m.Success) return new int[] { 0 };
            string[] tokens = m.Value.Split('.');
            int[] nums = new int[tokens.Length];
            for (int i = 0; i < tokens.Length; i++)
            {
                int v;
                nums[i] = int.TryParse(tokens[i], out v) ? v : 0;
            }
            return nums;
        }

        public const string GrammarModelFileName = "wanxiang-lts-zh-hans.gram";
        public const long MinValidGrammarModelBytes = 10L * 1024 * 1024;

        public static string GetGrammarModelPath(string userDataDir)
        {
            if (string.IsNullOrWhiteSpace(userDataDir)) return "";
            return Path.Combine(userDataDir.Trim(), GrammarModelFileName);
        }

        public static long GetGrammarModelFileSize(string userDataDir)
        {
            try
            {
                string p = GetGrammarModelPath(userDataDir);
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return 0;
                return new FileInfo(p).Length;
            }
            catch
            {
                return 0;
            }
        }

        public static bool IsGrammarModelInstalled(string userDataDir)
        {
            return GetGrammarModelFileSize(userDataDir) >= MinValidGrammarModelBytes;
        }

        public static bool IsGrammarActiveInCompiledSchema(string userDataDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(userDataDir)) return false;
                string compiled = Path.Combine(userDataDir.Trim(), "build", "rime_ice.schema.yaml");
                if (!File.Exists(compiled)) return false;
                string[] lines = File.ReadAllLines(compiled, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = (lines[i] ?? "").Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal)) continue;
                    if (trimmed.IndexOf("wanxiang-lts-zh-hans", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static bool VerifyGrammarDeploymentState(InstalledState state, Action<string> log)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir)) return false;
            string compiled = Path.Combine(state.UserDataDir, "build", "rime_ice.schema.yaml");
            if (!File.Exists(compiled))
            {
                if (log != null) log("警告：部署后未找到编译产物 build\\rime_ice.schema.yaml，无法核验万象模型状态。");
                return false;
            }
            bool filePresent = IsGrammarModelInstalled(state.UserDataDir);
            bool expectedActive = state.GrammarEnabled && filePresent;
            bool actualActive = IsGrammarActiveInCompiledSchema(state.UserDataDir);
            if (actualActive != expectedActive)
            {
                if (log != null)
                {
                    log(string.Format("警告：万象语义模型运行态校验未匹配（期望 {0}，编译产物实际为 {1}）。",
                        expectedActive ? "启用" : "停用",
                        actualActive ? "启用" : "停用"));
                }
                return false;
            }
            if (log != null)
            {
                log(actualActive
                    ? "已核验部署产物 (build\\rime_ice.schema.yaml)：万象 LTS 语义模型已真实加载生效。"
                    : "已核验部署产物 (build\\rime_ice.schema.yaml)：万象语法段已移除，当前纯雾凇词库运行。");
            }
            return true;
        }

        public static string ExpandUserPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return "";
            string s = rawPath.Trim().Trim('"').Trim();
            if (s.Length == 0) return "";
            try
            {
                s = Environment.ExpandEnvironmentVariables(s);
            }
            catch { }
            s = (s ?? "").Trim().Trim('"').Trim().Replace('/', '\\');
            return s;
        }

        private static string NormalizePathClean(string path)
        {
            string expanded = ExpandUserPath(path);
            if (string.IsNullOrEmpty(expanded)) return "";
            try
            {
                return Path.GetFullPath(expanded).TrimEnd('\\', '/');
            }
            catch
            {
                return expanded.TrimEnd('\\', '/');
            }
        }

        private static bool PathsOverlap(string a, string b)
        {
            string na = NormalizePathClean(a);
            string nb = NormalizePathClean(b);
            if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb)) return false;
            return na.Equals(nb, StringComparison.OrdinalIgnoreCase) ||
                   na.StartsWith(nb + "\\", StringComparison.OrdinalIgnoreCase) ||
                   nb.StartsWith(na + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizePickedUserDataDir(string pickedPath)
        {
            string raw = ExpandUserPath(pickedPath);
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string trimmed = raw.TrimEnd('\\', '/');
            if (trimmed.Length == 0) return "";
            if (trimmed.Length == 2 && trimmed[1] == ':')
            {
                return Path.Combine(trimmed + "\\", "Rime", "UserData");
            }
            if (trimmed.EndsWith("\\UserData", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("\\RimeUserData", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
            if (trimmed.EndsWith("\\Rime", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(trimmed, "UserData");
            }
            bool isEmptyDir = false;
            try
            {
                isEmptyDir = Directory.Exists(trimmed) && Directory.GetFileSystemEntries(trimmed).Length == 0;
            }
            catch { }
            if (isEmptyDir)
            {
                return trimmed;
            }
            return Path.Combine(trimmed, "Rime", "UserData");
        }

        public static bool IsCustomSplitUserData(string rootDir, string userDataDir)
        {
            string normUser = NormalizePathClean(userDataDir);
            if (string.IsNullOrEmpty(normUser)) return false;
            string normRoot = NormalizePathClean(rootDir);
            if (string.IsNullOrEmpty(normRoot)) return true;
            string defUser = NormalizePathClean(Path.Combine(normRoot, "UserData"));
            if (normUser.Equals(defUser, StringComparison.OrdinalIgnoreCase)) return false;
            if (normUser.StartsWith(normRoot + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public static bool ValidateUserDataDir(string userDataDir, string rootDir, string syncDir, out string normalized, out string error)
        {
            normalized = "";
            error = "";
            string raw = ExpandUserPath(userDataDir);
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "请指定词库与模型数据目录（UserData）。";
                return false;
            }
            if (!Path.IsPathRooted(raw) || raw.Length < 3 || raw[1] != ':' || (raw[2] != '\\' && raw[2] != '/'))
            {
                error = "词库数据目录必须是完整的绝对路径（例如 E:\\Rime\\UserData）。";
                return false;
            }
            string full;
            try
            {
                full = Path.GetFullPath(raw).TrimEnd('\\', '/');
            }
            catch (Exception ex)
            {
                error = "词库数据目录路径无效：" + ex.Message;
                return false;
            }
            if (full.Length <= 2)
            {
                error = "不能直接将磁盘根目录设为词库数据目录，请选择或新建子文件夹（如 E:\\Rime\\UserData）。";
                return false;
            }
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
            if (!string.IsNullOrEmpty(winDir) &&
                (full.Equals(winDir, StringComparison.OrdinalIgnoreCase) ||
                 full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                error = "不能将 Windows 系统目录设为词库数据目录。";
                return false;
            }
            string driveRoot = full.Substring(0, 3);
            if (!Directory.Exists(driveRoot))
            {
                error = "目标磁盘驱动器不存在：" + driveRoot;
                return false;
            }

            string normRoot = NormalizePathClean(rootDir);
            if (!string.IsNullOrEmpty(normRoot))
            {
                if (full.Equals(normRoot, StringComparison.OrdinalIgnoreCase) ||
                    normRoot.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    error = "词库数据目录不能与程序根目录重叠或包含程序根目录。";
                    return false;
                }
                string weaselBase = Path.Combine(normRoot, "Weasel");
                string mgrBase = Path.Combine(normRoot, "Manager");
                if (PathsOverlap(full, weaselBase) || PathsOverlap(full, mgrBase))
                {
                    error = "词库数据目录不能与小狼毫或配置中心程序目录（Weasel / Manager）重叠或嵌套。";
                    return false;
                }
            }

            string normSync = NormalizePathClean(syncDir);
            if (!string.IsNullOrEmpty(normSync) && PathsOverlap(full, normSync))
            {
                error = "词库数据目录不能与云同步目录重叠或互相嵌套。";
                return false;
            }

            normalized = full;
            return true;
        }

        public static void MeasureDirectoryStats(string dirPath, out int fileCount, out long totalBytes)
        {
            fileCount = 0;
            totalBytes = 0;
            if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return;
            try
            {
                foreach (string file in Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        totalBytes += new FileInfo(file).Length;
                        fileCount++;
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static bool ValidateInstallRoot(string rootDir, out string normalized, out string error)
        {
            normalized = "";
            error = "";
            string raw = ExpandUserPath(rootDir);
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "请指定安装根目录。";
                return false;
            }
            if (!Path.IsPathRooted(raw) || raw.Length < 3 || raw[1] != ':' || (raw[2] != '\\' && raw[2] != '/'))
            {
                error = "安装根目录必须是完整的绝对路径（例如 D:\\Program Files\\Rime）。";
                return false;
            }
            string full;
            try
            {
                full = Path.GetFullPath(raw).TrimEnd('\\', '/');
            }
            catch (Exception ex)
            {
                error = "安装根目录路径无效：" + ex.Message;
                return false;
            }
            if (full.Length <= 2)
            {
                error = "不能直接安装到磁盘根目录（例如 D:\\），请指定子目录（例如 D:\\Program Files\\Rime）。";
                return false;
            }
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
            if (!string.IsNullOrEmpty(winDir) &&
                (full.Equals(winDir, StringComparison.OrdinalIgnoreCase) ||
                 full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                error = "不能安装到 Windows 系统目录内。";
                return false;
            }
            string driveRoot = full.Substring(0, 3);
            if (!Directory.Exists(driveRoot))
            {
                error = "目标磁盘驱动器不存在：" + driveRoot;
                return false;
            }
            normalized = full;
            return true;
        }

        public static bool ValidateSyncDir(string syncDir, string userDataDir, out string normalized, out string error)
        {
            normalized = "";
            error = "";
            string raw = ExpandUserPath(syncDir);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return true; // empty = local-only mode
            }
            if (!Path.IsPathRooted(raw) || raw.Length < 3 || raw[1] != ':' || (raw[2] != '\\' && raw[2] != '/'))
            {
                error = "同步目录必须是完整的绝对路径（例如 C:\\Users\\用户名\\iCloudDrive\\RimeSync）。";
                return false;
            }
            string full;
            try
            {
                full = Path.GetFullPath(raw).TrimEnd('\\', '/');
            }
            catch (Exception ex)
            {
                error = "同步目录路径无效：" + ex.Message;
                return false;
            }
            if (full.Length <= 2)
            {
                error = "不能直接将磁盘根目录设为同步目录，请选择或新建子文件夹（如 RimeSync）。";
                return false;
            }
            string driveRoot = full.Substring(0, 3);
            if (!Directory.Exists(driveRoot))
            {
                error = "同步目录所在的驱动器不存在：" + driveRoot;
                return false;
            }
            string fullUser = NormalizePathClean(userDataDir);
            if (!string.IsNullOrEmpty(fullUser))
            {
                if (full.Equals(fullUser, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(fullUser + "\\", StringComparison.OrdinalIgnoreCase) ||
                    fullUser.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    error = "同步目录不能与用户数据目录 (UserData) 重叠或互相嵌套。";
                    return false;
                }
            }
            normalized = full;
            return true;
        }

        public static void SafeReplaceLargeFile(string sourcePath, string destPath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("源文件不存在: " + sourcePath);

            string destDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            long srcLen = new FileInfo(sourcePath).Length;
            string stagedSameVol = destPath + ".new";
            string backupOld = destPath + ".bak";

            try
            {
                if (File.Exists(stagedSameVol)) File.Delete(stagedSameVol);
                if (File.Exists(backupOld)) File.Delete(backupOld);

                // Copy/stage onto destination volume first while existing destPath remains intact
                File.Copy(sourcePath, stagedSameVol, true);
                if (new FileInfo(stagedSameVol).Length != srcLen)
                {
                    throw new IOException("目标卷暂存文件体积校验失败，已保留原文件。");
                }

                if (File.Exists(destPath))
                {
                    File.Move(destPath, backupOld);
                }
                try
                {
                    File.Move(stagedSameVol, destPath);
                }
                catch
                {
                    if (!File.Exists(destPath) && File.Exists(backupOld))
                    {
                        try { File.Move(backupOld, destPath); } catch { }
                    }
                    throw;
                }

                try { if (File.Exists(backupOld)) File.Delete(backupOld); } catch { }
                try { File.Delete(sourcePath); } catch { }
            }
            catch
            {
                try { if (File.Exists(stagedSameVol)) File.Delete(stagedSameVol); } catch { }
                throw;
            }
        }

        public static void GrantUserWritePermissions(string dir, Action<string> log)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            // SID *S-1-5-32-545 = Built-in Users group (works on all Windows OS display languages)
            int code = RunCommandHidden("icacls.exe", "\"" + dir + "\" /grant *S-1-5-32-545:(OI)(CI)F /T /C /Q", 30000);
            if (log != null)
            {
                log(code == 0
                    ? "已授予标准用户写权限 (Users Full Control): " + dir
                    : "权限设置返回代码 " + code + ": " + dir);
            }
        }

        public static void SetRimeUserDirRegistry(string userDataDir)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Rime\Weasel"))
            {
                if (key != null)
                {
                    key.SetValue("RimeUserDir", userDataDir, RegistryValueKind.String);
                }
            }
        }

        public static void PrepareWeaselInstallDirRegistry(string weaselBaseDir)
        {
            if (string.IsNullOrWhiteSpace(weaselBaseDir)) return;
            RegistryView[] views = new RegistryView[] { RegistryView.Registry32, RegistryView.Registry64 };
            foreach (RegistryView view in views)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey sub = baseKey.CreateSubKey(@"SOFTWARE\Rime\Weasel"))
                    {
                        if (sub != null)
                        {
                            sub.SetValue("InstallDir", weaselBaseDir, RegistryValueKind.String);
                        }
                    }
                }
                catch { }
            }
        }

        public static string ResolveWeaselDir(string configuredDir, string rootDir)
        {
            // Prefer active registry WeaselRoot if it sits inside the expected rootDir
            string regWeaselRoot = ReadRegistryWeaselRoot();
            if (!string.IsNullOrEmpty(regWeaselRoot) &&
                !string.IsNullOrEmpty(rootDir) &&
                regWeaselRoot.StartsWith(rootDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(regWeaselRoot, "WeaselDeployer.exe")))
            {
                return regWeaselRoot;
            }

            if (!string.IsNullOrEmpty(configuredDir) &&
                File.Exists(Path.Combine(configuredDir, "WeaselDeployer.exe")))
            {
                return configuredDir;
            }

            var scanParents = new List<string>();
            if (!string.IsNullOrEmpty(configuredDir))
            {
                scanParents.Add(configuredDir);
                string parentOfCfg = Path.GetDirectoryName(configuredDir.TrimEnd('\\'));
                if (!string.IsNullOrEmpty(parentOfCfg)) scanParents.Add(parentOfCfg);
            }
            if (!string.IsNullOrEmpty(rootDir))
            {
                scanParents.Add(Path.Combine(rootDir, "Weasel"));
                scanParents.Add(rootDir);
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string parent in scanParents)
            {
                if (string.IsNullOrEmpty(parent) || !seen.Add(parent)) continue;
                try
                {
                    if (!Directory.Exists(parent)) continue;
                    string[] subs = Directory.GetDirectories(parent, "weasel-*");
                    Array.Sort(subs, delegate(string x, string y)
                    {
                        int cmp = CompareVersions(Path.GetFileName(y), Path.GetFileName(x));
                        return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(y, x);
                    });
                    foreach (string sub in subs)
                    {
                        if (File.Exists(Path.Combine(sub, "WeaselDeployer.exe")))
                        {
                            return sub;
                        }
                    }
                }
                catch { }
            }

            if (!string.IsNullOrEmpty(regWeaselRoot) && File.Exists(Path.Combine(regWeaselRoot, "WeaselDeployer.exe")))
            {
                return regWeaselRoot;
            }

            return configuredDir ?? "";
        }

        public static bool ContainsPendingWeaselDllEntries(string[] rawOperations, out List<string> matched)
        {
            matched = new List<string>();
            if (rawOperations == null || rawOperations.Length == 0) return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawOperations.Length; i++)
            {
                string raw = rawOperations[i];
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string trimmed = raw.Trim();
                if (trimmed.IndexOf("weasel", StringComparison.OrdinalIgnoreCase) < 0 ||
                    trimmed.IndexOf(".old", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                string display = trimmed;
                if (display.StartsWith(@"\??\", StringComparison.Ordinal))
                {
                    display = display.Substring(4);
                }
                if (display.IndexOf(@"\System32\", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    display = @"System32\" + Path.GetFileName(display);
                }
                else if (display.IndexOf(@"\SysWOW64\", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    display = @"SysWOW64\" + Path.GetFileName(display);
                }
                else
                {
                    try { display = Path.GetFileName(display); } catch { }
                }
                if (!string.IsNullOrEmpty(display) && seen.Add(display))
                {
                    matched.Add(display);
                }
            }
            return matched.Count > 0;
        }

        public static bool HasPendingWeaselDllReplacement(out List<string> matched)
        {
            matched = new List<string>();
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (RegistryView view in views)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey sm = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager", false))
                    {
                        if (sm != null)
                        {
                            string[] ops = sm.GetValue("PendingFileRenameOperations") as string[];
                            if (ContainsPendingWeaselDllEntries(ops, out matched))
                            {
                                return true;
                            }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        public static int CleanupObsoleteWeaselVersions(string rootDir, string activeWeaselDir, Action<string> log)
        {
            int removed = 0;
            if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(activeWeaselDir)) return 0;
            try
            {
                string weaselBase = Path.Combine(rootDir.Trim().TrimEnd('\\'), "Weasel");
                if (!Directory.Exists(weaselBase)) return 0;
                string activeNorm = Path.GetFullPath(activeWeaselDir.Trim()).TrimEnd('\\');
                string activeName = Path.GetFileName(activeNorm);
                if (string.IsNullOrEmpty(activeName) || !activeName.StartsWith("weasel-", StringComparison.OrdinalIgnoreCase))
                {
                    return 0;
                }

                string[] subs = Directory.GetDirectories(weaselBase, "weasel-*");
                for (int i = 0; i < subs.Length; i++)
                {
                    try
                    {
                        string subNorm = Path.GetFullPath(subs[i]).TrimEnd('\\');
                        if (string.Equals(subNorm, activeNorm, StringComparison.OrdinalIgnoreCase)) continue;
                        string subName = Path.GetFileName(subNorm);
                        if (CompareVersions(subName, activeName) >= 0) continue;
                        Directory.Delete(subNorm, true);
                        removed++;
                        if (log != null) log("已清理旧版引擎残留目录: " + subName);
                    }
                    catch { }
                }
            }
            catch { }
            return removed;
        }

        private static string ReadRegistryWeaselRoot()
        {
            RegistryView[] views = new RegistryView[] { RegistryView.Registry32, RegistryView.Registry64 };
            foreach (RegistryView view in views)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey sub = baseKey.OpenSubKey(@"SOFTWARE\Rime\Weasel", false))
                    {
                        if (sub != null)
                        {
                            object val = sub.GetValue("WeaselRoot");
                            if (val != null)
                            {
                                string wr = val.ToString();
                                if (!string.IsNullOrEmpty(wr)) return wr;
                            }
                        }
                    }
                }
                catch { }
            }
            return "";
        }

        public static void StopProcessesByName(string[] names, int excludePid)
        {
            if (names == null) return;
            foreach (string n in names)
            {
                foreach (Process p in Process.GetProcessesByName(n))
                {
                    try
                    {
                        if (p.Id == excludePid) continue;
                        if (!p.HasExited)
                        {
                            p.Kill();
                            p.WaitForExit(3000);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
        }

        public static void StopWeasel(string weaselDir, Action<string> log)
        {
            string resolved = ResolveWeaselDir(weaselDir, null);
            string serverExe = string.IsNullOrEmpty(resolved) ? "" : Path.Combine(resolved, "WeaselServer.exe");
            if (!string.IsNullOrEmpty(serverExe) && File.Exists(serverExe))
            {
                try
                {
                    RunCommandHidden(serverExe, "/quit", 4000, resolved);
                }
                catch { }
            }
            StopProcessesByName(new string[] { "WeaselServer", "WeaselDeployer", "WeaselSetup" }, -1);
            Thread.Sleep(400);
            if (log != null) log("已停止小狼毫后台算法服务。");
        }

        public static void RestartWeaselServer(string weaselDir, string rootDir, bool highPriority, Action<string> log)
        {
            string resolved = ResolveWeaselDir(weaselDir, rootDir);
            StopWeasel(resolved, log);
            StartWeasel(resolved);
            Thread.Sleep(600);
            Process[] check = Process.GetProcessesByName("WeaselServer");
            bool alive = check != null && check.Length > 0;
            if (check != null)
            {
                for (int i = 0; i < check.Length; i++)
                {
                    try { check[i].Dispose(); } catch { }
                }
            }
            if (!alive)
            {
                StartWeasel(resolved);
                Thread.Sleep(500);
            }
            if (highPriority)
            {
                BoostWeaselServerPriority(log);
            }
            if (log != null) log("已平滑重启小狼毫服务以刷新所有已打开窗口的样式缓存。");
        }

        public static bool DeployWeasel(string weaselDir, string rootDir, Action<string> log)
        {
            return DeployWeasel(weaselDir, rootDir, IsWeaselServerIfeoPriorityEnabled(), log);
        }

        public static bool DeployWeasel(string weaselDir, string rootDir, bool highPriority, Action<string> log)
        {
            string resolved = ResolveWeaselDir(weaselDir, rootDir);
            string deployer = Path.Combine(resolved, "WeaselDeployer.exe");
            if (!File.Exists(deployer))
            {
                if (log != null) log("未找到 WeaselDeployer.exe: " + deployer);
                return false;
            }
            if (log != null) log("正在执行小狼毫部署编译（清理缓存并应用最新词库/模型配置）...");
            int code = RunCommandHidden(deployer, "/deploy", 120000, resolved);
            if (log != null) log("部署完成，退出码: " + code);
            EnsureWeaselServerRunning(resolved);
            if (highPriority)
            {
                Thread.Sleep(200);
                BoostWeaselServerPriority(log);
            }
            return code == 0;
        }

        public static bool SyncWeasel(string weaselDir, Action<string> log)
        {
            return SyncWeasel(weaselDir, null, IsWeaselServerIfeoPriorityEnabled(), log);
        }

        public static bool SyncWeasel(string weaselDir, string rootDir, Action<string> log)
        {
            return SyncWeasel(weaselDir, rootDir, IsWeaselServerIfeoPriorityEnabled(), log);
        }

        public static bool SyncWeasel(string weaselDir, string rootDir, bool highPriority, Action<string> log)
        {
            string resolved = ResolveWeaselDir(weaselDir, rootDir);
            string deployer = Path.Combine(resolved, "WeaselDeployer.exe");
            if (!File.Exists(deployer))
            {
                if (log != null) log("未找到 WeaselDeployer.exe: " + deployer);
                return false;
            }
            if (log != null) log("正在执行 Rime 用户资料同步 (WeaselDeployer /sync)...");
            int code = RunCommandHidden(deployer, "/sync", 60000, resolved);
            if (log != null) log("同步完成，退出码: " + code);
            EnsureWeaselServerRunning(resolved);
            if (highPriority)
            {
                Thread.Sleep(200);
                BoostWeaselServerPriority(log);
            }
            return code == 0;
        }

        public static bool IsWeaselServerIfeoPriorityEnabled()
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey perfKey = baseKey.OpenSubKey(WeaselIfeoKeyPath + @"\PerfOptions", false))
                {
                    if (perfKey != null)
                    {
                        object val = perfKey.GetValue("CpuPriorityClass");
                        if (val != null && Convert.ToInt32(val) == 6)
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool SetWeaselServerIfeoPriority(bool enabled, Action<string> log)
        {
            try
            {
                if (enabled)
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey perfKey = baseKey.CreateSubKey(WeaselIfeoKeyPath + @"\PerfOptions"))
                    {
                        if (perfKey != null)
                        {
                            perfKey.SetValue("CpuPriorityClass", 6, RegistryValueKind.DWord);
                            if (log != null) log("已启用内核级 IFEO 持久提权 (WeaselServer.exe CpuPriorityClass=AboveNormal)。");
                            return true;
                        }
                    }
                    return false;
                }
                else
                {
                    TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, WeaselIfeoKeyPath);
                    TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, WeaselIfeoKeyPath);
                    if (log != null) log("已移除 WeaselServer.exe 内核级 IFEO 提权设置。");
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("设置 IFEO 持久提权需要管理员权限或写入失败: " + ex.Message);
                return false;
            }
        }

        public static void EnsureWeaselServerRunning(string weaselDir)
        {
            Process[] running = Process.GetProcessesByName("WeaselServer");
            bool hasRunning = running != null && running.Length > 0;
            if (running != null)
            {
                foreach (Process p in running) { try { p.Dispose(); } catch { } }
            }
            if (!hasRunning)
            {
                StartWeasel(weaselDir);
            }
        }

        public static void StartWeasel(string weaselDir)
        {
            string resolved = ResolveWeaselDir(weaselDir, null);
            string serverExe = Path.Combine(resolved, "WeaselServer.exe");
            if (File.Exists(serverExe))
            {
                StartProcessNonElevatedIfPossible(serverExe, "", resolved);
            }
        }

        public static void RegisterCleanUninstall(InstalledState state)
        {
            string resolvedWeasel = ResolveWeaselDir(state.WeaselDir, state.RootDir);
            // Hide duplicate upstream Weasel entry in Settings -> Apps while keeping Weasel\uninstall.exe intact
            RegistryView[] views = new RegistryView[] { RegistryView.Registry32, RegistryView.Registry64 };
            foreach (RegistryView view in views)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey weaselUninst = baseKey.OpenSubKey(WeaselUninstallRegPath, true))
                    {
                        if (weaselUninst != null)
                        {
                            weaselUninst.SetValue("SystemComponent", 1, RegistryValueKind.DWord);
                        }
                    }
                }
                catch { }
            }

            // Clean up legacy uninstall entry so covering upgrades do not leave duplicate Settings -> Apps rows
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, ProductIdentity.LegacyUninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, ProductIdentity.LegacyUninstallRegPath);

            string managerExe = Path.Combine(state.ManagerDir, "RimeManager.exe");
            string serverExe = Path.Combine(resolvedWeasel, "WeaselServer.exe");
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallRegPath))
            {
                if (key != null)
                {
                    key.SetValue("DisplayName", ProductIdentity.SuiteProductDisplayName, RegistryValueKind.String);
                    key.SetValue("DisplayVersion", ProductIdentity.SuiteVersion, RegistryValueKind.String);
                    key.SetValue("Publisher", ProductIdentity.Publisher, RegistryValueKind.String);
                    key.SetValue("URLInfoAbout", ProductIdentity.RepoUrl, RegistryValueKind.String);
                    key.SetValue("HelpLink", ProductIdentity.RepoUrl + "/issues", RegistryValueKind.String);
                    key.SetValue("InstallLocation", state.RootDir, RegistryValueKind.String);
                    key.SetValue("DisplayIcon", File.Exists(managerExe) ? (managerExe + ",0") : serverExe, RegistryValueKind.String);
                    key.SetValue("UninstallString", "\"" + managerExe + "\" --uninstall", RegistryValueKind.String);
                    key.SetValue("QuietUninstallString", "\"" + managerExe + "\" --quiet-uninstall", RegistryValueKind.String);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }
        }

        [DllImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
        private static extern bool TaskGetTokenInformation(
            IntPtr TokenHandle,
            int TokenInformationClass,
            IntPtr TokenInformation,
            int TokenInformationLength,
            out int ReturnLength);

        [StructLayout(LayoutKind.Sequential)]
        private struct TASK_SID_AND_ATTRIBUTES
        {
            public IntPtr Sid;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TASK_TOKEN_USER
        {
            public TASK_SID_AND_ATTRIBUTES User;
        }

        private static string GetCurrentUserSid()
        {
            try
            {
                using (WindowsIdentity wi = WindowsIdentity.GetCurrent())
                {
                    if (wi != null && wi.User != null) return wi.User.Value ?? "";
                }
            }
            catch { }
            return "";
        }

        private static string GetInteractiveDesktopUserSid()
        {
            IntPtr hProc = IntPtr.Zero;
            IntPtr hToken = IntPtr.Zero;
            IntPtr buf = IntPtr.Zero;
            try
            {
                IntPtr shellWnd = GetShellWindow();
                if (shellWnd != IntPtr.Zero)
                {
                    uint shellPid = 0;
                    GetWindowThreadProcessId(shellWnd, out shellPid);
                    if (shellPid != 0)
                    {
                        hProc = OpenProcess(0x1000u /* PROCESS_QUERY_LIMITED_INFORMATION */, false, shellPid);
                        if (hProc != IntPtr.Zero && OpenProcessToken(hProc, 0x0008u /* TOKEN_QUERY */, out hToken))
                        {
                            int needed = 0;
                            TaskGetTokenInformation(hToken, 1 /* TokenUser */, IntPtr.Zero, 0, out needed);
                            if (needed > 0)
                            {
                                buf = Marshal.AllocHGlobal(needed);
                                if (TaskGetTokenInformation(hToken, 1 /* TokenUser */, buf, needed, out needed))
                                {
                                    TASK_TOKEN_USER tu = (TASK_TOKEN_USER)Marshal.PtrToStructure(buf, typeof(TASK_TOKEN_USER));
                                    if (tu.User.Sid != IntPtr.Zero)
                                    {
                                        return new SecurityIdentifier(tu.User.Sid).Value ?? "";
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                if (hToken != IntPtr.Zero) CloseHandle(hToken);
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
            return GetCurrentUserSid();
        }

        public static string BuildUserTaskSddl(string targetUserSid)
        {
            if (string.IsNullOrWhiteSpace(targetUserSid)) return null;
            return "D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;FA;;;" + targetUserSid.Trim() + ")(A;;FR;;;BU)";
        }

        public static string BuildScheduledTaskPrincipalXml(string targetUserSid)
        {
            if (!string.IsNullOrWhiteSpace(targetUserSid))
            {
                return "<Principals><Principal id=\"Author\"><UserId>" +
                    System.Security.SecurityElement.Escape(targetUserSid.Trim()) +
                    "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>";
            }
            return "<Principals><Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>";
        }

        private static int ExtractComErrorCode(Exception ex)
        {
            Exception cur = ex;
            while (cur is TargetInvocationException && cur.InnerException != null)
            {
                cur = cur.InnerException;
            }
            COMException comEx = cur as COMException;
            return comEx != null ? comEx.ErrorCode : 0;
        }

        private static int RunCommandCaptureHidden(string fileName, string arguments, int timeoutMs, string workingDir, out string stdOut, out string stdErr)
        {
            stdOut = "";
            stdErr = "";
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
            {
                psi.WorkingDirectory = workingDir;
            }
            var sbOut = new StringBuilder();
            var sbErr = new StringBuilder();
            using (var proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) { lock (sbOut) { sbOut.AppendLine(e.Data); } }
                };
                proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) { lock (sbErr) { sbErr.AppendLine(e.Data); } }
                };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    return -1;
                }
                proc.WaitForExit();
                lock (sbOut) { stdOut = sbOut.ToString(); }
                lock (sbErr) { stdErr = sbErr.ToString(); }
                return proc.ExitCode;
            }
        }

        public static ScheduledTaskQueryState QueryScheduledTaskState(string taskName)
        {
            if (string.IsNullOrWhiteSpace(taskName)) return ScheduledTaskQueryState.NotFound;

            object service = null;
            object rootFolder = null;
            object task = null;
            bool comAttempted = false;
            try
            {
                Type schedType = Type.GetTypeFromProgID("Schedule.Service");
                if (schedType != null)
                {
                    comAttempted = true;
                    service = Activator.CreateInstance(schedType);
                    schedType.InvokeMember("Connect", BindingFlags.InvokeMethod, null, service, new object[] { null, null, null, null });
                    rootFolder = service.GetType().InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, service, new object[] { "\\" });
                    task = rootFolder.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, rootFolder, new object[] { taskName });
                    object enabledObj = task.GetType().InvokeMember("Enabled", BindingFlags.GetProperty, null, task, null);
                    bool enabled = (enabledObj is bool) ? (bool)enabledObj : true;
                    return enabled ? ScheduledTaskQueryState.Enabled : ScheduledTaskQueryState.Disabled;
                }
            }
            catch (Exception ex)
            {
                int hr = ExtractComErrorCode(ex);
                if (hr == unchecked((int)0x80070002) || hr == unchecked((int)0x80070003))
                {
                    return ScheduledTaskQueryState.NotFound;
                }
                if (hr == unchecked((int)0x80070005))
                {
                    return ScheduledTaskQueryState.AccessDenied;
                }
                comAttempted = false;
            }
            finally
            {
                if (task != null && Marshal.IsComObject(task)) { try { Marshal.FinalReleaseComObject(task); } catch { } }
                if (rootFolder != null && Marshal.IsComObject(rootFolder)) { try { Marshal.FinalReleaseComObject(rootFolder); } catch { } }
                if (service != null && Marshal.IsComObject(service)) { try { Marshal.FinalReleaseComObject(service); } catch { } }
            }

            if (comAttempted)
            {
                return ScheduledTaskQueryState.NotFound;
            }

            try
            {
                string so, se;
                int code = RunCommandCaptureHidden("schtasks.exe", "/Query /TN \"" + taskName + "\"", 8000, Path.GetTempPath(), out so, out se);
                string combined = (so ?? "") + "\n" + (se ?? "");
                if (code == 0)
                {
                    if (combined.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        combined.IndexOf("已禁用", StringComparison.Ordinal) >= 0)
                    {
                        return ScheduledTaskQueryState.Disabled;
                    }
                    return ScheduledTaskQueryState.Enabled;
                }
                if (combined.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    combined.IndexOf("拒绝访问", StringComparison.Ordinal) >= 0)
                {
                    return ScheduledTaskQueryState.AccessDenied;
                }
            }
            catch { }
            return ScheduledTaskQueryState.NotFound;
        }

        private static bool TryRegisterScheduledTaskCom(string taskName, string xml, string sddl, out int hrOut)
        {
            hrOut = 0;
            object service = null;
            object rootFolder = null;
            object registered = null;
            try
            {
                Type schedType = Type.GetTypeFromProgID("Schedule.Service");
                if (schedType == null)
                {
                    hrOut = unchecked((int)0x80040154);
                    return false;
                }
                service = Activator.CreateInstance(schedType);
                schedType.InvokeMember("Connect", BindingFlags.InvokeMethod, null, service, new object[] { null, null, null, null });
                rootFolder = service.GetType().InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, service, new object[] { "\\" });
                object sddlArg = string.IsNullOrEmpty(sddl) ? null : (object)sddl;
                registered = rootFolder.GetType().InvokeMember(
                    "RegisterTask",
                    BindingFlags.InvokeMethod,
                    null,
                    rootFolder,
                    new object[] { taskName, xml, 6 /* TASK_CREATE_OR_UPDATE */, null, null, 3 /* TASK_LOGON_INTERACTIVE_TOKEN */, sddlArg });
                return registered != null;
            }
            catch (Exception ex)
            {
                hrOut = ExtractComErrorCode(ex);
                return false;
            }
            finally
            {
                if (registered != null && Marshal.IsComObject(registered)) { try { Marshal.FinalReleaseComObject(registered); } catch { } }
                if (rootFolder != null && Marshal.IsComObject(rootFolder)) { try { Marshal.FinalReleaseComObject(rootFolder); } catch { } }
                if (service != null && Marshal.IsComObject(service)) { try { Marshal.FinalReleaseComObject(service); } catch { } }
            }
        }

        private static bool TryDeleteScheduledTaskCom(string taskName)
        {
            object service = null;
            object rootFolder = null;
            try
            {
                Type schedType = Type.GetTypeFromProgID("Schedule.Service");
                if (schedType == null) return false;
                service = Activator.CreateInstance(schedType);
                schedType.InvokeMember("Connect", BindingFlags.InvokeMethod, null, service, new object[] { null, null, null, null });
                rootFolder = service.GetType().InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, service, new object[] { "\\" });
                rootFolder.GetType().InvokeMember("DeleteTask", BindingFlags.InvokeMethod, null, rootFolder, new object[] { taskName, 0 });
                return true;
            }
            catch (Exception ex)
            {
                int hr = ExtractComErrorCode(ex);
                if (hr == unchecked((int)0x80070002) || hr == unchecked((int)0x80070003)) return true;
                return false;
            }
            finally
            {
                if (rootFolder != null && Marshal.IsComObject(rootFolder)) { try { Marshal.FinalReleaseComObject(rootFolder); } catch { } }
                if (service != null && Marshal.IsComObject(service)) { try { Marshal.FinalReleaseComObject(service); } catch { } }
            }
        }

        public static bool IsScheduledTaskEnabled(string taskName)
        {
            return QueryScheduledTaskState(taskName) == ScheduledTaskQueryState.Enabled;
        }

        public static string BuildScheduledTaskTriggerXml(bool weekly, string triggerTimeHHmm)
        {
            return BuildScheduledTaskTriggerXml(
                weekly ? "weekly" : "daily",
                0,
                1,
                4,
                string.IsNullOrWhiteSpace(triggerTimeHHmm) ? (weekly ? "12:30" : "21:00") : triggerTimeHHmm);
        }

        public static string BuildScheduledTaskTriggerXml(string freq, int dayOfWeek, int dayOfMonth, int intervalHours, string triggerTimeHHmm)
        {
            string f = (freq ?? "").Trim().ToLowerInvariant();
            if (f == "hourly")
            {
                int safeH = InstalledState.SanitizeSyncIntervalHours(intervalHours);
                return "<CalendarTrigger><StartBoundary>2026-01-01T00:00:00</StartBoundary>" +
                    "<Repetition><Interval>PT" + safeH + "H</Interval><Duration>P1D</Duration><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>" +
                    "<Enabled>true</Enabled><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>";
            }
            if (f == "weekly")
            {
                string t = InstalledState.SanitizeTimeHHmm(triggerTimeHHmm, "12:30");
                string[] dayTags = new string[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
                string dayTag = dayTags[InstalledState.SanitizeDayOfWeek(dayOfWeek)];
                return "<CalendarTrigger><StartBoundary>2026-01-04T" + t + ":00</StartBoundary><Enabled>true</Enabled>" +
                    "<ScheduleByWeek><DaysOfWeek><" + dayTag + " /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>";
            }
            if (f == "monthly")
            {
                string t = InstalledState.SanitizeTimeHHmm(triggerTimeHHmm, "12:30");
                int safeDom = InstalledState.SanitizeDayOfMonth(dayOfMonth);
                return "<CalendarTrigger><StartBoundary>2026-01-01T" + t + ":00</StartBoundary><Enabled>true</Enabled>" +
                    "<ScheduleByMonth><DaysOfMonth><Day>" + safeDom + "</Day></DaysOfMonth>" +
                    "<Months><January /><February /><March /><April /><May /><June /><July /><August /><September /><October /><November /><December /></Months>" +
                    "</ScheduleByMonth></CalendarTrigger>";
            }
            string dailyTime = InstalledState.SanitizeTimeHHmm(triggerTimeHHmm, "21:00");
            return "<CalendarTrigger><StartBoundary>2026-01-01T" + dailyTime + ":00</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>";
        }

        public static bool SetScheduledTask(string taskName, string exePath, string args, bool weekly, bool enabled, Action<string> log)
        {
            return SetScheduledTask(taskName, exePath, args, weekly, enabled, weekly ? "12:30" : "21:00", log);
        }

        public static bool SetScheduledTask(string taskName, string exePath, string args, bool weekly, bool enabled, string triggerTimeHHmm, Action<string> log)
        {
            return SetScheduledTask(taskName, exePath, args, enabled, weekly ? "weekly" : "daily", 0, 1, 4, triggerTimeHHmm, log);
        }

        public static bool SetScheduledTask(string taskName, string exePath, string args, bool enabled, string freq, int dayOfWeek, int dayOfMonth, int intervalHours, string triggerTimeHHmm, Action<string> log)
        {
            if (!enabled)
            {
                if (QueryScheduledTaskState(taskName) == ScheduledTaskQueryState.NotFound)
                {
                    if (log != null) log("计划任务已关闭: " + taskName);
                    return true;
                }
                if (TryDeleteScheduledTaskCom(taskName))
                {
                    if (log != null) log("已关闭计划任务: " + taskName);
                    return true;
                }
                int delCode = RunCommandHidden("schtasks.exe", "/Delete /TN \"" + taskName + "\" /F", 10000, Path.GetTempPath());
                if (log != null)
                {
                    log(delCode == 0
                        ? "已关闭计划任务: " + taskName
                        : "关闭计划任务失败 (" + taskName + ", exit=" + delCode + ")");
                }
                return delCode == 0;
            }

            string triggerXml = BuildScheduledTaskTriggerXml(freq, dayOfWeek, dayOfMonth, intervalHours, triggerTimeHHmm);
            bool isAdmin = IsAdministrator();
            string targetSid = isAdmin ? GetInteractiveDesktopUserSid() : GetCurrentUserSid();
            string principalXml = BuildScheduledTaskPrincipalXml(targetSid);
            string sddl = isAdmin ? BuildUserTaskSddl(targetSid) : null;

            string escapedExe = System.Security.SecurityElement.Escape(exePath);
            string escapedArgs = System.Security.SecurityElement.Escape(args ?? "");
            string escapedWorkDir = System.Security.SecurityElement.Escape(Path.GetDirectoryName(exePath) ?? "");

            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>SongYun Input Suite Automation</Description></RegistrationInfo>\r\n" +
                "  <Triggers>" + triggerXml + "</Triggers>\r\n" +
                "  " + principalXml + "\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>false</Hidden>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + escapedExe + "</Command><Arguments>" + escapedArgs + "</Arguments><WorkingDirectory>" + escapedWorkDir + "</WorkingDirectory></Exec></Actions>\r\n" +
                "</Task>";

            int hr;
            if (TryRegisterScheduledTaskCom(taskName, xml, sddl, out hr))
            {
                if (log != null) log("已启用计划任务: " + taskName);
                return true;
            }
            if (isAdmin && !string.IsNullOrEmpty(sddl) && TryRegisterScheduledTaskCom(taskName, xml, null, out hr))
            {
                if (log != null) log("已启用计划任务（默认安全描述符）: " + taskName);
                return true;
            }

            string tmpXml = Path.Combine(Path.GetTempPath(), taskName + "_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(tmpXml, xml, Encoding.Unicode);
                int code = RunCommandHidden("schtasks.exe", "/Create /TN \"" + taskName + "\" /XML \"" + tmpXml + "\" /F", 15000, Path.GetTempPath());
                if (log != null)
                {
                    log(code == 0
                        ? "已启用计划任务: " + taskName
                        : "计划任务注册失败 (" + taskName + ", hr=0x" + hr.ToString("X8") + ", exit=" + code + ")");
                }
                return code == 0;
            }
            finally
            {
                try { if (File.Exists(tmpXml)) File.Delete(tmpXml); } catch { }
            }
        }

        public static bool ConfigureWindowsDefenderExclusions(string rootDir, bool add, Action<string> log)
        {
            return ConfigureWindowsDefenderExclusions(rootDir, null, add, log);
        }

        public static bool ConfigureWindowsDefenderExclusions(string rootDir, string userDataDir, bool add, Action<string> log)
        {
            try
            {
                if (!IsAdministrator()) return false;
                string cleanRoot = NormalizePathClean(rootDir);
                string cleanUser = NormalizePathClean(userDataDir);
                var paths = new List<string>();
                if (!string.IsNullOrEmpty(cleanRoot) && Path.IsPathRooted(cleanRoot)) paths.Add(cleanRoot);
                if (!string.IsNullOrEmpty(cleanUser) && Path.IsPathRooted(cleanUser) &&
                    !cleanUser.Equals(cleanRoot, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrEmpty(cleanRoot) || !cleanUser.StartsWith(cleanRoot + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    paths.Add(cleanUser);
                }
                if (paths.Count == 0) return false;

                string cmdName = add ? "Add-MpPreference" : "Remove-MpPreference";
                string errAction = add ? "Stop" : "SilentlyContinue";
                var psCmds = new StringBuilder();
                psCmds.Append("$ErrorActionPreference='SilentlyContinue'; ");
                psCmds.Append("$cmd = Get-Command " + cmdName + " -ErrorAction SilentlyContinue; ");
                psCmds.Append("$svc = Get-Service -Name WinDefend -ErrorAction SilentlyContinue; ");
                psCmds.Append("if (-not $cmd -or -not $svc -or $svc.Status -ne 'Running') { exit 2 }; ");
                for (int i = 0; i < paths.Count; i++)
                {
                    string q = paths[i].Replace("'", "''");
                    psCmds.Append(cmdName + " -ExclusionPath '" + q + "' -ErrorAction " + errAction + "; ");
                }
                psCmds.Append(cmdName + " -ExclusionProcess 'WeaselServer.exe' -ErrorAction " + errAction + "; exit 0");

                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psCmds.ToString()));
                int code = RunCommandHidden(
                    "powershell.exe",
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    15000,
                    Path.GetTempPath());
                if (log != null)
                {
                    string summaryPaths = string.Join("、", paths.ToArray());
                    if (code == 0)
                    {
                        log(add
                            ? ("已将 Rime 目录与 WeaselServer.exe 加入 Windows Defender 白名单: " + summaryPaths)
                            : ("已清理 Windows Defender 白名单排除项: " + summaryPaths));
                    }
                    else if (code == 2)
                    {
                        log(add
                            ? "本机 Windows Defender 实时防护未运行，已自动跳过白名单配置。"
                            : "本机 Windows Defender 实时防护未运行，已跳过白名单清理。");
                    }
                    else
                    {
                        log("配置 Windows Defender 白名单未完全生效（可能由策略托管或第三方安全软件接管，已跳过，exit=" + code + "）");
                    }
                }
                return code == 0 || code == 2;
            }
            catch (Exception ex)
            {
                if (log != null) log("Windows Defender 白名单步骤已跳过: " + ex.Message);
                return false;
            }
        }

        public static bool ConfigureSingleDefenderPathExclusion(string dirPath, bool add, Action<string> log)
        {
            try
            {
                if (!IsAdministrator()) return false;
                string cleanDir = NormalizePathClean(dirPath);
                if (string.IsNullOrEmpty(cleanDir) || !Path.IsPathRooted(cleanDir)) return false;
                string cmdName = add ? "Add-MpPreference" : "Remove-MpPreference";
                string errAction = add ? "Stop" : "SilentlyContinue";
                string q = cleanDir.Replace("'", "''");
                string psScript =
                    "$ErrorActionPreference='SilentlyContinue'; " +
                    "$cmd = Get-Command " + cmdName + " -ErrorAction SilentlyContinue; " +
                    "$svc = Get-Service -Name WinDefend -ErrorAction SilentlyContinue; " +
                    "if (-not $cmd -or -not $svc -or $svc.Status -ne 'Running') { exit 2 }; " +
                    cmdName + " -ExclusionPath '" + q + "' -ErrorAction " + errAction + "; exit 0";
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
                int code = RunCommandHidden("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded, 12000, Path.GetTempPath());
                if (code == 0 && log != null)
                {
                    log((add ? "已添加 Windows Defender 数据目录白名单: " : "已移除旧数据目录 Defender 白名单: ") + cleanDir);
                }
                return code == 0 || code == 2;
            }
            catch
            {
                return false;
            }
        }

        public static bool SetLogonWarmupTask(string exePath, bool enabled, Action<string> log)
        {
            if (!enabled)
            {
                if (QueryScheduledTaskState(TaskWarmupName) == ScheduledTaskQueryState.NotFound)
                {
                    if (log != null) log("开机预热任务已关闭: " + TaskWarmupName);
                    return true;
                }
                if (TryDeleteScheduledTaskCom(TaskWarmupName))
                {
                    if (log != null) log("已关闭开机预热任务: " + TaskWarmupName);
                    return true;
                }
                int delCode = RunCommandHidden("schtasks.exe", "/Delete /TN \"" + TaskWarmupName + "\" /F", 10000, Path.GetTempPath());
                if (log != null)
                {
                    log(delCode == 0
                        ? "已关闭开机预热任务: " + TaskWarmupName
                        : "关闭开机预热任务失败 (" + TaskWarmupName + ", exit=" + delCode + ")");
                }
                return delCode == 0;
            }

            bool isAdmin = IsAdministrator();
            string targetSid = isAdmin ? GetInteractiveDesktopUserSid() : GetCurrentUserSid();
            string principalXml = BuildScheduledTaskPrincipalXml(targetSid);
            string sddl = isAdmin ? BuildUserTaskSddl(targetSid) : null;

            string escapedExe = System.Security.SecurityElement.Escape(exePath);
            string escapedWorkDir = System.Security.SecurityElement.Escape(Path.GetDirectoryName(exePath) ?? "");

            string logonRepeatTrigger = "<LogonTrigger><Repetition><Interval>PT4H</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><Enabled>true</Enabled><Delay>PT25S</Delay></LogonTrigger>";
            string logonTrigger = "<LogonTrigger><Enabled>true</Enabled><Delay>PT25S</Delay></LogonTrigger>";
            string wakeTrigger = "<EventTrigger><Enabled>true</Enabled><Subscription>&lt;QueryList&gt;&lt;Query Id=\"0\" Path=\"System\"&gt;&lt;Select Path=\"System\"&gt;*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription><Delay>PT10S</Delay></EventTrigger>";

            string[] triggerCandidates = new string[] { logonRepeatTrigger + wakeTrigger, logonTrigger + wakeTrigger, logonTrigger };
            for (int ti = 0; ti < triggerCandidates.Length; ti++)
            {
                string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <RegistrationInfo><Description>Rime Weasel OneClick Suite Cache Warmup</Description></RegistrationInfo>\r\n" +
                    "  <Triggers>" + triggerCandidates[ti] + "</Triggers>\r\n" +
                    "  " + principalXml + "\r\n" +
                    "  <Settings>\r\n" +
                    "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                    "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                    "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                    "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                    "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                    "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                    "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                    "    <Enabled>true</Enabled>\r\n" +
                    "    <Hidden>true</Hidden>\r\n" +
                    "  </Settings>\r\n" +
                    "  <Actions Context=\"Author\"><Exec><Command>" + escapedExe + "</Command><Arguments>--warmup</Arguments><WorkingDirectory>" + escapedWorkDir + "</WorkingDirectory></Exec></Actions>\r\n" +
                    "</Task>";

                int hr;
                if (TryRegisterScheduledTaskCom(TaskWarmupName, xml, sddl, out hr) ||
                    (isAdmin && !string.IsNullOrEmpty(sddl) && TryRegisterScheduledTaskCom(TaskWarmupName, xml, null, out hr)))
                {
                    if (log != null) log(ti == 0 ? "已启用开机、4小时周期及唤醒预热任务: " + TaskWarmupName : "已启用开机预热任务: " + TaskWarmupName);
                    return true;
                }

                string tmpXml = Path.Combine(Path.GetTempPath(), TaskWarmupName + "_" + Guid.NewGuid().ToString("N") + ".xml");
                try
                {
                    File.WriteAllText(tmpXml, xml, Encoding.Unicode);
                    int code = RunCommandHidden("schtasks.exe", "/Create /TN \"" + TaskWarmupName + "\" /XML \"" + tmpXml + "\" /F", 15000, Path.GetTempPath());
                    if (code == 0)
                    {
                        if (log != null) log(ti == 0 ? "已启用开机、4小时周期及唤醒预热任务: " + TaskWarmupName : "已启用开机预热任务: " + TaskWarmupName);
                        return true;
                    }
                    if (ti == triggerCandidates.Length - 1)
                    {
                        if (log != null) log("开机预热任务注册失败 (" + TaskWarmupName + ", hr=0x" + hr.ToString("X8") + ", exit=" + code + ")");
                        return false;
                    }
                }
                finally
                {
                    try { if (File.Exists(tmpXml)) File.Delete(tmpXml); } catch { }
                }
            }
            return false;
        }

        public static void WarmupRimeCache(InstalledState state, Action<string> log, out double totalMB, out double elapsedSec)
        {
            totalMB = 0;
            elapsedSec = 0;
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir)) return;

            var files = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> addFile = delegate(string p)
            {
                if (!string.IsNullOrEmpty(p) && seen.Add(p)) files.Add(p);
            };

            string dictBase = InstalledState.SanitizeDictScale(state.DictScale) == "slim" ? "rime_ice_slim" : "rime_ice";
            if (state.GrammarEnabled)
            {
                addFile(Path.Combine(state.UserDataDir, "wanxiang-lts-zh-hans.gram"));
            }

            string buildDir = Path.Combine(state.UserDataDir, "build");
            addFile(Path.Combine(buildDir, dictBase + ".table.bin"));
            addFile(Path.Combine(buildDir, dictBase + ".prism.bin"));
            addFile(Path.Combine(buildDir, "melt_eng.table.bin"));
            addFile(Path.Combine(buildDir, "melt_eng.prism.bin"));
            try
            {
                if (Directory.Exists(buildDir))
                {
                    string[] yamls = Directory.GetFiles(buildDir, "*.yaml");
                    for (int i = 0; i < yamls.Length; i++) addFile(yamls[i]);
                }
            }
            catch { }

            string userDbDir = Path.Combine(state.UserDataDir, "rime_ice.userdb");
            try
            {
                if (Directory.Exists(userDbDir))
                {
                    string[] ldbs = Directory.GetFiles(userDbDir, "*.ldb");
                    for (int i = 0; i < ldbs.Length; i++) addFile(ldbs[i]);
                    string[] ssts = Directory.GetFiles(userDbDir, "*.sst");
                    for (int i = 0; i < ssts.Length; i++) addFile(ssts[i]);
                }
            }
            catch { }

            if (state.EmojiEnabled || state.TraditionalizeEnabled)
            {
                string openccDir = Path.Combine(state.UserDataDir, "opencc");
                try
                {
                    if (Directory.Exists(openccDir))
                    {
                        string[] occ = Directory.GetFiles(openccDir);
                        for (int i = 0; i < occ.Length; i++) addFile(occ[i]);
                    }
                }
                catch { }
            }

            var sw = Stopwatch.StartNew();
            long totalBytes = 0;
            const int BufSize = 4 * 1024 * 1024;
            byte[] buf = new byte[BufSize];

            bool bgIoEnabled = false;
            try
            {
                bgIoEnabled = SetPriorityClass(GetCurrentProcess(), PROCESS_MODE_BACKGROUND_BEGIN);
                foreach (string path in files)
                {
                    try
                    {
                        if (!File.Exists(path)) continue;
                        using (var fs = new FileStream(
                            path,
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.ReadWrite | FileShare.Delete,
                            BufSize,
                            FileOptions.SequentialScan))
                        {
                            int n;
                            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                            {
                                totalBytes += n;
                            }
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                if (bgIoEnabled)
                {
                    try { SetPriorityClass(GetCurrentProcess(), PROCESS_MODE_BACKGROUND_END); } catch { }
                }
            }

            sw.Stop();
            totalMB = totalBytes / 1048576.0;
            elapsedSec = sw.Elapsed.TotalSeconds;
            if (log != null)
            {
                log(string.Format("已预热模型与词库至系统内存缓存：{0:F1} MB / {1} 个文件（耗时 {2:F2}s）", totalMB, files.Count, elapsedSec));
            }
        }

        public static int BoostWeaselServerPriority(Action<string> log)
        {
            int boosted = 0;
            Process[] procs = Process.GetProcessesByName("WeaselServer");
            if (procs != null)
            {
                foreach (Process p in procs)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            if (p.PriorityClass != ProcessPriorityClass.AboveNormal)
                            {
                                p.PriorityClass = ProcessPriorityClass.AboveNormal;
                            }
                            boosted++;
                        }
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            if (log != null)
            {
                log(boosted > 0
                    ? "已将 WeaselServer.exe 优先级设为「高于标准」(AboveNormal)。"
                    : "暂未检测到运行中的 WeaselServer.exe，将在服务启动后生效。");
            }
            return boosted;
        }

        public static string DetectDriveMediaHint(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return "Unknown";
                string full = Path.GetFullPath(path);
                if (full.Length < 2 || full[1] != ':' || !char.IsLetter(full[0])) return "Unknown";
                string vol = @"\\.\" + char.ToUpperInvariant(full[0]) + ":";

                IntPtr invalid = new IntPtr(-1);
                IntPtr h = CreateFileW(vol, 0u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
                if (h == IntPtr.Zero || h == invalid) return "Unknown";
                try
                {
                    byte[] query = new byte[12];
                    query[0] = 7; // StorageDeviceSeekPenaltyProperty
                    byte[] outBuf = new byte[16];
                    uint returned;
                    bool ok = DeviceIoControl(h, 0x002D1400u, query, query.Length, outBuf, outBuf.Length, out returned, IntPtr.Zero);
                    if (ok && returned >= 12)
                    {
                        return outBuf[8] != 0 ? "HDD" : "SSD";
                    }
                }
                finally
                {
                    CloseHandle(h);
                }
            }
            catch { }
            return "Unknown";
        }

        public static bool ManageNativeImage(string exePath, bool install, Action<string> log)
        {
            try
            {
                if (!IsAdministrator() || string.IsNullOrWhiteSpace(exePath)) return false;
                if (install && !File.Exists(exePath)) return false;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string ngen64 = Path.Combine(winDir, @"Microsoft.NET\Framework64\v4.0.30319\ngen.exe");
                string ngen32 = Path.Combine(winDir, @"Microsoft.NET\Framework\v4.0.30319\ngen.exe");
                string ngen = File.Exists(ngen64) ? ngen64 : (File.Exists(ngen32) ? ngen32 : "");
                if (string.IsNullOrEmpty(ngen)) return false;

                string args = (install ? "install \"" : "uninstall \"") + exePath + "\" /nologo";
                int code = RunCommandHidden(ngen, args, 25000);
                if (code == 0 && log != null)
                {
                    log(install ? "已生成配置中心 .NET 原生加速映像（NGen）。" : "已清理配置中心 .NET 原生加速映像（NGen）。");
                }
                return code == 0;
            }
            catch
            {
                return false;
            }
        }

        public static void ExecuteCleanUninstall(InstalledState state, bool backupToDesktop, Action<string> log)
        {
            ExecuteCleanUninstall(state, backupToDesktop, true, log);
        }

        public static void ExecuteCleanUninstall(InstalledState state, bool backupToDesktop, bool scheduleSelfDelete, Action<string> log)
        {
            if (log == null) log = delegate { };

            string actualWeaselDir = ResolveWeaselDir(state.WeaselDir, state.RootDir);

            // 1. Gracefully exit companion tray/pet & other RimeManager instances and Weasel processes FIRST so tray icon vanishes & LevelDB (.userdb) flushes cleanly
            SignalNamedEvent(CompanionExitEventName);
            Thread.Sleep(350);
            StopProcessesByName(new string[] { "RimeCompanion", "RimeManager" }, Process.GetCurrentProcess().Id);
            ManageNativeImage(Path.Combine(state.ManagerDir ?? "", "RimeManager.exe"), false, log);
            StopWeasel(actualWeaselDir, log);

            // 2. Optional Desktop backup of user customizations & userdb (never deletes SyncDir)
            if (backupToDesktop && Directory.Exists(state.UserDataDir))
            {
                try
                {
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string backupDir = Path.Combine(desktop, "Rime词库备份_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                    Directory.CreateDirectory(backupDir);

                    foreach (string f in Directory.GetFiles(state.UserDataDir, "*.custom.yaml"))
                    {
                        File.Copy(f, Path.Combine(backupDir, Path.GetFileName(f)), true);
                    }
                    string[] extras = new string[] { "custom_phrase.txt", "installation.yaml", "user.yaml" };
                    foreach (string ex in extras)
                    {
                        string src = Path.Combine(state.UserDataDir, ex);
                        if (File.Exists(src)) File.Copy(src, Path.Combine(backupDir, ex), true);
                    }
                    foreach (string d in Directory.GetDirectories(state.UserDataDir, "*.userdb"))
                    {
                        CopyDirectoryRecursive(d, Path.Combine(backupDir, Path.GetFileName(d)));
                    }
                    log("已将个人配置与用户词库备份到桌面: " + backupDir);
                }
                catch (Exception ex)
                {
                    log("备份个人词库时出现警告: " + ex.Message);
                }
            }

            // 3. Remove Scheduled Tasks
            RunCommandHidden("schtasks.exe", "/Delete /TN \"" + TaskAutoUpdateName + "\" /F", 8000, Path.GetTempPath());
            RunCommandHidden("schtasks.exe", "/Delete /TN \"" + TaskAutoSyncName + "\" /F", 8000, Path.GetTempPath());
            RunCommandHidden("schtasks.exe", "/Delete /TN \"" + TaskWarmupName + "\" /F", 8000, Path.GetTempPath());
            ConfigureWindowsDefenderExclusions(state.RootDir, state.UserDataDir, false, log);
            log("已移除自动更新、自动同步与开机预热计划任务。");

            // 4. Run Weasel official uninstaller synchronously (/S _?=...) to cleanly unregister Windows TSF IME
            string weaselUninst = Path.Combine(actualWeaselDir, "uninstall.exe");
            string weaselSetup = Path.Combine(actualWeaselDir, "WeaselSetup.exe");
            if (File.Exists(weaselUninst))
            {
                log("正在调用小狼毫官方卸载器注销 Windows TSF 输入法服务...");
                // NSIS _?= runs uninstaller synchronously without async temp copy; must be last param without quotes
                RunCommandHidden(weaselUninst, "/S _?=" + actualWeaselDir, 45000, Path.GetTempPath());
                Thread.Sleep(800);
                StopWeasel(actualWeaselDir, null);
            }
            else if (File.Exists(weaselSetup))
            {
                log("正在通过 WeaselSetup.exe /u 注销 Windows TSF 输入法服务...");
                RunCommandHidden(weaselSetup, "/u", 20000, Path.GetTempPath());
            }

            // 5. Remove Start Menu folders
            string[] smRoots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs)
            };
            string[] smNames = new string[] { ProductIdentity.StartMenuFolderZh, "小狼毫输入法", "小狼毫輸入法", "Weasel" };
            foreach (string r in smRoots)
            {
                if (string.IsNullOrEmpty(r)) continue;
                foreach (string n in smNames)
                {
                    string dir = Path.Combine(r, n);
                    DeleteDirectoryForce(dir);
                }
            }
            log("已清理开始菜单快捷方式。");

            // 6. Clean registry keys (HKCU, HKLM 32-bit & 64-bit, Run, Uninstall)
            TryDeleteRegTree(Registry.CurrentUser, @"Software\Rime");
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Rime");
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Rime");
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, UninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, UninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, ProductIdentity.LegacyUninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, ProductIdentity.LegacyUninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, WeaselUninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, WeaselUninstallRegPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry32, WeaselIfeoKeyPath);
            TryDeleteRegTreeView(RegistryHive.LocalMachine, RegistryView.Registry64, WeaselIfeoKeyPath);
            foreach (RegistryView view in new RegistryView[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey run = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        if (run != null) run.DeleteValue("WeaselServer", false);
                    }
                }
                catch { }
            }
            try
            {
                using (RegistryKey runCu = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runCu != null)
                    {
                        runCu.DeleteValue("WeaselServer", false);
                        runCu.DeleteValue(CompanionRunValueName, false);
                    }
                }
            }
            catch { }
            log("已清理注册表残留项。");

            // 7. Delete WeaselDir & UserDataDir (NEVER touch external cloud SyncDir)
            DeleteDirectoryForce(actualWeaselDir);
            DeleteDirectoryForce(state.WeaselDir);
            string weaselBaseDir = Path.Combine(state.RootDir, "Weasel");
            DeleteDirectoryForce(weaselBaseDir);
            DeleteDirectoryForce(state.UserDataDir);

            // If any TSF IME DLLs (e.g. weaselx64.dll) remain locked by Explorer/apps, schedule reboot deletion
            int pendingRebootCount = 0;
            pendingRebootCount += ScheduleRebootDeleteRecursive(actualWeaselDir);
            pendingRebootCount += ScheduleRebootDeleteRecursive(weaselBaseDir);
            pendingRebootCount += ScheduleRebootDeleteRecursive(state.UserDataDir);
            if (pendingRebootCount > 0 && !string.IsNullOrWhiteSpace(state.RootDir) && Directory.Exists(state.RootDir))
            {
                try { MoveFileEx(state.RootDir.TrimEnd('\\'), null, 0x00000004u); } catch { }
                log("已清理本地程序与数据目录（有 " + pendingRebootCount + " 个正在被系统占用的输入法 DLL/目录已登记在下次重启时自动清除；外部云同步目录未触动）。");
            }
            else
            {
                log("已删除小狼毫程序目录与本地用户数据目录（外部云同步目录保持原样未删）。");
            }

            // Clean temporary weasel logs (both legacy files and rime.weasel log directory)
            try
            {
                string tempRoot = Path.GetTempPath();
                foreach (string f in Directory.GetFiles(tempRoot, "weasel*"))
                {
                    try { File.Delete(f); } catch { }
                }
                string rimeLogDir = Path.Combine(tempRoot, "rime.weasel");
                DeleteDirectoryForce(rimeLogDir);
            }
            catch { }

            RefreshShellIcons();

            // 8. Schedule self-deletion only when requested (dialog callers invoke ScheduleSelfCleanup after closing)
            if (scheduleSelfDelete)
            {
                ScheduleSelfCleanup(state.ManagerDir, state.RootDir, log);
            }
        }

        private static int ScheduleRebootDeleteRecursive(string dirPath)
        {
            if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return 0;
            const uint MOVEFILE_DELAY_UNTIL_REBOOT = 0x00000004u;
            int count = 0;
            try
            {
                foreach (string file in Directory.GetFiles(dirPath))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch
                    {
                        if (MoveFileEx(file, null, MOVEFILE_DELAY_UNTIL_REBOOT)) count++;
                    }
                }
                foreach (string sub in Directory.GetDirectories(dirPath))
                {
                    count += ScheduleRebootDeleteRecursive(sub);
                }
                try
                {
                    Directory.Delete(dirPath, false);
                }
                catch
                {
                    if (MoveFileEx(dirPath, null, MOVEFILE_DELAY_UNTIL_REBOOT)) count++;
                }
            }
            catch { }
            return count;
        }

        public static void ScheduleSelfCleanup(string managerDir, string rootDir, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(managerDir)) return;
            try
            {
                string safeMgr = managerDir.TrimEnd('\\');
                string safeRoot = (rootDir ?? "").TrimEnd('\\');
                string safeWeasel = string.IsNullOrEmpty(safeRoot) ? "" : Path.Combine(safeRoot, "Weasel");
                string batPath = Path.Combine(Path.GetTempPath(), "rime-cleanup-" + Guid.NewGuid().ToString("N") + ".cmd");

                // Escape '%' for batch script literal paths while keeping quotes safe for spaces, (), &
                string escMgr = safeMgr.Replace("%", "%%");
                string escRoot = safeRoot.Replace("%", "%%");
                string escWeasel = safeWeasel.Replace("%", "%%");

                var sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine("setlocal DisableDelayedExpansion");
                sb.AppendLine("for /L %%i in (1,1,15) do (");
                sb.AppendLine("  if exist \"" + escMgr + "\" (");
                sb.AppendLine("    rd /s /q \"" + escMgr + "\" >nul 2>&1");
                sb.AppendLine("    if exist \"" + escMgr + "\" ping 127.0.0.1 -n 2 >nul");
                sb.AppendLine("  )");
                sb.AppendLine(")");
                if (!string.IsNullOrEmpty(escWeasel))
                {
                    sb.AppendLine("if exist \"" + escWeasel + "\" rd \"" + escWeasel + "\" >nul 2>&1");
                }
                if (!string.IsNullOrEmpty(escRoot))
                {
                    sb.AppendLine("if exist \"" + escRoot + "\" rd \"" + escRoot + "\" >nul 2>&1");
                }
                sb.AppendLine("(goto) 2>nul & del /f /q \"%~f0\"");

                File.WriteAllText(batPath, sb.ToString(), new UTF8Encoding(false));

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c \"" + batPath + "\"",
                    WorkingDirectory = Path.GetTempPath(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
                if (log != null) log("已安排删除管理中心目录: " + managerDir);
            }
            catch (Exception ex)
            {
                if (log != null) log("清理管理目录时提示: " + ex.Message);
            }
        }

        public static bool MigrateUserDataDirectory(
            InstalledState state,
            string statePath,
            string targetUserDataDir,
            bool deleteOldAfterSuccess,
            Action<int, string> progress,
            Action<string> log,
            out string error)
        {
            error = "";
            if (progress == null) progress = delegate { };
            if (log == null) log = delegate { };
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir))
            {
                error = "当前安装状态无效，缺少原词库数据目录信息。";
                return false;
            }

            string oldDir = NormalizePathClean(state.UserDataDir);
            if (!Directory.Exists(oldDir))
            {
                error = "原词库数据目录不存在：" + oldDir;
                return false;
            }

            string normTarget;
            if (!ValidateUserDataDir(targetUserDataDir, state.RootDir, state.SyncDir, out normTarget, out error))
            {
                return false;
            }
            if (PathsOverlap(normTarget, oldDir))
            {
                error = "目标目录不能与当前词库目录相同或互相嵌套。";
                return false;
            }
            if (Directory.Exists(normTarget) && Directory.GetFileSystemEntries(normTarget).Length > 0)
            {
                error = "目标目录非空，请选择空文件夹或新建子目录以避免覆盖无关文件。";
                return false;
            }

            progress(4, "正在统计原词库数据体积并检查磁盘空间...");
            int srcFiles;
            long srcBytes;
            MeasureDirectoryStats(oldDir, out srcFiles, out srcBytes);
            try
            {
                var drive = new DriveInfo(normTarget.Substring(0, 3));
                long needBytes = srcBytes + 64L * 1024 * 1024;
                if (drive.AvailableFreeSpace < needBytes)
                {
                    error = string.Format("目标磁盘 {0} 可用空间不足（需要至少 {1:F1} MB，可用 {2:F1} MB）。",
                        drive.Name, needBytes / 1048576.0, drive.AvailableFreeSpace / 1048576.0);
                    return false;
                }
            }
            catch { }

            log(string.Format("准备迁移 UserData（共 {0} 个文件，{1:F1} MB）：{2} -> {3}",
                srcFiles, srcBytes / 1048576.0, oldDir, normTarget));

            bool targetExisted = Directory.Exists(normTarget);
            bool weaselStopped = false;
            bool switchedPointers = false;
            string actualWeaselDir = ResolveWeaselDir(state.WeaselDir, state.RootDir);
            string weaselSetup = Path.Combine(actualWeaselDir, "WeaselSetup.exe");

            try
            {
                progress(10, "正在停止小狼毫服务以确保用户词库安全落盘...");
                StopWeasel(actualWeaselDir, log);
                weaselStopped = true;

                string[] allDirs = Directory.GetDirectories(oldDir, "*", SearchOption.AllDirectories);
                string[] allFiles = Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories);
                srcFiles = allFiles.Length;
                long exactTotalBytes = 0;
                for (int i = 0; i < allFiles.Length; i++)
                {
                    exactTotalBytes += new FileInfo(allFiles[i]).Length;
                }

                Directory.CreateDirectory(normTarget);
                for (int d = 0; d < allDirs.Length; d++)
                {
                    string relD = allDirs[d].Substring(oldDir.Length).TrimStart('\\', '/');
                    if (!string.IsNullOrEmpty(relD))
                    {
                        Directory.CreateDirectory(Path.Combine(normTarget, relD));
                    }
                }

                long copiedBytes = 0;
                for (int i = 0; i < allFiles.Length; i++)
                {
                    string srcFile = allFiles[i];
                    string relFile = srcFile.Substring(oldDir.Length).TrimStart('\\', '/');
                    string dstFile = Path.Combine(normTarget, relFile);
                    string dstParent = Path.GetDirectoryName(dstFile);
                    if (!string.IsNullOrEmpty(dstParent) && !Directory.Exists(dstParent))
                    {
                        Directory.CreateDirectory(dstParent);
                    }
                    File.Copy(srcFile, dstFile, true);
                    copiedBytes += new FileInfo(srcFile).Length;
                    if (i % 12 == 0 || i == allFiles.Length - 1)
                    {
                        int pct = exactTotalBytes > 0
                            ? (15 + (int)(48.0 * copiedBytes / exactTotalBytes))
                            : (15 + (int)(48.0 * (i + 1) / Math.Max(1, allFiles.Length)));
                        progress(Math.Min(63, pct), string.Format("正在复制词库与模型文件... {0}/{1} ({2:F1}/{3:F1} MB)",
                            i + 1, allFiles.Length, copiedBytes / 1048576.0, exactTotalBytes / 1048576.0));
                    }
                }

                progress(66, "正在逐文件核验迁移完整性...");
                long verifiedBytes = 0;
                for (int i = 0; i < allFiles.Length; i++)
                {
                    string srcFile = allFiles[i];
                    string relFile = srcFile.Substring(oldDir.Length).TrimStart('\\', '/');
                    string dstFile = Path.Combine(normTarget, relFile);
                    if (!File.Exists(dstFile))
                    {
                        throw new IOException("目标文件缺失：" + relFile);
                    }
                    long sLen = new FileInfo(srcFile).Length;
                    long dLen = new FileInfo(dstFile).Length;
                    if (sLen != dLen)
                    {
                        throw new IOException(string.Format("文件长度不一致 ({0}: 原 {1} B, 新 {2} B)", relFile, sLen, dLen));
                    }
                    verifiedBytes += dLen;
                }
                if (verifiedBytes != exactTotalBytes)
                {
                    throw new IOException("总字节校验不一致。");
                }
                log(string.Format("迁移文件校验通过：{0} 个文件，{1:F1} MB 完整无损。", allFiles.Length, verifiedBytes / 1048576.0));

                progress(74, "正在配置目录权限与系统注册表指针...");
                if (IsAdministrator())
                {
                    GrantUserWritePermissions(normTarget, log);
                }

                if (File.Exists(weaselSetup))
                {
                    RunCommandHidden(weaselSetup, "/userdir:" + normTarget, 15000, actualWeaselDir);
                }
                SetRimeUserDirRegistry(normTarget);
                state.UserDataDir = normTarget;
                if (!string.IsNullOrWhiteSpace(statePath))
                {
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);
                }
                switchedPointers = true;

                if (IsCustomSplitUserData(state.RootDir, normTarget))
                {
                    ConfigureSingleDefenderPathExclusion(normTarget, true, log);
                }
                if (IsCustomSplitUserData(state.RootDir, oldDir))
                {
                    ConfigureSingleDefenderPathExclusion(oldDir, false, log);
                }
                SignalNamedEvent(CompanionReloadEventName);

                progress(84, "正在新目录部署编译并重启小狼毫服务...");
                bool deployed = DeployWeasel(actualWeaselDir, state.RootDir, state.HighPriorityServer, log);
                if (!deployed)
                {
                    throw new InvalidOperationException("新数据目录部署编译失败，已触发自动安全回滚。");
                }
                RestartWeaselServer(actualWeaselDir, state.RootDir, state.HighPriorityServer, log);
                if (state.WarmupCache)
                {
                    double mb, sec;
                    WarmupRimeCache(state, log, out mb, out sec);
                }
                VerifyGrammarDeploymentState(state, log);
                weaselStopped = false;

                if (deleteOldAfterSuccess)
                {
                    progress(95, "正在清理原词库数据目录...");
                    DeleteDirectoryForce(oldDir);
                    if (Directory.Exists(oldDir))
                    {
                        log("提示：原目录部分文件仍被其他进程占用，可稍后手动清理：" + oldDir);
                    }
                    else
                    {
                        log("已清理原词库数据目录：" + oldDir);
                    }
                }
                else
                {
                    log("已按设置保留原词库数据目录作为备份：" + oldDir);
                }

                progress(100, "词库数据目录迁移完成");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                log("迁移过程异常：" + ex.Message);

                if (switchedPointers)
                {
                    try
                    {
                        log("正在恢复原目录注册表与配置状态...");
                        if (File.Exists(weaselSetup))
                        {
                            RunCommandHidden(weaselSetup, "/userdir:" + oldDir, 15000, actualWeaselDir);
                        }
                        SetRimeUserDirRegistry(oldDir);
                        state.UserDataDir = oldDir;
                        if (!string.IsNullOrWhiteSpace(statePath))
                        {
                            JsonHelper.SaveStatePreservingCompanion(statePath, state);
                        }
                        if (IsCustomSplitUserData(state.RootDir, oldDir))
                        {
                            ConfigureSingleDefenderPathExclusion(oldDir, true, null);
                        }
                        if (IsCustomSplitUserData(state.RootDir, normTarget))
                        {
                            ConfigureSingleDefenderPathExclusion(normTarget, false, null);
                        }
                        SignalNamedEvent(CompanionReloadEventName);
                    }
                    catch { }
                }

                if (!targetExisted && Directory.Exists(normTarget))
                {
                    try { DeleteDirectoryForce(normTarget); } catch { }
                }

                if (weaselStopped || switchedPointers)
                {
                    try { RestartWeaselServer(actualWeaselDir, state.RootDir, state.HighPriorityServer, log); } catch { }
                }
                return false;
            }
        }

        private static void CopyDirectoryRecursive(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
            }
        }

        private static void DeleteDirectoryForce(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            try
            {
                foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                }
                Directory.Delete(path, true);
            }
            catch
            {
                RunCommandHidden("cmd.exe", "/c rd /s /q \"" + path + "\"", 15000, Path.GetTempPath());
            }
        }

        private static void TryDeleteRegTree(RegistryKey hive, string subKey)
        {
            try { hive.DeleteSubKeyTree(subKey, false); } catch { }
        }

        private static void TryDeleteRegTreeView(RegistryHive hive, RegistryView view, string subKey)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                {
                    baseKey.DeleteSubKeyTree(subKey, false);
                }
            }
            catch { }
        }

        public static string ReadRegistryRimeUserDir()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Rime\Weasel", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("RimeUserDir");
                        if (val != null)
                        {
                            return ExpandUserPath(val.ToString());
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        public static string ExtractRootDirFromManagerCommand(string cmdLine)
        {
            if (string.IsNullOrWhiteSpace(cmdLine)) return "";
            string s = cmdLine.Trim();
            string exePath = "";
            if (s[0] == '"')
            {
                int closeIdx = s.IndexOf('"', 1);
                if (closeIdx > 1)
                {
                    exePath = s.Substring(1, closeIdx - 1);
                }
            }
            else
            {
                int searchStart = 0;
                while (searchStart < s.Length)
                {
                    int exeIdx = s.IndexOf(".exe", searchStart, StringComparison.OrdinalIgnoreCase);
                    if (exeIdx < 0) break;
                    int endPos = exeIdx + 4;
                    if (endPos == s.Length || char.IsWhiteSpace(s[endPos]))
                    {
                        exePath = s.Substring(0, endPos);
                        break;
                    }
                    searchStart = endPos;
                }
                if (string.IsNullOrEmpty(exePath))
                {
                    exePath = s;
                }
            }

            string cleanExe = NormalizePathClean(exePath);
            if (string.IsNullOrEmpty(cleanExe) || !Path.IsPathRooted(cleanExe)) return "";
            string mgrDir = Path.GetDirectoryName(cleanExe);
            if (string.IsNullOrEmpty(mgrDir)) return "";
            string mgrLeaf = Path.GetFileName(mgrDir.TrimEnd('\\', '/'));
            if (!string.Equals(mgrLeaf, "Manager", StringComparison.OrdinalIgnoreCase)) return "";
            string root = Path.GetDirectoryName(mgrDir.TrimEnd('\\', '/'));
            return NormalizePathClean(root);
        }

        public static string DeriveSongYunRootFromWeaselPath(string weaselPath)
        {
            string clean = NormalizePathClean(weaselPath);
            if (string.IsNullOrEmpty(clean) || !Path.IsPathRooted(clean)) return "";
            string leaf = Path.GetFileName(clean);
            if (string.IsNullOrEmpty(leaf)) return "";
            if (leaf.StartsWith("weasel-", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(clean);
                if (string.IsNullOrEmpty(parent)) return "";
                string parentLeaf = Path.GetFileName(parent.TrimEnd('\\', '/'));
                if (!string.Equals(parentLeaf, "Weasel", StringComparison.OrdinalIgnoreCase)) return "";
                return NormalizePathClean(Path.GetDirectoryName(parent.TrimEnd('\\', '/')));
            }
            if (string.Equals(leaf, "Weasel", StringComparison.OrdinalIgnoreCase))
            {
                return NormalizePathClean(Path.GetDirectoryName(clean));
            }
            return "";
        }

        public static bool TryBuildSongYunInstallFromRoot(string candidateRoot, string source, out ExistingInstallationInfo info)
        {
            info = null;
            string root = NormalizePathClean(candidateRoot);
            if (string.IsNullOrEmpty(root) || !Path.IsPathRooted(root) || root.Length <= 2) return false;
            try
            {
                if (!Directory.Exists(root)) return false;
                string mgrDir = Path.Combine(root, "Manager");
                if (!Directory.Exists(mgrDir)) return false;
                string statePath = Path.Combine(mgrDir, "state.json");
                string mgrExe = Path.Combine(mgrDir, "RimeManager.exe");
                bool hasState = File.Exists(statePath);
                bool hasMgrExe = File.Exists(mgrExe);
                if (!hasState && !hasMgrExe) return false;

                InstalledState loaded = hasState ? JsonHelper.LoadState(statePath) : null;
                string userDataDir = (loaded != null && !string.IsNullOrWhiteSpace(loaded.UserDataDir))
                    ? NormalizePathClean(loaded.UserDataDir)
                    : "";
                if (string.IsNullOrEmpty(userDataDir))
                {
                    string regUser = NormalizePathClean(ReadRegistryRimeUserDir());
                    if (!string.IsNullOrEmpty(regUser) && Path.IsPathRooted(regUser) && Directory.Exists(regUser))
                    {
                        userDataDir = regUser;
                    }
                    else
                    {
                        userDataDir = Path.Combine(root, "UserData");
                    }
                }

                info = new ExistingInstallationInfo
                {
                    RootDir = root,
                    UserDataDir = userDataDir,
                    HasSplitUserData = IsCustomSplitUserData(root, userDataDir),
                    Source = source ?? "",
                    LoadedState = loaded
                };
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static ExistingInstallationInfo DetectExistingSongYunInstallation()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Func<string, string, ExistingInstallationInfo> tryProbe = delegate(string candidateRoot, string source)
            {
                string norm = NormalizePathClean(candidateRoot);
                if (string.IsNullOrEmpty(norm) || !seen.Add(norm)) return null;
                ExistingInstallationInfo found;
                return TryBuildSongYunInstallFromRoot(norm, source, out found) ? found : null;
            };

            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            string[] uninstKeys = new string[] { UninstallRegPath, ProductIdentity.LegacyUninstallRegPath };
            string[] uninstSources = new string[] { "uninstall_reg", "legacy_uninstall_reg" };

            for (int ki = 0; ki < uninstKeys.Length; ki++)
            {
                for (int vi = 0; vi < views.Length; vi++)
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, views[vi]))
                        using (RegistryKey sub = baseKey.OpenSubKey(uninstKeys[ki], false))
                        {
                            if (sub == null) continue;
                            object locObj = sub.GetValue("InstallLocation");
                            if (locObj != null)
                            {
                                ExistingInstallationInfo hit = tryProbe(locObj.ToString(), uninstSources[ki]);
                                if (hit != null) return hit;
                            }
                            object uninstObj = sub.GetValue("UninstallString");
                            if (uninstObj != null)
                            {
                                string cmdRoot = ExtractRootDirFromManagerCommand(uninstObj.ToString());
                                ExistingInstallationInfo hit = tryProbe(cmdRoot, uninstSources[ki]);
                                if (hit != null) return hit;
                            }
                        }
                    }
                    catch { }
                }
            }

            try
            {
                using (RegistryKey runCu = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (runCu != null)
                    {
                        object runObj = runCu.GetValue(CompanionRunValueName);
                        if (runObj != null)
                        {
                            string runRoot = ExtractRootDirFromManagerCommand(runObj.ToString());
                            ExistingInstallationInfo hit = tryProbe(runRoot, "companion_run_reg");
                            if (hit != null) return hit;
                        }
                    }
                }
            }
            catch { }

            for (int vi = 0; vi < views.Length; vi++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, views[vi]))
                    using (RegistryKey sub = baseKey.OpenSubKey(@"SOFTWARE\Rime\Weasel", false))
                    {
                        if (sub == null) continue;
                        string[] weaselVals = new string[] { "InstallDir", "WeaselRoot" };
                        for (int wi = 0; wi < weaselVals.Length; wi++)
                        {
                            object wObj = sub.GetValue(weaselVals[wi]);
                            if (wObj != null)
                            {
                                string wRoot = DeriveSongYunRootFromWeaselPath(wObj.ToString());
                                ExistingInstallationInfo hit = tryProbe(wRoot, "weasel_reg");
                                if (hit != null) return hit;
                            }
                        }
                    }
                }
                catch { }
            }

            string[] procNames = new string[] { "RimeManager", "RimeCompanion" };
            for (int pi = 0; pi < procNames.Length; pi++)
            {
                Process[] procs = null;
                try { procs = Process.GetProcessesByName(procNames[pi]); } catch { }
                if (procs == null) continue;
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        string exe = procs[i].MainModule != null ? procs[i].MainModule.FileName : "";
                        string pRoot = ExtractRootDirFromManagerCommand(exe);
                        ExistingInstallationInfo hit = tryProbe(pRoot, "running_process");
                        if (hit != null) return hit;
                    }
                    catch { }
                    finally
                    {
                        try { procs[i].Dispose(); } catch { }
                    }
                }
            }

            string[] defaultRoots = new string[]
            {
                GetDefaultInstallRoot(),
                @"D:\Program Files\Rime",
                @"C:\Program Files\Rime"
            };
            for (int di = 0; di < defaultRoots.Length; di++)
            {
                ExistingInstallationInfo hit = tryProbe(defaultRoots[di], "default_root");
                if (hit != null) return hit;
            }

            return null;
        }
    }
}
