// Setup stub entry point: payload verification, silent deploy, and SongYun suite installation pipeline.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal static class SetupProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string arg0 = (args != null && args.Length > 0) ? (args[0] ?? "").Trim() : "";
            string arg0Lower = arg0.ToLowerInvariant();

            if (arg0Lower == "--verify-payload")
            {
                string reportPath = (args.Length > 1) ? args[1] : null;
                return VerifyEmbeddedPayload(reportPath);
            }

            bool isSilent = false;
            bool isUpgradeSuite = false;
            bool relaunchManager = false;
            bool installGrammar = true;
            bool grammarExplicitlyDisabled = false;
            bool rootExplicit = false;
            int waitPid = 0;
            string fromVersion = "";
            string customUserData = "";
            string customRoot = SystemIntegration.GetDefaultInstallRoot();
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = (args[i] ?? "").Trim();
                    string al = a.ToLowerInvariant();
                    if (al == "/s" || al == "--silent")
                    {
                        isSilent = true;
                    }
                    else if (al == "--upgrade-suite" || al == "/upgrade-suite")
                    {
                        isUpgradeSuite = true;
                    }
                    else if (al == "--relaunch-manager")
                    {
                        relaunchManager = true;
                    }
                    else if (al == "/nogram" || al == "--no-grammar")
                    {
                        installGrammar = false;
                        grammarExplicitlyDisabled = true;
                    }
                    else if (al.StartsWith("--wait-pid=", StringComparison.Ordinal))
                    {
                        int parsedPid;
                        if (int.TryParse(a.Substring("--wait-pid=".Length).Trim().Trim('"'), out parsedPid) && parsedPid > 0)
                        {
                            waitPid = parsedPid;
                        }
                    }
                    else if (al == "--wait-pid" && i + 1 < args.Length)
                    {
                        int parsedPid;
                        if (int.TryParse((args[++i] ?? "").Trim().Trim('"'), out parsedPid) && parsedPid > 0)
                        {
                            waitPid = parsedPid;
                        }
                    }
                    else if (al.StartsWith("--from-version=", StringComparison.Ordinal))
                    {
                        fromVersion = a.Substring("--from-version=".Length).Trim().Trim('"');
                    }
                    else if (al == "--from-version" && i + 1 < args.Length)
                    {
                        fromVersion = (args[++i] ?? "").Trim().Trim('"');
                    }
                    else if (al.StartsWith("--root=", StringComparison.Ordinal))
                    {
                        string rv = a.Substring("--root=".Length).Trim().Trim('"');
                        if (!string.IsNullOrEmpty(rv))
                        {
                            customRoot = rv;
                            rootExplicit = true;
                        }
                    }
                    else if (al == "--root" && i + 1 < args.Length)
                    {
                        string rv = (args[++i] ?? "").Trim().Trim('"');
                        if (!string.IsNullOrEmpty(rv))
                        {
                            customRoot = rv;
                            rootExplicit = true;
                        }
                    }
                    else if (a.StartsWith("/USERDATA=", StringComparison.OrdinalIgnoreCase))
                    {
                        customUserData = a.Substring("/USERDATA=".Length).Trim().Trim('"');
                    }
                    else if (a.StartsWith("--userdata=", StringComparison.OrdinalIgnoreCase))
                    {
                        customUserData = a.Substring("--userdata=".Length).Trim().Trim('"');
                    }
                    else if (a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase))
                    {
                        var sbPath = new StringBuilder(a.Substring(3));
                        for (int j = i + 1; j < args.Length; j++)
                        {
                            string next = (args[j] ?? "").Trim();
                            string nl = next.ToLowerInvariant();
                            if (nl == "/s" || nl == "--silent")
                            {
                                isSilent = true;
                                break;
                            }
                            if (nl == "/nogram" || nl == "--no-grammar")
                            {
                                installGrammar = false;
                                grammarExplicitlyDisabled = true;
                                continue;
                            }
                            sbPath.Append(' ').Append(args[j]);
                        }
                        customRoot = sbPath.ToString().Trim().Trim('"');
                        rootExplicit = true;
                        break;
                    }
                }
            }

            if (isUpgradeSuite)
            {
                return isSilent
                    ? RunSilentSuiteUpgrade(customRoot, rootExplicit, waitPid, fromVersion, relaunchManager)
                    : RunInteractiveSuiteUpgrade(customRoot, rootExplicit, waitPid, fromVersion, relaunchManager);
            }

            if (isSilent)
            {
                return RunSilentInstall(customRoot, rootExplicit, customUserData, installGrammar, grammarExplicitlyDisabled);
            }

            Application.Run(new InstallerForm());
            return 0;
        }

        private static int VerifyEmbeddedPayload(string reportPath)
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            string verifyDir = Path.Combine(Path.GetTempPath(), "rime-verify-" + Guid.NewGuid().ToString("N"));
            var sb = new StringBuilder();

            try
            {
                long offset, length;
                if (!PayloadArchive.TryReadTrailer(exePath, out offset, out length))
                {
                    throw new InvalidDataException("RIMEPAK1 trailer not found or invalid in " + exePath);
                }
                sb.AppendLine(string.Format("Payload trailer OK: offset={0}, length={1} ({2:F2} MB)", offset, length, length / 1048576.0));

                Directory.CreateDirectory(verifyDir);
                PackageManifest manifest;

                using (ZipArchive zip = PayloadArchive.OpenEmbeddedZip(exePath))
                {
                    manifest = PayloadArchive.ReadManifest(zip);
                    bool isOnlineOnly = string.Equals(manifest.InstallerMode, "online", StringComparison.OrdinalIgnoreCase);
                    sb.AppendLine(string.Format("Manifest OK: Mode={0}, Suite={1}, Weasel={2}, rime-ice={3}, gram={4}",
                        isOnlineOnly ? "online" : "offline",
                        manifest.PackageVersion,
                        manifest.WeaselVersion,
                        manifest.RimeIceSha,
                        manifest.GramUpdatedAt));

                    string[] commonEntries = new string[]
                    {
                        "manifest.json",
                        "RimeManager.exe",
                        "RimeCompanion.exe",
                        "LICENSE",
                        "THIRD_PARTY_NOTICES.md"
                    };
                    foreach (string req in commonEntries)
                    {
                        ZipArchiveEntry e = zip.GetEntry(req);
                        if (e == null) throw new FileNotFoundException("Required payload entry missing: " + req);
                        sb.AppendLine(string.Format(" - Entry {0}: {1:N0} bytes", req, e.Length));
                    }

                    int extractedCount = 0;
                    if (isOnlineOnly)
                    {
                        string[] mustBeAbsentInOnline = new string[] { "weasel-installer.exe", "rime-ice.zip", "wanxiang-lts-zh-hans.gram" };
                        foreach (string abs in mustBeAbsentInOnline)
                        {
                            if (zip.GetEntry(abs) != null)
                                throw new InvalidDataException("Online stub must not embed large upstream archive: " + abs);
                        }
                        sb.AppendLine("Online installer layout verified (lean stub without bundled binaries).");
                    }
                    else
                    {
                        string[] offlineEntries = new string[] { "weasel-installer.exe", "rime-ice.zip", "wanxiang-lts-zh-hans.gram" };
                        foreach (string req in offlineEntries)
                        {
                            ZipArchiveEntry e = zip.GetEntry(req);
                            if (e == null) throw new FileNotFoundException("Required offline payload entry missing: " + req);
                            sb.AppendLine(string.Format(" - Entry {0}: {1:N0} bytes", req, e.Length));
                        }

                        if (manifest.WeaselSize > 0 && zip.GetEntry("weasel-installer.exe").Length != manifest.WeaselSize)
                            throw new InvalidDataException("weasel-installer.exe size mismatch vs manifest");
                        if (manifest.GramSize > 0 && zip.GetEntry("wanxiang-lts-zh-hans.gram").Length != manifest.GramSize)
                            throw new InvalidDataException("wanxiang-lts-zh-hans.gram size mismatch vs manifest");

                        // Extract rime-ice.zip to disposable temp folder and verify protection + schema presence
                        string iceZipPath = Path.Combine(verifyDir, "rime-ice.zip");
                        PayloadArchive.ExtractEntryToFile(zip, "rime-ice.zip", iceZipPath, null);

                        string fakeUserDir = Path.Combine(verifyDir, "UserData");
                        Directory.CreateDirectory(fakeUserDir);
                        File.WriteAllText(Path.Combine(fakeUserDir, "custom_phrase.txt"), "# keep-me\n", new UTF8Encoding(false));

                        extractedCount = PayloadArchive.ExtractRimeIceZipProtected(iceZipPath, fakeUserDir, null);
                        if (extractedCount < 35 || extractedCount > 100)
                            throw new InvalidDataException("Unexpected minimal rime-ice extracted count: " + extractedCount);

                        string[] mustExist = new string[]
                        {
                            "rime_ice.schema.yaml",
                            "default.yaml",
                            "weasel.yaml",
                            "melt_eng.schema.yaml",
                            "radical_pinyin.schema.yaml",
                            "symbols_v.yaml",
                            @"opencc\emoji.json",
                            @"cn_dicts\base.dict.yaml",
                            @"en_dicts\cn_en.txt",
                            @"lua\date_translator.lua",
                            @"lua\convert_ar_num_to_zh.lua"
                        };
                        foreach (string relReq in mustExist)
                        {
                            if (!File.Exists(Path.Combine(fakeUserDir, relReq)))
                                throw new FileNotFoundException("Required runtime file missing after extraction: " + relReq);
                        }

                        string[] mustNotExist = new string[]
                        {
                            "others",
                            "squirrel.yaml",
                            "double_pinyin.schema.yaml",
                            "t9.schema.yaml",
                            @"en_dicts\cn_en_flypy.txt",
                            "README.md",
                            "LICENSE"
                        };
                        foreach (string relExcl in mustNotExist)
                        {
                            string p = Path.Combine(fakeUserDir, relExcl);
                            if (File.Exists(p) || Directory.Exists(p))
                                throw new InvalidDataException("Excluded non-runtime path found in UserData: " + relExcl);
                        }

                        string phraseContent = File.ReadAllText(Path.Combine(fakeUserDir, "custom_phrase.txt"), Encoding.UTF8);
                        if (!phraseContent.Contains("# keep-me"))
                            throw new InvalidOperationException("Protected file custom_phrase.txt was overwritten!");
                    }

                    // Verify config generation & strict YAML rules
                    InstalledState fakeState = InstalledState.CreateDefault(verifyDir);
                    fakeState.WeaselVersion = manifest.WeaselVersion;
                    fakeState.RimeIceSha = manifest.RimeIceSha;
                    fakeState.RimeIceDate = manifest.RimeIceDate;
                    fakeState.GramUpdatedAt = manifest.GramUpdatedAt;
                    fakeState.GramSize = manifest.GramSize;
                    ConfigGenerator.ApplyAllCustomConfigs(fakeState);

                    string yamlReport;
                    if (!ConfigGenerator.ValidateGeneratedFiles(fakeState.UserDataDir, out yamlReport))
                        throw new InvalidDataException("Generated YAML check failed: " + yamlReport);

                    string weaselCustom = File.ReadAllText(Path.Combine(fakeState.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                    if (!weaselCustom.Contains("color_format: rgba") ||
                        !weaselCustom.Contains("style/color_scheme: wechat_light") ||
                        !weaselCustom.Contains("style/color_scheme_dark: wechat_dark") ||
                        !weaselCustom.Contains("style/label_format: \"%s.\"") ||
                        !weaselCustom.Contains("style/hover_type: semi_hilite") ||
                        !weaselCustom.Contains("preset_color_schemes/apple_sequoia_light:") ||
                        !weaselCustom.Contains("preset_color_schemes/apple_glass_light:") ||
                        !weaselCustom.Contains("preset_color_schemes/apple_graphite_light:") ||
                        !weaselCustom.Contains("preset_color_schemes/warm_stone_light:") ||
                        !weaselCustom.Contains("preset_color_schemes/peach_blossom_light:") ||
                        !weaselCustom.Contains("preset_color_schemes/lilac_mist_light:") ||
                        weaselCustom.Contains("win11_light:") ||
                        weaselCustom.Contains("soft_light:") ||
                        !weaselCustom.Contains("style/font_point: 13") ||
                        !weaselCustom.Contains("style/layout/margin_x: 10") ||
                        weaselCustom.Contains("style/layout/min_width:") ||
                        !weaselCustom.Contains("style/layout/min_height: 0") ||
                        !weaselCustom.Contains("style/layout/linespacing: 134") ||
                        !weaselCustom.Contains("style/layout/baseline: 108") ||
                        !weaselCustom.Contains("style/layout/hilite_padding_x: 6") ||
                        !weaselCustom.Contains("style/layout/corner_radius: 8") ||
                        !weaselCustom.Contains("style/layout/shadow_radius: 0"))
                        throw new InvalidDataException("weasel.custom.yaml missing expected Weasel 0.17 style / v6 skin keys");

                    string iceCustom = File.ReadAllText(Path.Combine(fakeState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                    if (!iceCustom.Contains("grammar/language: wanxiang-lts-zh-hans") ||
                        !iceCustom.Contains("grammar/collocation_max_length: 4") ||
                        !iceCustom.Contains("translator/max_homophones: 5") ||
                        !iceCustom.Contains("translator/max_homographs: 5") ||
                        !iceCustom.Contains("lua_translator@*suite_fast_translator") ||
                        !iceCustom.Contains("lua_processor@*suite_select_char") ||
                        !iceCustom.Contains("suite_tools/date_enabled: true") ||
                        !iceCustom.Contains("date_translator/date: \"rq\"") ||
                        !iceCustom.Contains("translator/spelling_hints: 0"))
                        throw new InvalidDataException("rime_ice.custom.yaml missing expected wanxiang grammar / smooth preset / suite lua / quick tools keys");

                    string[] requiredSuiteLua = new string[]
                    {
                        @"lua\suite_fast_translator.lua",
                        @"lua\suite_select_char.lua",
                        @"lua\suite_long_word.lua",
                        @"lua\suite_corrector.lua",
                        @"lua\suite_search.lua"
                    };
                    foreach (string relLua in requiredSuiteLua)
                    {
                        if (!File.Exists(Path.Combine(fakeState.UserDataDir, relLua)))
                            throw new FileNotFoundException("Generated fast Lua script missing: " + relLua);
                    }

                    string defCustom = File.ReadAllText(Path.Combine(fakeState.UserDataDir, "default.custom.yaml"), Encoding.UTF8);
                    if (!defCustom.Contains("Shift_L: commit_code") || !defCustom.Contains("menu/page_size: 5"))
                        throw new InvalidDataException("default.custom.yaml missing expected Shift_L / page_size keys");

                    // Also extract RimeManager.exe and RimeCompanion.exe and verify --self-test + embedded icons inside verifyDir
                    string mgrExe = Path.Combine(verifyDir, "RimeManager.exe");
                    string compExe = Path.Combine(verifyDir, "RimeCompanion.exe");
                    PayloadArchive.ExtractEntryToFile(zip, "RimeManager.exe", mgrExe, null);
                    PayloadArchive.ExtractEntryToFile(zip, "RimeCompanion.exe", compExe, null);
                    IntPtr hSetupBig, hSetupSmall;
                    if (!SystemIntegration.TryExtractOwnAppIconHandles(out hSetupBig, out hSetupSmall) || hSetupBig == IntPtr.Zero || hSetupSmall == IntPtr.Zero)
                        throw new InvalidOperationException("Native big/small app icons missing from SetupStub.exe");
                    SystemIntegration.DestroyIconHandle(hSetupBig);
                    SystemIntegration.DestroyIconHandle(hSetupSmall);
                    using (Icon mgrIc = Icon.ExtractAssociatedIcon(mgrExe))
                    {
                        if (mgrIc == null || mgrIc.Width <= 0)
                            throw new InvalidOperationException("Embedded app icon missing from RimeManager.exe");
                    }
                    using (Icon compIc = Icon.ExtractAssociatedIcon(compExe))
                    {
                        if (compIc == null || compIc.Width <= 0)
                            throw new InvalidOperationException("Embedded app icon missing from RimeCompanion.exe");
                    }
                    int mgrCode = SystemIntegration.RunCommandHidden(mgrExe, "--self-test", 20000);
                    if (mgrCode != 0)
                        throw new InvalidOperationException("Embedded RimeManager.exe --self-test failed with code " + mgrCode);
                    int compCode = SystemIntegration.RunCommandHidden(compExe, "--self-test", 20000);
                    if (compCode != 0)
                        throw new InvalidOperationException("Embedded RimeCompanion.exe --self-test failed with code " + compCode);

                    sb.AppendLine(isOnlineOnly
                        ? "Online stub mode OK (0 bundled upstream binaries)"
                        : ("Protected extraction OK: " + extractedCount + " files"));
                    sb.AppendLine(yamlReport);
                    sb.AppendLine("Embedded icons OK (Setup + RimeManager + RimeCompanion)");
                    sb.AppendLine("Embedded RimeManager.exe --self-test: OK (exit 0)");
                    sb.AppendLine("Embedded RimeCompanion.exe --self-test: OK (exit 0)");
                }

                // Read-only upstream API check
                UpstreamSnapshot snap = UpstreamClient.CheckLatest("auto", "", null);
                sb.AppendLine(string.Format("Upstream check: Weasel={0} ({1}), rime-ice={2} ({3}), gram={4}",
                    snap.WeaselChecked, snap.WeaselVersion, snap.RimeIceChecked, snap.RimeIceSha, snap.GramChecked));
                sb.AppendLine("VERIFY-PAYLOAD PASS (zero changes applied to host system)");

                string finalText = sb.ToString();
                if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, finalText, Encoding.UTF8);
                Console.WriteLine(finalText);
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("VERIFY-PAYLOAD FAIL: " + ex);
                string errText = sb.ToString();
                if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, errText, Encoding.UTF8);
                Console.Error.WriteLine(errText);
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true); } catch { }
            }
        }

        private static int RunSilentInstall(string rootDir, bool rootExplicit, string customUserDataDir, bool installGrammarModel, bool grammarExplicitlyDisabled)
        {
            var sb = new StringBuilder();
            string logPath = Path.Combine(Path.GetTempPath(), "rime-weasel-silent-install.log");
            Action<string> log = delegate(string msg)
            {
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg);
            };
            try
            {
                bool autoUpdateWeekly = true;
                if (!rootExplicit)
                {
                    ExistingInstallationInfo existing = SystemIntegration.DetectExistingSongYunInstallation();
                    if (existing != null)
                    {
                        rootDir = existing.RootDir;
                        if (string.IsNullOrWhiteSpace(customUserDataDir) && existing.HasSplitUserData)
                        {
                            customUserDataDir = existing.UserDataDir;
                        }
                        if (existing.LoadedState != null)
                        {
                            autoUpdateWeekly = existing.LoadedState.AutoUpdateWeekly;
                            if (!grammarExplicitlyDisabled)
                            {
                                installGrammarModel = SystemIntegration.IsGrammarModelInstalled(existing.UserDataDir);
                            }
                        }
                        log("检测到已安装松韵套件 (" + existing.Source + "): RootDir=" + rootDir + ", UserData=" + existing.UserDataDir);
                    }
                }
                log("Silent install started: rootDir=" + rootDir + ", userData=" + customUserDataDir + ", installGrammar=" + installGrammarModel + ", autoUpdateWeekly=" + autoUpdateWeekly);
                ExecuteInstallPipeline(rootDir, true, autoUpdateWeekly, "", null, log, "", "tray", "3a", true, false, customUserDataDir, installGrammarModel, false, false);
                log("Silent install completed successfully.");
                try { File.WriteAllText(logPath, sb.ToString(), new UTF8Encoding(false)); } catch { }
                return 0;
            }
            catch (Exception ex)
            {
                log("Silent install FAILED: " + ex);
                try { File.WriteAllText(logPath, sb.ToString(), new UTF8Encoding(false)); } catch { }
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        public static InstalledState ExecuteInstallPipeline(
            string rootDir,
            bool checkOnlineLatest,
            bool enableWeeklyAutoUpdate,
            string syncDir,
            Action<int, string> progress,
            Action<string> log)
        {
            return ExecuteInstallPipeline(rootDir, checkOnlineLatest, enableWeeklyAutoUpdate, syncDir, progress, log, "");
        }

        public static InstalledState ExecuteInstallPipeline(
            string rootDir,
            bool checkOnlineLatest,
            bool enableWeeklyAutoUpdate,
            string syncDir,
            Action<int, string> progress,
            Action<string> log,
            string initialThemePreset)
        {
            return ExecuteInstallPipeline(rootDir, checkOnlineLatest, enableWeeklyAutoUpdate, syncDir, progress, log, initialThemePreset, "tray", "3a", true, false, "", true);
        }

        public static InstalledState ExecuteInstallPipeline(
            string rootDir,
            bool checkOnlineLatest,
            bool enableWeeklyAutoUpdate,
            string syncDir,
            Action<int, string> progress,
            Action<string> log,
            string initialThemePreset,
            string companionMode,
            string petSkin,
            bool companionAutoStart,
            bool companionUserChanged)
        {
            return ExecuteInstallPipeline(rootDir, checkOnlineLatest, enableWeeklyAutoUpdate, syncDir, progress, log, initialThemePreset, companionMode, petSkin, companionAutoStart, companionUserChanged, "", true);
        }

        public static InstalledState ExecuteInstallPipeline(
            string rootDir,
            bool checkOnlineLatest,
            bool enableWeeklyAutoUpdate,
            string syncDir,
            Action<int, string> progress,
            Action<string> log,
            string initialThemePreset,
            string companionMode,
            string petSkin,
            bool companionAutoStart,
            bool companionUserChanged,
            string customUserDataDir,
            bool installGrammarModel)
        {
            return ExecuteInstallPipeline(
                rootDir, checkOnlineLatest, enableWeeklyAutoUpdate, syncDir, progress, log,
                initialThemePreset, companionMode, petSkin, companionAutoStart, companionUserChanged,
                customUserDataDir, installGrammarModel, false, false);
        }

        public static InstalledState ExecuteInstallPipeline(
            string rootDir,
            bool checkOnlineLatest,
            bool enableWeeklyAutoUpdate,
            string syncDir,
            Action<int, string> progress,
            Action<string> log,
            string initialThemePreset,
            string companionMode,
            string petSkin,
            bool companionAutoStart,
            bool companionUserChanged,
            string customUserDataDir,
            bool installGrammarModel,
            bool skinUserChanged,
            bool syncUserChanged)
        {
            if (progress == null) progress = delegate { };
            if (log == null) log = delegate { };

            string normalizedRoot, rootErr;
            if (!SystemIntegration.ValidateInstallRoot(rootDir, out normalizedRoot, out rootErr))
            {
                throw new ArgumentException(rootErr);
            }

            string exePath = Assembly.GetExecutingAssembly().Location;
            InstalledState state = InstalledState.CreateDefault(normalizedRoot);

            if (!string.IsNullOrWhiteSpace(customUserDataDir))
            {
                string normalizedUserDir, userDirErr;
                if (!SystemIntegration.ValidateUserDataDir(customUserDataDir, normalizedRoot, "", out normalizedUserDir, out userDirErr))
                {
                    throw new ArgumentException(userDirErr);
                }
                state.UserDataDir = normalizedUserDir;
            }

            // Preserve user customizations when re-installing or upgrading over an existing installation
            string existingStatePath = Path.Combine(state.ManagerDir, "state.json");
            InstalledState prev = JsonHelper.LoadState(existingStatePath);
            if (string.IsNullOrWhiteSpace(customUserDataDir) && prev != null && !string.IsNullOrWhiteSpace(prev.UserDataDir))
            {
                state.UserDataDir = prev.UserDataDir;
            }

            string normalizedSync, syncErr;
            if (!SystemIntegration.ValidateSyncDir(syncDir, state.UserDataDir, out normalizedSync, out syncErr))
            {
                throw new ArgumentException(syncErr);
            }
            bool prevHadGramFile = SystemIntegration.IsGrammarModelInstalled(state.UserDataDir);
            if (prev != null)
            {
                state.ConfigSchemaVersion = 10;
                state.PerfProfile = prev.PerfProfile;
                state.PaddingPreset = prev.PaddingPreset;
                state.ThemePreset = InstalledState.SanitizeThemePreset(prev.ThemePreset);
                state.LabelFormatStyle = InstalledState.SanitizeLabelFormatStyle(prev.LabelFormatStyle);
                state.HoverType = InstalledState.SanitizeHoverType(prev.HoverType);
                state.PageSize = prev.PageSize;
                state.FontPoint = prev.FontPoint;
                state.InlinePreedit = prev.InlinePreedit;
                state.HorizontalLayout = prev.HorizontalLayout;
                state.CornerRadius = prev.CornerRadius;
                state.ShadowRadius = prev.ShadowRadius;
                state.EmojiEnabled = prev.EmojiEnabled;
                state.GrammarEnabled = prev.GrammarEnabled;
                state.GramUpdatedAt = prev.GramUpdatedAt;
                state.GramSize = prev.GramSize;
                state.CollocationMaxLength = prev.CollocationMaxLength;
                state.MaxHomophones = prev.MaxHomophones;
                state.MaxHomographs = prev.MaxHomographs;
                state.ContextualSuggestions = prev.ContextualSuggestions;
                state.WarmupCache = prev.WarmupCache;
                state.HighPriorityServer = prev.HighPriorityServer;
                state.EnginePipelineMode = InstalledState.SanitizeEnginePipelineMode(prev.EnginePipelineMode);
                state.DictScale = InstalledState.SanitizeDictScale(prev.DictScale);
                state.RadicalLookupEnabled = prev.RadicalLookupEnabled;
                state.TraditionalizeEnabled = prev.TraditionalizeEnabled;
                state.DisableSuperAbbrev = prev.DisableSuperAbbrev;
                state.WordCompletionEnabled = prev.WordCompletionEnabled;
                state.SpellingTypoTolerance = prev.SpellingTypoTolerance;
                state.SlimFontChain = prev.SlimFontChain;
                state.TerminalAsciiMode = prev.TerminalAsciiMode;
                state.EditorAsciiMode = prev.EditorAsciiMode;
                state.RemoteAsciiMode = prev.RemoteAsciiMode;
                state.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(prev.CustomAsciiApps);
                state.ToolDateEnabled = prev.ToolDateEnabled;
                state.ToolDateTrigger = prev.ToolDateTrigger;
                state.ToolTimeEnabled = prev.ToolTimeEnabled;
                state.ToolTimeTrigger = prev.ToolTimeTrigger;
                state.ToolWeekEnabled = prev.ToolWeekEnabled;
                state.ToolWeekTrigger = prev.ToolWeekTrigger;
                state.ToolLunarEnabled = prev.ToolLunarEnabled;
                state.ToolLunarTrigger = prev.ToolLunarTrigger;
                state.ToolNumberEnabled = prev.ToolNumberEnabled;
                state.ToolNumberTrigger = prev.ToolNumberTrigger;
                state.ToolCalcEnabled = prev.ToolCalcEnabled;
                state.ToolCalcTrigger = prev.ToolCalcTrigger;
                state.ToolUuidEnabled = prev.ToolUuidEnabled;
                state.ToolUuidTrigger = prev.ToolUuidTrigger;
                state.ToolUnicodeEnabled = prev.ToolUnicodeEnabled;
                state.ToolUnicodeTrigger = prev.ToolUnicodeTrigger;
                state.NormalizeQuickTools();
                state.ShiftLeftAction = prev.ShiftLeftAction;
                state.ShiftRightAction = prev.ShiftRightAction;
                state.CapsLockAction = prev.CapsLockAction;
                state.HotkeyDeleteCandidate = prev.HotkeyDeleteCandidate;
                state.HotkeyPagePreset = prev.HotkeyPagePreset;
                state.HotkeySelectCharPreset = prev.HotkeySelectCharPreset;
                state.HotkeyTraditionalize = prev.HotkeyTraditionalize;
                state.HotkeyAsciiPunct = prev.HotkeyAsciiPunct;
                state.HotkeyFullShape = prev.HotkeyFullShape;
                state.HotkeySwitcher = prev.HotkeySwitcher;
                state.HotkeyCompanionPopover = prev.HotkeyCompanionPopover;
                state.NormalizeHotkeys();
                state.PerfProfile = state.DetectPerfProfile();
                state.MirrorMode = prev.MirrorMode;
                state.CustomMirrorPrefix = prev.CustomMirrorPrefix;
                state.InstallationId = prev.InstallationId;
                state.AutoUpdateFreq = InstalledState.SanitizeUpdateFreq(prev.AutoUpdateFreq);
                state.AutoUpdateDayOfWeek = InstalledState.SanitizeDayOfWeek(prev.AutoUpdateDayOfWeek);
                state.AutoUpdateDayOfMonth = InstalledState.SanitizeDayOfMonth(prev.AutoUpdateDayOfMonth);
                state.AutoUpdateTime = InstalledState.SanitizeTimeHHmm(prev.AutoUpdateTime, "12:30");
                state.AutoSyncDaily = prev.AutoSyncDaily;
                state.LastSyncUtc = prev.LastSyncUtc;
                state.LastSyncSummary = prev.LastSyncSummary ?? "";
                state.AutoSyncFreq = InstalledState.SanitizeSyncFreq(prev.AutoSyncFreq);
                state.AutoSyncIntervalHours = InstalledState.SanitizeSyncIntervalHours(prev.AutoSyncIntervalHours);
                state.AutoSyncDayOfWeek = InstalledState.SanitizeDayOfWeek(prev.AutoSyncDayOfWeek);
                state.AutoSyncTime = InstalledState.SanitizeTimeHHmm(prev.AutoSyncTime, "21:00");
                state.WebDavPreset = prev.WebDavPreset;
                state.WebDavUrl = prev.WebDavUrl;
                state.WebDavRemoteDir = prev.WebDavRemoteDir;
                state.WebDavUsername = prev.WebDavUsername;
                state.WebDavPasswordEncrypted = prev.WebDavPasswordEncrypted;
            state.PetSizePx = InstalledState.SanitizePetSizePx(prev.PetSizePx);
                state.WebDavAllowInsecureCert = prev.WebDavAllowInsecureCert;
                state.UiThemeMode = prev.UiThemeMode;
                state.AsciiTipStyle = prev.AsciiTipStyle;
                state.AsciiTipDurationMs = prev.AsciiTipDurationMs;
                state.PetEdgeDock = prev.PetEdgeDock;
                state.PetPosX = prev.PetPosX;
                state.PetPosY = prev.PetPosY;
                state.PetSyncSkinColor = prev.PetSyncSkinColor;
                state.PetUpdateNotifyEnabled = prev.PetUpdateNotifyEnabled;
                state.PendingSuiteUpdateVersion = "";
                state.PendingWeaselUpdateVersion = "";
                state.DismissedSuiteUpdateVersion = "";
                state.DismissedWeaselUpdateVersion = "";
                state.LastQuietUpdateCheckUtc = "";
                state.RecentSymbols = InstalledState.NormalizeRecentSymbols(prev.RecentSymbols);
                if (skinUserChanged && !string.IsNullOrWhiteSpace(initialThemePreset))
                {
                    state.ApplySkinPresetDefaults(initialThemePreset);
                    log("已应用新选择的候选栏皮肤方案：" + state.ThemePreset);
                }
                if (companionUserChanged)
                {
                    state.CompanionMode = InstalledState.SanitizeCompanionMode(companionMode);
                    state.PetSkin = InstalledState.SanitizePetSkin(petSkin);
                    state.CompanionAutoStart = companionAutoStart;
                }
                else
                {
                    state.CompanionMode = InstalledState.SanitizeCompanionMode(prev.CompanionMode);
                    state.PetSkin = InstalledState.SanitizePetSkin(prev.PetSkin);
                    state.CompanionAutoStart = prev.CompanionAutoStart;
                }
                if (!string.IsNullOrWhiteSpace(normalizedSync))
                {
                    state.SyncMode = "folder";
                    state.SyncDir = normalizedSync;
                }
                else if (syncUserChanged)
                {
                    state.SyncMode = "local";
                    state.SyncDir = "";
                }
                else
                {
                    state.SyncMode = InstalledState.SanitizeSyncMode(prev.SyncMode, prev.SyncDir);
                    state.SyncDir = prev.SyncDir ?? "";
                }
                log("检测到已有配置，已保留个人主题、字号、性能档位、按键习惯与同步设置。");
            }
            else
            {
                string recId, recSync;
                ConfigGenerator.ReadInstallationSyncInfo(state.UserDataDir, out recId, out recSync);
                if (!string.IsNullOrEmpty(recId)) state.InstallationId = recId;
                if (string.IsNullOrWhiteSpace(normalizedSync) && !string.IsNullOrWhiteSpace(recSync))
                {
                    normalizedSync = recSync;
                    log("已从已有 installation.yaml 恢复同步目录与设备标识。");
                }
                state.SyncDir = normalizedSync;
                state.SyncMode = string.IsNullOrWhiteSpace(normalizedSync) ? "local" : "folder";
                if (!string.IsNullOrWhiteSpace(initialThemePreset))
                {
                    state.ApplySkinPresetDefaults(initialThemePreset);
                    log("已应用初始候选栏皮肤方案：" + state.ThemePreset);
                }
                state.CompanionMode = InstalledState.SanitizeCompanionMode(companionMode);
                state.PetSkin = InstalledState.SanitizePetSkin(petSkin);
                state.CompanionAutoStart = companionAutoStart;
                state.PetEdgeDock = false;
                state.PetPosX = -1;
                state.PetPosY = -1;
                state.PetSyncSkinColor = true;
                state.RecentSymbols = InstalledState.NormalizeRecentSymbols(null);
            }
            state.AutoUpdateWeekly = enableWeeklyAutoUpdate;

            string stageDir = Path.Combine(Path.GetTempPath(), "rime-setup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stageDir);

            try
            {
                progress(3, "正在准备安装目录与权限...");
                SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionExitEventName);
                Thread.Sleep(350);
                SystemIntegration.StopProcessesByName(new string[] { "RimeCompanion", "RimeManager" }, Process.GetCurrentProcess().Id);
                SystemIntegration.StopWeasel(state.WeaselDir, log);

                Directory.CreateDirectory(state.RootDir);
                Directory.CreateDirectory(state.WeaselDir);
                Directory.CreateDirectory(state.UserDataDir);
                Directory.CreateDirectory(state.ManagerDir);

                SystemIntegration.GrantUserWritePermissions(state.UserDataDir, log);
                SystemIntegration.GrantUserWritePermissions(state.ManagerDir, log);
                SystemIntegration.SetRimeUserDirRegistry(state.UserDataDir);
                log("已预设 RimeUserDir 注册表指向: " + state.UserDataDir);

                string weaselInstaller = Path.Combine(stageDir, "weasel-installer.exe");
                string iceZip = Path.Combine(stageDir, "rime-ice.zip");
                string gramFile = Path.Combine(stageDir, "wanxiang-lts-zh-hans.gram");
                string managerExe = Path.Combine(state.ManagerDir, "RimeManager.exe");
                string companionExe = Path.Combine(state.ManagerDir, "RimeCompanion.exe");

                PackageManifest manifest;
                bool isOnlineOnly = false;
                progress(8, "正在解包安装组件...");
                using (ZipArchive zip = PayloadArchive.OpenEmbeddedZip(exePath))
                {
                    manifest = PayloadArchive.ReadManifest(zip);
                    isOnlineOnly = string.Equals(manifest.InstallerMode, "online", StringComparison.OrdinalIgnoreCase);
                    state.PackageVersion = manifest.PackageVersion;
                    state.WeaselVersion = manifest.WeaselVersion;
                    state.RimeIceSha = manifest.RimeIceSha;
                    state.RimeIceDate = manifest.RimeIceDate;
                    if (installGrammarModel)
                    {
                        state.GramUpdatedAt = manifest.GramUpdatedAt;
                        state.GramSize = manifest.GramSize;
                    }

                    PayloadArchive.ExtractEntryToFile(zip, "RimeManager.exe", managerExe, null);
                    PayloadArchive.ExtractEntryToFile(zip, "RimeCompanion.exe", companionExe, null);
                    if (zip.GetEntry("LICENSE") != null)
                    {
                        PayloadArchive.ExtractEntryToFile(zip, "LICENSE", Path.Combine(state.ManagerDir, "LICENSE"), null);
                    }
                    if (zip.GetEntry("THIRD_PARTY_NOTICES.md") != null)
                    {
                        PayloadArchive.ExtractEntryToFile(zip, "THIRD_PARTY_NOTICES.md", Path.Combine(state.ManagerDir, "THIRD_PARTY_NOTICES.md"), null);
                    }

                    if (!isOnlineOnly)
                    {
                        PayloadArchive.ExtractEntryToFile(zip, "weasel-installer.exe", weaselInstaller, null);
                        PayloadArchive.ExtractEntryToFile(zip, "rime-ice.zip", iceZip, null);
                        if (installGrammarModel)
                        {
                            PayloadArchive.ExtractEntryToFile(zip, "wanxiang-lts-zh-hans.gram", gramFile,
                                delegate(long copied, long total)
                                {
                                    if (total > 0)
                                    {
                                        int pct = 10 + (int)(18.0 * copied / total);
                                        progress(pct, string.Format("正在解包万象语法模型... {0:F0}/{1:F0} MB", copied / 1048576.0, total / 1048576.0));
                                    }
                                });
                        }
                        else
                        {
                            log("按安装选项已跳过万象 LTS 语法模型（~366 MB）解包，可随时在配置中心一键补装。");
                        }
                    }
                }

                if (isOnlineOnly)
                {
                    progress(14, installGrammarModel
                        ? "在线安装模式：正在获取小狼毫、雾凇拼音与万象模型最新版本..."
                        : "在线安装模式：正在获取小狼毫与雾凇拼音最新版本（已跳过万象模型）...");
                    UpstreamSnapshot snap = UpstreamClient.CheckLatest(state.MirrorMode, state.CustomMirrorPrefix, log);
                    if (!snap.WeaselChecked || string.IsNullOrEmpty(snap.WeaselUrl))
                        throw new InvalidOperationException("在线查询最新版小狼毫失败，请检查网络连接或改用离线完整安装包。");
                    if (!snap.RimeIceChecked || string.IsNullOrEmpty(snap.RimeIceUrl))
                        throw new InvalidOperationException("在线查询最新雾凇拼音词库失败，请检查网络连接或改用离线完整安装包。");
                    if (installGrammarModel && (!snap.GramChecked || string.IsNullOrEmpty(snap.GramUrl)))
                        throw new InvalidOperationException("在线查询最新万象语法模型失败，请检查网络连接或改用离线完整安装包。");

                    progress(18, "正在下载小狼毫安装程序 " + snap.WeaselVersion + "...");
                    if (!UpstreamClient.DownloadFileWithFallback(snap.WeaselUrl, weaselInstaller, snap.WeaselSize, state.MirrorMode, state.CustomMirrorPrefix,
                        delegate(long r, long tot)
                        {
                            if (tot > 0) progress(18 + (int)(8.0 * r / tot), string.Format("下载小狼毫... {0:F1}/{1:F1} MB", r / 1048576.0, tot / 1048576.0));
                        },
                        log, PayloadArchive.ValidatePeExecutable, snap.WeaselSha256))
                    {
                        throw new InvalidOperationException("小狼毫在线下载失败，建议检查网络或改用离线完整安装包。");
                    }
                    state.WeaselVersion = snap.WeaselVersion;

                    progress(27, "正在下载雾凇拼音词库 (" + snap.RimeIceSha + ")...");
                    if (!UpstreamClient.DownloadFileWithFallback(snap.RimeIceUrl, iceZip, 0, state.MirrorMode, state.CustomMirrorPrefix,
                        delegate(long r, long tot)
                        {
                            int pct = (tot > 0) ? (27 + (int)(9.0 * r / tot)) : Math.Min(36, 27 + (int)(r / (4L * 1048576)));
                            progress(pct, string.Format("下载雾凇拼音... {0:F1} MB", r / 1048576.0));
                        },
                        log, PayloadArchive.ValidateRimeIceZip, null))
                    {
                        throw new InvalidOperationException("雾凇拼音在线下载失败，建议检查网络或改用离线完整安装包。");
                    }
                    state.RimeIceSha = snap.RimeIceSha;
                    state.RimeIceDate = snap.RimeIceDate;

                    if (installGrammarModel)
                    {
                        progress(37, string.Format("正在下载万象语法模型 ({0:F0} MB)...", snap.GramSize / 1048576.0));
                        if (!UpstreamClient.DownloadFileWithFallback(snap.GramUrl, gramFile, snap.GramSize, state.MirrorMode, state.CustomMirrorPrefix,
                            delegate(long r, long tot)
                            {
                                if (tot > 0) progress(37 + (int)(19.0 * r / tot), string.Format("下载万象模型... {0:F0}/{1:F0} MB", r / 1048576.0, tot / 1048576.0));
                            },
                            log, delegate(string p) { return new FileInfo(p).Length > 10L * 1024 * 1024; }, snap.GramSha256))
                        {
                            throw new InvalidOperationException("万象语法模型在线下载失败，建议检查网络或改用离线完整安装包。");
                        }
                        state.GramUpdatedAt = snap.GramUpdatedAt;
                        state.GramSize = snap.GramSize;
                        log(string.Format("在线组件下载校验完成：小狼毫 {0} | 雾凇 {1} | 万象 LTS ({2:F0} MB)",
                            state.WeaselVersion, state.RimeIceSha, state.GramSize / 1048576.0));
                    }
                    else
                    {
                        log(string.Format("在线组件下载校验完成：小狼毫 {0} | 雾凇 {1}（按安装选项未下载万象语法模型）",
                            state.WeaselVersion, state.RimeIceSha));
                    }
                }
                else
                {
                    log(installGrammarModel
                        ? string.Format("已载入离线基准：小狼毫 {0} | 雾凇 {1} | 万象 LTS ({2:F0} MB)",
                            manifest.WeaselVersion, manifest.RimeIceSha, manifest.GramSize / 1048576.0)
                        : string.Format("已载入离线基准：小狼毫 {0} | 雾凇 {1}（按安装选项未包含万象语法模型）",
                            manifest.WeaselVersion, manifest.RimeIceSha));
                }

                if (!isOnlineOnly && checkOnlineLatest)
                {
                    progress(30, "正在联网检查是否有更新的官方版本（超时或断网将自动使用离线包）...");
                    UpstreamSnapshot snap = UpstreamClient.CheckLatest(state.MirrorMode, state.CustomMirrorPrefix, log);

                    if (snap.WeaselChecked && !string.IsNullOrEmpty(snap.WeaselUrl) &&
                        SystemIntegration.CompareVersions(snap.WeaselVersion, manifest.WeaselVersion) > 0)
                    {
                        string dlWeasel = Path.Combine(stageDir, "weasel-latest.exe");
                        log("发现新版小狼毫 " + snap.WeaselVersion + "，尝试在线获取...");
                        if (UpstreamClient.DownloadFileWithFallback(snap.WeaselUrl, dlWeasel, snap.WeaselSize, state.MirrorMode, state.CustomMirrorPrefix, null, log, PayloadArchive.ValidatePeExecutable, snap.WeaselSha256))
                        {
                            weaselInstaller = dlWeasel;
                            state.WeaselVersion = snap.WeaselVersion;
                            log("已切换为最新小狼毫安装包: " + snap.WeaselVersion);
                        }
                        else
                        {
                            log("新版小狼毫在线下载未成功，自动回退使用内置离线版本 " + manifest.WeaselVersion);
                        }
                    }

                    if (snap.RimeIceChecked && !string.IsNullOrEmpty(snap.RimeIceUrl) &&
                        !string.Equals(snap.RimeIceSha, manifest.RimeIceSha, StringComparison.OrdinalIgnoreCase))
                    {
                        string dlIce = Path.Combine(stageDir, "rime-ice-latest.zip");
                        log("发现新版雾凇拼音 (" + snap.RimeIceSha + ")，尝试在线获取...");
                        if (UpstreamClient.DownloadFileWithFallback(snap.RimeIceUrl, dlIce, 0, state.MirrorMode, state.CustomMirrorPrefix,
                            delegate(long r, long tot)
                            {
                                int pct = (tot > 0) ? (32 + (int)(6.0 * r / tot)) : Math.Min(38, 32 + (int)(r / (4L * 1048576)));
                                progress(pct, string.Format("下载最新雾凇拼音... {0:F1} MB", r / 1048576.0));
                            },
                            log,
                            PayloadArchive.ValidateRimeIceZip))
                        {
                            iceZip = dlIce;
                            state.RimeIceSha = snap.RimeIceSha;
                            state.RimeIceDate = snap.RimeIceDate;
                            log("已切换为最新雾凇拼音: " + snap.RimeIceSha);
                        }
                        else
                        {
                            log("新版雾凇拼音在线下载未成功，自动回退使用内置离线版本。");
                        }
                    }

                    if (installGrammarModel && snap.GramChecked && !string.IsNullOrEmpty(snap.GramUrl) &&
                        (!string.Equals(snap.GramUpdatedAt, manifest.GramUpdatedAt, StringComparison.OrdinalIgnoreCase) || snap.GramSize != manifest.GramSize))
                    {
                        string dlGram = Path.Combine(stageDir, "gram-latest.gram");
                        log("发现新版万象语法模型 (" + snap.GramUpdatedAt + ")，尝试在线获取...");
                        if (UpstreamClient.DownloadFileWithFallback(snap.GramUrl, dlGram, snap.GramSize, state.MirrorMode, state.CustomMirrorPrefix,
                            delegate(long r, long tot)
                            {
                                if (tot > 0) progress(35 + (int)(20.0 * r / tot), string.Format("下载最新万象模型... {0:F0}/{1:F0} MB", r / 1048576.0, tot / 1048576.0));
                            },
                            log,
                            delegate(string p) { return new FileInfo(p).Length > 10L * 1024 * 1024; },
                            snap.GramSha256))
                        {
                            gramFile = dlGram;
                            state.GramUpdatedAt = snap.GramUpdatedAt;
                            state.GramSize = snap.GramSize;
                            log("已切换为最新万象语法模型。");
                        }
                        else
                        {
                            log("新版万象模型在线下载未成功，自动回退使用内置离线版本。");
                        }
                    }
                }

                progress(58, "正在安装雾凇拼音方案与词库...");
                int extracted = PayloadArchive.ExtractRimeIceZipProtected(iceZip, state.UserDataDir, log);
                log("已写入雾凇拼音文件数: " + extracted);

                if (installGrammarModel && File.Exists(gramFile))
                {
                    progress(66, "正在放置万象 LTS 语法模型并生成个性化配置...");
                    string destGram = Path.Combine(state.UserDataDir, SystemIntegration.GrammarModelFileName);
                    SystemIntegration.SafeReplaceLargeFile(gramFile, destGram);
                    if (prev != null && !prevHadGramFile)
                    {
                        state.GrammarEnabled = true;
                    }
                }
                else
                {
                    progress(66, "正在生成个性化配置（纯雾凇词库模式）...");
                    if (prev == null)
                    {
                        state.GrammarEnabled = false;
                        state.GramUpdatedAt = "";
                        state.GramSize = 0;
                    }
                    ConfigGenerator.ReconcileGrammarStateWithDisk(state);
                }
                state.PerfProfile = state.DetectPerfProfile();

                ConfigGenerator.ApplyAllCustomConfigs(state);
                if (state.SyncMode == "folder" && !string.IsNullOrWhiteSpace(state.SyncDir))
                {
                    CloudSyncDetector.PinCloudFolderLocally(state.SyncDir, log);
                }

                string weaselBaseDir = Path.Combine(state.RootDir, "Weasel");
                progress(74, "正在静默安装小狼毫输入法本体到 " + weaselBaseDir + " ...");
                SystemIntegration.PrepareWeaselInstallDirRegistry(weaselBaseDir);
                // NSIS /D= MUST be the last parameter and MUST NOT be quoted
                int weaselExit = SystemIntegration.RunCommandHidden(weaselInstaller, "/S /D=" + weaselBaseDir, 150000);
                log("小狼毫官方安装器退出码: " + weaselExit);
                if (weaselExit != 0)
                {
                    throw new InvalidOperationException("小狼毫本体安装失败，退出码: " + weaselExit);
                }

                string resolvedWeasel = SystemIntegration.ResolveWeaselDir(weaselBaseDir, state.RootDir);
                if (!File.Exists(Path.Combine(resolvedWeasel, "WeaselDeployer.exe")))
                {
                    throw new FileNotFoundException(
                        string.Format("安装后未找到 WeaselDeployer.exe（目标基目录={0}，解析路径={1}）", weaselBaseDir, resolvedWeasel));
                }
                state.WeaselDir = resolvedWeasel;
                log("已确认小狼毫程序目录: " + state.WeaselDir);

                // Clean up empty C:\Program Files\Rime if NSIS migrated a previous install away
                try
                {
                    string defaultProgramRime = @"C:\Program Files\Rime";
                    if (!state.RootDir.Equals(defaultProgramRime, StringComparison.OrdinalIgnoreCase) &&
                        Directory.Exists(defaultProgramRime) &&
                        Directory.GetFileSystemEntries(defaultProgramRime).Length == 0)
                    {
                        Directory.Delete(defaultProgramRime, false);
                        log("已清理空的旧目录: " + defaultProgramRime);
                    }
                }
                catch { }

                progress(85, "正在锁定用户数据目录、配置中心与卸载注册表...");
                string weaselSetup = Path.Combine(state.WeaselDir, "WeaselSetup.exe");
                if (File.Exists(weaselSetup))
                {
                    // WeaselSetup.cpp matches raw lpCmdLine prefix L"/userdir:" verbatim (spaces preserved); quotes break matching and pop up CustomInstall GUI
                    SystemIntegration.RunCommandHidden(weaselSetup, "/userdir:" + state.UserDataDir, 15000, state.WeaselDir);
                }
                SystemIntegration.SetRimeUserDirRegistry(state.UserDataDir);
                SystemIntegration.GrantUserWritePermissions(state.UserDataDir, log);
                SystemIntegration.GrantUserWritePermissions(state.ManagerDir, log);

                state.LastUpdateUtc = DateTime.UtcNow.ToString("o");
                JsonHelper.SaveState(Path.Combine(state.ManagerDir, "state.json"), state);

                SystemIntegration.SetCompanionAutoStart(managerExe, state.CompanionAutoStart && InstalledState.SanitizeCompanionMode(state.CompanionMode) != "off", log);
                SystemIntegration.SetupStartMenuShortcuts(state);
                SystemIntegration.RegisterCleanUninstall(state);
                SystemIntegration.SetWeaselServerIfeoPriority(state.HighPriorityServer, log);
                SystemIntegration.SetScheduledTask(
                    SystemIntegration.TaskAutoUpdateName,
                    managerExe,
                    "--auto-update",
                    state.AutoUpdateWeekly,
                    state.AutoUpdateFreq,
                    state.AutoUpdateDayOfWeek,
                    state.AutoUpdateDayOfMonth,
                    4,
                    state.AutoUpdateTime,
                    log);
                if (state.AutoSyncDaily && state.IsSyncConfigured())
                {
                    SystemIntegration.SetScheduledTask(
                        SystemIntegration.TaskAutoSyncName,
                        managerExe,
                        "--auto-sync",
                        true,
                        state.AutoSyncFreq,
                        state.AutoSyncDayOfWeek,
                        1,
                        state.AutoSyncIntervalHours,
                        state.AutoSyncTime,
                        log);
                }
                SystemIntegration.SetLogonWarmupTask(
                    managerExe,
                    state.WarmupCache || state.HighPriorityServer,
                    log);
                SystemIntegration.ManageNativeImage(managerExe, true, log);
                SystemIntegration.ConfigureWindowsDefenderExclusions(state.RootDir, state.UserDataDir, true, log);

                progress(92, state.GrammarEnabled
                    ? "正在首次部署编译词库与语法模型（约需数秒）..."
                    : "正在首次部署编译雾凇词库与方案（约需数秒）...");
                SystemIntegration.DeployWeasel(state.WeaselDir, state.RootDir, state.HighPriorityServer, log);
                SystemIntegration.VerifyGrammarDeploymentState(state, log);
                if (state.HighPriorityServer)
                {
                    SystemIntegration.BoostWeaselServerPriority(log);
                }
                if (state.WarmupCache)
                {
                    double mb, sec;
                    SystemIntegration.WarmupRimeCache(state, log, out mb, out sec);
                }
                if (InstalledState.SanitizeCompanionMode(state.CompanionMode) != "off")
                {
                    SystemIntegration.ApplyCompanionRuntimeState(state, managerExe, true);
                    log("已启动" + ProductIdentity.CompanionNameZh + "（系统托盘" + (state.CompanionMode == "pet" ? "与桌面助手" : "与热键 Ctrl+Alt+R") + "）。");
                }

                progress(100, "安装完成！");
                return state;
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }

        private static string ResolveSuiteRootForUpgrade(string rootDir, bool rootExplicit)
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

        private static int RunInteractiveSuiteUpgrade(string rootDir, bool rootExplicit, int waitPid, string fromVersion, bool relaunchManager)
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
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
            PayloadArchive.ValidateSongYunSuiteStub(exePath, null, out targetVer, out stubErr);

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
                    ExecuteSuiteInPlaceUpgrade(resolvedRoot, true, waitPid, fromVersion, relaunchManager, progress, wrappedLog);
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
                ScheduleTempInstallerCleanup(exePath);
                return 0;
            }
            return 1;
        }

        private static int RunSilentSuiteUpgrade(string rootDir, bool rootExplicit, int waitPid, string fromVersion, bool relaunchManager)
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            string resolvedRoot = ResolveSuiteRootForUpgrade(rootDir, rootExplicit);
            var sb = new StringBuilder();
            string logPath = Path.Combine(Path.GetTempPath(), "songyun-suite-upgrade.log");
            Action<string> log = delegate(string msg)
            {
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg);
            };
            try
            {
                ExecuteSuiteInPlaceUpgrade(resolvedRoot, true, waitPid, fromVersion, relaunchManager, null, log);
                try { File.WriteAllText(logPath, sb.ToString(), new UTF8Encoding(false)); } catch { }
                ScheduleTempInstallerCleanup(exePath);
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

        public static InstalledState ExecuteSuiteInPlaceUpgrade(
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

            string exePath = Assembly.GetExecutingAssembly().Location;
            progress(6, "正在校验安装包与目标目录...");
            string resolvedRoot = ResolveSuiteRootForUpgrade(rootDir, rootExplicit);
            string normalizedRoot, rootErr;
            if (!SystemIntegration.ValidateInstallRoot(resolvedRoot, out normalizedRoot, out rootErr))
            {
                throw new ArgumentException(rootErr);
            }

            string stubVer, stubErr;
            if (!PayloadArchive.ValidateSongYunSuiteStub(exePath, null, out stubVer, out stubErr))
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

                using (ZipArchive zip = PayloadArchive.OpenEmbeddedZip(exePath))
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
                state.PackageVersion = manifest != null && !string.IsNullOrWhiteSpace(manifest.PackageVersion) ? manifest.PackageVersion : stubVer;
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

                progress(72, "正在刷新目录权限、快捷方式与原生映像缓存...");
                SystemIntegration.SetRimeUserDirRegistry(state.UserDataDir);
                SystemIntegration.GrantUserWritePermissions(state.UserDataDir, log);
                SystemIntegration.GrantUserWritePermissions(state.ManagerDir, log);
                SystemIntegration.SetCompanionAutoStart(managerExe, state.CompanionAutoStart && InstalledState.SanitizeCompanionMode(state.CompanionMode) != "off", log);
                SystemIntegration.SetupStartMenuShortcuts(state);
                SystemIntegration.RegisterCleanUninstall(state);
                SystemIntegration.SetWeaselServerIfeoPriority(state.HighPriorityServer, log);
                SystemIntegration.SetLogonWarmupTask(managerExe, state.WarmupCache || state.HighPriorityServer, log);
                SystemIntegration.ManageNativeImage(managerExe, true, log);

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
                    SystemIntegration.ApplyCompanionRuntimeState(state, managerExe, true);
                    log("已恢复运行 " + ProductIdentity.CompanionNameZh + "。");
                }
                if (relaunchManager && File.Exists(managerExe))
                {
                    string safePrev = prevVer.Replace("\"", "").Trim();
                    string mgrArgs = string.IsNullOrEmpty(safePrev) ? "" : ("--upgraded-from \"" + safePrev + "\"");
                    SystemIntegration.StartProcessNonElevatedIfPossible(managerExe, mgrArgs, state.ManagerDir);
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

        private static bool IsTempSuiteUpgradeInstaller(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return false;
            try
            {
                string fullExe = Path.GetFullPath(exePath);
                string fullTemp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
                string fileName = Path.GetFileName(fullExe);
                return fullExe.StartsWith(fullTemp, StringComparison.OrdinalIgnoreCase) &&
                       fileName.StartsWith("SongYun-SuiteUpgrade-", StringComparison.OrdinalIgnoreCase) &&
                       fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static void ScheduleTempInstallerCleanup(string exePath)
        {
            if (!IsTempSuiteUpgradeInstaller(exePath)) return;
            try
            {
                string batPath = Path.Combine(Path.GetTempPath(), "songyun-upgr-clean-" + Guid.NewGuid().ToString("N") + ".cmd");
                string escExe = Path.GetFullPath(exePath).Replace("%", "%%");
                var sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine("setlocal DisableDelayedExpansion");
                sb.AppendLine("ping 127.0.0.1 -n 4 >nul");
                sb.AppendLine("for /L %%i in (1,1,6) do (");
                sb.AppendLine("  if exist \"" + escExe + "\" (");
                sb.AppendLine("    del /f /q \"" + escExe + "\" >nul 2>&1");
                sb.AppendLine("    if exist \"" + escExe + "\" ping 127.0.0.1 -n 2 >nul");
                sb.AppendLine("  )");
                sb.AppendLine(")");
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
    }
}
