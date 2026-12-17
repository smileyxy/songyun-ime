#include "theme.h"

namespace rime {

namespace {

std::wstring ToLowerTrim(std::wstring s) {
    while (!s.empty() && (s.front() == L' ' || s.front() == L'\t')) s.erase(s.begin());
    while (!s.empty() && (s.back() == L' ' || s.back() == L'\t')) s.pop_back();
    for (wchar_t& c : s) {
        if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c - L'A' + L'a');
    }
    return s;
}

} // namespace

const ThemeColors& LightTheme() {
    static const ThemeColors t = {
        false,
        RGB(246, 246, 243), // windowBg   #F6F6F3
        RGB(255, 255, 255), // surface    #FFFFFF
        RGB(249, 249, 247), // surfaceAlt #F9F9F7
        RGB(227, 228, 222), // hairline   #E3E4DE
        RGB(25, 28, 26),    // ink        #191C1A
        RGB(95, 102, 97),   // muted      #5F6661
        RGB(15, 122, 82),   // accent     #0F7A52
        RGB(12, 102, 68),   // accentHover#0C6644
        RGB(232, 244, 238), // accentSoft #E8F4EE
        RGB(11, 95, 63),    // accentInk  #0B5F3F
        RGB(229, 230, 223)  // pillTrack  #E5E6DF
    };
    return t;
}

const ThemeColors& DarkTheme() {
    static const ThemeColors t = {
        true,
        RGB(18, 21, 20),    // windowBg   #121514
        RGB(27, 33, 30),    // surface    #1B211E
        RGB(33, 40, 36),    // surfaceAlt #212824
        RGB(44, 53, 48),    // hairline   #2C3530
        RGB(238, 241, 239), // ink        #EEF1EF
        RGB(148, 159, 153), // muted      #949F99
        RGB(35, 181, 124),  // accent     #23B57C
        RGB(44, 201, 139),  // accentHover#2CC98B
        RGB(22, 49, 39),    // accentSoft #163127
        RGB(95, 224, 169),  // accentInk  #5FE0A9
        RGB(37, 45, 41)     // pillTrack  #252D29
    };
    return t;
}

bool IsSystemDarkMode() {
    HKEY hKey = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", 0, KEY_READ, &hKey) == ERROR_SUCCESS && hKey) {
        DWORD val = 1;
        DWORD sz = sizeof(val);
        DWORD type = 0;
        bool dark = false;
        if (RegQueryValueExW(hKey, L"AppsUseLightTheme", nullptr, &type, reinterpret_cast<BYTE*>(&val), &sz) == ERROR_SUCCESS && type == REG_DWORD) {
            dark = (val == 0);
        }
        RegCloseKey(hKey);
        return dark;
    }
    return false;
}

const ThemeColors& ResolveTheme(const std::wstring& uiThemeMode) {
    std::wstring m = ToLowerTrim(uiThemeMode);
    if (m == L"dark") return DarkTheme();
    if (m == L"light") return LightTheme();
    return IsSystemDarkMode() ? DarkTheme() : LightTheme();
}

PetSkinSyncSpec GetPetSkinSyncSpec(const std::wstring& themePreset, bool syncEnabled) {
    if (!syncEnabled) {
        return PetSkinSyncSpec{ false, 155.0f, 1.00f, 0.32f, 1.00f };
    }
    std::wstring p = ToLowerTrim(themePreset);
    if (p == L"apple_sequoia")  return PetSkinSyncSpec{ true, 211.0f, 1.28f, 0.46f, 0.90f };
    if (p == L"apple_glass")    return PetSkinSyncSpec{ true, 198.0f, 1.18f, 0.52f, 0.88f };
    if (p == L"apple_graphite") return PetSkinSyncSpec{ true, 220.0f, 0.08f, 0.30f, 1.00f };
    if (p == L"peach_blossom")  return PetSkinSyncSpec{ true,   7.0f, 1.32f, 0.62f, 0.78f };
    if (p == L"lilac_mist")     return PetSkinSyncSpec{ true, 254.0f, 1.26f, 0.61f, 0.80f };
    if (p == L"wechat")         return PetSkinSyncSpec{ true, 149.0f, 1.24f, 0.38f, 0.94f };
    return PetSkinSyncSpec{ false, 155.0f, 1.00f, 0.32f, 1.00f };
}

std::wstring GetThemePresetDisplayName(const std::wstring& themePreset) {
    std::wstring p = ToLowerTrim(themePreset);
    if (p == L"apple_sequoia")  return L"晴空磨砂";
    if (p == L"apple_glass")    return L"通透浅玻";
    if (p == L"apple_graphite") return L"深墨黑";
    if (p == L"warm_stone")     return L"暖石松绿";
    if (p == L"peach_blossom")  return L"蜜桃奶芙";
    if (p == L"lilac_mist")     return L"紫霞鸢尾";
    return L"翠影清绿";
}

