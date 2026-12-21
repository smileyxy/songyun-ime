// Offline --self-test harness verifying config generation, companion sync, and mock WebDAV sync.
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
        private static int RunSelfTest(string reportPath)
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "rime-mgr-selftest-" + Guid.NewGuid().ToString("N"));
            var sb = new StringBuilder();
            try
            {
                // 1. Config generation & validation
                InstalledState s = InstalledState.CreateDefault(tmpDir);
                s.UserDataDir = Path.Combine(tmpDir, "UserData");
                s.SyncMode = "folder";
                s.SyncDir = Path.Combine(tmpDir, "FakeCloud", "RimeSync");
                ConfigGenerator.ApplyAllCustomConfigs(s);

                string yamlReport;
                if (!ConfigGenerator.ValidateGeneratedFiles(s.UserDataDir, out yamlReport))
                {
                    throw new InvalidDataException("YAML check failed: " + yamlReport);
                }

                // Verify installation.yaml readback
                string readId, readSync;
                ConfigGenerator.ReadInstallationSyncInfo(s.UserDataDir, out readId, out readSync);
                if (readId != s.InstallationId || readSync != s.SyncDir)
                    throw new InvalidDataException("installation.yaml sync info roundtrip failed");

                // Also verify webdav & local modes write effective sync_dir
                s.SyncMode = "webdav";
                ConfigGenerator.ApplyAllCustomConfigs(s);
                ConfigGenerator.ReadInstallationSyncInfo(s.UserDataDir, out readId, out readSync);
                if (readSync != WebDavSyncClient.GetLocalStagingDir(s.ManagerDir))
                    throw new InvalidOperationException("webdav ApplyAllCustomConfigs did not write WebDavSync staging dir");
                s.SyncMode = "local";
                ConfigGenerator.ApplyAllCustomConfigs(s);
                ConfigGenerator.ReadInstallationSyncInfo(s.UserDataDir, out readId, out readSync);
                if (!string.IsNullOrEmpty(readSync))
                    throw new InvalidOperationException("local ApplyAllCustomConfigs should write empty sync_dir");
                s.SyncMode = "folder";

                // Verify alternate themes & emoji off & inline off
                s.ThemePreset = "peach_blossom";
                s.FontPoint = 12;
                s.EmojiEnabled = false;
                s.InlinePreedit = false;
                ConfigGenerator.ApplyAllCustomConfigs(s);
                string altReport;
                if (!ConfigGenerator.ValidateGeneratedFiles(s.UserDataDir, out altReport))
                {
                    throw new InvalidDataException("Alt YAML check failed: " + altReport);
                }

                // 2. Semantic version comparison
                if (SystemIntegration.CompareVersions("0.17.4", "0.17.4.0") != 0)
                    throw new InvalidOperationException("CompareVersions 0.17.4 vs 0.17.4.0 failed");
                if (SystemIntegration.CompareVersions("v0.17.10", "0.17.9") <= 0)
                    throw new InvalidOperationException("CompareVersions v0.17.10 > 0.17.9 failed");
                if (SystemIntegration.CompareVersions("0.17.4", "0.18.0") >= 0)
                    throw new InvalidOperationException("CompareVersions 0.17.4 < 0.18.0 failed");

                // 3. ResolveWeaselDir numeric version sorting (0.17.10 > 0.17.9)
                string fakeWeaselBase = Path.Combine(tmpDir, "Weasel");
                string w9 = Path.Combine(fakeWeaselBase, "weasel-0.17.9");
                string w10 = Path.Combine(fakeWeaselBase, "weasel-0.17.10");
                Directory.CreateDirectory(w9);
                Directory.CreateDirectory(w10);
                File.WriteAllText(Path.Combine(w9, "WeaselDeployer.exe"), "stub");
                File.WriteAllText(Path.Combine(w10, "WeaselDeployer.exe"), "stub");
                string resolvedW = SystemIntegration.ResolveWeaselDir(fakeWeaselBase, tmpDir);
                if (!string.Equals(resolvedW, w10, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ResolveWeaselDir picked wrong version: " + resolvedW);

                // 4. Corrupt state.json recovery & SaveState roundtrip
                string stateFile = Path.Combine(tmpDir, "Manager", "state.json");
                Directory.CreateDirectory(Path.GetDirectoryName(stateFile));
                File.WriteAllText(stateFile, "{ broken json !!!", Encoding.UTF8);
                if (JsonHelper.LoadState(stateFile) != null)
                    throw new InvalidOperationException("LoadState did not return null on corrupt JSON");
                JsonHelper.SaveState(stateFile, s);
                InstalledState reloaded = JsonHelper.LoadState(stateFile);
                if (reloaded == null || reloaded.FontPoint != 12 || reloaded.ThemePreset != "peach_blossom")
                    throw new InvalidOperationException("SaveState/LoadState roundtrip failed");

                // 5. Path validation edge cases
                string normPath, errMsg;
                if (SystemIntegration.ValidateInstallRoot(@"D:\", out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateInstallRoot should reject drive root");
                if (SystemIntegration.ValidateInstallRoot("Rime", out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateInstallRoot should reject relative path");
                if (SystemIntegration.ValidateInstallRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows), out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateInstallRoot should reject Windows dir");
                if (!SystemIntegration.ValidateInstallRoot(tmpDir, out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateInstallRoot rejected valid temp dir: " + errMsg);

                if (SystemIntegration.ValidateSyncDir(s.UserDataDir, s.UserDataDir, out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateSyncDir should reject UserDataDir itself");
                if (SystemIntegration.ValidateSyncDir(Path.Combine(s.UserDataDir, "sub"), s.UserDataDir, out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateSyncDir should reject subdir of UserDataDir");
                if (!SystemIntegration.ValidateSyncDir(s.SyncDir, s.UserDataDir, out normPath, out errMsg))
                    throw new InvalidOperationException("ValidateSyncDir rejected valid sync dir: " + errMsg);

                // 6. Protected user path rules
                if (!PayloadArchive.IsProtectedUserPath("custom_phrase.txt") ||
                    !PayloadArchive.IsProtectedUserPath("default.custom.yaml") ||
                    !PayloadArchive.IsProtectedUserPath("rime_ice_slim.dict.yaml") ||
                    !PayloadArchive.IsProtectedUserPath("lua/suite_fast_translator.lua") ||
                    !PayloadArchive.IsProtectedUserPath("icons/tip_bilingual_cn.ico") ||
                    !PayloadArchive.IsProtectedUserPath("rime_ice.userdb/LOCK") ||
                    !PayloadArchive.IsProtectedUserPath("build/weasel.yaml") ||
                    !PayloadArchive.IsProtectedUserPath("sync/test"))
                    throw new InvalidOperationException("Protected user path check failed");

                // 7. SafeReplaceLargeFile
                string srcBig = Path.Combine(tmpDir, "src.gram");
                string dstBig = Path.Combine(tmpDir, "UserData", "dst.gram");
                File.WriteAllText(dstBig, "OLD-CONTENT", Encoding.UTF8);
                File.WriteAllText(srcBig, "NEW-CONTENT-12345", Encoding.UTF8);
                SystemIntegration.SafeReplaceLargeFile(srcBig, dstBig);
                if (File.ReadAllText(dstBig, Encoding.UTF8) != "NEW-CONTENT-12345" || File.Exists(srcBig))
                    throw new InvalidOperationException("SafeReplaceLargeFile verification failed");

                // 8. Mirror URL candidates & scheme normalization
                List<string> autoUrls = UpstreamClient.BuildCandidateUrls("https://github.com/a/b", "auto", "");
                List<string> customUrls = UpstreamClient.BuildCandidateUrls("https://github.com/a/b", "custom", "https://my.mirror");
                List<string> noSchemeUrls = UpstreamClient.BuildCandidateUrls("https://github.com/a/b", "custom", "ghfast.top");
                if (autoUrls.Count < 2 || customUrls.Count != 2 || !customUrls[0].StartsWith("https://my.mirror/") ||
                    !noSchemeUrls[0].StartsWith("https://ghfast.top/https://github.com/"))
                    throw new InvalidOperationException("BuildCandidateUrls check failed");

                // 9. Embedded app icon check (both big and small native frames)
                IntPtr hBigIc, hSmallIc;
                if (!SystemIntegration.TryExtractOwnAppIconHandles(out hBigIc, out hSmallIc) || hBigIc == IntPtr.Zero || hSmallIc == IntPtr.Zero)
                    throw new InvalidOperationException("Native big/small app icon handles could not be extracted from RimeManager.exe");
                SystemIntegration.DestroyIconHandle(hBigIc);
                SystemIntegration.DestroyIconHandle(hSmallIc);
                using (Icon ownIcon = SystemIntegration.LoadOwnAppIcon())
                {
                    if (ownIcon == null || ownIcon.Width <= 0)
                        throw new InvalidOperationException("Embedded app icon could not be extracted from RimeManager.exe");
                }

                // 10. ProbeZihaoSyncDir false-positive immunity & multi-app iOS Rime iCloud probing
                string fakeIcloud = Path.Combine(tmpDir, "FakeICloud");
                Directory.CreateDirectory(Path.Combine(fakeIcloud, "Share"));
                Directory.CreateDirectory(Path.Combine(fakeIcloud, "Shared"));
                if (CloudSyncDetector.ProbeZihaoSyncDir(fakeIcloud) != null ||
                    CloudSyncDetector.ProbeDefaultICloudSyncDir(fakeIcloud) != null)
                    throw new InvalidOperationException("ProbeZihaoSyncDir falsely matched Share/Shared");
                List<ICloudSyncOption> emptyOpts = CloudSyncDetector.ProbeICloudRimeOptions(fakeIcloud);
                if (emptyOpts.Count != 1 || emptyOpts[0].AppId != "generic" || emptyOpts[0].Exists)
                    throw new InvalidOperationException("ProbeICloudRimeOptions fallback generic entry failed");

                string hamsterDir = Path.Combine(fakeIcloud, "iCloud~dev~fuxiao~app~hamsterapp", "RIME", "sync");
                Directory.CreateDirectory(hamsterDir);
                if (!string.Equals(CloudSyncDetector.ProbeDefaultICloudSyncDir(fakeIcloud), hamsterDir, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ProbeDefaultICloudSyncDir failed to match Hamster RIME/sync");

                string hamster3Dir = Path.Combine(fakeIcloud, "iCloud~com~ihsiao~apps~hamster3", "sync");
                Directory.CreateDirectory(hamster3Dir);
                string irimeDir = Path.Combine(fakeIcloud, "iCloud~com~jimmy54~iRime");
                Directory.CreateDirectory(irimeDir);
                string hareDir = Path.Combine(fakeIcloud, "iCloud~com~hareime~app");
                Directory.CreateDirectory(hareDir);
                if (!string.Equals(CloudSyncDetector.ProbeZihaoSyncDir(fakeIcloud), hareDir, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ProbeZihaoSyncDir failed to prioritize iCloud~com~hareime~app");
                List<ICloudSyncOption> multiOpts = CloudSyncDetector.ProbeICloudRimeOptions(fakeIcloud);
                if (multiOpts.Count != 5 || multiOpts[0].AppId != "zihao" || multiOpts[1].AppId != "hamster" ||
                    multiOpts[2].AppId != "hamster3" || multiOpts[3].AppId != "irime" || multiOpts[4].AppId != "generic")
                    throw new InvalidOperationException("ProbeICloudRimeOptions failed to list all iOS Rime apps in priority order");

                // 11. ScheduleSelfCleanup batch test with spaces, parens, ampersand & Chinese
                string specialRoot = Path.Combine(tmpDir, "测试 Rime (x86) & Co");
                string specialMgr = Path.Combine(specialRoot, "Manager");
                Directory.CreateDirectory(specialMgr);
                File.WriteAllText(Path.Combine(specialMgr, "dummy.txt"), "x", Encoding.UTF8);
                SystemIntegration.ScheduleSelfCleanup(specialMgr, specialRoot, null);
                DateTime waitLimit = DateTime.UtcNow.AddSeconds(6);
                while (Directory.Exists(specialRoot) && DateTime.UtcNow < waitLimit)
                {
                    Thread.Sleep(150);
                }
                if (Directory.Exists(specialMgr) || Directory.Exists(specialRoot))
                    throw new InvalidOperationException("ScheduleSelfCleanup failed to remove special-char directory");

                // 12. Presets, v1..v9 -> v10 state migration & zero-loss pipeline / slim dict / speller / terminal / companion options
                InstalledState pTest = InstalledState.CreateDefault(tmpDir);
                if (pTest.ConfigSchemaVersion != 10 || pTest.FontPoint != 13 || pTest.PaddingPreset != "balanced" ||
                    pTest.LabelFormatStyle != "dot" || pTest.HoverType != "semi_hilite" ||
                    pTest.CompanionMode != "tray" || pTest.PetSkin != "3a" || !pTest.CompanionAutoStart ||
                    pTest.RecentSymbols == null || pTest.RecentSymbols.Count != 6)
                    throw new InvalidOperationException("Default ConfigSchemaVersion=10, FontPoint=13 or Companion defaults mismatch");
                if (pTest.PerfProfile != "smooth" || pTest.ShadowRadius != 0 || pTest.CollocationMaxLength != 4 ||
                    pTest.MaxHomophones != 5 || pTest.MaxHomographs != 5 || pTest.ContextualSuggestions ||
                    !pTest.WarmupCache || !pTest.HighPriorityServer ||
                    pTest.EnginePipelineMode != "fast" || pTest.DictScale != "full" ||
                    !pTest.RadicalLookupEnabled || !pTest.TraditionalizeEnabled || pTest.DisableSuperAbbrev ||
                    pTest.WordCompletionEnabled || !pTest.SpellingTypoTolerance ||
                    !pTest.SlimFontChain || pTest.TerminalAsciiMode)
                    throw new InvalidOperationException("Default smooth preset mismatch");

                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string smoothIce = File.ReadAllText(Path.Combine(pTest.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string smoothWeasel = File.ReadAllText(Path.Combine(pTest.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!smoothIce.Contains("lua_translator@*suite_fast_translator") ||
                    !smoothIce.Contains("lua_processor@*suite_select_char") ||
                    !smoothIce.Contains("lua_filter@*suite_corrector") ||
                    !smoothIce.Contains("translator/spelling_hints: 0") ||
                    !smoothIce.Contains("translator/always_show_comments: false") ||
                    !smoothIce.Contains("translator/enable_word_completion: false") ||
                    !smoothIce.Contains("translator/contextual_suggestions: false") ||
                    smoothIce.Contains("speller/algebra:") ||
                    smoothIce.Contains("force_gc") ||
                    !File.Exists(Path.Combine(pTest.UserDataDir, @"lua\suite_fast_translator.lua")) ||
                    !File.Exists(Path.Combine(pTest.UserDataDir, @"lua\suite_select_char.lua")) ||
                    !File.Exists(Path.Combine(pTest.UserDataDir, @"lua\suite_long_word.lua")) ||
                    !File.Exists(Path.Combine(pTest.UserDataDir, @"lua\suite_corrector.lua")) ||
                    !File.Exists(Path.Combine(pTest.UserDataDir, @"lua\suite_search.lua")))
                    throw new InvalidOperationException("Smooth fast Lua pipeline config or script missing");
                if (!smoothWeasel.Contains("style/font_face: \"Microsoft YaHei, Segoe UI, Segoe UI Emoji\"") ||
                    smoothWeasel.Contains("app_options/") ||
                    smoothWeasel.Contains("style/layout/min_width:") ||
                    !smoothWeasel.Contains("style/layout/min_height: 0") ||
                    !smoothWeasel.Contains("style/layout/linespacing: 134") ||
                    !smoothWeasel.Contains("style/layout/baseline: 108"))
                    throw new InvalidOperationException("Smooth weasel.custom.yaml SlimFontChain / TerminalAsciiMode / height stabilization mismatch");

                pTest.ApplyPerfProfile("extreme");
                if (pTest.DetectPerfProfile() != "extreme" || pTest.EnginePipelineMode != "cpp" || pTest.DictScale != "slim" ||
                    pTest.CollocationMaxLength != 4 || pTest.MaxHomophones != 5 || pTest.MaxHomographs != 5 ||
                    pTest.ContextualSuggestions || pTest.RadicalLookupEnabled || pTest.TraditionalizeEnabled ||
                    !pTest.DisableSuperAbbrev || pTest.WordCompletionEnabled || pTest.SpellingTypoTolerance)
                    throw new InvalidOperationException("Extreme preset mismatch");
                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string extIce = File.ReadAllText(Path.Combine(pTest.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string slimDict = File.ReadAllText(Path.Combine(pTest.UserDataDir, "rime_ice_slim.dict.yaml"), Encoding.UTF8);
                if (!extIce.Contains("translator/dictionary: rime_ice_slim") ||
                    !extIce.Contains("translator/user_dict: rime_ice") ||
                    !extIce.Contains("translator/enable_word_completion: false") ||
                    !extIce.Contains("radical_reverse_lookup/dictionary: rime_ice_slim") ||
                    !extIce.Contains("speller/algebra:") ||
                    extIce.Contains("- abbrev/") ||
                    !extIce.Contains("- derive/^([jqxy])u/$1v/") ||
                    extIce.Contains("ang$/$1nag/") ||
                    extIce.Contains("lua_processor@") ||
                    extIce.Contains("lua_translator@") ||
                    extIce.Contains("lua_filter@") ||
                    !slimDict.Contains("name: rime_ice_slim") ||
                    slimDict.Contains("\n  - cn_dicts/tencent") ||
                    !slimDict.Contains("3D打印") ||
                    !slimDict.Contains("M1"))
                    throw new InvalidOperationException("Extreme pure C++ / slim dict YAML generation failed");

                pTest.ApplyPerfProfile("accuracy");
                if (pTest.DetectPerfProfile() != "accuracy" || pTest.CollocationMaxLength != 5 || pTest.MaxHomophones != 7 || pTest.ContextualSuggestions || pTest.EnginePipelineMode != "fast")
                    throw new InvalidOperationException("Accuracy preset mismatch");

                pTest.ApplyPerfProfile("lite");
                if (pTest.DetectPerfProfile() != "lite" || pTest.GrammarEnabled || pTest.WarmupCache || pTest.HighPriorityServer ||
                    pTest.EnginePipelineMode != "cpp" || pTest.DictScale != "slim")
                    throw new InvalidOperationException("Lite preset mismatch");
                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string liteIce = File.ReadAllText(Path.Combine(pTest.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (liteIce.Contains("grammar/language:") || !liteIce.Contains("contextual_suggestions: false"))
                    throw new InvalidOperationException("Lite preset YAML did not disable grammar properly");

                // Test Emoji off, DisableSuperAbbrev, WordCompletionEnabled, SpellingTypoTolerance, and TerminalAsciiMode
                pTest.ApplyPerfProfile("smooth");
                pTest.EmojiEnabled = false;
                pTest.DisableSuperAbbrev = true;
                pTest.TerminalAsciiMode = true;
                if (pTest.DetectPerfProfile() != "custom")
                    throw new InvalidOperationException("DisableSuperAbbrev should mark profile as custom");
                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string advIce = File.ReadAllText(Path.Combine(pTest.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string advWsl = File.ReadAllText(Path.Combine(pTest.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (advIce.Contains("simplifier@emoji") ||
                    !advIce.Contains("speller/algebra:") ||
                    advIce.Contains("- abbrev/") ||
                    !advIce.Contains("ang$/$1nag/") ||
                    !advIce.Contains("- derive/"))
                    throw new InvalidOperationException("Emoji-off / DisableSuperAbbrev YAML check failed");

                pTest.ApplyPerfProfile("smooth");
                pTest.WordCompletionEnabled = true;
                pTest.SpellingTypoTolerance = false;
                if (pTest.DetectPerfProfile() != "custom")
                    throw new InvalidOperationException("WordCompletionEnabled / SpellingTypoTolerance off should mark profile as custom");
                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string advIce2 = File.ReadAllText(Path.Combine(pTest.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (!advIce2.Contains("translator/enable_word_completion: true") ||
                    !advIce2.Contains("speller/algebra:") ||
                    !advIce2.Contains("- abbrev/^([a-z]).+$/$1/") ||
                    advIce2.Contains("ang$/$1nag/"))
                    throw new InvalidOperationException("WordCompletionEnabled / SpellingTypoTolerance YAML check failed");
                pTest.WordCompletionEnabled = false;
                pTest.SpellingTypoTolerance = true;
                pTest.EmojiEnabled = false;
                pTest.TerminalAsciiMode = true;
                if (!advWsl.Contains("style/font_face: \"Microsoft YaHei, Segoe UI\"") ||
                    advWsl.Contains("Segoe UI Emoji") ||
                    !advWsl.Contains("app_options/wt.exe/ascii_mode: true") ||
                    !advWsl.Contains("app_options/powershell.exe/ascii_mode: true"))
                    throw new InvalidOperationException("Emoji-off font_face or TerminalAsciiMode YAML check failed");

                pTest.ApplyPerfProfile("smooth");
                pTest.ApplySkinPresetDefaults("apple_sequoia");
                if (pTest.ShadowRadius != 6 || pTest.DetectPerfProfile() != "smooth")
                    throw new InvalidOperationException("Applying skin preset defaults should keep smooth perf profile intact");
                pTest.ApplySkinPresetDefaults("wechat");
                pTest.EmojiEnabled = true;
                pTest.TerminalAsciiMode = false;
                pTest.HorizontalLayout = false;
                pTest.ShiftLeftAction = "inline_ascii";
                pTest.ShadowRadius = 2;
                pTest.PaddingPreset = "flush";
                if (pTest.DetectPerfProfile() != "smooth")
                    throw new InvalidOperationException("ShadowRadius must remain decoupled from DetectPerfProfile");
                pTest.MaxHomophones = 6;
                if (pTest.DetectPerfProfile() != "custom")
                    throw new InvalidOperationException("DetectPerfProfile should return custom when engine knob tweaked");
                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string customDef = File.ReadAllText(Path.Combine(pTest.UserDataDir, "default.custom.yaml"), Encoding.UTF8);
                string customWeasel = File.ReadAllText(Path.Combine(pTest.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!customDef.Contains("Shift_L: inline_ascii") ||
                    !customWeasel.Contains("style/horizontal: false") ||
                    customWeasel.Contains("style/layout/min_width:") ||
                    !customWeasel.Contains("style/layout/linespacing: 134") ||
                    !customWeasel.Contains("style/layout/baseline: 108") ||
                    !customWeasel.Contains("style/layout/shadow_radius: 2") ||
                    !customWeasel.Contains("style/layout/margin_x: 8") ||
                    !customWeasel.Contains("style/layout/hilite_padding_x: 8") ||
                    !customWeasel.Contains("style/layout/round_corner: 8"))
                    throw new InvalidOperationException("Custom layout/padding/key actions YAML generation failed");

                pTest.PaddingPreset = "spacious";
                ConfigGenerator.ApplyAllCustomConfigs(pTest);
                string spaciousWeasel = File.ReadAllText(Path.Combine(pTest.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!spaciousWeasel.Contains("style/layout/margin_x: 14") ||
                    !spaciousWeasel.Contains("style/layout/margin_y: 10") ||
                    !spaciousWeasel.Contains("style/layout/hilite_padding_x: 6") ||
                    !spaciousWeasel.Contains("style/layout/hilite_padding_y: 4"))
                    throw new InvalidOperationException("Spacious padding preset YAML generation failed");

                string v1Path = Path.Combine(tmpDir, "Manager", "v1_state.json");
                File.WriteAllText(v1Path, "{\"PackageVersion\":\"1.0.0\",\"FontPoint\":12,\"ThemePreset\":\"wechat\"}", new UTF8Encoding(false));
                InstalledState migrated = JsonHelper.LoadState(v1Path);
                if (migrated == null || migrated.ConfigSchemaVersion != 10 || migrated.FontPoint != 12 ||
                    migrated.PerfProfile != "smooth" || migrated.ContextualSuggestions || migrated.ShadowRadius != 0 || !migrated.WarmupCache || !migrated.HighPriorityServer ||
                    migrated.EnginePipelineMode != "fast" || migrated.DictScale != "full" ||
                    migrated.WordCompletionEnabled || !migrated.SpellingTypoTolerance ||
                    migrated.SyncMode != "local" || migrated.AutoSyncTime != "21:00" ||
                    migrated.CompanionMode != "tray" || migrated.PetSkin != "3a" ||
                    !migrated.ToolDateEnabled || migrated.ToolDateTrigger != "rq" || migrated.ToolCalcTrigger != "cC")
                    throw new InvalidOperationException("v1 -> v9 state.json migration failed");

                string v2FolderPath = Path.Combine(tmpDir, "Manager", "v2_folder_state.json");
                File.WriteAllText(v2FolderPath, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":2,\"SyncDir\":\"C:\\\\RimeSync\",\"AutoSyncDaily\":true}", new UTF8Encoding(false));
                InstalledState migratedV2 = JsonHelper.LoadState(v2FolderPath);
                if (migratedV2 == null || migratedV2.ConfigSchemaVersion != 10 ||
                    migratedV2.SyncMode != "folder" || migratedV2.AutoSyncTime != "21:00" ||
                    migratedV2.WebDavPreset != "nutstore" || migratedV2.WebDavRemoteDir != "RimeSync")
                    throw new InvalidOperationException("v2 -> v9 state.json migration failed for folder SyncDir");

                string v3SmoothPath = Path.Combine(tmpDir, "Manager", "v3_smooth.json");
                File.WriteAllText(v3SmoothPath, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":3,\"GrammarEnabled\":true,\"CollocationMaxLength\":4,\"MaxHomophones\":5,\"MaxHomographs\":5,\"ContextualSuggestions\":true,\"WarmupCache\":true,\"HighPriorityServer\":true,\"ShadowRadius\":0}", new UTF8Encoding(false));
                InstalledState migV3Smo = JsonHelper.LoadState(v3SmoothPath);
                if (migV3Smo == null || migV3Smo.ConfigSchemaVersion != 10 || migV3Smo.PerfProfile != "smooth" || migV3Smo.ContextualSuggestions ||
                    migV3Smo.EnginePipelineMode != "fast" || migV3Smo.DictScale != "full" || !migV3Smo.SlimFontChain || migV3Smo.TerminalAsciiMode)
                    throw new InvalidOperationException("v3 smooth -> v9 migration failed");

                string v3ExtPath = Path.Combine(tmpDir, "Manager", "v3_ext.json");
                File.WriteAllText(v3ExtPath, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":3,\"GrammarEnabled\":true,\"CollocationMaxLength\":3,\"MaxHomophones\":3,\"MaxHomographs\":3,\"ContextualSuggestions\":false,\"WarmupCache\":true,\"HighPriorityServer\":true,\"ShadowRadius\":0}", new UTF8Encoding(false));
                InstalledState migV3Ext = JsonHelper.LoadState(v3ExtPath);
                if (migV3Ext == null || migV3Ext.ConfigSchemaVersion != 10 || migV3Ext.PerfProfile != "extreme" ||
                    migV3Ext.EnginePipelineMode != "cpp" || migV3Ext.DictScale != "slim" ||
                    !migV3Ext.DisableSuperAbbrev || migV3Ext.WordCompletionEnabled || migV3Ext.SpellingTypoTolerance ||
                    migV3Ext.CollocationMaxLength != 4 || migV3Ext.MaxHomophones != 5 || migV3Ext.MaxHomographs != 5)
                    throw new InvalidOperationException("v3 extreme -> v9 migration failed");

                string v4Path = Path.Combine(tmpDir, "Manager", "v4_state.json");
                File.WriteAllText(v4Path, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":4,\"PerfProfile\":\"smooth\",\"TerminalAsciiMode\":true,\"FontPoint\":14}", new UTF8Encoding(false));
                InstalledState migV4 = JsonHelper.LoadState(v4Path);
                if (migV4 == null || migV4.ConfigSchemaVersion != 10 || !migV4.TerminalAsciiMode || migV4.EditorAsciiMode ||
                    migV4.FontPoint != 14 || !migV4.ToolDateEnabled || migV4.ToolNumberTrigger != "R" || migV4.ToolUnicodeTrigger != "U" ||
                    migV4.CustomAsciiApps == null)
                    throw new InvalidOperationException("v4 -> v9 state.json migration failed");

                string v5Path = Path.Combine(tmpDir, "Manager", "v5_state.json");
                File.WriteAllText(v5Path, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":5,\"ThemePreset\":\"win11\",\"HoverType\":\"semi_light\",\"FontPoint\":13,\"PaddingPreset\":\"balanced\"}", new UTF8Encoding(false));
                InstalledState migV5 = JsonHelper.LoadState(v5Path);
                if (migV5 == null || migV5.ConfigSchemaVersion != 10 || migV5.ThemePreset != "wechat" ||
                    migV5.LabelFormatStyle != "dot" || migV5.HoverType != "semi_hilite")
                    throw new InvalidOperationException("v5 -> v9 state.json migration failed");

                string v7SmoothPath = Path.Combine(tmpDir, "Manager", "v7_smooth.json");
                File.WriteAllText(v7SmoothPath, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":7,\"EnginePipelineMode\":\"fast\",\"DictScale\":\"full\",\"GrammarEnabled\":true,\"CollocationMaxLength\":4,\"MaxHomophones\":5,\"MaxHomographs\":5,\"ContextualSuggestions\":true,\"RadicalLookupEnabled\":true,\"TraditionalizeEnabled\":true,\"DisableSuperAbbrev\":false,\"WarmupCache\":true,\"HighPriorityServer\":true,\"ThemePreset\":\"apple_sequoia\",\"ShadowRadius\":6}", new UTF8Encoding(false));
                InstalledState migV7Smo = JsonHelper.LoadState(v7SmoothPath);
                if (migV7Smo == null || migV7Smo.ConfigSchemaVersion != 10 || migV7Smo.ContextualSuggestions ||
                    migV7Smo.PerfProfile != "smooth" || migV7Smo.ThemePreset != "apple_sequoia" || migV7Smo.ShadowRadius != 6)
                    throw new InvalidOperationException("v7 legacy smooth -> v9 migration failed");

                string v7CustomPath = Path.Combine(tmpDir, "Manager", "v7_custom.json");
                File.WriteAllText(v7CustomPath, "{\"PackageVersion\":\"1.0.0\",\"ConfigSchemaVersion\":7,\"EnginePipelineMode\":\"fast\",\"DictScale\":\"full\",\"GrammarEnabled\":true,\"CollocationMaxLength\":4,\"MaxHomophones\":6,\"MaxHomographs\":5,\"ContextualSuggestions\":true,\"RadicalLookupEnabled\":true,\"TraditionalizeEnabled\":true,\"DisableSuperAbbrev\":false,\"WarmupCache\":true,\"HighPriorityServer\":true}", new UTF8Encoding(false));
                InstalledState migV7Cust = JsonHelper.LoadState(v7CustomPath);
                if (migV7Cust == null || migV7Cust.ConfigSchemaVersion != 10 || !migV7Cust.ContextualSuggestions ||
                    migV7Cust.PerfProfile != "custom")
                    throw new InvalidOperationException("v7 custom -> v9 migration failed (must preserve explicit custom ContextualSuggestions)");

                string v8SmoothPath = Path.Combine(tmpDir, "Manager", "v8_smooth.json");
                File.WriteAllText(v8SmoothPath, "{\"PackageVersion\":\"1.1.0\",\"ConfigSchemaVersion\":8,\"EnginePipelineMode\":\"fast\",\"DictScale\":\"full\",\"GrammarEnabled\":true,\"CollocationMaxLength\":4,\"MaxHomophones\":5,\"MaxHomographs\":5,\"ContextualSuggestions\":false,\"RadicalLookupEnabled\":true,\"TraditionalizeEnabled\":true,\"DisableSuperAbbrev\":false,\"WarmupCache\":true,\"HighPriorityServer\":true}", new UTF8Encoding(false));
                InstalledState migV8Smo = JsonHelper.LoadState(v8SmoothPath);
                if (migV8Smo == null || migV8Smo.ConfigSchemaVersion != 10 || migV8Smo.WordCompletionEnabled ||
                    !migV8Smo.SpellingTypoTolerance || migV8Smo.DisableSuperAbbrev || migV8Smo.PerfProfile != "smooth")
                    throw new InvalidOperationException("v8 smooth -> v9 migration failed");

                string v8ExtPath = Path.Combine(tmpDir, "Manager", "v8_extreme.json");
                File.WriteAllText(v8ExtPath, "{\"PackageVersion\":\"1.1.0\",\"ConfigSchemaVersion\":8,\"EnginePipelineMode\":\"cpp\",\"DictScale\":\"slim\",\"GrammarEnabled\":true,\"CollocationMaxLength\":4,\"MaxHomophones\":5,\"MaxHomographs\":5,\"ContextualSuggestions\":false,\"RadicalLookupEnabled\":false,\"TraditionalizeEnabled\":false,\"DisableSuperAbbrev\":false,\"WarmupCache\":true,\"HighPriorityServer\":true}", new UTF8Encoding(false));
                InstalledState migV8Ext = JsonHelper.LoadState(v8ExtPath);
                if (migV8Ext == null || migV8Ext.ConfigSchemaVersion != 10 || migV8Ext.WordCompletionEnabled ||
                    !migV8Ext.DisableSuperAbbrev || migV8Ext.SpellingTypoTolerance || migV8Ext.PerfProfile != "extreme")
                    throw new InvalidOperationException("v8 legacy extreme -> v9 migration failed");
                if (InstalledState.SanitizeThemePreset("win11") != "wechat" ||
                    InstalledState.SanitizeThemePreset("soft") != "wechat" ||
                    InstalledState.SanitizeThemePreset("peach_blossom") != "peach_blossom" ||
                    InstalledState.SanitizeThemePreset("lilac_mist") != "lilac_mist" ||
                    InstalledState.SanitizeHoverType("semi_light") != "semi_hilite")
                    throw new InvalidOperationException("v6 skin / hover_type sanitization failed");

                if (InstalledState.SanitizeWordTrigger(" ddd ! ", "rq") != "ddd" ||
                    InstalledState.SanitizeWordTrigger("123", "rq") != "rq" ||
                    InstalledState.SanitizePrefixTrigger("js#", "cC") != "js" ||
                    InstalledState.SanitizeSingleCharTrigger("r", "R") != "R" ||
                    InstalledState.SanitizeSingleCharTrigger("1x9", "U") != "X" ||
                    InstalledState.SanitizeExeName("C:\\Apps\\FooBar.EXE") != "foobar.exe" ||
                    InstalledState.SanitizeExeName("WeChat") != "wechat.exe" ||
                    InstalledState.SanitizeExeName("bad/../../name") != "name.exe")
                    throw new InvalidOperationException("v5 quick tool / exe sanitizer validation failed");

                // 13. Customizable daily sync time, DPAPI secret store & mock WebDAV protocol checks
                if (InstalledState.SanitizeTimeHHmm("8:5", "21:00") != "08:05" ||
                    InstalledState.SanitizeTimeHHmm("23:59", "21:00") != "23:59" ||
                    InstalledState.SanitizeTimeHHmm("25:99", "21:00") != "21:00" ||
                    InstalledState.SanitizeTimeHHmm("", "21:00") != "21:00")
                    throw new InvalidOperationException("SanitizeTimeHHmm validation failed");

                string trigXml = SystemIntegration.BuildScheduledTaskTriggerXml(false, "08:35");
                if (!trigXml.Contains("<StartBoundary>2026-01-01T08:35:00</StartBoundary>"))
                    throw new InvalidOperationException("BuildScheduledTaskTriggerXml did not apply 08:35");

                if (InstalledState.SanitizeUpdateFreq("MONTHLY") != "monthly" ||
                    InstalledState.SanitizeUpdateFreq("DAILY") != "daily" ||
                    InstalledState.SanitizeUpdateFreq("invalid") != "weekly" ||
                    InstalledState.SanitizeSyncFreq("HOURLY") != "hourly" ||
                    InstalledState.SanitizeSyncFreq("WEEKLY") != "weekly" ||
                    InstalledState.SanitizeSyncFreq("bad") != "daily" ||
                    InstalledState.SanitizeDayOfWeek(-1) != 0 ||
                    InstalledState.SanitizeDayOfWeek(7) != 0 ||
                    InstalledState.SanitizeDayOfWeek(3) != 3 ||
                    InstalledState.SanitizeDayOfMonth(0) != 1 ||
                    InstalledState.SanitizeDayOfMonth(31) != 1 ||
                    InstalledState.SanitizeDayOfMonth(15) != 15 ||
                    InstalledState.SanitizeSyncIntervalHours(3) != 4 ||
                    InstalledState.SanitizeSyncIntervalHours(12) != 12)
                    throw new InvalidOperationException("Custom schedule sanitizer validation failed");

                string xmlHourly = SystemIntegration.BuildScheduledTaskTriggerXml("hourly", 0, 1, 6, "00:00");
                int repIdx = xmlHourly.IndexOf("<Repetition>", StringComparison.Ordinal);
                int enIdx = xmlHourly.IndexOf("<Enabled>true</Enabled>", StringComparison.Ordinal);
                if (repIdx < 0 || enIdx < 0 || repIdx > enIdx ||
                    !xmlHourly.Contains("<Interval>PT6H</Interval><Duration>P1D</Duration><StopAtDurationEnd>false</StopAtDurationEnd>"))
                    throw new InvalidOperationException("Hourly Task Scheduler XML invalid: " + xmlHourly);

                string xmlWeekly = SystemIntegration.BuildScheduledTaskTriggerXml("weekly", 3, 1, 4, "09:45");
                if (!xmlWeekly.Contains("<StartBoundary>2026-01-04T09:45:00</StartBoundary>") ||
                    !xmlWeekly.Contains("<DaysOfWeek><Wednesday /></DaysOfWeek>"))
                    throw new InvalidOperationException("Weekly Task Scheduler XML invalid: " + xmlWeekly);

                string xmlMonthly = SystemIntegration.BuildScheduledTaskTriggerXml("monthly", 0, 18, 4, "07:10");
                if (!xmlMonthly.Contains("<StartBoundary>2026-01-01T07:10:00</StartBoundary>") ||
                    !xmlMonthly.Contains("<DaysOfMonth><Day>18</Day></DaysOfMonth>") ||
                    !xmlMonthly.Contains("<Months><January />"))
                    throw new InvalidOperationException("Monthly Task Scheduler XML invalid: " + xmlMonthly);

                if (InstalledState.FormatUpdateScheduleSummary("monthly", 0, 15, "09:15") != "每月 15 日 09:15" ||
                    InstalledState.FormatSyncScheduleSummary("hourly", 6, 0, "21:00") != "每 6 小时" ||
                    InstalledState.FormatSyncScheduleSummary("weekly", 4, 5, "18:20") != "每周五 18:20")
                    throw new InvalidOperationException("Schedule display formatter mismatch");

                if (migrated.AutoUpdateFreq != "weekly" || migrated.AutoUpdateDayOfWeek != 0 ||
                    migrated.AutoUpdateDayOfMonth != 1 || migrated.AutoUpdateTime != "12:30" ||
                    migrated.AutoSyncFreq != "daily" || migrated.AutoSyncIntervalHours != 4 ||
                    migrated.AutoSyncDayOfWeek != 0 || migrated.AutoSyncTime != "21:00")
                    throw new InvalidOperationException("Legacy state migration did not populate default schedule fields");

                string encPwd = SecretStore.ProtectString("P@ssw0rd-中文!");
                bool decOk;
                string decPwd = SecretStore.UnprotectString(encPwd, out decOk);
                if (!decOk || decPwd != "P@ssw0rd-中文!")
                    throw new InvalidOperationException("SecretStore DPAPI roundtrip failed");
                bool badDecOk;
                SecretStore.UnprotectString("not-valid-base64!!!", out badDecOk);
                if (badDecOk)
                    throw new InvalidOperationException("SecretStore should return ok=false on corrupted payload");

                Uri mockBaseUri, mockRootUri;
                string uriErr;
                if (!WebDavSyncClient.BuildEffectiveRootUri("https://dav.jianguoyun.com/dav", "/RimeSync/", out mockBaseUri, out mockRootUri, out uriErr) ||
                    mockRootUri.AbsoluteUri != "https://dav.jianguoyun.com/dav/RimeSync/")
                    throw new InvalidOperationException("BuildEffectiveRootUri normalization failed: " + uriErr);
                Uri badBase, badRoot;
                string badErr;
                if (WebDavSyncClient.BuildEffectiveRootUri("https://dav.jianguoyun.com/dav", "a/../b", out badBase, out badRoot, out badErr))
                    throw new InvalidOperationException("BuildEffectiveRootUri should reject .. path traversal");

                RunMockWebDavSelfTest(tmpDir);

                string mediaHint = SystemIntegration.DetectDriveMediaHint(tmpDir);
                if (mediaHint != "SSD" && mediaHint != "HDD" && mediaHint != "Unknown")
                    throw new InvalidOperationException("Unexpected DetectDriveMediaHint result: " + mediaHint);

                if (InstalledState.SanitizeUiThemeMode("dark") != "dark" ||
                    InstalledState.SanitizeUiThemeMode("LIGHT") != "light" ||
                    InstalledState.SanitizeUiThemeMode("invalid") != "auto")
                    throw new InvalidOperationException("SanitizeUiThemeMode validation failed");
                ThemePalette pLight = ThemePalette.Resolve("light");
                ThemePalette pDark = ThemePalette.Resolve("dark");
                if (pLight == null || pDark == null || pLight.WindowBg == pDark.WindowBg)
                    throw new InvalidOperationException("ThemePalette Light/Dark resolution failed");

                List<CloudTarget> clouds = CloudSyncDetector.DetectCloudTargets();
                if (InstalledState.SanitizeAsciiTipStyle("DOT") != "dot" ||
                    InstalledState.SanitizeAsciiTipStyle("hidden") != "hidden" ||
                    InstalledState.SanitizeAsciiTipStyle("invalid") != "bilingual")
                    throw new InvalidOperationException("SanitizeAsciiTipStyle validation failed");
                if (InstalledState.SanitizeAsciiTipDurationMs(0) != 500 ||
                    InstalledState.SanitizeAsciiTipDurationMs(200) != 300 ||
                    InstalledState.SanitizeAsciiTipDurationMs(480) != 500 ||
                    InstalledState.SanitizeAsciiTipDurationMs(740) != 750 ||
                    InstalledState.SanitizeAsciiTipDurationMs(2000) != 1500)
                    throw new InvalidOperationException("SanitizeAsciiTipDurationMs validation failed");

                string tipTestDir = Path.Combine(tmpDir, "tip_test");
                ConfigGenerator.EnsureAsciiTipIcons(tipTestDir, "wechat", "bilingual");
                string[] tipIconFiles = new string[]
                {
                    "tip_bilingual_cn.ico", "tip_bilingual_en.ico", "tip_dot_cn.ico", "tip_dot_en.ico"
                };
                for (int ti = 0; ti < tipIconFiles.Length; ti++)
                {
                    string pIco = Path.Combine(tipTestDir, "icons", tipIconFiles[ti]);
                    if (!File.Exists(pIco) || new FileInfo(pIco).Length < 200)
                        throw new InvalidOperationException("Generated tip icon missing/empty: " + pIco);
                    using (var testIcon = new Icon(pIco))
                    {
                        if (testIcon.Width <= 0 || testIcon.Height <= 0)
                            throw new InvalidOperationException("Invalid Icon handle dimensions: " + pIco);
                    }
                    IntPtr hWin32 = NativeLoadImage(IntPtr.Zero, pIco, 1, 32, 32, 0x0010);
                    if (hWin32 == IntPtr.Zero)
                        throw new InvalidOperationException("Win32 LoadImage failed for PNG-compressed ICO: " + pIco);
                    SystemIntegration.DestroyIconHandle(hWin32);
                }

                ConfigGenerator.WriteRimeIceCustomYaml(tipTestDir, true, true, 4, 5, 5, true, "bilingual");
                ConfigGenerator.WriteWeaselCustomYaml(tipTestDir, "wechat", 13, true, true, 8, 0, "balanced", "bilingual", 500);
                string iceBi = File.ReadAllText(Path.Combine(tipTestDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string wslBi = File.ReadAllText(Path.Combine(tipTestDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!iceBi.Contains("schema/icon: icons/tip_bilingual_cn.ico") ||
                    !iceBi.Contains("schema/ascii_icon: icons/tip_bilingual_en.ico") ||
                    !iceBi.Contains("switches/@0/states: [ \"中\", \"En\" ]") ||
                    !wslBi.Contains("show_notifications: true") ||
                    !wslBi.Contains("show_notifications_time: 500"))
                    throw new InvalidOperationException("Bilingual tip YAML mismatch");

                ConfigGenerator.WriteRimeIceCustomYaml(tipTestDir, true, true, 4, 5, 5, true, "dot");
                ConfigGenerator.WriteWeaselCustomYaml(tipTestDir, "lilac_mist", 13, true, true, 8, 0, "balanced", "dot", 750);
                string iceDot = File.ReadAllText(Path.Combine(tipTestDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string wslDot = File.ReadAllText(Path.Combine(tipTestDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!iceDot.Contains("schema/icon: icons/tip_dot_cn.ico") ||
                    !iceDot.Contains("schema/ascii_icon: icons/tip_dot_en.ico") ||
                    !iceDot.Contains("switches/@0/states: [ \"🟢 中\", \"⚪ En\" ]") ||
                    !wslDot.Contains("show_notifications_time: 750"))
                    throw new InvalidOperationException("Dot tip YAML mismatch");

                ConfigGenerator.WriteWeaselCustomYaml(tipTestDir, "wechat", 13, true, true, 8, 0, "balanced", "hidden", 500);
                string wslHid = File.ReadAllText(Path.Combine(tipTestDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!wslHid.Contains("show_notifications:") ||
                    !wslHid.Contains("  - ascii_punct") ||
                    !wslHid.Contains("  - traditionalization") ||
                    wslHid.Contains("- ascii_mode") ||
                    wslHid.Contains("show_notifications: true"))
                    throw new InvalidOperationException("Hidden ascii tip YAML mismatch");

                // v5 Quick Tools & Per-App Default English assertions
                var v5Test = InstalledState.CreateDefault(tmpDir);
                v5Test.EditorAsciiMode = true;
                v5Test.RemoteAsciiMode = true;
                v5Test.CustomAsciiApps = new List<string> { @"C:\Apps\Foo.exe", "Bar", "foo.exe" };
                v5Test.ToolDateTrigger = "ddd";
                v5Test.ToolCalcTrigger = "js";
                v5Test.ToolNumberTrigger = "j";
                v5Test.ToolUnicodeTrigger = "x";
                v5Test.ToolLunarEnabled = false;
                ConfigGenerator.ApplyAllCustomConfigs(v5Test);
                string v5Ice = File.ReadAllText(Path.Combine(v5Test.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string v5Wsl = File.ReadAllText(Path.Combine(v5Test.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                if (!v5Ice.Contains("date_translator/date: \"ddd\"") ||
                    !v5Ice.Contains("calculator/prefix: \"js\"") ||
                    !v5Ice.Contains("recognizer/patterns/calculator: \"^js.+\"") ||
                    !v5Ice.Contains("recognizer/patterns/number: \"^J[0-9]+[.]?[0-9]*\"") ||
                    !v5Ice.Contains("recognizer/patterns/unicode: \"^X[a-f0-9]+\"") ||
                    !v5Ice.Contains("suite_tools/lunar_enabled: false") ||
                    !v5Ice.Contains("recognizer/patterns/gregorian_to_lunar: \"^$\""))
                    throw new InvalidOperationException("v5 quick tools YAML assertions failed");
                if (!v5Wsl.Contains("app_options/code.exe/ascii_mode: true") ||
                    !v5Wsl.Contains("app_options/mstsc.exe/ascii_mode: true") ||
                    !v5Wsl.Contains("app_options/foo.exe/ascii_mode: true") ||
                    !v5Wsl.Contains("app_options/bar.exe/ascii_mode: true") ||
                    v5Wsl.Contains("app_options/wt.exe/ascii_mode: true"))
                    throw new InvalidOperationException("v5 multi-app ascii_mode YAML assertions failed");

                // v6 7-skin + PingFang SC + label_format + semi_hilite assertions
                string[] newSkins = new string[] { "apple_sequoia", "apple_glass", "apple_graphite", "warm_stone", "peach_blossom", "lilac_mist" };
                for (int si = 0; si < newSkins.Length; si++)
                {
                    var skState = InstalledState.CreateDefault(tmpDir);
                    skState.ApplySkinPresetDefaults(newSkins[si]);
                    if (skState.DetectPerfProfile() != "smooth")
                        throw new InvalidOperationException("ApplySkinPresetDefaults should not alter smooth perf profile: " + newSkins[si]);
                    ConfigGenerator.ApplyAllCustomConfigs(skState);
                    string skReport;
                    if (!ConfigGenerator.ValidateGeneratedFiles(skState.UserDataDir, out skReport))
                        throw new InvalidDataException("v6 skin YAML validation failed (" + newSkins[si] + "): " + skReport);
                    string skWsl = File.ReadAllText(Path.Combine(skState.UserDataDir, "weasel.custom.yaml"), Encoding.UTF8);
                    string expectFmt = (newSkins[si] == "warm_stone") ? "style/label_format: \"%s.\"" : "style/label_format: \"%s\"";
                    string expectHover = (newSkins[si] == "apple_graphite") ? "style/hover_type: hilite" : "style/hover_type: semi_hilite";
                    if (!skWsl.Contains("style/color_scheme: " + newSkins[si] + "_light") ||
                        !skWsl.Contains("style/color_scheme_dark: " + newSkins[si] + "_dark") ||
                        !skWsl.Contains(expectFmt) ||
                        !skWsl.Contains(expectHover) ||
                        !skWsl.Contains("preset_color_schemes/" + newSkins[si] + "_light:") ||
                        !skWsl.Contains("preset_color_schemes/" + newSkins[si] + "_dark:"))
                        throw new InvalidOperationException("v6 skin YAML content missing expected keys for " + newSkins[si]);
                    bool expectApple = InstalledState.IsAppleThemePreset(newSkins[si]);
                    if (expectApple && !skWsl.Contains("PingFang SC, SF Pro Text"))
                        throw new InvalidOperationException("Apple skin missing PingFang SC font chain: " + newSkins[si]);
                    if (!expectApple && skWsl.Contains("PingFang SC"))
                        throw new InvalidOperationException("Non-Apple skin should not emit PingFang SC: " + newSkins[si]);
                }

                // v7-v8 Companion 256px HD 20-frame sprites, 12-festival native strips, wardrobe/festival defaults & color sync
                if (InstalledState.SanitizeCompanionMode("PET") != "pet" ||
                    InstalledState.SanitizeCompanionMode("off") != "off" ||
                    InstalledState.SanitizeCompanionMode("bad") != "tray" ||
                    InstalledState.SanitizePetSkin("3B") != "3b" ||
                    InstalledState.SanitizePetSkin("invalid") != "3a" ||
                    InstalledState.SanitizePetCostume("REDHOOD") != "redhood" ||
                    InstalledState.SanitizePetCostume("unknown") != "auto" ||
                    InstalledState.SanitizePetIdleFreq("LIVELY") != "lively" ||
                    InstalledState.SanitizePetIdleFreq("OFF") != "off" ||
                    InstalledState.SanitizePetIdleFreq("unknown") != "normal")
                    throw new InvalidOperationException("Companion sanitizer failed");
                if (PetManifest.Expressions.Length != 21 || PetManifest.CostumeKeys.Length != 5 ||
                    PetManifest.Festivals.Length != 12 || PetManifest.LunarTable.Length != 16 ||
                    PetSpriteBank.FrameCount != PetManifest.StripFrameCount || PetSpriteBank.FrameCount != 19 || !PetSpriteBank.AreBothSkinsLoaded())
                    throw new InvalidOperationException("PetManifest / 19-frame PetStrip3A.png / PetStrip3B.png invariant check failed");
                for (int mi = 0; mi < PetManifest.Expressions.Length; mi++)
                {
                    PetExpressionMeta em = PetManifest.Expressions[mi];
                    if (em.IsCostume && (em.ColorSync3a == PetColorSyncPolicy.Full || em.ColorSync3b != PetColorSyncPolicy.None))
                        throw new InvalidOperationException("PetManifest costume color-sync red-line check failed");
                }
                for (int fi = 0; fi < PetManifest.Festivals.Length; fi++)
                {
                    PetFestivalMeta fm = PetManifest.Festivals[fi];
                    if (fm.ColorSync3a == PetColorSyncPolicy.Full || fm.ColorSync3b != PetColorSyncPolicy.None)
                        throw new InvalidOperationException("PetManifest festival color-sync red-line check failed");
                }
                Bitmap[] orig3a = PetSpriteBank.GetFrames("3a", "warm_stone", false);
                Bitmap[] peach3a = PetSpriteBank.GetFrames("3a", "peach_blossom", true);
                if (orig3a == null || peach3a == null || orig3a.Length != 19 || peach3a.Length != 19 ||
                    orig3a[0] == null || peach3a[0] == null || orig3a[0].Width != 256 || orig3a[0].Height != 256)
                    throw new InvalidOperationException("PetSpriteBank 256x256 19-frame skin sync retrieval failed");
                if (peach3a[0].GetPixel(0, 0).A != 0)
                    throw new InvalidOperationException("Recolored pet corner pixel must remain transparent");
                int colorDiffPx = 0;
                for (int py = 0; py < 256; py += 4)
                {
                    for (int px = 0; px < 256; px += 4)
                    {
                        Color ca = orig3a[0].GetPixel(px, py);
                        Color cb = peach3a[0].GetPixel(px, py);
                        if (ca.A > 0 && (Math.Abs(ca.R - cb.R) + Math.Abs(ca.G - cb.G) + Math.Abs(ca.B - cb.B)) > 24)
                            colorDiffPx++;
                    }
                }
                if (colorDiffPx < 40)
                    throw new InvalidOperationException("Pet skin color recolor changed too few pixels: " + colorDiffPx);
                // Frame 12 (RedHood) & Festival 0 (Christmas) on 3a sync ONLY upper-head ear tips/eyes while preserving lower props; 3b costumes stay untouched
                if (orig3a[12] == null || peach3a[12] == null)
                    throw new InvalidOperationException("Costume frame 12 missing");
                int headDiff3a = 0;
                for (int py = 0; py < 92; py += 2)
                    for (int px = 0; px < 256; px += 2)
                    {
                        Color ca = orig3a[12].GetPixel(px, py);
                        Color cb = peach3a[12].GetPixel(px, py);
                        if (ca.A > 0 && (Math.Abs(ca.R - cb.R) + Math.Abs(ca.G - cb.G) + Math.Abs(ca.B - cb.B)) > 20)
                            headDiff3a++;
                    }
                if (headDiff3a < 20)
                    throw new InvalidOperationException("3a RedHood ear/eye head feature sync changed too few pixels: " + headDiff3a);
                for (int py = 168; py < 240; py += 4)
                    for (int px = 40; px < 216; px += 4)
                        if (orig3a[12].GetPixel(px, py).ToArgb() != peach3a[12].GetPixel(px, py).ToArgb())
                            throw new InvalidOperationException("3a RedHood cloak must not be recolored");

                Bitmap[] orig3b = PetSpriteBank.GetFrames("3b", "warm_stone", false);
                Bitmap[] peach3b = PetSpriteBank.GetFrames("3b", "peach_blossom", true);
                if (orig3b[12].GetPixel(128, 80).ToArgb() != peach3b[12].GetPixel(128, 80).ToArgb() ||
                    orig3b[12].GetPixel(128, 180).ToArgb() != peach3b[12].GetPixel(128, 180).ToArgb())
                    throw new InvalidOperationException("3b RedHood costume must stay untouched");

                // Verify lazy 12-festival strips (256x256), 3a festival head sync + prop preservation, & lunar festival calendar parity
                Bitmap fest0 = PetSpriteBank.GetFestivalFrame("3a", 0, "warm_stone", false);
                Bitmap fest0Sync = PetSpriteBank.GetFestivalFrame("3a", 0, "apple_sequoia", true);
                Bitmap fest11 = PetSpriteBank.GetFestivalFrame("3b", 11);
                if (fest0 == null || fest0Sync == null || fest11 == null || fest0.Width != 256 || fest0.Height != 256 || fest11.Width != 256)
                    throw new InvalidOperationException("PetSpriteBank 256x256 festival strip decode failed");
                int festHeadDiff = 0;
                for (int py = 0; py < 92; py += 2)
                    for (int px = 0; px < 256; px += 2)
                    {
                        Color ca = fest0.GetPixel(px, py);
                        Color cb = fest0Sync.GetPixel(px, py);
                        if (ca.A > 0 && (Math.Abs(ca.R - cb.R) + Math.Abs(ca.G - cb.G) + Math.Abs(ca.B - cb.B)) > 20)
                            festHeadDiff++;
                    }
                if (festHeadDiff < 20)
                    throw new InvalidOperationException("3a Christmas ear/eye head feature sync changed too few pixels: " + festHeadDiff);
                for (int py = 168; py < 240; py += 4)
                    for (int px = 40; px < 216; px += 4)
                        if (fest0.GetPixel(px, py).ToArgb() != fest0Sync.GetPixel(px, py).ToArgb())
                            throw new InvalidOperationException("3a Christmas lower gift box must not be recolored");
                if (PetFestivalCalendar.ResolveFestivalForDate(2026, 12, 16) != 0 ||
                    PetFestivalCalendar.ResolveFestivalForDate(2026, 2, 14) != 4 ||
                    PetFestivalCalendar.ResolveFestivalForDate(2029, 2, 14) != 2 ||
                    PetFestivalCalendar.ResolveFestivalForDate(2026, 2, 28) != 3 ||
                    PetFestivalCalendar.ResolveFestivalForDate(2025, 10, 1) != 10 ||
                    PetFestivalCalendar.ResolveFestivalForDate(2025, 10, 6) != 9 ||
                    PetFestivalCalendar.ResolveFestivalForDate(2026, 12, 11) != -1)
                    throw new InvalidOperationException("PetFestivalCalendar resolved unexpected date result");

                InstalledState defSyncState = new InstalledState();
                string syncTestPath = Path.Combine(tmpDir, "Manager", "sync_color_test.json");
                File.WriteAllText(syncTestPath, "{\"PackageVersion\":\"1.0.0\"}", new UTF8Encoding(false));
                InstalledState missingSyncState = JsonHelper.LoadState(syncTestPath);
                if (!defSyncState.PetSyncSkinColor || !defSyncState.PetFestivalEggEnabled ||
                    defSyncState.PetCostume != "auto" || defSyncState.PetIdleFreq != "normal" ||
                    missingSyncState == null || !missingSyncState.PetSyncSkinColor || !missingSyncState.PetFestivalEggEnabled ||
                    missingSyncState.PetCostume != "auto" || missingSyncState.PetIdleFreq != "normal")
                    throw new InvalidOperationException("PetSyncSkinColor / PetFestivalEggEnabled / PetCostume / PetIdleFreq defaults failed");
                defSyncState.PetSyncSkinColor = false;
                defSyncState.PetFestivalEggEnabled = false;
                defSyncState.PetCostume = "astronaut";
                defSyncState.PetIdleFreq = "relaxed";
                JsonHelper.SaveState(syncTestPath, defSyncState);
                InstalledState roundSyncState = JsonHelper.LoadState(syncTestPath);
                if (roundSyncState == null || roundSyncState.PetSyncSkinColor || roundSyncState.PetFestivalEggEnabled ||
                    roundSyncState.PetCostume != "astronaut" || roundSyncState.PetIdleFreq != "relaxed")
                    throw new InvalidOperationException("PetSyncSkinColor / PetFestivalEggEnabled / PetCostume / PetIdleFreq round-trip failed");

                InstalledState mTarget = new InstalledState
                {
                    PetPosX = -1,
                    PetPosY = -1,
                    PetSizePx = 108,
                    PetSkin = "3a",
                    ThemePreset = "peach_blossom",
                    FontPoint = 15,
                    RecentSymbols = new List<string> { "X" }
                };
                InstalledState mDisk = new InstalledState
                {
                    PetPosX = 888,
                    PetPosY = 444,
                    PetSizePx = 120,
                    PetSkin = "3b",
                    PetCostume = "detective",
                    PetIdleFreq = "minimal",
                    PetFestivalEggEnabled = false,
                    ThemePreset = "warm_stone",
                    FontPoint = 13,
                    RecentSymbols = new List<string> { "★" }
                };
                JsonHelper.MergeCompanionRuntimeFromDisk(mTarget, mDisk, true, true);
                if (mTarget.PetPosX != 888 || mTarget.PetPosY != 444 || mTarget.PetSizePx != 120 ||
                    mTarget.PetSkin != "3b" || mTarget.PetCostume != "detective" ||
                    mTarget.PetIdleFreq != "minimal" || mTarget.PetFestivalEggEnabled ||
                    mTarget.RecentSymbols == null || mTarget.RecentSymbols.Count == 0 ||
                    mTarget.RecentSymbols[0] != "★" || mTarget.ThemePreset != "peach_blossom" || mTarget.FontPoint != 15)
                    throw new InvalidOperationException("MergeCompanionRuntimeFromDisk preserve-all failed");

                InstalledState mResetTarget = new InstalledState { PetPosX = -1, PetPosY = -1, PetSkin = "3a" };
                JsonHelper.MergeCompanionRuntimeFromDisk(mResetTarget, mDisk, false, false);
                if (mResetTarget.PetPosX != -1 || mResetTarget.PetPosY != -1 || mResetTarget.PetSkin != "3a" ||
                    mResetTarget.RecentSymbols == null || mResetTarget.RecentSymbols.Count == 0 || mResetTarget.RecentSymbols[0] != "★")
                    throw new InvalidOperationException("MergeCompanionRuntimeFromDisk explicit reset failed");
                int expectedInputSize = (IntPtr.Size == 8) ? 40 : 28;
                if (NativeCompanionInterop.GetInputStructSize() != expectedInputSize)
                    throw new InvalidOperationException("Win32 INPUT struct size mismatch: " + NativeCompanionInterop.GetInputStructSize());

                // CustomPhraseStore round-trip, comment preservation, BOM-free UTF-8, & sanitizer tests
                string phraseTestDir = Path.Combine(tmpDir, "PhraseUserData");
                CustomPhraseDocument emptyDoc = CustomPhraseStore.Load(phraseTestDir);
                if (emptyDoc.HeaderLines == null || emptyDoc.HeaderLines.Count != 11 || emptyDoc.Entries.Count != 0)
                    throw new InvalidOperationException("CustomPhraseStore missing-dir default header check failed");

                string rawSeed =
                    "# Rime table\r\n" +
                    "# coding: utf-8\r\n" +
                    "#@/db_name\tcustom_phrase.txt\r\n" +
                    "#@/db_type\ttabledb\r\n" +
                    "# user custom header\r\n" +
                    "yourname@example.com\tyx\t99\r\n" +
                    "# mid-file comment should stay\r\n" +
                    "no-weight-phrase\tnw\r\n" +
                    "中文短语 😊\tzwdy\t10\r\n" +
                    "# trailing comment\r\n";
                Directory.CreateDirectory(phraseTestDir);
                File.WriteAllText(Path.Combine(phraseTestDir, "custom_phrase.txt"), rawSeed, new UTF8Encoding(false));

                CustomPhraseDocument loadedDoc = CustomPhraseStore.Load(phraseTestDir);
                if (loadedDoc.HeaderLines.Count != 5 || loadedDoc.Entries.Count != 3 ||
                    loadedDoc.Entries[0].Weight != 99 || !loadedDoc.Entries[0].HasExplicitWeight ||
                    loadedDoc.Entries[1].Weight != 1 || loadedDoc.Entries[1].HasExplicitWeight ||
                    loadedDoc.Entries[1].LeadingComments.Count != 1 ||
                    loadedDoc.Entries[2].Text != "中文短语 😊" || loadedDoc.Entries[2].Weight != 10 ||
                    loadedDoc.FooterLines.Count != 1)
                    throw new InvalidOperationException("CustomPhraseStore Load failed to preserve comments/weights");

                loadedDoc.Entries.Insert(0, new CustomPhraseEntry
                {
                    Code = CustomPhraseStore.SanitizeField(" t\ta\nb "),
                    Text = CustomPhraseStore.SanitizeField("line1\tcol2\r\nend"),
                    Weight = CustomPhraseStore.RankIndexToWeight(0),
                    HasExplicitWeight = true
                });
                CustomPhraseStore.Save(phraseTestDir, loadedDoc);
                byte[] phraseBytes = File.ReadAllBytes(Path.Combine(phraseTestDir, "custom_phrase.txt"));
                if (phraseBytes.Length >= 3 && phraseBytes[0] == 0xEF && phraseBytes[1] == 0xBB && phraseBytes[2] == 0xBF)
                    throw new InvalidOperationException("CustomPhraseStore wrote UTF-8 BOM instead of BOM-free UTF-8");

                CustomPhraseDocument reDoc = CustomPhraseStore.Load(phraseTestDir);
                if (reDoc.Entries.Count != 4 ||
                    reDoc.Entries[0].Code != "tab" ||
                    reDoc.Entries[0].Text != "line1col2end" ||
                    reDoc.Entries[0].Weight != 100 ||
                    reDoc.Entries[1].Weight != 99 ||
                    reDoc.Entries[2].LeadingComments.Count != 1 ||
                    reDoc.Entries[3].Text != "中文短语 😊" ||
                    reDoc.FooterLines.Count != 1 ||
                    CustomPhraseStore.WeightToRankIndex(99) != 0 ||
                    CustomPhraseStore.WeightToRankIndex(10) != 1 ||
                    CustomPhraseStore.WeightToRankIndex(1) != 2)
                    throw new InvalidOperationException("CustomPhraseStore round-trip verification failed");

                // ConfigBackupHelper portable ZIP export/import, secret/local sanitization, LOCK skipping & Zip-Slip rejection
                string bakSrcUser = Path.Combine(tmpDir, "BakSrcUser");
                string bakSrcDb = Path.Combine(bakSrcUser, "rime_ice.userdb");
                Directory.CreateDirectory(bakSrcDb);
                File.WriteAllText(Path.Combine(bakSrcUser, "custom_phrase.txt"), "hello\thl\t10\r\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(bakSrcDb, "000005.ldb"), "LDB_DATA", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(bakSrcDb, "LOCK"), "", new UTF8Encoding(false));

                InstalledState bakSrcState = InstalledState.CreateDefault(Path.Combine(tmpDir, "FakeA"));
                bakSrcState.UserDataDir = bakSrcUser;
                bakSrcState.WebDavPasswordEncrypted = "SECRET_DPAPI";
                bakSrcState.WebDavUrl = "https://dav.example.com/rime/";
                bakSrcState.SyncMode = "webdav";
                bakSrcState.ThemePreset = "peach_blossom";
                bakSrcState.FontPoint = 16;
                bakSrcState.PetSkin = "3b";

                string bakZip = Path.Combine(tmpDir, "portable_backup.zip");
                ConfigBackupSummary bakOut;
                ConfigBackupHelper.ExportBackupZip(bakSrcState, bakZip, null, out bakOut);
                if (!File.Exists(bakZip) || bakOut.PhraseCount != 1 || bakOut.UserDbCount != 1)
                    throw new InvalidOperationException("ConfigBackupHelper.ExportBackupZip failed");

                ConfigBackupSummary bakPreview = ConfigBackupHelper.InspectBackupZip(bakZip);
                if (bakPreview.PhraseCount != 1 || bakPreview.UserDbCount != 1)
                    throw new InvalidOperationException("ConfigBackupHelper.InspectBackupZip counts mismatch");

                using (var zfs = new FileStream(bakZip, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var zr = new ZipArchive(zfs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry stEnt = zr.GetEntry("state_portable.json");
                    if (stEnt == null) throw new InvalidOperationException("Backup missing state_portable.json");
                    string stTxt;
                    using (var sr = new StreamReader(stEnt.Open(), Encoding.UTF8)) stTxt = sr.ReadToEnd();
                    if (stTxt.IndexOf("SECRET_DPAPI", StringComparison.Ordinal) >= 0 ||
                        stTxt.IndexOf("dav.example.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        stTxt.IndexOf("BakSrcUser", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new InvalidOperationException("Backup state_portable.json leaked local path or secret");
                    if (zr.GetEntry("userdata/userdb/rime_ice.userdb/LOCK") != null ||
                        zr.GetEntry("userdata/userdb/rime_ice.userdb/000005.ldb") == null)
                        throw new InvalidOperationException("Backup userdb LOCK filter or LDB archive failed");
                }

                InstalledState bakDstState = InstalledState.CreateDefault(Path.Combine(tmpDir, "TargetB"));
                string bakDstUser = Path.Combine(tmpDir, "BakDstUser");
                Directory.CreateDirectory(bakDstUser);
                bakDstState.UserDataDir = bakDstUser;
                bakDstState.WebDavPasswordEncrypted = "TARGET_KEEP";
                bakDstState.PetPosX = 900;
                bakDstState.PetPosY = 500;
                string staleDbDir = Path.Combine(bakDstUser, "stale_old.userdb");
                Directory.CreateDirectory(staleDbDir);
                File.WriteAllText(Path.Combine(staleDbDir, "foo.ldb"), "STALE", new UTF8Encoding(false));

                ConfigBackupSummary bakImp;
                ConfigBackupHelper.ImportBackupZip(bakZip, bakDstState, null, out bakImp);
                if (bakDstState.ThemePreset != "peach_blossom" || bakDstState.FontPoint != 16 || bakDstState.PetSkin != "3b" ||
                    bakDstState.RootDir != Path.Combine(tmpDir, "TargetB") || bakDstState.WebDavPasswordEncrypted != "TARGET_KEEP" ||
                    bakDstState.PetPosX != 900 || bakDstState.PetPosY != 500 ||
                    Directory.Exists(staleDbDir) ||
                    !File.Exists(Path.Combine(bakDstUser, "custom_phrase.txt")) ||
                    !File.Exists(Path.Combine(bakDstUser, "rime_ice.userdb", "000005.ldb")) ||
                    File.Exists(Path.Combine(bakDstUser, "rime_ice.userdb", "LOCK")))
                    throw new InvalidOperationException("ConfigBackupHelper.ImportBackupZip verification failed");

                string evilZip = Path.Combine(tmpDir, "evil_zipslip.zip");
                using (var efs = new FileStream(evilZip, FileMode.Create, FileAccess.ReadWrite))
                using (var ez = new ZipArchive(efs, ZipArchiveMode.Create))
                {
                    var ee = ez.CreateEntry("../evil.txt");
                    using (var es = ee.Open()) { byte[] b = Encoding.UTF8.GetBytes("bad"); es.Write(b, 0, b.Length); }
                }
                bool zipSlipRejected = false;
                try { ConfigBackupHelper.InspectBackupZip(evilZip); }
                catch (InvalidDataException) { zipSlipRejected = true; }
                if (!zipSlipRejected) throw new InvalidOperationException("Zip-Slip attack path was not rejected");

                string bombZip = Path.Combine(tmpDir, "evil_zipbomb.zip");
                using (var bfs = new FileStream(bombZip, FileMode.Create, FileAccess.ReadWrite))
                using (var bz = new ZipArchive(bfs, ZipArchiveMode.Create))
                {
                    for (int bi = 0; bi <= ConfigBackupHelper.MaxBackupEntries; bi++)
                    {
                        var be = bz.CreateEntry("f_" + bi + ".txt");
                        using (var bs = be.Open()) { bs.WriteByte(65); }
                    }
                }
                bool zipBombRejected = false;
                try { ConfigBackupHelper.InspectBackupZip(bombZip); }
                catch (InvalidDataException) { zipBombRejected = true; }
                if (!zipBombRejected) throw new InvalidOperationException("ZIP bomb entry-count limit was not enforced");

                // 14. JsonHelper .bak fallback, SaveStatePreservingCompanion, cpp pattern clearance & lua ([jqxy])v
                string bakRecoveryFile = Path.Combine(tmpDir, "Manager", "bak_recover.json");
                InstalledState bakOrig = InstalledState.CreateDefault(tmpDir);
                bakOrig.ThemePreset = "lilac_mist";
                bakOrig.PetPosX = 321;
                bakOrig.PetPosY = 234;
                bakOrig.PetSizePx = 112;
                JsonHelper.SaveState(bakRecoveryFile, bakOrig);
                bakOrig.ThemePreset = "apple_graphite";
                JsonHelper.SaveState(bakRecoveryFile, bakOrig); // now .bak holds valid previous state
                File.WriteAllText(bakRecoveryFile, "{broken", new UTF8Encoding(false));
                InstalledState bakLoaded = JsonHelper.LoadState(bakRecoveryFile);
                if (bakLoaded == null || bakLoaded.PetPosX != 321 || bakLoaded.PetSizePx != 112)
                    throw new InvalidOperationException("JsonHelper.LoadState .bak recovery failed");

                string preserveFile = Path.Combine(tmpDir, "Manager", "preserve_comp.json");
                InstalledState diskLive = InstalledState.CreateDefault(tmpDir);
                diskLive.PetPosX = 1440;
                diskLive.PetPosY = 820;
                diskLive.PetSizePx = 120;
                JsonHelper.SaveState(preserveFile, diskLive);
                InstalledState cliStale = InstalledState.CreateDefault(tmpDir);
                cliStale.PetPosX = 10;
                cliStale.PetPosY = 20;
                cliStale.PetSizePx = 72;
                cliStale.RimeIceSha = "updated_sha";
                JsonHelper.SaveStatePreservingCompanion(preserveFile, cliStale);
                InstalledState preservedOut = JsonHelper.LoadState(preserveFile);
                if (preservedOut == null || preservedOut.RimeIceSha != "updated_sha" ||
                    preservedOut.PetPosX != 1440 || preservedOut.PetPosY != 820 || preservedOut.PetSizePx != 120)
                    throw new InvalidOperationException("JsonHelper.SaveStatePreservingCompanion failed");

                string cppDir = Path.Combine(tmpDir, "cpp_patterns_test");
                Directory.CreateDirectory(cppDir);
                var cppState = InstalledState.CreateDefault(tmpDir);
                cppState.UserDataDir = cppDir;
                cppState.EnginePipelineMode = "cpp";
                cppState.ToolCalcEnabled = true;
                cppState.ToolNumberEnabled = true;
                cppState.ToolUnicodeEnabled = true;
                cppState.ToolLunarEnabled = true;
                cppState.RadicalLookupEnabled = false;
                ConfigGenerator.ApplyAllCustomConfigs(cppState);
                string cppIce = File.ReadAllText(Path.Combine(cppDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (!cppIce.Contains("recognizer/patterns/calculator: \"^$\"") ||
                    !cppIce.Contains("recognizer/patterns/number: \"^$\"") ||
                    !cppIce.Contains("recognizer/patterns/unicode: \"^$\"") ||
                    !cppIce.Contains("recognizer/patterns/gregorian_to_lunar: \"^$\"") ||
                    !cppIce.Contains("recognizer/patterns/radical_lookup: \"^$\""))
                    throw new InvalidOperationException("cpp mode / disabled radical recognizer pattern clearance failed");

                string fastLuaDir = Path.Combine(tmpDir, "fast_lua_test");
                Directory.CreateDirectory(fastLuaDir);
                var fastLuaState = InstalledState.CreateDefault(tmpDir);
                fastLuaState.UserDataDir = fastLuaDir;
                fastLuaState.EnginePipelineMode = "fast";
                ConfigGenerator.ApplyAllCustomConfigs(fastLuaState);
                string luaSrc = File.ReadAllText(Path.Combine(fastLuaDir, "lua", "suite_corrector.lua"), Encoding.UTF8);
                if (!luaSrc.Contains("([jqxy])v") || !luaSrc.Contains("%1u"))
                    throw new InvalidOperationException("suite_corrector.lua tags_match ([jqxy])v -> %1u missing");

                // Split UserData path validation, decoupled perf profiles, and Wanxiang grammar disk/YAML/schema truthfulness
                string splitRoot = Path.Combine(tmpDir, "SplitProgramRoot");
                string splitUser = Path.Combine(tmpDir, "SplitExternalUserData");
                string splitSync = Path.Combine(tmpDir, "SplitExternalSync");
                Directory.CreateDirectory(splitRoot);
                Directory.CreateDirectory(splitUser);
                Directory.CreateDirectory(splitSync);
                string udNorm, udErr;
                if (SystemIntegration.ValidateUserDataDir(@"D:\", splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject drive root");
                if (SystemIntegration.ValidateUserDataDir(Environment.GetFolderPath(Environment.SpecialFolder.Windows), splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject Windows dir");
                if (SystemIntegration.ValidateUserDataDir(splitRoot, splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject RootDir itself");
                if (SystemIntegration.ValidateUserDataDir(tmpDir, splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject ancestor of RootDir");
                if (SystemIntegration.ValidateUserDataDir(Path.Combine(splitRoot, "Weasel"), splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject RootDir\\Weasel");
                if (SystemIntegration.ValidateUserDataDir(Path.Combine(splitRoot, "Manager"), splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject RootDir\\Manager");
                if (SystemIntegration.ValidateUserDataDir(splitSync, splitRoot, splitSync, out udNorm, out udErr))
                    throw new InvalidOperationException("ValidateUserDataDir should reject SyncDir overlap");
                if (!SystemIntegration.ValidateUserDataDir(Path.Combine(splitRoot, "UserData"), splitRoot, splitSync, out udNorm, out udErr) ||
                    SystemIntegration.IsCustomSplitUserData(splitRoot, udNorm))
                    throw new InvalidOperationException("Default RootDir\\UserData must not be marked split");
                if (!SystemIntegration.ValidateUserDataDir(splitUser, splitRoot, splitSync, out udNorm, out udErr) ||
                    !SystemIntegration.IsCustomSplitUserData(splitRoot, udNorm))
                    throw new InvalidOperationException("External UserData validation or IsCustomSplitUserData failed");

                var noGramState = InstalledState.CreateDefault(splitRoot);
                noGramState.UserDataDir = splitUser;
                noGramState.ApplyPerfProfile("smooth", false);
                if (noGramState.GrammarEnabled || noGramState.DetectPerfProfile() != "smooth" || noGramState.DictScale != "full")
                    throw new InvalidOperationException("Smooth profile without Wanxiang should remain smooth with full dict");
                noGramState.ApplyPerfProfile("extreme", false);
                if (noGramState.GrammarEnabled || noGramState.DetectPerfProfile() != "extreme")
                    throw new InvalidOperationException("Extreme profile without Wanxiang should remain extreme");
                noGramState.ApplyPerfProfile("accuracy", true);
                noGramState.GramSize = 380000000;
                noGramState.GramUpdatedAt = "2026-12-17T00:00:00Z";
                if (!ConfigGenerator.ReconcileGrammarStateWithDisk(noGramState) ||
                    noGramState.GrammarEnabled || noGramState.GramSize != 0 || noGramState.DetectPerfProfile() != "smooth")
                    throw new InvalidOperationException("ReconcileGrammarStateWithDisk failed to reset missing .gram state");
                ConfigGenerator.ApplyAllCustomConfigs(noGramState);
                string noGramReport;
                if (!ConfigGenerator.ValidateGeneratedFiles(splitUser, out noGramReport))
                    throw new InvalidOperationException("No-grammar YAML validation failed: " + noGramReport);
                string noGramIce = File.ReadAllText(Path.Combine(splitUser, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (!noGramIce.Contains("grammar: ~") || noGramIce.Contains("grammar/language:"))
                    throw new InvalidOperationException("Disabled grammar must emit 'grammar: ~' and omit grammar/language");

                string schemaBuildDir = Path.Combine(splitUser, "build");
                Directory.CreateDirectory(schemaBuildDir);
                string fakeCompiledSchema = Path.Combine(schemaBuildDir, "rime_ice.schema.yaml");
                File.WriteAllText(fakeCompiledSchema, "grammar:\n  language: \"wanxiang-lts-zh-hans\"\n", new UTF8Encoding(false));
                if (!SystemIntegration.IsGrammarActiveInCompiledSchema(splitUser))
                    throw new InvalidOperationException("IsGrammarActiveInCompiledSchema missed active wanxiang language");
                File.WriteAllText(fakeCompiledSchema, "# comment: wanxiang-lts-zh-hans\ntranslator:\n  dictionary: rime_ice\n", new UTF8Encoding(false));
                if (SystemIntegration.IsGrammarActiveInCompiledSchema(splitUser))
                    throw new InvalidOperationException("IsGrammarActiveInCompiledSchema should ignore comments / absent grammar");

                File.WriteAllText(Path.Combine(splitUser, "sample_check.bin"), "1234567890", new UTF8Encoding(false));
                int statFiles;
                long statBytes;
                SystemIntegration.MeasureDirectoryStats(splitUser, out statFiles, out statBytes);
                if (statFiles < 6 || statBytes < 10)
                    throw new InvalidOperationException("MeasureDirectoryStats count/size mismatch");
                string migErr;
                if (SystemIntegration.MigrateUserDataDirectory(noGramState, "", splitUser, true, null, null, out migErr))
                    throw new InvalidOperationException("MigrateUserDataDirectory should reject identical directory");
                string nonEmptyTarget = Path.Combine(tmpDir, "NonEmptyTarget");
                Directory.CreateDirectory(nonEmptyTarget);
                File.WriteAllText(Path.Combine(nonEmptyTarget, "existing.txt"), "keep", new UTF8Encoding(false));
                if (SystemIntegration.MigrateUserDataDirectory(noGramState, "", nonEmptyTarget, true, null, null, out migErr))
                    throw new InvalidOperationException("MigrateUserDataDirectory should reject non-empty target directory");

                // 15. Path expansion, hidden folder validation, native IFileDialog check & SongYun existing-install detection
                string hiddenRoot = Path.Combine(tmpDir, ".hidden_rime_test");
                Directory.CreateDirectory(hiddenRoot);
                File.SetAttributes(hiddenRoot, File.GetAttributes(hiddenRoot) | FileAttributes.Hidden);
                string hiddenSync = Path.Combine(hiddenRoot, ".sync");
                Directory.CreateDirectory(hiddenSync);
                File.SetAttributes(hiddenSync, File.GetAttributes(hiddenSync) | FileAttributes.Hidden);
                string hiddenUser = Path.Combine(hiddenRoot, "UserData");
                Directory.CreateDirectory(hiddenUser);

                string envSubName = Path.GetFileName(tmpDir);
                string quotedEnvRoot = "  \"%TEMP%/" + envSubName + "/.hidden_rime_test/\"  ";
                string normHiddenRoot, errHidden;
                if (!SystemIntegration.ValidateInstallRoot(quotedEnvRoot, out normHiddenRoot, out errHidden) ||
                    !string.Equals(normHiddenRoot, Path.GetFullPath(hiddenRoot), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ValidateInstallRoot failed env/hidden path: " + errHidden);

                string normHiddenSync, errHiddenSync;
                if (!SystemIntegration.ValidateSyncDir("\"" + hiddenSync + "/\"", hiddenUser, out normHiddenSync, out errHiddenSync) ||
                    !string.Equals(normHiddenSync, Path.GetFullPath(hiddenSync), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ValidateSyncDir failed hidden path: " + errHiddenSync);

                string normHiddenUser, errHiddenUser;
                if (!SystemIntegration.ValidateUserDataDir(hiddenUser, normHiddenRoot, normHiddenSync, out normHiddenUser, out errHiddenUser))
                    throw new InvalidOperationException("ValidateUserDataDir failed hidden path: " + errHiddenUser);

                string resolvedBrowse = ModernFolderPicker.ResolveExistingBrowseDirectory(Path.Combine(hiddenSync, "missing_sub", "leaf"));
                if (!string.Equals(resolvedBrowse, Path.GetFullPath(hiddenSync), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ResolveExistingBrowseDirectory failed to resolve hidden parent: " + resolvedBrowse);

                if (!ModernFolderPicker.CanCreateNativeDialog())
                    throw new InvalidOperationException("ModernFolderPicker.CanCreateNativeDialog returned false");

                if (!string.Equals(SystemIntegration.ExtractRootDirFromManagerCommand("\"E:\\My Apps\\Rime\\Manager\\RimeManager.exe\" --uninstall"), @"E:\My Apps\Rime", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(SystemIntegration.ExtractRootDirFromManagerCommand(@"E:\Custom\Rime\Manager\RimeCompanion.exe"), @"E:\Custom\Rime", StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrEmpty(SystemIntegration.ExtractRootDirFromManagerCommand(@"C:\Foo\Bar\RimeManager.exe")))
                    throw new InvalidOperationException("ExtractRootDirFromManagerCommand failed");

                if (!string.Equals(SystemIntegration.DeriveSongYunRootFromWeaselPath(@"E:\Apps\Rime\Weasel\weasel-0.17.4"), @"E:\Apps\Rime", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(SystemIntegration.DeriveSongYunRootFromWeaselPath(@"E:\Apps\Rime\Weasel"), @"E:\Apps\Rime", StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrEmpty(SystemIntegration.DeriveSongYunRootFromWeaselPath(@"C:\Program Files (x86)\Rime\weasel-0.16.3")))
                    throw new InvalidOperationException("DeriveSongYunRootFromWeaselPath failed");

                string standaloneWeaselRoot = Path.Combine(tmpDir, "StandaloneWeasel");
                Directory.CreateDirectory(Path.Combine(standaloneWeaselRoot, "weasel-0.17.4"));
                File.WriteAllText(Path.Combine(standaloneWeaselRoot, "weasel-0.17.4", "WeaselDeployer.exe"), "stub", Encoding.UTF8);
                ExistingInstallationInfo standaloneInfo;
                if (SystemIntegration.TryBuildSongYunInstallFromRoot(standaloneWeaselRoot, "test", out standaloneInfo))
                    throw new InvalidOperationException("TryBuildSongYunInstallFromRoot must ignore standalone Weasel installation");

                string nonDefaultRoot = Path.Combine(tmpDir, "CustomApps", "MySongYun");
                string nonDefaultMgr = Path.Combine(nonDefaultRoot, "Manager");
                Directory.CreateDirectory(nonDefaultMgr);
                InstalledState unifiedFake = InstalledState.CreateDefault(nonDefaultRoot);
                unifiedFake.ThemePreset = "warm_stone";
                JsonHelper.SaveState(Path.Combine(nonDefaultMgr, "state.json"), unifiedFake);
                ExistingInstallationInfo unifiedInfo;
                if (!SystemIntegration.TryBuildSongYunInstallFromRoot(nonDefaultRoot, "unit_unified", out unifiedInfo) ||
                    unifiedInfo == null || unifiedInfo.HasSplitUserData || unifiedInfo.LoadedState == null ||
                    unifiedInfo.LoadedState.ThemePreset != "warm_stone")
                    throw new InvalidOperationException("TryBuildSongYunInstallFromRoot failed for non-default unified install");

                string splitExtRoot = Path.Combine(tmpDir, "CustomApps", "SplitSongYun");
                string splitExtMgr = Path.Combine(splitExtRoot, "Manager");
                string splitExtUser = Path.Combine(tmpDir, "ExternalData", "UserData");
                Directory.CreateDirectory(splitExtMgr);
                Directory.CreateDirectory(splitExtUser);
                InstalledState splitFake = InstalledState.CreateDefault(splitExtRoot);
                splitFake.UserDataDir = splitExtUser;
                splitFake.AutoUpdateWeekly = false;
                JsonHelper.SaveState(Path.Combine(splitExtMgr, "state.json"), splitFake);
                ExistingInstallationInfo splitInfo;
                if (!SystemIntegration.TryBuildSongYunInstallFromRoot(splitExtRoot, "unit_split", out splitInfo) ||
                    splitInfo == null || !splitInfo.HasSplitUserData ||
                    !string.Equals(splitInfo.UserDataDir, Path.GetFullPath(splitExtUser), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("TryBuildSongYunInstallFromRoot failed for split UserData install");

                // 16. ModernDropdownPopup layout/scroll metrics & ModernSelect control state
                var longItems = new List<ModernPopupItem>(28);
                for (int di = 1; di <= 28; di++)
                {
                    longItems.Add(new ModernPopupItem { Text = "每月 " + di + " 日", IsSelected = (di == 15) });
                }
                using (var testFont = new Font("Microsoft YaHei UI", 9.5f))
                {
                    ModernDropdownListMetrics m0 = ModernDropdownPopup.ComputeListMetrics(longItems, testFont, 1.0f, 96, 800, 600, 0);
                    ModernDropdownListMetrics m14 = ModernDropdownPopup.ComputeListMetrics(longItems, testFont, 1.0f, 96, 800, 600, 14);
                    ModernDropdownListMetrics m27 = ModernDropdownPopup.ComputeListMetrics(longItems, testFont, 1.0f, 96, 800, 600, 27);
                    if (!m14.NeedsScroll || m14.MaxScrollY <= 0 || m14.ViewportHeight >= m14.ContentHeight ||
                        m0.InitialScrollY != 0 || m14.InitialScrollY <= 0 || m27.InitialScrollY != m27.MaxScrollY ||
                        m14.PopupWidth < 96)
                        throw new InvalidOperationException("ModernDropdownPopup 28-item metrics or scroll clamping failed");

                    var shortMenu = new List<ModernPopupItem>
                    {
                        new ModernPopupItem { Text = "紫毫输入法 (Hare)", BadgeText = "已检测到 · 默认", IsSelected = true },
                        new ModernPopupItem { IsSeparator = true },
                        new ModernPopupItem { Text = "浏览 iCloud Drive 其他目录...", IsAccent = true }
                    };
                    ModernDropdownListMetrics ms = ModernDropdownPopup.ComputeListMetrics(shortMenu, testFont, 1.0f, 238, 800, 600, 0);
                    if (ms.NeedsScroll || ms.MaxScrollY != 0 || ms.PopupWidth <= 238 || ms.ItemHeights[1] >= ms.ItemHeights[0])
                        throw new InvalidOperationException("ModernDropdownPopup rich menu metrics failed");
                }
                using (var selCtrl = new ModernSelect())
                {
                    selCtrl.AddRange(new object[] { "A", "B", "C" });
                    selCtrl.SelectedIndex = 2;
                    if (selCtrl.SelectedItem != "C")
                        throw new InvalidOperationException("ModernSelect selection failed");
                    selCtrl.ApplyTheme(ThemePalette.Dark);
                    selCtrl.ClearItems();
                    if (selCtrl.SelectedIndex != -1 || selCtrl.SelectedItem != "")
                        throw new InvalidOperationException("ModernSelect ClearItems failed");
                }

                // 17. Shared UI component library: ModernToolTip, ModernListBox, ModernMessageBox & dark scrollbar helper
                using (var tipCtrl = new ModernToolTip())
                using (var tipFont = new Font("Microsoft YaHei UI", 8.8f))
                {
                    tipCtrl.ApplyTheme(ThemePalette.Dark);
                    Size emptyTip = ModernToolTip.MeasureTooltipSize("", tipFont, 1.0f);
                    Size shortTip = ModernToolTip.MeasureTooltipSize("默认：柔光悬停", tipFont, 1.0f);
                    Size longTip = ModernToolTip.MeasureTooltipSize(
                        "当前同步目录：C:\\Users\\Demo\\iCloudDrive\\RimeSync（每次部署或按定时计划自动双向合并更新，多设备配置保持一致）",
                        tipFont,
                        1.0f);
                    Size scaledTip = ModernToolTip.MeasureTooltipSize("默认：柔光悬停", tipFont, 1.5f);
                    if (emptyTip.Width != 1 || longTip.Width > 345 || longTip.Height <= shortTip.Height ||
                        scaledTip.Height <= shortTip.Height || tipCtrl.Palette != ThemePalette.Dark)
                        throw new InvalidOperationException("ModernToolTip sizing or theme check failed");
                }

                using (var listBox = new ModernListBox())
                {
                    listBox.Size = new Size(460, 240);
                    var items = new List<ModernListItem>(30);
                    for (int li = 0; li < 30; li++)
                    {
                        items.Add(new ModernListItem
                        {
                            PrimaryText = "app" + li + ".exe",
                            SecondaryText = "示例窗口标题 " + li,
                            PrimaryMonospace = true
                        });
                    }
                    listBox.SetItems(items);
                    listBox.SelectedIndex = 20;
                    if (listBox.Count != 30 || listBox.SelectedItem == null || listBox.SelectedItem.PrimaryText != "app20.exe" ||
                        listBox.MaxScrollY <= 0)
                        throw new InvalidOperationException("ModernListBox item/scroll state failed");
                    listBox.ApplyTheme(ThemePalette.Dark);
                    listBox.ClearItems();
                    if (listBox.Count != 0 || listBox.SelectedIndex != -1 || listBox.SelectedItem != null)
                        throw new InvalidOperationException("ModernListBox ClearItems failed");
                }

                using (Form dlgOk = ModernMessageBox.CreateDialog(ThemePalette.Light, "已完成本地词库部署。", "松韵配置中心", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, false))
                {
                    if (dlgOk.FormBorderStyle != FormBorderStyle.None || dlgOk.AcceptButton == null ||
                        ((ModernButton)dlgOk.AcceptButton).Text != "确定")
                        throw new InvalidOperationException("ModernMessageBox OK layout check failed");
                }

                using (Form dlgDanger = ModernMessageBox.CreateDialog(ThemePalette.Dark, "确认变更安装目标？", "确认更改安装目录", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, true))
                {
                    ModernButton yesBtn = null;
                    ModernButton noBtn = null;
                    foreach (Control mc in dlgDanger.Controls)
                    {
                        var mb = mc as ModernButton;
                        if (mb == null) continue;
                        if (mb.DialogResult == DialogResult.Yes) yesBtn = mb;
                        else if (mb.DialogResult == DialogResult.No) noBtn = mb;
                    }
                    if (yesBtn == null || noBtn == null || yesBtn.Variant != ModernButtonVariant.Danger ||
                        dlgDanger.AcceptButton != noBtn || dlgDanger.BackColor != ThemePalette.Dark.Surface)
                        throw new InvalidOperationException("ModernMessageBox destructive confirmation check failed");
                }

                var longMsgBuilder = new StringBuilder();
                for (int mi = 1; mi <= 40; mi++)
                {
                    longMsgBuilder.AppendLine("错误详情第 " + mi + " 行：目标文件正被另一个进程占用，无法覆盖写入。");
                }
                using (Form dlgLong = ModernMessageBox.CreateDialog(ThemePalette.Dark, longMsgBuilder.ToString(), "保存配置失败", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, false))
                {
                    TextBox foundScrollBox = null;
                    int btnCount = 0;
                    foreach (Control mc in dlgLong.Controls)
                    {
                        if (mc is TextBox) foundScrollBox = (TextBox)mc;
                        if (mc is ModernButton) btnCount++;
                    }
                    if (foundScrollBox == null || !foundScrollBox.Multiline || !foundScrollBox.ReadOnly ||
                        foundScrollBox.ScrollBars != ScrollBars.Vertical || btnCount != 3 || dlgLong.ClientSize.Height > 460)
                        throw new InvalidOperationException("ModernMessageBox long scrollable layout check failed");
                }

                using (var scrollTb = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical })
                using (var scrollPanel = new Panel { AutoScroll = true })
                {
                    DwmHelper.ApplyControlScrollTheme(scrollTb, true);
                    DwmHelper.ApplyControlScrollTheme(scrollPanel, true);
                    IntPtr h1 = scrollTb.Handle;
                    IntPtr h2 = scrollPanel.Handle;
                    if (h1 == IntPtr.Zero || h2 == IntPtr.Zero)
                        throw new InvalidOperationException("Failed creating handles for dark scroll theme test");
                    DwmHelper.ApplyControlScrollTheme(scrollTb, false);
                    DwmHelper.ApplyControlScrollTheme(scrollPanel, false);
                }

                // 18. Suite release parsing, SHA256SUMS, RIMEPAK1 validation & upgrade dialogs
                string validHex = "6e1985203572b0bbdfee940deef973f0d632c59b0943a48c59f7d3ab6cf703c5";
                string sumsSample =
                    "# generated by release\n" +
                    "abcd  unrelated.zip\n" +
                    validHex.ToUpperInvariant() + " *dist/SongYun-Setup-Online-v1.3.0.exe\n";
                string parsedHex = UpstreamClient.ParseSha256FromSumsText(sumsSample, "songyun-setup-online-v1.3.0.exe");
                if (!string.Equals(parsedHex, validHex, StringComparison.Ordinal))
                    throw new InvalidOperationException("ParseSha256FromSumsText failed: " + parsedHex);
                if (!string.IsNullOrEmpty(UpstreamClient.ParseSha256FromSumsText(sumsSample, "missing.exe")))
                    throw new InvalidOperationException("ParseSha256FromSumsText should return empty for missing asset");
                if (!string.IsNullOrEmpty(UpstreamClient.ParseSha256FromSumsText("shorthex  SongYun-Setup-Online-v1.3.0.exe", "SongYun-Setup-Online-v1.3.0.exe")))
                    throw new InvalidOperationException("ParseSha256FromSumsText accepted malformed digest");

                string mdNotes =
                    "### 核心更新\n" +
                    "- **一键原地升级**: 配置中心支持[直连](https://example.com)更新\n" +
                    "`RimeManager.exe` 自动迁移\n\n" +
                    "## 下载与校验\n" +
                    "- 不要包含这一行\n";
                string cleanNotes = UpstreamClient.FormatReleaseNotesSummary(mdNotes, 14, 720);
                if (cleanNotes.IndexOf("一键原地升级", StringComparison.Ordinal) < 0 ||
                    cleanNotes.IndexOf("不要包含这一行", StringComparison.Ordinal) >= 0 ||
                    cleanNotes.IndexOf("**", StringComparison.Ordinal) >= 0 ||
                    cleanNotes.IndexOf("`", StringComparison.Ordinal) >= 0)
                    throw new InvalidOperationException("FormatReleaseNotesSummary failed: " + cleanNotes);
                if (string.IsNullOrWhiteSpace(UpstreamClient.FormatReleaseNotesSummary("  ", 10, 200)))
                    throw new InvalidOperationException("FormatReleaseNotesSummary empty fallback failed");

                string validStubPath = Path.Combine(tmpDir, "synth-suite-valid.exe");
                string incompleteStubPath = Path.Combine(tmpDir, "synth-suite-missing-comp.exe");
                WriteSyntheticSuiteStub(validStubPath, "1.3.0", true);
                WriteSyntheticSuiteStub(incompleteStubPath, "1.3.0", false);

                string gotPkgVer, gotStubErr;
                if (!PayloadArchive.ValidateSongYunSuiteStub(validStubPath, "1.3.0", out gotPkgVer, out gotStubErr) ||
                    gotPkgVer != "1.3.0")
                    throw new InvalidOperationException("ValidateSongYunSuiteStub failed on valid stub: " + gotStubErr);
                if (PayloadArchive.ValidateSongYunSuiteStub(validStubPath, "1.4.0", out gotPkgVer, out gotStubErr))
                    throw new InvalidOperationException("ValidateSongYunSuiteStub should reject stub below min version");
                if (PayloadArchive.ValidateSongYunSuiteStub(incompleteStubPath, "1.3.0", out gotPkgVer, out gotStubErr))
                    throw new InvalidOperationException("ValidateSongYunSuiteStub should fail when RimeCompanion.exe missing");

                byte[] validStubBytes = File.ReadAllBytes(validStubPath);
                validStubBytes[validStubBytes.Length - 1] ^= 0xFF;
                string corruptStubPath = Path.Combine(tmpDir, "synth-suite-corrupt.exe");
                File.WriteAllBytes(corruptStubPath, validStubBytes);
                if (PayloadArchive.ValidateSongYunSuiteStub(corruptStubPath, "1.3.0", out gotPkgVer, out gotStubErr))
                    throw new InvalidOperationException("ValidateSongYunSuiteStub should reject corrupt RIMEPAK1 trailer");

                var mockRelease = new SuiteReleaseInfo
                {
                    Checked = true,
                    LatestVersion = "9.9.0",
                    PublishedAt = "2026-12-18T15:00:00Z",
                    ReleaseUrl = ProductIdentity.ReleasesPageUrl,
                    ReleaseNotes = mdNotes,
                    OnlineSetupAssetName = "SongYun-Setup-Online-v9.9.0.exe",
                    OnlineSetupUrl = "https://github.com/smileyxy/songyun-ime/releases/download/v9.9.0/SongYun-Setup-Online-v9.9.0.exe",
                    OnlineSetupSize = 15728640L,
                    OnlineSetupSha256 = validHex
                };
                ThemePalette[] testPals = new ThemePalette[] { ThemePalette.Light, ThemePalette.Dark };
                for (int pi = 0; pi < testPals.Length; pi++)
                {
                    using (var confirmDlg = new SuiteUpgradeConfirmDialog(mockRelease, testPals[pi]))
                    {
                        if (confirmDlg.ClientSize.Width != 560)
                            throw new InvalidOperationException("SuiteUpgradeConfirmDialog unexpected width");
                    }
                    using (var aboutDlg = new AboutLicenseDialog(s, testPals[pi], mockRelease))
                    {
                        bool foundOneClickBtn = false;
                        foreach (Control c in aboutDlg.Controls)
                        {
                            if (c is ModernButton && string.Equals(c.Text, "一键升级 v9.9.0", StringComparison.Ordinal))
                            {
                                foundOneClickBtn = true;
                                break;
                            }
                        }
                        if (!foundOneClickBtn)
                            throw new InvalidOperationException("AboutLicenseDialog did not switch button to one-click suite upgrade");
                    }
                }

                // 19. Emoji smart demotion Lua filter, LastSyncSummary persistence, and UserData picker normalization
                InstalledState emojiState = InstalledState.CreateDefault(Path.Combine(tmpDir, "EmojiProbe"));
                emojiState.EnginePipelineMode = "fast";
                emojiState.EmojiEnabled = true;
                ConfigGenerator.ApplyAllCustomConfigs(emojiState);
                string emojiIceYaml = File.ReadAllText(Path.Combine(emojiState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                int idxSimplEmoji = emojiIceYaml.IndexOf("    - simplifier@emoji", StringComparison.Ordinal);
                int idxEmojiDemote = emojiIceYaml.IndexOf("    - lua_filter@*suite_emoji_demote", StringComparison.Ordinal);
                int idxTrad = emojiIceYaml.IndexOf("    - simplifier@traditionalize", StringComparison.Ordinal);
                if (idxSimplEmoji < 0 || idxEmojiDemote <= idxSimplEmoji || idxTrad <= idxEmojiDemote)
                    throw new InvalidOperationException("fast+emoji filter ordering invalid in rime_ice.custom.yaml");
                string demoteLuaPath = Path.Combine(emojiState.UserDataDir, "lua", "suite_emoji_demote.lua");
                if (!File.Exists(demoteLuaPath) || !File.ReadAllText(demoteLuaPath, Encoding.UTF8).Contains("cand.type == \"simplified\""))
                    throw new InvalidOperationException("suite_emoji_demote.lua missing or malformed");

                emojiState.EmojiEnabled = false;
                ConfigGenerator.ApplyAllCustomConfigs(emojiState);
                string emojiOffYaml = File.ReadAllText(Path.Combine(emojiState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (emojiOffYaml.Contains("suite_emoji_demote"))
                    throw new InvalidOperationException("suite_emoji_demote must not emit when EmojiEnabled=false");

                emojiState.EmojiEnabled = true;
                emojiState.EnginePipelineMode = "cpp";
                ConfigGenerator.ApplyAllCustomConfigs(emojiState);
                string emojiCppYaml = File.ReadAllText(Path.Combine(emojiState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (emojiCppYaml.Contains("lua_filter@"))
                    throw new InvalidOperationException("cpp pipeline must keep zero lua_filter entries");

                string mockSyncRoot = Path.Combine(tmpDir, "MockSyncSummary");
                string localSyncSub = Path.Combine(mockSyncRoot, "Win-Test");
                Directory.CreateDirectory(localSyncSub);
                File.WriteAllText(Path.Combine(localSyncSub, "rime_ice.userdb.txt"), "#db", Encoding.UTF8);
                File.WriteAllText(Path.Combine(localSyncSub, "user.yaml"), "var: 1", Encoding.UTF8);
                File.WriteAllText(Path.Combine(localSyncSub, ".DS_Store"), "junk", Encoding.UTF8);
                string sum0 = CloudSyncDetector.BuildFolderSyncSummary(mockSyncRoot, "Win-Test");
                if (sum0 != "导出 2 个文件，暂未发现他端设备")
                    throw new InvalidOperationException("BuildFolderSyncSummary 0-peer mismatch: " + sum0);

                string iosSyncSub = Path.Combine(mockSyncRoot, "iOS-Test");
                Directory.CreateDirectory(iosSyncSub);
                File.WriteAllText(Path.Combine(iosSyncSub, "rime_ice.userdb.txt"), "#peer", Encoding.UTF8);
                string macSyncSub = Path.Combine(mockSyncRoot, "Mac-Test");
                Directory.CreateDirectory(macSyncSub);
                File.WriteAllText(Path.Combine(macSyncSub, "rime_ice.userdb.txt"), "#peer2", Encoding.UTF8);
                string sum2 = CloudSyncDetector.BuildFolderSyncSummary(mockSyncRoot, "Win-Test");
                if (sum2 != "导出 2 个文件，合并 2 台他端设备")
                    throw new InvalidOperationException("BuildFolderSyncSummary 2-peer mismatch: " + sum2);

                s.LastSyncSummary = sum2;
                string sumStateFile = Path.Combine(tmpDir, "Manager", "sync_sum_state.json");
                JsonHelper.SaveState(sumStateFile, s);
                InstalledState loadedSum = JsonHelper.LoadState(sumStateFile);
                if (loadedSum == null || loadedSum.LastSyncSummary != sum2)
                    throw new InvalidOperationException("LastSyncSummary roundtrip failed");
                InstalledState portableClone = ConfigBackupHelper.CreatePortableStateSnapshot(s);
                if (!string.IsNullOrEmpty(portableClone.LastSyncSummary))
                    throw new InvalidOperationException("CreatePortableStateSnapshot must reset LastSyncSummary");

                string nonEmptyPick = Path.Combine(tmpDir, "NonEmptyPick");
                Directory.CreateDirectory(nonEmptyPick);
                File.WriteAllText(Path.Combine(nonEmptyPick, "marker.txt"), "1", Encoding.UTF8);
                string emptyCustomPick = Path.Combine(tmpDir, "CustomEmptyTarget");
                Directory.CreateDirectory(emptyCustomPick);
                if (SystemIntegration.NormalizePickedUserDataDir(@"D:\") != @"D:\Rime\UserData")
                    throw new InvalidOperationException("NormalizePickedUserDataDir drive root failed");
                if (SystemIntegration.NormalizePickedUserDataDir(nonEmptyPick) != Path.Combine(nonEmptyPick, "Rime", "UserData"))
                    throw new InvalidOperationException("NormalizePickedUserDataDir non-empty dir failed");
                if (SystemIntegration.NormalizePickedUserDataDir(Path.Combine(tmpDir, "SomeParent", "Rime")) != Path.Combine(tmpDir, "SomeParent", "Rime", "UserData"))
                    throw new InvalidOperationException("NormalizePickedUserDataDir \\Rime parent failed");
                if (SystemIntegration.NormalizePickedUserDataDir(Path.Combine(tmpDir, "Already", "UserData")) != Path.Combine(tmpDir, "Already", "UserData"))
                    throw new InvalidOperationException("NormalizePickedUserDataDir \\UserData passthrough failed");
                if (SystemIntegration.NormalizePickedUserDataDir(Path.Combine(tmpDir, "Already", "RimeUserData")) != Path.Combine(tmpDir, "Already", "RimeUserData"))
                    throw new InvalidOperationException("NormalizePickedUserDataDir \\RimeUserData passthrough failed");
                if (SystemIntegration.NormalizePickedUserDataDir(emptyCustomPick) != emptyCustomPick)
                    throw new InvalidOperationException("NormalizePickedUserDataDir existing empty folder passthrough failed");

                // 20. Custom shortcuts (Schema v10), strict Ctrl+D replacement, HotkeyHelper, ModernHotkeyBox & update-notice state
                if (HotkeyHelper.NormalizeCombo("ctrl+alt+R", true, false, "") != "Control+Alt+r" ||
                    HotkeyHelper.NormalizeCombo("f4", true, true, "") != "F4" ||
                    HotkeyHelper.NormalizeCombo("Shift+a", true, true, "fallback") != "fallback" ||
                    HotkeyHelper.NormalizeCombo("", true, false, "Control+Alt+r") != "")
                    throw new InvalidOperationException("HotkeyHelper.NormalizeCombo failed");
                if (HotkeyHelper.FormatDisplay("Control+d") != "Ctrl+D" ||
                    HotkeyHelper.FormatDisplay("Control+Alt+r") != "Ctrl+Alt+R" ||
                    HotkeyHelper.FormatDisplay("Control+grave") != "Ctrl+`" ||
                    HotkeyHelper.FormatDisplay("") != "未设置")
                    throw new InvalidOperationException("HotkeyHelper.FormatDisplay failed");
                List<string> exp4 = HotkeyHelper.ExpandRimeAcceptKeys("Control+Shift+4");
                List<string> expF = HotkeyHelper.ExpandRimeAcceptKeys("Control+Shift+f");
                if (!exp4.Contains("Control+Shift+4") || !exp4.Contains("Control+Shift+dollar") ||
                    !expF.Contains("Control+Shift+f") || !expF.Contains("Control+Shift+F"))
                    throw new InvalidOperationException("HotkeyHelper.ExpandRimeAcceptKeys shift expansion failed");
                uint winMods, winVk;
                if (!HotkeyHelper.TryParseToWin32("Control+Alt+r", out winMods, out winVk) || winMods != 3u || winVk != 0x52u)
                    throw new InvalidOperationException("HotkeyHelper.TryParseToWin32 failed");
                if (!HotkeyHelper.ArePairPresetsConflicting("bracket", "bracket") ||
                    HotkeyHelper.ArePairPresetsConflicting("minus_equal", "bracket"))
                    throw new InvalidOperationException("HotkeyHelper.ArePairPresetsConflicting failed");

                string v9StateFile = Path.Combine(tmpDir, "Manager", "v9_migrate.json");
                Directory.CreateDirectory(Path.GetDirectoryName(v9StateFile));
                File.WriteAllText(v9StateFile, "{\"ConfigSchemaVersion\":9,\"RootDir\":\"" + tmpDir.Replace("\\", "\\\\") + "\"}", Encoding.UTF8);
                InstalledState migV10 = JsonHelper.LoadState(v9StateFile);
                if (migV10 == null || migV10.ConfigSchemaVersion != 10 ||
                    migV10.AppliedConfigSchemaVersion != 9 ||
                    migV10.HotkeyDeleteCandidate != "Control+d" ||
                    migV10.HotkeyCompanionPopover != "Control+Alt+r" ||
                    !migV10.PetUpdateNotifyEnabled)
                    throw new InvalidOperationException("Schema v9->v10 hotkey migration failed");
                JsonHelper.SaveStatePreservingCompanion(v9StateFile, migV10);
                InstalledState migV10Reload = JsonHelper.LoadState(v9StateFile);
                if (migV10Reload == null || migV10Reload.AppliedConfigSchemaVersion != 9)
                    throw new InvalidOperationException("SaveStatePreservingCompanion swallowed pending AppliedConfigSchemaVersion");

                InstalledState driftState = InstalledState.CreateDefault(Path.Combine(tmpDir, "DriftProbe"));
                Directory.CreateDirectory(driftState.UserDataDir);
                string driftReason;
                if (ConfigGenerator.DetectManagedConfigDrift(driftState, out driftReason))
                    throw new InvalidOperationException("Empty UserData must not report config drift");
                File.WriteAllText(Path.Combine(driftState.UserDataDir, "rime_ice.custom.yaml"), "patch:\n  translator/spelling_hints: 0\n", Encoding.UTF8);
                File.WriteAllText(Path.Combine(driftState.UserDataDir, "default.custom.yaml"), "patch:\n  menu/page_size: 5\n", Encoding.UTF8);
                driftState.AppliedConfigSchemaVersion = 9;
                if (!ConfigGenerator.DetectManagedConfigDrift(driftState, out driftReason))
                    throw new InvalidOperationException("Stale v9 rime_ice.custom.yaml must trigger config drift");
                ConfigGenerator.ApplyAllCustomConfigs(driftState);
                if (driftState.AppliedConfigSchemaVersion != 10 || ConfigGenerator.DetectManagedConfigDrift(driftState, out driftReason))
                    throw new InvalidOperationException("ApplyAllCustomConfigs must clear config drift: " + driftReason);
                string driftIcePath = Path.Combine(driftState.UserDataDir, "rime_ice.custom.yaml");
                File.WriteAllText(driftIcePath, File.ReadAllText(driftIcePath, Encoding.UTF8).Replace("    Control+d: delete_candidate", ""), Encoding.UTF8);
                if (!ConfigGenerator.DetectManagedConfigDrift(driftState, out driftReason))
                    throw new InvalidOperationException("Missing Control+d binding must trigger config drift");

                InstalledState compOffState = InstalledState.CreateDefault(Path.Combine(tmpDir, "CompOffProbe"));
                compOffState.CompanionMode = "off";
                if (SystemIntegration.EnsureCompanionRunningIfEnabled(compOffState, Path.Combine(compOffState.ManagerDir, "RimeManager.exe")))
                    throw new InvalidOperationException("EnsureCompanionRunningIfEnabled must return false when mode is off");
                InstalledState compMismatchState = InstalledState.CreateDefault(Path.Combine(tmpDir, "CompMismatchProbe"));
                compMismatchState.CompanionMode = "pet";
                if (SystemIntegration.EnsureCompanionRunningIfEnabled(compMismatchState, Path.Combine(tmpDir, "OtherDir", "RimeManager.exe")))
                    throw new InvalidOperationException("EnsureCompanionRunningIfEnabled must return false when ManagerDir mismatches");

                InstalledState hkState = InstalledState.CreateDefault(Path.Combine(tmpDir, "HotkeyProbe"));
                hkState.EnginePipelineMode = "fast";
                ConfigGenerator.ApplyAllCustomConfigs(hkState);
                string hkIceDef = File.ReadAllText(Path.Combine(hkState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (!hkIceDef.Contains("    Control+d: delete_candidate") ||
                    !hkIceDef.Contains("    Control+Delete: noop") ||
                    !hkIceDef.Contains("    Shift+Delete: noop") ||
                    hkIceDef.Contains("Control+Delete: delete_candidate") ||
                    hkIceDef.Contains("Shift+Delete: delete_candidate") ||
                    !hkIceDef.Contains("accept: KP_0, send: 0") ||
                    !hkIceDef.Contains("accept: KP_Enter, send: Return") ||
                    !hkIceDef.Contains("key_binder/select_first_character: \"bracketleft\""))
                    throw new InvalidOperationException("Default Ctrl+D editor/bindings or KP_* generation failed");

                hkState.HotkeyDeleteCandidate = "Control+Delete";
                ConfigGenerator.ApplyAllCustomConfigs(hkState);
                string hkIceOrigDel = File.ReadAllText(Path.Combine(hkState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                if (!hkIceOrigDel.Contains("    Control+Delete: delete_candidate") ||
                    hkIceOrigDel.Contains("    Control+Delete: noop"))
                    throw new InvalidOperationException("Explicit Control+Delete candidate delete override failed");

                hkState.HotkeyDeleteCandidate = "Control+BackSpace";
                hkState.HotkeyPagePreset = "comma_period";
                hkState.HotkeySelectCharPreset = "minus_equal";
                hkState.HotkeyTraditionalize = "Control+Shift+f";
                hkState.HotkeySwitcher = "Control+grave";
                ConfigGenerator.ApplyAllCustomConfigs(hkState);
                string hkIceCust = File.ReadAllText(Path.Combine(hkState.UserDataDir, "rime_ice.custom.yaml"), Encoding.UTF8);
                string hkDefCust = File.ReadAllText(Path.Combine(hkState.UserDataDir, "default.custom.yaml"), Encoding.UTF8);
                string hkSelLua = File.ReadAllText(Path.Combine(hkState.UserDataDir, "lua", "suite_select_char.lua"), Encoding.UTF8);
                if (!hkIceCust.Contains("    Control+BackSpace: delete_candidate") ||
                    hkIceCust.Contains("Control+BackSpace: back_syllable") ||
                    !hkIceCust.Contains("when: has_menu, accept: comma, send: Page_Up") ||
                    !hkIceCust.Contains("toggle: traditionalization, accept: Control+Shift+f") ||
                    !hkIceCust.Contains("toggle: traditionalization, accept: Control+Shift+F") ||
                    !hkDefCust.Contains("    - Control+grave") ||
                    !hkSelLua.Contains("0x2d") || !hkSelLua.Contains("0x2c"))
                    throw new InvalidOperationException("Custom hotkey YAML/Lua override verification failed");

                hkState.PendingSuiteUpdateVersion = "9.9.9";
                hkState.DismissedSuiteUpdateVersion = "9.9.8";
                hkState.LastQuietUpdateCheckUtc = "2026-12-18T00:00:00Z";
                InstalledState portHk = ConfigBackupHelper.CreatePortableStateSnapshot(hkState);
                if (portHk.HotkeyDeleteCandidate != "Control+BackSpace" ||
                    portHk.HotkeyTraditionalize != "Control+Shift+f" ||
                    !string.IsNullOrEmpty(portHk.PendingSuiteUpdateVersion) ||
                    !string.IsNullOrEmpty(portHk.DismissedSuiteUpdateVersion) ||
                    !string.IsNullOrEmpty(portHk.LastQuietUpdateCheckUtc))
                    throw new InvalidOperationException("Portable state hotkey preserve / update strip failed");

                using (var hkBox = new ModernHotkeyBox { RequireCtrlOrAlt = true, AllowFunctionWithoutMod = true, AllowClear = true })
                {
                    bool rejectedBare = false;
                    hkBox.HotkeyRejected += delegate { rejectedBare = true; };
                    hkBox.TryProcessCapturedKey(Keys.Control | Keys.D);
                    if (hkBox.HotkeyCanonical != "Control+d")
                        throw new InvalidOperationException("ModernHotkeyBox Ctrl+D capture failed");
                    hkBox.TryProcessCapturedKey(Keys.A);
                    if (!rejectedBare || hkBox.HotkeyCanonical != "Control+d")
                        throw new InvalidOperationException("ModernHotkeyBox should reject bare letter A");
                    hkBox.TryProcessCapturedKey(Keys.Back);
                    if (!string.IsNullOrEmpty(hkBox.HotkeyCanonical))
                        throw new InvalidOperationException("ModernHotkeyBox BackSpace clear failed");
                }

                // 21. Weasel engine upgrade helpers: PendingFileRenameOperations, obsolete cleanup, progress stream, custom dialog
                List<string> pendingMatched;
                if (SystemIntegration.ContainsPendingWeaselDllEntries(new string[] { @"\??\C:\Windows\Temp\other.old", "" }, out pendingMatched))
                    throw new InvalidOperationException("ContainsPendingWeaselDllEntries matched unrelated files");
                if (!SystemIntegration.ContainsPendingWeaselDllEntries(
                        new string[] { @"\??\C:\WINDOWS\system32\weasel.dll.old.0", "", @"\??\C:\WINDOWS\SysWOW64\weasel.dll.old.0", "" },
                        out pendingMatched) ||
                    pendingMatched.Count != 2)
                {
                    throw new InvalidOperationException("ContainsPendingWeaselDllEntries failed to detect weasel DLL entries");
                }

                string fakeUpgRoot = Path.Combine(tmpDir, "FakeWeaselClean");
                string dir17 = Path.Combine(fakeUpgRoot, "Weasel", "weasel-0.17.4");
                string dir18 = Path.Combine(fakeUpgRoot, "Weasel", "weasel-0.18.0");
                string dir19 = Path.Combine(fakeUpgRoot, "Weasel", "weasel-0.19.0");
                Directory.CreateDirectory(dir17);
                Directory.CreateDirectory(dir18);
                Directory.CreateDirectory(dir19);
                File.WriteAllText(Path.Combine(dir17, "dummy.txt"), "old");
                int cleanedCount = SystemIntegration.CleanupObsoleteWeaselVersions(fakeUpgRoot, dir18, null);
                if (cleanedCount != 1 || Directory.Exists(dir17) || !Directory.Exists(dir18) || !Directory.Exists(dir19))
                    throw new InvalidOperationException("CleanupObsoleteWeaselVersions failed");

                int pVal;
                string pTxt;
                bool pLog;
                if (!ManagerProgram.ParseProgressLine("PCT|89|安装中", out pVal, out pTxt, out pLog) || pLog || pVal != 89 || pTxt != "安装中")
                    throw new InvalidOperationException("ParseProgressLine PCT failed");
                if (!ManagerProgram.ParseProgressLine("PCT|150|超限", out pVal, out pTxt, out pLog) || pVal != 100)
                    throw new InvalidOperationException("ParseProgressLine clamp failed");
                if (!ManagerProgram.ParseProgressLine("LOG|测试日志", out pVal, out pTxt, out pLog) || !pLog || pTxt != "测试日志")
                    throw new InvalidOperationException("ParseProgressLine LOG failed");
                if (ManagerProgram.ParseProgressLine("BAD|123", out pVal, out pTxt, out pLog))
                    throw new InvalidOperationException("ParseProgressLine accepted malformed record");

                using (Form custDlg = ModernMessageBox.CreateCustomDialog(
                    ThemePalette.Light,
                    "测试升级完成引导文本",
                    "小狼毫引擎升级完成",
                    "稍后自行处理",
                    "立即注销重登",
                    MessageBoxIcon.Information,
                    false))
                {
                    ModernButton btnAccept = custDlg.AcceptButton as ModernButton;
                    if (btnAccept == null || btnAccept.Text != "稍后自行处理")
                        throw new InvalidOperationException("Custom dialog AcceptButton mismatch");
                    int foundCustomBtns = 0;
                    foreach (Control child in custDlg.Controls)
                    {
                        ModernButton mb = child as ModernButton;
                        if (mb != null && (mb.Text == "稍后自行处理" || mb.Text == "立即注销重登"))
                        {
                            Size textSz = TextRenderer.MeasureText(mb.Text, mb.Font, new Size(400, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                            if (mb.Width < textSz.Width + 16)
                                throw new InvalidOperationException("Custom dialog button clipped: " + mb.Text);
                            foundCustomBtns++;
                        }
                    }
                    if (foundCustomBtns != 2)
                        throw new InvalidOperationException("Expected 2 custom dialog buttons, found " + foundCustomBtns);
                }

                // 22. 0-UAC suite updater extraction/safety, Restart Manager holder grouping & WeaselDllReloadDialog / SuiteUpgradeDialog
                string writeProbeDir = Path.Combine(tmpDir, "WriteProbe");
                Directory.CreateDirectory(writeProbeDir);
                if (!SuiteUpgradeEngine.CanWriteDirectoryNoElevation(writeProbeDir))
                    throw new InvalidOperationException("SuiteUpgradeEngine.CanWriteDirectoryNoElevation failed on writable temp dir");
                if (SuiteUpgradeEngine.CanWriteDirectoryNoElevation(Path.Combine(tmpDir, "MissingWriteProbe")))
                    throw new InvalidOperationException("SuiteUpgradeEngine.CanWriteDirectoryNoElevation should return false for missing dir");

                string extractedUpdater = Path.Combine(tmpDir, "extracted-updater.exe");
                if (!SuiteUpgradeEngine.ExtractSelfUpdaterFromPackage(validStubPath, extractedUpdater) ||
                    !PayloadArchive.ValidatePeExecutable(extractedUpdater))
                    throw new InvalidOperationException("SuiteUpgradeEngine.ExtractSelfUpdaterFromPackage failed on valid stub");
                string badExtractedUpdater = Path.Combine(tmpDir, "bad-updater.exe");
                if (SuiteUpgradeEngine.ExtractSelfUpdaterFromPackage(corruptStubPath, badExtractedUpdater) ||
                    File.Exists(badExtractedUpdater))
                    throw new InvalidOperationException("SuiteUpgradeEngine.ExtractSelfUpdaterFromPackage should fail and clean up on corrupt stub");

                string tempRootPath = Path.GetTempPath();
                if (!SuiteUpgradeEngine.IsSafeTempUpgradeArtifact(Path.Combine(tempRootPath, "SongYun-SuiteUpdater-v1.4.2.exe")) ||
                    !SuiteUpgradeEngine.IsSafeTempUpgradeArtifact(Path.Combine(tempRootPath, "SongYun-SuiteUpgrade-v1.4.2.exe")) ||
                    SuiteUpgradeEngine.IsSafeTempUpgradeArtifact(@"D:\Program Files\Rime\Manager\RimeManager.exe") ||
                    SuiteUpgradeEngine.IsSafeTempUpgradeArtifact(Path.Combine(tempRootPath, "other.exe")) ||
                    SuiteUpgradeEngine.IsSafeTempUpgradeArtifact(Path.Combine(tempRootPath, "sub", "SongYun-SuiteUpdater-v1.4.2.exe")))
                {
                    throw new InvalidOperationException("SuiteUpgradeEngine.IsSafeTempUpgradeArtifact boundary check failed");
                }

                var mockRawHolders = new List<WeaselDllHolderItem>
                {
                    new WeaselDllHolderItem { Pid = 101, ProcessName = "chrome", DisplayName = "Google Chrome", RmAppType = 1, HasMainWindow = true },
                    new WeaselDllHolderItem { Pid = 102, ProcessName = "chrome", DisplayName = "Google Chrome", RmAppType = 1, HasMainWindow = true },
                    new WeaselDllHolderItem { Pid = 201, ProcessName = "explorer", DisplayName = "Windows 资源管理器", RmAppType = 4, HasMainWindow = true },
                    new WeaselDllHolderItem { Pid = 202, ProcessName = "TextInputHost", DisplayName = "Windows 输入体验", RmAppType = 2, HasMainWindow = false },
                    new WeaselDllHolderItem { Pid = 301, ProcessName = "msedgewebview2", DisplayName = "Microsoft Edge WebView2", RmAppType = 2, HasMainWindow = false },
                    new WeaselDllHolderItem { Pid = 302, ProcessName = "msedgewebview2", DisplayName = "Microsoft Edge WebView2", RmAppType = 2, HasMainWindow = false },
                    new WeaselDllHolderItem { Pid = 303, ProcessName = "msedgewebview2", DisplayName = "Microsoft Edge WebView2", RmAppType = 2, HasMainWindow = false }
                };
                WeaselDllReloadReport groupedMock = SystemIntegration.ClassifyAndGroupWeaselHolders(
                    mockRawHolders,
                    new List<string> { @"C:\Windows\System32\weasel.dll.old.0" });
                if (groupedMock.ForegroundApps.Count != 1 || groupedMock.ForegroundApps[0].InstanceCount != 2 ||
                    groupedMock.ShellProcesses.Count != 2 || !groupedMock.HasExplorer ||
                    groupedMock.BackgroundApps.Count != 1 || groupedMock.BackgroundApps[0].InstanceCount != 3 ||
                    !groupedMock.NeedsUserAttention)
                {
                    throw new InvalidOperationException("ClassifyAndGroupWeaselHolders grouping assertion failed");
                }

                WeaselDllReloadReport liveProbe = SystemIntegration.QueryWeaselDllHolders(true);
                if (liveProbe == null)
                    throw new InvalidOperationException("QueryWeaselDllHolders(true) returned null");

                WeaselDllReloadReport[] mockReports = new WeaselDllReloadReport[] { groupedMock, new WeaselDllReloadReport() };
                for (int pi = 0; pi < testPals.Length; pi++)
                {
                    using (var upgPreview = new SuiteUpgradeDialog(testPals[pi].IsDark ? "dark" : "light", "1.4.1", "1.4.2", true, null))
                    {
                        if (upgPreview.ClientSize.Width != 520)
                            throw new InvalidOperationException("SuiteUpgradeDialog unexpected width");
                    }
                    for (int ri = 0; ri < mockReports.Length; ri++)
                    {
                        using (var rDlg = new WeaselDllReloadDialog("0.18.0", testPals[pi], mockReports[ri], false))
                        {
                            if (rDlg.AcceptButton == null)
                                throw new InvalidOperationException("WeaselDllReloadDialog missing AcceptButton");
                            foreach (Control rc in rDlg.Controls)
                            {
                                string txt = rc.Text ?? "";
                                if (txt.IndexOf("推荐", StringComparison.Ordinal) >= 0 ||
                                    txt.IndexOf("3A", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    txt.IndexOf("3B", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    throw new InvalidOperationException("WeaselDllReloadDialog contains forbidden text: " + txt);
                                }
                                ModernButton mb = rc as ModernButton;
                                if (mb != null)
                                {
                                    Size mbSz = TextRenderer.MeasureText(mb.Text, mb.Font, new Size(400, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                                    if (mb.Width < mbSz.Width + 14)
                                        throw new InvalidOperationException("WeaselDllReloadDialog button text clipped: " + mb.Text);
                                }
                            }
                        }
                    }
                }

                // Task Scheduler permission helpers & PetGestureHintShown merge persistence
                string testTaskName = "SongYun_NonExistent_Task_" + Guid.NewGuid().ToString("N");
                if (SystemIntegration.QueryScheduledTaskState(testTaskName) != ScheduledTaskQueryState.NotFound)
                    throw new InvalidOperationException("QueryScheduledTaskState should return NotFound for nonexistent task");
                string testSid = "S-1-5-21-1-2-3-1001";
                string builtSddl = SystemIntegration.BuildUserTaskSddl(testSid);
                if (string.IsNullOrEmpty(builtSddl) ||
                    builtSddl.IndexOf("(A;;FA;;;SY)", StringComparison.Ordinal) < 0 ||
                    builtSddl.IndexOf("(A;;FA;;;BA)", StringComparison.Ordinal) < 0 ||
                    builtSddl.IndexOf("(A;;FA;;;" + testSid + ")", StringComparison.Ordinal) < 0 ||
                    builtSddl.IndexOf("(A;;FR;;;BU)", StringComparison.Ordinal) < 0)
                    throw new InvalidOperationException("BuildUserTaskSddl missing required ACEs: " + (builtSddl ?? ""));
                string builtPrincipal = SystemIntegration.BuildScheduledTaskPrincipalXml(testSid);
                if (builtPrincipal.IndexOf("<UserId>" + testSid + "</UserId>", StringComparison.Ordinal) < 0 ||
                    builtPrincipal.IndexOf("<LogonType>InteractiveToken</LogonType>", StringComparison.Ordinal) < 0 ||
                    builtPrincipal.IndexOf("<RunLevel>LeastPrivilege</RunLevel>", StringComparison.Ordinal) < 0)
                    throw new InvalidOperationException("BuildScheduledTaskPrincipalXml malformed: " + builtPrincipal);
                InstalledState memState = InstalledState.CreateDefault(tmpDir);
                memState.PetGestureHintShown = false;
                InstalledState diskState = InstalledState.CreateDefault(tmpDir);
                diskState.PetGestureHintShown = true;
                JsonHelper.MergeCompanionRuntimeFromDisk(memState, diskState, false, false);
                if (!memState.PetGestureHintShown)
                    throw new InvalidOperationException("MergeCompanionRuntimeFromDisk failed to preserve PetGestureHintShown=true");

                bool foundTickle = false;
                for (int ti = 0; ti < PetManifest.Expressions.Length; ti++)
                {
                    if (PetManifest.Expressions[ti].Key == "tickle" &&
                        PetManifest.Expressions[ti].MotionPreset == PetMotionPreset.TickleSquirm)
                    {
                        foundTickle = true;
                        break;
                    }
                }
                if (!foundTickle)
                    throw new InvalidOperationException("PetManifest missing tickle expression with TickleSquirm preset");

                // 23. Dual auto-update sub-switches, PetTypingSyncMode, PetTypingShowChars & rig-only manifest guards
                InstalledState defSt = InstalledState.CreateDefault(tmpDir);
                if (!defSt.AutoUpdateWeekly || !defSt.AutoUpdateDictsAndModel || !defSt.AutoUpdateSuiteSilent ||
                    defSt.PetTypingSyncMode != "raw_input" || !defSt.PetTypingShowChars)
                {
                    throw new InvalidOperationException("Expected dual auto-update switches=true, PetTypingSyncMode=raw_input and PetTypingShowChars=true by default");
                }
                if (InstalledState.SanitizePetTypingSyncMode("CANDIDATE_ONLY") != "candidate_only" ||
                    InstalledState.SanitizePetTypingSyncMode("invalid") != "raw_input")
                {
                    throw new InvalidOperationException("SanitizePetTypingSyncMode failed");
                }
                string legacySubJsonPath = Path.Combine(tmpDir, "legacy-sub-switches.json");
                File.WriteAllText(legacySubJsonPath, "{\"RootDir\":\"" + tmpDir.Replace("\\", "\\\\") + "\",\"ConfigSchemaVersion\":10,\"AutoUpdateWeekly\":true}", new UTF8Encoding(false));
                InstalledState legSub = JsonHelper.LoadState(legacySubJsonPath);
                if (legSub == null || !legSub.AutoUpdateDictsAndModel || !legSub.AutoUpdateSuiteSilent ||
                    legSub.PetTypingSyncMode != "raw_input" || !legSub.PetTypingShowChars)
                {
                    throw new InvalidOperationException("Legacy state.json missing new auto-update / typing sync fields should default safely");
                }
                defSt.AutoUpdateDictsAndModel = false;
                defSt.AutoUpdateSuiteSilent = false;
                defSt.PetTypingSyncMode = "candidate_only";
                defSt.PetTypingShowChars = false;
                InstalledState portCopy = ConfigBackupHelper.CreatePortableStateSnapshot(defSt);
                InstalledState tgtCopy = InstalledState.CreateDefault(tmpDir);
                ConfigBackupHelper.ApplyPortableStateToTarget(tgtCopy, portCopy);
                if (tgtCopy.AutoUpdateDictsAndModel || tgtCopy.AutoUpdateSuiteSilent ||
                    tgtCopy.PetTypingSyncMode != "candidate_only" || tgtCopy.PetTypingShowChars)
                {
                    throw new InvalidOperationException("Portable backup failed to preserve dual auto-update switches / PetTypingSyncMode / PetTypingShowChars");
                }
                if (PetManifest.StripFrameCount != 19)
                {
                    throw new InvalidOperationException("Expected PetManifest.StripFrameCount == 19 after rig-only cleanup, got " + PetManifest.StripFrameCount);
                }
                for (int pi = 0; pi < PetManifest.PreviewCycleActions.Length; pi++)
                {
                    PetExpressionMeta pm = PetManifest.GetExpression(PetManifest.PreviewCycleActions[pi]);
                    if (pm.FirstFrame < 0 || pm.UsesRig)
                    {
                        throw new InvalidOperationException("PreviewCycleActions must not contain rig-only expression: " + pm.Key);
                    }
                }

                sb.AppendLine("SELF-TEST PASS");
                sb.AppendLine("AsciiTip assertions: OK (sanitizers, multi-res-png-ico, win32-LoadImage, bilingual/dot/hidden-yaml)");
                sb.AppendLine(yamlReport);
                sb.AppendLine("Core unit assertions: OK (versions, weasel-sort, json-recovery, path-validation, hidden-env-paths, native-folder-picker, existing-install-probe, modern-dropdown, modern-tooltip, modern-listbox, modern-messagebox, dark-scrollbars, split-userdata, grammar-lifecycle, safe-replace, mirrors, icon, presets, v1/v2->v3-migration, schedule-time, dpapi, webdav-mock, suite-self-upgrade, emoji-demote, sync-summary, userdata-suffix, hotkeys-v10, weasel-upgrade-v141, zero-uac-and-dll-reload-v142, theme-tokens)");
                sb.AppendLine("Detected cloud providers: " + clouds.Count);
                foreach (CloudTarget c in clouds)
                {
                    sb.AppendLine(" - " + c.DisplayName + ": " + (c.IsAvailable ? c.SuggestedSyncDir : "not detected"));
                }

                string text = sb.ToString();
                if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, text, Encoding.UTF8);
                Console.WriteLine(text);
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("SELF-TEST ERROR: " + ex);
                if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
                Console.Error.WriteLine(sb.ToString());
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "LoadImageW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr NativeLoadImage(IntPtr hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

        private sealed class MockDavItem
        {
            public bool IsCol;
            public byte[] Data;
            public string ETag;
            public string LastModified;
        }

        private static void RunMockWebDavSelfTest(string tmpDir)
        {
            var probeTcp = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probeTcp.Start();
            int port = ((IPEndPoint)probeTcp.LocalEndpoint).Port;
            probeTcp.Stop();

            var davStore = new Dictionary<string, MockDavItem>(StringComparer.OrdinalIgnoreCase);
            davStore["/dav"] = new MockDavItem { IsCol = true };
            object storeLock = new object();
            int getCount = 0;

            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                bool stopping = false;

                var srvThread = new Thread(delegate()
                {
                    while (!stopping)
                    {
                        HttpListenerContext ctx;
                        try
                        {
                            ctx = listener.GetContext();
                        }
                        catch
                        {
                            break;
                        }
                        try
                        {
                            HttpListenerRequest req = ctx.Request;
                            HttpListenerResponse resp = ctx.Response;
                            string auth = req.Headers["Authorization"] ?? "";
                            string expectedAuth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("davuser:s3cr3t!"));
                            if (!string.Equals(auth, expectedAuth, StringComparison.Ordinal))
                            {
                                resp.StatusCode = 401;
                                resp.AddHeader("WWW-Authenticate", "Basic realm=\"MockDAV\"");
                                resp.Close();
                                continue;
                            }

                            string rawPath = req.Url.AbsolutePath ?? "/";
                            if (rawPath.StartsWith("/redir/", StringComparison.OrdinalIgnoreCase))
                            {
                                resp.StatusCode = 301;
                                resp.AddHeader("Location", "/dav/" + rawPath.Substring("/redir/".Length));
                                resp.Close();
                                continue;
                            }
                            if (string.Equals(rawPath, "/redir", StringComparison.OrdinalIgnoreCase))
                            {
                                resp.StatusCode = 301;
                                resp.AddHeader("Location", "/dav/");
                                resp.Close();
                                continue;
                            }

                            string norm = rawPath.TrimEnd('/');
                            if (string.IsNullOrEmpty(norm)) norm = "/";
                            string method = (req.HttpMethod ?? "GET").ToUpperInvariant();

                            if (method == "MKCOL")
                            {
                                lock (storeLock)
                                {
                                    if (string.Equals(norm, "/dav", StringComparison.OrdinalIgnoreCase))
                                    {
                                        resp.StatusCode = 403;
                                    }
                                    else if (davStore.ContainsKey(norm))
                                    {
                                        resp.StatusCode = 405;
                                    }
                                    else
                                    {
                                        int slash = norm.LastIndexOf('/');
                                        string parent = slash > 0 ? norm.Substring(0, slash) : "/";
                                        MockDavItem parentItem;
                                        if (!davStore.TryGetValue(parent, out parentItem) || !parentItem.IsCol)
                                        {
                                            resp.StatusCode = 409;
                                        }
                                        else
                                        {
                                            davStore[norm] = new MockDavItem { IsCol = true };
                                            resp.StatusCode = 201;
                                        }
                                    }
                                }
                                resp.Close();
                                continue;
                            }

                            if (method == "PROPFIND")
                            {
                                string depth = (req.Headers["Depth"] ?? "1").Trim();
                                var msXml = new StringBuilder();
                                int statusOut = 207;
                                lock (storeLock)
                                {
                                    MockDavItem rootItem;
                                    if (!davStore.TryGetValue(norm, out rootItem))
                                    {
                                        statusOut = 404;
                                    }
                                    else
                                    {
                                        msXml.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?><d:multistatus xmlns:d=\"DAV:\">");
                                        AppendMockDavResponse(msXml, norm, rootItem);
                                        if (depth != "0" && rootItem.IsCol)
                                        {
                                            string prefix = norm + "/";
                                            foreach (KeyValuePair<string, MockDavItem> kv in davStore)
                                            {
                                                if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                                                string rest = kv.Key.Substring(prefix.Length);
                                                if (rest.Length == 0 || rest.IndexOf('/') >= 0) continue;
                                                AppendMockDavResponse(msXml, kv.Key, kv.Value);
                                            }
                                        }
                                        msXml.Append("</d:multistatus>");
                                    }
                                }
                                resp.StatusCode = statusOut;
                                if (statusOut == 207)
                                {
                                    byte[] xb = Encoding.UTF8.GetBytes(msXml.ToString());
                                    resp.ContentType = "application/xml; charset=utf-8";
                                    resp.ContentLength64 = xb.Length;
                                    resp.OutputStream.Write(xb, 0, xb.Length);
                                }
                                resp.Close();
                                continue;
                            }

                            if (method == "GET")
                            {
                                Interlocked.Increment(ref getCount);
                                MockDavItem item = null;
                                lock (storeLock)
                                {
                                    davStore.TryGetValue(norm, out item);
                                }
                                if (item == null || item.IsCol)
                                {
                                    resp.StatusCode = 404;
                                    resp.Close();
                                }
                                else
                                {
                                    resp.StatusCode = 200;
                                    if (!string.IsNullOrEmpty(item.ETag)) resp.AddHeader("ETag", item.ETag);
                                    if (!string.IsNullOrEmpty(item.LastModified)) resp.AddHeader("Last-Modified", item.LastModified);
                                    byte[] data = item.Data ?? new byte[0];
                                    resp.ContentLength64 = data.Length;
                                    resp.OutputStream.Write(data, 0, data.Length);
                                    resp.Close();
                                }
                                continue;
                            }

                            if (method == "PUT")
                            {
                                byte[] uploaded;
                                using (var ms = new MemoryStream())
                                {
                                    req.InputStream.CopyTo(ms);
                                    uploaded = ms.ToArray();
                                }
                                lock (storeLock)
                                {
                                    int slash = norm.LastIndexOf('/');
                                    string parent = slash > 0 ? norm.Substring(0, slash) : "/";
                                    MockDavItem parentItem;
                                    if (!davStore.TryGetValue(parent, out parentItem) || !parentItem.IsCol)
                                    {
                                        resp.StatusCode = 409;
                                    }
                                    else
                                    {
                                        davStore[norm] = new MockDavItem
                                        {
                                            IsCol = false,
                                            Data = uploaded,
                                            ETag = "\"put-" + uploaded.Length + "\"",
                                            LastModified = "Mon, 14 Dec 2026 08:00:00 GMT"
                                        };
                                        resp.StatusCode = 201;
                                        resp.AddHeader("ETag", davStore[norm].ETag);
                                    }
                                }
                                resp.Close();
                                continue;
                            }

                            resp.StatusCode = 405;
                            resp.Close();
                        }
                        catch
                        {
                            try { ctx.Response.Abort(); } catch { }
                        }
                    }
                });
                srvThread.IsBackground = true;
                srvThread.Start();

                try
                {
                    string redirServerUrl = "http://127.0.0.1:" + port + "/redir";
                    string testMsg;
                    if (!WebDavSyncClient.TestConnection(redirServerUrl, "TeamSync/Sub", "davuser", "s3cr3t!", false, out testMsg))
                        throw new InvalidOperationException("Mock WebDAV TestConnection (redirect + recursive MKCOL) failed: " + testMsg);

                    string badAuthMsg;
                    if (WebDavSyncClient.TestConnection(redirServerUrl, "TeamSync/Sub", "davuser", "wrongpass", false, out badAuthMsg))
                        throw new InvalidOperationException("Mock WebDAV should reject invalid credentials");

                    byte[] peerBytes = Encoding.UTF8.GetBytes("# peer\nwo\t我\tc=10 d=1 t=100\n");
                    lock (storeLock)
                    {
                        davStore["/dav/TeamSync/Sub/iOS-MOCK"] = new MockDavItem { IsCol = true };
                        davStore["/dav/TeamSync/Sub/iOS-MOCK/rime_ice.userdb.txt"] = new MockDavItem
                        {
                            IsCol = false,
                            Data = peerBytes,
                            ETag = "\"ios-v1\"",
                            LastModified = "Mon, 14 Dec 2026 06:00:00 GMT"
                        };
                    }

                    Uri bUri, rUri;
                    string rErr;
                    if (!WebDavSyncClient.BuildEffectiveRootUri(redirServerUrl, "TeamSync/Sub", out bUri, out rUri, out rErr))
                        throw new InvalidOperationException("Mock root URI build failed: " + rErr);

                    string staging = Path.Combine(tmpDir, "WebDavMockStaging");
                    int pulled, skipped;
                    string pullErr;
                    if (!WebDavSyncClient.PullPeerUserDbs(bUri, rUri, staging, "Win-MOCK", "davuser", "s3cr3t!", false, null, out pulled, out skipped, out pullErr))
                        throw new InvalidOperationException("Mock WebDAV Pull failed: " + pullErr);
                    if (pulled != 1 || skipped != 0)
                        throw new InvalidOperationException("Unexpected first pull counts: pulled=" + pulled + ", skipped=" + skipped);

                    string downloadedPeer = Path.Combine(staging, "iOS-MOCK", "rime_ice.userdb.txt");
                    if (!File.Exists(downloadedPeer) || !EqualsBytes(File.ReadAllBytes(downloadedPeer), peerBytes))
                        throw new InvalidOperationException("Downloaded peer userdb mismatch");

                    int getsBeforeCacheCheck = Volatile.Read(ref getCount);
                    int pulled2, skipped2;
                    string pullErr2;
                    if (!WebDavSyncClient.PullPeerUserDbs(bUri, rUri, staging, "Win-MOCK", "davuser", "s3cr3t!", false, null, out pulled2, out skipped2, out pullErr2))
                        throw new InvalidOperationException("Mock WebDAV second Pull failed: " + pullErr2);
                    if (pulled2 != 0 || skipped2 != 1 || Volatile.Read(ref getCount) != getsBeforeCacheCheck)
                        throw new InvalidOperationException("Mock WebDAV cache skip failed");

                    string winDir = Path.Combine(staging, "Win-MOCK");
                    Directory.CreateDirectory(winDir);
                    byte[] winDb = Encoding.UTF8.GetBytes("# local\nni\t你\tc=5 d=1 t=50\n");
                    byte[] winYaml = Encoding.UTF8.GetBytes("patch:\n  style/font_point: 13\n");
                    File.WriteAllBytes(Path.Combine(winDir, "rime_ice.userdb.txt"), winDb);
                    File.WriteAllBytes(Path.Combine(winDir, "weasel.custom.yaml"), winYaml);
                    File.WriteAllBytes(Path.Combine(winDir, "ignored.bin"), new byte[] { 1, 2, 3 });

                    int pushed;
                    string pushErr;
                    if (!WebDavSyncClient.PushLocalDeviceArtifacts(bUri, rUri, staging, "Win-MOCK", "davuser", "s3cr3t!", false, null, out pushed, out pushErr))
                        throw new InvalidOperationException("Mock WebDAV Push failed: " + pushErr);
                    if (pushed != 2)
                        throw new InvalidOperationException("Expected 2 pushed files (.txt + .yaml), got " + pushed);

                    lock (storeLock)
                    {
                        MockDavItem upDb, upYaml, upBin;
                        if (!davStore.TryGetValue("/dav/TeamSync/Sub/Win-MOCK/rime_ice.userdb.txt", out upDb) || !EqualsBytes(upDb.Data, winDb))
                            throw new InvalidOperationException("Uploaded Win-MOCK userdb mismatch");
                        if (!davStore.TryGetValue("/dav/TeamSync/Sub/Win-MOCK/weasel.custom.yaml", out upYaml) || !EqualsBytes(upYaml.Data, winYaml))
                            throw new InvalidOperationException("Uploaded Win-MOCK custom yaml mismatch");
                        if (davStore.TryGetValue("/dav/TeamSync/Sub/Win-MOCK/ignored.bin", out upBin))
                            throw new InvalidOperationException("Mock WebDAV should ignore non-txt/yaml files on push");
                    }
                }
                finally
                {
                    stopping = true;
                    try { listener.Stop(); } catch { }
                }
            }
        }

        private static void AppendMockDavResponse(StringBuilder sb, string path, MockDavItem item)
        {
            string href = item.IsCol ? (path.TrimEnd('/') + "/") : path;
            if (!href.StartsWith("/")) href = "/" + href;
            sb.Append("<d:response><d:href>").Append(System.Security.SecurityElement.Escape(href)).Append("</d:href>");
            sb.Append("<d:propstat><d:prop>");
            if (item.IsCol)
            {
                sb.Append("<d:resourcetype><d:collection/></d:resourcetype>");
            }
            else
            {
                sb.Append("<d:resourcetype/>");
                sb.Append("<d:getcontentlength>").Append(item.Data != null ? item.Data.Length : 0).Append("</d:getcontentlength>");
                if (!string.IsNullOrEmpty(item.ETag))
                    sb.Append("<d:getetag>").Append(System.Security.SecurityElement.Escape(item.ETag)).Append("</d:getetag>");
                if (!string.IsNullOrEmpty(item.LastModified))
                    sb.Append("<d:getlastmodified>").Append(System.Security.SecurityElement.Escape(item.LastModified)).Append("</d:getlastmodified>");
            }
            sb.Append("</d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>");
        }

        private static bool EqualsBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static void WriteSyntheticSuiteStub(string destPath, string packageVersion, bool includeCompanion)
        {
            byte[] peStub = new byte[70000];
            peStub[0] = 0x4D;
            peStub[1] = 0x5A;

            byte[] dummyExe = new byte[66000];
            dummyExe[0] = 0x4D;
            dummyExe[1] = 0x5A;

            byte[] zipBytes;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    WriteZipTextEntry(z, "manifest.json", "{\"PackageVersion\":\"" + packageVersion + "\",\"InstallerMode\":\"online\"}");
                    WriteZipBytesEntry(z, "RimeManager.exe", dummyExe);
                    if (includeCompanion)
                    {
                        WriteZipBytesEntry(z, "RimeCompanion.exe", dummyExe);
                    }
                    WriteZipTextEntry(z, "LICENSE", "GPL-3.0");
                    WriteZipTextEntry(z, "THIRD_PARTY_NOTICES.md", "Notices");
                }
                zipBytes = ms.ToArray();
            }

            using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(peStub, 0, peStub.Length);
                fs.Write(zipBytes, 0, zipBytes.Length);
                byte[] magic = Encoding.ASCII.GetBytes("RIMEPAK1");
                byte[] offBytes = BitConverter.GetBytes((long)peStub.Length);
                byte[] lenBytes = BitConverter.GetBytes((long)zipBytes.Length);
                fs.Write(magic, 0, magic.Length);
                fs.Write(offBytes, 0, offBytes.Length);
                fs.Write(lenBytes, 0, lenBytes.Length);
            }
        }

        private static void WriteZipTextEntry(ZipArchive z, string name, string text)
        {
            WriteZipBytesEntry(z, name, Encoding.UTF8.GetBytes(text));
        }

        private static void WriteZipBytesEntry(ZipArchive z, string name, byte[] data)
        {
            ZipArchiveEntry e = z.CreateEntry(name);
            using (Stream s = e.Open())
            {
                s.Write(data, 0, data.Length);
            }
        }
    }
}
