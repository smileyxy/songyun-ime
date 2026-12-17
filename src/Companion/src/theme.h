#pragma once

#include <windows.h>
#include <d2d1.h>
#include <string>

namespace rime {

struct ThemeColors {
    bool isDark;
    COLORREF windowBg;
    COLORREF surface;
    COLORREF surfaceAlt;
    COLORREF hairline;
    COLORREF ink;
    COLORREF muted;
    COLORREF accent;
    COLORREF accentHover;
    COLORREF accentSoft;
    COLORREF accentInk;
    COLORREF pillTrack;
};

struct PetSkinSyncSpec {
    bool enabled;
    float targetH;
    float satMul;
    float baseL;
    float lightSlope;
};

const ThemeColors& LightTheme();
const ThemeColors& DarkTheme();
bool IsSystemDarkMode();
const ThemeColors& ResolveTheme(const std::wstring& uiThemeMode);
ThemeColors ResolveThemeForSkin(const std::wstring& uiThemeMode, const std::wstring& themePreset, bool syncSkinColor);
PetSkinSyncSpec GetPetSkinSyncSpec(const std::wstring& themePreset, bool syncEnabled);
std::wstring GetThemePresetDisplayName(const std::wstring& themePreset);

inline D2D1_COLOR_F ToD2D(COLORREF c, float alpha = 1.0f) {
    return D2D1::ColorF(
        static_cast<float>(GetRValue(c)) / 255.0f,
        static_cast<float>(GetGValue(c)) / 255.0f,
        static_cast<float>(GetBValue(c)) / 255.0f,
        alpha);
}

UINT GetWindowDpiSafe(HWND hwnd);
UINT GetPointDpiSafe(POINT pt);
float ScaleFromDpi(UINT dpi);

} // namespace rime
