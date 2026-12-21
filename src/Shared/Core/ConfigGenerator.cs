// Generates Rime/Weasel custom YAML configs, slim dictionary filters, installation.yaml, and validation checks.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Text;

namespace RimeWeaselSuite
{
    public static partial class ConfigGenerator
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static bool ReconcileGrammarStateWithDisk(InstalledState state)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir)) return false;
            bool changed = false;
            bool installed = SystemIntegration.IsGrammarModelInstalled(state.UserDataDir);
            if (!installed)
            {
                if (state.GrammarEnabled || state.GramSize > 0 || !string.IsNullOrEmpty(state.GramUpdatedAt))
                {
                    state.GrammarEnabled = false;
                    state.GramSize = 0;
                    state.GramUpdatedAt = "";
                    changed = true;
                }
                if (string.Equals(state.PerfProfile, "accuracy", StringComparison.OrdinalIgnoreCase))
                {
                    state.CollocationMaxLength = 4;
                    state.MaxHomophones = 5;
                    state.MaxHomographs = 5;
                    changed = true;
                }
                string detected = state.DetectPerfProfile();
                if (!string.Equals(state.PerfProfile, detected, StringComparison.OrdinalIgnoreCase))
                {
                    state.PerfProfile = detected;
                    changed = true;
                }
            }
            else if (state.GramSize <= 0)
            {
                long sz = SystemIntegration.GetGrammarModelFileSize(state.UserDataDir);
                if (sz > 0)
                {
                    state.GramSize = sz;
                    changed = true;
                }
            }
            return changed;
        }

        public static void ApplyAllCustomConfigs(InstalledState state)
        {
            if (!Directory.Exists(state.UserDataDir))
            {
                Directory.CreateDirectory(state.UserDataDir);
            }
            if (InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode) == "fast")
            {
                EnsureSuiteLuaScripts(state.UserDataDir);
            }
            if (InstalledState.SanitizeDictScale(state.DictScale) == "slim")
            {
                EnsureSlimDictYaml(state.UserDataDir);
            }
            EnsureAsciiTipIcons(state.UserDataDir, state.ThemePreset, state.AsciiTipStyle);
            WriteDefaultCustomYaml(
                state.UserDataDir,
                state.PageSize,
                state.ShiftLeftAction,
                state.ShiftRightAction,
                state.CapsLockAction,
                state.HotkeySwitcher);
            WriteRimeIceCustomYaml(state);
            WriteWeaselCustomYaml(state);
            EnsureCustomPhraseTxt(state.UserDataDir);
            WriteInstallationYaml(state.UserDataDir, state.InstallationId, state.GetEffectiveSyncDir(), state.WeaselVersion);
            if (state.ConfigSchemaVersion < 10) state.ConfigSchemaVersion = 10;
            state.AppliedConfigSchemaVersion = state.ConfigSchemaVersion;
        }

        public static bool DetectManagedConfigDrift(InstalledState state, out string reason)
        {
            reason = "";
            if (state == null || string.IsNullOrWhiteSpace(state.UserDataDir) || !Directory.Exists(state.UserDataDir))
            {
                return false;
            }
            string icePath = Path.Combine(state.UserDataDir, "rime_ice.custom.yaml");
            string defPath = Path.Combine(state.UserDataDir, "default.custom.yaml");
            if (!File.Exists(icePath) && !File.Exists(defPath))
            {
                return false;
            }
            if (state.AppliedConfigSchemaVersion > 0 && state.AppliedConfigSchemaVersion < state.ConfigSchemaVersion)
            {
                reason = "配置结构版本已升级（v" + state.AppliedConfigSchemaVersion + " -> v" + state.ConfigSchemaVersion + "），托管 YAML 尚未同步。";
                return true;
            }

            string delHk = HotkeyHelper.NormalizeCombo(state.HotkeyDeleteCandidate, true, true, "Control+d");
            string swHk = HotkeyHelper.NormalizeCombo(state.HotkeySwitcher, false, true, "F4");

            if (!File.Exists(icePath))
            {
                reason = "缺少 rime_ice.custom.yaml 托管配置。";
                return true;
            }
            try
            {
                string iceText = File.ReadAllText(icePath, Encoding.UTF8);
                if (!iceText.Contains("  editor/bindings:") || !iceText.Contains("  key_binder/bindings:"))
                {
                    reason = "rime_ice.custom.yaml 缺少最新快捷键与编辑器绑定（例如 Ctrl+D 删除候选词）。";
                    return true;
                }
                if (!string.IsNullOrEmpty(delHk) && !iceText.Contains("    " + delHk + ": delete_candidate"))
                {
                    reason = "rime_ice.custom.yaml 中的候选词删除快捷键尚未与当前配置同步。";
                    return true;
                }
                if (!string.Equals(delHk, "Control+Delete", StringComparison.OrdinalIgnoreCase) &&
                    !iceText.Contains("    Control+Delete: noop"))
                {
                    reason = "rime_ice.custom.yaml 尚未更新默认 Ctrl+Delete 禁用规则。";
                    return true;
                }
            }
            catch
            {
                return false;
            }

            if (File.Exists(defPath) && !string.IsNullOrEmpty(swHk))
            {
                try
                {
                    string defText = File.ReadAllText(defPath, Encoding.UTF8);
                    if (!defText.Contains("  switcher/hotkeys:") || !defText.Contains("    - " + swHk))
                    {
                        reason = "default.custom.yaml 缺少最新方案选单热键配置。";
                        return true;
                    }
                }
                catch
                {
                    return false;
                }
            }

            string buildIcePath = Path.Combine(state.UserDataDir, "build", "rime_ice.schema.yaml");
            if (File.Exists(buildIcePath))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(icePath) > File.GetLastWriteTimeUtc(buildIcePath).AddSeconds(2))
                    {
                        reason = "托管 YAML 已更新，但尚未执行小狼毫重新部署。";
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }

        public static void EnsureSlimDictYaml(string userDataDir)
        {
            if (string.IsNullOrWhiteSpace(userDataDir)) return;
            string srcPath = Path.Combine(userDataDir, "rime_ice.dict.yaml");
            string dstPath = Path.Combine(userDataDir, "rime_ice_slim.dict.yaml");

            if (File.Exists(srcPath))
            {
                string[] lines = File.ReadAllLines(srcPath, Encoding.UTF8);
                var sb = new StringBuilder();
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("name:", StringComparison.Ordinal))
                    {
                        sb.AppendLine("name: rime_ice_slim");
                    }
                    else if (trimmed.StartsWith("- cn_dicts/tencent", StringComparison.Ordinal))
                    {
                        sb.AppendLine("  # - cn_dicts/tencent  # 已在精简词库模式中排除");
                    }
                    else
                    {
                        sb.AppendLine(line);
                    }
                }
                File.WriteAllText(dstPath, sb.ToString(), Utf8NoBom);
                return;
            }

            var fb = new StringBuilder();
            fb.AppendLine("# Rime dictionary (Managed Slim Variant)");
            fb.AppendLine("# encoding: utf-8");
            fb.AppendLine("---");
            fb.AppendLine("name: rime_ice_slim");
            fb.AppendLine("version: \"2026-01-26\"");
            fb.AppendLine("import_tables:");
            fb.AppendLine("  - cn_dicts/8105");
            fb.AppendLine("  - cn_dicts/base");
            fb.AppendLine("  - cn_dicts/ext");
            fb.AppendLine("  # - cn_dicts/tencent  # 已在精简词库模式中排除");
            fb.AppendLine("  - cn_dicts/others");
            fb.AppendLine("...");
            fb.AppendLine();
            for (char c = 'A'; c <= 'Z'; c++)
            {
                fb.AppendLine(c + "\t" + c);
            }
            fb.AppendLine("0\tling");
            fb.AppendLine("1\tyi");
            fb.AppendLine("1\tyao");
            fb.AppendLine("2\ter");
            fb.AppendLine("3\tsan");
            fb.AppendLine("4\tsi");
            fb.AppendLine("5\twu");
            fb.AppendLine("6\tliu");
            fb.AppendLine("7\tqi");
            fb.AppendLine("8\tba");
            fb.AppendLine("9\tjiu");
            fb.AppendLine("M1");
            fb.AppendLine("M2");
            fb.AppendLine("M3");
            fb.AppendLine("M4");
            fb.AppendLine("3G");
            fb.AppendLine("4G");
            fb.AppendLine("5G");
            fb.AppendLine("2D");
            fb.AppendLine("3D");
            fb.AppendLine("4D");
            fb.AppendLine("3D打印");
            File.WriteAllText(dstPath, fb.ToString(), Utf8NoBom);
        }

        public static List<string> ExtractSpellerAlgebraWithoutAbbrev(string userDataDir)
        {
            return BuildSpellerAlgebraRules(userDataDir, true, true);
        }

        public static List<string> BuildSpellerAlgebraRules(string userDataDir, bool disableSuperAbbrev, bool spellingTypoTolerance)
        {
            if (!spellingTypoTolerance)
            {
                var minimal = new List<string>
                {
                    "- erase/^hm$/",
                    "- erase/^m$/",
                    "- erase/^n$/",
                    "- erase/^ng$/"
                };
                if (!disableSuperAbbrev)
                {
                    minimal.Add("- abbrev/^([a-z]).+$/$1/");
                    minimal.Add("- abbrev/^([zcs]h).+$/$1/");
                }
                minimal.Add("- derive/^([nl])ve$/$1ue/");
                minimal.Add("- derive/^([jqxy])u/$1v/");
                minimal.Add("- derive/^([nl])ue$/$1ve/");
                minimal.Add("- derive/^([jqxy])v/$1u/");
                return minimal;
            }

            var rules = new List<string>();
            string schemaPath = string.IsNullOrWhiteSpace(userDataDir) ? "" : Path.Combine(userDataDir, "rime_ice.schema.yaml");
            if (!string.IsNullOrEmpty(schemaPath) && File.Exists(schemaPath))
            {
                string[] lines = File.ReadAllLines(schemaPath, Encoding.UTF8);
                bool inSpeller = false;
                bool inAlgebra = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    string trimmed = raw.Trim();
                    if (!inSpeller)
                    {
                        if (trimmed == "speller:" && !raw.StartsWith(" ")) inSpeller = true;
                        continue;
                    }
                    if (!raw.StartsWith(" ") && trimmed.Length > 0 && !trimmed.StartsWith("#"))
                    {
                        break;
                    }
                    if (!inAlgebra)
                    {
                        if (trimmed.StartsWith("algebra:", StringComparison.Ordinal)) inAlgebra = true;
                        continue;
                    }
                    if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
                    if (raw.Length >= 2 && !raw.StartsWith("    ") && !trimmed.StartsWith("-")) break;
                    if (trimmed.StartsWith("- abbrev/", StringComparison.Ordinal)) continue;
                    if (trimmed.StartsWith("-", StringComparison.Ordinal))
                    {
                        rules.Add(trimmed.Replace('\t', ' '));
                    }
                }
            }

            if (rules.Count > 0) return rules;

            return new List<string>(new string[]
            {
                "- erase/^hm$/",
                "- erase/^m$/",
                "- erase/^n$/",
                "- erase/^ng$/",
                "- derive/^([nl])ve$/$1ue/",
                "- derive/^([jqxy])u/$1v/",
                "- derive/^([nl])ue$/$1ve/",
                "- derive/^([jqxy])v/$1u/",
                "- derive/([zcs])h(a|e|i|u|ai|ei|an|en|ou|uo|ua|un|ui|uan|uai|uang|ang|eng|ong)$/h$1$2/",
                "- derive/([zcs])h([aeiu])$/$1$2h/",
                "- derive/^([wghk])ai$/$1ia/",
                "- derive/([wfghkz])ei$/$1ie/",
                "- derive/([jqx])ie$/$1ei/",
                "- derive/([rtypsdghklzcbnm])ao$/$1oa/",
                "- derive/([ypfm])ou$/$1uo/",
                "- derive/([wrtypsdfghklzcbnm])ang$/$1nag/",
                "- derive/([wrtypsdfghklzcbnm])ang$/$1agn/",
                "- derive/([wrtpsdfghklzcbnm])eng$/$1neg/",
                "- derive/([wrtpsdfghklzcbnm])eng$/$1egn/",
                "- derive/([qtypdjlxbnm])ing$/$1nig/",
                "- derive/([qtypdjlxbnm])ing$/$1ign/",
                "- derive/([rtysdghklzcn])ong$/$1nog/",
                "- derive/([rtysdghklzcn])ong$/$1ogn/",
                "- derive/([qtpdjlxbnm])iao$/$1ioa/",
                "- derive/([qtpdjlxbnm])iao$/$1oia/",
                "- derive/([rtsghkzc])ui$/$1iu/",
                "- derive/([qjlxnm])iu$/$1ui/",
                "- derive/([qjlxn])iang$/$1aing/",
                "- derive/([qjlxn])iang$/$1inag/",
                "- derive/([g|k|h|zh|sh])ua$/$1au/",
                "- derive/([g|h|k|zh|ch|sh])uai$/$1aui/",
                "- derive/([qrtysdghjklzxcn])uan$/$1aun/",
                "- derive/([nlyjqx])ue$/$1eu/",
                "- derive/([g|h|k|zh|ch|sh])uang$/$1aung/",
                "- derive/([g|h|k|zh|ch|sh])uang$/$1uagn/",
                "- derive/([g|h|k|zh|ch|sh])uang$/$1unag/",
                "- derive/([g|h|k|zh|ch|sh])uang$/$1augn/",
                "- derive/([jqx])iong$/$1inog/",
                "- derive/([jqx])iong$/$1oing/",
                "- derive/([jqx])iong$/$1iogn/",
                "- derive/([jqx])iong$/$1oign/",
                "- derive/([rtsdghkzc])o(u|ng)$/$1o/",
                "- derive/(.+)ong$/$1on/",
                "- derive/([tl])eng$/$1en/",
                "- derive/([qwrtypsdfghjklzxcbnm])([aeio])ng$/$1ng/"
            });
        }

        public static void WriteDefaultCustomYaml(
            string userDataDir,
            int pageSize,
            string shiftLeftAction,
            string shiftRightAction,
            string capsLockAction)
        {
            WriteDefaultCustomYaml(userDataDir, pageSize, shiftLeftAction, shiftRightAction, capsLockAction, "F4");
        }

        public static void WriteDefaultCustomYaml(
            string userDataDir,
            int pageSize,
            string shiftLeftAction,
            string shiftRightAction,
            string capsLockAction,
            string switcherHotkey)
        {
            if (pageSize < 3 || pageSize > 9) pageSize = 5;
            string shiftL = InstalledState.SanitizeSwitchAction(shiftLeftAction, "commit_code");
            string shiftR = InstalledState.SanitizeSwitchAction(shiftRightAction, "noop");
            string caps = InstalledState.SanitizeSwitchAction(capsLockAction, "clear");
            string normSwitcher = HotkeyHelper.NormalizeCombo(switcherHotkey, true, true, "F4");

            var sb = new StringBuilder();
            sb.AppendLine("# Managed by " + ProductIdentity.ManagerTitleZh + " (RimeManager)");
            sb.AppendLine("# 请勿将缩进改为 Tab，统一使用 2 空格");
            sb.AppendLine("patch:");
            sb.AppendLine("  schema_list:");
            sb.AppendLine("    - schema: rime_ice");
            sb.AppendLine("  menu/page_size: " + pageSize);
            sb.AppendLine("  switcher/fold_options: false");
            if (string.IsNullOrEmpty(normSwitcher))
            {
                sb.AppendLine("  switcher/hotkeys: []");
            }
            else
            {
                List<string> switcherKeys = HotkeyHelper.ExpandRimeAcceptKeys(normSwitcher);
                sb.AppendLine("  switcher/hotkeys:");
                for (int i = 0; i < switcherKeys.Count; i++)
                {
                    sb.AppendLine("    - " + switcherKeys[i]);
                }
            }
            sb.AppendLine("  ascii_composer/good_old_caps_lock: true");
            sb.AppendLine("  ascii_composer/switch_key/Caps_Lock: " + caps);
            sb.AppendLine("  ascii_composer/switch_key/Shift_L: " + shiftL);
            sb.AppendLine("  ascii_composer/switch_key/Shift_R: " + shiftR);
            sb.AppendLine("  ascii_composer/switch_key/Control_L: noop");
            sb.AppendLine("  ascii_composer/switch_key/Control_R: noop");

            File.WriteAllText(Path.Combine(userDataDir, "default.custom.yaml"), sb.ToString(), Utf8NoBom);
        }

        public static void WriteRimeIceCustomYaml(
            string userDataDir,
            bool emojiEnabled,
            bool grammarEnabled,
            int collocationMaxLength,
            int maxHomophones,
            int maxHomographs,
            bool contextualSuggestions,
            string asciiTipStyle)
        {
            var tmp = new InstalledState
            {
                UserDataDir = userDataDir,
                EmojiEnabled = emojiEnabled,
                GrammarEnabled = grammarEnabled,
                CollocationMaxLength = collocationMaxLength,
                MaxHomophones = maxHomophones,
                MaxHomographs = maxHomographs,
                ContextualSuggestions = contextualSuggestions,
                AsciiTipStyle = asciiTipStyle,
                EnginePipelineMode = "fast",
                DictScale = "full",
                RadicalLookupEnabled = true,
                TraditionalizeEnabled = true,
                DisableSuperAbbrev = false,
                WordCompletionEnabled = false,
                SpellingTypoTolerance = true
            };
            tmp.ResetQuickToolsToDefault();
            WriteRimeIceCustomYaml(tmp);
        }

        public static void WriteRimeIceCustomYaml(InstalledState state)
        {
            string userDataDir = state.UserDataDir;
            bool emojiEnabled = state.EmojiEnabled;
            bool grammarEnabled = state.GrammarEnabled;
            int collocationMaxLength = Math.Max(2, Math.Min(8, state.CollocationMaxLength));
            int maxHomophones = Math.Max(1, Math.Min(10, state.MaxHomophones));
            int maxHomographs = Math.Max(1, Math.Min(10, state.MaxHomographs));
            bool contextualSuggestions = state.ContextualSuggestions;
            string tipStyle = InstalledState.SanitizeAsciiTipStyle(state.AsciiTipStyle);
            string pipe = InstalledState.SanitizeEnginePipelineMode(state.EnginePipelineMode);
            string scale = InstalledState.SanitizeDictScale(state.DictScale);
            bool radicalEnabled = state.RadicalLookupEnabled;
            bool tradEnabled = state.TraditionalizeEnabled;
            bool disableSuperAbbrev = state.DisableSuperAbbrev;
            bool wordCompletionEnabled = state.WordCompletionEnabled;
            bool spellingTypoTolerance = state.SpellingTypoTolerance;

            var sb = new StringBuilder();
            sb.AppendLine("# Managed by " + ProductIdentity.ManagerTitleZh + " (RimeManager)");
            sb.AppendLine(grammarEnabled
                ? "# 启用万象 LTS 语法模型（长句整句优化）"
                : "# 极简模式：已关闭万象语法模型，仅使用雾凇拼音词库");
            sb.AppendLine("# 引擎管线: " + (pipe == "cpp" ? "纯 C++ 极速" : "零损高速 Lua") + " | 词库规模: " + (scale == "slim" ? "精简词库" : "完整词库"));
            sb.AppendLine("patch:");
            if (tipStyle == "dot")
            {
                sb.AppendLine("  switches/@0/states: [ \"🟢 中\", \"⚪ En\" ]");
                sb.AppendLine("  schema/icon: icons/tip_dot_cn.ico");
                sb.AppendLine("  schema/ascii_icon: icons/tip_dot_en.ico");
            }
            else
            {
                sb.AppendLine("  switches/@0/states: [ \"中\", \"En\" ]");
                sb.AppendLine("  schema/icon: icons/tip_bilingual_cn.ico");
                sb.AppendLine("  schema/ascii_icon: icons/tip_bilingual_en.ico");
            }
            if (!radicalEnabled)
            {
                sb.AppendLine("  schema/dependencies:");
                sb.AppendLine("    - melt_eng");
            }
            if (scale == "slim")
            {
                sb.AppendLine("  translator/dictionary: rime_ice_slim");
                sb.AppendLine("  translator/user_dict: rime_ice");
                sb.AppendLine("  radical_reverse_lookup/dictionary: rime_ice_slim");
            }
            sb.AppendLine("  translator/spelling_hints: 0");
            sb.AppendLine("  translator/always_show_comments: false");
            sb.AppendLine("  translator/enable_word_completion: " + (wordCompletionEnabled ? "true" : "false"));
            state.NormalizeQuickTools();
            state.NormalizeHotkeys();
            string scFirst = HotkeyHelper.GetSelectCharFirstKey(state.HotkeySelectCharPreset);
            string scLast = HotkeyHelper.GetSelectCharLastKey(state.HotkeySelectCharPreset);
            sb.AppendLine("  key_binder/select_first_character: \"" + scFirst + "\"");
            sb.AppendLine("  key_binder/select_last_character: \"" + scLast + "\"");
            sb.AppendLine("  key_binder/bindings:");
            if (state.HotkeyPagePreset != "tab")
            {
                sb.AppendLine("    - { when: composing, accept: Shift+Tab, send: Shift+Left }");
                sb.AppendLine("    - { when: composing, accept: Tab, send: Shift+Right }");
            }
            sb.AppendLine("    - { when: composing, accept: Alt+Left, send: Shift+Left }");
            sb.AppendLine("    - { when: composing, accept: Alt+Right, send: Shift+Right }");
            if (state.HotkeyPagePreset == "minus_equal")
            {
                sb.AppendLine("    - { when: has_menu, accept: minus, send: Page_Up }");
                sb.AppendLine("    - { when: has_menu, accept: equal, send: Page_Down }");
            }
            else if (state.HotkeyPagePreset == "comma_period")
            {
                sb.AppendLine("    - { when: has_menu, accept: comma, send: Page_Up }");
                sb.AppendLine("    - { when: has_menu, accept: period, send: Page_Down }");
            }
            else if (state.HotkeyPagePreset == "bracket")
            {
                sb.AppendLine("    - { when: has_menu, accept: bracketleft, send: Page_Up }");
                sb.AppendLine("    - { when: has_menu, accept: bracketright, send: Page_Down }");
            }
            else if (state.HotkeyPagePreset == "tab")
            {
                sb.AppendLine("    - { when: has_menu, accept: Shift+Tab, send: Page_Up }");
                sb.AppendLine("    - { when: has_menu, accept: Tab, send: Page_Down }");
            }

            AppendToggleBindings(sb, state.HotkeyAsciiPunct, "ascii_punct");
            AppendToggleBindings(sb, state.HotkeyTraditionalize, "traditionalization");
            AppendToggleBindings(sb, state.HotkeyFullShape, "full_shape");

            string[] kpBindings = new string[]
            {
                "    - { when: composing, accept: KP_0, send: 0 }",
                "    - { when: composing, accept: KP_1, send: 1 }",
                "    - { when: composing, accept: KP_2, send: 2 }",
                "    - { when: composing, accept: KP_3, send: 3 }",
                "    - { when: composing, accept: KP_4, send: 4 }",
                "    - { when: composing, accept: KP_5, send: 5 }",
                "    - { when: composing, accept: KP_6, send: 6 }",
                "    - { when: composing, accept: KP_7, send: 7 }",
                "    - { when: composing, accept: KP_8, send: 8 }",
                "    - { when: composing, accept: KP_9, send: 9 }",
                "    - { when: composing, accept: KP_Decimal, send: period }",
                "    - { when: composing, accept: KP_Multiply, send: asterisk }",
                "    - { when: composing, accept: KP_Add, send: plus }",
                "    - { when: composing, accept: KP_Subtract, send: minus }",
                "    - { when: composing, accept: KP_Divide, send: slash }",
                "    - { when: composing, accept: KP_Enter, send: Return }"
            };
            for (int ki = 0; ki < kpBindings.Length; ki++)
            {
                sb.AppendLine(kpBindings[ki]);
            }

            sb.AppendLine("  editor/bindings:");
            sb.AppendLine("    space: confirm");
            sb.AppendLine("    Return: commit_raw_input");
            sb.AppendLine("    Control+Return: commit_script_text");
            sb.AppendLine("    Control+Shift+Return: commit_comment");
            sb.AppendLine("    BackSpace: revert");
            sb.AppendLine("    Delete: delete");
            if (!string.Equals(state.HotkeyDeleteCandidate, "Control+BackSpace", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("    Control+BackSpace: back_syllable");
            }
            if (!string.Equals(state.HotkeyDeleteCandidate, "Control+Delete", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("    Control+Delete: noop");
            }
            if (!string.Equals(state.HotkeyDeleteCandidate, "Shift+Delete", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("    Shift+Delete: noop");
            }
            sb.AppendLine("    Escape: cancel");
            if (!string.IsNullOrEmpty(state.HotkeyDeleteCandidate))
            {
                List<string> delKeys = HotkeyHelper.ExpandRimeAcceptKeys(state.HotkeyDeleteCandidate);
                for (int di = 0; di < delKeys.Count; di++)
                {
                    sb.AppendLine("    " + delKeys[di] + ": delete_candidate");
                }
            }

            string safeDate = InstalledState.SanitizeWordTrigger(state.ToolDateTrigger, "rq");
            string safeTime = InstalledState.SanitizeWordTrigger(state.ToolTimeTrigger, "sj");
            string safeWeek = InstalledState.SanitizeWordTrigger(state.ToolWeekTrigger, "xq");
            string safeLunar = InstalledState.SanitizeWordTrigger(state.ToolLunarTrigger, "nl");
            string safeNumber = InstalledState.SanitizeSingleCharTrigger(state.ToolNumberTrigger, "R");
            string safeCalc = InstalledState.SanitizePrefixTrigger(state.ToolCalcTrigger, "cC");
            string safeUuid = InstalledState.SanitizeWordTrigger(state.ToolUuidTrigger, "uuid");
            string safeUnicode = InstalledState.SanitizeSingleCharTrigger(state.ToolUnicodeTrigger, "U");

            sb.AppendLine("  suite_tools/date_enabled: " + (state.ToolDateEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/time_enabled: " + (state.ToolTimeEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/week_enabled: " + (state.ToolWeekEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/lunar_enabled: " + (state.ToolLunarEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/number_enabled: " + (state.ToolNumberEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/calc_enabled: " + (state.ToolCalcEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/uuid_enabled: " + (state.ToolUuidEnabled ? "true" : "false"));
            sb.AppendLine("  suite_tools/unicode_enabled: " + (state.ToolUnicodeEnabled ? "true" : "false"));
            sb.AppendLine("  date_translator/date: \"" + safeDate + "\"");
            sb.AppendLine("  date_translator/time: \"" + safeTime + "\"");
            sb.AppendLine("  date_translator/week: \"" + safeWeek + "\"");
            sb.AppendLine("  lunar: \"" + safeLunar + "\"");
            sb.AppendLine("  uuid: \"" + safeUuid + "\"");
            sb.AppendLine("  calculator/prefix: \"" + safeCalc + "\"");
            bool calcActive = (pipe == "fast") && state.ToolCalcEnabled;
            bool numActive = (pipe == "fast") && state.ToolNumberEnabled;
            bool uniActive = (pipe == "fast") && state.ToolUnicodeEnabled;
            bool lunarActive = (pipe == "fast") && state.ToolLunarEnabled;
            sb.AppendLine("  recognizer/patterns/calculator: \"" + (calcActive ? ("^" + safeCalc + ".+") : "^$") + "\"");
            sb.AppendLine("  recognizer/patterns/number: \"" + (numActive ? ("^" + safeNumber + "[0-9]+[.]?[0-9]*") : "^$") + "\"");
            sb.AppendLine("  recognizer/patterns/unicode: \"" + (uniActive ? ("^" + safeUnicode + "[a-f0-9]+") : "^$") + "\"");
            if (!lunarActive)
            {
                sb.AppendLine("  recognizer/patterns/gregorian_to_lunar: \"^$\"");
            }
            if (!radicalEnabled)
            {
                sb.AppendLine("  recognizer/patterns/radical_lookup: \"^$\"");
            }
            if (grammarEnabled)
            {
                sb.AppendLine("  grammar/language: wanxiang-lts-zh-hans");
                sb.AppendLine("  grammar/collocation_max_length: " + collocationMaxLength);
                sb.AppendLine("  grammar/collocation_min_length: 2");
                sb.AppendLine("  translator/contextual_suggestions: " + (contextualSuggestions ? "true" : "false"));
                sb.AppendLine("  translator/max_homophones: " + maxHomophones);
                sb.AppendLine("  translator/max_homographs: " + maxHomographs);
            }
            else
            {
                sb.AppendLine("  grammar: ~");
                sb.AppendLine("  translator/contextual_suggestions: false");
            }

            if (disableSuperAbbrev || !spellingTypoTolerance)
            {
                List<string> rules = BuildSpellerAlgebraRules(userDataDir, disableSuperAbbrev, spellingTypoTolerance);
                sb.AppendLine("  speller/algebra:");
                for (int i = 0; i < rules.Count; i++)
                {
                    sb.AppendLine("    " + rules[i]);
                }
            }

            sb.AppendLine("  engine/processors:");
            if (pipe == "fast")
            {
                sb.AppendLine("    - lua_processor@*suite_select_char");
            }
            sb.AppendLine("    - ascii_composer");
            sb.AppendLine("    - recognizer");
            sb.AppendLine("    - key_binder");
            sb.AppendLine("    - speller");
            sb.AppendLine("    - punctuator");
            sb.AppendLine("    - selector");
            sb.AppendLine("    - navigator");
            sb.AppendLine("    - express_editor");

            sb.AppendLine("  engine/segmentors:");
            sb.AppendLine("    - ascii_segmentor");
            sb.AppendLine("    - matcher");
            sb.AppendLine("    - abc_segmentor");
            if (radicalEnabled)
            {
                sb.AppendLine("    - affix_segmentor@radical_lookup");
            }
            sb.AppendLine("    - punct_segmentor");
            sb.AppendLine("    - fallback_segmentor");

            sb.AppendLine("  engine/translators:");
            sb.AppendLine("    - punct_translator");
            sb.AppendLine("    - script_translator");
            if (pipe == "fast")
            {
                sb.AppendLine("    - lua_translator@*suite_fast_translator");
            }
            sb.AppendLine("    - table_translator@custom_phrase");
            sb.AppendLine("    - table_translator@melt_eng");
            sb.AppendLine("    - table_translator@cn_en");
            if (radicalEnabled)
            {
                sb.AppendLine("    - table_translator@radical_lookup");
            }

            sb.AppendLine("  engine/filters:");
            if (pipe == "fast")
            {
                sb.AppendLine("    - lua_filter@*suite_corrector");
                if (radicalEnabled)
                {
                    sb.AppendLine("    - reverse_lookup_filter@radical_reverse_lookup");
                }
                sb.AppendLine("    - lua_filter@*suite_autocap");
                sb.AppendLine("    - lua_filter@*suite_v_filter");
                sb.AppendLine("    - lua_filter@*suite_pin_cand");
                sb.AppendLine("    - lua_filter@*suite_long_word");
                sb.AppendLine("    - lua_filter@*suite_reduce_en");
                if (emojiEnabled)
                {
                    sb.AppendLine("    - simplifier@emoji");
                    sb.AppendLine("    - lua_filter@*suite_emoji_demote");
                }
                if (tradEnabled)
                {
                    sb.AppendLine("    - simplifier@traditionalize");
                }
                if (radicalEnabled)
                {
                    sb.AppendLine("    - lua_filter@*suite_search@radical_pinyin");
                }
                sb.AppendLine("    - uniquifier");
            }
            else
            {
                if (radicalEnabled)
                {
                    sb.AppendLine("    - reverse_lookup_filter@radical_reverse_lookup");
                }
                if (emojiEnabled)
                {
                    sb.AppendLine("    - simplifier@emoji");
                }
                if (tradEnabled)
                {
                    sb.AppendLine("    - simplifier@traditionalize");
                }
                sb.AppendLine("    - uniquifier");
            }

            File.WriteAllText(Path.Combine(userDataDir, "rime_ice.custom.yaml"), sb.ToString(), Utf8NoBom);
        }

        private static void AppendToggleBindings(StringBuilder sb, string canonicalCombo, string toggleOption)
        {
            if (sb == null || string.IsNullOrEmpty(canonicalCombo) || string.IsNullOrEmpty(toggleOption)) return;
            List<string> keys = HotkeyHelper.ExpandRimeAcceptKeys(canonicalCombo);
            for (int i = 0; i < keys.Count; i++)
            {
                sb.AppendLine("    - { when: always, toggle: " + toggleOption + ", accept: " + keys[i] + " }");
            }
        }

        public static void WriteWeaselCustomYaml(
            string userDataDir,
            string themePreset,
            int fontPoint,
            bool inlinePreedit,
            bool horizontalLayout,
            int cornerRadius,
            int shadowRadius,
            string paddingPreset,
            string asciiTipStyle,
            int asciiTipDurationMs)
        {
            WriteWeaselCustomYaml(userDataDir, themePreset, fontPoint, inlinePreedit, horizontalLayout, cornerRadius, shadowRadius, paddingPreset, asciiTipStyle, asciiTipDurationMs, true, true, false);
        }

        public static void WriteWeaselCustomYaml(InstalledState state)
        {
            WriteWeaselCustomYaml(
                state.UserDataDir,
                state.ThemePreset,
                state.FontPoint,
                state.InlinePreedit,
                state.HorizontalLayout,
                state.CornerRadius,
                state.ShadowRadius,
                state.PaddingPreset,
                state.AsciiTipStyle,
                state.AsciiTipDurationMs,
                state.EmojiEnabled,
                state.SlimFontChain,
                state.TerminalAsciiMode,
                state.GetEffectiveAsciiApps(),
                state.LabelFormatStyle,
                state.HoverType);
        }

        public static void WriteWeaselCustomYaml(
            string userDataDir,
            string themePreset,
            int fontPoint,
            bool inlinePreedit,
            bool horizontalLayout,
            int cornerRadius,
            int shadowRadius,
            string paddingPreset,
            string asciiTipStyle,
            int asciiTipDurationMs,
            bool emojiEnabled,
            bool slimFontChain,
            bool terminalAsciiMode)
        {
            List<string> apps = terminalAsciiMode ? new List<string>(InstalledState.TerminalPresetApps) : null;
            WriteWeaselCustomYaml(
                userDataDir,
                themePreset,
                fontPoint,
                inlinePreedit,
                horizontalLayout,
                cornerRadius,
                shadowRadius,
                paddingPreset,
                asciiTipStyle,
                asciiTipDurationMs,
                emojiEnabled,
                slimFontChain,
                terminalAsciiMode,
                apps);
        }

        public static void WriteWeaselCustomYaml(
            string userDataDir,
            string themePreset,
            int fontPoint,
            bool inlinePreedit,
            bool horizontalLayout,
            int cornerRadius,
            int shadowRadius,
            string paddingPreset,
            string asciiTipStyle,
            int asciiTipDurationMs,
            bool emojiEnabled,
            bool slimFontChain,
            bool terminalAsciiMode,
            List<string> asciiApps)
        {
            string pNorm = InstalledState.SanitizeThemePreset(themePreset);
            string defLblFmt = (pNorm == "apple_sequoia" || pNorm == "apple_glass" || pNorm == "apple_graphite" ||
                                pNorm == "peach_blossom" || pNorm == "lilac_mist")
                ? "nodot"
                : "dot";
            string defHover = (pNorm == "apple_graphite") ? "hilite" : "semi_hilite";
            WriteWeaselCustomYaml(
                userDataDir,
                themePreset,
                fontPoint,
                inlinePreedit,
                horizontalLayout,
                cornerRadius,
                shadowRadius,
                paddingPreset,
                asciiTipStyle,
                asciiTipDurationMs,
                emojiEnabled,
                slimFontChain,
                terminalAsciiMode,
                asciiApps,
                defLblFmt,
                defHover);
        }

        public static void WriteWeaselCustomYaml(
            string userDataDir,
            string themePreset,
            int fontPoint,
            bool inlinePreedit,
            bool horizontalLayout,
            int cornerRadius,
            int shadowRadius,
            string paddingPreset,
            string asciiTipStyle,
            int asciiTipDurationMs,
            bool emojiEnabled,
            bool slimFontChain,
            bool terminalAsciiMode,
            List<string> asciiApps,
            string labelFormatStyle,
            string hoverType)
        {
            string preset = InstalledState.SanitizeThemePreset(themePreset);
            bool isAppleSkin = InstalledState.IsAppleThemePreset(preset);
            if (fontPoint < 10 || fontPoint > 24) fontPoint = 13;
            int subPoint = Math.Max(10, fontPoint - 2);
            cornerRadius = Math.Max(0, Math.Min(16, cornerRadius));
            shadowRadius = Math.Max(0, Math.Min(16, shadowRadius));
            int shadowOffsetY = shadowRadius > 0 ? 3 : 0;

            string tipStyle = InstalledState.SanitizeAsciiTipStyle(asciiTipStyle);
            int tipDuration = InstalledState.SanitizeAsciiTipDurationMs(asciiTipDurationMs);

            string padMode = InstalledState.SanitizePaddingPreset(paddingPreset);
            int marginX = 10;
            int marginY = 8;
            int hilitePadX = 6;
            int hilitePadY = 4;
            int roundCorner = Math.Max(0, cornerRadius - 2);
            if (padMode == "flush")
            {
                marginX = 8;
                marginY = 6;
                hilitePadX = 8;
                hilitePadY = 6;
                roundCorner = cornerRadius;
            }
            else if (padMode == "spacious")
            {
                marginX = 14;
                marginY = 10;
                hilitePadX = 6;
                hilitePadY = 4;
            }

            var sb = new StringBuilder();
            sb.AppendLine("# Managed by " + ProductIdentity.ManagerTitleZh + " (RimeManager)");
            sb.AppendLine("# 候选栏主题与交互样式（支持系统浅深色自动切换）");
            sb.AppendLine("patch:");
            if (tipStyle == "hidden")
            {
                sb.AppendLine("  show_notifications:");
                sb.AppendLine("    - schema");
                sb.AppendLine("    - ascii_punct");
                sb.AppendLine("    - traditionalization");
                sb.AppendLine("    - emoji");
                sb.AppendLine("    - full_shape");
                sb.AppendLine("    - search_single_char");
            }
            else
            {
                sb.AppendLine("  show_notifications: true");
            }
            sb.AppendLine("  show_notifications_time: " + tipDuration);
            sb.AppendLine("  style/color_scheme: " + preset + "_light");
            sb.AppendLine("  style/color_scheme_dark: " + preset + "_dark");
            string fontFaceValue;
            if (slimFontChain)
            {
                if (isAppleSkin)
                {
                    fontFaceValue = emojiEnabled
                        ? "PingFang SC, SF Pro Text, Segoe UI, Microsoft YaHei UI, Segoe UI Emoji"
                        : "PingFang SC, SF Pro Text, Segoe UI, Microsoft YaHei UI";
                }
                else
                {
                    fontFaceValue = emojiEnabled
                        ? "Microsoft YaHei, Segoe UI, Segoe UI Emoji"
                        : "Microsoft YaHei, Segoe UI";
                }
            }
            else
            {
                fontFaceValue = isAppleSkin
                    ? "PingFang SC, SF Pro Text, Segoe UI Emoji:23:23, Segoe UI Emoji:2a:2a, Segoe UI Emoji:30:39, Segoe UI Emoji:fe0f:fe0f, Segoe UI Emoji:20e3:20e3, Segoe UI, Microsoft YaHei UI, DengXian, Segoe UI Emoji, Segoe UI Symbol"
                    : "Segoe UI Emoji:23:23, Segoe UI Emoji:2a:2a, Segoe UI Emoji:30:39, Segoe UI Emoji:fe0f:fe0f, Segoe UI Emoji:20e3:20e3, Segoe UI, Microsoft YaHei, DengXian, Segoe UI Emoji, Segoe UI Symbol";
            }
            sb.AppendLine("  style/font_face: \"" + fontFaceValue + "\"");
            sb.AppendLine(isAppleSkin
                ? "  style/label_font_face: \"PingFang SC, SF Pro Text, Microsoft YaHei UI\""
                : "  style/label_font_face: \"Microsoft YaHei\"");
            sb.AppendLine(isAppleSkin
                ? "  style/comment_font_face: \"PingFang SC, SF Pro Text, Microsoft YaHei UI\""
                : "  style/comment_font_face: \"Microsoft YaHei\"");
            sb.AppendLine("  style/font_point: " + fontPoint);
            sb.AppendLine("  style/label_font_point: " + subPoint);
            sb.AppendLine("  style/comment_font_point: " + subPoint);
            sb.AppendLine("  style/horizontal: " + (horizontalLayout ? "true" : "false"));
            sb.AppendLine("  style/inline_preedit: " + (inlinePreedit ? "true" : "false"));
            sb.AppendLine("  style/preedit_type: composition");
            sb.AppendLine("  style/hover_type: " + InstalledState.SanitizeHoverType(hoverType));
            string labelFmtVal = InstalledState.SanitizeLabelFormatStyle(labelFormatStyle) == "nodot" ? "%s" : "%s.";
            sb.AppendLine("  style/label_format: \"" + labelFmtVal + "\"");
            sb.AppendLine("  style/enhanced_position: true");
            sb.AppendLine("  style/paging_on_scroll: true");
            sb.AppendLine("  style/layout/align_type: center");
            sb.AppendLine("  style/layout/min_height: 0");
            sb.AppendLine("  style/layout/linespacing: 134");
            sb.AppendLine("  style/layout/baseline: 108");
            sb.AppendLine("  style/layout/border_width: 1");
            sb.AppendLine("  style/layout/margin_x: " + marginX);
            sb.AppendLine("  style/layout/margin_y: " + marginY);
            sb.AppendLine("  style/layout/candidate_spacing: 16");
            sb.AppendLine("  style/layout/hilite_spacing: 5");
            sb.AppendLine("  style/layout/hilite_padding_x: " + hilitePadX);
            sb.AppendLine("  style/layout/hilite_padding_y: " + hilitePadY);
            sb.AppendLine("  style/layout/corner_radius: " + cornerRadius);
            sb.AppendLine("  style/layout/round_corner: " + roundCorner);
            sb.AppendLine("  style/layout/shadow_radius: " + shadowRadius);
            sb.AppendLine("  style/layout/shadow_offset_x: 0");
            sb.AppendLine("  style/layout/shadow_offset_y: " + shadowOffsetY);
            if (asciiApps != null && asciiApps.Count > 0)
            {
                var emitted = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < asciiApps.Count; i++)
                {
                    string exe = InstalledState.SanitizeExeName(asciiApps[i]);
                    if (string.IsNullOrEmpty(exe) || emitted.ContainsKey(exe)) continue;
                    emitted[exe] = true;
                    sb.AppendLine("  app_options/" + exe + "/ascii_mode: true");
                }
            }
            else if (terminalAsciiMode)
            {
                for (int i = 0; i < InstalledState.TerminalPresetApps.Length; i++)
                {
                    sb.AppendLine("  app_options/" + InstalledState.TerminalPresetApps[i] + "/ascii_mode: true");
                }
            }
            sb.AppendLine("  preset_color_schemes/apple_sequoia_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("apple_sequoia").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xF5F5F7ED");
            sb.AppendLine("    border_color: 0xD2D2D7");
            sb.AppendLine("    shadow_color: 0x00000029");
            sb.AppendLine("    text_color: 0x1D1D1F");
            sb.AppendLine("    candidate_text_color: 0x1D1D1F");
            sb.AppendLine("    label_color: 0x86868B");
            sb.AppendLine("    comment_text_color: 0x86868B");
            sb.AppendLine("    hilited_text_color: 0x1D1D1F");
            sb.AppendLine("    hilited_back_color: 0xE8E8ED");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x007AFF");
            sb.AppendLine("    hilited_candidate_border_color: 0x007AFF");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFDE");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFDE");
            sb.AppendLine("  preset_color_schemes/apple_sequoia_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("apple_sequoia").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x242426ED");
            sb.AppendLine("    border_color: 0x3A3A3D");
            sb.AppendLine("    shadow_color: 0x00000066");
            sb.AppendLine("    text_color: 0xF5F5F7");
            sb.AppendLine("    candidate_text_color: 0xF5F5F7");
            sb.AppendLine("    label_color: 0x98989D");
            sb.AppendLine("    comment_text_color: 0x98989D");
            sb.AppendLine("    hilited_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_back_color: 0x323236");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x0A84FF");
            sb.AppendLine("    hilited_candidate_border_color: 0x0A84FF");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFDE");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFDE");
            sb.AppendLine("  preset_color_schemes/apple_glass_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("apple_glass").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xFFFFFFDB");
            sb.AppendLine("    border_color: 0xD1D5DBCC");
            sb.AppendLine("    shadow_color: 0x00000024");
            sb.AppendLine("    text_color: 0x1D1D1F");
            sb.AppendLine("    candidate_text_color: 0x1D1D1F");
            sb.AppendLine("    label_color: 0x6E6E73");
            sb.AppendLine("    comment_text_color: 0x6E6E73");
            sb.AppendLine("    hilited_text_color: 0x111111");
            sb.AppendLine("    hilited_back_color: 0xF2F2F7CC");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x007AFFEB");
            sb.AppendLine("    hilited_candidate_border_color: 0x007AFF");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFE6");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFE6");
            sb.AppendLine("  preset_color_schemes/apple_glass_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("apple_glass").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x1C1C1EDB");
            sb.AppendLine("    border_color: 0x48484ACC");
            sb.AppendLine("    shadow_color: 0x0000006B");
            sb.AppendLine("    text_color: 0xF5F5F7");
            sb.AppendLine("    candidate_text_color: 0xF5F5F7");
            sb.AppendLine("    label_color: 0x98989D");
            sb.AppendLine("    comment_text_color: 0x98989D");
            sb.AppendLine("    hilited_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_back_color: 0x2C2C2ECC");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x0A84FFEB");
            sb.AppendLine("    hilited_candidate_border_color: 0x0A84FF");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFE6");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFE6");
            sb.AppendLine("  preset_color_schemes/apple_graphite_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("apple_graphite").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xF4F4F6F0");
            sb.AppendLine("    border_color: 0xD1D1D6");
            sb.AppendLine("    shadow_color: 0x0000002B");
            sb.AppendLine("    text_color: 0x1D1D1F");
            sb.AppendLine("    candidate_text_color: 0x1D1D1F");
            sb.AppendLine("    label_color: 0x8E8E93");
            sb.AppendLine("    comment_text_color: 0x8E8E93");
            sb.AppendLine("    hilited_text_color: 0x1D1D1F");
            sb.AppendLine("    hilited_back_color: 0xE5E5EA");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x3A3A3E");
            sb.AppendLine("    hilited_candidate_border_color: 0x3A3A3E");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFCC");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFCC");
            sb.AppendLine("  preset_color_schemes/apple_graphite_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("apple_graphite").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x1C1C1EF2");
            sb.AppendLine("    border_color: 0x38383A");
            sb.AppendLine("    shadow_color: 0x00000070");
            sb.AppendLine("    text_color: 0xE5E5EA");
            sb.AppendLine("    candidate_text_color: 0xE5E5EA");
            sb.AppendLine("    label_color: 0x8E8E93");
            sb.AppendLine("    comment_text_color: 0x8E8E93");
            sb.AppendLine("    hilited_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_back_color: 0x2C2C2E");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x3A3A3E");
            sb.AppendLine("    hilited_candidate_border_color: 0x545458");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFBF");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFBF");
            sb.AppendLine("  preset_color_schemes/warm_stone_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("warm_stone").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xF9F9F6");
            sb.AppendLine("    border_color: 0xE2E2DA");
            sb.AppendLine("    shadow_color: 0x00000022");
            sb.AppendLine("    text_color: 0x18181B");
            sb.AppendLine("    candidate_text_color: 0x18181B");
            sb.AppendLine("    label_color: 0x71717A");
            sb.AppendLine("    comment_text_color: 0x71717A");
            sb.AppendLine("    hilited_text_color: 0x18181B");
            sb.AppendLine("    hilited_back_color: 0xEEEEE8");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x0F7A52");
            sb.AppendLine("    hilited_candidate_border_color: 0x0F7A52");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFD9");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFD9");
            sb.AppendLine("  preset_color_schemes/warm_stone_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("warm_stone").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x141715");
            sb.AppendLine("    border_color: 0x2D332F");
            sb.AppendLine("    shadow_color: 0x00000066");
            sb.AppendLine("    text_color: 0xF3F3EE");
            sb.AppendLine("    candidate_text_color: 0xF3F3EE");
            sb.AppendLine("    label_color: 0xA1A1A0");
            sb.AppendLine("    comment_text_color: 0xA1A1A0");
            sb.AppendLine("    hilited_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_back_color: 0x1F2420");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x16A36A");
            sb.AppendLine("    hilited_candidate_border_color: 0x16A36A");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFD9");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFD9");
            sb.AppendLine("  preset_color_schemes/wechat_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("wechat").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xFFFFFF");
            sb.AppendLine("    border_color: 0xDCDFE4");
            sb.AppendLine("    shadow_color: 0x00000022");
            sb.AppendLine("    text_color: 0x1F2937");
            sb.AppendLine("    candidate_text_color: 0x1F2937");
            sb.AppendLine("    label_color: 0x8A8F99");
            sb.AppendLine("    comment_text_color: 0x8A8F99");
            sb.AppendLine("    hilited_text_color: 0x111827");
            sb.AppendLine("    hilited_back_color: 0xF3F4F6");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x07C160");
            sb.AppendLine("    hilited_candidate_border_color: 0x07C160");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFD9");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFD9");
            sb.AppendLine("  preset_color_schemes/wechat_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("wechat").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x262626");
            sb.AppendLine("    border_color: 0x3C3C3C");
            sb.AppendLine("    shadow_color: 0x00000066");
            sb.AppendLine("    text_color: 0xE5E7EB");
            sb.AppendLine("    candidate_text_color: 0xE5E7EB");
            sb.AppendLine("    label_color: 0x8E9299");
            sb.AppendLine("    comment_text_color: 0x8E9299");
            sb.AppendLine("    hilited_text_color: 0xF3F4F6");
            sb.AppendLine("    hilited_back_color: 0x333333");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x07C160");
            sb.AppendLine("    hilited_candidate_border_color: 0x07C160");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFD9");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFD9");
            sb.AppendLine("  preset_color_schemes/peach_blossom_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("peach_blossom").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xFFF9F5F5");
            sb.AppendLine("    border_color: 0xF2DDD1");
            sb.AppendLine("    shadow_color: 0xB0564424");
            sb.AppendLine("    text_color: 0x3B2823");
            sb.AppendLine("    candidate_text_color: 0x3B2823");
            sb.AppendLine("    label_color: 0xB59388");
            sb.AppendLine("    comment_text_color: 0xB59388");
            sb.AppendLine("    hilited_text_color: 0x3B2823");
            sb.AppendLine("    hilited_back_color: 0xFBECE4");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0xFF7A6B");
            sb.AppendLine("    hilited_candidate_border_color: 0xFF7A6B");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFE0");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFE0");
            sb.AppendLine("  preset_color_schemes/peach_blossom_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("peach_blossom").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x261E1DF2");
            sb.AppendLine("    border_color: 0x4B3835");
            sb.AppendLine("    shadow_color: 0x0000006B");
            sb.AppendLine("    text_color: 0xFAF0EC");
            sb.AppendLine("    candidate_text_color: 0xFAF0EC");
            sb.AppendLine("    label_color: 0xB99A92");
            sb.AppendLine("    comment_text_color: 0xB99A92");
            sb.AppendLine("    hilited_text_color: 0xFFF7F2");
            sb.AppendLine("    hilited_back_color: 0x382A28");
            sb.AppendLine("    hilited_candidate_text_color: 0x281512");
            sb.AppendLine("    hilited_candidate_back_color: 0xFF8A7A");
            sb.AppendLine("    hilited_candidate_border_color: 0xFF8A7A");
            sb.AppendLine("    hilited_label_color: 0x281512C8");
            sb.AppendLine("    hilited_comment_text_color: 0x281512C8");
            sb.AppendLine("  preset_color_schemes/lilac_mist_light:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("lilac_mist").YamlLightName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0xFBF9FFF5");
            sb.AppendLine("    border_color: 0xE5DDF5");
            sb.AppendLine("    shadow_color: 0x6C52B822");
            sb.AppendLine("    text_color: 0x2B2338");
            sb.AppendLine("    candidate_text_color: 0x2B2338");
            sb.AppendLine("    label_color: 0x988DB0");
            sb.AppendLine("    comment_text_color: 0x988DB0");
            sb.AppendLine("    hilited_text_color: 0x2B2338");
            sb.AppendLine("    hilited_back_color: 0xF0EBFC");
            sb.AppendLine("    hilited_candidate_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_candidate_back_color: 0x8B6CF6");
            sb.AppendLine("    hilited_candidate_border_color: 0x8B6CF6");
            sb.AppendLine("    hilited_label_color: 0xFFFFFFE0");
            sb.AppendLine("    hilited_comment_text_color: 0xFFFFFFE0");
            sb.AppendLine("  preset_color_schemes/lilac_mist_dark:");
            sb.AppendLine("    name: \"" + SkinCatalog.Find("lilac_mist").YamlDarkName + "\"");
            sb.AppendLine("    author: \"" + ProductIdentity.SuiteNameEn + "\"");
            sb.AppendLine("    color_format: rgba");
            sb.AppendLine("    back_color: 0x1E1B29F2");
            sb.AppendLine("    border_color: 0x3B3452");
            sb.AppendLine("    shadow_color: 0x00000070");
            sb.AppendLine("    text_color: 0xF2EEFA");
            sb.AppendLine("    candidate_text_color: 0xF2EEFA");
            sb.AppendLine("    label_color: 0x9F96B8");
            sb.AppendLine("    comment_text_color: 0x9F96B8");
            sb.AppendLine("    hilited_text_color: 0xFFFFFF");
            sb.AppendLine("    hilited_back_color: 0x2D283E");
            sb.AppendLine("    hilited_candidate_text_color: 0x1B142B");
            sb.AppendLine("    hilited_candidate_back_color: 0xA78BFA");
            sb.AppendLine("    hilited_candidate_border_color: 0xA78BFA");
            sb.AppendLine("    hilited_label_color: 0x1B142BC8");
            sb.AppendLine("    hilited_comment_text_color: 0x1B142BC8");

            File.WriteAllText(Path.Combine(userDataDir, "weasel.custom.yaml"), sb.ToString(), Utf8NoBom);
        }

        public static void EnsureCustomPhraseTxt(string userDataDir)
        {
            string path = Path.Combine(userDataDir, "custom_phrase.txt");
            if (File.Exists(path)) return;

            var sb = new StringBuilder();
            sb.AppendLine("# Rime table");
            sb.AppendLine("# coding: utf-8");
            sb.AppendLine("#@/db_name\tcustom_phrase.txt");
            sb.AppendLine("#@/db_type\ttabledb");
            sb.AppendLine("#");
            sb.AppendLine("# Rime 自定义短语文件 (custom_phrase.txt)");
            sb.AppendLine("# 格式：短语文本<Tab>编码<Tab>权重（每行一条，修改后需点击「重新部署」）");
            sb.AppendLine("# 示例：");
            sb.AppendLine("# yourname@example.com\tyx\t99");
            sb.AppendLine("# 13800138000\tsj\t99");
            sb.AppendLine("# 北京市朝阳区某某路\tdz\t99");
            File.WriteAllText(path, sb.ToString(), Utf8NoBom);
        }

        public static void WriteInstallationYaml(string userDataDir, string installationId, string syncDir, string weaselVersion)
        {
            string path = Path.Combine(userDataDir, "installation.yaml");
            var preservedLines = new List<string>();
            if (File.Exists(path))
            {
                string[] existing = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string line in existing)
                {
                    string trimmed = line.TrimStart();
                    if (trimmed.StartsWith("installation_id:", StringComparison.Ordinal) ||
                        trimmed.StartsWith("sync_dir:", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    preservedLines.Add(line);
                }
            }

            string cleanId = string.IsNullOrWhiteSpace(installationId)
                ? InstalledState.MakeSafeInstallationId(Environment.MachineName)
                : installationId.Trim();
            string cleanVer = string.IsNullOrWhiteSpace(weaselVersion) ? "0.17.4" : weaselVersion.Trim().TrimStart('v', 'V');

            var sb = new StringBuilder();
            if (preservedLines.Count == 0)
            {
                sb.AppendLine("distribution_code_name: Weasel");
                sb.AppendLine("distribution_name: \"小狼毫\"");
                sb.AppendLine("distribution_version: " + cleanVer);
            }
            else
            {
                foreach (string line in preservedLines)
                {
                    sb.AppendLine(line);
                }
            }
            sb.AppendLine("installation_id: \"" + cleanId.Replace("\"", "") + "\"");
            if (!string.IsNullOrWhiteSpace(syncDir))
            {
                string cleanSync = syncDir.Trim().TrimEnd('\\').Replace("'", "''");
                sb.AppendLine("sync_dir: '" + cleanSync + "'");
            }

            File.WriteAllText(path, sb.ToString(), Utf8NoBom);
        }

        public static void ReadInstallationSyncInfo(string userDataDir, out string installId, out string syncDir)
        {
            installId = "";
            syncDir = "";
            try
            {
                string path = Path.Combine(userDataDir, "installation.yaml");
                if (!File.Exists(path)) return;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("installation_id:", StringComparison.Ordinal))
                    {
                        string v = line.Substring("installation_id:".Length).Trim().Trim('"', '\'');
                        if (!string.IsNullOrEmpty(v)) installId = v;
                    }
                    else if (line.StartsWith("sync_dir:", StringComparison.Ordinal))
                    {
                        string v = line.Substring("sync_dir:".Length).Trim();
                        if (v.Length >= 2 && v[0] == '\'' && v[v.Length - 1] == '\'')
                            v = v.Substring(1, v.Length - 2).Replace("''", "'");
                        else
                            v = v.Trim('"');
                        if (!string.IsNullOrEmpty(v)) syncDir = v;
                    }
                }
            }
            catch { }
        }

        public static bool ValidateGeneratedFiles(string userDataDir, out string report)
        {
            var sb = new StringBuilder();
            string[] yamlFiles = new string[]
            {
                "default.custom.yaml",
                "rime_ice.custom.yaml",
                "weasel.custom.yaml",
                "installation.yaml"
            };
            foreach (string name in yamlFiles)
            {
                string p = Path.Combine(userDataDir, name);
                if (!File.Exists(p))
                {
                    report = "Missing generated file: " + name;
                    return false;
                }
                string content = File.ReadAllText(p, Encoding.UTF8);
                string[] lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].Contains("\t"))
                    {
                        report = string.Format("Tab character found in {0} line {1}", name, i + 1);
                        return false;
                    }
                }
                sb.AppendLine(name + ": OK (" + lines.Length + " lines)");
            }

            string cp = Path.Combine(userDataDir, "custom_phrase.txt");
            if (!File.Exists(cp))
            {
                report = "Missing custom_phrase.txt";
                return false;
            }
            sb.AppendLine("custom_phrase.txt: OK");
            report = sb.ToString().TrimEnd();
            return true;
        }
    }
}
