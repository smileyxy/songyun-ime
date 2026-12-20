// Entry point, single-instance wakeup, and UAC elevation helpers for SongYun Manager.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal static partial class ManagerProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                string jitDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RimeWeaselSuite");
                Directory.CreateDirectory(jitDir);
                ProfileOptimization.SetProfileRoot(jitDir);
                ProfileOptimization.StartProfile("RimeManager.jitprofile");
            }
            catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string arg0 = (args != null && args.Length > 0) ? (args[0] ?? "").Trim().ToLowerInvariant() : "";

            if (arg0 == "--self-test")
            {
                string outFile = (args.Length > 1) ? args[1] : null;
                return RunSelfTest(outFile);
            }

            if (arg0 == "--apply-suite-upgrade")
            {
                string packagePath = "";
                string upgRoot = "";
                bool upgRootExplicit = false;
                int upgWaitPid = 0;
                string upgFromVer = "";
                bool upgRelaunch = false;
                bool upgSilent = false;
                for (int i = 1; i < args.Length; i++)
                {
                    string a = (args[i] ?? "").Trim();
                    string al = a.ToLowerInvariant();
                    if (al == "/s" || al == "--silent")
                    {
                        upgSilent = true;
                    }
                    else if (al == "--relaunch-manager")
                    {
                        upgRelaunch = true;
                    }
                    else if (al.StartsWith("--package=", StringComparison.Ordinal))
                    {
                        packagePath = a.Substring("--package=".Length).Trim().Trim('"');
                    }
                    else if (al == "--package" && i + 1 < args.Length)
                    {
                        packagePath = (args[++i] ?? "").Trim().Trim('"');
                    }
                    else if (al.StartsWith("--root=", StringComparison.Ordinal))
                    {
                        string rv = a.Substring("--root=".Length).Trim().Trim('"');
                        if (!string.IsNullOrEmpty(rv))
                        {
                            upgRoot = rv;
                            upgRootExplicit = true;
                        }
                    }
                    else if (al == "--root" && i + 1 < args.Length)
                    {
                        string rv = (args[++i] ?? "").Trim().Trim('"');
                        if (!string.IsNullOrEmpty(rv))
                        {
                            upgRoot = rv;
                            upgRootExplicit = true;
                        }
                    }
                    else if (al.StartsWith("--wait-pid=", StringComparison.Ordinal))
                    {
                        int parsedPid;
                        if (int.TryParse(a.Substring("--wait-pid=".Length).Trim().Trim('"'), out parsedPid) && parsedPid > 0)
                        {
                            upgWaitPid = parsedPid;
                        }
                    }
                    else if (al == "--wait-pid" && i + 1 < args.Length)
                    {
                        int parsedPid;
                        if (int.TryParse((args[++i] ?? "").Trim().Trim('"'), out parsedPid) && parsedPid > 0)
                        {
                            upgWaitPid = parsedPid;
                        }
                    }
                    else if (al.StartsWith("--from-version=", StringComparison.Ordinal))
                    {
                        upgFromVer = a.Substring("--from-version=".Length).Trim().Trim('"');
                    }
                    else if (al == "--from-version" && i + 1 < args.Length)
                    {
                        upgFromVer = (args[++i] ?? "").Trim().Trim('"');
                    }
                }
                if (string.IsNullOrEmpty(packagePath) || !File.Exists(packagePath))
                {
                    return 2;
                }
                string selfExe = Assembly.GetExecutingAssembly().Location;
                return upgSilent
                    ? SuiteUpgradeEngine.RunSilentUpgrade(packagePath, upgRoot, upgRootExplicit, upgWaitPid, upgFromVer, upgRelaunch, selfExe)
                    : SuiteUpgradeEngine.RunInteractiveUpgrade(packagePath, upgRoot, upgRootExplicit, upgWaitPid, upgFromVer, upgRelaunch, selfExe);
            }

            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppDomain.CurrentDomain.BaseDirectory;
            string statePath = Path.Combine(exeDir, "state.json");
            InstalledState state = JsonHelper.LoadState(statePath);

            if (state == null)
            {
                string guessRoot = Path.GetDirectoryName(exeDir) ?? SystemIntegration.GetDefaultInstallRoot();
                state = InstalledState.CreateDefault(guessRoot);
                state.WeaselDir = SystemIntegration.ResolveWeaselDir(state.WeaselDir, state.RootDir);
                string recoveredId, recoveredSync;
                ConfigGenerator.ReadInstallationSyncInfo(state.UserDataDir, out recoveredId, out recoveredSync);
                if (!string.IsNullOrEmpty(recoveredId)) state.InstallationId = recoveredId;
                if (!string.IsNullOrEmpty(recoveredSync)) state.SyncDir = recoveredSync;
            }
            else
            {
                string resolvedWeasel = SystemIntegration.ResolveWeaselDir(state.WeaselDir, state.RootDir);
                if (!string.IsNullOrEmpty(resolvedWeasel) &&
                    !string.Equals(resolvedWeasel, state.WeaselDir, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(resolvedWeasel, "WeaselDeployer.exe")))
                {
                    state.WeaselDir = resolvedWeasel;
                    try { JsonHelper.SaveState(statePath, state); } catch { }
                }
            }

            if (ConfigGenerator.ReconcileGrammarStateWithDisk(state))
            {
                try { JsonHelper.SaveState(statePath, state); } catch { }
            }

            if (arg0 == "--auto-update")
            {
                return RunHeadlessAutoUpdate(state, statePath);
            }
            if (arg0 == "--check-update-silent")
            {
                return RunHeadlessQuietUpdateCheck(state, statePath);
            }
            if (arg0 == "--auto-sync")
            {
                return RunHeadlessAutoSync(state, statePath);
            }
            if (arg0 == "--warmup")
            {
                return RunHeadlessWarmup(state);
            }
            if (arg0 == "--companion")
            {
                string selfDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                string nativeCompanion = Path.Combine(selfDir, "RimeCompanion.exe");
                if (File.Exists(nativeCompanion))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = nativeCompanion,
                            WorkingDirectory = selfDir,
                            UseShellExecute = true
                        });
                        return 0;
                    }
                    catch { }
                }
                return CompanionHost.Run(state, statePath);
            }
            if (arg0 == "--apply-config")
            {
                return RunApplyConfig(state, statePath);
            }
            if (arg0 == "--set-task" && args.Length >= 3)
            {
                string which = (args[1] ?? "").Trim().ToLowerInvariant();
                bool enable = string.Equals((args[2] ?? "").Trim(), "on", StringComparison.OrdinalIgnoreCase);
                string selfExe = Assembly.GetExecutingAssembly().Location;
                if (which == "warmup")
                {
                    if (!SystemIntegration.IsAdministrator())
                    {
                        return RelaunchElevated("--set-task warmup " + (enable ? "on" : "off"));
                    }
                    return SystemIntegration.SetLogonWarmupTask(selfExe, enable, null) ? 0 : 1;
                }

                bool isUpdate = (which != "sync");
                string freq = isUpdate ? InstalledState.SanitizeUpdateFreq(state.AutoUpdateFreq) : InstalledState.SanitizeSyncFreq(state.AutoSyncFreq);
                int dow = isUpdate ? InstalledState.SanitizeDayOfWeek(state.AutoUpdateDayOfWeek) : InstalledState.SanitizeDayOfWeek(state.AutoSyncDayOfWeek);
                int dom = InstalledState.SanitizeDayOfMonth(state.AutoUpdateDayOfMonth);
                int intervalH = InstalledState.SanitizeSyncIntervalHours(state.AutoSyncIntervalHours);
                string timeArg = isUpdate
                    ? InstalledState.SanitizeTimeHHmm(state.AutoUpdateTime, "12:30")
                    : InstalledState.SanitizeTimeHHmm(state.AutoSyncTime, "21:00");

                if (args.Length >= 4 && args[3].IndexOf(':') >= 0)
                {
                    freq = isUpdate ? "weekly" : "daily";
                    timeArg = InstalledState.SanitizeTimeHHmm(args[3], isUpdate ? "12:30" : "21:00");
                }
                else if (args.Length >= 4)
                {
                    string rawFreq = (args[3] ?? "").Trim().ToLowerInvariant();
                    freq = isUpdate ? InstalledState.SanitizeUpdateFreq(rawFreq) : InstalledState.SanitizeSyncFreq(rawFreq);
                    if (args.Length >= 5)
                    {
                        int num;
                        if (int.TryParse((args[4] ?? "").Trim(), out num))
                        {
                            if (isUpdate && freq == "monthly") dom = InstalledState.SanitizeDayOfMonth(num);
                            else if (!isUpdate && freq == "hourly") intervalH = InstalledState.SanitizeSyncIntervalHours(num);
                            else dow = InstalledState.SanitizeDayOfWeek(num);
                        }
                    }
                    if (args.Length >= 6)
                    {
                        timeArg = InstalledState.SanitizeTimeHHmm(args[5], isUpdate ? "12:30" : "21:00");
                    }
                }

                if (!SystemIntegration.IsAdministrator())
                {
                    string elevatedArgs = "--set-task " + (isUpdate ? "update" : "sync") + " " + (enable ? "on" : "off");
                    if (enable)
                    {
                        int numArg = isUpdate
                            ? (freq == "monthly" ? dom : dow)
                            : (freq == "hourly" ? intervalH : dow);
                        elevatedArgs += " " + freq + " " + numArg + " " + timeArg;
                    }
                    return RelaunchElevated(elevatedArgs);
                }

                bool okTask = SystemIntegration.SetScheduledTask(
                    isUpdate ? SystemIntegration.TaskAutoUpdateName : SystemIntegration.TaskAutoSyncName,
                    selfExe,
                    isUpdate ? "--auto-update" : "--auto-sync",
                    enable,
                    freq,
                    dow,
                    dom,
                    intervalH,
                    timeArg,
                    null);
                return okTask ? 0 : 1;
            }
            if (arg0 == "--set-priority" && args.Length >= 2)
            {
                bool enablePrio = string.Equals((args[1] ?? "").Trim(), "on", StringComparison.OrdinalIgnoreCase);
                bool hasWarmupArg = args.Length >= 3;
                bool enableWarmup = hasWarmupArg && string.Equals((args[2] ?? "").Trim(), "on", StringComparison.OrdinalIgnoreCase);
                if (!SystemIntegration.IsAdministrator())
                {
                    string pArgs = "--set-priority " + (enablePrio ? "on" : "off");
                    if (hasWarmupArg) pArgs += " " + (enableWarmup ? "on" : "off");
                    return RelaunchElevated(pArgs);
                }
                bool okPrio = SystemIntegration.SetWeaselServerIfeoPriority(enablePrio, null);
                if (enablePrio) SystemIntegration.BoostWeaselServerPriority(null);
                bool okWarmTask = true;
                if (hasWarmupArg)
                {
                    okWarmTask = SystemIntegration.SetLogonWarmupTask(Assembly.GetExecutingAssembly().Location, enableWarmup, null);
                }
                return (okPrio && okWarmTask) ? 0 : 1;
            }
            if (arg0 == "--fix-acl")
            {
                if (!SystemIntegration.IsAdministrator())
                {
                    return RelaunchElevated("--fix-acl");
                }
                state.WeaselDir = SystemIntegration.ResolveWeaselDir(state.WeaselDir, state.RootDir);
                SystemIntegration.GrantUserWritePermissions(state.UserDataDir, null);
                SystemIntegration.GrantUserWritePermissions(state.ManagerDir, null);
                SystemIntegration.SetRimeUserDirRegistry(state.UserDataDir);
                SystemIntegration.SetupStartMenuShortcuts(state);
                SystemIntegration.RegisterCleanUninstall(state);
                SystemIntegration.SetWeaselServerIfeoPriority(state.HighPriorityServer, null);
                SystemIntegration.ConfigureWindowsDefenderExclusions(state.RootDir, state.UserDataDir, true, null);
                SystemIntegration.SetLogonWarmupTask(Assembly.GetExecutingAssembly().Location, state.WarmupCache || state.HighPriorityServer, null);
                SystemIntegration.ManageNativeImage(Assembly.GetExecutingAssembly().Location, true, null);
                try { JsonHelper.SaveState(statePath, state); } catch { }
                return 0;
            }
            if (arg0 == "--migrate-userdata" && args.Length >= 3)
            {
                string targetDir = (args[1] ?? "").Trim().Trim('"');
                string modeTok = (args[2] ?? "").Trim().ToLowerInvariant();
                bool deleteOld = (modeTok != "keep");
                string repFile = args.Length >= 4 ? (args[3] ?? "").Trim().Trim('"') : "";
                if (!SystemIntegration.IsAdministrator())
                {
                    string elevArgs = "--migrate-userdata \"" + targetDir + "\" " + (deleteOld ? "delete" : "keep");
                    if (!string.IsNullOrEmpty(repFile)) elevArgs += " \"" + repFile + "\"";
                    return RelaunchElevated(elevArgs);
                }
                return PerformMigrateUserDataElevated(state, statePath, targetDir, deleteOld, repFile);
            }
            if (arg0 == "--upgrade-weasel" && args.Length > 1)
            {
                string installerPath = args[1];
                string verArg = "";
                string progressFile = "";
                for (int ai = 2; ai < args.Length; ai++)
                {
                    string a = args[ai] ?? "";
                    if (string.Equals(a, "--progress-file", StringComparison.OrdinalIgnoreCase) && ai + 1 < args.Length)
                    {
                        progressFile = args[++ai] ?? "";
                    }
                    else if (string.IsNullOrEmpty(verArg))
                    {
                        verArg = a;
                    }
                }
                if (!SystemIntegration.IsAdministrator())
                {
                    string relArgs = "--upgrade-weasel \"" + installerPath + "\" \"" + verArg + "\"";
                    if (!string.IsNullOrEmpty(progressFile))
                    {
                        relArgs += " --progress-file \"" + progressFile + "\"";
                    }
                    return RelaunchElevated(relArgs);
                }
                object progLock = new object();
                Action<int, string> progCb = null;
                Action<string> logCb = null;
                if (!string.IsNullOrEmpty(progressFile))
                {
                    progCb = delegate(int pct, string msg)
                    {
                        AppendUpgradeStreamRecord(progressFile, progLock, "PCT|" + pct + "|" + SanitizeStreamText(msg));
                    };
                    logCb = delegate(string msg)
                    {
                        if (!string.IsNullOrWhiteSpace(msg))
                        {
                            AppendUpgradeStreamRecord(progressFile, progLock, "LOG|" + SanitizeStreamText(msg));
                        }
                    };
                }
                return RunWeaselUpgrade(state, statePath, installerPath, verArg, progCb, logCb);
            }
            if (arg0 == "--quiet-uninstall")
            {
                if (!SystemIntegration.IsAdministrator())
                {
                    return RelaunchElevated("--quiet-uninstall");
                }
                SystemIntegration.ExecuteCleanUninstall(state, false, true, null);
                return 0;
            }
            if (arg0 == "--apply-uninstall-clean" || arg0 == "--apply-uninstall-backup")
            {
                if (!SystemIntegration.IsAdministrator())
                {
                    return RelaunchElevatedNoWait(arg0) ? 0 : 1;
                }
                bool backup = (arg0 == "--apply-uninstall-backup");
                RunUninstallProgressDialog(state, backup);
                return 0;
            }
            if (arg0 == "--uninstall")
            {
                using (var dlg = new CleanUninstallDialog(state))
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        string modeArg = dlg.BackupToDesktop ? "--apply-uninstall-backup" : "--apply-uninstall-clean";
                        if (!SystemIntegration.IsAdministrator())
                        {
                            RelaunchElevatedNoWait(modeArg);
                        }
                        else
                        {
                            RunUninstallProgressDialog(state, dlg.BackupToDesktop);
                        }
                    }
                }
                return 0;
            }

            string upgradedFrom = "";
            bool autoCheckUpdate = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = (args[i] ?? "").Trim();
                    string al = a.ToLowerInvariant();
                    if (al == "--check-update")
                    {
                        autoCheckUpdate = true;
                    }
                    else if (al.StartsWith("--upgraded-from=", StringComparison.Ordinal))
                    {
                        upgradedFrom = a.Substring("--upgraded-from=".Length).Trim().Trim('"');
                    }
                    else if (al == "--upgraded-from" && i + 1 < args.Length)
                    {
                        upgradedFrom = (args[++i] ?? "").Trim().Trim('"');
                    }
                }
            }

            bool createdGui = false;
            Mutex guiMutex = null;
            try
            {
                guiMutex = new Mutex(true, SystemIntegration.ManagerGuiMutexName, out createdGui);
            }
            catch (UnauthorizedAccessException)
            {
                SystemIntegration.SignalNamedEvent(autoCheckUpdate ? SystemIntegration.ManagerCheckUpdateEventName : SystemIntegration.ManagerShowEventName);
                return 0;
            }
            using (guiMutex)
            {
                if (!createdGui)
                {
                    SystemIntegration.SignalNamedEvent(autoCheckUpdate ? SystemIntegration.ManagerCheckUpdateEventName : SystemIntegration.ManagerShowEventName);
                    return 0;
                }
                Application.Run(new MainForm(state, statePath, upgradedFrom, autoCheckUpdate));
                return 0;
            }
        }

        public static bool ParseProgressLine(string line, out int pct, out string text, out bool isLog)
        {
            pct = 0;
            text = "";
            isLog = false;
            if (string.IsNullOrEmpty(line)) return false;
            if (line.StartsWith("LOG|", StringComparison.Ordinal))
            {
                isLog = true;
                text = line.Substring(4);
                return !string.IsNullOrEmpty(text);
            }
            if (line.StartsWith("PCT|", StringComparison.Ordinal))
            {
                int secondSep = line.IndexOf('|', 4);
                if (secondSep <= 4) return false;
                string numStr = line.Substring(4, secondSep - 4);
                int parsed;
                if (!int.TryParse(numStr, out parsed)) return false;
                if (parsed < 0) parsed = 0;
                if (parsed > 100) parsed = 100;
                pct = parsed;
                text = line.Substring(secondSep + 1);
                return true;
            }
            return false;
        }

        private static string SanitizeStreamText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static void AppendUpgradeStreamRecord(string progressFilePath, object syncRoot, string record)
        {
            if (string.IsNullOrEmpty(progressFilePath) || string.IsNullOrEmpty(record)) return;
            try
            {
                lock (syncRoot)
                {
                    using (var fs = new FileStream(progressFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    using (var sw = new StreamWriter(fs, new UTF8Encoding(false)))
                    {
                        sw.WriteLine(record);
                        sw.Flush();
                    }
                }
            }
            catch { }
        }

        private static void DrainProgressStreamFile(
            string progressFilePath,
            ref int processedLines,
            Action<int, string> onProgress,
            Action<string> onLog)
        {
            if (string.IsNullOrEmpty(progressFilePath) || !File.Exists(progressFilePath)) return;
            try
            {
                var lines = new List<string>();
                using (var fs = new FileStream(progressFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string ln;
                    while ((ln = sr.ReadLine()) != null)
                    {
                        lines.Add(ln);
                    }
                }
                while (processedLines < lines.Count)
                {
                    string line = lines[processedLines];
                    processedLines++;
                    int pct;
                    string txt;
                    bool isLog;
                    if (ParseProgressLine(line, out pct, out txt, out isLog))
                    {
                        if (isLog)
                        {
                            if (onLog != null) onLog(txt);
                        }
                        else
                        {
                            if (onProgress != null) onProgress(pct, txt);
                        }
                    }
                }
            }
            catch { }
        }

        public static int RelaunchElevatedWithProgress(
            string arguments,
            string progressFilePath,
            Action<int, string> onProgress,
            Action<string> onLog)
        {
            int processedLines = 0;
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process p = Process.Start(psi);
                if (p == null) return 1;
                while (!p.HasExited)
                {
                    DrainProgressStreamFile(progressFilePath, ref processedLines, onProgress, onLog);
                    Thread.Sleep(220);
                }
                p.WaitForExit();
                DrainProgressStreamFile(progressFilePath, ref processedLines, onProgress, onLog);
                return p.ExitCode;
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223) return 1223;
                return 1;
            }
            catch
            {
                return 1;
            }
        }

        public static int RelaunchElevated(string arguments)
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process p = Process.Start(psi);
                if (p != null)
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        public static bool RelaunchElevatedNoWait(string arguments)
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process p = Process.Start(psi);
                return p != null;
            }
            catch
            {
                return false;
            }
        }
    }
}
