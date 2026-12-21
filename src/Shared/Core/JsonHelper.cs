using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace RimeWeaselSuite
{
    public static class JsonHelper
    {
        private const string StateIoMutexName = @"Local\RimeWeaselSuiteStateIoLock";

        private static T WithStateIoLock<T>(Func<T> action)
        {
            Mutex mtx = null;
            bool acquired = false;
            try
            {
                try
                {
                    mtx = new Mutex(false, StateIoMutexName);
                    try
                    {
                        acquired = mtx.WaitOne(1500, false);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    acquired = false;
                }
                return action();
            }
            finally
            {
                if (acquired && mtx != null)
                {
                    try { mtx.ReleaseMutex(); } catch { }
                }
                if (mtx != null)
                {
                    try { mtx.Dispose(); } catch { }
                }
            }
        }
        private static JavaScriptSerializer CreateSerializer()
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = 64 * 1024 * 1024;
            return js;
        }

        public static string Serialize<T>(T obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static T Deserialize<T>(string json)
        {
            return CreateSerializer().Deserialize<T>(json);
        }

        public static Dictionary<string, object> DeserializeObject(string json)
        {
            return CreateSerializer().Deserialize<Dictionary<string, object>>(json);
        }

        public static InstalledState LoadState(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return WithStateIoLock(delegate
            {
                InstalledState direct = TryLoadStateFile(path);
                if (direct != null) return direct;
                string bakPath = path + ".bak";
                return TryLoadStateFile(bakPath);
            });
        }

        private static InstalledState TryLoadStateFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return null;
                InstalledState state = Deserialize<InstalledState>(json);
                if (state != null)
                {
                    int rawDiskSchema = state.ConfigSchemaVersion;
                    bool hasAppliedField = json.IndexOf("\"AppliedConfigSchemaVersion\"", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (state.ConfigSchemaVersion < 2)
                    {
                        state.ConfigSchemaVersion = 2;
                        state.HorizontalLayout = true;
                        state.CornerRadius = 8;
                        state.ShiftLeftAction = "commit_code";
                        state.ShiftRightAction = "noop";
                        state.CapsLockAction = "clear";
                        state.ApplyPerfProfile("smooth");
                    }
                    if (state.ConfigSchemaVersion < 3)
                    {
                        state.ConfigSchemaVersion = 3;
                        if (string.IsNullOrWhiteSpace(state.SyncMode))
                        {
                            state.SyncMode = !string.IsNullOrWhiteSpace(state.SyncDir) ? "folder" : "local";
                        }
                        if (string.IsNullOrWhiteSpace(state.AutoSyncTime))
                        {
                            state.AutoSyncTime = "21:00";
                        }
                        if (string.IsNullOrWhiteSpace(state.WebDavPreset))
                        {
                            state.WebDavPreset = "nutstore";
                        }
                        if (state.WebDavRemoteDir == null)
                        {
                            state.WebDavRemoteDir = "RimeSync";
                        }
                    }
                    if (state.ConfigSchemaVersion < 4)
                    {
                        state.ConfigSchemaVersion = 4;
                        state.SlimFontChain = true;
                        state.TerminalAsciiMode = false;
                        state.DisableSuperAbbrev = false;
                        if (!state.GrammarEnabled)
                        {
                            state.EnginePipelineMode = "cpp";
                            state.DictScale = "slim";
                            state.RadicalLookupEnabled = false;
                            state.TraditionalizeEnabled = false;
                        }
                        else if (state.CollocationMaxLength == 3 && state.MaxHomophones == 3 &&
                                 state.MaxHomographs == 3 && !state.ContextualSuggestions)
                        {
                            state.EnginePipelineMode = "cpp";
                            state.DictScale = "slim";
                            state.CollocationMaxLength = 4;
                            state.MaxHomophones = 5;
                            state.MaxHomographs = 5;
                            state.RadicalLookupEnabled = false;
                            state.TraditionalizeEnabled = false;
                        }
                        else
                        {
                            state.EnginePipelineMode = "fast";
                            state.DictScale = "full";
                            state.RadicalLookupEnabled = true;
                            state.TraditionalizeEnabled = true;
                        }
                    }
                    if (state.ConfigSchemaVersion < 5)
                    {
                        state.ConfigSchemaVersion = 5;
                        state.ResetQuickToolsToDefault();
                        if (state.CustomAsciiApps == null) state.CustomAsciiApps = new List<string>();
                    }
                    if (state.ConfigSchemaVersion < 6)
                    {
                        state.ConfigSchemaVersion = 6;
                        if (string.IsNullOrWhiteSpace(state.LabelFormatStyle))
                        {
                            string pNorm = InstalledState.SanitizeThemePreset(state.ThemePreset);
                            state.LabelFormatStyle = (pNorm == "apple_sequoia" || pNorm == "apple_glass" || pNorm == "apple_graphite" ||
                                                      pNorm == "peach_blossom" || pNorm == "lilac_mist")
                                ? "nodot"
                                : "dot";
                        }
                        if (string.IsNullOrWhiteSpace(state.HoverType))
                        {
                            string pNorm = InstalledState.SanitizeThemePreset(state.ThemePreset);
                            state.HoverType = (pNorm == "apple_graphite") ? "hilite" : "semi_hilite";
                        }
                    }
                    if (state.ConfigSchemaVersion < 7)
                    {
                        state.ConfigSchemaVersion = 7;
                        if (string.IsNullOrWhiteSpace(state.CompanionMode)) state.CompanionMode = "tray";
                        if (string.IsNullOrWhiteSpace(state.PetSkin)) state.PetSkin = "3a";
                        state.CompanionAutoStart = true;
                        if (state.PetPosX == 0 && state.PetPosY == 0)
                        {
                            state.PetPosX = -1;
                            state.PetPosY = -1;
                        }
                        if (state.RecentSymbols == null || state.RecentSymbols.Count == 0)
                        {
                            state.RecentSymbols = InstalledState.NormalizeRecentSymbols(null);
                        }
                    }
                    if (state.ConfigSchemaVersion < 8)
                    {
                        state.ConfigSchemaVersion = 8;
                        string pPipe = InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode);
                        string pScale = InstalledState.SanitizeDictScale(state.DictScale);
                        bool wasLegacySmooth = (pPipe == "fast" && pScale == "full" &&
                            state.GrammarEnabled && state.CollocationMaxLength == 4 &&
                            state.MaxHomophones == 5 && state.MaxHomographs == 5 &&
                            state.ContextualSuggestions && state.RadicalLookupEnabled &&
                            state.TraditionalizeEnabled && !state.DisableSuperAbbrev &&
                            state.WarmupCache && state.HighPriorityServer);
                        bool wasLegacyAccuracy = (pPipe == "fast" && pScale == "full" &&
                            state.GrammarEnabled && state.CollocationMaxLength == 5 &&
                            state.MaxHomophones == 7 && state.MaxHomographs == 7 &&
                            state.ContextualSuggestions && state.RadicalLookupEnabled &&
                            state.TraditionalizeEnabled && !state.DisableSuperAbbrev &&
                            state.WarmupCache && state.HighPriorityServer);
                        if (wasLegacySmooth || wasLegacyAccuracy)
                        {
                            state.ContextualSuggestions = false;
                        }
                    }
                    if (state.ConfigSchemaVersion < 9)
                    {
                        state.ConfigSchemaVersion = 9;
                        state.WordCompletionEnabled = false;
                        string pPipe = InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode);
                        string pScale = InstalledState.SanitizeDictScale(state.DictScale);
                        bool wasLegacyExtreme = (pPipe == "cpp" && pScale == "slim" &&
                            (!state.GrammarEnabled || (state.CollocationMaxLength == 4 && state.MaxHomophones == 5 && state.MaxHomographs == 5)) &&
                            !state.ContextualSuggestions && !state.RadicalLookupEnabled &&
                            !state.TraditionalizeEnabled && !state.DisableSuperAbbrev &&
                            state.WarmupCache && state.HighPriorityServer);
                        if (wasLegacyExtreme)
                        {
                            state.DisableSuperAbbrev = true;
                            state.SpellingTypoTolerance = false;
                        }
                        else
                        {
                            state.SpellingTypoTolerance = true;
                        }
                    }
                    if (state.ConfigSchemaVersion < 10)
                    {
                        state.ConfigSchemaVersion = 10;
                        state.ResetHotkeysToDefault();
                        state.PetUpdateNotifyEnabled = true;
                    }
                    if (!hasAppliedField)
                    {
                        state.AppliedConfigSchemaVersion = rawDiskSchema;
                    }
                    state.CompanionMode = InstalledState.SanitizeCompanionMode(state.CompanionMode);
                    state.PetSkin = InstalledState.SanitizePetSkin(state.PetSkin);
                    state.PetCostume = InstalledState.SanitizePetCostume(state.PetCostume);
                    state.PetIdleFreq = InstalledState.SanitizePetIdleFreq(state.PetIdleFreq);
                    if (json.IndexOf("\"PetSyncSkinColor\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.PetSyncSkinColor = true;
                    }
                    if (json.IndexOf("\"PetFestivalEggEnabled\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.PetFestivalEggEnabled = true;
                    }
                    if (json.IndexOf("\"PetUpdateNotifyEnabled\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.PetUpdateNotifyEnabled = true;
                    }
                    if (json.IndexOf("\"AutoUpdateDictsAndModel\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.AutoUpdateDictsAndModel = true;
                    }
                    if (json.IndexOf("\"AutoUpdateSuiteSilent\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.AutoUpdateSuiteSilent = true;
                    }
                    if (json.IndexOf("\"PetTypingShowChars\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.PetTypingShowChars = true;
                    }
                    state.PetTypingSyncMode = InstalledState.SanitizePetTypingSyncMode(state.PetTypingSyncMode);
                    if (json.IndexOf("\"HotkeyDeleteCandidate\"", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        state.ResetHotkeysToDefault();
                    }
                    state.NormalizeHotkeys();
                    if (state.PendingSuiteUpdateVersion == null) state.PendingSuiteUpdateVersion = "";
                    if (state.PendingWeaselUpdateVersion == null) state.PendingWeaselUpdateVersion = "";
                    if (state.DismissedSuiteUpdateVersion == null) state.DismissedSuiteUpdateVersion = "";
                    if (state.DismissedWeaselUpdateVersion == null) state.DismissedWeaselUpdateVersion = "";
                    if (state.LastQuietUpdateCheckUtc == null) state.LastQuietUpdateCheckUtc = "";
                    state.PetSizePx = InstalledState.SanitizePetSizePx(state.PetSizePx);
                    state.RecentSymbols = InstalledState.NormalizeRecentSymbols(state.RecentSymbols);
                    state.CustomAsciiApps = InstalledState.NormalizeCustomAsciiApps(state.CustomAsciiApps);
                    state.NormalizeQuickTools();
                    if (state.PageSize < 3 || state.PageSize > 9) state.PageSize = 5;
                    if (state.FontPoint < 10 || state.FontPoint > 24) state.FontPoint = 13;
                    state.CornerRadius = Math.Max(0, Math.Min(16, state.CornerRadius));
                    state.ShadowRadius = Math.Max(0, Math.Min(16, state.ShadowRadius));
                    if (state.CollocationMaxLength < 2 || state.CollocationMaxLength > 8) state.CollocationMaxLength = 4;
                    if (state.MaxHomophones < 1 || state.MaxHomophones > 10) state.MaxHomophones = 5;
                    if (state.MaxHomographs < 1 || state.MaxHomographs > 10) state.MaxHomographs = 5;
                    state.ShiftLeftAction = InstalledState.SanitizeSwitchAction(state.ShiftLeftAction, "commit_code");
                    state.ShiftRightAction = InstalledState.SanitizeSwitchAction(state.ShiftRightAction, "noop");
                    state.CapsLockAction = InstalledState.SanitizeSwitchAction(state.CapsLockAction, "clear");
                    state.PaddingPreset = InstalledState.SanitizePaddingPreset(state.PaddingPreset);
                    state.EnginePipelineMode = InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode);
                    state.DictScale = InstalledState.SanitizeDictScale(state.DictScale);
                    state.PerfProfile = state.DetectPerfProfile();
                    state.ThemePreset = InstalledState.SanitizeThemePreset(state.ThemePreset);
                    state.LabelFormatStyle = InstalledState.SanitizeLabelFormatStyle(state.LabelFormatStyle);
                    state.HoverType = InstalledState.SanitizeHoverType(state.HoverType);
                    if (string.IsNullOrEmpty(state.MirrorMode)) state.MirrorMode = "auto";
                    if (string.IsNullOrEmpty(state.InstallationId))
                        state.InstallationId = InstalledState.MakeSafeInstallationId(Environment.MachineName);
                    state.SyncMode = InstalledState.SanitizeSyncMode(state.SyncMode, state.SyncDir);
                    state.AutoUpdateFreq = InstalledState.SanitizeUpdateFreq(state.AutoUpdateFreq);
                    state.AutoUpdateDayOfWeek = InstalledState.SanitizeDayOfWeek(state.AutoUpdateDayOfWeek);
                    state.AutoUpdateDayOfMonth = InstalledState.SanitizeDayOfMonth(state.AutoUpdateDayOfMonth);
                    state.AutoUpdateTime = InstalledState.SanitizeTimeHHmm(state.AutoUpdateTime, "12:30");
                    state.AutoSyncFreq = InstalledState.SanitizeSyncFreq(state.AutoSyncFreq);
                    state.AutoSyncIntervalHours = InstalledState.SanitizeSyncIntervalHours(state.AutoSyncIntervalHours);
                    state.AutoSyncDayOfWeek = InstalledState.SanitizeDayOfWeek(state.AutoSyncDayOfWeek);
                    state.AutoSyncTime = InstalledState.SanitizeTimeHHmm(state.AutoSyncTime, "21:00");
                    state.WebDavPreset = InstalledState.SanitizeWebDavPreset(state.WebDavPreset);
                    state.UiThemeMode = InstalledState.SanitizeUiThemeMode(state.UiThemeMode);
                    state.AsciiTipStyle = InstalledState.SanitizeAsciiTipStyle(state.AsciiTipStyle);
                    state.AsciiTipDurationMs = InstalledState.SanitizeAsciiTipDurationMs(state.AsciiTipDurationMs);
                    if (state.SyncDir == null) state.SyncDir = "";
                    if (state.WebDavUrl == null) state.WebDavUrl = "";
                    if (state.WebDavRemoteDir == null) state.WebDavRemoteDir = "";
                    if (state.WebDavUsername == null) state.WebDavUsername = "";
                    if (state.WebDavPasswordEncrypted == null) state.WebDavPasswordEncrypted = "";
                }
                return state;
            }
            catch
            {
                return null;
            }
        }

        public static void MergeCompanionRuntimeFromDisk(
            InstalledState target,
            InstalledState disk,
            bool preservePetPosition,
            bool preserveCompanionSettings)
        {
            if (target == null || disk == null) return;
            target.RecentSymbols = InstalledState.NormalizeRecentSymbols(disk.RecentSymbols);
            if (disk.PetGestureHintShown) target.PetGestureHintShown = true;
            if (preservePetPosition)
            {
                target.PetPosX = disk.PetPosX;
                target.PetPosY = disk.PetPosY;
            }
            if (preserveCompanionSettings)
            {
                target.CompanionMode = InstalledState.SanitizeCompanionMode(disk.CompanionMode);
                target.PetSkin = InstalledState.SanitizePetSkin(disk.PetSkin);
                target.PetCostume = InstalledState.SanitizePetCostume(disk.PetCostume);
                target.PetIdleFreq = InstalledState.SanitizePetIdleFreq(disk.PetIdleFreq);
                target.PetFestivalEggEnabled = disk.PetFestivalEggEnabled;
                if (disk.PetGestureHintShown) target.PetGestureHintShown = true;
                target.PetUpdateNotifyEnabled = disk.PetUpdateNotifyEnabled;
                target.PetTypingSyncMode = InstalledState.SanitizePetTypingSyncMode(disk.PetTypingSyncMode);
                target.PetTypingShowChars = disk.PetTypingShowChars;
                target.DismissedSuiteUpdateVersion = disk.DismissedSuiteUpdateVersion ?? "";
                target.DismissedWeaselUpdateVersion = disk.DismissedWeaselUpdateVersion ?? "";
                target.PetSizePx = InstalledState.SanitizePetSizePx(disk.PetSizePx);
                target.PetEdgeDock = disk.PetEdgeDock;
                target.PetSyncSkinColor = disk.PetSyncSkinColor;
                target.CompanionAutoStart = disk.CompanionAutoStart;
            }
        }

        public static void SaveStatePreservingCompanion(string path, InstalledState state)
        {
            if (string.IsNullOrEmpty(path) || state == null) return;
            WithStateIoLock(delegate
            {
                InstalledState disk = TryLoadStateFile(path) ?? TryLoadStateFile(path + ".bak");
                if (disk != null)
                {
                    MergeCompanionRuntimeFromDisk(state, disk, true, true);
                }
                SaveStateCore(path, state);
                return 0;
            });
        }

        public static void SaveState(string path, InstalledState state)
        {
            WithStateIoLock(delegate
            {
                SaveStateCore(path, state);
                return 0;
            });
        }

        private static void SaveStateCore(string path, InstalledState state)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string bakPath = path + ".bak";
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, Serialize(state), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, bakPath, true);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        try { File.Copy(path, bakPath, true); } catch { }
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                    catch (IOException)
                    {
                        try { File.Copy(path, bakPath, true); } catch { }
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}
