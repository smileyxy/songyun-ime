// Entry point, single-instance wakeup, and UAC elevation helpers for SongYun Manager.
using System;
using System.Collections.Generic;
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

            if (arg0 == "--auto-update")
            {
                return RunHeadlessAutoUpdate(state, statePath);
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
                string timeArg = args.Length >= 4
                    ? InstalledState.SanitizeTimeHHmm(args[3], "21:00")
                    : InstalledState.SanitizeTimeHHmm(state.AutoSyncTime, "21:00");
                if (!SystemIntegration.IsAdministrator())
                {
                    string elevatedArgs = "--set-task " + which + " " + (enable ? "on" : "off");
                    if (which == "sync" && enable) elevatedArgs += " " + timeArg;
                    return RelaunchElevated(elevatedArgs);
                }
                string selfExe = Assembly.GetExecutingAssembly().Location;
                bool okTask;
                if (which == "sync")
                {
                    okTask = SystemIntegration.SetScheduledTask(SystemIntegration.TaskAutoSyncName, selfExe, "--auto-sync", false, enable, timeArg, null);
                }
                else if (which == "warmup")
                {
                    okTask = SystemIntegration.SetLogonWarmupTask(selfExe, enable, null);
                }
                else
                {
                    okTask = SystemIntegration.SetScheduledTask(SystemIntegration.TaskAutoUpdateName, selfExe, "--auto-update", true, enable, "12:30", null);
                }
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
                SystemIntegration.ConfigureWindowsDefenderExclusions(state.RootDir, true, null);
                SystemIntegration.SetLogonWarmupTask(Assembly.GetExecutingAssembly().Location, state.WarmupCache || state.HighPriorityServer, null);
                SystemIntegration.ManageNativeImage(Assembly.GetExecutingAssembly().Location, true, null);
                try { JsonHelper.SaveState(statePath, state); } catch { }
                return 0;
            }
            if (arg0 == "--upgrade-weasel" && args.Length > 1)
            {
                string installerPath = args[1];
                string verArg = args.Length > 2 ? args[2] : "";
                if (!SystemIntegration.IsAdministrator())
                {
                    return RelaunchElevated("--upgrade-weasel \"" + installerPath + "\" \"" + verArg + "\"");
                }
                return PerformWeaselUpgradeElevated(state, statePath, installerPath, verArg);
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

            bool createdGui = false;
            Mutex guiMutex = null;
            try
            {
                guiMutex = new Mutex(true, SystemIntegration.ManagerGuiMutexName, out createdGui);
            }
            catch (UnauthorizedAccessException)
            {
                SystemIntegration.SignalNamedEvent(SystemIntegration.ManagerShowEventName);
                return 0;
            }
            using (guiMutex)
            {
                if (!createdGui)
                {
                    SystemIntegration.SignalNamedEvent(SystemIntegration.ManagerShowEventName);
                    return 0;
                }
                Application.Run(new MainForm(state, statePath));
                return 0;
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
