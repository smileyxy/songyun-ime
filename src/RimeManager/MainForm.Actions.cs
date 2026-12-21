using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal sealed partial class MainForm : Form
    {
        private void OnCheckAndUpdateClick(object sender, EventArgs e)
        {
            if (!TryBeginBusy()) return;
            _state.CustomMirrorPrefix = _txtCustomMirror.Text.Trim();
            try { SaveStateSafe(); } catch { }

            _btnUpgradeSuite.Visible = false;
            _pendingSuiteRelease = null;
            _btnUpgradeWeasel.Visible = false;
            _pendingWeaselUrl = "";
            _pendingWeaselVersion = "";
            SetUpdateStatusPill("检查中...", "正在并发检查小狼毫、雾凇词库、万象模型与套件新版...", 1);
            _txtLog.Clear();
            SetLogDrawerVisible(true);
            SetProgress(2, "开始检查更新...");

            var t = new Thread(delegate()
            {
                try
                {
                    bool updated;
                    string newVer, newUrl, newSha256;
                    long newSize;
                    ManagerProgram.UpdateDictsAndModel(
                        _state,
                        _statePath,
                        false,
                        SetProgress,
                        AppendLog,
                        out updated,
                        out newVer,
                        out newUrl,
                        out newSize,
                        out newSha256);

                    SuiteReleaseInfo suiteInfo = UpstreamClient.CheckSuiteLatest(_state.MirrorMode, _state.CustomMirrorPrefix, AppendLog);
                    bool hasSuiteUpdate = suiteInfo.Checked &&
                        !string.IsNullOrEmpty(suiteInfo.LatestVersion) &&
                        SystemIntegration.CompareVersions(suiteInfo.LatestVersion, ProductIdentity.SuiteVersion) > 0;
                    if (hasSuiteUpdate)
                    {
                        if (!string.IsNullOrEmpty(suiteInfo.OnlineSetupUrl))
                        {
                            AppendLog(string.Format("发现{0}新版本 v{1}（当前 v{2}），可点击顶部「升级套件 {1}」按钮一键原地升级。",
                                ProductIdentity.SuiteNameZh, suiteInfo.LatestVersion, ProductIdentity.SuiteVersion));
                        }
                        else
                        {
                            AppendLog(string.Format("发现{0}新版本 v{1}（当前 v{2}），可前往发布页下载更新：{3}",
                                ProductIdentity.SuiteNameZh, suiteInfo.LatestVersion, ProductIdentity.SuiteVersion, suiteInfo.ReleaseUrl));
                        }
                    }

                    bool hasWeaselUpdate = !string.IsNullOrEmpty(newVer) && !string.IsNullOrEmpty(newUrl);

                    SafeUi(delegate
                    {
                        RefreshOverviewLabels();
                        if (suiteInfo.Checked || hasWeaselUpdate || updated)
                        {
                            if (suiteInfo.Checked)
                            {
                                _state.PendingSuiteUpdateVersion = hasSuiteUpdate ? suiteInfo.LatestVersion : "";
                            }
                            _state.PendingWeaselUpdateVersion = hasWeaselUpdate ? newVer : "";
                            _state.LastQuietUpdateCheckUtc = DateTime.UtcNow.ToString("o");
                            try { SaveStateSafe(); } catch { }
                            SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                        }
                        if (hasSuiteUpdate)
                        {
                            _pendingSuiteRelease = suiteInfo;
                            _btnUpgradeSuite.Text = !string.IsNullOrEmpty(suiteInfo.OnlineSetupUrl)
                                ? ("升级套件 " + suiteInfo.LatestVersion)
                                : ("新版 v" + suiteInfo.LatestVersion);
                            _btnUpgradeSuite.Variant = ModernButtonVariant.Primary;
                            _btnUpgradeSuite.ApplyTheme(_palette);
                            _btnUpgradeSuite.Visible = true;
                        }
                        if (hasWeaselUpdate)
                        {
                            _pendingWeaselVersion = newVer;
                            _pendingWeaselUrl = newUrl;
                            _pendingWeaselSize = newSize;
                            _pendingWeaselSha256 = newSha256 ?? "";
                            _btnUpgradeWeasel.Text = (hasSuiteUpdate ? "升级引擎 " : "升级 ") + newVer;
                            _btnUpgradeWeasel.Variant = hasSuiteUpdate ? ModernButtonVariant.Secondary : ModernButtonVariant.Primary;
                            _btnUpgradeWeasel.ApplyTheme(_palette);
                            _btnUpgradeWeasel.Visible = true;
                        }

                        if (hasSuiteUpdate && hasWeaselUpdate)
                        {
                            SetUpdateStatusPill("发现新版本", "检测到套件 v" + suiteInfo.LatestVersion + " 与小狼毫 " + newVer + " 可升级", 2);
                            ShowToast("发现套件 v" + suiteInfo.LatestVersion + " 与小狼毫 " + newVer + " 新版", false);
                        }
                        else if (hasSuiteUpdate)
                        {
                            SetUpdateStatusPill("发现套件 v" + suiteInfo.LatestVersion, "检测到" + ProductIdentity.SuiteNameZh + "可升级至 v" + suiteInfo.LatestVersion, 2);
                            ShowToast("发现" + ProductIdentity.SuiteNameZh + "新版 v" + suiteInfo.LatestVersion, false);
                        }
                        else if (hasWeaselUpdate)
                        {
                            SetUpdateStatusPill("发现新版 " + newVer, "检测到小狼毫本体可升级至 " + newVer, 2);
                            ShowToast("发现新版小狼毫 " + newVer, false);
                        }
                        else if (updated)
                        {
                            SetUpdateStatusPill("已更新", "词库与模型已更新并部署完成", 0);
                            ShowToast("词库与模型已更新并部署完成", false);
                        }
                        else
                        {
                            SetUpdateStatusPill("已是最新", "当前套件、词库与语法模型均为最新", 0);
                            ShowToast("当前已是最新套件、词库与模型", false);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("更新过程中出现错误: " + ex.Message);
                    SetProgress(0, "更新出现异常，请查看日志");
                    SafeUi(delegate
                    {
                        SetUpdateStatusPill("检查异常", "更新出错：" + ex.Message, 3);
                        ShowToast("更新出错：" + ex.Message, true);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OpenWeaselReloadDialog()
        {
            using (var dlg = new WeaselDllReloadDialog(_state.WeaselVersion, _palette))
            {
                dlg.ShowDialog(this);
            }
            RefreshWeaselReloadStatusAsync(true, false);
        }

        private void OnUpgradeWeaselClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_pendingWeaselUrl)) return;
            string curVerLabel = string.IsNullOrEmpty(_state.WeaselVersion) ? "当前版本" : _state.WeaselVersion;
            int preHolderCount = 0;
            try
            {
                WeaselDllReloadReport preHold = SystemIntegration.QueryWeaselDllHolders(false);
                if (preHold != null) preHolderCount = preHold.ForegroundApps.Count;
            }
            catch { }

            string confirmMsg =
                "即将把小狼毫引擎从 " + curVerLabel + " 升级至 " + _pendingWeaselVersion + "。\r\n\r\n" +
                "• 个人自造词库、自定义短语与松韵外观/快捷键配置将完整保留。\r\n" +
                (preHolderCount > 0
                    ? ("• 当前检测到 " + preHolderCount + " 个已打开软件正在使用小狼毫；升级后通过「刷新桌面外壳」并重开这些软件即可，无需重启电脑或注销。")
                    : "• Windows 输入法模块更换期间，升级前已打开的软件可能需刷新桌面外壳或重开对应软件后加载新版模块。");
            DialogResult preConfirm = ModernMessageBox.ShowCustom(
                this,
                _palette,
                confirmMsg,
                "确认升级小狼毫引擎",
                "开始升级",
                "取消",
                MessageBoxIcon.Information,
                false);
            if (preConfirm != DialogResult.OK) return;

            if (!TryBeginBusy()) return;
            _state.CustomMirrorPrefix = _txtCustomMirror.Text.Trim();
            SetLogDrawerVisible(true);
            SetProgress(10, "正在下载小狼毫安装程序 " + _pendingWeaselVersion + "...");

            var t = new Thread(delegate()
            {
                string safeVer = System.Text.RegularExpressions.Regex.Replace(_pendingWeaselVersion ?? "latest", @"[^A-Za-z0-9._\-]", "");
                if (string.IsNullOrEmpty(safeVer)) safeVer = "latest";
                string tmpInstaller = Path.Combine(Path.GetTempPath(), "weasel-upgrade-" + safeVer + "-" + Guid.NewGuid().ToString("N") + ".exe");
                string progFile = Path.Combine(Path.GetTempPath(), "songyun-weasel-prog-" + Guid.NewGuid().ToString("N") + ".log");
                try
                {
                    bool ok = UpstreamClient.DownloadFileWithFallback(
                        _pendingWeaselUrl,
                        tmpInstaller,
                        _pendingWeaselSize,
                        _state.MirrorMode,
                        _state.CustomMirrorPrefix,
                        delegate(long r, long tot)
                        {
                            if (tot > 0) SetProgress(10 + (int)(70.0 * r / tot), string.Format("下载小狼毫... {0:F1}/{1:F1} MB", r / 1048576.0, tot / 1048576.0));
                        },
                        AppendLog,
                        PayloadArchive.ValidatePeExecutable,
                        _pendingWeaselSha256);

                    if (!ok)
                    {
                        AppendLog("小狼毫新版本下载失败。");
                        SetProgress(0, "小狼毫新版本下载失败");
                        SafeUi(delegate { ShowToast("小狼毫新版本下载失败", true); });
                        return;
                    }

                    int code;
                    if (SystemIntegration.IsAdministrator())
                    {
                        AppendLog("当前已具备管理员权限，正在执行引擎原地升级...");
                        code = ManagerProgram.RunWeaselUpgrade(_state, _statePath, tmpInstaller, _pendingWeaselVersion, SetProgress, AppendLog);
                    }
                    else
                    {
                        SetProgress(85, "请在 UAC 弹窗中允许管理员权限以继续升级...");
                        AppendLog("正在请求管理员权限执行小狼毫升级，请留意系统 UAC 弹窗...");
                        code = ManagerProgram.RelaunchElevatedWithProgress(
                            "--upgrade-weasel \"" + tmpInstaller + "\" \"" + _pendingWeaselVersion + "\" --progress-file \"" + progFile + "\"",
                            progFile,
                            SetProgress,
                            AppendLog);
                    }

                    WeaselDllReloadReport postReport = null;
                    if (code == 0)
                    {
                        try
                        {
                            postReport = SystemIntegration.QueryWeaselDllHolders(true);
                        }
                        catch { }
                    }
                    bool needsRestartNotice = postReport != null && postReport.NeedsUserAttention;
                    SafeUi(delegate
                    {
                        if (code == 0)
                        {
                            InstalledState diskState = JsonHelper.LoadState(_statePath);
                            if (diskState != null && !string.IsNullOrEmpty(diskState.WeaselDir))
                            {
                                _state.WeaselDir = diskState.WeaselDir;
                            }
                            _state.WeaselVersion = _pendingWeaselVersion;
                            ReloadCompanionRuntimeFromDisk();
                            _state.PendingWeaselUpdateVersion = "";
                            _state.DismissedWeaselUpdateVersion = "";
                            try { SaveStateSafe(true, false); } catch { }
                            SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                            RefreshOverviewLabels();
                            _btnUpgradeWeasel.Visible = false;
                            AppendLog("小狼毫本体升级完成并已保留全部配置与词库。");
                            UpdateSidebarEngineStatusAsync();

                            if (needsRestartNotice)
                            {
                                ApplyWeaselReloadPillState(postReport, false);
                                SetProgress(100, "小狼毫已升级到 " + _pendingWeaselVersion + "（无需重启或注销，按引导刷新即可）");
                                AppendLog(string.Format("提示：检测到 {0} 个常用软件、{1} 个桌面外壳进程仍加载旧版输入法模块；新打开程序可立即正常使用，通过「刷新桌面外壳」并重开旧软件即可消除 IPC 报错。",
                                    postReport.ForegroundApps.Count, postReport.ShellProcesses.Count));
                                using (var reloadDlg = new WeaselDllReloadDialog(_pendingWeaselVersion, _palette, postReport, true))
                                {
                                    reloadDlg.ShowDialog(this);
                                }
                                RefreshWeaselReloadStatusAsync(true, false);
                            }
                            else
                            {
                                _weaselReloadPillActive = false;
                                if (_pnlUpdateStatusPill != null) _pnlUpdateStatusPill.Cursor = Cursors.Default;
                                SetUpdateStatusPill("已是最新", "小狼毫已升级到 " + _pendingWeaselVersion, 0);
                                SetProgress(100, "小狼毫本体已升级到 " + _pendingWeaselVersion);
                                ShowToast("小狼毫本体已升级到 " + _pendingWeaselVersion, false);
                            }
                        }
                        else if (code == 1223)
                        {
                            SetProgress(0, "已取消小狼毫升级");
                            AppendLog("您已取消管理员权限授权，小狼毫升级已中止。");
                            ShowToast("已取消小狼毫升级", false);
                        }
                        else
                        {
                            SetProgress(0, "小狼毫升级未完成");
                            AppendLog("小狼毫升级退出码: " + code);
                            ShowToast("小狼毫升级未完成 (" + code + ")", true);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("升级小狼毫异常: " + ex.Message);
                    SetProgress(0, "小狼毫升级异常");
                    SafeUi(delegate { ShowToast("小狼毫升级异常：" + ex.Message, true); });
                }
                finally
                {
                    try { if (File.Exists(tmpInstaller)) File.Delete(tmpInstaller); } catch { }
                    try { if (File.Exists(progFile)) File.Delete(progFile); } catch { }
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnUpgradeSuiteClick(object sender, EventArgs e)
        {
            StartSuiteUpgradeFlow(_pendingSuiteRelease);
        }

        private void StartSuiteUpgradeFlow(SuiteReleaseInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.LatestVersion)) return;
            if (string.IsNullOrEmpty(info.OnlineSetupUrl))
            {
                string releaseUrl = !string.IsNullOrEmpty(info.ReleaseUrl) ? info.ReleaseUrl : ProductIdentity.ReleasesPageUrl;
                try { Process.Start(new ProcessStartInfo { FileName = releaseUrl, UseShellExecute = true }); } catch { }
                ShowToast("未检测到在线安装包资产，已为您打开发布页", false);
                return;
            }

            if (_hasUnsavedConfig)
            {
                DialogResult discard = ShowMsg(
                    "检测到您有尚未保存部署的配置修改。\r\n继续升级套件将关闭当前配置中心窗口，未保存的修改不会生效。\r\n\r\n确定放弃未保存修改并继续升级吗？",
                    ProductIdentity.ManagerTitleZh,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2,
                    false);
                if (discard != DialogResult.Yes) return;
            }

            using (var confirmDlg = new SuiteUpgradeConfirmDialog(info, _palette))
            {
                if (confirmDlg.ShowDialog(this) != DialogResult.OK) return;
            }

            if (_activePageIndex != 0)
            {
                SelectPage(0);
            }
            if (!TryBeginBusy()) return;

            _state.CustomMirrorPrefix = _txtCustomMirror.Text.Trim();
            try { SaveStateSafe(); } catch { }
            SetLogDrawerVisible(true);
            SetProgress(5, "正在准备下载" + ProductIdentity.SuiteNameZh + " v" + info.LatestVersion + " 升级包...");

            var t = new Thread(delegate()
            {
                string safeVer = System.Text.RegularExpressions.Regex.Replace(info.LatestVersion ?? "latest", @"[^A-Za-z0-9._\-]", "");
                if (string.IsNullOrEmpty(safeVer)) safeVer = "latest";
                string tmpSetup = Path.Combine(Path.GetTempPath(), "SongYun-SuiteUpgrade-v" + safeVer + "-" + Guid.NewGuid().ToString("N") + ".exe");
                string tmpUpdater = "";
                bool launchedInstaller = false;
                try
                {
                    string expectedSha256 = UpstreamClient.ParseSha256Digest(info.OnlineSetupSha256);
                    if (string.IsNullOrEmpty(expectedSha256) && !string.IsNullOrEmpty(info.Sha256SumsUrl))
                    {
                        SetProgress(8, "正在获取套件 SHA-256 完整性校验摘要...");
                        expectedSha256 = UpstreamClient.ResolveAssetSha256FromSums(
                            info.Sha256SumsUrl,
                            info.OnlineSetupAssetName,
                            _state.MirrorMode,
                            _state.CustomMirrorPrefix,
                            AppendLog);
                    }
                    if (string.IsNullOrEmpty(expectedSha256))
                    {
                        AppendLog("安全校验失败：未能获取远端升级包的 SHA-256 摘要，已取消自动升级。请前往发布页手动验证下载。");
                        SetProgress(0, "缺少 SHA-256 校验摘要，已终止升级");
                        SafeUi(delegate
                        {
                            SetUpdateStatusPill("校验失败", "未能获取远端升级包的 SHA-256 摘要", 3);
                            ShowToast("未获取到升级包 SHA-256 摘要，已取消升级", true);
                        });
                        return;
                    }

                    string stubValidationErr = "";
                    bool ok = UpstreamClient.DownloadFileWithFallback(
                        info.OnlineSetupUrl,
                        tmpSetup,
                        info.OnlineSetupSize,
                        _state.MirrorMode,
                        _state.CustomMirrorPrefix,
                        delegate(long r, long tot)
                        {
                            if (tot > 0)
                            {
                                int pct = 10 + (int)(74.0 * r / tot);
                                SetProgress(Math.Min(84, pct), string.Format("正在下载套件升级包... {0:F1}/{1:F1} MB", r / 1048576.0, tot / 1048576.0));
                            }
                            else
                            {
                                SetProgress(35, string.Format("正在下载套件升级包... {0:F1} MB", r / 1048576.0));
                            }
                        },
                        AppendLog,
                        delegate(string path)
                        {
                            string pkgVer;
                            string err;
                            bool valid = PayloadArchive.ValidateSongYunSuiteStub(path, info.LatestVersion, out pkgVer, out err);
                            if (!valid)
                            {
                                stubValidationErr = err;
                                AppendLog("安装包校验未通过: " + err);
                            }
                            return valid;
                        },
                        expectedSha256);

                    if (!ok)
                    {
                        string failMsg = string.IsNullOrEmpty(stubValidationErr)
                            ? "套件升级包下载或 SHA-256 校验失败。"
                            : ("套件升级包校验失败：" + stubValidationErr);
                        AppendLog(failMsg);
                        SetProgress(0, "套件升级包下载或校验失败");
                        SafeUi(delegate
                        {
                            SetUpdateStatusPill("升级失败", failMsg, 3);
                            ShowToast("套件升级包下载或校验失败", true);
                        });
                        return;
                    }

                    bool alreadyAdmin = SystemIntegration.IsAdministrator();
                    string cleanRoot = (_state != null && !string.IsNullOrEmpty(_state.RootDir)) ? _state.RootDir.Trim().TrimEnd('\\') : "";
                    bool launchedNoUac = false;
                    if (!alreadyAdmin && SuiteUpgradeEngine.CanWriteDirectoryNoElevation(_state != null ? _state.ManagerDir : ""))
                    {
                        tmpUpdater = Path.Combine(Path.GetTempPath(), "SongYun-SuiteUpdater-v" + safeVer + "-" + Guid.NewGuid().ToString("N") + ".exe");
                        if (SuiteUpgradeEngine.ExtractSelfUpdaterFromPackage(tmpSetup, tmpUpdater))
                        {
                            SetProgress(88, "SHA-256 与载荷校验通过，正在免提权启动新版原地升级程序...");
                            AppendLog("检测到程序目录具备标准用户写权限，将通过免 UAC 模式原地升级...");
                            var sbNoUac = new StringBuilder();
                            sbNoUac.Append("--apply-suite-upgrade \"--package=").Append(tmpSetup.Replace("\"", "")).Append("\"");
                            sbNoUac.Append(" --wait-pid=").Append(Process.GetCurrentProcess().Id);
                            sbNoUac.Append(" \"--from-version=").Append(ProductIdentity.SuiteVersion.Replace("\"", "")).Append("\"");
                            if (!string.IsNullOrEmpty(cleanRoot))
                            {
                                sbNoUac.Append(" \"--root=").Append(cleanRoot.Replace("\"", "")).Append("\"");
                            }
                            sbNoUac.Append(" --relaunch-manager");
                            try
                            {
                                Process upProc = Process.Start(new ProcessStartInfo
                                {
                                    FileName = tmpUpdater,
                                    Arguments = sbNoUac.ToString(),
                                    UseShellExecute = true
                                });
                                if (upProc != null)
                                {
                                    launchedNoUac = true;
                                }
                            }
                            catch
                            {
                                try { if (File.Exists(tmpUpdater)) File.Delete(tmpUpdater); } catch { }
                                tmpUpdater = "";
                            }
                        }
                        else
                        {
                            tmpUpdater = "";
                        }
                    }

                    if (!launchedNoUac)
                    {
                        SetProgress(88, alreadyAdmin
                            ? "SHA-256 与载荷校验通过，正在启动新版升级程序..."
                            : "SHA-256 与载荷校验通过，请在 UAC 弹窗中允许管理员权限完成升级...");
                        var sbArgs = new StringBuilder();
                        sbArgs.Append("--upgrade-suite --wait-pid=").Append(Process.GetCurrentProcess().Id);
                        sbArgs.Append(" \"--from-version=").Append(ProductIdentity.SuiteVersion.Replace("\"", "")).Append("\"");
                        if (!string.IsNullOrEmpty(cleanRoot))
                        {
                            sbArgs.Append(" \"--root=").Append(cleanRoot.Replace("\"", "")).Append("\"");
                        }
                        sbArgs.Append(" --relaunch-manager");

                        try
                        {
                            var psiUpg = new ProcessStartInfo
                            {
                                FileName = tmpSetup,
                                Arguments = sbArgs.ToString(),
                                UseShellExecute = true
                            };
                            if (!alreadyAdmin)
                            {
                                psiUpg.Verb = "runas";
                            }
                            Process p = Process.Start(psiUpg);
                            if (p == null)
                            {
                                AppendLog("未能启动套件升级程序。");
                                SetProgress(0, "未能启动套件升级程序");
                                SafeUi(delegate { ShowToast("未能启动套件升级程序", true); });
                                return;
                            }
                        }
                        catch (System.ComponentModel.Win32Exception wex)
                        {
                            if (wex.NativeErrorCode == 1223)
                            {
                                AppendLog("您已取消管理员权限授权，套件升级已中止。");
                                SetProgress(0, "已取消套件升级");
                                SafeUi(delegate
                                {
                                    SetUpdateStatusPill("发现套件 v" + info.LatestVersion, "已取消本次升级，可随时重新点击升级", 2);
                                    ShowToast("已取消套件升级", false);
                                });
                                return;
                            }
                            throw;
                        }
                    }

                    launchedInstaller = true;
                    AppendLog("已启动新版升级程序，配置中心即将退出以释放文件锁定...");
                    SafeUi(delegate
                    {
                        _allowCloseWhileBusy = true;
                        Interlocked.Exchange(ref _busyFlag, 0);
                        Close();
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("套件升级异常: " + ex.Message);
                    SetProgress(0, "套件升级异常");
                    SafeUi(delegate { ShowToast("套件升级异常：" + ex.Message, true); });
                }
                finally
                {
                    if (!launchedInstaller)
                    {
                        try { if (File.Exists(tmpSetup)) File.Delete(tmpSetup); } catch { }
                        try { if (!string.IsNullOrEmpty(tmpUpdater) && File.Exists(tmpUpdater)) File.Delete(tmpUpdater); } catch { }
                        EndBusy();
                    }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private bool ApplyScheduledTaskWithFallback(
            string taskName,
            string whichArg,
            string taskArgs,
            bool enable,
            string freq,
            int dayOfWeek,
            int dayOfMonth,
            int intervalHours,
            string triggerTimeHHmm)
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            bool ok = SystemIntegration.SetScheduledTask(
                taskName, exePath, taskArgs, enable, freq, dayOfWeek, dayOfMonth, intervalHours, triggerTimeHHmm, AppendLog);
            if (!ok && !SystemIntegration.IsAdministrator())
            {
                AppendLog("当前权限不足以修改由管理员创建的计划任务，正在尝试提权修改...");
                bool isUpdate = string.Equals(whichArg, "update", StringComparison.OrdinalIgnoreCase);
                string safeFreq = isUpdate ? InstalledState.SanitizeUpdateFreq(freq) : InstalledState.SanitizeSyncFreq(freq);
                int numArg = isUpdate
                    ? (safeFreq == "monthly" ? InstalledState.SanitizeDayOfMonth(dayOfMonth) : InstalledState.SanitizeDayOfWeek(dayOfWeek))
                    : (safeFreq == "hourly" ? InstalledState.SanitizeSyncIntervalHours(intervalHours) : InstalledState.SanitizeDayOfWeek(dayOfWeek));
                string safeTime = InstalledState.SanitizeTimeHHmm(triggerTimeHHmm, isUpdate ? "12:30" : "21:00");
                string argStr = "--set-task " + whichArg + " " + (enable ? "on" : "off");
                if (enable)
                {
                    argStr += " " + safeFreq + " " + numArg + " " + safeTime;
                }
                int code = ManagerProgram.RelaunchElevated(argStr);
                ok = (code == 0);
                AppendLog(ok ? "已提权更新计划任务状态。" : "提权修改计划任务已取消或失败 (" + code + ")。");
            }
            return ok;
        }

        private void OnWeeklyTaskChanged(object sender, EventArgs e)
        {
            if (_suppressTaskEvents) return;
            bool target = _chkWeeklyAutoUpdate.Checked;
            string freq;
            int dow, dom;
            string timeHHmm;
            GetSelectedUpdateSchedule(out freq, out dow, out dom, out timeHHmm);

            if (!TryBeginBusy())
            {
                _suppressTaskEvents = true;
                try { _chkWeeklyAutoUpdate.Checked = _state.AutoUpdateWeekly; }
                finally { _suppressTaskEvents = false; }
                SyncOverviewUpdateControlsFromState();
                return;
            }

            var t = new Thread(delegate()
            {
                try
                {
                    bool ok = ApplyScheduledTaskWithFallback(
                        SystemIntegration.TaskAutoUpdateName,
                        "update",
                        "--auto-update",
                        target,
                        freq,
                        dow,
                        dom,
                        4,
                        timeHHmm);

                    if (ok)
                    {
                        _state.AutoUpdateWeekly = target;
                        if (target)
                        {
                            _state.AutoUpdateFreq = freq;
                            _state.AutoUpdateDayOfWeek = dow;
                            _state.AutoUpdateDayOfMonth = dom;
                            _state.AutoUpdateTime = timeHHmm;
                        }
                        try { SaveStateSafe(); } catch { }
                        SafeUi(delegate
                        {
                            SyncOverviewUpdateControlsFromState();
                            if (_activePageIndex == 0 && !_inLayout) LayoutActivePage();
                            ShowToast(target
                                ? ("已开启定时自动更新：" + InstalledState.FormatUpdateScheduleSummary(freq, dow, dom, timeHHmm))
                                : "已关闭定时自动更新任务", false);
                        });
                    }
                    else
                    {
                        SafeUi(delegate
                        {
                            SyncOverviewUpdateControlsFromState();
                            if (_activePageIndex == 0 && !_inLayout) LayoutActivePage();
                            ShowMsg(
                                "修改「定时自动更新」计划任务未完成（可能需要管理员权限）。",
                                ProductIdentity.ManagerTitleZh,
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        });
                    }
                }
                catch (Exception ex)
                {
                    AppendLog("修改定时自动更新任务异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        SyncOverviewUpdateControlsFromState();
                        if (_activePageIndex == 0 && !_inLayout) LayoutActivePage();
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnApplyUpdateScheduleClick(object sender, EventArgs e)
        {
            if (_chkWeeklyAutoUpdate == null || !_chkWeeklyAutoUpdate.Checked || !_updateSchedDirty) return;
            string freq;
            int dow, dom;
            string timeHHmm;
            GetSelectedUpdateSchedule(out freq, out dow, out dom, out timeHHmm);

            if (!TryBeginBusy()) return;

            var t = new Thread(delegate()
            {
                try
                {
                    bool ok = ApplyScheduledTaskWithFallback(
                        SystemIntegration.TaskAutoUpdateName,
                        "update",
                        "--auto-update",
                        true,
                        freq,
                        dow,
                        dom,
                        4,
                        timeHHmm);

                    if (ok)
                    {
                        _state.AutoUpdateWeekly = true;
                        _state.AutoUpdateFreq = freq;
                        _state.AutoUpdateDayOfWeek = dow;
                        _state.AutoUpdateDayOfMonth = dom;
                        _state.AutoUpdateTime = timeHHmm;
                        try { SaveStateSafe(); } catch { }
                        SafeUi(delegate
                        {
                            SyncOverviewUpdateControlsFromState();
                            if (_activePageIndex == 0 && !_inLayout) LayoutActivePage();
                            ShowToast("已应用自动更新计划：" + InstalledState.FormatUpdateScheduleSummary(freq, dow, dom, timeHHmm), false);
                        });
                    }
                    else
                    {
                        SafeUi(delegate
                        {
                            ShowMsg(
                                "更新「定时自动更新」计划任务未完成（可能需要管理员权限）。",
                                ProductIdentity.ManagerTitleZh,
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        });
                    }
                }
                catch (Exception ex)
                {
                    AppendLog("应用自动更新计划异常: " + ex.Message);
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnMirrorChanged(object sender, EventArgs e)
        {
            if (_suppressMirrorEvents || _segMirrorMode == null) return;
            if (_segMirrorMode.SelectedIndex == 1) _state.MirrorMode = "github";
            else if (_segMirrorMode.SelectedIndex == 2) _state.MirrorMode = "custom";
            else _state.MirrorMode = "auto";
            if (_lblMirrorSub != null) _lblMirrorSub.Text = GetMirrorModeSubtitle(_state.MirrorMode);
            bool showCustom = (_state.MirrorMode == "custom");
            if (_lblCustomMirror != null) _lblCustomMirror.Visible = showCustom;
            if (_txtCustomMirror != null) _txtCustomMirror.Visible = showCustom;
            LayoutActivePage();
            try { SaveStateSafe(); } catch { }
        }

        private void RunDeployAsync()
        {
            if (!TryBeginBusy()) return;
            SetProgress(20, "正在同步托管配置并重新部署小狼毫...");
            var t = new Thread(delegate()
            {
                try
                {
                    _state.ConfigSchemaVersion = Math.Max(10, _state.ConfigSchemaVersion);
                    _state.NormalizeQuickTools();
                    _state.NormalizeHotkeys();
                    ConfigGenerator.ReconcileGrammarStateWithDisk(_state);
                    _state.PerfProfile = _state.DetectPerfProfile();
                    ConfigGenerator.ApplyAllCustomConfigs(_state);
                    SaveStateSafe();
                    SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                    AppendLog("已同步最新托管配置（*.custom.yaml / suite_*.lua），开始重新部署小狼毫...");

                    bool ok = SystemIntegration.DeployWeasel(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog);
                    if (ok)
                    {
                        SystemIntegration.RestartWeaselServer(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog);
                        SystemIntegration.VerifyGrammarDeploymentState(_state, AppendLog);
                    }
                    else if (_state.HighPriorityServer)
                    {
                        SystemIntegration.BoostWeaselServerPriority(AppendLog);
                    }
                    if (_state.WarmupCache)
                    {
                        double mb, sec;
                        SystemIntegration.WarmupRimeCache(_state, AppendLog, out mb, out sec);
                    }
                    SafeUi(delegate
                    {
                        if (ok)
                        {
                            _hasConfigDrift = false;
                            _configDriftReason = "";
                        }
                        SetProgress(100, ok ? "重新部署成功" : "重新部署完成（请查看日志）");
                        ShowToast(ok ? "托管配置已同步，小狼毫已重新部署并重启服务" : "重新部署返回异常，请检查日志", !ok);
                        RefreshFooterDirtyState();
                        RefreshOverviewLabels();
                        UpdateSidebarEngineStatusAsync();
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("重新部署异常: " + ex.Message);
                    SetProgress(0, "重新部署出现异常");
                    SafeUi(delegate { ShowToast("重新部署出现异常", true); });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SaveAllConfigAndDeployAsync(bool fromPerfTab)
        {
            if (!TryBeginBusy()) return;

            _state.ConfigSchemaVersion = 10;
            if (_pageBuilt[2])
            {
                _state.ThemePreset = InstalledState.SanitizeThemePreset(_selectedSkinId);
                _state.LabelFormatStyle = (_segLabelFmt != null && _segLabelFmt.SelectedIndex == 0) ? "nodot" : "dot";
                _state.HoverType = (_segHoverType != null && _segHoverType.SelectedIndex == 1) ? "hilite"
                    : ((_segHoverType != null && _segHoverType.SelectedIndex == 2) ? "none" : "semi_hilite");
                _state.HorizontalLayout = _segHorizontal.SelectedIndex != 1;
                _state.PageSize = _segPageSize.SelectedIndex == 1 ? 7 : (_segPageSize.SelectedIndex == 2 ? 9 : 5);
                _state.FontPoint = _sldFontPoint.Value;
                _state.CornerRadius = _sldCornerRadius.Value;
                _state.ShadowRadius = _sldShadowRadius.Value;
                _state.PaddingPreset = (_segPaddingPreset != null && _segPaddingPreset.SelectedIndex >= 0 && _segPaddingPreset.SelectedIndex < PaddingPresets.Length)
                    ? PaddingPresets[_segPaddingPreset.SelectedIndex] : "balanced";
                _state.InlinePreedit = _chkInlinePreedit.Checked;
                _state.EmojiEnabled = _chkEmoji.Checked;
            }

            if (_pageBuilt[3])
            {
                _state.ShiftLeftAction = (_cmbShiftL.SelectedIndex >= 0 && _cmbShiftL.SelectedIndex < ShiftActions.Length)
                    ? ShiftActions[_cmbShiftL.SelectedIndex] : "commit_code";
                _state.ShiftRightAction = (_cmbShiftR.SelectedIndex >= 0 && _cmbShiftR.SelectedIndex < ShiftActions.Length)
                    ? ShiftActions[_cmbShiftR.SelectedIndex] : "noop";
                _state.CapsLockAction = (_cmbCapsLock.SelectedIndex >= 0 && _cmbCapsLock.SelectedIndex < CapsActions.Length)
                    ? CapsActions[_cmbCapsLock.SelectedIndex] : "clear";
                _state.AsciiTipStyle = (_segAsciiTipStyle != null && _segAsciiTipStyle.SelectedIndex >= 0 && _segAsciiTipStyle.SelectedIndex < AsciiTipStyles.Length)
                    ? AsciiTipStyles[_segAsciiTipStyle.SelectedIndex] : "bilingual";
                _state.AsciiTipDurationMs = _sldAsciiTipDuration != null
                    ? InstalledState.SanitizeAsciiTipDurationMs(_sldAsciiTipDuration.Value)
                    : InstalledState.SanitizeAsciiTipDurationMs(_state.AsciiTipDurationMs);

                if (_hkDeleteCand != null) _state.HotkeyDeleteCandidate = _hkDeleteCand.HotkeyCanonical;
                if (_hkCompanionPopover != null) _state.HotkeyCompanionPopover = _hkCompanionPopover.HotkeyCanonical;
                if (_cmbPagePreset != null) _state.HotkeyPagePreset = GetSelectedPairPreset(_cmbPagePreset, HotkeyHelper.PagePresetKeys, "minus_equal");
                if (_cmbSelectCharPreset != null) _state.HotkeySelectCharPreset = GetSelectedPairPreset(_cmbSelectCharPreset, HotkeyHelper.SelectCharPresetKeys, "bracket");
                if (_hkTraditionalize != null) _state.HotkeyTraditionalize = _hkTraditionalize.HotkeyCanonical;
                if (_hkAsciiPunct != null) _state.HotkeyAsciiPunct = _hkAsciiPunct.HotkeyCanonical;
                if (_hkFullShape != null) _state.HotkeyFullShape = _hkFullShape.HotkeyCanonical;
                if (_hkSwitcher != null) _state.HotkeySwitcher = _hkSwitcher.HotkeyCanonical;
                _state.NormalizeHotkeys();

                _state.TerminalAsciiMode = _cardAppPresets[0] != null && _cardAppPresets[0].Selected;
                _state.EditorAsciiMode = _cardAppPresets[1] != null && _cardAppPresets[1].Selected;
                _state.RemoteAsciiMode = _cardAppPresets[2] != null && _cardAppPresets[2].Selected;
                _state.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(_pendingCustomApps);
            }

            if (_pageBuilt[1])
            {
                _state.EnginePipelineMode = (_segEnginePipeline != null && _segEnginePipeline.SelectedIndex == 1) ? "cpp" : "fast";
                _state.DictScale = (_segDictScale != null && _segDictScale.SelectedIndex == 1) ? "slim" : "full";
                _state.RadicalLookupEnabled = _chkRadicalLookup != null ? _chkRadicalLookup.Checked : _state.RadicalLookupEnabled;
                _state.TraditionalizeEnabled = _chkTraditionalize != null ? _chkTraditionalize.Checked : _state.TraditionalizeEnabled;
                _state.DisableSuperAbbrev = _chkSuperAbbrev != null ? !_chkSuperAbbrev.Checked : _state.DisableSuperAbbrev;
                _state.WordCompletionEnabled = _chkWordCompletion != null ? _chkWordCompletion.Checked : _state.WordCompletionEnabled;
                _state.SpellingTypoTolerance = _chkTypoTolerance != null ? _chkTypoTolerance.Checked : _state.SpellingTypoTolerance;

                _state.GrammarEnabled = _chkGrammarEnabled.Checked && SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
                _state.CollocationMaxLength = _sldCollocMax.Value;
                _state.MaxHomophones = _sldMaxHomophones.Value;
                _state.MaxHomographs = _sldMaxHomographs.Value;
                _state.ContextualSuggestions = _chkContextual.Checked;
                _state.WarmupCache = _chkWarmupCache.Checked;
                _state.HighPriorityServer = _chkHighPriority.Checked;
                _state.SlimFontChain = _chkSlimFontChain != null ? _chkSlimFontChain.Checked : _state.SlimFontChain;
            }
            ConfigGenerator.ReconcileGrammarStateWithDisk(_state);
            _state.PerfProfile = _state.DetectPerfProfile();

            if (_pageBuilt[4] && _toolRows.Count >= 8)
            {
                _state.ToolDateEnabled = _toolRows[0].Toggle.Checked;
                _state.ToolDateTrigger = SanitizeToolTriggerValue(_toolRows[0], _toolRows[0].TxtTrigger.Text);
                _state.ToolTimeEnabled = _toolRows[1].Toggle.Checked;
                _state.ToolTimeTrigger = SanitizeToolTriggerValue(_toolRows[1], _toolRows[1].TxtTrigger.Text);
                _state.ToolWeekEnabled = _toolRows[2].Toggle.Checked;
                _state.ToolWeekTrigger = SanitizeToolTriggerValue(_toolRows[2], _toolRows[2].TxtTrigger.Text);
                _state.ToolLunarEnabled = _toolRows[3].Toggle.Checked;
                _state.ToolLunarTrigger = SanitizeToolTriggerValue(_toolRows[3], _toolRows[3].TxtTrigger.Text);
                _state.ToolNumberEnabled = _toolRows[4].Toggle.Checked;
                _state.ToolNumberTrigger = SanitizeToolTriggerValue(_toolRows[4], _toolRows[4].TxtTrigger.Text);
                _state.ToolCalcEnabled = _toolRows[5].Toggle.Checked;
                _state.ToolCalcTrigger = SanitizeToolTriggerValue(_toolRows[5], _toolRows[5].TxtTrigger.Text);
                _state.ToolUuidEnabled = _toolRows[6].Toggle.Checked;
                _state.ToolUuidTrigger = SanitizeToolTriggerValue(_toolRows[6], _toolRows[6].TxtTrigger.Text);
                _state.ToolUnicodeEnabled = _toolRows[7].Toggle.Checked;
                _state.ToolUnicodeTrigger = SanitizeToolTriggerValue(_toolRows[7], _toolRows[7].TxtTrigger.Text);
                _state.NormalizeQuickTools();
                LoadToolsControlsFromState();
            }

            SetFooterStatus("正在写入配置并重新部署...");
            try
            {
                if (_pageBuilt[4] && _phrasesDirty && _customPhraseDoc != null)
                {
                    CustomPhraseStore.Save(_state.UserDataDir, _customPhraseDoc);
                    _phrasesDirty = false;
                }
                ConfigGenerator.ApplyAllCustomConfigs(_state);
                SaveStateSafe();
                _hasConfigDrift = false;
                _configDriftReason = "";
                SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                if (_pageBuilt[6]) SyncCompanionControlsFromState();
                _hasUnsavedConfig = false;
                RefreshOverviewLabels();
            }
            catch (Exception ex)
            {
                AppendLog("写入配置文件失败: " + ex.Message);
                SetFooterStatus("保存失败：" + ex.Message);
                EndBusy();
                ShowMsg("保存配置失败：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool needWarmupTask = _state.WarmupCache || _state.HighPriorityServer;
            bool applyHighPrio = _state.HighPriorityServer;
            bool applyWarmup = _state.WarmupCache;
            AppendLog("已写入配置（档位：" + InstalledState.GetPerfProfileDisplayName(_state.PerfProfile) + "），开始重新部署...");

            var t = new Thread(delegate()
            {
                try
                {
                    bool needTaskSync = SystemIntegration.IsScheduledTaskEnabled(SystemIntegration.TaskWarmupName) != needWarmupTask;
                    bool needIfeoSync = (SystemIntegration.IsWeaselServerIfeoPriorityEnabled() != applyHighPrio);

                    if (needIfeoSync && SystemIntegration.SetWeaselServerIfeoPriority(applyHighPrio, AppendLog))
                    {
                        needIfeoSync = false;
                    }
                    else if (!fromPerfTab && SystemIntegration.IsAdministrator() &&
                             SystemIntegration.IsWeaselServerIfeoPriorityEnabled() != applyHighPrio)
                    {
                        SystemIntegration.SetWeaselServerIfeoPriority(applyHighPrio, AppendLog);
                    }

                    if (needTaskSync)
                    {
                        string selfExe = Assembly.GetExecutingAssembly().Location;
                        if (SystemIntegration.SetLogonWarmupTask(selfExe, needWarmupTask, AppendLog))
                        {
                            needTaskSync = false;
                        }
                    }

                    if ((needIfeoSync || needTaskSync) && !SystemIntegration.IsAdministrator())
                    {
                        if (needIfeoSync && needTaskSync)
                        {
                            AppendLog("正在请求管理员权限以同步内核级 IFEO 持久提权与预热计划任务...");
                            int eCode = ManagerProgram.RelaunchElevated(
                                "--set-priority " + (applyHighPrio ? "on" : "off") + " " + (needWarmupTask ? "on" : "off"));
                            AppendLog(eCode == 0 ? "已提权同步 IFEO 持久提权与预热任务。" : "系统级提权/任务未完全更新 (" + eCode + ")，将仅使用运行时提权。");
                        }
                        else if (needIfeoSync)
                        {
                            AppendLog("正在请求管理员权限以写入内核级 IFEO 持久提权...");
                            int pCode = ManagerProgram.RelaunchElevated("--set-priority " + (applyHighPrio ? "on" : "off"));
                            AppendLog(pCode == 0 ? "已提权同步内核级 IFEO 持久提权。" : "IFEO 持久提权未更新 (" + pCode + ")，将仅使用运行时提权。");
                        }
                        else
                        {
                            AppendLog("当前权限不足以修改开机预热任务，正在尝试提权更新...");
                            int tCode = ManagerProgram.RelaunchElevated("--set-task warmup " + (needWarmupTask ? "on" : "off"));
                            AppendLog(tCode == 0 ? "已提权更新开机预热任务。" : "开机预热任务未更新 (" + tCode + ")。");
                        }
                    }

                    bool ok = SystemIntegration.DeployWeasel(_state.WeaselDir, _state.RootDir, applyHighPrio, AppendLog);
                    bool gramVerified = true;
                    if (ok)
                    {
                        SystemIntegration.RestartWeaselServer(_state.WeaselDir, _state.RootDir, applyHighPrio, AppendLog);
                        gramVerified = SystemIntegration.VerifyGrammarDeploymentState(_state, AppendLog);
                    }
                    else if (applyHighPrio)
                    {
                        SystemIntegration.BoostWeaselServerPriority(AppendLog);
                    }
                    if (applyWarmup)
                    {
                        double mb, sec;
                        SystemIntegration.WarmupRimeCache(_state, AppendLog, out mb, out sec);
                    }

                    SafeUi(delegate
                    {
                        RefreshOverviewLabels();
                        if (_pageBuilt[1]) UpdateGrammarCardUi();
                        UpdateSidebarEngineStatusAsync();
                        if (ok && gramVerified)
                        {
                            ClearConfigDirty();
                            string okText = "已应用并重新部署生效 (" + DateTime.Now.ToString("HH:mm:ss") + ")";
                            SetFooterStatus(okText);
                            ShowToast("配置已应用并重新部署生效", false);
                        }
                        else if (ok)
                        {
                            ClearConfigDirty();
                            SetFooterStatus("已部署，但万象模型状态核验提示异常");
                            ShowToast("配置已部署，但模型状态核验异常，请查看日志", true);
                        }
                        else
                        {
                            SetFooterStatus("已保存，但部署返回异常");
                            ShowMsg("设置已保存，但重新部署返回异常，请打开日志或诊断页检查。", ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("重新部署异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetFooterStatus("部署异常：" + ex.Message);
                        ShowMsg("配置已保存，但部署时发生异常：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnTestWebDavClick(object sender, EventArgs e)
        {
            string url = (_txtWebDavUrl.Text ?? "").Trim();
            string remoteDir = (_txtWebDavRemoteDir.Text ?? "").Trim();
            string user = _txtWebDavUser.Text ?? "";
            string pass = _txtWebDavPass.Text ?? "";
            bool allowInsecure = _chkWebDavInsecure.Checked;

            Uri bUri, rUri;
            string preErr;
            if (!WebDavSyncClient.BuildEffectiveRootUri(url, remoteDir, out bUri, out rUri, out preErr))
            {
                ShowMsg(preErr, "WebDAV 连接参数无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!TryBeginBusy()) return;
            _lblSyncStatus.Text = "正在测试 WebDAV 连接...";
            _toolTip.SetToolTip(_lblSyncStatus, _lblSyncStatus.Text);
            SetFooterStatus("正在测试 WebDAV 连接...");

            var t = new Thread(delegate()
            {
                try
                {
                    string msg;
                    bool ok = WebDavSyncClient.TestConnection(url, remoteDir, user, pass, allowInsecure, out msg);
                    SafeUi(delegate
                    {
                        _lblSyncStatus.Text = ok ? "WebDAV 连接测试通过" : "WebDAV 测试失败";
                        _toolTip.SetToolTip(_lblSyncStatus, msg);
                        SetFooterStatus(_lblSyncStatus.Text);
                        ShowMsg(msg, "WebDAV 连接测试", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    });
                }
                catch (Exception ex)
                {
                    SafeUi(delegate
                    {
                        _lblSyncStatus.Text = "WebDAV 测试异常";
                        SetFooterStatus(_lblSyncStatus.Text);
                        ShowMsg("测试连接时发生异常：" + ex.Message, "WebDAV 连接测试", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnApplyAndSyncClick(object sender, EventArgs e)
        {
            SaveSyncConfigAsync(true);
        }

        private void OnSaveSyncOnlyClick(object sender, EventArgs e)
        {
            SaveSyncConfigAsync(false);
        }

        private void SaveSyncConfigAsync(bool executeSyncNow)
        {
            string mode = GetSelectedSyncMode();
            string normSyncDir = _state.SyncDir ?? "";
            string normRemoteDir = _state.WebDavRemoteDir ?? "RimeSync";

            if (mode == "folder")
            {
                string rawDir = (_txtSyncDir.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(rawDir))
                {
                    ShowMsg("请选择本地云盘同步文件夹；如果不再同步，请将同步方式切换为「纯本地（不同步）」。", "缺少同步目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string syncErr;
                if (!SystemIntegration.ValidateSyncDir(rawDir, _state.UserDataDir, out normSyncDir, out syncErr))
                {
                    ShowMsg(syncErr, "同步目录无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            else if (mode == "webdav")
            {
                Uri bUri, rUri;
                string davErr;
                if (!WebDavSyncClient.BuildEffectiveRootUri(_txtWebDavUrl.Text, _txtWebDavRemoteDir.Text, out bUri, out rUri, out davErr))
                {
                    ShowMsg(davErr, "WebDAV 配置无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string unusedErr;
                WebDavSyncClient.NormalizeRemoteDir(_txtWebDavRemoteDir.Text, out normRemoteDir, out unusedErr);
            }

            if (!TryBeginBusy()) return;

            string rawId = _txtInstallId.Text.Trim();
            if (string.IsNullOrEmpty(rawId))
            {
                rawId = InstalledState.MakeSafeInstallationId(Environment.MachineName);
            }
            else
            {
                rawId = System.Text.RegularExpressions.Regex.Replace(rawId, @"[^A-Za-z0-9_\-]", "-").Trim('-');
                if (string.IsNullOrEmpty(rawId)) rawId = InstalledState.MakeSafeInstallationId(Environment.MachineName);
            }
            _state.InstallationId = rawId;
            if (_txtInstallId.Text.Trim() != _state.InstallationId)
            {
                _txtInstallId.Text = _state.InstallationId;
            }

            _state.ConfigSchemaVersion = Math.Max(10, _state.ConfigSchemaVersion);
            _state.SyncMode = mode;

            if (mode == "folder")
            {
                _state.SyncDir = normSyncDir;
                _txtSyncDir.Text = normSyncDir;
            }
            else if (mode == "webdav")
            {
                int pIdx = _cmbWebDavPreset.SelectedIndex;
                _state.WebDavPreset = (pIdx >= 0 && pIdx < WebDavPresetKeys.Length) ? WebDavPresetKeys[pIdx] : "custom";
                _state.WebDavUrl = (_txtWebDavUrl.Text ?? "").Trim();
                _state.WebDavRemoteDir = normRemoteDir;
                _txtWebDavRemoteDir.Text = normRemoteDir;
                _state.WebDavUsername = _txtWebDavUser.Text ?? "";
                string enteredPass = _txtWebDavPass.Text ?? "";
                if (_webDavDecryptFailed && string.IsNullOrEmpty(enteredPass))
                {
                    AppendLog("保留原有已加密的 WebDAV 密码（未能解密旧凭据且未输入新密码）。");
                }
                else
                {
                    _state.WebDavPasswordEncrypted = SecretStore.ProtectString(enteredPass);
                    _webDavDecryptFailed = false;
                }
                _state.WebDavAllowInsecureCert = _chkWebDavInsecure.Checked;
            }

            string syncFreq;
            int syncHours, syncDow;
            string syncTimeHHmm;
            GetSelectedSyncSchedule(out syncFreq, out syncHours, out syncDow, out syncTimeHHmm);
            _state.AutoSyncFreq = syncFreq;
            _state.AutoSyncIntervalHours = syncHours;
            _state.AutoSyncDayOfWeek = syncDow;
            _state.AutoSyncTime = syncTimeHHmm;

            if (mode == "local")
            {
                _state.AutoSyncDaily = false;
                _chkDailySync.Checked = false;
            }
            else
            {
                _state.AutoSyncDaily = _chkDailySync.Checked;
            }

            string effectiveSyncDir = _state.GetEffectiveSyncDir();
            try
            {
                ConfigGenerator.WriteInstallationYaml(_state.UserDataDir, _state.InstallationId, effectiveSyncDir, _state.WeaselVersion);
                SaveStateSafe();
                UpdateSyncModeUi();
            }
            catch (Exception ex)
            {
                EndBusy();
                ShowMsg("保存同步配置失败：" + ex.Message, "多端同步", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool enableTask = _state.AutoSyncDaily && mode != "local" && _state.IsSyncConfigured();
            bool runNow = executeSyncNow && mode != "local";
            _lblSyncStatus.Text = mode == "local"
                ? "正在切换为纯本地模式..."
                : (runNow ? "正在配置同步任务并执行同步..." : "正在保存配置并更新定时同步任务...");
            SetFooterStatus(_lblSyncStatus.Text);

            var t = new Thread(delegate()
            {
                try
                {
                    bool taskOk = ApplyScheduledTaskWithFallback(
                        SystemIntegration.TaskAutoSyncName,
                        "sync",
                        "--auto-sync",
                        enableTask,
                        syncFreq,
                        syncDow,
                        1,
                        syncHours,
                        syncTimeHHmm);
                    if (!taskOk && enableTask)
                    {
                        _state.AutoSyncDaily = false;
                        try { SaveStateSafe(); } catch { }
                        SafeUi(delegate
                        {
                            _chkDailySync.Checked = false;
                            UpdateSyncModeUi();
                        });
                    }

                    if (mode == "local")
                    {
                        SafeUi(delegate
                        {
                            _lblSyncStatus.Text = "已切换为纯本地模式（无云同步）";
                            _toolTip.SetToolTip(_lblSyncStatus, _lblSyncStatus.Text);
                            SetFooterStatus(_lblSyncStatus.Text);
                            ShowToast("已切换为纯本地模式，配置已保存", false);
                        });
                        return;
                    }

                    if (!runNow)
                    {
                        SafeUi(delegate
                        {
                            string schedSummary = InstalledState.FormatSyncScheduleSummary(syncFreq, syncHours, syncDow, syncTimeHHmm);
                            string msg = enableTask
                                ? "同步配置已保存，将按计划（" + schedSummary + "）自动静默同步。"
                                : "同步配置已保存（未启用定时同步）。";
                            _lblSyncStatus.Text = msg;
                            _toolTip.SetToolTip(_lblSyncStatus, msg);
                            SetFooterStatus(msg);
                            ShowToast(msg, false);
                        });
                        return;
                    }

                    string resultSummary, compactSummary;
                    bool ok = ExecuteSyncNowOnWorker(out resultSummary, out compactSummary);

                    if (ok)
                    {
                        _state.LastSyncUtc = DateTime.UtcNow.ToString("o");
                        _state.LastSyncSummary = compactSummary ?? "";
                        SaveStateSafe();
                    }
                    SafeUi(delegate
                    {
                        _lblSyncStatus.Text = ok
                            ? FormatSyncStatusDisplay(true)
                            : "同步未完成，请检查详情";
                        _toolTip.SetToolTip(_lblSyncStatus, ok ? _lblSyncStatus.Text : resultSummary);
                        SetFooterStatus(_lblSyncStatus.Text);
                        if (ok)
                        {
                            ShowToast(resultSummary, false);
                        }
                        else
                        {
                            ShowMsg(resultSummary, "多端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("多端同步异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        _lblSyncStatus.Text = "同步异常：" + ex.Message;
                        _toolTip.SetToolTip(_lblSyncStatus, ex.Message);
                        SetFooterStatus(_lblSyncStatus.Text);
                        ShowMsg("同步时发生异常：" + ex.Message, "多端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void ExecuteRestartWeaselAsync()
        {
            if (!TryBeginBusy()) return;
            SetFooterStatus("正在重启小狼毫服务...");
            var t = new Thread(delegate()
            {
                try
                {
                    SystemIntegration.StopWeasel(_state.WeaselDir, AppendLog);
                    SystemIntegration.StartWeasel(_state.WeaselDir);
                    Thread.Sleep(500);
                    if (_state.HighPriorityServer) SystemIntegration.BoostWeaselServerPriority(AppendLog);
                    AppendLog("已重启小狼毫服务进程 (WeaselServer.exe)。");
                    SafeUi(delegate
                    {
                        SetFooterStatus("小狼毫服务已重启");
                        ShowToast("小狼毫服务已重启", false);
                        UpdateSidebarEngineStatusAsync();
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("重启小狼毫服务失败: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetFooterStatus("重启服务失败");
                        ShowToast("重启服务失败：" + ex.Message, true);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void ExecuteFixAclAsync()
        {
            if (!TryBeginBusy()) return;
            SetFooterStatus("正在修复目录权限与注册表...");
            var t = new Thread(delegate()
            {
                try
                {
                    if (SystemIntegration.IsAdministrator())
                    {
                        _state.WeaselDir = SystemIntegration.ResolveWeaselDir(_state.WeaselDir, _state.RootDir);
                        SystemIntegration.GrantUserWritePermissions(_state.UserDataDir, AppendLog);
                        SystemIntegration.GrantUserWritePermissions(_state.ManagerDir, AppendLog);
                        SystemIntegration.SetRimeUserDirRegistry(_state.UserDataDir);
                        SystemIntegration.SetupStartMenuShortcuts(_state);
                        SystemIntegration.RegisterCleanUninstall(_state);
                        SystemIntegration.ConfigureWindowsDefenderExclusions(_state.RootDir, true, AppendLog);
                        SystemIntegration.SetLogonWarmupTask(Assembly.GetExecutingAssembly().Location, _state.WarmupCache || _state.HighPriorityServer, AppendLog);
                        SaveStateSafe();
                        AppendLog("权限、RimeUserDir 注册表与快捷方式已修复。");
                        SafeUi(delegate
                        {
                            RefreshOverviewLabels();
                            SetFooterStatus("环境权限与注册表已修复");
                            ShowToast("目录权限、注册表与快捷方式已修复完成", false);
                        });
                    }
                    else
                    {
                        int code = ManagerProgram.RelaunchElevated("--fix-acl");
                        if (code == 0)
                        {
                            InstalledState reloaded = JsonHelper.LoadState(_statePath);
                            if (reloaded != null && !string.IsNullOrEmpty(reloaded.WeaselDir))
                            {
                                _state.WeaselDir = reloaded.WeaselDir;
                            }
                            AppendLog("已提权完成权限与注册表修复。");
                            SafeUi(delegate
                            {
                                RefreshOverviewLabels();
                                SetFooterStatus("已提权完成环境修复");
                                ShowToast("已提权完成目录权限、注册表与快捷方式修复", false);
                            });
                        }
                        else
                        {
                            AppendLog("已取消或修复失败 (" + code + ")。");
                            SafeUi(delegate
                            {
                                SetFooterStatus("修复已取消或失败 (" + code + ")");
                                ShowToast("权限修复未完成 (" + code + ")", true);
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppendLog("修复过程出错: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetFooterStatus("修复失败：" + ex.Message);
                        ShowMsg("修复失败：" + ex.Message, "环境修复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private bool ExecuteSyncNowOnWorker(out string resultSummary, out string compactSummary)
        {
            string mode = InstalledState.SanitizeSyncMode(_state.SyncMode, _state.SyncDir);
            if (mode == "webdav")
            {
                return WebDavSyncClient.ExecuteFullWebDavSync(_state, AppendLog, out resultSummary, out compactSummary);
            }
            string effectiveSyncDir = _state.GetEffectiveSyncDir();
            CloudSyncDetector.PinCloudFolderLocally(effectiveSyncDir, AppendLog);
            ConfigGenerator.WriteInstallationYaml(_state.UserDataDir, _state.InstallationId, effectiveSyncDir, _state.WeaselVersion);
            bool ok = SystemIntegration.SyncWeasel(_state.WeaselDir, _state.RootDir, AppendLog);
            if (ok)
            {
                compactSummary = CloudSyncDetector.BuildFolderSyncSummary(effectiveSyncDir, _state.InstallationId);
                resultSummary = "本地云盘目录双向同步成功（" + compactSummary + "）";
            }
            else
            {
                compactSummary = "";
                resultSummary = "同步未完成，请检查日志";
            }
            return ok;
        }

        private void OnOverviewQuickSyncClick()
        {
            if (!_state.IsSyncConfigured())
            {
                SelectPage(5);
                ShowToast("尚未配置多端云同步，已为你打开「多端同步」页", false);
                return;
            }
            if (!TryBeginBusy()) return;

            SetFooterStatus("正在同步个人词库...");
            var t = new Thread(delegate()
            {
                try
                {
                    string resultSummary, compactSummary;
                    bool ok = ExecuteSyncNowOnWorker(out resultSummary, out compactSummary);
                    if (ok)
                    {
                        _state.LastSyncUtc = DateTime.UtcNow.ToString("o");
                        _state.LastSyncSummary = compactSummary ?? "";
                        SaveStateSafe();
                    }
                    SafeUi(delegate
                    {
                        if (_pageBuilt[5] && _lblSyncStatus != null)
                        {
                            _lblSyncStatus.Text = ok
                                ? FormatSyncStatusDisplay(true)
                                : "同步未完成，请检查详情";
                            _toolTip.SetToolTip(_lblSyncStatus, ok ? _lblSyncStatus.Text : resultSummary);
                        }
                        SetFooterStatus(ok ? FormatSyncStatusDisplay(true) : "同步未完成");
                        if (ok) ShowToast(resultSummary, false);
                        else ShowMsg(resultSummary, "多端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("快捷同步异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetFooterStatus("同步异常：" + ex.Message);
                        ShowMsg("同步时发生异常：" + ex.Message, "多端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnExportBackupConfigClick()
        {
            if (Thread.VolatileRead(ref _busyFlag) != 0) return;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "一键备份小狼毫配置与词库";
                dlg.Filter = "小狼毫配置备份 (*.zip)|*.zip";
                dlg.InitialDirectory = Directory.Exists(desktop) ? desktop : _state.RootDir;
                dlg.FileName = "Rime配置备份_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                string targetZip = dlg.FileName;
                if (!TryBeginBusy()) return;

                ReloadCompanionRuntimeFromDisk();
                SetFooterStatus("正在导出便携配置备份...");
                var t = new Thread(delegate()
                {
                    try
                    {
                        ConfigBackupSummary summary;
                        ConfigBackupHelper.ExportBackupZip(_state, targetZip, AppendLog, out summary);
                        AppendLog("已导出便携配置备份至: " + targetZip);
                        SafeUi(delegate
                        {
                            string msg = string.Format("已保存配置备份（{0} 条短语 · {1} 组自造词）", summary.PhraseCount, summary.UserDbCount);
                            SetFooterStatus(msg);
                            ShowToast("配置备份导出完成", false);
                            DialogResult openAsk = ShowMsg(
                                "配置备份已保存至：\r\n" + targetZip + "\r\n\r\n" +
                                string.Format("包含外观/按键/性能设置、自定义短语（{0} 条）及个人自造词（{1} 组），已自动脱敏本机路径与 WebDAV 密码。\r\n\r\n是否打开文件所在位置？",
                                    summary.PhraseCount, summary.UserDbCount),
                                "一键备份配置",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Information);
                            if (openAsk == DialogResult.Yes)
                            {
                                try { Process.Start("explorer.exe", "/select,\"" + targetZip + "\""); } catch { }
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        AppendLog("导出配置备份失败: " + ex.Message);
                        SafeUi(delegate
                        {
                            SetFooterStatus("备份失败：" + ex.Message);
                            ShowMsg("导出配置备份失败：" + ex.Message, "一键备份配置", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                    finally
                    {
                        EndBusy();
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
        }

        private void OnImportBackupConfigClick()
        {
            if (Thread.VolatileRead(ref _busyFlag) != 0) return;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择小狼毫配置备份文件";
                dlg.Filter = "小狼毫配置备份 (*.zip)|*.zip";
                dlg.InitialDirectory = Directory.Exists(desktop) ? desktop : _state.RootDir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                string srcZip = dlg.FileName;
                ConfigBackupSummary preview;
                try
                {
                    preview = ConfigBackupHelper.InspectBackupZip(srcZip);
                }
                catch (Exception ex)
                {
                    ShowMsg("无法识别或校验该备份文件：\r\n" + ex.Message, "导入配置备份", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string createdDisp = string.IsNullOrEmpty(preview.CreatedUtc) ? "未知" : FormatLocalTime(preview.CreatedUtc);
                string askText = string.Format(
                    "确认从以下备份恢复小狼毫配置与个人词库？\r\n\r\n" +
                    "• 备份文件：{0}\r\n" +
                    "• 备份时间：{1}\r\n" +
                    "• 来源设备：{2}\r\n" +
                    "• 内含词库：{3} 组自造词{4}\r\n\r\n" +
                    "恢复后将自动保留本机安装路径、云同步/WebDAV 凭据及当前桌宠位置，并立即重新部署生效。",
                    Path.GetFileName(srcZip),
                    createdDisp,
                    string.IsNullOrEmpty(preview.SourceMachine) ? "未知" : preview.SourceMachine,
                    preview.UserDbCount,
                    preview.PhraseCount > 0 ? (" · 约 " + preview.PhraseCount + " 条短语") : "");

                if (ShowMsg(askText, "导入配置备份", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    return;
                }

                if (!TryBeginBusy()) return;
                SetFooterStatus("正在从备份恢复配置与词库...");
                var t = new Thread(delegate()
                {
                    bool stoppedWeasel = false;
                    try
                    {
                        SystemIntegration.StopWeasel(_state.WeaselDir, AppendLog);
                        stoppedWeasel = true;
                        ConfigBackupSummary imported;
                        ConfigBackupHelper.ImportBackupZip(srcZip, _state, AppendLog, out imported);
                        ConfigGenerator.ReconcileGrammarStateWithDisk(_state);
                        ConfigGenerator.ApplyAllCustomConfigs(_state);
                        SaveStateSafe(true, false);

                        string selfExe = Assembly.GetExecutingAssembly().Location;
                        bool needIfeo = SystemIntegration.IsWeaselServerIfeoPriorityEnabled() != _state.HighPriorityServer;
                        bool needWarmup = _state.WarmupCache || _state.HighPriorityServer;
                        bool elevPerfNeeded = false;
                        if (needIfeo && !SystemIntegration.SetWeaselServerIfeoPriority(_state.HighPriorityServer, AppendLog))
                        {
                            elevPerfNeeded = true;
                        }
                        if (!SystemIntegration.SetLogonWarmupTask(selfExe, needWarmup, AppendLog))
                        {
                            elevPerfNeeded = true;
                        }
                        if (elevPerfNeeded && !SystemIntegration.IsAdministrator())
                        {
                            AppendLog("正在尝试提权同步系统服务优先级与预热任务...");
                            ManagerProgram.RelaunchElevated("--apply-performance");
                        }

                        ApplyScheduledTaskWithFallback(
                            SystemIntegration.TaskAutoUpdateName,
                            "update",
                            "--auto-update",
                            _state.AutoUpdateWeekly,
                            _state.AutoUpdateFreq,
                            _state.AutoUpdateDayOfWeek,
                            _state.AutoUpdateDayOfMonth,
                            4,
                            _state.AutoUpdateTime);
                        bool enableSync = _state.AutoSyncDaily && _state.IsSyncConfigured();
                        ApplyScheduledTaskWithFallback(
                            SystemIntegration.TaskAutoSyncName,
                            "sync",
                            "--auto-sync",
                            enableSync,
                            _state.AutoSyncFreq,
                            _state.AutoSyncDayOfWeek,
                            1,
                            _state.AutoSyncIntervalHours,
                            InstalledState.SanitizeTimeHHmm(_state.AutoSyncTime, "21:00"));
                        SystemIntegration.ApplyCompanionRuntimeState(_state, selfExe, false);

                        bool ok = SystemIntegration.DeployWeasel(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog);
                        SystemIntegration.RestartWeaselServer(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog);
                        if (ok) SystemIntegration.VerifyGrammarDeploymentState(_state, AppendLog);
                        stoppedWeasel = false;
                        SafeUi(delegate
                        {
                            RefreshAllBuiltPagesFromState();
                            UpdateSidebarEngineStatusAsync();
                            SetFooterStatus(ok ? "已从配置备份恢复并部署生效" : "已恢复备份，但重新部署返回异常");
                            if (ok) ShowToast("已从备份恢复配置并重新部署生效", false);
                            else ShowMsg("配置与词库已导入，但自动重新部署返回异常，请检查运行日志。", "导入配置备份", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        });
                    }
                    catch (Exception ex)
                    {
                        AppendLog("导入配置备份失败: " + ex.Message);
                        if (stoppedWeasel)
                        {
                            try { SystemIntegration.RestartWeaselServer(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog); } catch { }
                        }
                        SafeUi(delegate
                        {
                            SetFooterStatus("导入备份失败：" + ex.Message);
                            ShowMsg("导入配置备份失败：" + ex.Message, "导入配置备份", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                    finally
                    {
                        EndBusy();
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
        }

        private void OnInstallGrammarModelClick(object sender, EventArgs e)
        {
            ExecuteInstallGrammarModelAsync(false);
        }

        private void ExecuteInstallGrammarModelAsync(bool switchToAccuracyAfter)
        {
            if (!TryBeginBusy()) return;
            _txtLog.Clear();
            SetLogDrawerVisible(true);
            SetProgress(4, "准备下载并启用万象 LTS 语法模型...");

            var t = new Thread(delegate()
            {
                try
                {
                    string err;
                    bool ok = ManagerProgram.DownloadAndInstallGrammarModel(_state, _statePath, SetProgress, AppendLog, out err);
                    if (ok && switchToAccuracyAfter)
                    {
                        SetProgress(94, "正在切换为「精准整句」方案并重新部署...");
                        _state.ApplyPerfProfile("accuracy", true);
                        ConfigGenerator.ApplyAllCustomConfigs(_state);
                        SaveStateSafe();
                        bool depOk = SystemIntegration.DeployWeasel(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog);
                        if (depOk)
                        {
                            SystemIntegration.RestartWeaselServer(_state.WeaselDir, _state.RootDir, _state.HighPriorityServer, AppendLog);
                            ok = SystemIntegration.VerifyGrammarDeploymentState(_state, AppendLog);
                        }
                        else
                        {
                            ok = false;
                            err = "已安装模型，但切换为精准整句后部署返回异常。";
                        }
                    }

                    SafeUi(delegate
                    {
                        RefreshAllBuiltPagesFromState();
                        UpdateSidebarEngineStatusAsync();
                        if (ok)
                        {
                            ClearConfigDirty();
                            string msg = switchToAccuracyAfter
                                ? "已下载万象 LTS 模型并切换为「精准整句」生效"
                                : "万象 LTS 语法模型已下载并部署生效";
                            SetProgress(100, msg);
                            ShowToast(msg, false);
                        }
                        else
                        {
                            SetProgress(0, "补装万象模型未完成：" + err);
                            ShowToast("补装万象模型失败", true);
                            ShowMsg(err, "安装万象语法模型", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("安装万象模型异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetProgress(0, "安装模型异常：" + ex.Message);
                        ShowMsg("安装万象模型时出现异常：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnRemoveGrammarModelClick(object sender, EventArgs e)
        {
            if (ShowMsg(
                "确认删除本地万象 LTS 语法模型文件（约 366 MB）并切换为纯雾凇词库运行？\r\n\r\n删除后将立即释放磁盘空间，后续随时可再次点击一键在线补装。",
                "移除万象语法模型",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2,
                true) != DialogResult.Yes)
            {
                return;
            }
            if (!TryBeginBusy()) return;
            _txtLog.Clear();
            SetLogDrawerVisible(true);
            SetProgress(20, "正在停止服务并移除万象模型文件...");

            var t = new Thread(delegate()
            {
                try
                {
                    string err;
                    bool ok = ManagerProgram.RemoveGrammarModelFile(_state, _statePath, AppendLog, out err);
                    SafeUi(delegate
                    {
                        RefreshAllBuiltPagesFromState();
                        UpdateSidebarEngineStatusAsync();
                        if (ok)
                        {
                            ClearConfigDirty();
                            SetProgress(100, "已移除万象模型并释放空间，当前纯雾凇词库运行");
                            ShowToast("已移除万象模型并部署生效", false);
                        }
                        else
                        {
                            SetProgress(0, "移除模型提示异常：" + err);
                            ShowToast("移除模型时出现异常", true);
                            ShowMsg(err, "移除万象语法模型", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("移除万象模型异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetProgress(0, "移除模型异常：" + ex.Message);
                        ShowMsg("移除万象模型时出现异常：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnMigrateUserDataClick(object sender, EventArgs e)
        {
            if (Thread.VolatileRead(ref _busyFlag) != 0)
            {
                ShowMsg("请等待当前后台任务完成后再执行目录迁移。", ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var dlg = new MigrateUserDataDialog(_state, _palette))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ExecuteMigrateUserDataAsync(dlg.TargetUserDataDir, dlg.DeleteOldAfterSuccess);
            }
        }

        private void ExecuteMigrateUserDataAsync(string targetUserDataDir, bool deleteOldAfterSuccess)
        {
            if (!TryBeginBusy()) return;
            _txtLog.Clear();
            SetLogDrawerVisible(true);
            SetProgress(3, "正在准备迁移词库与模型数据目录...");

            var t = new Thread(delegate()
            {
                try
                {
                    bool ok = false;
                    string err = "";

                    if (SystemIntegration.IsAdministrator())
                    {
                        ok = SystemIntegration.MigrateUserDataDirectory(
                            _state,
                            _statePath,
                            targetUserDataDir,
                            deleteOldAfterSuccess,
                            SetProgress,
                            AppendLog,
                            out err);
                    }
                    else
                    {
                        SetProgress(15, "正在请求管理员权限以安全切换注册表与目录权限...");
                        AppendLog("当前以标准用户权限运行，正在通过提权任务完成迁移...");
                        string reportFile = Path.Combine(Path.GetTempPath(), "rime-migrate-" + Guid.NewGuid().ToString("N") + ".txt");
                        try
                        {
                            string elevArgs = "--migrate-userdata \"" + targetUserDataDir + "\" " +
                                              (deleteOldAfterSuccess ? "delete" : "keep") + " \"" + reportFile + "\"";
                            int code = ManagerProgram.RelaunchElevated(elevArgs);
                            if (File.Exists(reportFile))
                            {
                                string[] lines = File.ReadAllLines(reportFile, Encoding.UTF8);
                                for (int i = 0; i < lines.Length; i++)
                                {
                                    if (!string.IsNullOrWhiteSpace(lines[i]))
                                    {
                                        AppendLog(lines[i]);
                                        if (lines[i].StartsWith("MIGRATE_FAIL:", StringComparison.Ordinal))
                                        {
                                            err = lines[i].Substring("MIGRATE_FAIL:".Length).Trim();
                                        }
                                    }
                                }
                            }
                            ok = (code == 0);
                            if (!ok && string.IsNullOrEmpty(err))
                            {
                                err = "提权迁移未完成或已取消 (exit=" + code + ")";
                            }
                            InstalledState reloaded = JsonHelper.LoadState(_statePath);
                            if (reloaded != null && !string.IsNullOrEmpty(reloaded.UserDataDir))
                            {
                                _state.UserDataDir = reloaded.UserDataDir;
                            }
                        }
                        finally
                        {
                            try { if (File.Exists(reportFile)) File.Delete(reportFile); } catch { }
                        }
                    }

                    SafeUi(delegate
                    {
                        RefreshAllBuiltPagesFromState();
                        RefreshDiagRootNoteText();
                        RefreshDiskMediaHintAsync();
                        UpdateSidebarEngineStatusAsync();
                        if (ok)
                        {
                            SetProgress(100, "词库与模型数据目录已迁移生效：" + _state.UserDataDir);
                            ShowToast("词库数据目录迁移成功", false);
                            ShowMsg(
                                "词库与模型数据目录 (UserData) 已安全迁移并重新部署生效：\r\n" + _state.UserDataDir,
                                "迁移成功",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        }
                        else
                        {
                            SetProgress(0, "目录迁移未完成，已自动保留或回滚原目录");
                            ShowToast("词库目录迁移未完成", true);
                            ShowMsg("词库目录迁移未完成：\r\n" + err, "迁移词库数据目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("目录迁移异常: " + ex.Message);
                    SafeUi(delegate
                    {
                        SetProgress(0, "目录迁移异常：" + ex.Message);
                        ShowMsg("目录迁移异常：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
                finally
                {
                    EndBusy();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OpenFolderSafe(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\"");
                else ShowMsg("目录不存在：" + dir, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                ShowMsg("无法打开目录：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
