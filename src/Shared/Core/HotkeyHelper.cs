// Canonical Rime / Win32 hotkey codec, display formatter, and pair-preset definitions (C# 5.0).
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public static class HotkeyHelper
    {
        public static readonly string[] PagePresetKeys = new string[]
        {
            "minus_equal", "comma_period", "bracket", "tab", "none"
        };

        public static readonly string[] PagePresetLabels = new string[]
        {
            "- / = 翻页（默认）",
            ", / . 翻页（逗号句号）",
            "[ / ] 翻页（中括号）",
            "Tab / Shift+Tab 翻页",
            "仅 PageUp / PageDown"
        };

        public static readonly string[] SelectCharPresetKeys = new string[]
        {
            "bracket", "comma_period", "minus_equal", "none"
        };

        public static readonly string[] SelectCharPresetLabels = new string[]
        {
            "[ / ] 以词定字（默认）",
            ", / . 以词定字（逗号句号）",
            "- / = 以词定字（减号等号）",
            "关闭以词定字"
        };

        private static readonly string[] SpecialKeys = new string[]
        {
            "Delete", "BackSpace", "Insert", "Home", "End", "Page_Up", "Page_Down",
            "Tab", "space", "grave", "minus", "equal", "bracketleft", "bracketright",
            "backslash", "semicolon", "apostrophe", "comma", "period", "slash"
        };

        public static string SanitizePagePreset(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < PagePresetKeys.Length; i++)
            {
                if (PagePresetKeys[i] == s) return s;
            }
            return "minus_equal";
        }

        public static string SanitizeSelectCharPreset(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < SelectCharPresetKeys.Length; i++)
            {
                if (SelectCharPresetKeys[i] == s) return s;
            }
            return "bracket";
        }

        public static bool ArePairPresetsConflicting(string pagePreset, string selectCharPreset)
        {
            string p = SanitizePagePreset(pagePreset);
            string c = SanitizeSelectCharPreset(selectCharPreset);
            if (p == "none" || p == "tab" || c == "none") return false;
            return p == c;
        }

        public static string GetSelectCharFirstKey(string selectCharPreset)
        {
            string c = SanitizeSelectCharPreset(selectCharPreset);
            if (c == "comma_period") return "comma";
            if (c == "minus_equal") return "minus";
            if (c == "none") return "";
            return "bracketleft";
        }

        public static string GetSelectCharLastKey(string selectCharPreset)
        {
            string c = SanitizeSelectCharPreset(selectCharPreset);
            if (c == "comma_period") return "period";
            if (c == "minus_equal") return "equal";
            if (c == "none") return "";
            return "bracketright";
        }

        public static string GetPairPresetDisplayName(string preset)
        {
            string p = (preset ?? "").Trim().ToLowerInvariant();
            if (p == "minus_equal") return "- / =";
            if (p == "comma_period") return ", / .";
            if (p == "bracket") return "[ / ]";
            if (p == "tab") return "Tab / Shift+Tab";
            return "关闭";
        }

        private static string CanonicalizeBaseKeyToken(string token)
        {
            string t = (token ?? "").Trim();
            if (t.Length == 0) return "";

            if (t.Length == 1)
            {
                char ch = t[0];
                if (ch >= 'a' && ch <= 'z') return new string(ch, 1);
                if (ch >= 'A' && ch <= 'Z') return new string(char.ToLowerInvariant(ch), 1);
                if (ch >= '0' && ch <= '9') return new string(ch, 1);
                return "";
            }

            if ((t[0] == 'f' || t[0] == 'F') && t.Length <= 3)
            {
                int fn;
                if (int.TryParse(t.Substring(1), out fn) && fn >= 1 && fn <= 12)
                {
                    return "F" + fn;
                }
            }

            string low = t.ToLowerInvariant();
            if (low == "del") return "Delete";
            if (low == "pgup" || low == "prior") return "Page_Up";
            if (low == "pgdn" || low == "next") return "Page_Down";
            if (low == "ins") return "Insert";
            if (low == "bs") return "BackSpace";

            for (int i = 0; i < SpecialKeys.Length; i++)
            {
                if (string.Equals(SpecialKeys[i], low, StringComparison.OrdinalIgnoreCase))
                {
                    return SpecialKeys[i];
                }
            }
            return "";
        }

        private static bool IsFunctionKeyToken(string baseKey)
        {
            if (string.IsNullOrEmpty(baseKey) || baseKey[0] != 'F') return false;
            int fn;
            return int.TryParse(baseKey.Substring(1), out fn) && fn >= 1 && fn <= 12;
        }

        public static string NormalizeCombo(string raw, bool requireCtrlOrAlt, bool allowFunctionWithoutMod, string fallback)
        {
            if (raw == null) return fallback;
            string trimmed = raw.Trim();
            if (trimmed.Length == 0) return "";

            string[] parts = trimmed.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            bool hasCtrl = false;
            bool hasAlt = false;
            bool hasShift = false;
            string baseKey = "";

            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                if (tok.Length == 0) continue;
                string low = tok.ToLowerInvariant();
                if (low == "ctrl" || low == "control" || low == "control_l" || low == "control_r")
                {
                    hasCtrl = true;
                }
                else if (low == "alt" || low == "meta" || low == "alt_l" || low == "alt_r")
                {
                    hasAlt = true;
                }
                else if (low == "shift" || low == "shift_l" || low == "shift_r")
                {
                    hasShift = true;
                }
                else
                {
                    if (!string.IsNullOrEmpty(baseKey)) return fallback;
                    baseKey = CanonicalizeBaseKeyToken(tok);
                    if (string.IsNullOrEmpty(baseKey)) return fallback;
                }
            }

            if (string.IsNullOrEmpty(baseKey)) return fallback;
            bool isFn = IsFunctionKeyToken(baseKey);
            if (!hasCtrl && !hasAlt)
            {
                if (requireCtrlOrAlt)
                {
                    if (!(allowFunctionWithoutMod && isFn)) return fallback;
                }
            }

            var sb = new StringBuilder();
            if (hasCtrl) sb.Append("Control+");
            if (hasAlt) sb.Append("Alt+");
            if (hasShift) sb.Append("Shift+");
            sb.Append(baseKey);
            return sb.ToString();
        }

        public static bool FromWinFormsKey(
            Keys keyData,
            bool requireCtrlOrAlt,
            bool allowFunctionWithoutMod,
            out string canonical,
            out string errorMsg)
        {
            canonical = "";
            errorMsg = "";

            Keys keyCode = keyData & Keys.KeyCode;
            if (keyCode == Keys.None ||
                keyCode == Keys.ControlKey || keyCode == Keys.LControlKey || keyCode == Keys.RControlKey ||
                keyCode == Keys.ShiftKey || keyCode == Keys.LShiftKey || keyCode == Keys.RShiftKey ||
                keyCode == Keys.Menu || keyCode == Keys.LMenu || keyCode == Keys.RMenu ||
                keyCode == Keys.LWin || keyCode == Keys.RWin || keyCode == Keys.Apps ||
                keyCode == Keys.Capital || keyCode == Keys.NumLock || keyCode == Keys.Scroll)
            {
                errorMsg = "请继续按下主键完成组合";
                return false;
            }

            if (keyCode == Keys.Escape || keyCode == Keys.Return || keyCode == Keys.Enter)
            {
                errorMsg = "Esc 与回车为保留控制键，不可设为快捷键";
                return false;
            }

            bool hasCtrl = (keyData & Keys.Control) == Keys.Control;
            bool hasAlt = (keyData & Keys.Alt) == Keys.Alt;
            bool hasShift = (keyData & Keys.Shift) == Keys.Shift;

            string baseKey = WinFormsKeyCodeToToken(keyCode);
            if (string.IsNullOrEmpty(baseKey))
            {
                errorMsg = "暂不支持该按键，请使用字母、数字、功能键或常用符号键";
                return false;
            }

            bool isFn = IsFunctionKeyToken(baseKey);
            if (requireCtrlOrAlt && !hasCtrl && !hasAlt && !(allowFunctionWithoutMod && isFn))
            {
                errorMsg = allowFunctionWithoutMod
                    ? "请包含 Ctrl / Alt 修饰键，或使用 F1–F12 功能键"
                    : "请至少搭配 Ctrl 或 Alt 修饰键（避免影响正常打字）";
                return false;
            }

            var sb = new StringBuilder();
            if (hasCtrl) sb.Append("Control+");
            if (hasAlt) sb.Append("Alt+");
            if (hasShift) sb.Append("Shift+");
            sb.Append(baseKey);
            canonical = sb.ToString();
            return true;
        }

        private static string WinFormsKeyCodeToToken(Keys kc)
        {
            if (kc >= Keys.A && kc <= Keys.Z)
            {
                return new string((char)('a' + ((int)kc - (int)Keys.A)), 1);
            }
            if (kc >= Keys.D0 && kc <= Keys.D9)
            {
                return new string((char)('0' + ((int)kc - (int)Keys.D0)), 1);
            }
            if (kc >= Keys.NumPad0 && kc <= Keys.NumPad9)
            {
                return new string((char)('0' + ((int)kc - (int)Keys.NumPad0)), 1);
            }
            if (kc >= Keys.F1 && kc <= Keys.F12)
            {
                return "F" + (((int)kc - (int)Keys.F1) + 1);
            }
            switch (kc)
            {
                case Keys.Delete: return "Delete";
                case Keys.Back: return "BackSpace";
                case Keys.Insert: return "Insert";
                case Keys.Home: return "Home";
                case Keys.End: return "End";
                case Keys.PageUp: return "Page_Up";
                case Keys.PageDown: return "Page_Down";
                case Keys.Tab: return "Tab";
                case Keys.Space: return "space";
                case Keys.Oemtilde: return "grave";
                case Keys.OemMinus: return "minus";
                case Keys.Oemplus: return "equal";
                case Keys.OemOpenBrackets: return "bracketleft";
                case Keys.OemCloseBrackets: return "bracketright";
                case Keys.OemPipe: return "backslash";
                case Keys.OemSemicolon: return "semicolon";
                case Keys.OemQuotes: return "apostrophe";
                case Keys.Oemcomma: return "comma";
                case Keys.OemPeriod: return "period";
                case Keys.OemQuestion: return "slash";
                default: return "";
            }
        }

        public static string FormatDisplay(string canonical)
        {
            if (string.IsNullOrWhiteSpace(canonical)) return "未设置";
            string norm = NormalizeCombo(canonical, false, true, "");
            if (string.IsNullOrEmpty(norm)) return "未设置";

            string[] parts = norm.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append('+');
                string p = parts[i];
                if (p == "Control") sb.Append("Ctrl");
                else if (p == "Alt") sb.Append("Alt");
                else if (p == "Shift") sb.Append("Shift");
                else sb.Append(FormatBaseKeyDisplay(p));
            }
            return sb.ToString();
        }

        private static string FormatBaseKeyDisplay(string key)
        {
            if (key.Length == 1 && key[0] >= 'a' && key[0] <= 'z')
            {
                return new string(char.ToUpperInvariant(key[0]), 1);
            }
            switch (key)
            {
                case "Delete": return "Delete";
                case "BackSpace": return "Backspace";
                case "Page_Up": return "PageUp";
                case "Page_Down": return "PageDown";
                case "space": return "Space";
                case "grave": return "`";
                case "minus": return "-";
                case "equal": return "=";
                case "bracketleft": return "[";
                case "bracketright": return "]";
                case "backslash": return "\\";
                case "semicolon": return ";";
                case "apostrophe": return "'";
                case "comma": return ",";
                case "period": return ".";
                case "slash": return "/";
                default: return key;
            }
        }

        public static List<string> ExpandRimeAcceptKeys(string canonical)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(canonical)) return list;
            string norm = NormalizeCombo(canonical, false, true, "");
            if (string.IsNullOrEmpty(norm)) return list;

            list.Add(norm);
            int lastPlus = norm.LastIndexOf('+');
            string prefix = lastPlus >= 0 ? norm.Substring(0, lastPlus + 1) : "";
            string baseKey = lastPlus >= 0 ? norm.Substring(lastPlus + 1) : norm;

            bool hasShift = prefix.IndexOf("Shift+", StringComparison.Ordinal) >= 0;
            if (!hasShift) return list;

            string shiftedKey = GetShiftedRimeKeysym(baseKey);
            if (!string.IsNullOrEmpty(shiftedKey) && !string.Equals(shiftedKey, baseKey, StringComparison.Ordinal))
            {
                list.Add(prefix + shiftedKey);
            }
            return list;
        }

        private static string GetShiftedRimeKeysym(string baseKey)
        {
            if (baseKey.Length == 1 && baseKey[0] >= 'a' && baseKey[0] <= 'z')
            {
                return new string(char.ToUpperInvariant(baseKey[0]), 1);
            }
            switch (baseKey)
            {
                case "0": return "parenright";
                case "1": return "exclam";
                case "2": return "at";
                case "3": return "numbersign";
                case "4": return "dollar";
                case "5": return "percent";
                case "6": return "asciicircum";
                case "7": return "ampersand";
                case "8": return "asterisk";
                case "9": return "parenleft";
                case "grave": return "asciitilde";
                case "minus": return "underscore";
                case "equal": return "plus";
                case "bracketleft": return "braceleft";
                case "bracketright": return "braceright";
                case "backslash": return "bar";
                case "semicolon": return "colon";
                case "apostrophe": return "quotedbl";
                case "comma": return "less";
                case "period": return "greater";
                case "slash": return "question";
                default: return "";
            }
        }

        public static bool TryParseToWin32(string canonical, out uint modifiers, out uint vk)
        {
            modifiers = 0u;
            vk = 0u;
            if (string.IsNullOrWhiteSpace(canonical)) return false;
            string norm = NormalizeCombo(canonical, false, true, "");
            if (string.IsNullOrEmpty(norm)) return false;

            string[] parts = norm.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            string baseKey = "";
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p == "Control") modifiers |= 0x0002u;      // MOD_CONTROL
                else if (p == "Alt") modifiers |= 0x0001u;     // MOD_ALT
                else if (p == "Shift") modifiers |= 0x0004u;   // MOD_SHIFT
                else baseKey = p;
            }
            if (string.IsNullOrEmpty(baseKey)) return false;
            vk = TokenToWin32Vk(baseKey);
            return vk != 0u;
        }

        private static uint TokenToWin32Vk(string baseKey)
        {
            if (baseKey.Length == 1)
            {
                char ch = baseKey[0];
                if (ch >= 'a' && ch <= 'z') return (uint)('A' + (ch - 'a'));
                if (ch >= '0' && ch <= '9') return (uint)ch;
            }
            if (IsFunctionKeyToken(baseKey))
            {
                int fn;
                if (int.TryParse(baseKey.Substring(1), out fn) && fn >= 1 && fn <= 12)
                {
                    return (uint)(0x70 + (fn - 1));
                }
            }
            switch (baseKey)
            {
                case "Delete": return 0x2Eu;
                case "BackSpace": return 0x08u;
                case "Insert": return 0x2Du;
                case "Home": return 0x24u;
                case "End": return 0x23u;
                case "Page_Up": return 0x21u;
                case "Page_Down": return 0x22u;
                case "Tab": return 0x09u;
                case "space": return 0x20u;
                case "grave": return 0xC0u;
                case "minus": return 0xBDu;
                case "equal": return 0xBBu;
                case "bracketleft": return 0xDBu;
                case "bracketright": return 0xDDu;
                case "backslash": return 0xDCu;
                case "semicolon": return 0xBAu;
                case "apostrophe": return 0xDEu;
                case "comma": return 0xBCu;
                case "period": return 0xBEu;
                case "slash": return 0xBFu;
                default: return 0u;
            }
        }
    }
}
