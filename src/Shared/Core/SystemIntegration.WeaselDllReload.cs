// Live Weasel DLL holder inspection via Windows Restart Manager API and smooth shell reload.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RimeWeaselSuite
{
    public sealed class WeaselDllHolderItem
    {
        public int Pid { get; set; }
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public int RmAppType { get; set; }
        public bool HasMainWindow { get; set; }
        public bool IsShellOrSystem { get; set; }
        public bool IsExplorer { get; set; }
        public int InstanceCount { get; set; }

        public WeaselDllHolderItem()
        {
            ProcessName = "";
            DisplayName = "";
            InstanceCount = 1;
        }
    }

    public sealed class WeaselDllReloadReport
    {
        public List<string> OldDllPaths { get; set; }
        public List<WeaselDllHolderItem> RawProcesses { get; set; }
        public List<WeaselDllHolderItem> ForegroundApps { get; set; }
        public List<WeaselDllHolderItem> ShellProcesses { get; set; }
        public List<WeaselDllHolderItem> BackgroundApps { get; set; }

        public bool HasExplorer
        {
            get
            {
                for (int i = 0; i < ShellProcesses.Count; i++)
                {
                    if (ShellProcesses[i].IsExplorer) return true;
                }
                return false;
            }
        }

        public bool HasForegroundApps { get { return ForegroundApps.Count > 0; } }
        public bool HasShellProcesses { get { return ShellProcesses.Count > 0; } }
        public bool HasAnyHolders { get { return ForegroundApps.Count > 0 || ShellProcesses.Count > 0 || BackgroundApps.Count > 0; } }
        public bool NeedsUserAttention { get { return HasForegroundApps || HasShellProcesses; } }

        public WeaselDllReloadReport()
        {
            OldDllPaths = new List<string>();
            RawProcesses = new List<WeaselDllHolderItem>();
            ForegroundApps = new List<WeaselDllHolderItem>();
            ShellProcesses = new List<WeaselDllHolderItem>();
            BackgroundApps = new List<WeaselDllHolderItem>();
        }
    }

    public static partial class SystemIntegration
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint pSessionHandle);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(
            uint pSessionHandle,
            uint nFiles,
            string[] rgsFilenames,
            uint nApplications,
            IntPtr rgApplications,
            uint nServices,
            string[] rgsServiceNames);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(
            uint dwSessionHandle,
            out uint pnProcInfoNeeded,
            ref uint pnProcInfo,
            [In, Out] RM_PROCESS_INFO[] rgAffectedApps,
            ref uint lpdwRebootReasons);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowW")]
        private static extern IntPtr FindWindowByClass(string lpClassName, string lpWindowName);

        private static readonly HashSet<string> WeaselShellProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer",
            "searchhost",
            "searchapp",
            "shellexperiencehost",
            "startmenuexperiencehost",
            "textinputhost",
            "applicationframehost",
            "ctfmon",
            "lockapp"
        };

        private static readonly HashSet<string> SmoothRestartShellNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer",
            "textinputhost",
            "searchhost",
            "shellexperiencehost",
            "startmenuexperiencehost"
        };

        public static List<string> FindExistingWeaselDllPaths(bool oldBackupOnly)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrEmpty(winDir)) return result;

            var sysDirs = new List<string>();
            if (!Environment.Is64BitProcess)
            {
                sysDirs.Add(Path.Combine(winDir, "Sysnative"));
            }
            sysDirs.Add(Path.Combine(winDir, "System32"));
            sysDirs.Add(Path.Combine(winDir, "SysWOW64"));

            for (int d = 0; d < sysDirs.Count; d++)
            {
                string dir = sysDirs[d];
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    if (oldBackupOnly)
                    {
                        string[] olds = Directory.GetFiles(dir, "weasel.dll.old.*");
                        for (int i = 0; i < olds.Length; i++)
                        {
                            if (seen.Add(olds[i])) result.Add(olds[i]);
                        }
                    }
                    else
                    {
                        string live = Path.Combine(dir, "weasel.dll");
                        if (File.Exists(live) && seen.Add(live))
                        {
                            result.Add(live);
                        }
                    }
                }
                catch { }
            }
            return result;
        }

        public static WeaselDllReloadReport QueryWeaselDllHolders(bool oldBackupOnly)
        {
            List<string> paths = FindExistingWeaselDllPaths(oldBackupOnly);
            if (paths.Count == 0)
            {
                return new WeaselDllReloadReport();
            }

            var rawList = new List<WeaselDllHolderItem>();
            uint sessionHandle = 0;
            bool sessionStarted = false;
            try
            {
                int rc = RmStartSession(out sessionHandle, 0, Guid.NewGuid().ToString("N"));
                if (rc != 0)
                {
                    return new WeaselDllReloadReport { OldDllPaths = paths };
                }
                sessionStarted = true;

                rc = RmRegisterResources(sessionHandle, (uint)paths.Count, paths.ToArray(), 0, IntPtr.Zero, 0, null);
                if (rc != 0)
                {
                    return new WeaselDllReloadReport { OldDllPaths = paths };
                }

                int selfPid = 0;
                int curSession = -1;
                try
                {
                    using (Process self = Process.GetCurrentProcess())
                    {
                        selfPid = self.Id;
                        curSession = self.SessionId;
                    }
                }
                catch { }

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    uint needed = 0;
                    uint count = 0;
                    uint reasons = 0;
                    rc = RmGetList(sessionHandle, out needed, ref count, null, ref reasons);
                    if (rc == 0 || needed == 0)
                    {
                        break;
                    }
                    if (rc != 234)
                    {
                        break;
                    }
                    var infos = new RM_PROCESS_INFO[needed];
                    count = needed;
                    rc = RmGetList(sessionHandle, out needed, ref count, infos, ref reasons);
                    if (rc == 234)
                    {
                        continue;
                    }
                    if (rc != 0)
                    {
                        break;
                    }

                    for (int i = 0; i < count; i++)
                    {
                        int pid = infos[i].Process.dwProcessId;
                        if (pid <= 0 || pid == selfPid) continue;
                        if (curSession >= 0 && infos[i].TSSessionId != (uint)curSession) continue;

                        string procName = "";
                        bool hasMainWin = false;
                        try
                        {
                            using (Process p = Process.GetProcessById(pid))
                            {
                                procName = p.ProcessName ?? "";
                                hasMainWin = p.MainWindowHandle != IntPtr.Zero;
                            }
                        }
                        catch
                        {
                            continue;
                        }

                        string display = (infos[i].strAppName ?? "").Trim();
                        if (string.IsNullOrEmpty(display))
                        {
                            display = string.IsNullOrEmpty(procName) ? ("PID " + pid) : (procName + ".exe");
                        }

                        rawList.Add(new WeaselDllHolderItem
                        {
                            Pid = pid,
                            ProcessName = procName,
                            DisplayName = display,
                            RmAppType = infos[i].ApplicationType,
                            HasMainWindow = hasMainWin,
                            InstanceCount = 1
                        });
                    }
                    break;
                }
            }
            catch { }
            finally
            {
                if (sessionStarted)
                {
                    try { RmEndSession(sessionHandle); } catch { }
                }
            }

            return ClassifyAndGroupWeaselHolders(rawList, paths);
        }

        public static WeaselDllReloadReport ClassifyAndGroupWeaselHolders(List<WeaselDllHolderItem> rawItems, List<string> dllPaths)
        {
            var report = new WeaselDllReloadReport();
            if (dllPaths != null)
            {
                report.OldDllPaths.AddRange(dllPaths);
            }
            if (rawItems == null || rawItems.Count == 0)
            {
                return report;
            }

            var fgMap = new Dictionary<string, WeaselDllHolderItem>(StringComparer.OrdinalIgnoreCase);
            var shellMap = new Dictionary<string, WeaselDllHolderItem>(StringComparer.OrdinalIgnoreCase);
            var bgMap = new Dictionary<string, WeaselDllHolderItem>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rawItems.Count; i++)
            {
                WeaselDllHolderItem src = rawItems[i];
                if (src == null) continue;

                string procNorm = NormalizeProcessBaseName(src.ProcessName);
                string disp = string.IsNullOrWhiteSpace(src.DisplayName)
                    ? (string.IsNullOrEmpty(procNorm) ? ("PID " + src.Pid) : (procNorm + ".exe"))
                    : src.DisplayName.Trim();
                int addCount = Math.Max(1, src.InstanceCount);
                bool isExplorer = (src.RmAppType == 4 || string.Equals(procNorm, "explorer", StringComparison.OrdinalIgnoreCase));
                bool isShell = isExplorer || (!string.IsNullOrEmpty(procNorm) && WeaselShellProcessNames.Contains(procNorm));
                bool isForeground = !isShell && (src.RmAppType == 1 || src.HasMainWindow);

                report.RawProcesses.Add(new WeaselDllHolderItem
                {
                    Pid = src.Pid,
                    ProcessName = procNorm,
                    DisplayName = disp,
                    RmAppType = src.RmAppType,
                    HasMainWindow = src.HasMainWindow,
                    IsShellOrSystem = isShell,
                    IsExplorer = isExplorer,
                    InstanceCount = addCount
                });

                Dictionary<string, WeaselDllHolderItem> bucket = isShell ? shellMap : (isForeground ? fgMap : bgMap);
                WeaselDllHolderItem existing;
                if (bucket.TryGetValue(disp, out existing))
                {
                    existing.InstanceCount += addCount;
                    if (isExplorer) existing.IsExplorer = true;
                    if (src.HasMainWindow) existing.HasMainWindow = true;
                }
                else
                {
                    bucket[disp] = new WeaselDllHolderItem
                    {
                        Pid = src.Pid,
                        ProcessName = procNorm,
                        DisplayName = disp,
                        RmAppType = src.RmAppType,
                        HasMainWindow = src.HasMainWindow,
                        IsShellOrSystem = isShell,
                        IsExplorer = isExplorer,
                        InstanceCount = addCount
                    };
                }
            }

            report.ForegroundApps.AddRange(fgMap.Values);
            report.ShellProcesses.AddRange(shellMap.Values);
            report.BackgroundApps.AddRange(bgMap.Values);

            Comparison<WeaselDllHolderItem> byCountThenName = delegate(WeaselDllHolderItem a, WeaselDllHolderItem b)
            {
                int cmp = b.InstanceCount.CompareTo(a.InstanceCount);
                return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
            };
            report.ForegroundApps.Sort(byCountThenName);
            report.BackgroundApps.Sort(byCountThenName);
            report.ShellProcesses.Sort(delegate(WeaselDllHolderItem a, WeaselDllHolderItem b)
            {
                if (a.IsExplorer != b.IsExplorer) return a.IsExplorer ? -1 : 1;
                return byCountThenName(a, b);
            });

            return report;
        }

        private static string NormalizeProcessBaseName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            string s = name.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 4);
            }
            return s;
        }

        public static bool RestartWindowsShellSmoothly(Action<string> log)
        {
            int curSession = -1;
            try
            {
                using (Process self = Process.GetCurrentProcess())
                {
                    curSession = self.SessionId;
                }
            }
            catch { }

            WeaselDllReloadReport report = QueryWeaselDllHolders(true);
            int killedCount = 0;
            bool killedExplorer = false;

            for (int i = 0; i < report.RawProcesses.Count; i++)
            {
                WeaselDllHolderItem item = report.RawProcesses[i];
                if (!item.IsShellOrSystem) continue;
                string pn = NormalizeProcessBaseName(item.ProcessName);
                if (string.IsNullOrEmpty(pn) || !SmoothRestartShellNames.Contains(pn)) continue;

                try
                {
                    using (Process p = Process.GetProcessById(item.Pid))
                    {
                        if (curSession >= 0 && p.SessionId != curSession) continue;
                        if (!p.HasExited)
                        {
                            if (string.Equals(pn, "explorer", StringComparison.OrdinalIgnoreCase))
                            {
                                killedExplorer = true;
                            }
                            p.Kill();
                            p.WaitForExit(2000);
                            killedCount++;
                        }
                    }
                }
                catch { }
            }

            if (log != null)
            {
                log("已请求刷新 " + killedCount + " 个 Windows 桌面外壳进程。");
            }

            Thread.Sleep(800);

            bool explorerAlive = HasExplorerInSession(curSession);
            if (!explorerAlive)
            {
                string explorerExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                if (File.Exists(explorerExe))
                {
                    bool launched = StartProcessNonElevatedIfPossible(explorerExe, "", Path.GetDirectoryName(explorerExe));
                    if (!launched)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo { FileName = explorerExe, UseShellExecute = true });
                        }
                        catch { }
                    }
                }
            }

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(3500);
            while (DateTime.UtcNow < deadline)
            {
                if (HasExplorerInSession(curSession) && FindWindowByClass("Shell_TrayWnd", null) != IntPtr.Zero)
                {
                    if (log != null) log("Windows 桌面外壳与任务栏已恢复运行。");
                    return true;
                }
                Thread.Sleep(150);
            }

            bool finalOk = HasExplorerInSession(curSession) || !killedExplorer;
            if (log != null)
            {
                log(finalOk ? "桌面外壳已重新启动。" : "未能确认任务栏已恢复，请稍候或手动启动 explorer.exe。");
            }
            return finalOk;
        }

        private static bool HasExplorerInSession(int sessionId)
        {
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName("explorer");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (!procs[i].HasExited && (sessionId < 0 || procs[i].SessionId == sessionId))
                        {
                            return true;
                        }
                    }
                    catch { }
                }
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch { }
                    }
                }
            }
        }
    }
}
