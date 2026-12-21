using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RimeWeaselSuite
{
    public sealed class ConfigBackupManifest
    {
        public int BackupFormatVersion { get; set; }
        public string CreatedUtc { get; set; }
        public string SourceMachine { get; set; }
        public int PhraseCount { get; set; }
        public int UserDbCount { get; set; }
        public int CustomYamlCount { get; set; }
    }

    public sealed class ConfigBackupSummary
    {
        public string ZipPath { get; set; }
        public string CreatedUtc { get; set; }
        public string SourceMachine { get; set; }
        public int TotalFiles { get; set; }
        public int PhraseCount { get; set; }
        public int UserDbCount { get; set; }
        public int CustomYamlCount { get; set; }
        public int RestoredUserDbFiles { get; set; }
        public bool RestoredCustomPhrase { get; set; }
    }

    public static class ConfigBackupHelper
    {
        public const int MaxBackupEntries = 512;
        public const long MaxTotalUncompressedBytes = 128L * 1024 * 1024;
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static InstalledState CreatePortableStateSnapshot(InstalledState source)
        {
            InstalledState clone = null;
            if (source != null)
            {
                try
                {
                    clone = JsonHelper.Deserialize<InstalledState>(JsonHelper.Serialize(source));
                }
                catch
                {
                    clone = null;
                }
            }
            if (clone == null)
            {
                clone = new InstalledState();
            }

            clone.ConfigSchemaVersion = 10;
            clone.RootDir = "";
            clone.WeaselDir = "";
            clone.UserDataDir = "";
            clone.ManagerDir = "";
            clone.WeaselVersion = "";
            clone.RimeIceSha = "";
            clone.RimeIceDate = "";
            clone.GramUpdatedAt = "";
            clone.GramSize = 0;
            clone.LastUpdateUtc = "";
            clone.LastSyncUtc = "";
            clone.LastSyncSummary = "";
            clone.PendingSuiteUpdateVersion = "";
            clone.PendingWeaselUpdateVersion = "";
            clone.DismissedSuiteUpdateVersion = "";
            clone.DismissedWeaselUpdateVersion = "";
            clone.LastQuietUpdateCheckUtc = "";
            clone.InstallationId = "";
            clone.SyncMode = "local";
            clone.SyncDir = "";
            clone.AutoSyncDaily = false;
            clone.WebDavPreset = "nutstore";
            clone.CustomMirrorPrefix = "";
            clone.WebDavUrl = "";
            clone.WebDavRemoteDir = "";
            clone.WebDavUsername = "";
            clone.WebDavPasswordEncrypted = "";
            clone.WebDavAllowInsecureCert = false;
            clone.PetPosX = -1;
            clone.PetPosY = -1;
            SanitizePortableFields(clone);
            return clone;
        }

        public static void ApplyPortableStateToTarget(InstalledState target, InstalledState portable)
        {
            if (target == null || portable == null) return;

            target.MirrorMode = string.IsNullOrEmpty(portable.MirrorMode) ? "auto" : portable.MirrorMode;
            target.CustomMirrorPrefix = portable.CustomMirrorPrefix ?? "";
            target.AutoUpdateWeekly = portable.AutoUpdateWeekly;
            target.AutoUpdateDictsAndModel = portable.AutoUpdateDictsAndModel;
            target.AutoUpdateSuiteSilent = portable.AutoUpdateSuiteSilent;
            target.AutoUpdateFreq = portable.AutoUpdateFreq;
            target.AutoUpdateDayOfWeek = portable.AutoUpdateDayOfWeek;
            target.AutoUpdateDayOfMonth = portable.AutoUpdateDayOfMonth;
            target.AutoUpdateTime = portable.AutoUpdateTime;
            target.AutoSyncFreq = portable.AutoSyncFreq;
            target.AutoSyncIntervalHours = portable.AutoSyncIntervalHours;
            target.AutoSyncDayOfWeek = portable.AutoSyncDayOfWeek;
            if (!string.IsNullOrWhiteSpace(portable.AutoSyncTime)) target.AutoSyncTime = portable.AutoSyncTime;

            target.EnginePipelineMode = portable.EnginePipelineMode;
            target.DictScale = portable.DictScale;
            target.GrammarEnabled = portable.GrammarEnabled;
            target.CollocationMaxLength = portable.CollocationMaxLength;
            target.MaxHomophones = portable.MaxHomophones;
            target.MaxHomographs = portable.MaxHomographs;
            target.ContextualSuggestions = portable.ContextualSuggestions;
            target.RadicalLookupEnabled = portable.RadicalLookupEnabled;
            target.TraditionalizeEnabled = portable.TraditionalizeEnabled;
            target.DisableSuperAbbrev = portable.DisableSuperAbbrev;
            target.WordCompletionEnabled = portable.WordCompletionEnabled;
            target.SpellingTypoTolerance = portable.SpellingTypoTolerance;
            target.WarmupCache = portable.WarmupCache;
            target.HighPriorityServer = portable.HighPriorityServer;
            target.SlimFontChain = portable.SlimFontChain;

            target.ThemePreset = portable.ThemePreset;
            target.LabelFormatStyle = portable.LabelFormatStyle;
            target.HoverType = portable.HoverType;
            target.PaddingPreset = portable.PaddingPreset;
            target.PageSize = portable.PageSize;
            target.FontPoint = portable.FontPoint;
            target.CornerRadius = portable.CornerRadius;
            target.ShadowRadius = portable.ShadowRadius;
            target.HorizontalLayout = portable.HorizontalLayout;
            target.InlinePreedit = portable.InlinePreedit;
            target.EmojiEnabled = portable.EmojiEnabled;
            target.UiThemeMode = portable.UiThemeMode;

            target.ShiftLeftAction = portable.ShiftLeftAction;
            target.ShiftRightAction = portable.ShiftRightAction;
            target.CapsLockAction = portable.CapsLockAction;
            target.HotkeyDeleteCandidate = portable.HotkeyDeleteCandidate;
            target.HotkeyPagePreset = portable.HotkeyPagePreset;
            target.HotkeySelectCharPreset = portable.HotkeySelectCharPreset;
            target.HotkeyTraditionalize = portable.HotkeyTraditionalize;
            target.HotkeyAsciiPunct = portable.HotkeyAsciiPunct;
            target.HotkeyFullShape = portable.HotkeyFullShape;
            target.HotkeySwitcher = portable.HotkeySwitcher;
            target.HotkeyCompanionPopover = portable.HotkeyCompanionPopover;
            target.AsciiTipStyle = portable.AsciiTipStyle;
            target.AsciiTipDurationMs = portable.AsciiTipDurationMs;
            target.TerminalAsciiMode = portable.TerminalAsciiMode;
            target.EditorAsciiMode = portable.EditorAsciiMode;
            target.RemoteAsciiMode = portable.RemoteAsciiMode;
            target.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(portable.CustomAsciiApps);

            target.ToolDateEnabled = portable.ToolDateEnabled;
            target.ToolDateTrigger = portable.ToolDateTrigger;
            target.ToolTimeEnabled = portable.ToolTimeEnabled;
            target.ToolTimeTrigger = portable.ToolTimeTrigger;
            target.ToolWeekEnabled = portable.ToolWeekEnabled;
            target.ToolWeekTrigger = portable.ToolWeekTrigger;
            target.ToolLunarEnabled = portable.ToolLunarEnabled;
            target.ToolLunarTrigger = portable.ToolLunarTrigger;
            target.ToolNumberEnabled = portable.ToolNumberEnabled;
            target.ToolNumberTrigger = portable.ToolNumberTrigger;
            target.ToolCalcEnabled = portable.ToolCalcEnabled;
            target.ToolCalcTrigger = portable.ToolCalcTrigger;
            target.ToolUuidEnabled = portable.ToolUuidEnabled;
            target.ToolUuidTrigger = portable.ToolUuidTrigger;
            target.ToolUnicodeEnabled = portable.ToolUnicodeEnabled;
            target.ToolUnicodeTrigger = portable.ToolUnicodeTrigger;

            target.CompanionMode = portable.CompanionMode;
            target.PetSkin = portable.PetSkin;
            target.PetCostume = portable.PetCostume;
            target.PetIdleFreq = portable.PetIdleFreq;
            target.PetFestivalEggEnabled = portable.PetFestivalEggEnabled;
            target.PetUpdateNotifyEnabled = portable.PetUpdateNotifyEnabled;
            target.PetTypingSyncMode = InstalledState.SanitizePetTypingSyncMode(portable.PetTypingSyncMode);
            target.PetTypingShowChars = portable.PetTypingShowChars;
            target.CompanionAutoStart = portable.CompanionAutoStart;
            target.PetEdgeDock = portable.PetEdgeDock;
            target.PetSyncSkinColor = portable.PetSyncSkinColor;
            target.PetSizePx = portable.PetSizePx;
            target.RecentSymbols = InstalledState.NormalizeRecentSymbols(portable.RecentSymbols);

            SanitizePortableFields(target);
        }

        private static void SanitizePortableFields(InstalledState st)
        {
            if (st == null) return;
            st.ConfigSchemaVersion = 10;
            if (string.IsNullOrEmpty(st.MirrorMode)) st.MirrorMode = "auto";
            if (st.CustomMirrorPrefix == null) st.CustomMirrorPrefix = "";
            st.AutoUpdateFreq = InstalledState.SanitizeUpdateFreq(st.AutoUpdateFreq);
            st.AutoUpdateDayOfWeek = InstalledState.SanitizeDayOfWeek(st.AutoUpdateDayOfWeek);
            st.AutoUpdateDayOfMonth = InstalledState.SanitizeDayOfMonth(st.AutoUpdateDayOfMonth);
            st.AutoUpdateTime = InstalledState.SanitizeTimeHHmm(st.AutoUpdateTime, "12:30");
            st.AutoSyncFreq = InstalledState.SanitizeSyncFreq(st.AutoSyncFreq);
            st.AutoSyncIntervalHours = InstalledState.SanitizeSyncIntervalHours(st.AutoSyncIntervalHours);
            st.AutoSyncDayOfWeek = InstalledState.SanitizeDayOfWeek(st.AutoSyncDayOfWeek);
            st.AutoSyncTime = InstalledState.SanitizeTimeHHmm(st.AutoSyncTime, "21:00");
            st.EnginePipelineMode = InstalledState.SanitizeEnginePipelineMode(st.EnginePipelineMode);
            st.DictScale = InstalledState.SanitizeDictScale(st.DictScale);
            if (st.CollocationMaxLength < 2 || st.CollocationMaxLength > 8) st.CollocationMaxLength = 4;
            if (st.MaxHomophones < 1 || st.MaxHomophones > 10) st.MaxHomophones = 5;
            if (st.MaxHomographs < 1 || st.MaxHomographs > 10) st.MaxHomographs = 5;
            st.PerfProfile = st.DetectPerfProfile();
            st.PaddingPreset = InstalledState.SanitizePaddingPreset(st.PaddingPreset);
            st.ThemePreset = InstalledState.SanitizeThemePreset(st.ThemePreset);
            st.LabelFormatStyle = InstalledState.SanitizeLabelFormatStyle(st.LabelFormatStyle);
            st.HoverType = InstalledState.SanitizeHoverType(st.HoverType);
            if (st.PageSize < 3 || st.PageSize > 9) st.PageSize = 5;
            if (st.FontPoint < 10 || st.FontPoint > 24) st.FontPoint = 13;
            st.CornerRadius = Math.Max(0, Math.Min(16, st.CornerRadius));
            st.ShadowRadius = Math.Max(0, Math.Min(16, st.ShadowRadius));
            st.UiThemeMode = InstalledState.SanitizeUiThemeMode(st.UiThemeMode);
            st.ShiftLeftAction = InstalledState.SanitizeSwitchAction(st.ShiftLeftAction, "commit_code");
            st.ShiftRightAction = InstalledState.SanitizeSwitchAction(st.ShiftRightAction, "noop");
            st.CapsLockAction = InstalledState.SanitizeSwitchAction(st.CapsLockAction, "clear");
            st.NormalizeHotkeys();
            st.AsciiTipStyle = InstalledState.SanitizeAsciiTipStyle(st.AsciiTipStyle);
            st.AsciiTipDurationMs = InstalledState.SanitizeAsciiTipDurationMs(st.AsciiTipDurationMs);
            st.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(st.CustomAsciiApps);
            st.NormalizeQuickTools();
            st.CompanionMode = InstalledState.SanitizeCompanionMode(st.CompanionMode);
            st.PetSkin = InstalledState.SanitizePetSkin(st.PetSkin);
            st.PetCostume = InstalledState.SanitizePetCostume(st.PetCostume);
            st.PetIdleFreq = InstalledState.SanitizePetIdleFreq(st.PetIdleFreq);
            st.PetTypingSyncMode = InstalledState.SanitizePetTypingSyncMode(st.PetTypingSyncMode);
            st.PetSizePx = InstalledState.SanitizePetSizePx(st.PetSizePx);
            st.RecentSymbols = InstalledState.NormalizeRecentSymbols(st.RecentSymbols);
        }

        public static void ExportBackupZip(InstalledState state, string zipPath, Action<string> log, out ConfigBackupSummary summary)
        {
            if (string.IsNullOrWhiteSpace(zipPath))
            {
                throw new ArgumentException("备份路径不能为空。", "zipPath");
            }

            string dir = Path.GetDirectoryName(zipPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string createdUtc = DateTime.UtcNow.ToString("o");
            string machine = Environment.MachineName ?? "PC";
            int totalFiles = 0;
            int phraseCount = 0;
            int userDbCount = 0;
            int customYamlCount = 0;

            string tmpZip = zipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(tmpZip, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, false, Utf8NoBom))
                {
                    InstalledState portable = CreatePortableStateSnapshot(state);
                    WriteTextEntry(zip, "state_portable.json", JsonHelper.Serialize(portable));
                    totalFiles++;

                    string userDataDir = state != null ? state.UserDataDir : "";
                    if (!string.IsNullOrEmpty(userDataDir) && Directory.Exists(userDataDir))
                    {
                        string customPhrasePath = Path.Combine(userDataDir, "custom_phrase.txt");
                        if (File.Exists(customPhrasePath))
                        {
                            try
                            {
                                CustomPhraseDocument cpDoc = CustomPhraseStore.Load(userDataDir);
                                phraseCount = (cpDoc != null && cpDoc.Entries != null) ? cpDoc.Entries.Count : 0;
                            }
                            catch
                            {
                                phraseCount = 0;
                            }
                            if (AddFileEntryShared(zip, customPhrasePath, "userdata/custom_phrase.txt", log))
                            {
                                totalFiles++;
                            }
                        }

                        string userYamlPath = Path.Combine(userDataDir, "user.yaml");
                        if (File.Exists(userYamlPath))
                        {
                            if (AddFileEntryShared(zip, userYamlPath, "userdata/user.yaml", log))
                            {
                                totalFiles++;
                            }
                        }

                        string[] yamlFiles = Directory.GetFiles(userDataDir, "*.custom.yaml", SearchOption.TopDirectoryOnly);
                        for (int i = 0; i < yamlFiles.Length; i++)
                        {
                            string yf = yamlFiles[i];
                            string entryName = "userdata/" + Path.GetFileName(yf);
                            if (AddFileEntryShared(zip, yf, entryName, log))
                            {
                                customYamlCount++;
                                totalFiles++;
                            }
                        }

                        string[] userDbDirs = Directory.GetDirectories(userDataDir, "*.userdb", SearchOption.TopDirectoryOnly);
                        for (int d = 0; d < userDbDirs.Length; d++)
                        {
                            string dbDir = userDbDirs[d];
                            string dbName = Path.GetFileName(dbDir);
                            if (string.IsNullOrEmpty(dbName)) continue;
                            userDbCount++;
                            string prefix = Path.GetFullPath(dbDir).TrimEnd('\\', '/') + "\\";
                            string[] dbFiles = Directory.GetFiles(dbDir, "*", SearchOption.AllDirectories);
                            for (int k = 0; k < dbFiles.Length; k++)
                            {
                                string f = dbFiles[k];
                                string fname = Path.GetFileName(f);
                                if (string.Equals(fname, "LOCK", StringComparison.OrdinalIgnoreCase)) continue;
                                string fullF = Path.GetFullPath(f);
                                string rel = fullF.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                                    ? fullF.Substring(prefix.Length)
                                    : fname;
                                rel = rel.Replace('\\', '/');
                                string entryName = "userdata/userdb/" + dbName + "/" + rel;
                                if (AddFileEntryShared(zip, f, entryName, log))
                                {
                                    totalFiles++;
                                }
                            }
                        }
                    }

                    var manifest = new ConfigBackupManifest
                    {
                        BackupFormatVersion = 1,
                        CreatedUtc = createdUtc,
                        SourceMachine = machine,
                        PhraseCount = phraseCount,
                        UserDbCount = userDbCount,
                        CustomYamlCount = customYamlCount
                    };
                    WriteTextEntry(zip, "manifest.json", JsonHelper.Serialize(manifest));
                    totalFiles++;
                }

                ReplaceFileAtomically(tmpZip, zipPath);
            }
            catch
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                throw;
            }

            summary = new ConfigBackupSummary
            {
                ZipPath = zipPath,
                CreatedUtc = createdUtc,
                SourceMachine = machine,
                TotalFiles = totalFiles,
                PhraseCount = phraseCount,
                UserDbCount = userDbCount,
                CustomYamlCount = customYamlCount
            };
        }

        public static ConfigBackupSummary InspectBackupZip(string zipPath)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            {
                throw new InvalidDataException("未找到指定的配置备份文件。");
            }

            using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read, false, Utf8NoBom))
            {
                ZipArchiveEntry stateEntry = null;
                ZipArchiveEntry manifestEntry = null;
                var userDbDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int yamlCount = 0;
                int fileCount = 0;
                long totalDeclaredBytes = 0;

                for (int i = 0; i < zip.Entries.Count; i++)
                {
                    ZipArchiveEntry e = zip.Entries[i];
                    string name = e.FullName ?? "";
                    if (name.EndsWith("/", StringComparison.Ordinal) || name.EndsWith("\\", StringComparison.Ordinal))
                    {
                        string trimmed = name.TrimEnd('/', '\\');
                        if (trimmed.Length > 0 && !IsSafeRelativeZipEntry(trimmed))
                        {
                            throw new InvalidDataException("备份压缩包包含不安全的目录路径：" + name);
                        }
                        continue;
                    }
                    if (!IsSafeRelativeZipEntry(name))
                    {
                        throw new InvalidDataException("备份压缩包包含非法路径条目：" + name);
                    }
                    fileCount++;
                    if (fileCount > MaxBackupEntries)
                    {
                        throw new InvalidDataException("备份压缩包文件数量超出安全上限 (" + MaxBackupEntries + ")，已拒绝导入。");
                    }
                    long declaredLen = e.Length;
                    if (declaredLen < 0 || declaredLen > MaxTotalUncompressedBytes || (totalDeclaredBytes + declaredLen) > MaxTotalUncompressedBytes)
                    {
                        throw new InvalidDataException("备份压缩包解压体积超出 128 MB 安全上限，已拒绝导入。");
                    }
                    totalDeclaredBytes += declaredLen;

                    string norm = name.Replace('\\', '/');
                    if (string.Equals(norm, "state_portable.json", StringComparison.OrdinalIgnoreCase))
                    {
                        stateEntry = e;
                    }
                    else if (string.Equals(norm, "manifest.json", StringComparison.OrdinalIgnoreCase))
                    {
                        manifestEntry = e;
                    }
                    else if (norm.StartsWith("userdata/userdb/", StringComparison.OrdinalIgnoreCase))
                    {
                        string rest = norm.Substring("userdata/userdb/".Length);
                        int slash = rest.IndexOf('/');
                        if (slash > 0)
                        {
                            userDbDirs.Add(rest.Substring(0, slash));
                        }
                    }
                    else if (norm.StartsWith("userdata/", StringComparison.OrdinalIgnoreCase) &&
                             norm.EndsWith(".custom.yaml", StringComparison.OrdinalIgnoreCase))
                    {
                        yamlCount++;
                    }
                }

                if (stateEntry == null)
                {
                    throw new InvalidDataException("备份文件中缺少核心配置文件 state_portable.json，无法恢复。");
                }

                InstalledState parsedState = null;
                try
                {
                    string json = ReadTextEntry(stateEntry);
                    parsedState = JsonHelper.Deserialize<InstalledState>(json);
                }
                catch
                {
                    parsedState = null;
                }
                if (parsedState == null)
                {
                    throw new InvalidDataException("备份中的 state_portable.json 已损坏或格式不受支持。");
                }

                ConfigBackupManifest manifest = null;
                if (manifestEntry != null)
                {
                    try
                    {
                        manifest = JsonHelper.Deserialize<ConfigBackupManifest>(ReadTextEntry(manifestEntry));
                    }
                    catch
                    {
                        manifest = null;
                    }
                }

                return new ConfigBackupSummary
                {
                    ZipPath = zipPath,
                    CreatedUtc = manifest != null ? (manifest.CreatedUtc ?? "") : "",
                    SourceMachine = manifest != null ? (manifest.SourceMachine ?? "") : "",
                    TotalFiles = fileCount,
                    PhraseCount = manifest != null ? manifest.PhraseCount : 0,
                    UserDbCount = manifest != null ? manifest.UserDbCount : userDbDirs.Count,
                    CustomYamlCount = manifest != null ? manifest.CustomYamlCount : yamlCount
                };
            }
        }

        public static void ImportBackupZip(string zipPath, InstalledState targetState, Action<string> log, out ConfigBackupSummary summary)
        {
            if (targetState == null)
            {
                throw new ArgumentNullException("targetState");
            }
            summary = InspectBackupZip(zipPath);

            string userDataDir = targetState.UserDataDir;
            if (string.IsNullOrWhiteSpace(userDataDir))
            {
                throw new InvalidOperationException("目标 UserDataDir 未初始化，无法恢复备份。");
            }
            Directory.CreateDirectory(userDataDir);
            string normalizedRoot = Path.GetFullPath(userDataDir).TrimEnd('\\', '/') + "\\";
            string stageDir = Path.Combine(userDataDir, ".restore-stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stageDir);

            int restoredDbFiles = 0;
            bool restoredPhrase = false;
            var stagedDbDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stagedTopFiles = new List<string>();
            InstalledState portable = null;
            long totalStreamed = 0;
            int seenFiles = 0;

            try
            {
                using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Read, false, Utf8NoBom))
                {
                    ZipArchiveEntry stateEntry = GetEntryIgnoreCase(zip, "state_portable.json");
                    if (stateEntry == null)
                    {
                        throw new InvalidDataException("备份文件中缺少核心配置文件 state_portable.json。");
                    }
                    portable = JsonHelper.Deserialize<InstalledState>(ReadTextEntryBounded(stateEntry, MaxTotalUncompressedBytes));
                    if (portable == null)
                    {
                        throw new InvalidDataException("备份中的 state_portable.json 格式无效。");
                    }

                    for (int i = 0; i < zip.Entries.Count; i++)
                    {
                        ZipArchiveEntry e = zip.Entries[i];
                        string norm = (e.FullName ?? "").Replace('\\', '/');
                        if (norm.EndsWith("/", StringComparison.Ordinal)) continue;
                        if (!IsSafeRelativeZipEntry(norm)) continue;

                        seenFiles++;
                        if (seenFiles > MaxBackupEntries)
                        {
                            throw new InvalidDataException("备份压缩包文件数量超出安全上限。");
                        }

                        if (string.Equals(norm, "userdata/custom_phrase.txt", StringComparison.OrdinalIgnoreCase))
                        {
                            totalStreamed += ExtractEntryBounded(e, Path.Combine(stageDir, "custom_phrase.txt"), MaxTotalUncompressedBytes - totalStreamed);
                            stagedTopFiles.Add("custom_phrase.txt");
                            restoredPhrase = true;
                        }
                        else if (string.Equals(norm, "userdata/user.yaml", StringComparison.OrdinalIgnoreCase))
                        {
                            totalStreamed += ExtractEntryBounded(e, Path.Combine(stageDir, "user.yaml"), MaxTotalUncompressedBytes - totalStreamed);
                            stagedTopFiles.Add("user.yaml");
                        }
                        else if (norm.StartsWith("userdata/userdb/", StringComparison.OrdinalIgnoreCase))
                        {
                            string rel = norm.Substring("userdata/userdb/".Length);
                            string[] parts = rel.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length < 2) continue;
                            string dbDirName = parts[0];
                            if (!dbDirName.EndsWith(".userdb", StringComparison.OrdinalIgnoreCase)) continue;
                            string fileName = parts[parts.Length - 1];
                            if (string.Equals(fileName, "LOCK", StringComparison.OrdinalIgnoreCase)) continue;

                            string stageDbTarget = Path.Combine(stageDir, "userdb", rel.Replace('/', Path.DirectorySeparatorChar));
                            totalStreamed += ExtractEntryBounded(e, stageDbTarget, MaxTotalUncompressedBytes - totalStreamed);
                            stagedDbDirs.Add(dbDirName);
                            restoredDbFiles++;
                        }
                        else if (norm.StartsWith("userdata/", StringComparison.OrdinalIgnoreCase) &&
                                 norm.IndexOf('/', "userdata/".Length) < 0 &&
                                 norm.EndsWith(".custom.yaml", StringComparison.OrdinalIgnoreCase))
                        {
                            string yamlName = norm.Substring("userdata/".Length);
                            if (!IsManagedCustomYaml(yamlName))
                            {
                                totalStreamed += ExtractEntryBounded(e, Path.Combine(stageDir, yamlName), MaxTotalUncompressedBytes - totalStreamed);
                                stagedTopFiles.Add(yamlName);
                            }
                        }
                    }
                }

                // All entries extracted & validated safely within stageDir: commit atomically
                for (int i = 0; i < stagedTopFiles.Count; i++)
                {
                    string fname = stagedTopFiles[i];
                    string src = Path.Combine(stageDir, fname);
                    string dest = Path.GetFullPath(Path.Combine(userDataDir, fname));
                    if (!dest.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("检测到越界写入路径，已中止恢复：" + fname);
                    }
                    MoveOrReplaceFile(src, dest);
                }

                string[] existingDbs = Directory.GetDirectories(userDataDir, "*.userdb", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < existingDbs.Length; i++)
                {
                    string oldDb = Path.GetFullPath(existingDbs[i]);
                    if (oldDb.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(oldDb))
                    {
                        Directory.Delete(oldDb, true);
                    }
                }

                foreach (string dbName in stagedDbDirs)
                {
                    string stagedDbDir = Path.Combine(stageDir, "userdb", dbName);
                    string destDbDir = Path.GetFullPath(Path.Combine(userDataDir, dbName));
                    if (!destDbDir.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("检测到越界词库目录，已中止恢复：" + dbName);
                    }
                    if (Directory.Exists(destDbDir))
                    {
                        Directory.Delete(destDbDir, true);
                    }
                    Directory.Move(stagedDbDir, destDbDir);
                }

                if (restoredPhrase)
                {
                    try
                    {
                        CustomPhraseDocument cpDoc = CustomPhraseStore.Load(userDataDir);
                        if (cpDoc != null && cpDoc.Entries != null)
                        {
                            summary.PhraseCount = cpDoc.Entries.Count;
                        }
                    }
                    catch { }
                }

                ApplyPortableStateToTarget(targetState, portable);
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }

            summary.RestoredUserDbFiles = restoredDbFiles;
            summary.RestoredCustomPhrase = restoredPhrase;
            if (log != null)
            {
                log(string.Format("已从配置备份恢复偏好设置、短语({0})及 {1} 个用户词库文件。",
                    restoredPhrase ? summary.PhraseCount.ToString() + " 条" : "未包含",
                    restoredDbFiles));
            }
        }

        private static bool IsManagedCustomYaml(string fileName)
        {
            return string.Equals(fileName, "default.custom.yaml", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "rime_ice.custom.yaml", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "weasel.custom.yaml", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSafeRelativeZipEntry(string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName)) return false;
            if (entryName.StartsWith("/", StringComparison.Ordinal) ||
                entryName.StartsWith("\\", StringComparison.Ordinal))
            {
                return false;
            }
            if (entryName.IndexOf(':') >= 0 || entryName.IndexOf('\0') >= 0) return false;

            string[] segs = entryName.Replace('\\', '/').Split('/');
            if (segs.Length == 0) return false;
            char[] badChars = Path.GetInvalidFileNameChars();
            for (int i = 0; i < segs.Length; i++)
            {
                string s = segs[i];
                if (string.IsNullOrEmpty(s) || s == "." || s == "..") return false;
                if (s.IndexOfAny(badChars) >= 0) return false;
            }
            return true;
        }

        private static ZipArchiveEntry GetEntryIgnoreCase(ZipArchive zip, string targetName)
        {
            for (int i = 0; i < zip.Entries.Count; i++)
            {
                ZipArchiveEntry e = zip.Entries[i];
                string norm = (e.FullName ?? "").Replace('\\', '/');
                if (string.Equals(norm, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return e;
                }
            }
            return null;
        }

        private static void WriteTextEntry(ZipArchive zip, string entryName, string text)
        {
            ZipArchiveEntry e = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream s = e.Open())
            {
                byte[] bytes = Utf8NoBom.GetBytes(text ?? "");
                s.Write(bytes, 0, bytes.Length);
            }
        }

        private static string ReadTextEntry(ZipArchiveEntry entry)
        {
            return ReadTextEntryBounded(entry, MaxTotalUncompressedBytes);
        }

        private static string ReadTextEntryBounded(ZipArchiveEntry entry, long maxBytes)
        {
            using (Stream s = entry.Open())
            using (var ms = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                int n;
                long total = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > maxBytes)
                    {
                        throw new InvalidDataException("备份条目解压体积超出安全上限，已中止读取。");
                    }
                    ms.Write(buf, 0, n);
                }
                return Encoding.UTF8.GetString(ms.ToArray()).TrimStart('\uFEFF');
            }
        }

        private static long ExtractEntryBounded(ZipArchiveEntry entry, string destPath, long remainingBudget)
        {
            string parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }
            long written = 0;
            byte[] buf = new byte[65536];
            using (Stream src = entry.Open())
            using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    written += n;
                    if (written > remainingBudget)
                    {
                        throw new InvalidDataException("备份压缩包实际解压体积超出 128 MB 安全上限，已中止恢复。");
                    }
                    fs.Write(buf, 0, n);
                }
            }
            return written;
        }

        private static void MoveOrReplaceFile(string srcPath, string destPath)
        {
            string parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }
            ReplaceFileAtomically(srcPath, destPath);
        }

        private static bool AddFileEntryShared(ZipArchive zip, string srcPath, string entryName, Action<string> log)
        {
            try
            {
                byte[] data;
                using (var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var ms = new MemoryStream())
                {
                    fs.CopyTo(ms);
                    data = ms.ToArray();
                }
                ZipArchiveEntry e = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                using (Stream outS = e.Open())
                {
                    outS.Write(data, 0, data.Length);
                }
                return true;
            }
            catch (IOException ex)
            {
                if (log != null) log("备份跳过锁定文件 " + Path.GetFileName(srcPath) + ": " + ex.Message);
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                if (log != null) log("备份跳过受限文件 " + Path.GetFileName(srcPath) + ": " + ex.Message);
                return false;
            }
        }

        private static void ReplaceFileAtomically(string tmpPath, string destPath)
        {
            if (File.Exists(destPath))
            {
                try
                {
                    File.Replace(tmpPath, destPath, null);
                    return;
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
                File.Copy(tmpPath, destPath, true);
                try { File.Delete(tmpPath); } catch { }
            }
            else
            {
                File.Move(tmpPath, destPath);
            }
        }
    }
}