ThemeColors ResolveThemeForSkin(const std::wstring& uiThemeMode, const std::wstring& themePreset, bool syncSkinColor) {
    ThemeColors base = ResolveTheme(uiThemeMode);
    if (!syncSkinColor) return base;

    std::wstring p = ToLowerTrim(themePreset);
    bool dk = base.isDark;
    if (p == L"apple_sequoia") {
        base.accent      = dk ? RGB(10, 132, 255)  : RGB(0, 122, 255);
        base.accentHover = dk ? RGB(44, 154, 255)  : RGB(0, 102, 214);
        base.accentSoft  = dk ? RGB(20, 42, 68)    : RGB(230, 242, 255);
        base.accentInk   = dk ? RGB(110, 185, 255) : RGB(0, 95, 204);
    } else if (p == L"apple_glass") {
        base.accent      = dk ? RGB(56, 189, 248)  : RGB(14, 165, 233);
        base.accentHover = dk ? RGB(92, 204, 252)  : RGB(2, 132, 199);
        base.accentSoft  = dk ? RGB(18, 44, 62)    : RGB(228, 246, 255);
        base.accentInk   = dk ? RGB(125, 211, 252) : RGB(3, 105, 161);
    } else if (p == L"apple_graphite") {
        base.accent      = dk ? RGB(130, 138, 148) : RGB(75, 85, 99);
        base.accentHover = dk ? RGB(152, 160, 170) : RGB(55, 65, 81);
        base.accentSoft  = dk ? RGB(46, 50, 56)    : RGB(235, 237, 240);
        base.accentInk   = dk ? RGB(215, 220, 226) : RGB(55, 65, 81);
    } else if (p == L"peach_blossom") {
        base.accent      = dk ? RGB(255, 138, 122) : RGB(244, 108, 92);
        base.accentHover = dk ? RGB(255, 162, 148) : RGB(224, 88, 74);
        base.accentSoft  = dk ? RGB(58, 34, 32)    : RGB(254, 238, 235);
        base.accentInk   = dk ? RGB(255, 172, 160) : RGB(196, 64, 52);
    } else if (p == L"lilac_mist") {
        base.accent      = dk ? RGB(167, 139, 250) : RGB(139, 108, 246);
        base.accentHover = dk ? RGB(186, 164, 255) : RGB(118, 86, 232);
        base.accentSoft  = dk ? RGB(44, 36, 68)    : RGB(240, 235, 254);
        base.accentInk   = dk ? RGB(196, 181, 253) : RGB(102, 72, 214);
    } else if (p == L"wechat") {
        base.accent      = dk ? RGB(34, 204, 114)  : RGB(7, 193, 96);
        base.accentHover = dk ? RGB(58, 218, 134)  : RGB(6, 166, 82);
        base.accentSoft  = dk ? RGB(20, 52, 36)    : RGB(230, 249, 238);
        base.accentInk   = dk ? RGB(102, 226, 158) : RGB(5, 140, 68);
    }
    return base;
}

UINT GetWindowDpiSafe(HWND hwnd) {
    using FnGetDpiForWindow = UINT(WINAPI*)(HWND);
    static FnGetDpiForWindow fn = reinterpret_cast<FnGetDpiForWindow>(
        GetProcAddress(GetModuleHandleW(L"user32.dll"), "GetDpiForWindow"));
    if (fn && hwnd) {
        UINT d = fn(hwnd);
        if (d >= 72) return d;
    }
    HDC dc = GetDC(hwnd);
    UINT dpi = dc ? static_cast<UINT>(GetDeviceCaps(dc, LOGPIXELSX)) : 96;
    if (dc) ReleaseDC(hwnd, dc);
    return (dpi >= 72) ? dpi : 96;
}

UINT GetPointDpiSafe(POINT pt) {
    HMONITOR hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
    using FnGetDpiForMonitor = HRESULT(WINAPI*)(HMONITOR, int, UINT*, UINT*);
    static FnGetDpiForMonitor fn = []() -> FnGetDpiForMonitor {
        HMODULE shcore = LoadLibraryW(L"shcore.dll");
        return shcore ? reinterpret_cast<FnGetDpiForMonitor>(GetProcAddress(shcore, "GetDpiForMonitor")) : nullptr;
    }();
    if (fn && hMon) {
        UINT dx = 96, dy = 96;
        if (SUCCEEDED(fn(hMon, 0, &dx, &dy)) && dx >= 72) {
            return dx;
        }
    }
    return GetWindowDpiSafe(nullptr);
}

float ScaleFromDpi(UINT dpi) {
    return (dpi >= 72) ? (static_cast<float>(dpi) / 96.0f) : 1.0f;
}

} // namespace rime
