// Background CLI tasks for SongYun Manager: warmup, config apply, auto-update, sync, upgrade, and uninstall.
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
        private static void WriteLogFile(InstalledState state, string fileName, string content)
        {
            try
            {
                string logDir = Path.Combine(state.ManagerDir, "logs");
                if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
                string logPath = Path.Combine(logDir, fileName);
                if (File.Exists(logPath) && new FileInfo(logPath).Length > 262144)
                {
                    try { File.Delete(logPath); } catch { }
                }
                File.AppendAllText(
                    logPath,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "]\r\n" + content + "\r\n\r\n",
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private static int RunHeadlessWarmup(InstalledState state)
        {
            var sb = new StringBuilder();
            Action<string> log = delegate(string msg) { sb.AppendLine(msg); };
            try
            {
                if (state.WarmupCache)
                {
                    double mb, sec;
                    SystemIntegration.WarmupRimeCache(state, log, out mb, out sec);
                }
                else
                {
                    log("已跳过内存预热 (WarmupCache=false)。");
                }

                if (state.HighPriorityServer)
                {
                    int boosted = 0;
                    for (int attempt = 0; attempt < 10; attempt++)
                    {
                        boosted = SystemIntegration.BoostWeaselServerPriority(null);
                        if (boosted > 0) break;
                        Thread.Sleep(300);
                    }
                    SystemIntegration.BoostWeaselServerPriority(log);
                }
                else
                {
                    log("已跳过服务进程提权 (HighPriorityServer=false)。");
                }

                WriteLogFile(state, "warmup.log", sb.ToString());
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("预热异常: " + ex.Message);
                WriteLogFile(state, "warmup.log", sb.ToString());
                return 1;
            }
        }

        private static int RunApplyConfig(InstalledState state, string statePath)
        {
            try
            {
                state.ConfigSchemaVersion = 10;
                state.EnginePipelineMode = InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode);
                state.DictScale = InstalledState.SanitizeDictScale(state.DictScale);
                state.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(state.CustomAsciiApps);
                state.NormalizeQuickTools();
                state.NormalizeHotkeys();
                ConfigGenerator.ReconcileGrammarStateWithDisk(state);
                state.PerfProfile = state.DetectPerfProfile();
                ConfigGenerator.ApplyAllCustomConfigs(state);
                JsonHelper.SaveStatePreservingCompanion(statePath, state);
                if (SystemIntegration.IsAdministrator())
                {
                    SystemIntegration.SetWeaselServerIfeoPriority(state.HighPriorityServer, null);
                }
                string selfExe = Assembly.GetExecutingAssembly().Location;
                SystemIntegration.SetLogonWarmupTask(selfExe, state.WarmupCache || state.HighPriorityServer, null);
                bool deployed = SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, null);
                if (deployed)
                {
                    SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, null);
                    SystemIntegration.VerifyGrammarDeploymentState(state, null);
                }
                else if (state.HighPriorityServer)
                {
                    SystemIntegration.BoostWeaselServerPriority(null);
                }
                if (state.WarmupCache)
                {
                    double mb, sec;
                    SystemIntegration.WarmupRimeCache(state, null, out mb, out sec);
                }
                return deployed ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static int RunHeadlessAutoUpdate(InstalledState state, string statePath)
        {
            var sb = new StringBuilder();
            Action<string> log = delegate(string msg) { sb.AppendLine(msg); };
            try
            {
                bool changed = false;
                string newerWeaselVersion = "";
                string newerWeaselUrl = "";
                long newerWeaselSize = 0;

                if (state.AutoUpdateDictsAndModel)
                {
                    UpdateDictsAndModel(state, statePath, false, null, log, out changed, out newerWeaselVersion, out newerWeaselUrl, out newerWeaselSize);
                }
                else
                {
                    log("已关闭「自动更新词库与模型」，跳过词库与语法模型拉取。");
                    string weaselLatest;
                    bool weaselOk = UpstreamClient.CheckWeaselLatestVersionOnly(state.MirrorMode, state.CustomMirrorPrefix, out weaselLatest, log);
                    if (weaselOk && !string.IsNullOrEmpty(weaselLatest) &&
                        !string.IsNullOrEmpty(state.WeaselVersion) &&
                        SystemIntegration.CompareVersions(weaselLatest, state.WeaselVersion) > 0)
                    {
                        newerWeaselVersion = weaselLatest;
                        log("发现小狼毫新版本 " + weaselLatest + "（当前 " + state.WeaselVersion + "）。");
                    }
                }

                SuiteReleaseInfo suiteInfo = UpstreamClient.CheckSuiteLatest(state.MirrorMode, state.CustomMirrorPrefix, log);
                string newerSuiteVersion = (suiteInfo.Checked && !string.IsNullOrEmpty(suiteInfo.LatestVersion) &&
                    SystemIntegration.CompareVersions(suiteInfo.LatestVersion, ProductIdentity.SuiteVersion) > 0)
                    ? suiteInfo.LatestVersion
                    : "";
                bool suiteSilentLaunched = false;

                if (!string.IsNullOrEmpty(newerSuiteVersion))
                {
                    log("发现" + ProductIdentity.SuiteNameZh + "新版本 v" + newerSuiteVersion + "（当前 v" + ProductIdentity.SuiteVersion + "）。");
                    if (state.AutoUpdateSuiteSilent)
                    {
                        suiteSilentLaunched = TryStartSilentSuiteAutoUpgrade(state, suiteInfo, log);
                    }
                    else
                    {
                        log("已关闭「自动静默升级松韵套件」，回退为气泡提醒手动升级。");
                    }
                }

                if (suiteInfo.Checked)
                {
                    state.PendingSuiteUpdateVersion = suiteSilentLaunched ? "" : newerSuiteVersion;
                }
                state.PendingWeaselUpdateVersion = newerWeaselVersion ?? "";
                state.LastQuietUpdateCheckUtc = DateTime.UtcNow.ToString("o");
                JsonHelper.SaveStatePreservingCompanion(statePath, state);
                SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);

                if (suiteSilentLaunched)
                {
                    if (!string.IsNullOrEmpty(newerWeaselVersion))
                    {
                        ShowUpdateAvailableBalloon(state, "", newerWeaselVersion);
                    }
                    WriteLogFile(state, "auto-update.log", sb.ToString());
                    return 0;
                }

                if (!string.IsNullOrEmpty(newerSuiteVersion) || !string.IsNullOrEmpty(newerWeaselVersion))
                {
                    ShowUpdateAvailableBalloon(state, newerSuiteVersion, newerWeaselVersion);
                }

                WriteLogFile(state, "auto-update.log", sb.ToString());
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("自动更新异常: " + ex.Message);
                WriteLogFile(state, "auto-update.log", sb.ToString());
                return 1;
            }
        }

        private static bool TryStartSilentSuiteAutoUpgrade(InstalledState state, SuiteReleaseInfo info, Action<string> log)
        {
            if (state == null || info == null || string.IsNullOrEmpty(info.LatestVersion)) return false;

            if (SystemIntegration.IsNamedMutexRunning(SystemIntegration.ManagerGuiMutexName))
            {
                log("静默升级跳过：检测到配置中心正在运行，改为提醒用户手动确认升级。");
                return false;
            }

            bool canWriteNoUac = SuiteUpgradeEngine.CanWriteDirectoryNoElevation(state.ManagerDir) || SystemIntegration.IsAdministrator();
            if (!canWriteNoUac)
            {
                log("静默升级跳过：当前进程对程序目录缺少免提权写权限，避免弹 UAC 打断输入，改为气泡提醒。");
                return false;
            }

            if (string.IsNullOrEmpty(info.OnlineSetupUrl))
            {
                log("静默升级跳过：未找到在线安装包资产地址，改为气泡提醒。");
                return false;
            }

            string expectedSha256 = UpstreamClient.ParseSha256Digest(info.OnlineSetupSha256);
            if (string.IsNullOrEmpty(expectedSha256) && !string.IsNullOrEmpty(info.Sha256SumsUrl))
            {
                expectedSha256 = UpstreamClient.ResolveAssetSha256FromSums(
                    info.Sha256SumsUrl,
                    info.OnlineSetupAssetName,
                    state.MirrorMode,
                    state.CustomMirrorPrefix,
                    log);
            }
            if (string.IsNullOrEmpty(expectedSha256))
            {
                log("静默升级跳过：未能获取远端升级包 SHA-256 摘要，改为气泡提醒。");
                return false;
            }

            string safeVer = System.Text.RegularExpressions.Regex.Replace(info.LatestVersion ?? "latest", @"[^A-Za-z0-9._\-]", "");
            if (string.IsNullOrEmpty(safeVer)) safeVer = "latest";
            string tmpSetup = Path.Combine(Path.GetTempPath(), "SongYun-SuiteUpgrade-v" + safeVer + "-" + Guid.NewGuid().ToString("N") + ".exe");
            string tmpUpdater = Path.Combine(Path.GetTempPath(), "SongYun-SuiteUpdater-v" + safeVer + "-" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                string stubErr = "";
                bool downloaded = UpstreamClient.DownloadFileWithFallback(
                    info.OnlineSetupUrl,
                    tmpSetup,
                    info.OnlineSetupSize,
                    state.MirrorMode,
                    state.CustomMirrorPrefix,
                    null,
                    log,
                    delegate(string path)
                    {
                        string pkgVer;
                        string err;
                        bool valid = PayloadArchive.ValidateSongYunSuiteStub(path, info.LatestVersion, out pkgVer, out err);
                        if (!valid)
                        {
                            stubErr = err;
                            log("静默升级校验失败: " + err);
                        }
                        return valid;
                    },
                    expectedSha256);

                if (!downloaded)
                {
                    log("静默升级跳过：升级包下载或校验未通过" + (string.IsNullOrEmpty(stubErr) ? "" : ("（" + stubErr + "）")) + "，改为气泡提醒。");
                    try { if (File.Exists(tmpSetup)) File.Delete(tmpSetup); } catch { }
                    return false;
                }

                if (!SuiteUpgradeEngine.ExtractSelfUpdaterFromPackage(tmpSetup, tmpUpdater))
                {
                    log("静默升级跳过：无法从升级包解出新版升级器，改为气泡提醒。");
                    try { if (File.Exists(tmpSetup)) File.Delete(tmpSetup); } catch { }
                    try { if (File.Exists(tmpUpdater)) File.Delete(tmpUpdater); } catch { }
                    return false;
                }

                string cleanRoot = !string.IsNullOrEmpty(state.RootDir) ? state.RootDir.Trim().TrimEnd('\\') : "";
                var sbArgs = new StringBuilder();
                sbArgs.Append("--apply-suite-upgrade --silent \"--package=").Append(tmpSetup.Replace("\"", "")).Append("\"");
                sbArgs.Append(" \"--from-version=").Append(ProductIdentity.SuiteVersion.Replace("\"", "")).Append("\"");
                if (!string.IsNullOrEmpty(cleanRoot))
                {
                    sbArgs.Append(" \"--root=").Append(cleanRoot.Replace("\"", "")).Append("\"");
                }

                Process p = Process.Start(new ProcessStartInfo
                {
                    FileName = tmpUpdater,
                    Arguments = sbArgs.ToString(),
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (p == null)
                {
                    try { if (File.Exists(tmpSetup)) File.Delete(tmpSetup); } catch { }
                    try { if (File.Exists(tmpUpdater)) File.Delete(tmpUpdater); } catch { }
                    log("静默升级跳过：启动后台升级器返回空进程，改为气泡提醒。");
                    return false;
                }
                log("已启动后台免 UAC 静默原地升级：v" + ProductIdentity.SuiteVersion + " -> v" + info.LatestVersion);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmpSetup)) File.Delete(tmpSetup); } catch { }
                try { if (File.Exists(tmpUpdater)) File.Delete(tmpUpdater); } catch { }
                log("静默升级跳过：异常 " + ex.Message + "，改为气泡提醒。");
                return false;
            }
        }

        private static int RunHeadlessQuietUpdateCheck(InstalledState state, string statePath)
        {
            var sb = new StringBuilder();
            Action<string> log = delegate(string msg) { sb.AppendLine(msg); };
            try
            {
                if (!state.PetUpdateNotifyEnabled)
                {
                    log("静默更新提醒已关闭，跳过后台检查。");
                    WriteLogFile(state, "quiet-update.log", sb.ToString());
                    return 0;
                }

                SuiteReleaseInfo suiteInfo = null;
                bool weaselChecked = false;
                string weaselLatest = "";

                var tSuite = new Thread(delegate()
                {
                    suiteInfo = UpstreamClient.CheckSuiteLatest(state.MirrorMode, state.CustomMirrorPrefix, log);
                });
                var tWeasel = new Thread(delegate()
                {
                    string ver;
                    weaselChecked = UpstreamClient.CheckWeaselLatestVersionOnly(state.MirrorMode, state.CustomMirrorPrefix, out ver, log);
                    weaselLatest = ver ?? "";
                });
                tSuite.IsBackground = true;
                tWeasel.IsBackground = true;
                tSuite.Start();
                tWeasel.Start();
                tSuite.Join();
                tWeasel.Join();

                bool anyChecked = (suiteInfo != null && suiteInfo.Checked) || weaselChecked;
                if (suiteInfo != null && suiteInfo.Checked)
                {
                    string newerSuite = (!string.IsNullOrEmpty(suiteInfo.LatestVersion) &&
                        SystemIntegration.CompareVersions(suiteInfo.LatestVersion, ProductIdentity.SuiteVersion) > 0)
                        ? suiteInfo.LatestVersion
                        : "";
                    state.PendingSuiteUpdateVersion = newerSuite;
                    log("套件版本检查完成: 本地 v" + ProductIdentity.SuiteVersion + ", 远端 v" + (suiteInfo.LatestVersion ?? "") + (string.IsNullOrEmpty(newerSuite) ? "（已是最新）" : "（发现新版）"));
                }
                if (weaselChecked)
                {
                    string newerWeasel = (!string.IsNullOrEmpty(weaselLatest) &&
                        !string.IsNullOrEmpty(state.WeaselVersion) &&
                        SystemIntegration.CompareVersions(weaselLatest, state.WeaselVersion) > 0)
                        ? weaselLatest
                        : "";
                    state.PendingWeaselUpdateVersion = newerWeasel;
                    log("小狼毫版本检查完成: 本地 " + (state.WeaselVersion ?? "") + ", 远端 " + weaselLatest + (string.IsNullOrEmpty(newerWeasel) ? "（已是最新）" : "（发现新版）"));
                }

                if (anyChecked)
                {
                    state.LastQuietUpdateCheckUtc = DateTime.UtcNow.ToString("o");
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);
                    SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                }

                WriteLogFile(state, "quiet-update.log", sb.ToString());
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("静默更新检查异常: " + ex.Message);
                WriteLogFile(state, "quiet-update.log", sb.ToString());
                return 1;
            }
        }

        private static void ShowUpdateAvailableBalloon(InstalledState state, string newerSuiteVersion, string newerWeaselVersion)
        {
            Icon appIcon = null;
            try
            {
                bool hasSuite = !string.IsNullOrEmpty(newerSuiteVersion);
                bool hasWeasel = !string.IsNullOrEmpty(newerWeaselVersion);
                if (!hasSuite && !hasWeasel) return;

                string title;
                string body;
                if (hasSuite && hasWeasel)
                {
                    title = ProductIdentity.SuiteShortZh + "套件与小狼毫发现新版本";
                    body = string.Format("发现{0} v{1} 与小狼毫 {2}，点击打开「{3}」一键升级。",
                        ProductIdentity.SuiteNameZh, newerSuiteVersion, newerWeaselVersion, ProductIdentity.ManagerTitleZh);
                }
                else if (hasSuite)
                {
                    title = ProductIdentity.SuiteNameZh + "发现新版本 v" + newerSuiteVersion;
                    body = "点击此处打开「" + ProductIdentity.ManagerTitleZh + "」一键原地升级，当前不打断输入。";
                }
                else
                {
                    title = "小狼毫引擎发现新版本 " + newerWeaselVersion;
                    body = "点击此处打开「" + ProductIdentity.ManagerTitleZh + "」一键升级到 " + newerWeaselVersion + "，当前不打断输入。";
                }

                appIcon = SystemIntegration.LoadOwnSmallAppIcon();
                using (var ni = new NotifyIcon())
                {
                    bool done = false;
                    ni.Icon = appIcon ?? SystemIcons.Information;
                    ni.Text = ProductIdentity.ManagerTitleZh;
                    ni.Visible = true;
                    ni.BalloonTipTitle = title;
                    ni.BalloonTipText = body;
                    ni.BalloonTipClicked += delegate
                    {
                        done = true;
                        try
                        {
                            string exe = Assembly.GetExecutingAssembly().Location;
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = exe,
                                Arguments = "--check-update",
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    };
                    ni.BalloonTipClosed += delegate { done = true; };
                    ni.ShowBalloonTip(8000);

                    DateTime deadline = DateTime.UtcNow.AddSeconds(8);
                    while (!done && DateTime.UtcNow < deadline)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                    ni.Visible = false;
                }
            }
            catch { }
            finally
            {
                if (appIcon != null) { try { appIcon.Dispose(); } catch { } }
            }
        }

        private static int RunHeadlessAutoSync(InstalledState state, string statePath)
        {
            var sb = new StringBuilder();
            Action<string> log = delegate(string msg) { sb.AppendLine(msg); };
            try
            {
                string mode = InstalledState.SanitizeSyncMode(state.SyncMode, state.SyncDir);
                if (mode == "local")
                {
                    log("当前为纯本地模式，跳过本次定时同步。");
                    WriteLogFile(state, "auto-sync.log", sb.ToString());
                    return 0;
                }

                if (mode == "webdav")
                {
                    if (string.IsNullOrWhiteSpace(state.WebDavUrl))
                    {
                        log("WebDAV 服务器地址为空，跳过本次定时同步。");
                        WriteLogFile(state, "auto-sync.log", sb.ToString());
                        return 0;
                    }
                    string summary, compactSummary;
                    bool okDav = WebDavSyncClient.ExecuteFullWebDavSync(state, log, out summary, out compactSummary);
                    if (okDav)
                    {
                        state.LastSyncUtc = DateTime.UtcNow.ToString("o");
                        state.LastSyncSummary = compactSummary ?? "";
                        JsonHelper.SaveStatePreservingCompanion(statePath, state);
                    }
                    WriteLogFile(state, "auto-sync.log", sb.ToString());
                    return okDav ? 0 : 1;
                }

                if (string.IsNullOrWhiteSpace(state.SyncDir))
                {
                    log("未配置本地云同步目录，跳过本次定时同步。");
                    WriteLogFile(state, "auto-sync.log", sb.ToString());
                    return 0;
                }
                CloudSyncDetector.PinCloudFolderLocally(state.SyncDir, log);
                ConfigGenerator.WriteInstallationYaml(state.UserDataDir, state.InstallationId, state.SyncDir, state.WeaselVersion);
                bool ok = SystemIntegration.SyncWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                if (ok)
                {
                    state.LastSyncUtc = DateTime.UtcNow.ToString("o");
                    state.LastSyncSummary = CloudSyncDetector.BuildFolderSyncSummary(state.SyncDir, state.InstallationId);
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);
                }
                WriteLogFile(state, "auto-sync.log", sb.ToString());
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                sb.AppendLine("自动同步异常: " + ex.Message);
                WriteLogFile(state, "auto-sync.log", sb.ToString());
                return 1;
            }
        }

        public static void UpdateDictsAndModel(
            InstalledState state,
            string statePath,
            bool forceUpdate,
            Action<int, string> progress,
            Action<string> log,
            out bool anyUpdated,
            out string newerWeaselVersion,
            out string newerWeaselUrl,
            out long newerWeaselSize)
        {
            string unusedSha;
            UpdateDictsAndModel(state, statePath, forceUpdate, progress, log, out anyUpdated, out newerWeaselVersion, out newerWeaselUrl, out newerWeaselSize, out unusedSha);
        }

        public static void UpdateDictsAndModel(
            InstalledState state,
            string statePath,
            bool forceUpdate,
            Action<int, string> progress,
            Action<string> log,
            out bool anyUpdated,
            out string newerWeaselVersion,
            out string newerWeaselUrl,
            out long newerWeaselSize,
            out string newerWeaselSha256)
        {
            anyUpdated = false;
            newerWeaselVersion = "";
            newerWeaselUrl = "";
            newerWeaselSize = 0;
            newerWeaselSha256 = "";

            if (progress != null) progress(5, "正在检查上游版本信息...");
            UpstreamSnapshot snap = UpstreamClient.CheckLatest(state.MirrorMode, state.CustomMirrorPrefix, log);

            if (!snap.WeaselChecked && !snap.RimeIceChecked && !snap.GramChecked)
            {
                if (log != null) log("所有上游版本检查均未成功，请检查网络连接或在下载通道中配置自定义镜像。");
                if (progress != null) progress(0, "检查失败：无法连接上游服务器，请检查网络");
                return;
            }

            if (snap.WeaselChecked && !string.IsNullOrEmpty(snap.WeaselVersion) &&
                SystemIntegration.CompareVersions(snap.WeaselVersion, state.WeaselVersion) > 0)
            {
                newerWeaselVersion = snap.WeaselVersion;
                newerWeaselUrl = snap.WeaselUrl;
                newerWeaselSize = snap.WeaselSize;
                newerWeaselSha256 = snap.WeaselSha256;
                if (log != null) log("发现小狼毫程序新版本: " + newerWeaselVersion + "（当前: " + state.WeaselVersion + "）");
            }
            else if (snap.WeaselChecked)
            {
                if (log != null) log("小狼毫程序已是最新 (" + (string.IsNullOrEmpty(state.WeaselVersion) ? snap.WeaselVersion : state.WeaselVersion) + ")。");
            }

            string stageDir = Path.Combine(Path.GetTempPath(), "rime-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stageDir);

            try
            {
                bool hasLocalGram = SystemIntegration.IsGrammarModelInstalled(state.UserDataDir);
                bool shouldUpdateGram = hasLocalGram && state.GrammarEnabled;
                bool needIce = snap.RimeIceChecked && (forceUpdate || !string.Equals(snap.RimeIceSha, state.RimeIceSha, StringComparison.OrdinalIgnoreCase));
                bool needGram = shouldUpdateGram && snap.GramChecked && (forceUpdate || !string.Equals(snap.GramUpdatedAt, state.GramUpdatedAt, StringComparison.OrdinalIgnoreCase) || snap.GramSize != state.GramSize);

                string iceZip = Path.Combine(stageDir, "rime-ice.zip");
                string gramFile = Path.Combine(stageDir, "wanxiang-lts-zh-hans.gram");
                bool downloadedIce = false;
                bool downloadedGram = false;

                if (needIce)
                {
                    if (progress != null) progress(20, "正在下载雾凇拼音最新词库 (" + snap.RimeIceSha + ")...");
                    if (log != null) log("开始下载雾凇拼音 (" + snap.RimeIceSha + ")...");
                    downloadedIce = UpstreamClient.DownloadFileWithFallback(
                        snap.RimeIceUrl,
                        iceZip,
                        0,
                        state.MirrorMode,
                        state.CustomMirrorPrefix,
                        delegate(long r, long t)
                        {
                            if (progress != null)
                            {
                                int pct = (t > 0)
                                    ? (20 + (int)(25.0 * r / t))
                                    : Math.Min(44, 20 + (int)(r / 1048576.0));
                                progress(Math.Min(45, pct), string.Format("正在下载雾凇拼音... {0:F1} MB", r / 1048576.0));
                            }
                        },
                        log,
                        PayloadArchive.ValidateRimeIceZip);
                    if (!downloadedIce && log != null) log("雾凇拼音下载失败，保留当前版本。");
                }
                else if (snap.RimeIceChecked)
                {
                    if (log != null) log("雾凇拼音已是最新 (" + state.RimeIceSha + ")。");
                }
                else
                {
                    if (log != null) log("未能联网获取雾凇拼音版本信息，已跳过。");
                }

                if (!shouldUpdateGram)
                {
                    if (log != null) log("万象语法模型当前未安装或已停用，本次跳过大模型下载更新。");
                }
                else if (needGram)
                {
                    if (progress != null) progress(50, "正在下载万象 LTS 语法模型...");
                    if (log != null) log("开始下载万象语法模型 (wanxiang-lts-zh-hans.gram)...");
                    downloadedGram = UpstreamClient.DownloadFileWithFallback(
                        snap.GramUrl,
                        gramFile,
                        snap.GramSize,
                        state.MirrorMode,
                        state.CustomMirrorPrefix,
                        delegate(long r, long t)
                        {
                            if (progress != null && t > 0)
                            {
                                int pct = 50 + (int)(35.0 * r / t);
                                progress(Math.Min(85, pct), string.Format("正在下载万象语法模型... {0:F1} / {1:F1} MB", r / 1048576.0, t / 1048576.0));
                            }
                        },
                        log,
                        delegate(string p) { return new FileInfo(p).Length > 10L * 1024 * 1024; },
                        snap.GramSha256);
                    if (!downloadedGram && log != null) log("万象语法模型下载失败，保留当前版本。");
                }
                else if (snap.GramChecked)
                {
                    if (log != null) log("万象语法模型已是最新 (" + state.GramUpdatedAt + ")。");
                }
                else
                {
                    if (log != null) log("未能联网获取万象语法模型信息，已跳过。");
                }

                if (downloadedIce || downloadedGram)
                {
                    if (progress != null) progress(88, "正在安全写入 UserData（严格保留个人配置与词库）...");
                    bool stoppedWeasel = false;
                    try
                    {
                        SystemIntegration.StopWeasel(state.WeaselDir, log);
                        stoppedWeasel = true;

                        if (downloadedIce)
                        {
                            int extracted = PayloadArchive.ExtractRimeIceZipProtected(iceZip, state.UserDataDir, log);
                            if (log != null) log("雾凇拼音已安全更新（更新 " + extracted + " 个文件，个人配置与 userdb 已跳过保护）。");
                            state.RimeIceSha = snap.RimeIceSha;
                            state.RimeIceDate = snap.RimeIceDate;
                            anyUpdated = true;
                        }

                        if (downloadedGram)
                        {
                            string destGram = Path.Combine(state.UserDataDir, "wanxiang-lts-zh-hans.gram");
                            SystemIntegration.SafeReplaceLargeFile(gramFile, destGram);
                            if (log != null) log("万象语法模型已安全替换至最新 LTS 版本。");
                            state.GramUpdatedAt = snap.GramUpdatedAt;
                            state.GramSize = snap.GramSize;
                            anyUpdated = true;
                        }

                        ConfigGenerator.ApplyAllCustomConfigs(state);
                        state.LastUpdateUtc = DateTime.UtcNow.ToString("o");
                        JsonHelper.SaveStatePreservingCompanion(statePath, state);

                        if (progress != null) progress(94, "正在重新部署小狼毫...");
                        SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                        stoppedWeasel = false;
                        if (state.HighPriorityServer) SystemIntegration.BoostWeaselServerPriority(log);
                        if (state.WarmupCache)
                        {
                            double mb, sec;
                            SystemIntegration.WarmupRimeCache(state, log, out mb, out sec);
                        }
                    }
                    catch
                    {
                        if (stoppedWeasel)
                        {
                            try { SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, log); } catch { }
                        }
                        throw;
                    }
                }
                else
                {
                    state.LastUpdateUtc = DateTime.UtcNow.ToString("o");
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);
                }

                bool partialCheckFailure = !snap.WeaselChecked || !snap.RimeIceChecked || (shouldUpdateGram && !snap.GramChecked);
                if (progress != null)
                {
                    if (anyUpdated) progress(100, "更新并重新部署完成");
                    else if ((needIce && !downloadedIce) || (needGram && !downloadedGram)) progress(100, "部分组件下载失败，已保留原版本（详见日志）");
                    else if (partialCheckFailure) progress(100, "检查完成（部分上游接口暂不可达，详见日志）");
                    else progress(100, "检查完成，当前已是最新");
                }
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }

        internal static int RunWeaselUpgrade(
            InstalledState state,
            string statePath,
            string installerPath,
            string newVer,
            Action<int, string> onProgress,
            Action<string> onLog)
        {
            bool stoppedWeasel = false;
            try
            {
                if (!File.Exists(installerPath)) return 2;
                string verLabel = string.IsNullOrEmpty(newVer) ? "" : (newVer + " ");

                if (onProgress != null) onProgress(86, "正在停止旧版小狼毫后台服务...");
                SystemIntegration.StopWeasel(state.WeaselDir, onLog);
                stoppedWeasel = true;

                string weaselBaseDir = Path.Combine(state.RootDir, "Weasel");
                SystemIntegration.PrepareWeaselInstallDirRegistry(weaselBaseDir);

                if (onProgress != null) onProgress(89, "正在静默安装小狼毫 " + verLabel + "（约 20–40 秒，请稍候）...");
                if (onLog != null) onLog("正在运行官方小狼毫安装程序...");
                // NSIS /D= MUST be last parameter without quotes
                int code = SystemIntegration.RunCommandHidden(installerPath, "/S /D=" + weaselBaseDir, 150000);
                if (code == 0)
                {
                    if (onProgress != null) onProgress(94, "安装完成，正在锁定词库目录与写权限...");
                    state.WeaselDir = SystemIntegration.ResolveWeaselDir(weaselBaseDir, state.RootDir);
                    string setupExe = Path.Combine(state.WeaselDir, "WeaselSetup.exe");
                    if (File.Exists(setupExe))
                    {
                        // WeaselSetup.cpp matches raw lpCmdLine prefix L"/userdir:" verbatim (spaces preserved); quotes break matching and pop up CustomInstall GUI
                        SystemIntegration.RunCommandHidden(setupExe, "/userdir:" + state.UserDataDir, 15000, state.WeaselDir);
                    }
                    // Always lock exact RimeUserDir AFTER WeaselSetup to avoid path-with-spaces truncation
                    SystemIntegration.SetRimeUserDirRegistry(state.UserDataDir);
                    SystemIntegration.GrantUserWritePermissions(state.UserDataDir, null);
                    SystemIntegration.GrantUserWritePermissions(state.ManagerDir, null);

                    if (onProgress != null) onProgress(96, "正在刷新快捷方式并清理旧版引擎残留...");
                    if (!string.IsNullOrEmpty(newVer)) state.WeaselVersion = newVer;
                    SystemIntegration.SetupStartMenuShortcuts(state);
                    SystemIntegration.RegisterCleanUninstall(state);
                    SystemIntegration.CleanupObsoleteWeaselVersions(state.RootDir, state.WeaselDir, onLog);
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);

                    if (onProgress != null) onProgress(97, "正在重新部署词库并启动新版小狼毫服务...");
                    SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, onLog);
                    if (onProgress != null) onProgress(99, "新版小狼毫引擎升级与部署完成");
                    stoppedWeasel = false;
                }
                else if (stoppedWeasel)
                {
                    try { SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, onLog); } catch { }
                    stoppedWeasel = false;
                }
                try { File.Delete(installerPath); } catch { }
                return code;
            }
            catch (Exception ex)
            {
                if (onLog != null) onLog("小狼毫升级执行异常: " + ex.Message);
                if (stoppedWeasel)
                {
                    try { SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, onLog); } catch { }
                }
                return 1;
            }
        }

        public static bool DownloadAndInstallGrammarModel(
            InstalledState state,
            string statePath,
            Action<int, string> progress,
            Action<string> log,
            out string error)
        {
            error = "";
            if (progress == null) progress = delegate { };
            if (log == null) log = delegate { };
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir))
            {
                error = "未找到有效的 UserData 目录。";
                return false;
            }

            string stageDir = Path.Combine(Path.GetTempPath(), "rime-gram-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stageDir);
            bool stoppedWeasel = false;
            try
            {
                progress(5, "正在查询万象 LTS 语法模型最新版本...");
                UpstreamSnapshot snap = UpstreamClient.CheckLatest(state.MirrorMode, state.CustomMirrorPrefix, log);
                if (!snap.GramChecked || string.IsNullOrEmpty(snap.GramUrl))
                {
                    error = "未能获取万象语法模型下载地址，请检查网络或切换下载线路。";
                    return false;
                }

                string stageGram = Path.Combine(stageDir, SystemIntegration.GrammarModelFileName);
                progress(12, string.Format("正在下载万象 LTS 模型 ({0:F0} MB)...", snap.GramSize / 1048576.0));
                bool okDl = UpstreamClient.DownloadFileWithFallback(
                    snap.GramUrl,
                    stageGram,
                    snap.GramSize,
                    state.MirrorMode,
                    state.CustomMirrorPrefix,
                    delegate(long r, long tot)
                    {
                        if (tot > 0)
                        {
                            int pct = 12 + (int)(66.0 * r / tot);
                            progress(Math.Min(78, pct), string.Format("正在下载万象语法模型... {0:F1} / {1:F1} MB", r / 1048576.0, tot / 1048576.0));
                        }
                    },
                    log,
                    delegate(string p) { return new FileInfo(p).Length >= SystemIntegration.MinValidGrammarModelBytes; },
                    snap.GramSha256);
                if (!okDl)
                {
                    error = "万象语法模型下载或校验失败，请检查网络连接或切换下载镜像后重试。";
                    return false;
                }

                progress(82, "正在停止小狼毫服务并安装万象模型...");
                SystemIntegration.StopWeasel(state.WeaselDir, log);
                stoppedWeasel = true;

                string destGram = SystemIntegration.GetGrammarModelPath(state.UserDataDir);
                SystemIntegration.SafeReplaceLargeFile(stageGram, destGram);
                state.GrammarEnabled = true;
                state.GramUpdatedAt = snap.GramUpdatedAt;
                state.GramSize = snap.GramSize > 0 ? snap.GramSize : SystemIntegration.GetGrammarModelFileSize(state.UserDataDir);
                state.PerfProfile = state.DetectPerfProfile();
                ConfigGenerator.ApplyAllCustomConfigs(state);
                if (!string.IsNullOrWhiteSpace(statePath))
                {
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);
                }

                progress(90, "正在重新部署编译并加载万象模型...");
                bool deployed = SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                stoppedWeasel = false;
                if (state.WarmupCache)
                {
                    double mb, sec;
                    SystemIntegration.WarmupRimeCache(state, log, out mb, out sec);
                }
                bool verified = SystemIntegration.VerifyGrammarDeploymentState(state, log);
                if (!deployed || !verified)
                {
                    error = !deployed ? "模型已写入但小狼毫部署返回异常，请查看日志。" : "部署已完成，但 schema 校验未确认加载万象模型，请查看日志。";
                    return false;
                }

                progress(100, "万象 LTS 语法模型已下载并部署生效");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                log("补装万象模型异常：" + ex.Message);
                if (stoppedWeasel)
                {
                    try { SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, log); } catch { }
                }
                return false;
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }

        public static bool RemoveGrammarModelFile(
            InstalledState state,
            string statePath,
            Action<string> log,
            out string error)
        {
            error = "";
            if (log == null) log = delegate { };
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir))
            {
                error = "未找到有效的 UserData 目录。";
                return false;
            }

            bool stoppedWeasel = false;
            try
            {
                SystemIntegration.StopWeasel(state.WeaselDir, log);
                stoppedWeasel = true;

                string gramPath = SystemIntegration.GetGrammarModelPath(state.UserDataDir);
                if (File.Exists(gramPath))
                {
                    File.SetAttributes(gramPath, FileAttributes.Normal);
                    File.Delete(gramPath);
                    log("已删除本地万象模型文件：" + gramPath);
                }

                ConfigGenerator.ReconcileGrammarStateWithDisk(state);
                state.GrammarEnabled = false;
                state.GramUpdatedAt = "";
                state.GramSize = 0;
                state.PerfProfile = state.DetectPerfProfile();
                ConfigGenerator.ApplyAllCustomConfigs(state);
                if (!string.IsNullOrWhiteSpace(statePath))
                {
                    JsonHelper.SaveStatePreservingCompanion(statePath, state);
                }

                bool deployed = SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                stoppedWeasel = false;

                bool fileGone = !SystemIntegration.IsGrammarModelInstalled(state.UserDataDir);
                bool verified = SystemIntegration.VerifyGrammarDeploymentState(state, log);
                if (!fileGone || !deployed || !verified)
                {
                    error = "移除模型后部署校验未完全通过，请查看运行日志。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                log("移除万象模型异常：" + ex.Message);
                if (stoppedWeasel)
                {
                    try { SystemIntegration.RestartWeaselServer(state.WeaselDir, state.RootDir, state.HighPriorityServer, log); } catch { }
                }
                return false;
            }
        }

        private static int PerformMigrateUserDataElevated(InstalledState state, string statePath, string targetDir, bool deleteOld, string reportFile)
        {
            var sb = new StringBuilder();
            Action<string> log = delegate(string msg) { sb.AppendLine(msg); };
            string err;
            bool ok = SystemIntegration.MigrateUserDataDirectory(state, statePath, targetDir, deleteOld, null, log, out err);
            string summary = (ok ? "MIGRATE_OK" : ("MIGRATE_FAIL: " + err)) + "\r\n" + sb.ToString();
            if (!string.IsNullOrWhiteSpace(reportFile))
            {
                try { File.WriteAllText(reportFile, summary, new UTF8Encoding(false)); } catch { }
            }
            return ok ? 0 : 1;
        }

        private static void RunUninstallProgressDialog(InstalledState state, bool backupToDesktop)
        {
            bool uninstallCompleted = false;
            int curPct = 12;
            ThemePalette palette = ThemePalette.Resolve(state != null ? state.UiThemeMode : "auto");
            using (var form = new Form())
            {
                form.SuspendLayout();
                form.Text = "正在彻底卸载" + ProductIdentity.SuiteNameZh;
                form.ClientSize = new Size(536, 356);
                form.StartPosition = FormStartPosition.CenterScreen;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.Font = new Font("Microsoft YaHei UI", 9.5f);
                AppIconHelper.Attach(form);

                var lblTitle = new Label
                {
                    Text = "正在彻底卸载" + ProductIdentity.SuiteNameZh,
                    Font = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold),
                    Location = new Point(18, 14),
                    Size = new Size(500, 24),
                    AutoEllipsis = true
                };
                var lblSub = new Label
                {
                    Text = "正在注销输入法服务并清理本地程序、配置、注册表与计划任务...",
                    Tag = "muted",
                    Font = new Font("Microsoft YaHei UI", 8.8f),
                    Location = new Point(18, 40),
                    Size = new Size(500, 20),
                    AutoEllipsis = true
                };
                var prog = new ModernProgressBar
                {
                    Location = new Point(18, 66),
                    Size = new Size(500, 10),
                    Minimum = 0,
                    Maximum = 100,
                    Value = curPct
                };
                var cardLog = new ModernCard
                {
                    HeaderTitle = "清理执行日志",
                    HeaderRightText = curPct + "%",
                    Location = new Point(18, 86),
                    Size = new Size(500, 202),
                    Padding = new Padding(12)
                };
                var box = new TextBox
                {
                    Location = new Point(12, 44),
                    Size = new Size(476, 146),
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                    Multiline = true,
                    ReadOnly = true,
                    BorderStyle = BorderStyle.None,
                    ScrollBars = ScrollBars.Vertical,
                    Font = UiDraw.CreateMonoFont(9f, FontStyle.Regular),
                    Tag = "log"
                };
                cardLog.Controls.Add(box);

                var divFooter = new Panel
                {
                    Tag = "hairline",
                    Location = new Point(0, 300),
                    Size = new Size(536, 1)
                };

                var btnDone = new ModernButton
                {
                    Text = "完成并退出",
                    Variant = ModernButtonVariant.Primary,
                    Location = new Point(402, 311),
                    Size = new Size(116, 34),
                    Enabled = false
                };
                btnDone.Click += delegate { form.Close(); };

                form.FormClosing += delegate(object s, FormClosingEventArgs ev)
                {
                    if (!uninstallCompleted)
                    {
                        ev.Cancel = true;
                    }
                };

                form.Controls.AddRange(new Control[]
                {
                    lblTitle, lblSub, prog, cardLog, divFooter, btnDone
                });
                form.AutoScaleDimensions = new SizeF(96F, 96F);
                form.AutoScaleMode = AutoScaleMode.Dpi;
                form.ResumeLayout(false);
                form.PerformLayout();

                UiDraw.ApplyThemeTree(form, palette);
                form.HandleCreated += delegate { DwmHelper.ApplyDarkTitleBar(form, palette.IsDark); };

                form.Shown += delegate
                {
                    var t = new Thread(delegate()
                    {
                        Action<string> appendLog = delegate(string msg)
                        {
                            try
                            {
                                if (!form.IsDisposed && form.IsHandleCreated)
                                {
                                    form.BeginInvoke((MethodInvoker)delegate
                                    {
                                        if (form.IsDisposed) return;
                                        int nextPct = curPct;
                                        if (!string.IsNullOrEmpty(msg))
                                        {
                                            if (msg.IndexOf("备份", StringComparison.Ordinal) >= 0) nextPct = Math.Max(nextPct, 25);
                                            else if (msg.IndexOf("计划任务", StringComparison.Ordinal) >= 0) nextPct = Math.Max(nextPct, 40);
                                            else if (msg.IndexOf("小狼毫", StringComparison.Ordinal) >= 0 || msg.IndexOf("WeaselSetup", StringComparison.Ordinal) >= 0) nextPct = Math.Max(nextPct, 55);
                                            else if (msg.IndexOf("开始菜单", StringComparison.Ordinal) >= 0) nextPct = Math.Max(nextPct, 70);
                                            else if (msg.IndexOf("注册表", StringComparison.Ordinal) >= 0) nextPct = Math.Max(nextPct, 82);
                                            else if (msg.IndexOf("目录", StringComparison.Ordinal) >= 0 || msg.IndexOf("清理", StringComparison.Ordinal) >= 0) nextPct = Math.Max(nextPct, 92);
                                            else nextPct = Math.Min(94, nextPct + 8);
                                        }
                                        if (nextPct > curPct)
                                        {
                                            curPct = nextPct;
                                            prog.Value = curPct;
                                            cardLog.HeaderRightText = curPct + "%";
                                        }
                                        box.AppendText("• " + msg + "\r\n");
                                    });
                                }
                            }
                            catch { }
                        };

                        try
                        {
                            // Defer self-delete until AFTER this dialog closes so RimeManager.exe is unlocked
                            SystemIntegration.ExecuteCleanUninstall(state, backupToDesktop, false, appendLog);
                        }
                        catch (Exception ex)
                        {
                            appendLog("清理过程中出现异常: " + ex.Message);
                        }
                        finally
                        {
                            uninstallCompleted = true;
                        }

                        try
                        {
                            if (!form.IsDisposed && form.IsHandleCreated)
                            {
                                form.BeginInvoke((MethodInvoker)delegate
                                {
                                    if (form.IsDisposed) return;
                                    curPct = 100;
                                    prog.Value = 100;
                                    cardLog.HeaderTitle = "清理已完成";
                                    cardLog.HeaderRightText = "100%";
                                    lblTitle.Text = "彻底卸载已完成";
                                    lblSub.Text = "所有本地残留已清理完毕（外部云同步目录未触动）。";
                                    box.AppendText("\r\n全部清理已完成！点击「完成并退出」后将自动清除管理中心自身目录。\r\n");
                                    btnDone.Enabled = true;
                                });
                            }
                        }
                        catch { }
                    });
                    t.IsBackground = true;
                    t.Start();
                };

                form.ShowDialog();
            }

            if (uninstallCompleted)
            {
                SystemIntegration.ScheduleSelfCleanup(state.ManagerDir, state.RootDir, null);
            }
        }
    }
}
