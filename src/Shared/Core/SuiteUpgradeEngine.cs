// Shared in-place suite upgrade engine supporting both 0-UAC self-updater and elevated SetupStub paths.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace RimeWeaselSuite
{
    public static class SuiteUpgradeEngine
    {
        public static bool CanWriteDirectoryNoElevation(string dirPath)
        {
            if (string.IsNullOrWhiteSpace(dirPath)) return false;
            try
            {
                if (!Directory.Exists(dirPath)) return false;
                string probePath = Path.Combine(dirPath, ".songyun-write-probe-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var fs = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0x53);
                    fs.Flush();
                }
                try { File.Delete(probePath); } catch { }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool ExtractSelfUpdaterFromPackage(string packageExePath, string destUpdaterPath)
        {
            if (string.IsNullOrWhiteSpace(packageExePath) || string.IsNullOrWhiteSpace(destUpdaterPath) || !File.Exists(packageExePath))
            {
                return false;
            }
            try
            {
                string destDir = Path.GetDirectoryName(destUpdaterPath);
                if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                {
                    Directory.CreateDirectory(destDir);
                }
                if (File.Exists(destUpdaterPath))
                {
                    try { File.Delete(destUpdaterPath); } catch { }
                }
                using (ZipArchive zip = PayloadArchive.OpenEmbeddedZip(packageExePath))
                {
                    ZipArchiveEntry entry = zip.GetEntry("RimeManager.exe");
                    if (entry == null) return false;
                    PayloadArchive.ExtractEntryToFile(zip, "RimeManager.exe", destUpdaterPath, null);
                }
                if (!PayloadArchive.ValidatePeExecutable(destUpdaterPath))
                {
                    try { if (File.Exists(destUpdaterPath)) File.Delete(destUpdaterPath); } catch { }
                    return false;
                }
                return true;
            }
            catch
            {
                try { if (File.Exists(destUpdaterPath)) File.Delete(destUpdaterPath); } catch { }
                return false;
            }
        }

        public static string ResolveSuiteRootForUpgrade(string rootDir, bool rootExplicit)
        {
            string resolved = rootDir;
            if (!rootExplicit || string.IsNullOrWhiteSpace(resolved))
            {
                ExistingInstallationInfo existing = SystemIntegration.DetectExistingSongYunInstallation();
                if (existing != null && !string.IsNullOrWhiteSpace(existing.RootDir))
                {
                    resolved = existing.RootDir;
                }
            }
            if (string.IsNullOrWhiteSpace(resolved))
            {
                resolved = SystemIntegration.GetDefaultInstallRoot();
            }
            return resolved;
        }

        public static int RunInteractiveUpgrade(
            string packageExePath,
            string rootDir,
            bool rootExplicit,
            int waitPid,
            string fromVersion,
            bool relaunchManager,
            string extraTempSelfToDelete)
        {
            string resolvedRoot = ResolveSuiteRootForUpgrade(rootDir, rootExplicit);
            string themeMode = "auto";
            string resolvedFrom = fromVersion;
            try
            {
                string guessStatePath = Path.Combine(resolvedRoot, "Manager", "state.json");
                InstalledState peek = JsonHelper.LoadState(guessStatePath);
                if (peek != null)
                {
                    themeMode = peek.UiThemeMode;
                    if (string.IsNullOrWhiteSpace(resolvedFrom)) resolvedFrom = peek.PackageVersion;
                }
            }
            catch { }

            string targetVer = "";
            string stubErr = "";
            PayloadArchive.ValidateSongYunSuiteStub(packageExePath, null, out targetVer, out stubErr);

            var sbLog = new StringBuilder();
            bool ok = false;
            using (var dlg = new SuiteUpgradeDialog(
                themeMode,
                resolvedFrom,
                targetVer,
                relaunchManager,
                delegate(Action<int, string> progress, Action<string> log)
                {
                    Action<string> wrappedLog = delegate(string msg)
                    {
                        sbLog.AppendLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
                        if (log != null) log(msg);
                    };
                    ExecuteInPlaceUpgrade(packageExePath, resolvedRoot, true, waitPid, fromVersion, relaunchManager, progress, wrappedLog);
                }))
            {
                dlg.ShowDialog();
                ok = dlg.Succeeded;
            }

            try
            {
                string logPath = Path.Combine(resolvedRoot, "Manager", "logs", "suite-upgrade.log");
                string logDir = Path.GetDirectoryName(logPath);
                if (Directory.Exists(Path.Combine(resolvedRoot, "Manager")) && sbLog.Length > 0)
                {
                    if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
                    File.WriteAllText(logPath, sbLog.ToString(), new UTF8Encoding(false));
                }
            }
            catch { }

            if (ok)
            {
                ScheduleTempUpgradeFilesCleanup(new string[] { packageExePath, extraTempSelfToDelete });
                return 0;
            }
            return 1;
        }

        public static int RunSilentUpgrade(
            string packageExePath,
            string rootDir,
            bool rootExplicit,
            int waitPid,
            string fromVersion,
            bool relaunchManager,
            string extraTempSelfToDelete)
        {
            string resolvedRoot = ResolveSuiteRootForUpgrade(rootDir, rootExplicit);
            var sb = new StringBuilder();
            string logPath = Path.Combine(Path.GetTempPath(), "songyun-suite-upgrade.log");
            Action<string> log = delegate(string msg)
            {
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg);
            };
            try
            {
                ExecuteInPlaceUpgrade(packageExePath, resolvedRoot, true, waitPid, fromVersion, relaunchManager, null, log);
                try { File.WriteAllText(logPath, sb.ToString(), new UTF8Encoding(false)); } catch { }
                ScheduleTempUpgradeFilesCleanup(new string[] { packageExePath, extraTempSelfToDelete });
                return 0;
            }
            catch (Exception ex)
            {
                log("Suite in-place upgrade FAILED: " + ex);
                try { File.WriteAllText(logPath, sb.ToString(), new UTF8Encoding(false)); } catch { }
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        public static InstalledState ExecuteInPlaceUpgrade(
            string packageExePath,
            string rootDir,
            bool rootExplicit,
            int waitPid,
            string fromVersion,
            bool relaunchManager,
            Action<int, string> progress,
            Action<string> log)
        {
            if (progress == null) progress = delegate { };
            if (log == null) log = delegate { };

            progress(6, "正在校验安装包与目标目录...");
            string resolvedRoot = ResolveSuiteRootForUpgrade(rootDir, rootExplicit);
            string normalizedRoot, rootErr;
            if (!SystemIntegration.ValidateInstallRoot(resolvedRoot, out normalizedRoot, out rootErr))
            {
                throw new ArgumentException(rootErr);
            }

            string stubVer, stubErr;
            if (!PayloadArchive.ValidateSongYunSuiteStub(packageExePath, null, out stubVer, out stubErr))
            {
                throw new InvalidDataException("安装包自校验失败: " + stubErr);
            }

            string managerDir = Path.Combine(normalizedRoot, "Manager");
            string statePath = Path.Combine(managerDir, "state.json");
            InstalledState state = JsonHelper.LoadState(statePath);
            if (state == null)
            {
                state = InstalledState.CreateDefault(normalizedRoot);
                state.WeaselDir = SystemIntegration.ResolveWeaselDir(state.WeaselDir, normalizedRoot);
                string recId, recSync;
                ConfigGenerator.ReadInstallationSyncInfo(state.UserDataDir, out recId, out recSync);
                if (!string.IsNullOrEmpty(recId)) state.InstallationId = recId;
                if (!string.IsNullOrEmpty(recSync))
                {
                    state.SyncDir = recSync;
                    state.SyncMode = "folder";
                }
                log("未找到已有 state.json，已按安装目录重建默认配置并尝试恢复 sync 信息。");
            }

            string prevVer = !string.IsNullOrWhiteSpace(fromVersion)
                ? fromVersion.Trim()
                : (!string.IsNullOrWhiteSpace(state.PackageVersion) ? state.PackageVersion.Trim() : "旧版");
            log(string.Format("开始原地升级：安装目录={0}，版本 v{1} -> v{2}", normalizedRoot, prevVer, stubVer));

            progress(16, "正在等待配置中心与桌面助手退出...");
            if (waitPid > 0)
            {
                try
                {
                    using (Process oldMgr = Process.GetProcessById(waitPid))
                    {
                        if (!oldMgr.HasExited)
                        {
                            log("等待旧版配置中心进程退出 (PID=" + waitPid + ")...");
                            oldMgr.WaitForExit(4000);
                        }
                    }
                }
                catch { }
            }

            SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionExitEventName);
            for (int w = 0; w < 20; w++)
            {
                if (!SystemIntegration.IsNamedMutexRunning(SystemIntegration.NativeCompanionMutexName) &&
                    !SystemIntegration.IsNamedMutexRunning(SystemIntegration.CompanionMutexName))
                {
                    break;
                }
                Thread.Sleep(75);
            }
            SystemIntegration.StopProcessesByName(new string[] { "RimeCompanion", "RimeManager" }, Process.GetCurrentProcess().Id);

            string stageDir = Path.Combine(Path.GetTempPath(), "songyun-upgrade-stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stageDir);
            string backupDir = Path.Combine(stageDir, "backup");
            Directory.CreateDirectory(backupDir);
            var backups = new List<KeyValuePair<string, string>>();

            try
            {
                progress(32, "正在解包新版程序组件...");
                string stagedManager = Path.Combine(stageDir, "RimeManager.exe");
                string stagedCompanion = Path.Combine(stageDir, "RimeCompanion.exe");
                string stagedLicense = Path.Combine(stageDir, "LICENSE");
                string stagedNotices = Path.Combine(stageDir, "THIRD_PARTY_NOTICES.md");
                PackageManifest manifest;

                using (ZipArchive zip = PayloadArchive.OpenEmbeddedZip(packageExePath))
                {
                    manifest = PayloadArchive.ReadManifest(zip);
                    PayloadArchive.ExtractEntryToFile(zip, "RimeManager.exe", stagedManager, null);
                    PayloadArchive.ExtractEntryToFile(zip, "RimeCompanion.exe", stagedCompanion, null);
                    PayloadArchive.ExtractEntryToFile(zip, "LICENSE", stagedLicense, null);
                    PayloadArchive.ExtractEntryToFile(zip, "THIRD_PARTY_NOTICES.md", stagedNotices, null);
                }

                if (!PayloadArchive.ValidatePeExecutable(stagedManager) || !PayloadArchive.ValidatePeExecutable(stagedCompanion))
                {
                    throw new InvalidDataException("解包后的主程序 PE 校验失败，已中止替换。");
                }

                Directory.CreateDirectory(managerDir);
                string managerExe = Path.Combine(managerDir, "RimeManager.exe");
                string companionExe = Path.Combine(managerDir, "RimeCompanion.exe");
                string licenseDest = Path.Combine(managerDir, "LICENSE");
                string noticesDest = Path.Combine(managerDir, "THIRD_PARTY_NOTICES.md");

                BackupFileIfExists(managerExe, backupDir, backups);
                BackupFileIfExists(companionExe, backupDir, backups);
                BackupFileIfExists(licenseDest, backupDir, backups);
                BackupFileIfExists(noticesDest, backupDir, backups);

                progress(48, "正在替换配置中心与桌面助手程序...");
                try
                {
                    CopyFileWithRetry(stagedManager, managerExe, 10, 250);
                    CopyFileWithRetry(stagedCompanion, companionExe, 10, 250);
                    CopyFileWithRetry(stagedLicense, licenseDest, 6, 200);
                    CopyFileWithRetry(stagedNotices, noticesDest, 6, 200);
                    log("已完成 RimeManager.exe 与 RimeCompanion.exe 原地替换（未触动词库、模型与个人短语）。");
                }
                catch
                {
                    RestoreBackupFiles(backups, log);
                    throw;
                }

                progress(60, "正在执行新版本配置迁移与方案重写...");
                state.RootDir = normalizedRoot;
                state.ManagerDir = managerDir;
                if (string.IsNullOrWhiteSpace(state.UserDataDir))
                {
                    state.UserDataDir = Path.Combine(normalizedRoot, "UserData");
                }
                Directory.CreateDirectory(state.UserDataDir);
                state.WeaselDir = SystemIntegration.ResolveWeaselDir(state.WeaselDir, normalizedRoot);
                state.PackageVersion = (manifest != null && !string.IsNullOrWhiteSpace(manifest.PackageVersion)) ? manifest.PackageVersion : stubVer;
                state.ConfigSchemaVersion = InstalledState.CreateDefault(normalizedRoot).ConfigSchemaVersion;
                state.EnginePipelineMode = InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode);
                state.DictScale = InstalledState.SanitizeDictScale(state.DictScale);
                state.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(state.CustomAsciiApps);
                state.NormalizeQuickTools();
                state.NormalizeHotkeys();
                state.PendingSuiteUpdateVersion = "";
                state.DismissedSuiteUpdateVersion = "";
                ConfigGenerator.ReconcileGrammarStateWithDisk(state);
                state.PerfProfile = state.DetectPerfProfile();

                ConfigGenerator.ApplyAllCustomConfigs(state);
                state.LastUpdateUtc = DateTime.UtcNow.ToString("o");
                JsonHelper.SaveState(statePath, state);
                log("已完成 ConfigSchemaVersion=" + state.ConfigSchemaVersion + " 迁移与 *.custom.yaml / suite_*.lua 刷新。");

                bool isAdmin = SystemIntegration.IsAdministrator();
                progress(72, isAdmin ? "正在刷新目录权限、快捷方式与原生映像缓存..." : "正在刷新用户配置与自启动设置...");
                SystemIntegration.SetRimeUserDirRegistry(state.UserDataDir);
                SystemIntegration.SetCompanionAutoStart(managerExe, state.CompanionAutoStart && InstalledState.SanitizeCompanionMode(state.CompanionMode) != "off", log);
                if (isAdmin)
                {
                    SystemIntegration.GrantUserWritePermissions(state.UserDataDir, log);
                    SystemIntegration.GrantUserWritePermissions(state.ManagerDir, log);
                    SystemIntegration.SetupStartMenuShortcuts(state);
                    SystemIntegration.RegisterCleanUninstall(state);
                    SystemIntegration.SetWeaselServerIfeoPriority(state.HighPriorityServer, log);
                    SystemIntegration.SetLogonWarmupTask(managerExe, state.WarmupCache || state.HighPriorityServer, log);
                    SystemIntegration.ManageNativeImage(managerExe, true, log);
                }
                else
                {
                    log("当前以免提权模式完成原地升级（已保留原有目录权限、快捷方式与计划任务，无需管理员授权）。");
                }

                progress(84, "正在重新部署小狼毫服务使新配置立即生效...");
                bool deployed = SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                if (deployed)
                {
                    SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                    SystemIntegration.VerifyGrammarDeploymentState(state, log);
                }
                else if (state.HighPriorityServer)
                {
                    SystemIntegration.BoostWeaselServerPriority(log);
                }
                if (state.WarmupCache)
                {
                    double mb, sec;
                    SystemIntegration.WarmupRimeCache(state, log, out mb, out sec);
                }

                progress(94, "正在以桌面会话权限恢复桌面助手与新版配置中心...");
                if (InstalledState.SanitizeCompanionMode(state.CompanionMode) != "off")
                {
                    SystemIntegration.ApplyCompanionRuntimeState(state, managerExe, isAdmin);
                    log("已恢复运行 " + ProductIdentity.CompanionNameZh + "。");
                }
                if (relaunchManager && File.Exists(managerExe))
                {
                    string safePrev = prevVer.Replace("\"", "").Trim();
                    string mgrArgs = string.IsNullOrEmpty(safePrev) ? "" : ("--upgraded-from \"" + safePrev + "\"");
                    if (isAdmin)
                    {
                        SystemIntegration.StartProcessNonElevatedIfPossible(managerExe, mgrArgs, state.ManagerDir);
                    }
                    else
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = managerExe,
                                Arguments = mgrArgs,
                                WorkingDirectory = state.ManagerDir,
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                    log("已自动重启新版 " + ProductIdentity.ManagerTitleZh + "。");
                }

                progress(100, "松韵输入套件已升级到 v" + state.PackageVersion + "！");
                return state;
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }

        public static bool IsSafeTempUpgradeArtifact(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                string fullPath = Path.GetFullPath(path);
                string fullTemp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                string parentDir = Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(parentDir)) return false;
                if (!string.Equals(parentDir.TrimEnd('\\'), fullTemp, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                string fileName = Path.GetFileName(fullPath);
                if (string.IsNullOrEmpty(fileName) || !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                return fileName.StartsWith("SongYun-SuiteUpgrade-", StringComparison.OrdinalIgnoreCase) ||
                       fileName.StartsWith("SongYun-SuiteUpdater-", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void ScheduleTempUpgradeFilesCleanup(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            var targets = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                if (!IsSafeTempUpgradeArtifact(paths[i])) continue;
                try
                {
                    string full = Path.GetFullPath(paths[i]);
                    if (seen.Add(full)) targets.Add(full);
                }
                catch { }
            }
            if (targets.Count == 0) return;

            try
            {
                string batPath = Path.Combine(Path.GetTempPath(), "songyun-upgr-clean-" + Guid.NewGuid().ToString("N") + ".cmd");
                var sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine("setlocal DisableDelayedExpansion");
                sb.AppendLine("ping 127.0.0.1 -n 4 >nul");
                for (int t = 0; t < targets.Count; t++)
                {
                    string escExe = targets[t].Replace("%", "%%");
                    sb.AppendLine("for /L %%i in (1,1,6) do (");
                    sb.AppendLine("  if exist \"" + escExe + "\" (");
                    sb.AppendLine("    del /f /q \"" + escExe + "\" >nul 2>&1");
                    sb.AppendLine("    if exist \"" + escExe + "\" ping 127.0.0.1 -n 2 >nul");
                    sb.AppendLine("  )");
                    sb.AppendLine(")");
                }
                sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");
                File.WriteAllText(batPath, sb.ToString(), new UTF8Encoding(false));

                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c \"" + batPath + "\"",
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = false
                });
            }
            catch { }
        }

        private static void BackupFileIfExists(string sourcePath, string backupDir, List<KeyValuePair<string, string>> backups)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return;
            string bak = Path.Combine(backupDir, Path.GetFileName(sourcePath) + ".bak");
            File.Copy(sourcePath, bak, true);
            backups.Add(new KeyValuePair<string, string>(bak, sourcePath));
        }

        private static void RestoreBackupFiles(List<KeyValuePair<string, string>> backups, Action<string> log)
        {
            if (backups == null) return;
            for (int i = 0; i < backups.Count; i++)
            {
                try
                {
                    if (File.Exists(backups[i].Key))
                    {
                        CopyFileWithRetry(backups[i].Key, backups[i].Value, 5, 200);
                    }
                }
                catch (Exception ex)
                {
                    if (log != null) log("回滚文件失败 (" + Path.GetFileName(backups[i].Value) + "): " + ex.Message);
                }
            }
        }

        private static void CopyFileWithRetry(string sourcePath, string destPath, int maxAttempts, int delayMs)
        {
            Exception lastEx = null;
            for (int i = 0; i < maxAttempts; i++)
            {
                try
                {
                    if (File.Exists(destPath))
                    {
                        try { File.SetAttributes(destPath, FileAttributes.Normal); } catch { }
                    }
                    File.Copy(sourcePath, destPath, true);
                    return;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    Thread.Sleep(delayMs);
                }
            }
            if (lastEx != null) throw lastEx;
        }
    }
}
