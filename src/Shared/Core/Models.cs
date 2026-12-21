using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RimeWeaselSuite
{
    public class PackageManifest
    {
        public string PackageVersion { get; set; }
        public string InstallerMode { get; set; }
        public string WeaselVersion { get; set; }
        public string WeaselAssetName { get; set; }
        public string WeaselUrl { get; set; }
        public long WeaselSize { get; set; }
        public string WeaselSha256 { get; set; }
        public string RimeIceSha { get; set; }
        public string RimeIceDate { get; set; }
        public string RimeIceUrl { get; set; }
        public string GramFileName { get; set; }
        public string GramUpdatedAt { get; set; }
        public long GramSize { get; set; }
        public string GramUrl { get; set; }
        public string GramSha256 { get; set; }
    }

    public class InstalledState
    {
        public InstalledState()
        {
            SpellingTypoTolerance = true;
            PetSyncSkinColor = true;
            PetCostume = "auto";
            PetIdleFreq = "normal";
            PetFestivalEggEnabled = true;
            PetUpdateNotifyEnabled = true;
            PetTypingSyncMode = "raw_input";
            PetTypingShowChars = true;
            AutoUpdateWeekly = true;
            AutoUpdateDictsAndModel = true;
            AutoUpdateSuiteSilent = true;
            AutoUpdateFreq = "weekly";
            AutoUpdateDayOfWeek = 0;
            AutoUpdateDayOfMonth = 1;
            AutoUpdateTime = "12:30";
            AutoSyncFreq = "daily";
            AutoSyncIntervalHours = 4;
            AutoSyncDayOfWeek = 0;
            AutoSyncTime = "21:00";
            ResetHotkeysToDefault();
        }

        public string PackageVersion { get; set; }
        public int ConfigSchemaVersion { get; set; }
        public int AppliedConfigSchemaVersion { get; set; }
        public string RootDir { get; set; }
        public string WeaselDir { get; set; }
        public string UserDataDir { get; set; }
        public string ManagerDir { get; set; }
        public string WeaselVersion { get; set; }
        public string RimeIceSha { get; set; }
        public string RimeIceDate { get; set; }
        public string GramUpdatedAt { get; set; }
        public long GramSize { get; set; }
        public string LastUpdateUtc { get; set; }
        public string LastSyncUtc { get; set; }
        public string LastSyncSummary { get; set; }
        public string MirrorMode { get; set; }
        public string CustomMirrorPrefix { get; set; }
        public string PerfProfile { get; set; }
        public string PaddingPreset { get; set; }
        public string ThemePreset { get; set; }
        public string LabelFormatStyle { get; set; }
        public string HoverType { get; set; }
        public int PageSize { get; set; }
        public int FontPoint { get; set; }
        public bool InlinePreedit { get; set; }
        public bool HorizontalLayout { get; set; }
        public int CornerRadius { get; set; }
        public int ShadowRadius { get; set; }
        public bool EmojiEnabled { get; set; }
        public bool GrammarEnabled { get; set; }
        public int CollocationMaxLength { get; set; }
        public int MaxHomophones { get; set; }
        public int MaxHomographs { get; set; }
        public bool ContextualSuggestions { get; set; }
        public bool WarmupCache { get; set; }
        public bool HighPriorityServer { get; set; }
        public string ShiftLeftAction { get; set; }
        public string ShiftRightAction { get; set; }
        public string CapsLockAction { get; set; }
        public string HotkeyDeleteCandidate { get; set; }
        public string HotkeyPagePreset { get; set; }
        public string HotkeySelectCharPreset { get; set; }
        public string HotkeyTraditionalize { get; set; }
        public string HotkeyAsciiPunct { get; set; }
        public string HotkeyFullShape { get; set; }
        public string HotkeySwitcher { get; set; }
        public string HotkeyCompanionPopover { get; set; }
        public string SyncDir { get; set; }
        public string SyncMode { get; set; }
        public string AutoSyncTime { get; set; }
        public string WebDavPreset { get; set; }
        public string WebDavUrl { get; set; }
        public string WebDavRemoteDir { get; set; }
        public string WebDavUsername { get; set; }
        public string WebDavPasswordEncrypted { get; set; }
        public bool WebDavAllowInsecureCert { get; set; }
        public string InstallationId { get; set; }
        public string UiThemeMode { get; set; }
        public string AsciiTipStyle { get; set; }
        public int AsciiTipDurationMs { get; set; }
        public bool AutoUpdateWeekly { get; set; }
        public bool AutoUpdateDictsAndModel { get; set; }
        public bool AutoUpdateSuiteSilent { get; set; }
        public string AutoUpdateFreq { get; set; }
        public int AutoUpdateDayOfWeek { get; set; }
        public int AutoUpdateDayOfMonth { get; set; }
        public string AutoUpdateTime { get; set; }
        public bool AutoSyncDaily { get; set; }
        public string AutoSyncFreq { get; set; }
        public int AutoSyncIntervalHours { get; set; }
        public int AutoSyncDayOfWeek { get; set; }
        public string EnginePipelineMode { get; set; }
        public string DictScale { get; set; }
        public bool RadicalLookupEnabled { get; set; }
        public bool TraditionalizeEnabled { get; set; }
        public bool DisableSuperAbbrev { get; set; }
        public bool WordCompletionEnabled { get; set; }
        public bool SpellingTypoTolerance { get; set; }
        public bool SlimFontChain { get; set; }
        public bool TerminalAsciiMode { get; set; }
        public bool EditorAsciiMode { get; set; }
        public bool RemoteAsciiMode { get; set; }
        public List<string> CustomAsciiApps { get; set; }
        public bool ToolDateEnabled { get; set; }
        public string ToolDateTrigger { get; set; }
        public bool ToolTimeEnabled { get; set; }
        public string ToolTimeTrigger { get; set; }
        public bool ToolWeekEnabled { get; set; }
        public string ToolWeekTrigger { get; set; }
        public bool ToolLunarEnabled { get; set; }
        public string ToolLunarTrigger { get; set; }
        public bool ToolNumberEnabled { get; set; }
        public string ToolNumberTrigger { get; set; }
        public bool ToolCalcEnabled { get; set; }
        public string ToolCalcTrigger { get; set; }
        public bool ToolUuidEnabled { get; set; }
        public string ToolUuidTrigger { get; set; }
        public bool ToolUnicodeEnabled { get; set; }
        public string ToolUnicodeTrigger { get; set; }
        public string CompanionMode { get; set; }
        public string PetSkin { get; set; }
        public string PetCostume { get; set; }
        public string PetIdleFreq { get; set; }
        public bool PetFestivalEggEnabled { get; set; }
        public bool PetGestureHintShown { get; set; }
        public bool PetUpdateNotifyEnabled { get; set; }
        public string PetTypingSyncMode { get; set; }
        public bool PetTypingShowChars { get; set; }
        public string PendingSuiteUpdateVersion { get; set; }
        public string PendingWeaselUpdateVersion { get; set; }
        public string DismissedSuiteUpdateVersion { get; set; }
        public string DismissedWeaselUpdateVersion { get; set; }
        public string LastQuietUpdateCheckUtc { get; set; }
        public bool CompanionAutoStart { get; set; }
        public bool PetEdgeDock { get; set; }
        public bool PetSyncSkinColor { get; set; }
        public int PetPosX { get; set; }
        public int PetPosY { get; set; }
        public int PetSizePx { get; set; }
        public List<string> RecentSymbols { get; set; }

        public static readonly string[] TerminalPresetApps = new string[]
        {
            "wt.exe", "windowsterminal.exe", "powershell.exe", "pwsh.exe", "cmd.exe"
        };

        public static readonly string[] EditorPresetApps = new string[]
        {
            "code.exe", "cursor.exe", "devenv.exe", "idea64.exe", "pycharm64.exe"
        };

        public static readonly string[] RemotePresetApps = new string[]
        {
            "mstsc.exe", "xshell.exe", "mobaxterm.exe", "putty.exe", "tabby.exe"
        };

        public static InstalledState CreateDefault(string rootDir)
        {
            string cleanRoot = (rootDir ?? "").Trim().TrimEnd('\\');
            if (string.IsNullOrEmpty(cleanRoot))
            {
                cleanRoot = SystemIntegration.GetDefaultInstallRoot();
            }
            var state = new InstalledState
            {
                PackageVersion = ProductIdentity.SuiteVersion,
                ConfigSchemaVersion = 10,
                AppliedConfigSchemaVersion = 10,
                RootDir = cleanRoot,
                WeaselDir = Path.Combine(cleanRoot, "Weasel"),
                UserDataDir = Path.Combine(cleanRoot, "UserData"),
                ManagerDir = Path.Combine(cleanRoot, "Manager"),
                WeaselVersion = "",
                RimeIceSha = "",
                RimeIceDate = "",
                GramUpdatedAt = "",
                GramSize = 0,
                LastUpdateUtc = DateTime.UtcNow.ToString("o"),
                LastSyncUtc = "",
                LastSyncSummary = "",
                MirrorMode = "auto",
                CustomMirrorPrefix = "",
                PaddingPreset = "balanced",
                ThemePreset = "wechat",
                LabelFormatStyle = "dot",
                HoverType = "semi_hilite",
                PageSize = 5,
                FontPoint = 13,
                InlinePreedit = true,
                HorizontalLayout = true,
                CornerRadius = 8,
                ShadowRadius = 0,
                EmojiEnabled = true,
                ShiftLeftAction = "commit_code",
                ShiftRightAction = "noop",
                CapsLockAction = "clear",
                SyncDir = "",
                SyncMode = "local",
                AutoSyncTime = "21:00",
                WebDavPreset = "nutstore",
                WebDavUrl = "",
                WebDavRemoteDir = "RimeSync",
                WebDavUsername = "",
                WebDavPasswordEncrypted = "",
                WebDavAllowInsecureCert = false,
                InstallationId = MakeSafeInstallationId(Environment.MachineName),
                UiThemeMode = "auto",
                AsciiTipStyle = "bilingual",
                AsciiTipDurationMs = 500,
                AutoUpdateWeekly = true,
                AutoUpdateDictsAndModel = true,
                AutoUpdateSuiteSilent = true,
                AutoUpdateFreq = "weekly",
                AutoUpdateDayOfWeek = 0,
                AutoUpdateDayOfMonth = 1,
                AutoUpdateTime = "12:30",
                AutoSyncDaily = false,
                AutoSyncFreq = "daily",
                AutoSyncIntervalHours = 4,
                AutoSyncDayOfWeek = 0,
                SlimFontChain = true,
                TerminalAsciiMode = false,
                EditorAsciiMode = false,
                RemoteAsciiMode = false,
                CustomAsciiApps = new List<string>(),
                CompanionMode = "tray",
                PetSkin = "3a",
                PetCostume = "auto",
                PetIdleFreq = "normal",
                PetFestivalEggEnabled = true,
                PetGestureHintShown = false,
                PetUpdateNotifyEnabled = true,
                PetTypingSyncMode = "raw_input",
                PetTypingShowChars = true,
                PendingSuiteUpdateVersion = "",
                PendingWeaselUpdateVersion = "",
                DismissedSuiteUpdateVersion = "",
                DismissedWeaselUpdateVersion = "",
                LastQuietUpdateCheckUtc = "",
                CompanionAutoStart = true,
                PetEdgeDock = false,
                PetSyncSkinColor = true,
                PetPosX = -1,
                PetPosY = -1,
                PetSizePx = 108,
                RecentSymbols = NormalizeRecentSymbols(null)
            };
            state.ResetQuickToolsToDefault();
            state.ResetHotkeysToDefault();
            state.ApplyPerfProfile("smooth");
            return state;
        }

        public void ApplyPerfProfile(string profileId)
        {
            ApplyPerfProfile(profileId, true);
        }

        public void ApplyPerfProfile(string profileId, bool allowEnableGrammar)
        {
            string id = (profileId ?? "").Trim().ToLowerInvariant();
            if (id == "smooth")
            {
                EnginePipelineMode = "fast";
                DictScale = "full";
                GrammarEnabled = allowEnableGrammar;
                CollocationMaxLength = 4;
                MaxHomophones = 5;
                MaxHomographs = 5;
                ContextualSuggestions = false;
                RadicalLookupEnabled = true;
                TraditionalizeEnabled = true;
                DisableSuperAbbrev = false;
                WordCompletionEnabled = false;
                SpellingTypoTolerance = true;
                WarmupCache = true;
                HighPriorityServer = true;
                PerfProfile = "smooth";
            }
            else if (id == "extreme")
            {
                EnginePipelineMode = "cpp";
                DictScale = "slim";
                GrammarEnabled = allowEnableGrammar;
                CollocationMaxLength = 4;
                MaxHomophones = 5;
                MaxHomographs = 5;
                ContextualSuggestions = false;
                RadicalLookupEnabled = false;
                TraditionalizeEnabled = false;
                DisableSuperAbbrev = true;
                WordCompletionEnabled = false;
                SpellingTypoTolerance = false;
                WarmupCache = true;
                HighPriorityServer = true;
                PerfProfile = "extreme";
            }
            else if (id == "accuracy")
            {
                EnginePipelineMode = "fast";
                DictScale = "full";
                GrammarEnabled = true;
                CollocationMaxLength = 5;
                MaxHomophones = 7;
                MaxHomographs = 7;
                ContextualSuggestions = false;
                RadicalLookupEnabled = true;
                TraditionalizeEnabled = true;
                DisableSuperAbbrev = false;
                WordCompletionEnabled = false;
                SpellingTypoTolerance = true;
                WarmupCache = true;
                HighPriorityServer = true;
                PerfProfile = "accuracy";
            }
            else if (id == "lite")
            {
                EnginePipelineMode = "cpp";
                DictScale = "slim";
                GrammarEnabled = false;
                CollocationMaxLength = 4;
                MaxHomophones = 5;
                MaxHomographs = 5;
                ContextualSuggestions = false;
                RadicalLookupEnabled = false;
                TraditionalizeEnabled = false;
                DisableSuperAbbrev = false;
                WordCompletionEnabled = false;
                SpellingTypoTolerance = true;
                WarmupCache = false;
                HighPriorityServer = false;
                PerfProfile = "lite";
            }
            else
            {
                PerfProfile = DetectPerfProfile();
            }
        }

        public string DetectPerfProfile()
        {
            string pipe = SanitizeEnginePipelineMode(EnginePipelineMode);
            string scale = SanitizeDictScale(DictScale);

            if (pipe == "fast" && scale == "full" &&
                (!GrammarEnabled || (CollocationMaxLength == 4 && MaxHomophones == 5 && MaxHomographs == 5)) &&
                !ContextualSuggestions &&
                RadicalLookupEnabled && TraditionalizeEnabled &&
                !DisableSuperAbbrev && !WordCompletionEnabled && SpellingTypoTolerance &&
                WarmupCache && HighPriorityServer)
            {
                return "smooth";
            }
            if (pipe == "cpp" && scale == "slim" &&
                (!GrammarEnabled || (CollocationMaxLength == 4 && MaxHomophones == 5 && MaxHomographs == 5)) &&
                !ContextualSuggestions &&
                !RadicalLookupEnabled && !TraditionalizeEnabled &&
                DisableSuperAbbrev && !WordCompletionEnabled && !SpellingTypoTolerance &&
                WarmupCache && HighPriorityServer)
            {
                return "extreme";
            }
            if (pipe == "fast" && scale == "full" &&
                GrammarEnabled && CollocationMaxLength == 5 &&
                MaxHomophones == 7 && MaxHomographs == 7 && !ContextualSuggestions &&
                RadicalLookupEnabled && TraditionalizeEnabled &&
                !DisableSuperAbbrev && !WordCompletionEnabled && SpellingTypoTolerance &&
                WarmupCache && HighPriorityServer)
            {
                return "accuracy";
            }
            if (pipe == "cpp" && scale == "slim" && !GrammarEnabled &&
                !ContextualSuggestions && !RadicalLookupEnabled && !TraditionalizeEnabled &&
                !DisableSuperAbbrev && !WordCompletionEnabled && SpellingTypoTolerance &&
                !WarmupCache && !HighPriorityServer)
            {
                return "lite";
            }
            return "custom";
        }

        public static string SanitizeEnginePipelineMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "cpp") return "cpp";
            return "fast";
        }

        public static string SanitizeDictScale(string scale)
        {
            string s = (scale ?? "").Trim().ToLowerInvariant();
            if (s == "slim") return "slim";
            return "full";
        }

        public static string GetPerfProfileDisplayName(string profileId)
        {
            string id = (profileId ?? "").Trim().ToLowerInvariant();
            if (id == "smooth") return "流畅跟手";
            if (id == "extreme") return "极速响应";
            if (id == "accuracy") return "精准整句";
            if (id == "lite") return "极简省内存";
            return "自定义";
        }

        public static string SanitizeSwitchAction(string action, string fallback)
        {
            string a = (action ?? "").Trim().ToLowerInvariant();
            if (a == "commit_code" || a == "inline_ascii" || a == "commit_text" || a == "clear" || a == "noop")
            {
                return a;
            }
            return fallback;
        }

        public static string SanitizePaddingPreset(string preset)
        {
            string p = (preset ?? "").Trim().ToLowerInvariant();
            if (p == "flush" || p == "spacious") return p;
            return "balanced";
        }

        public static string SanitizeThemePreset(string preset)
        {
            string p = (preset ?? "").Trim().ToLowerInvariant();
            if (p == "apple_sequoia" || p == "apple_glass" || p == "apple_graphite" ||
                p == "warm_stone" || p == "peach_blossom" || p == "lilac_mist" || p == "wechat")
            {
                return p;
            }
            return "wechat";
        }

        public static bool IsAppleThemePreset(string preset)
        {
            string p = SanitizeThemePreset(preset);
            return p == "apple_sequoia" || p == "apple_glass" || p == "apple_graphite";
        }

        public static string SanitizeLabelFormatStyle(string style)
        {
            string s = (style ?? "").Trim().ToLowerInvariant();
            if (s == "nodot" || s == "dot") return s;
            return "dot";
        }

        public static string SanitizeHoverType(string hoverType)
        {
            string h = (hoverType ?? "").Trim().ToLowerInvariant();
            if (h == "semi_hilite" || h == "semi_light") return "semi_hilite";
            if (h == "hilite" || h == "none") return h;
            return "semi_hilite";
        }

        public static void GetSkinPresetDefaults(
            string themePreset,
            out string labelFormatStyle,
            out string hoverType,
            out int cornerRadius,
            out string paddingPreset,
            out int shadowRadius)
        {
            string p = SanitizeThemePreset(themePreset);
            if (p == "apple_sequoia")
            {
                labelFormatStyle = "nodot";
                hoverType = "semi_hilite";
                cornerRadius = 10;
                paddingPreset = "balanced";
                shadowRadius = 6;
            }
            else if (p == "apple_glass")
            {
                labelFormatStyle = "nodot";
                hoverType = "semi_hilite";
                cornerRadius = 12;
                paddingPreset = "spacious";
                shadowRadius = 8;
            }
            else if (p == "apple_graphite")
            {
                labelFormatStyle = "nodot";
                hoverType = "hilite";
                cornerRadius = 10;
                paddingPreset = "balanced";
                shadowRadius = 6;
            }
            else if (p == "peach_blossom")
            {
                labelFormatStyle = "nodot";
                hoverType = "semi_hilite";
                cornerRadius = 12;
                paddingPreset = "balanced";
                shadowRadius = 6;
            }
            else if (p == "lilac_mist")
            {
                labelFormatStyle = "nodot";
                hoverType = "semi_hilite";
                cornerRadius = 12;
                paddingPreset = "balanced";
                shadowRadius = 6;
            }
            else if (p == "warm_stone")
            {
                labelFormatStyle = "dot";
                hoverType = "semi_hilite";
                cornerRadius = 8;
                paddingPreset = "balanced";
                shadowRadius = 4;
            }
            else
            {
                labelFormatStyle = "dot";
                hoverType = "semi_hilite";
                cornerRadius = 8;
                paddingPreset = "balanced";
                shadowRadius = 0;
            }
        }

        public void ApplySkinPresetDefaults(string themePreset)
        {
            string p = SanitizeThemePreset(themePreset);
            string lblFmt, hType, padPreset;
            int corner, shadow;
            GetSkinPresetDefaults(p, out lblFmt, out hType, out corner, out padPreset, out shadow);
            ThemePreset = p;
            LabelFormatStyle = lblFmt;
            HoverType = hType;
            CornerRadius = corner;
            PaddingPreset = padPreset;
            ShadowRadius = shadow;
        }

        public static string SanitizeSyncMode(string mode, string syncDir)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "local" || m == "folder" || m == "webdav") return m;
            return !string.IsNullOrWhiteSpace(syncDir) ? "folder" : "local";
        }

        public static string SanitizeTimeHHmm(string raw, string fallback)
        {
            string fb = string.IsNullOrWhiteSpace(fallback) ? "21:00" : fallback.Trim();
            string s = (raw ?? "").Trim();
            if (!string.IsNullOrEmpty(s))
            {
                string[] parts = s.Split(':');
                if (parts.Length == 2)
                {
                    int h, m;
                    if (int.TryParse(parts[0].Trim(), out h) &&
                        int.TryParse(parts[1].Trim(), out m) &&
                        h >= 0 && h <= 23 && m >= 0 && m <= 59)
                    {
                        return string.Format("{0:D2}:{1:D2}", h, m);
                    }
                }
            }
            return fb;
        }

        public static string SanitizeUpdateFreq(string raw)
        {
            string f = (raw ?? "").Trim().ToLowerInvariant();
            if (f == "daily" || f == "monthly") return f;
            return "weekly";
        }

        public static string SanitizeSyncFreq(string raw)
        {
            string f = (raw ?? "").Trim().ToLowerInvariant();
            if (f == "hourly" || f == "weekly") return f;
            return "daily";
        }

        public static int SanitizeDayOfWeek(int dow)
        {
            return (dow >= 0 && dow <= 6) ? dow : 0;
        }

        public static int SanitizeDayOfMonth(int dom)
        {
            return (dom >= 1 && dom <= 28) ? dom : 1;
        }

        public static int SanitizeSyncIntervalHours(int hours)
        {
            if (hours == 1 || hours == 2 || hours == 4 || hours == 6 || hours == 12) return hours;
            return 4;
        }

        public static string GetDayOfWeekDisplayZh(int dow)
        {
            string[] names = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            int safe = SanitizeDayOfWeek(dow);
            return names[safe];
        }

        public static string FormatUpdateScheduleSummary(string freq, int dayOfWeek, int dayOfMonth, string timeHHmm)
        {
            string f = SanitizeUpdateFreq(freq);
            string t = SanitizeTimeHHmm(timeHHmm, "12:30");
            if (f == "daily") return "每天 " + t;
            if (f == "monthly") return "每月 " + SanitizeDayOfMonth(dayOfMonth) + " 日 " + t;
            return "每" + GetDayOfWeekDisplayZh(dayOfWeek) + " " + t;
        }

        public static string FormatSyncScheduleSummary(string freq, int intervalHours, int dayOfWeek, string timeHHmm)
        {
            string f = SanitizeSyncFreq(freq);
            string t = SanitizeTimeHHmm(timeHHmm, "21:00");
            if (f == "hourly") return "每 " + SanitizeSyncIntervalHours(intervalHours) + " 小时";
            if (f == "weekly") return "每" + GetDayOfWeekDisplayZh(dayOfWeek) + " " + t;
            return "每天 " + t;
        }

        public static string SanitizeWebDavPreset(string preset)
        {
            string p = (preset ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(p)) return "nutstore";
            if (p == "nutstore" || p == "alist" || p == "nextcloud") return p;
            return "custom";
        }

        public bool IsSyncConfigured()
        {
            string mode = SanitizeSyncMode(SyncMode, SyncDir);
            if (mode == "folder") return !string.IsNullOrWhiteSpace(SyncDir);
            if (mode == "webdav") return !string.IsNullOrWhiteSpace(WebDavUrl);
            return false;
        }

        public string GetEffectiveSyncDir()
        {
            string mode = SanitizeSyncMode(SyncMode, SyncDir);
            if (mode == "folder") return SyncDir ?? "";
            if (mode == "webdav") return WebDavSyncClient.GetLocalStagingDir(ManagerDir);
            return "";
        }

        public static string SanitizeUiThemeMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "light" || m == "dark") return m;
            return "auto";
        }

        public static string SanitizeAsciiTipStyle(string style)
        {
            string s = (style ?? "").Trim().ToLowerInvariant();
            if (s == "dot" || s == "hidden") return s;
            return "bilingual";
        }

        public static int SanitizeAsciiTipDurationMs(int ms)
        {
            if (ms <= 0) return 500;
            int clamped = Math.Max(300, Math.Min(1500, ms));
            return ((clamped + 25) / 50) * 50;
        }

        public static string SanitizeWordTrigger(string raw, string fallback)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return fallback;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length && sb.Length < 16; i++)
            {
                char c = s[i];
                bool isAsciiLetter = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
                bool isAsciiDigit = (c >= '0' && c <= '9');
                if (sb.Length == 0)
                {
                    if (isAsciiLetter) sb.Append(c);
                }
                else
                {
                    if (isAsciiLetter || isAsciiDigit || c == '_') sb.Append(c);
                }
            }
            return sb.Length > 0 ? sb.ToString() : fallback;
        }

        public static string SanitizePrefixTrigger(string raw, string fallback)
        {
            string s = SanitizeWordTrigger(raw, fallback);
            if (s.Length > 8) s = s.Substring(0, 8);
            return s.Length > 0 ? s : fallback;
        }

        public static string SanitizeSingleCharTrigger(string raw, string fallback)
        {
            string s = (raw ?? "").Trim();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    return new string(char.ToUpperInvariant(c), 1);
                }
            }
            return fallback;
        }

        public static string SanitizeExeName(string raw)
        {
            string s = (raw ?? "").Trim().Trim('"', '\'');
            if (s.Length == 0) return "";
            if (s.IndexOf('\\') >= 0 || s.IndexOf('/') >= 0)
            {
                try { s = Path.GetFileName(s); } catch { return ""; }
            }
            s = s.Trim().ToLowerInvariant();
            if (s.Length == 0) return "";
            if (!s.EndsWith(".exe", StringComparison.Ordinal))
            {
                if (s.EndsWith(".", StringComparison.Ordinal)) s = s + "exe";
                else s = s + ".exe";
            }
            if (!Regex.IsMatch(s, @"^[a-z0-9][a-z0-9._\-]{0,60}\.exe$"))
            {
                return "";
            }
            return s;
        }

        public static List<string> NormalizeCustomAsciiApps(List<string> rawList)
        {
            var result = new List<string>();
            if (rawList == null) return result;
            var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawList.Count; i++)
            {
                string exe = SanitizeExeName(rawList[i]);
                if (string.IsNullOrEmpty(exe) || seen.ContainsKey(exe)) continue;
                seen[exe] = true;
                result.Add(exe);
            }
            return result;
        }

        public List<string> GetEffectiveAsciiApps()
        {
            var result = new List<string>();
            var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Action<string[]> addRange = delegate(string[] items)
            {
                if (items == null) return;
                for (int i = 0; i < items.Length; i++)
                {
                    string exe = SanitizeExeName(items[i]);
                    if (string.IsNullOrEmpty(exe) || seen.ContainsKey(exe)) continue;
                    seen[exe] = true;
                    result.Add(exe);
                }
            };
            if (TerminalAsciiMode) addRange(TerminalPresetApps);
            if (EditorAsciiMode) addRange(EditorPresetApps);
            if (RemoteAsciiMode) addRange(RemotePresetApps);
            if (CustomAsciiApps != null) addRange(CustomAsciiApps.ToArray());
            return result;
        }

        public void ResetQuickToolsToDefault()
        {
            ToolDateEnabled = true;
            ToolDateTrigger = "rq";
            ToolTimeEnabled = true;
            ToolTimeTrigger = "sj";
            ToolWeekEnabled = true;
            ToolWeekTrigger = "xq";
            ToolLunarEnabled = true;
            ToolLunarTrigger = "nl";
            ToolNumberEnabled = true;
            ToolNumberTrigger = "R";
            ToolCalcEnabled = true;
            ToolCalcTrigger = "cC";
            ToolUuidEnabled = true;
            ToolUuidTrigger = "uuid";
            ToolUnicodeEnabled = true;
            ToolUnicodeTrigger = "U";
        }

        public void NormalizeQuickTools()
        {
            ToolDateTrigger = SanitizeWordTrigger(ToolDateTrigger, "rq");
            ToolTimeTrigger = SanitizeWordTrigger(ToolTimeTrigger, "sj");
            ToolWeekTrigger = SanitizeWordTrigger(ToolWeekTrigger, "xq");
            ToolLunarTrigger = SanitizeWordTrigger(ToolLunarTrigger, "nl");
            ToolNumberTrigger = SanitizeSingleCharTrigger(ToolNumberTrigger, "R");
            ToolCalcTrigger = SanitizePrefixTrigger(ToolCalcTrigger, "cC");
            ToolUuidTrigger = SanitizeWordTrigger(ToolUuidTrigger, "uuid");
            ToolUnicodeTrigger = SanitizeSingleCharTrigger(ToolUnicodeTrigger, "U");
        }

        public void ResetHotkeysToDefault()
        {
            HotkeyDeleteCandidate = "Control+d";
            HotkeyPagePreset = "minus_equal";
            HotkeySelectCharPreset = "bracket";
            HotkeyTraditionalize = "Control+Shift+4";
            HotkeyAsciiPunct = "Control+Shift+3";
            HotkeyFullShape = "";
            HotkeySwitcher = "F4";
            HotkeyCompanionPopover = "Control+Alt+r";
        }

        public void NormalizeHotkeys()
        {
            HotkeyDeleteCandidate = HotkeyHelper.NormalizeCombo(HotkeyDeleteCandidate, true, true, "Control+d");
            HotkeyPagePreset = HotkeyHelper.SanitizePagePreset(HotkeyPagePreset);
            HotkeySelectCharPreset = HotkeyHelper.SanitizeSelectCharPreset(HotkeySelectCharPreset);
            if (HotkeyHelper.ArePairPresetsConflicting(HotkeyPagePreset, HotkeySelectCharPreset))
            {
                HotkeySelectCharPreset = "none";
            }
            HotkeyTraditionalize = HotkeyHelper.NormalizeCombo(HotkeyTraditionalize, true, true, "Control+Shift+4");
            HotkeyAsciiPunct = HotkeyHelper.NormalizeCombo(HotkeyAsciiPunct, true, true, "Control+Shift+3");
            HotkeyFullShape = HotkeyHelper.NormalizeCombo(HotkeyFullShape, true, true, "");
            HotkeySwitcher = HotkeyHelper.NormalizeCombo(HotkeySwitcher, true, true, "F4");
            HotkeyCompanionPopover = HotkeyHelper.NormalizeCombo(HotkeyCompanionPopover, true, false, "Control+Alt+r");
        }

        public static string SanitizeCompanionMode(string raw)
        {
            string m = (raw ?? "").Trim().ToLowerInvariant();
            if (m == "pet") return "pet";
            if (m == "off") return "off";
            return "tray";
        }

        public static string SanitizePetSkin(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "3b") return "3b";
            return "3a";
        }

        public static string SanitizePetCostume(string raw)
        {
            string c = (raw ?? "").Trim().ToLowerInvariant();
            return PetManifest.IsValidCostumeKey(c) ? c : "auto";
        }

        public static string SanitizePetIdleFreq(string raw)
        {
            string f = (raw ?? "").Trim().ToLowerInvariant();
            return PetManifest.IsValidIdleFreqKey(f) ? f : "normal";
        }

        public static string SanitizePetTypingSyncMode(string raw)
        {
            string m = (raw ?? "").Trim().ToLowerInvariant();
            if (m == "candidate_only") return "candidate_only";
            return "raw_input";
        }

        public static int SanitizePetSizePx(int raw)
        {
            if (raw <= 0) return 108;
            if (raw < 72) return 72;
            if (raw > 144) return 144;
            return raw;
        }

        public static List<string> NormalizeRecentSymbols(List<string> raw)
        {
            string[] defaults = new string[] { "—", "…", "✓", "→", "¥", "°" };
            var res = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (raw != null)
            {
                for (int i = 0; i < raw.Count && res.Count < 10; i++)
                {
                    string sym = (raw[i] ?? "").Trim();
                    if (sym.Length == 0 || sym.Length > 4) continue;
                    if (seen.Add(sym)) res.Add(sym);
                }
            }
            if (res.Count == 0)
            {
                for (int i = 0; i < defaults.Length; i++) res.Add(defaults[i]);
            }
            return res;
        }

        public static string MakeSafeInstallationId(string machineName)
        {
            string raw = string.IsNullOrEmpty(machineName) ? "PC" : machineName;
            string cleaned = Regex.Replace(raw, @"[^A-Za-z0-9_\-]", "-").Trim('-');
            if (string.IsNullOrEmpty(cleaned)) cleaned = "PC";
            return "Win-" + cleaned;
        }
    }

    public class RunningAppInfo
    {
        public string ProcessName { get; set; }
        public string ExeName { get; set; }
        public string WindowTitle { get; set; }
    }

    public class CloudTarget
    {
        public string ProviderId { get; set; }
        public string DisplayName { get; set; }
        public string DetectedRoot { get; set; }
        public string SuggestedSyncDir { get; set; }
        public bool IsAvailable { get; set; }
        public string Note { get; set; }
        public List<ICloudSyncOption> SubOptions { get; set; }
    }

    public class ICloudSyncOption
    {
        public string AppId { get; set; }
        public string AppName { get; set; }
        public string SyncDir { get; set; }
        public bool Exists { get; set; }
    }

    public sealed class ExistingInstallationInfo
    {
        public string RootDir { get; set; }
        public string UserDataDir { get; set; }
        public bool HasSplitUserData { get; set; }
        public string Source { get; set; }
        public InstalledState LoadedState { get; set; }
    }
}
