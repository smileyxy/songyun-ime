// Windows process elevation/de-elevation, shell icon/shortcut helpers, and companion IPC signaling.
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
    public static partial class SystemIntegration
    {
        public const string UninstallRegPath = ProductIdentity.UninstallRegPath;
        public const string WeaselUninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Weasel";
        public const string WeaselIfeoKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\WeaselServer.exe";
        public const string TaskAutoUpdateName = "RimeWeaselAutoUpdate";
        public const string TaskAutoSyncName = "RimeWeaselAutoSync";
        public const string TaskWarmupName = "RimeWeaselWarmup";
        public const string CompanionRunValueName = "RimeWeaselCompanion";
        public const string CompanionMutexName = @"Local\RimeWeaselSuite_CompanionMutex";
        public const string NativeCompanionMutexName = @"Local\RimeWeaselSuite_NativeCompanionMutex";
        public const string CompanionReloadEventName = @"Local\RimeWeaselSuite_CompanionReload";
        public const string CompanionExitEventName = @"Local\RimeWeaselSuite_CompanionExit";
        public const string CompanionTogglePopoverEventName = @"Local\RimeWeaselSuite_CompanionPopover";
        public const string ManagerGuiMutexName = @"Local\RimeWeaselSuite_ManagerGuiMutex";
        public const string ManagerShowEventName = @"Local\RimeWeaselSuite_ShowManager";
        public const string ManagerCheckUpdateEventName = @"Local\RimeWeaselSuite_ManagerCheckUpdate";

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            byte[] lpInBuffer,
            int nInBufferSize,
            byte[] lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

        private const uint PROCESS_MODE_BACKGROUND_BEGIN = 0x00100000u;
        private const uint PROCESS_MODE_BACKGROUND_END = 0x00200000u;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ExitWindowsEx(uint uFlags, uint dwReason);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(
            IntPtr hExistingToken,
            uint dwDesiredAccess,
            IntPtr lpTokenAttributes,
            int ImpersonationLevel,
            int TokenType,
            out IntPtr phNewToken);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessWithTokenW(
            IntPtr hToken,
            uint dwLogonFlags,
            string lpApplicationName,
            string lpCommandLine,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string lpCurrentDirectory,
            ref STARTUPINFO lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public uint dwProcessId;
            public uint dwThreadId;
        }

        public static bool TryExtractOwnAppIconHandles(out IntPtr hBig, out IntPtr hSmall)
        {
            hBig = IntPtr.Zero;
            hSmall = IntPtr.Zero;
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;
                IntPtr[] lg = new IntPtr[1];
                IntPtr[] sm = new IntPtr[1];
                uint count = ExtractIconEx(exePath, 0, lg, sm, 1);
                if (count > 0)
                {
                    hBig = lg[0];
                    hSmall = sm[0];
                    return hBig != IntPtr.Zero || hSmall != IntPtr.Zero;
                }
            }
            catch { }
            return false;
        }

        public static void SetWindowIcons(IntPtr hwnd, IntPtr hBig, IntPtr hSmall)
        {
            if (hwnd == IntPtr.Zero) return;
            const uint WM_SETICON = 0x0080u;
            try
            {
                if (hBig != IntPtr.Zero) SendMessage(hwnd, WM_SETICON, new IntPtr(1), hBig);
                if (hSmall != IntPtr.Zero) SendMessage(hwnd, WM_SETICON, IntPtr.Zero, hSmall);
            }
            catch { }
        }

        public static bool LogoffCurrentSession()
        {
            try
            {
                return ExitWindowsEx(0x00000000u, 0u);
            }
            catch
            {
                return false;
            }
        }

        public static void DestroyIconHandle(IntPtr hIcon)
        {
            if (hIcon != IntPtr.Zero)
            {
                try { DestroyIcon(hIcon); } catch { }
            }
        }

        public static Icon LoadOwnAppIcon()
        {
            IntPtr hBig, hSmall;
            if (TryExtractOwnAppIconHandles(out hBig, out hSmall))
            {
                try
                {
                    IntPtr target = hBig != IntPtr.Zero ? hBig : hSmall;
                    using (Icon temp = Icon.FromHandle(target))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                catch { }
                finally
                {
                    DestroyIconHandle(hBig);
                    DestroyIconHandle(hSmall);
                }
            }
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    return Icon.ExtractAssociatedIcon(exePath);
                }
            }
            catch { }
            return null;
        }

        public static Icon LoadOwnSmallAppIcon()
        {
            IntPtr hBig, hSmall;
            if (TryExtractOwnAppIconHandles(out hBig, out hSmall))
            {
                try
                {
                    IntPtr target = hSmall != IntPtr.Zero ? hSmall : hBig;
                    using (Icon temp = Icon.FromHandle(target))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                catch { }
                finally
                {
                    DestroyIconHandle(hBig);
                    DestroyIconHandle(hSmall);
                }
            }
            return LoadOwnAppIcon();
        }

        public static void RefreshShellIcons()
        {
            try
            {
                SHChangeNotify(0x08000000u, 0x0000u, IntPtr.Zero, IntPtr.Zero);
                SHChangeNotify(0x00008000u, 0x0003u, new IntPtr(-1), IntPtr.Zero);
            }
            catch { }
            try
            {
                string ie4 = Path.Combine(Environment.SystemDirectory, "ie4uinit.exe");
                if (File.Exists(ie4))
                {
                    RunCommandHidden(ie4, "-show", 3000, Environment.SystemDirectory);
                }
            }
            catch { }
        }

        public static string ResolveCompanionExePath(string managerOrCompanionExePath)
        {
            if (string.IsNullOrWhiteSpace(managerOrCompanionExePath)) return "";
            if (string.Equals(Path.GetFileName(managerOrCompanionExePath), "RimeCompanion.exe", StringComparison.OrdinalIgnoreCase))
            {
                return managerOrCompanionExePath;
            }
            string dir = Path.GetDirectoryName(managerOrCompanionExePath);
            if (!string.IsNullOrEmpty(dir))
            {
                string native = Path.Combine(dir, "RimeCompanion.exe");
                if (File.Exists(native)) return native;
            }
            return managerOrCompanionExePath;
        }

        public static bool SetCompanionAutoStart(string managerExePath, bool enabled, Action<string> log)
        {
            try
            {
                using (RegistryKey runCu = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (runCu == null) return false;
                    if (enabled && !string.IsNullOrEmpty(managerExePath))
                    {
                        string target = ResolveCompanionExePath(managerExePath);
                        bool isNative = string.Equals(Path.GetFileName(target), "RimeCompanion.exe", StringComparison.OrdinalIgnoreCase);
                        string cmdLine = isNative ? ("\"" + target + "\"") : ("\"" + target + "\" --companion");
                        runCu.SetValue(CompanionRunValueName, cmdLine, RegistryValueKind.String);
                        if (log != null) log("已开启" + ProductIdentity.CompanionNameZh + "开机自启动。");
                    }
                    else
                    {
                        runCu.DeleteValue(CompanionRunValueName, false);
                        if (log != null) log("已关闭" + ProductIdentity.CompanionNameZh + "开机自启动。");
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("更新快捷助手开机自启动失败: " + ex.Message);
                return false;
            }
        }

        public static void SignalNamedEvent(string eventName)
        {
            if (string.IsNullOrEmpty(eventName)) return;
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(eventName))
                {
                    ev.Set();
                }
            }
            catch { }
        }

        public static bool IsNamedMutexRunning(string mutexName)
        {
            if (string.IsNullOrEmpty(mutexName)) return false;
            try
            {
                using (Mutex m = Mutex.OpenExisting(mutexName))
                {
                    return m != null;
                }
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool EnsureCompanionRunningIfEnabled(InstalledState state, string managerExePath)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.ManagerDir)) return false;
            string mode = InstalledState.SanitizeCompanionMode(state.CompanionMode);
            if (mode == "off") return false;
            if (string.IsNullOrWhiteSpace(managerExePath)) return false;

            string normStateDir;
            string normExeDir;
            try
            {
                normStateDir = Path.GetFullPath(state.ManagerDir.Trim()).TrimEnd('\\');
                normExeDir = Path.GetFullPath(Path.GetDirectoryName(managerExePath.Trim()) ?? "").TrimEnd('\\');
            }
            catch
            {
                return false;
            }
            if (string.IsNullOrEmpty(normStateDir) ||
                !string.Equals(normStateDir, normExeDir, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string nativeComp = Path.Combine(normStateDir, "RimeCompanion.exe");
            bool hasNative = File.Exists(nativeComp);
            if (hasNative)
            {
                if (IsNamedMutexRunning(NativeCompanionMutexName)) return false;
                return StartProcessNonElevatedIfPossible(nativeComp, "", normStateDir);
            }
            if (IsNamedMutexRunning(CompanionMutexName)) return false;
            return StartProcessNonElevatedIfPossible(managerExePath, "--companion", normStateDir);
        }

        public static void ApplyCompanionRuntimeState(InstalledState state, string managerExePath, bool nonElevated)
        {
            if (state == null) return;
            string mode = InstalledState.SanitizeCompanionMode(state.CompanionMode);
            string fallbackMgr = !string.IsNullOrEmpty(managerExePath) ? managerExePath : Path.Combine(state.ManagerDir ?? "", "RimeManager.exe");
            string mgrDir = !string.IsNullOrEmpty(fallbackMgr) ? Path.GetDirectoryName(fallbackMgr) : (state.ManagerDir ?? "");
            string nativeComp = string.IsNullOrEmpty(mgrDir) ? "" : Path.Combine(mgrDir, "RimeCompanion.exe");
            bool hasNative = !string.IsNullOrEmpty(nativeComp) && File.Exists(nativeComp);
            string targetExe = hasNative ? nativeComp : fallbackMgr;
            string targetArgs = hasNative ? "" : "--companion";

            SetCompanionAutoStart(targetExe, state.CompanionAutoStart && mode != "off", null);
            if (mode == "off")
            {
                SignalNamedEvent(CompanionExitEventName);
                return;
            }
            if (hasNative)
            {
                if (IsNamedMutexRunning(NativeCompanionMutexName))
                {
                    SignalNamedEvent(CompanionReloadEventName);
                    return;
                }
                // Retire legacy C# --companion instance cleanly before launching native RimeCompanion.exe.
                if (IsNamedMutexRunning(CompanionMutexName))
                {
                    SignalNamedEvent(CompanionExitEventName);
                    for (int i = 0; i < 12; i++)
                    {
                        Thread.Sleep(75);
                        if (!IsNamedMutexRunning(CompanionMutexName)) break;
                    }
                }
            }
            else if (IsNamedMutexRunning(CompanionMutexName))
            {
                SignalNamedEvent(CompanionReloadEventName);
                return;
            }

            if (!string.IsNullOrEmpty(targetExe) && File.Exists(targetExe))
            {
                if (nonElevated)
                {
                    StartProcessNonElevatedIfPossible(targetExe, targetArgs, Path.GetDirectoryName(targetExe));
                }
                else
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = targetExe,
                            Arguments = targetArgs,
                            WorkingDirectory = Path.GetDirectoryName(targetExe),
                            UseShellExecute = true
                        });
                    }
                    catch { }
                }
            }
        }

        public static bool StartProcessNonElevatedIfPossible(string fileName, string arguments, string workingDir)
        {
            if (string.IsNullOrEmpty(fileName) || !File.Exists(fileName)) return false;

            if (IsAdministrator())
            {
                IntPtr hShellProc = IntPtr.Zero;
                IntPtr hShellToken = IntPtr.Zero;
                IntPtr hPrimaryToken = IntPtr.Zero;
                try
                {
                    IntPtr shellWnd = GetShellWindow();
                    if (shellWnd != IntPtr.Zero)
                    {
                        uint shellPid;
                        GetWindowThreadProcessId(shellWnd, out shellPid);
                        if (shellPid != 0)
                        {
                            // PROCESS_QUERY_INFORMATION = 0x0400, TOKEN_DUPLICATE = 0x0002
                            hShellProc = OpenProcess(0x0400u, false, shellPid);
                            if (hShellProc != IntPtr.Zero && OpenProcessToken(hShellProc, 0x0002u, out hShellToken))
                            {
                                // MAXIMUM_ALLOWED = 0x02000000, SecurityImpersonation = 2, TokenPrimary = 1
                                if (DuplicateTokenEx(hShellToken, 0x02000000u, IntPtr.Zero, 2, 1, out hPrimaryToken))
                                {
                                    var si = new STARTUPINFO();
                                    si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                                    PROCESS_INFORMATION pi;
                                    string cmdLine = "\"" + fileName + "\"" + (string.IsNullOrEmpty(arguments) ? "" : " " + arguments);
                                    string cwd = string.IsNullOrEmpty(workingDir) ? Path.GetDirectoryName(fileName) : workingDir;
                                    // Try CREATE_BREAKAWAY_FROM_JOB (0x01000000) first so services survive caller job cleanup
                                    bool started = CreateProcessWithTokenW(hPrimaryToken, 0u, null, cmdLine, 0x01000000u, IntPtr.Zero, cwd, ref si, out pi);
                                    if (!started)
                                    {
                                        started = CreateProcessWithTokenW(hPrimaryToken, 0u, null, cmdLine, 0u, IntPtr.Zero, cwd, ref si, out pi);
                                    }
                                    if (started)
                                    {
                                        if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                                        if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
                                        return true;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    if (hPrimaryToken != IntPtr.Zero) CloseHandle(hPrimaryToken);
                    if (hShellToken != IntPtr.Zero) CloseHandle(hShellToken);
                    if (hShellProc != IntPtr.Zero) CloseHandle(hShellProc);
                }
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments ?? "",
                    WorkingDirectory = string.IsNullOrEmpty(workingDir) ? Path.GetDirectoryName(fileName) : workingDir,
                    UseShellExecute = true
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAdministrator()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static string GetDefaultInstallRoot()
        {
            try
            {
                var d = new DriveInfo("D");
                if (d.IsReady && d.DriveType == DriveType.Fixed)
                {
                    return @"D:\Program Files\Rime";
                }
            }
            catch { }
            return @"C:\Program Files\Rime";
        }

        public static int RunCommandHidden(string fileName, string arguments, int timeoutMs)
        {
            string workDir = null;
            try
            {
                if (!string.IsNullOrEmpty(fileName) && Path.IsPathRooted(fileName) && File.Exists(fileName))
                {
                    workDir = Path.GetDirectoryName(fileName);
                }
            }
            catch { }
            return RunCommandHidden(fileName, arguments, timeoutMs, workDir);
        }

        public static int RunCommandHidden(string fileName, string arguments, int timeoutMs, string workingDir)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
            {
                psi.WorkingDirectory = workingDir;
            }
            using (var proc = Process.Start(psi))
            {
                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    return -1;
                }
                return proc.ExitCode;
            }
        }

        public static string FindWeaselStartMenuDir()
        {
            string commonPrograms = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            string[] candidates = new string[] { "小狼毫输入法", "小狼毫輸入法", "Weasel" };
            foreach (string c in candidates)
            {
                string dir = Path.Combine(commonPrograms, c);
                if (Directory.Exists(dir)) return dir;
            }
            return Path.Combine(commonPrograms, "小狼毫输入法");
        }

        public static void CreateShortcut(string lnkPath, string targetPath, string arguments, string workingDir, string iconLocation, string description)
        {
            string dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = targetPath;
            shortcut.Arguments = arguments ?? "";
            shortcut.WorkingDirectory = workingDir ?? Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(iconLocation)) shortcut.IconLocation = iconLocation;
            if (!string.IsNullOrEmpty(description)) shortcut.Description = description;
            shortcut.Save();
        }

        public static void SetupStartMenuShortcuts(InstalledState state)
        {
            string commonPrograms = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            string songYunDir = Path.Combine(commonPrograms, ProductIdentity.StartMenuFolderZh);
            if (!Directory.Exists(songYunDir)) Directory.CreateDirectory(songYunDir);

            string managerExe = Path.Combine(state.ManagerDir, "RimeManager.exe");
            string songYunMgrLnk = Path.Combine(songYunDir, ProductIdentity.StartMenuManagerLnkZh);
            CreateShortcut(
                songYunMgrLnk,
                managerExe,
                "",
                state.ManagerDir,
                managerExe + ",0",
                "一站式管理" + ProductIdentity.SuiteNameZh + "外观皮肤、词库更新、iCloud/WebDAV 同步与维护卸载");

            CreateShortcut(
                Path.Combine(songYunDir, ProductIdentity.StartMenuUninstallLnkZh),
                managerExe,
                "--uninstall",
                state.ManagerDir,
                managerExe + ",0",
                "彻底卸载" + ProductIdentity.SuiteNameZh + "、小狼毫引擎及所有关联文件（无残留）");

            // Migrate legacy Weasel Start Menu shortcuts so covering installs do not leave duplicates
            string weaselSmDir = FindWeaselStartMenuDir();
            if (Directory.Exists(weaselSmDir))
            {
                string[] legacyMgrLnks = new string[] { ProductIdentity.LegacyManagerLnkZh, ProductIdentity.StartMenuManagerLnkZh };
                foreach (string name in legacyMgrLnks)
                {
                    string p = Path.Combine(weaselSmDir, name);
                    if (File.Exists(p))
                    {
                        try { File.Delete(p); } catch { }
                    }
                }
                string[] oldUninst = new string[] { "卸载小狼毫.lnk", "卸載小狼毫.lnk", "Uninstall Weasel.lnk" };
                foreach (string name in oldUninst)
                {
                    string p = Path.Combine(weaselSmDir, name);
                    if (File.Exists(p))
                    {
                        try { File.Delete(p); } catch { }
                    }
                }
                CreateShortcut(
                    Path.Combine(weaselSmDir, "卸载小狼毫.lnk"),
                    managerExe,
                    "--uninstall",
                    state.ManagerDir,
                    managerExe + ",0",
                    "彻底卸载" + ProductIdentity.SuiteNameZh + "、小狼毫引擎及所有关联文件（无残留）");
            }

            try
            {
                string userPrograms = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                if (!string.IsNullOrEmpty(userPrograms))
                {
                    string userWeaselDir = Path.Combine(userPrograms, "小狼毫输入法");
                    string userLnk = Path.Combine(userWeaselDir, ProductIdentity.LegacyManagerLnkZh);
                    if (File.Exists(userLnk)) File.Delete(userLnk);
                }
            }
            catch { }

            RefreshShellIcons();
        }

        public static List<RunningAppInfo> ListRunningWindowApps()
        {
            var result = new List<RunningAppInfo>();
            var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var skip = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            skip["rimemanager.exe"] = true;
            skip["explorer.exe"] = true;
            skip["textinputhost.exe"] = true;
            skip["searchhost.exe"] = true;
            skip["shellexperiencehost.exe"] = true;
            skip["startmenuexperiencehost.exe"] = true;
            skip["applicationframehost.exe"] = true;
            skip["systemsettings.exe"] = true;
            try
            {
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        if (p.MainWindowHandle == IntPtr.Zero) continue;
                        string title = (p.MainWindowTitle ?? "").Trim();
                        if (string.IsNullOrEmpty(title)) continue;
                        string pname = (p.ProcessName ?? "").Trim();
                        if (string.IsNullOrEmpty(pname)) continue;
                        string exe = InstalledState.SanitizeExeName(pname);
                        if (string.IsNullOrEmpty(exe) || skip.ContainsKey(exe) || seen.ContainsKey(exe)) continue;
                        seen[exe] = true;
                        result.Add(new RunningAppInfo
                        {
                            ProcessName = pname,
                            ExeName = exe,
                            WindowTitle = title
                        });
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }
            result.Sort(delegate(RunningAppInfo a, RunningAppInfo b)
            {
                return string.Compare(a.ExeName, b.ExeName, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }
    }
}
