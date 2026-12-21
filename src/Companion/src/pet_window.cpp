#include "pet_window.h"
#include "product_identity.h"
#include <shellapi.h>
#include <wtsapi32.h>
#include <algorithm>
#include <cmath>
#include <cstdlib>

#ifndef WM_DPICHANGED
#define WM_DPICHANGED 0x02E0
#endif

namespace rime {

namespace {
constexpr wchar_t kPetClassName[] = L"RimeCompanionPetWindow";
constexpr UINT_PTR kTimerPetTick = 1;
constexpr UINT_PTR kTimerSingleClick = 2;
constexpr UINT_PTR kTimerSaveSize = 3;
constexpr UINT kWmForegroundRecheck = WM_APP + 21;
constexpr float kPetHeightRatio = 138.0f / 108.0f;

enum PetMenuId : UINT {
    IDM_PET_UPDATE             = 1000,
    IDM_PET_POPOVER            = 1001,
    IDM_PET_MANAGER            = 1002,
    IDM_PET_SHUANG             = 1003,
    IDM_PET_SONGQING           = 1004,
    IDM_PET_SIZE_S             = 1011,
    IDM_PET_SIZE_M             = 1012,
    IDM_PET_SIZE_L             = 1013,
    IDM_PET_DOCK               = 1005,
    IDM_PET_SYNC_COLOR         = 1008,
    IDM_PET_HIDE               = 1006,
    IDM_PET_EXIT               = 1007,
    IDM_PET_FESTIVAL_EGG       = 1020,
    IDM_PET_COSTUME_AUTO       = 1021,
    IDM_PET_COSTUME_BASE       = 1100,
    IDM_PET_FREQ_BASE          = 1200
};

PetExpr CostumeKeyToRestExpr(const std::wstring& costume) {
    std::wstring c = SanitizePetCostume(costume);
    for (int i = 0; i < kPetCostumeCount; ++i) {
        if (c == kPetCostumeTable[i].key) return kPetCostumeTable[i].restExpr;
    }
    return PetExpr::Idle;
}

bool IsWindowCloakedSafe(HWND hwnd) {
    if (!hwnd) return false;
    using FnDwmGetAttr = HRESULT(WINAPI*)(HWND, DWORD, PVOID, DWORD);
    static FnDwmGetAttr s_fnDwmGetAttr = nullptr;
    static bool s_resolved = false;
    if (!s_resolved) {
        s_resolved = true;
        HMODULE hDwm = GetModuleHandleW(L"dwmapi.dll");
        if (!hDwm) hDwm = LoadLibraryW(L"dwmapi.dll");
        if (hDwm) {
            s_fnDwmGetAttr = reinterpret_cast<FnDwmGetAttr>(GetProcAddress(hDwm, "DwmGetWindowAttribute"));
        }
    }
    if (!s_fnDwmGetAttr) return false;
    BOOL cloaked = FALSE;
    if (SUCCEEDED(s_fnDwmGetAttr(hwnd, 14 /*DWMWA_CLOAKED*/, &cloaked, sizeof(cloaked)))) {
        return cloaked != FALSE;
    }
    return false;
}

bool HasSavedPetPosition(int x, int y) {
    return !(x == -1 && y == -1);
}

constexpr LONG kExNoRedirectionBitmap = 0x00200000L;

wchar_t FoldAsciiLower(wchar_t ch) {
    return (ch >= L'A' && ch <= L'Z') ? static_cast<wchar_t>(ch + (L'a' - L'A')) : ch;
}

bool EqualsIgnoreCase(const wchar_t* a, const wchar_t* b) {
    if (!a || !b) return false;
    while (*a && *b) {
        if (FoldAsciiLower(*a) != FoldAsciiLower(*b)) return false;
        ++a;
        ++b;
    }
    return *a == L'\0' && *b == L'\0';
}

bool StartsWithIgnoreCase(const wchar_t* s, const wchar_t* prefix) {
    if (!s || !prefix) return false;
    while (*prefix) {
        if (*s == L'\0' || FoldAsciiLower(*s) != FoldAsciiLower(*prefix)) return false;
        ++s;
        ++prefix;
    }
    return true;
}

bool ContainsIgnoreCase(const wchar_t* hay, const wchar_t* needle) {
    if (!hay || !needle || needle[0] == L'\0') return false;
    for (const wchar_t* p = hay; *p != L'\0'; ++p) {
        if (StartsWithIgnoreCase(p, needle)) return true;
    }
    return false;
}

bool RegisterPetClass() {
    static bool registered = false;
    if (registered) return true;
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = &PetWindow::WndProcStatic;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.hCursor = LoadCursorW(nullptr, IDC_HAND);
    wc.lpszClassName = kPetClassName;
    wc.style = 0;
    registered = (RegisterClassExW(&wc) != 0 || GetLastError() == ERROR_CLASS_ALREADY_EXISTS);
    return registered;
}

} // namespace

PetWindow* PetWindow::s_activeForHook = nullptr;

PetWindow::PetWindow(ID2D1Factory* d2d, IDWriteFactory* dwrite, SpriteBank& sprites, PetHostCallbacks callbacks)
    : _d2d(d2d), _dwrite(dwrite), _sprites(sprites), _cb(std::move(callbacks)) {}

bool PetWindow::IsStrictDoubleClick(DWORD firstDownMs, DWORD secondDownMs, POINT firstPt, POINT secondPt, DWORD maxIntervalMs) {
    DWORD elapsed = secondDownMs - firstDownMs;
    if (elapsed > maxIntervalMs) return false;
    if (std::abs(secondPt.x - firstPt.x) > kDoubleClickMaxDistPx) return false;
    if (std::abs(secondPt.y - firstPt.y) > kDoubleClickMaxDistPx) return false;
    return true;
}

bool PetWindow::MatchesWeaselPanelSignature(LONG style, LONG exStyle, const wchar_t* className, int titleLen) {
    if ((style & WS_POPUP) == 0) return false;
    constexpr LONG kReqEx = WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
    if ((exStyle & kReqEx) != kReqEx) return false;
    if (!className || className[0] == L'\0') return false;

    // Branch A: Weasel 0.18.0+ DirectComposition panel (WeaselPanel + WS_EX_NOREDIRECTIONBITMAP)
    if (EqualsIgnoreCase(className, L"WeaselPanel") ||
        (ContainsIgnoreCase(className, L"weasel") && !StartsWithIgnoreCase(className, L"RimeCompanion"))) {
        if ((exStyle & (kExNoRedirectionBitmap | WS_EX_LAYERED | WS_EX_TRANSPARENT)) == 0) return false;
        return titleLen >= 0 && titleLen <= 64;
    }

    // Branch B: Weasel <= 0.17.x ATL layered candidate window
    if (className[0] == L'A' && className[1] == L'T' && className[2] == L'L' && className[3] == L':') {
        if ((exStyle & (WS_EX_LAYERED | WS_EX_TRANSPARENT)) == 0) return false;
        return titleLen == 0;
    }

    return false;
}

bool PetWindow::MatchesGenericCandidatePopupSignature(LONG style, LONG exStyle, const wchar_t* className, int titleLen) {
    if ((style & WS_POPUP) == 0) return false;
    constexpr LONG kReqEx = WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
    if ((exStyle & kReqEx) != kReqEx) return false;
    if ((exStyle & (kExNoRedirectionBitmap | WS_EX_LAYERED | WS_EX_TRANSPARENT)) == 0) return false;
    if (!className || className[0] == L'\0') return false;
    if (titleLen < 0 || titleLen > 64) return false;

    if (StartsWithIgnoreCase(className, L"RimeCompanion") ||
        EqualsIgnoreCase(className, L"tooltips_class32") ||
        EqualsIgnoreCase(className, L"CiceroUIWndFrame") ||
        EqualsIgnoreCase(className, L"#32768") ||
        EqualsIgnoreCase(className, L"SysShadow") ||
        EqualsIgnoreCase(className, L"MSCTFIME UI") ||
        EqualsIgnoreCase(className, L"IME") ||
        EqualsIgnoreCase(className, L"NotifyIconOverflowWindow") ||
        EqualsIgnoreCase(className, L"Shell_TrayWnd") ||
        EqualsIgnoreCase(className, L"TaskListThumbnailWnd") ||
        EqualsIgnoreCase(className, L"Xaml_WindowedPopupClass") ||
        EqualsIgnoreCase(className, L"Windows.UI.Core.CoreWindow")) {
        return false;
    }

    return true;
}

bool PetWindow::IsNormalOccludingWindow(LONG style, LONG exStyle, bool visible, bool iconic, bool cloaked, bool sameProcess, const wchar_t* className) {
    if (!visible || iconic || cloaked || sameProcess) return false;
    if ((exStyle & WS_EX_TOPMOST) != 0) return false;
    if ((style & WS_CHILD) != 0) return false;
    if (className && className[0] != L'\0') {
        if (EqualsIgnoreCase(className, L"Progman") ||
            EqualsIgnoreCase(className, L"WorkerW") ||
            EqualsIgnoreCase(className, L"Shell_TrayWnd") ||
            EqualsIgnoreCase(className, L"Shell_SecondaryTrayWnd") ||
            EqualsIgnoreCase(className, L"EdgeUiInputTopWndClass") ||
            EqualsIgnoreCase(className, L"IME") ||
            EqualsIgnoreCase(className, L"MSCTFIME UI") ||
            EqualsIgnoreCase(className, L"Default IME")) {
            return false;
        }
    }
    return true;
}

bool PetWindow::IsWindowCoveringMonitorAsFullscreen(const RECT& winRect, const RECT& monitorRect, const RECT& workRect, LONG style, bool isZoomed, const wchar_t* className, bool qunsReportsFullscreen) {
    (void)workRect;
    if (className && className[0] != L'\0') {
        if (EqualsIgnoreCase(className, L"Progman") ||
            EqualsIgnoreCase(className, L"WorkerW") ||
            EqualsIgnoreCase(className, L"Shell_TrayWnd") ||
            EqualsIgnoreCase(className, L"Shell_SecondaryTrayWnd") ||
            EqualsIgnoreCase(className, L"TaskListThumbnailWnd") ||
            EqualsIgnoreCase(className, L"NotifyIconOverflowWindow") ||
            EqualsIgnoreCase(className, L"RimeCompanionPetWindow") ||
            EqualsIgnoreCase(className, L"RimeWeaselNativePopoverWnd")) {
            return false;
        }
    }
    bool coversMonitor = (winRect.left <= monitorRect.left &&
                          winRect.top <= monitorRect.top &&
                          winRect.right >= monitorRect.right &&
                          winRect.bottom >= monitorRect.bottom);
    if (!coversMonitor) return false;
    if (!qunsReportsFullscreen && isZoomed &&
        ((style & WS_CAPTION) == WS_CAPTION) &&
        ((style & WS_THICKFRAME) != 0)) {
        return false;
    }
    return true;
}

bool PetWindow::QueryIsFullscreenOnPetMonitor() const {
    POINT petCenter{ _anchorX + _winW / 2, _anchorY + _winH / 2 };
    HMONITOR petMon = MonitorFromPoint(petCenter, MONITOR_DEFAULTTONEAREST);
    MONITORINFO petMi{ sizeof(petMi) };
    if (!GetMonitorInfoW(petMon, &petMi)) {
        petMi.rcMonitor = RECT{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
        petMi.rcWork = petMi.rcMonitor;
    }

    QUERY_USER_NOTIFICATION_STATE quns = QUNS_ACCEPTS_NOTIFICATIONS;
    bool qunsFull = false;
    bool qunsExclusive = false;
    if (SUCCEEDED(SHQueryUserNotificationState(&quns))) {
        qunsFull = (quns == QUNS_BUSY || quns == QUNS_RUNNING_D3D_FULL_SCREEN || quns == QUNS_PRESENTATION_MODE);
        qunsExclusive = (quns == QUNS_RUNNING_D3D_FULL_SCREEN || quns == QUNS_PRESENTATION_MODE);
    }

    HWND fg = GetForegroundWindow();
    if (!fg || !IsWindowVisible(fg) || IsIconic(fg) || IsWindowCloakedSafe(fg)) {
        return qunsExclusive;
    }
    DWORD fgPid = 0;
    GetWindowThreadProcessId(fg, &fgPid);
    if (fgPid == GetCurrentProcessId()) {
        return false;
    }
    HMONITOR fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
    if (fgMon != petMon) {
        return false;
    }
    RECT fgRect{};
    if (!GetWindowRect(fg, &fgRect)) {
        return qunsExclusive;
    }
    LONG fgStyle = GetWindowLongW(fg, GWL_STYLE);
    bool fgZoomed = (IsZoomed(fg) == TRUE);
    wchar_t fgCls[64]{};
    GetClassNameW(fg, fgCls, ARRAYSIZE(fgCls));
    return IsWindowCoveringMonitorAsFullscreen(fgRect, petMi.rcMonitor, petMi.rcWork, fgStyle, fgZoomed, fgCls, qunsFull);
}

bool PetWindow::HasVisibleNormalWindowAbove() const {
    if (!_hwnd || !IsWindowVisible(_hwnd)) return false;
    LONG selfEx = GetWindowLongW(_hwnd, GWL_EXSTYLE);
    if ((selfEx & WS_EX_TOPMOST) == 0) return true;

    DWORD selfPid = GetCurrentProcessId();
    int steps = 0;
    for (HWND h = GetWindow(_hwnd, GW_HWNDPREV); h != nullptr && steps < 256; h = GetWindow(h, GW_HWNDPREV), ++steps) {
        if (!IsWindowVisible(h)) continue;
        LONG ex = GetWindowLongW(h, GWL_EXSTYLE);
        if ((ex & WS_EX_TOPMOST) != 0) continue;
        RECT rc{};
        if (!GetWindowRect(h, &rc)) continue;
        if ((rc.right - rc.left) <= 2 || (rc.bottom - rc.top) <= 2) continue;
        LONG st = GetWindowLongW(h, GWL_STYLE);
        DWORD pid = 0;
        GetWindowThreadProcessId(h, &pid);
        bool cloaked = IsWindowCloakedSafe(h);
        bool iconic = (IsIconic(h) == TRUE);
        wchar_t cls[64]{};
        GetClassNameW(h, cls, ARRAYSIZE(cls));
        if (IsNormalOccludingWindow(st, ex, true, iconic, cloaked, pid == selfPid, cls)) {
            return true;
        }
    }
    return false;
}

void PetWindow::EnsureTopmostZOrder(bool forceReassert) {
    if (!_hwnd || _hiddenByFullscreen || _lockedSession || _displayOff || !IsWindowVisible(_hwnd)) return;
    if (!forceReassert && !HasVisibleNormalWindowAbove()) return;

    constexpr UINT kFlags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOREDRAW;
    SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, kFlags);
    if (HasVisibleNormalWindowAbove()) {
        // Recover from Windows win32k split-topmost sticky bit where WS_EX_TOPMOST stays set below normal windows.
        SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, kFlags);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, kFlags);
    }

    if (_cb.getPopoverHwnd) {
        HWND popHwnd = _cb.getPopoverHwnd();
        if (popHwnd && IsWindow(popHwnd) && IsWindowVisible(popHwnd)) {
            SetWindowPos(popHwnd, HWND_TOPMOST, 0, 0, 0, 0, kFlags);
        }
    }
}

DWORD PetWindow::EffectiveDoubleClickMaxMs() const {
    DWORD sysDbl = GetDoubleClickTime();
    return (sysDbl > 0 && sysDbl < kDoubleClickMaxMs) ? sysDbl : kDoubleClickMaxMs;
}

void PetWindow::CancelPendingSingleClick() {
    _hasPendingClick = false;
    if (_hwnd) {
        KillTimer(_hwnd, kTimerSingleClick);
    }
}

PetWindow::~PetWindow() {
    StopAndDestroy();
}

void CALLBACK PetWindow::WinEventProcStatic(HWINEVENTHOOK, DWORD, HWND, LONG, LONG, DWORD, DWORD) {
    if (s_activeForHook && s_activeForHook->_hwnd) {
        PostMessageW(s_activeForHook->_hwnd, kWmForegroundRecheck, 0, 0);
    }
}

LRESULT CALLBACK PetWindow::WndProcStatic(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    PetWindow* self = nullptr;
    if (msg == WM_NCCREATE) {
        auto cs = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = reinterpret_cast<PetWindow*>(cs->lpCreateParams);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        self->_hwnd = hwnd;
    } else {
        self = reinterpret_cast<PetWindow*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    }
    return self ? self->WndProc(msg, wParam, lParam) : DefWindowProcW(hwnd, msg, wParam, lParam);
}

bool PetWindow::EnsureWindowCreated() {
    if (_hwnd) return true;
    if (!RegisterPetClass()) return false;

    POINT dpiProbe = HasSavedPetPosition(_state.petPosX, _state.petPosY)
        ? POINT{ _state.petPosX, _state.petPosY }
        : POINT{ 0, 0 };
    _dpi = GetPointDpiSafe(dpiProbe);
    float s = ScaleFromDpi(_dpi);
    int baseSz = SanitizePetSizePx(_state.petSizePx);
    _winW = static_cast<int>(baseSz * s + 0.5f);
    _winH = static_cast<int>(baseSz * kPetHeightRatio * s + 0.5f);

    HWND h = CreateWindowExW(
        WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
        kPetClassName,
        kPetWindowTitleZh,
        WS_POPUP,
        0, 0, _winW, _winH,
        nullptr, nullptr, GetModuleHandleW(nullptr), this);
    if (!h) return false;

    s_activeForHook = this;
    _fgHook = SetWinEventHook(
        EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
        nullptr, &PetWindow::WinEventProcStatic, 0, 0,
        WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

    _wtsRegistered = (WTSRegisterSessionNotification(_hwnd, NOTIFY_FOR_THIS_SESSION) == TRUE);

    using FnRegPower = HPOWERNOTIFY(WINAPI*)(HANDLE, LPCGUID, DWORD);
    auto fnReg = reinterpret_cast<FnRegPower>(GetProcAddress(GetModuleHandleW(L"user32.dll"), "RegisterPowerSettingNotification"));
    if (fnReg) {
        static const GUID kGuidConsoleDisplayState = { 0x6fe69556, 0x704a, 0x47a0, { 0x8f, 0x24, 0xc2, 0x8d, 0x93, 0x6f, 0xda, 0x47 } };
        _powerNotify = fnReg(_hwnd, &kGuidConsoleDisplayState, DEVICE_NOTIFY_WINDOW_HANDLE);
    }
    return true;
}

void PetWindow::ReleaseD2DFestivalBitmap() {
    if (_festBmp) {
        _festBmp->Release();
        _festBmp = nullptr;
    }
    _gpuFestKey.clear();
}

void PetWindow::ReleaseD2DFrameBitmaps() {
    for (int i = 0; i < kPetStripFrameCount; ++i) {
        if (_frameBmps[i]) {
            _frameBmps[i]->Release();
            _frameBmps[i] = nullptr;
        }
    }
    _gpuSkinKey.clear();
    ReleaseD2DFestivalBitmap();
}

void PetWindow::ReleaseD2DSurface() {
    ReleaseD2DFrameBitmaps();
    if (_bubbleFmt) { _bubbleFmt->Release(); _bubbleFmt = nullptr; }
    if (_partFmt)   { _partFmt->Release();   _partFmt = nullptr; }
    if (_brush)     { _brush->Release();     _brush = nullptr; }
    if (_rt)        { _rt->Release();        _rt = nullptr; }
    if (_memDc) {
        if (_oldBmp) SelectObject(_memDc, _oldBmp);
        if (_dibBmp) DeleteObject(_dibBmp);
        DeleteDC(_memDc);
        _memDc = nullptr;
        _dibBmp = nullptr;
        _oldBmp = nullptr;
        _dibBits = nullptr;
    }
    _dibW = 0;
    _dibH = 0;
}

bool PetWindow::EnsureD2DSurface(int wPx, int hPx) {
    if (wPx <= 0 || hPx <= 0 || !_d2d || !_dwrite) return false;
    if (_rt && _dibW == wPx && _dibH == hPx) return true;

    ReleaseD2DSurface();

    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = wPx;
    bmi.bmiHeader.biHeight = -hPx; // top-down DIB
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    HDC screenDc = GetDC(nullptr);
    _memDc = CreateCompatibleDC(screenDc);
    void* bits = nullptr;
    _dibBmp = CreateDIBSection(screenDc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
    ReleaseDC(nullptr, screenDc);

    if (!_memDc || !_dibBmp || !bits) {
        ReleaseD2DSurface();
        return false;
    }
    _oldBmp = SelectObject(_memDc, _dibBmp);
    _dibBits = static_cast<uint8_t*>(bits);
    _dibW = wPx;
    _dibH = hPx;

    D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties(
        D2D1_RENDER_TARGET_TYPE_DEFAULT,
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
        96.0f, 96.0f);
    if (FAILED(_d2d->CreateDCRenderTarget(&props, &_rt)) || !_rt) {
        ReleaseD2DSurface();
        return false;
    }
    _rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
    if (FAILED(_rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), &_brush)) || !_brush) {
        ReleaseD2DSurface();
        return false;
    }

    float fontDip = std::max(10.0f, 13.0f * (static_cast<float>(wPx) / 108.0f));
    _dwrite->CreateTextFormat(
        L"Microsoft YaHei UI", nullptr,
        DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
        fontDip, L"zh-CN", &_partFmt);
    float bDip = std::max(8.5f, 10.2f * (static_cast<float>(wPx) / 108.0f));
    if (SUCCEEDED(_dwrite->CreateTextFormat(
            L"Microsoft YaHei UI", nullptr,
            DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
            bDip, L"zh-CN", &_bubbleFmt)) && _bubbleFmt) {
        _bubbleFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        _bubbleFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        _bubbleFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        DWRITE_TRIMMING trim{};
        trim.granularity = DWRITE_TRIMMING_GRANULARITY_CHARACTER;
        _bubbleFmt->SetTrimming(&trim, nullptr);
    }
    return true;
}

bool PetWindow::EnsureD2DFrameBitmaps(const std::wstring& skin, const std::wstring& themePreset, bool syncSkinColor) {
    if (!_rt) return false;
    std::wstring clean = (skin == L"3b") ? L"3b" : L"3a";
    PetSkinSyncSpec spec = GetPetSkinSyncSpec(themePreset, syncSkinColor);
    std::wstring targetKey = clean + L"|" + (spec.enabled ? themePreset : L"orig");
    if (_gpuSkinKey == targetKey && _frameBmps[0]) return true;

    ReleaseD2DFrameBitmaps();
    if (!_sprites.EnsurePetSkin(clean, themePreset, syncSkinColor)) return false;

    for (int i = 0; i < kPetStripFrameCount; ++i) {
        const SpriteBuffer* sb = _sprites.GetPetFrame(i);
        if (!sb || sb->pbgra.empty()) continue;
        D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
            96.0f, 96.0f);
        _rt->CreateBitmap(D2D1::SizeU(sb->width, sb->height), sb->pbgra.data(), sb->width * 4, &bp, &_frameBmps[i]);
    }
    _gpuSkinKey = targetKey;
    _sprites.ReleasePetCpuBuffers();
    _sprites.ReleaseWicFactory();
    return _frameBmps[0] != nullptr;
}

bool PetWindow::EnsureD2DFestivalBitmap(const std::wstring& skin, PetFestival activeFest, const std::wstring& themePreset, bool syncSkinColor) {
    if (activeFest == PetFestival::None) {
        ReleaseD2DFestivalBitmap();
        _sprites.ReleaseFestivalFrame();
        return false;
    }
    if (!_rt) return false;
    std::wstring clean = (skin == L"3b") ? L"3b" : L"3a";
    bool is3a = (clean == L"3a");
    int festIdx = static_cast<int>(activeFest);
    if (festIdx < 0 || festIdx >= kPetFestivalCount) return false;
    PetColorSyncPolicy pol = is3a ? kFestivalTable[festIdx].colorSync3a : kFestivalTable[festIdx].colorSync3b;
    PetSkinSyncSpec spec = GetPetSkinSyncSpec(themePreset, syncSkinColor);
    bool applySync = (spec.enabled && pol != PetColorSyncPolicy::None);
    std::wstring targetKey = clean + L"|" + std::to_wstring(festIdx) + L"|" + (applySync ? themePreset : L"orig");
    if (_gpuFestKey == targetKey && _festBmp) return true;

    ReleaseD2DFestivalBitmap();
    if (!_sprites.EnsureFestivalFrame(clean, festIdx, themePreset, syncSkinColor)) {
        _sprites.ReleaseWicFactory();
        return false;
    }
    const SpriteBuffer* sb = _sprites.GetFestivalFrame();
    if (!sb || sb->pbgra.empty()) {
        _sprites.ReleaseFestivalFrame();
        _sprites.ReleaseWicFactory();
        return false;
    }

    D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
        96.0f, 96.0f);
    if (FAILED(_rt->CreateBitmap(D2D1::SizeU(sb->width, sb->height), sb->pbgra.data(), sb->width * 4, &bp, &_festBmp))) {
        _festBmp = nullptr;
        _sprites.ReleaseFestivalFrame();
        _sprites.ReleaseWicFactory();
        return false;
    }
    _gpuFestKey = targetKey;
    _sprites.ReleaseFestivalFrame();
    _sprites.ReleaseWicFactory();
    return true;
}

void PetWindow::RefreshActiveFestivalAndRestState(bool triggerStarburst) {
    SYSTEMTIME st{};
    GetLocalTime(&st);
    _lastCheckedYmd = st.wYear * 10000 + st.wMonth * 100 + st.wDay;
    _lastDateCheckMs = GetTickCount();

    _todayFestival = ResolveFestivalForDate(st.wYear, st.wMonth, st.wDay);
    PetExpr restCostume = CostumeKeyToRestExpr(_state.petCostume);
    _activeFestival = (_state.petFestivalEggEnabled && restCostume == PetExpr::Idle) ? _todayFestival : PetFestival::None;
    _engine.SetRestState(restCostume, _activeFestival, _theme, triggerStarburst);
    if (_activeFestival == PetFestival::None) {
        ReleaseD2DFestivalBitmap();
        _sprites.ReleaseFestivalFrame();
    }
}

POINT PetWindow::ClampToWorkArea(int rawX, int rawY) const {
    POINT pt{ rawX + _winW / 2, rawY + _winH / 2 };
    HMONITOR hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
    MONITORINFO mi{ sizeof(mi) };
    RECT work{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
    if (GetMonitorInfoW(hMon, &mi)) work = mi.rcWork;

    int x = std::max<int>(work.left, std::min<int>(work.right - _winW, rawX));
    int y = std::max<int>(work.top, std::min<int>(work.bottom - _winH, rawY));
    return POINT{ x, y };
}

int PetWindow::GetDockSide(RECT& outWork) const {
    POINT mid{ _anchorX + _winW / 2, _anchorY + _winH / 2 };
    HMONITOR hMon = MonitorFromPoint(mid, MONITOR_DEFAULTTONEAREST);
    MONITORINFO mi{ sizeof(mi) };
    outWork = RECT{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
    if (GetMonitorInfoW(hMon, &mi)) outWork = mi.rcWork;

    int edgeMargin = static_cast<int>(24.0f * ScaleFromDpi(_dpi) + 0.5f);
    if (_anchorX <= outWork.left + edgeMargin) return -1;
    if (_anchorX >= outWork.right - _winW - edgeMargin) return 1;
    return 0;
}

bool PetWindow::IsCursorInEdgeHotZone() const {
    if (!_hwnd || !IsWindowVisible(_hwnd)) return false;
    POINT cur{};
    if (!GetCursorPos(&cur)) return false;

    RECT work{};
    int side = GetDockSide(work);
    RECT hot{ _anchorX - 4, _anchorY - 4, _anchorX + _winW + 4, _anchorY + _winH + 4 };
    if (side < 0) {
        hot.left = (std::min)(hot.left, work.left - 4);
    } else if (side > 0) {
        hot.right = (std::max)(hot.right, work.right + 4);
    }
    return PtInRect(&hot, cur) == TRUE;
}

bool PetWindow::WantEdgePeekAt(DWORD nowMs, bool updateTimestamp) {
    if (!_state.petEdgeDock || _dragging) return false;
    RECT work{};
    if (GetDockSide(work) == 0) return false;

    if (IsCursorInEdgeHotZone()) {
        if (updateTimestamp) _lastInHotZoneMs = nowMs;
        return false;
    }
    if (_lastInHotZoneMs != 0 && (nowMs - _lastInHotZoneMs) < 180u) {
        return false;
    }
    return true;
}

void PetWindow::RestoreSavedPosition() {
    float s = ScaleFromDpi(_dpi);
    int baseSz = SanitizePetSizePx(_state.petSizePx);
    _winW = static_cast<int>(baseSz * s + 0.5f);
    _winH = static_cast<int>(baseSz * kPetHeightRatio * s + 0.5f);

    MONITORINFO mi{ sizeof(mi) };
    HMONITOR hPri = MonitorFromPoint(POINT{ 0, 0 }, MONITOR_DEFAULTTOPRIMARY);
    RECT work{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
    if (GetMonitorInfoW(hPri, &mi)) work = mi.rcWork;

    bool hasSavedPos = HasSavedPetPosition(_state.petPosX, _state.petPosY);
    int rawX = hasSavedPos ? _state.petPosX : (work.right - _winW - static_cast<int>(22.0f * s));
    int rawY = hasSavedPos ? _state.petPosY : (work.bottom - _winH - static_cast<int>(18.0f * s));
    POINT clamped = ClampToWorkArea(rawX, rawY);
    _anchorX = clamped.x;
    _anchorY = clamped.y;
    if (_hwnd) {
        SetWindowPos(_hwnd, HWND_TOPMOST, _anchorX, _anchorY, _winW, _winH, SWP_NOACTIVATE);
    }
}

void PetWindow::UpdateWindowSizeFromState(bool keepEdgeAnchor, bool savePos) {
    float s = ScaleFromDpi(_dpi);
    int baseSz = SanitizePetSizePx(_state.petSizePx);
    int newW = static_cast<int>(baseSz * s + 0.5f);
    int newH = static_cast<int>(baseSz * kPetHeightRatio * s + 0.5f);
    int oldW = _winW;
    int oldH = _winH;
    _winW = newW;
    _winH = newH;

    if (keepEdgeAnchor && (oldW != newW || oldH != newH)) {
        MONITORINFO mi{ sizeof(mi) };
        HMONITOR hMon = MonitorFromPoint(POINT{ _anchorX, _anchorY }, MONITOR_DEFAULTTONEAREST);
        RECT work{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
        if (GetMonitorInfoW(hMon, &mi)) work = mi.rcWork;

        if (_anchorX + oldW / 2 > (work.left + work.right) / 2) _anchorX += (oldW - newW);
        if (_anchorY + oldH / 2 > (work.top + work.bottom) / 2) _anchorY += (oldH - newH);
    }

    POINT clamped = ClampToWorkArea(_anchorX, _anchorY);
    _anchorX = clamped.x;
    _anchorY = clamped.y;
    if (_hwnd) {
        SetWindowPos(_hwnd, HWND_TOPMOST, _anchorX, _anchorY, _winW, _winH, SWP_NOACTIVATE);
    }
    if (savePos && HasSavedPetPosition(_state.petPosX, _state.petPosY)) {
        _state.petPosX = _anchorX;
        _state.petPosY = _anchorY;
        if (_cb.onSavePosition) _cb.onSavePosition(_anchorX, _anchorY);
    }
}

void PetWindow::ClampAndApplyPosition(bool savePos) {
    if (!_hwnd) return;
    POINT clamped = ClampToWorkArea(_anchorX, _anchorY);
    _anchorX = clamped.x;
    _anchorY = clamped.y;
    SetWindowPos(_hwnd, HWND_TOPMOST, _anchorX, _anchorY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    _state.petPosX = _anchorX;
    _state.petPosY = _anchorY;
    if (savePos && _cb.onSavePosition) _cb.onSavePosition(_anchorX, _anchorY);
}

void PetWindow::StartVisible(const CompanionState& state, const ThemeColors& theme) {
    _state = state;
    _state.petIdleFreq = SanitizePetIdleFreq(_state.petIdleFreq);
    _theme = theme;
    if (!EnsureWindowCreated()) return;

    _engine.SetIdleFreq(ParsePetIdleFreq(_state.petIdleFreq));
    RefreshActiveFestivalAndRestState(false);
    MaybeStartUpdateBubble();
    RestoreSavedPosition();
    _hiddenByFullscreen = QueryIsFullscreenOnPetMonitor();
    if (!_hiddenByFullscreen && !_lockedSession && !_displayOff) {
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        EnsureTopmostZOrder(true);
        RenderLayeredFrame();
    } else {
        ShowWindow(_hwnd, SW_HIDE);
    }
    _lastTickMs = GetTickCount();
    _lastInHotZoneMs = IsCursorInEdgeHotZone() ? _lastTickMs : 0;
    ApplyTickRate();
}

void PetWindow::StopAndDestroy() {
    if (_hwnd) {
        KillTimer(_hwnd, kTimerPetTick);
        KillTimer(_hwnd, kTimerSaveSize);
        FlushPendingSizeSave();
        CancelPendingSingleClick();
        if (_fgHook) {
            UnhookWinEvent(_fgHook);
            _fgHook = nullptr;
        }
        if (s_activeForHook == this) s_activeForHook = nullptr;
        if (_wtsRegistered) {
            WTSUnRegisterSessionNotification(_hwnd);
            _wtsRegistered = false;
        }
        if (_powerNotify) {
            using FnUnregPower = BOOL(WINAPI*)(HPOWERNOTIFY);
            auto fnUnreg = reinterpret_cast<FnUnregPower>(GetProcAddress(GetModuleHandleW(L"user32.dll"), "UnregisterPowerSettingNotification"));
            if (fnUnreg) fnUnreg(_powerNotify);
            _powerNotify = nullptr;
        }
        _menuHelper.Destroy();
        ReleaseD2DSurface();
        DestroyWindow(_hwnd);
        _hwnd = nullptr;
    } else {
        ReleaseD2DSurface();
    }
    _curIntervalMs = 0;
    CloseWeaselProcHandle();
    _weaselIpcHwnd = nullptr;
    _weaselPid = 0;
    _lastWeaselProbeMs = 0;
    _sprites.ReleasePets();
}

void PetWindow::SyncState(const CompanionState& state, const ThemeColors& theme) {
    bool skinChanged = (_state.petSkin != state.petSkin);
    bool colorChanged = (_state.themePreset != state.themePreset || _state.petSyncSkinColor != state.petSyncSkinColor);
    bool costumeChanged = (SanitizePetCostume(_state.petCostume) != SanitizePetCostume(state.petCostume));
    bool idleFreqChanged = (SanitizePetIdleFreq(_state.petIdleFreq) != SanitizePetIdleFreq(state.petIdleFreq));
    bool festToggleChanged = (_state.petFestivalEggEnabled != state.petFestivalEggEnabled);
    bool dockChanged = (_state.petEdgeDock != state.petEdgeDock);
    bool posChanged  = (_state.petPosX != state.petPosX || _state.petPosY != state.petPosY);
    int oldSz = SanitizePetSizePx(_state.petSizePx);
    int newSz = SanitizePetSizePx(state.petSizePx);
    _state = state;
    _state.petSizePx = newSz;
    _state.petCostume = SanitizePetCostume(_state.petCostume);
    _state.petIdleFreq = SanitizePetIdleFreq(_state.petIdleFreq);
    _theme = theme;
    if (_hwnd) {
        if (skinChanged || colorChanged) {
            ReleaseD2DFrameBitmaps();
        }
        if (idleFreqChanged) {
            _engine.SetIdleFreq(ParsePetIdleFreq(_state.petIdleFreq));
        }
        RefreshActiveFestivalAndRestState(costumeChanged || festToggleChanged);
        MaybeStartUpdateBubble();
        if (skinChanged || colorChanged) {
            _engine.TriggerAction(skinChanged ? PetExpr::Wave : PetExpr::Cool, _theme, true);
        }
        if (posChanged) {
            RestoreSavedPosition();
        } else if (oldSz != newSz) {
            UpdateWindowSizeFromState(true, false);
        }
        if (!IsWindowVisible(_hwnd) && !_hiddenByFullscreen && !_lockedSession && !_displayOff) {
            ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        }
        if (IsWindowVisible(_hwnd)) {
            EnsureTopmostZOrder(false);
            RenderLayeredFrame();
        }
        if (dockChanged) {
            _lastInHotZoneMs = IsCursorInEdgeHotZone() ? GetTickCount() : 0;
        }
        if (dockChanged || oldSz != newSz || skinChanged || colorChanged || costumeChanged || festToggleChanged) ApplyTickRate();
    }
}

void PetWindow::TriggerExternalReaction(PetExpr expr) {
    if (!_hwnd || _hiddenByFullscreen || _lockedSession || _displayOff || !IsWindowVisible(_hwnd)) return;
    _engine.TriggerAction(expr, _theme, true);
    RenderLayeredFrame();
    ApplyTickRate();
}

void PetWindow::FlushPendingSizeSave() {
    if (!_pendingSizeSave) return;
    _pendingSizeSave = false;
    if (HasSavedPetPosition(_state.petPosX, _state.petPosY)) {
        _state.petPosX = _anchorX;
        _state.petPosY = _anchorY;
    }
    if (_cb.onSaveSize) {
        _cb.onSaveSize(SanitizePetSizePx(_state.petSizePx), _state.petPosX, _state.petPosY);
    }
}

bool PetWindow::IsVisibleWindow() const {
    return _hwnd && IsWindowVisible(_hwnd);
}

RECT PetWindow::Bounds() const {
    RECT r{};
    if (_hwnd) GetWindowRect(_hwnd, &r);
    return r;
}

RECT PetWindow::VisualBounds() const {
    RECT r = Bounds();
    int skyTrim = static_cast<int>(24.0f * ScaleFromDpi(_dpi) + 0.5f);
    if (r.bottom - (r.top + skyTrim) > 16) {
        r.top += skyTrim;
    }
    return r;
}

void PetWindow::ApplyTickRate() {
    if (!_hwnd) return;
    if (_hiddenByFullscreen || _lockedSession || _displayOff || !IsWindowVisible(_hwnd)) {
        CancelPendingSingleClick();
        if (_curIntervalMs != 0) {
            KillTimer(_hwnd, kTimerPetTick);
            _curIntervalMs = 0;
        }
        return;
    }

    DWORD now = GetTickCount();
    RECT work{};
    int dockSide = (_state.petEdgeDock && !_dragging) ? GetDockSide(work) : 0;
    bool inHot = (dockSide != 0) ? IsCursorInEdgeHotZone() : false;
    bool wantPeek = (dockSide != 0 && !inHot && (_lastInHotZoneMs == 0 || (now - _lastInHotZoneMs) >= 180u));
    ApplyTickRateCached(dockSide, inHot, wantPeek);
}

void PetWindow::ApplyTickRateCached(int dockSide, bool cursorInHotZone, bool wantPeek) {
    if (!_hwnd) return;
    if (_hiddenByFullscreen || _lockedSession || _displayOff || !IsWindowVisible(_hwnd)) {
        CancelPendingSingleClick();
        if (_curIntervalMs != 0) {
            KillTimer(_hwnd, kTimerPetTick);
            _curIntervalMs = 0;
        }
        return;
    }

    DWORD now = GetTickCount();
    bool inEdgeDelay = (dockSide != 0 && !cursorInHotZone && _lastInHotZoneMs != 0 && (now - _lastInHotZoneMs) < 180u);

    UINT desired = 166u;
    if (_engine.IsEdgePeekTransitioning(wantPeek)) {
        desired = 16u;
    } else if (_engine.IsBurstActive() || _dragging || _mouseHover || inEdgeDelay || _updateBubbleVisible) {
        desired = 30u;
    }
    if (desired != _curIntervalMs) {
        SetTimer(_hwnd, kTimerPetTick, desired, nullptr);
        _curIntervalMs = desired;
    }
}

void PetWindow::ReevaluateActivityState() {
    if (!_hwnd) return;
    bool wasFull = _hiddenByFullscreen;
    _hiddenByFullscreen = !_dragging && QueryIsFullscreenOnPetMonitor();
    bool asleep = _hiddenByFullscreen || _lockedSession || _displayOff;

    if (asleep) {
        if (IsWindowVisible(_hwnd)) ShowWindow(_hwnd, SW_HIDE);
        ApplyTickRate();
    } else {
        if (wasFull || !IsWindowVisible(_hwnd)) {
            ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
            EnsureTopmostZOrder(true);
            _lastTickMs = GetTickCount();
            RenderLayeredFrame();
        } else {
            EnsureTopmostZOrder(false);
        }
        ApplyTickRate();
    }
}

void PetWindow::CloseWeaselProcHandle() {
    if (_weaselProcHandle) {
        CloseHandle(_weaselProcHandle);
        _weaselProcHandle = nullptr;
    }
    _weaselProcHandlePid = 0;
    _lastWeaselIoOps = 0;
    _hasWeaselIoBaseline = false;
    _lastWeaselIoActiveMs = 0;
}

bool PetWindow::PollWeaselServerIoActive(DWORD nowMs) {
    if (_weaselPid == 0) {
        CloseWeaselProcHandle();
        return false;
    }
    if (!_weaselProcHandle || _weaselProcHandlePid != _weaselPid) {
        CloseWeaselProcHandle();
        _weaselProcHandle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, _weaselPid);
        _weaselProcHandlePid = _weaselPid;
    }
    if (_weaselProcHandle) {
        IO_COUNTERS ioc{};
        if (GetProcessIoCounters(_weaselProcHandle, &ioc)) {
            ULONGLONG ops = ioc.ReadOperationCount + ioc.WriteOperationCount;
            if (!_hasWeaselIoBaseline) {
                _lastWeaselIoOps = ops;
                _hasWeaselIoBaseline = true;
                return false;
            }
            if (ops > _lastWeaselIoOps) {
                _lastWeaselIoOps = ops;
                _lastWeaselIoActiveMs = nowMs;
            }
        }
    }
    return _lastWeaselIoActiveMs != 0 && (nowMs - _lastWeaselIoActiveMs) <= 650u;
}

bool PetWindow::ProbeWeaselCandidateVisible(DWORD nowMs) {
    if (!_weaselIpcHwnd || !IsWindow(_weaselIpcHwnd)) {
        CloseWeaselProcHandle();
        _weaselIpcHwnd = nullptr;
        _weaselPid = 0;
        if (_lastWeaselProbeMs != 0 && (nowMs - _lastWeaselProbeMs) < 5000u) {
            return false;
        }
        _lastWeaselProbeMs = nowMs;
        _weaselIpcHwnd = FindWindowW(L"WeaselIPCWindow_1.0", nullptr);
        if (_weaselIpcHwnd) {
            GetWindowThreadProcessId(_weaselIpcHwnd, &_weaselPid);
        }
        if (!_weaselIpcHwnd || _weaselPid == 0) return false;
    }

    const bool weaselIoActive = PollWeaselServerIoActive(nowMs);

    DWORD fgPid = 0;
    DWORD focusPid = 0;
    HWND fg = GetForegroundWindow();
    if (fg) {
        DWORD fgTid = GetWindowThreadProcessId(fg, &fgPid);
        GUITHREADINFO gti{};
        gti.cbSize = sizeof(gti);
        if (fgTid != 0 && GetGUIThreadInfo(fgTid, &gti) && gti.hwndFocus) {
            GetWindowThreadProcessId(gti.hwndFocus, &focusPid);
        }
    }

    constexpr LONG kReqEx = WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
    int steps = 0;
    for (HWND h = GetTopWindow(nullptr); h != nullptr && steps < 256; h = GetWindow(h, GW_HWNDNEXT), ++steps) {
        if (h == _hwnd) continue;
        LONG ex = GetWindowLongW(h, GWL_EXSTYLE);
        if ((ex & WS_EX_TOPMOST) == 0) break;
        if ((ex & kReqEx) != kReqEx) continue;
        if (!IsWindowVisible(h)) continue;
        LONG st = GetWindowLongW(h, GWL_STYLE);
        if ((st & WS_POPUP) == 0) continue;

        DWORD pid = 0;
        GetWindowThreadProcessId(h, &pid);
        bool pidMatch = (pid != 0) && (pid == _weaselPid || (fgPid != 0 && pid == fgPid) || (focusPid != 0 && pid == focusPid));
        if (!pidMatch) {
            HWND owner = GetWindow(h, GW_OWNER);
            if (owner) {
                DWORD ownerPid = 0;
                GetWindowThreadProcessId(owner, &ownerPid);
                pidMatch = (ownerPid != 0) && ((fgPid != 0 && ownerPid == fgPid) || (focusPid != 0 && ownerPid == focusPid));
            }
        }
        if (!pidMatch) continue;

        int titleLen = GetWindowTextLengthW(h);
        wchar_t cls[64]{};
        GetClassNameW(h, cls, ARRAYSIZE(cls));
        bool matched = MatchesWeaselPanelSignature(st, ex, cls, titleLen) ||
            (pid == _weaselPid && MatchesGenericCandidatePopupSignature(st, ex, cls, titleLen)) ||
            (weaselIoActive && MatchesGenericCandidatePopupSignature(st, ex, cls, titleLen));
        if (!matched) continue;

        RECT rc{};
        if (!GetWindowRect(h, &rc)) continue;
        float sc = ScaleFromDpi(GetPointDpiSafe(POINT{ rc.left, rc.top }));
        if (PetMotionEngine::IsCandidateWindowRect(rc.right - rc.left, rc.bottom - rc.top, sc)) {
            return true;
        }
    }
    return false;
}

void PetWindow::MaybeStartUpdateBubble() {
    std::wstring key = _state.BuildUpdateKey();
    if (!key.empty()) {
        if (key != _lastNotifiedUpdateKey) {
            _lastNotifiedUpdateKey = key;
            _updateBubbleStartMs = GetTickCount();
            _updateBubbleVisible = true;
            _engine.TriggerAction(PetExpr::Wave, _theme, true);
        }
    } else {
        _lastNotifiedUpdateKey.clear();
        _updateBubbleVisible = false;
    }
}

void PetWindow::RenderUpdateOverlay(
    ID2D1RenderTarget* rt,
    ID2D1SolidColorBrush* brush,
    IDWriteTextFormat* bubbleFmt,
    float w,
    float h,
    const ThemeColors& theme,
    bool showBadge,
    bool showBubble,
    float bubbleAlpha,
    const std::wstring& bubbleText) {
    if (!rt || !brush || (!showBadge && !showBubble)) return;
    float u = std::max(0.35f, w / 108.0f);
    float padTop = 34.0f * u;
    float padBot = 8.0f * u;
    float spriteSize = std::min(w - 12.0f * u, h - padTop - padBot);
    float spriteX = (w - spriteSize) * 0.5f;
    float spriteY = h - padBot - spriteSize;

    if (showBadge) {
        float r = 8.5f * u;
        float cx = spriteX + spriteSize - 11.0f * u;
        float cy = spriteY + 11.0f * u;
        D2D1_ELLIPSE ell = D2D1::Ellipse(D2D1::Point2F(cx, cy), r, r);
        brush->SetColor(ToD2D(theme.accent));
        rt->FillEllipse(ell, brush);
        brush->SetColor(ToD2D(theme.surface));
        rt->DrawEllipse(ell, brush, 1.6f * u);

        float aw = 3.2f * u;
        float ah = 3.6f * u;
        float sw = std::max(1.4f, 1.7f * u);
        brush->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 1.0f));
        rt->DrawLine(D2D1::Point2F(cx, cy + ah), D2D1::Point2F(cx, cy - ah), brush, sw);
        rt->DrawLine(D2D1::Point2F(cx - aw, cy - 0.3f * u), D2D1::Point2F(cx, cy - ah), brush, sw);
        rt->DrawLine(D2D1::Point2F(cx + aw, cy - 0.3f * u), D2D1::Point2F(cx, cy - ah), brush, sw);
    }

    if (showBubble && bubbleAlpha > 0.01f && !bubbleText.empty() && bubbleFmt) {
        float bx = 3.0f * u;
        float by = 4.0f * u;
        float bw = std::max(40.0f * u, w - 6.0f * u);
        float bh = 21.0f * u;
        D2D1_ROUNDED_RECT rr = D2D1::RoundedRect(D2D1::RectF(bx, by, bx + bw, by + bh), bh * 0.5f, bh * 0.5f);
        brush->SetColor(ToD2D(theme.surface, 0.96f * bubbleAlpha));
        rt->FillRoundedRectangle(rr, brush);
        brush->SetColor(ToD2D(theme.accent, bubbleAlpha));
        rt->DrawRoundedRectangle(rr, brush, std::max(1.0f, 1.1f * u));

        float dotR = 2.6f * u;
        float dotCx = bx + 7.5f * u;
        float dotCy = by + bh * 0.5f;
        brush->SetColor(ToD2D(theme.accent, bubbleAlpha));
        rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(dotCx, dotCy), dotR, dotR), brush);

        D2D1_RECT_F tr = D2D1::RectF(bx + 13.0f * u, by, bx + bw - 6.0f * u, by + bh);
        brush->SetColor(ToD2D(theme.ink, bubbleAlpha));
        rt->DrawTextW(bubbleText.c_str(), static_cast<UINT32>(bubbleText.size()), bubbleFmt, tr, brush);
    }
}

void PetWindow::OnAnimTick() {
    if (!_hwnd) return;
    DWORD now = GetTickCount();
    if (_updateBubbleVisible && (now - _updateBubbleStartMs) >= 4500u) {
        _updateBubbleVisible = false;
    }
    if ((now - _lastDateCheckMs) >= 60000u) {
        _lastDateCheckMs = now;
        SYSTEMTIME lt{};
        GetLocalTime(&lt);
        int curYmd = lt.wYear * 10000 + lt.wMonth * 100 + lt.wDay;
        if (curYmd != _lastCheckedYmd) {
            RefreshActiveFestivalAndRestState(true);
        }
    }
    if (!_dragging && (now - _lastFsCheckMs) >= 1500u) {
        _lastFsCheckMs = now;
        bool nowFull = QueryIsFullscreenOnPetMonitor();
        if (nowFull != _hiddenByFullscreen) {
            ReevaluateActivityState();
            if (nowFull) return;
        } else if (!_hiddenByFullscreen && !_lockedSession && !_displayOff) {
            EnsureTopmostZOrder(false);
        }
    }
    if (_hiddenByFullscreen || _lockedSession || _displayOff) {
        ApplyTickRate();
        return;
    }

    float dt = (now - _lastTickMs) / 1000.0f;
    _lastTickMs = now;
    if (dt <= 0.0f || dt > 0.25f) dt = _curIntervalMs / 1000.0f;

    RECT work{};
    int dockSide = (_state.petEdgeDock && !_dragging) ? GetDockSide(work) : 0;
    bool inHot = (dockSide != 0) ? IsCursorInEdgeHotZone() : false;
    if (inHot) _lastInHotZoneMs = now;
    bool wantPeek = (dockSide != 0 && !inHot && (_lastInHotZoneMs == 0 || (now - _lastInHotZoneMs) >= 180u));

    _engine.Step(dt, !_dragging, _theme);
    bool typingCand = (!_dragging && SanitizePetIdleFreq(_state.petIdleFreq) != L"off")
        ? ProbeWeaselCandidateVisible(now)
        : false;
    _engine.UpdateTypingActivity(typingCand, dt, !_dragging, _theme);
    _engine.UpdateEdgePeek(wantPeek, dt);

    RenderAtCurrentLocation(dockSide);
    ApplyTickRateCached(dockSide, inHot, wantPeek);
}

void PetWindow::RenderLayeredFrame() {
    RECT work{};
    int dockSide = (_state.petEdgeDock && !_dragging) ? GetDockSide(work) : 0;
    RenderAtCurrentLocation(dockSide);
}

void PetWindow::RenderAtCurrentLocation(int dockSide) {
    if (!_hwnd || !EnsureD2DSurface(_winW, _winH) || !EnsureD2DFrameBitmaps(_state.petSkin, _state.themePreset, _state.petSyncSkinColor)) return;
    if (_activeFestival != PetFestival::None) {
        EnsureD2DFestivalBitmap(_state.petSkin, _activeFestival, _state.themePreset, _state.petSyncSkinColor);
    }

    RECT rc{ 0, 0, _dibW, _dibH };
    _rt->BindDC(_memDc, &rc);
    _rt->BeginDraw();
    _rt->Clear(D2D1::ColorF(0, 0, 0, 0));
    _engine.Render(_rt, _frameBmps, _festBmp, static_cast<float>(_dibW), static_cast<float>(_dibH), _theme, _brush, _partFmt, true);
    if (_state.HasActiveUpdateNotice()) {
        float bAlpha = 1.0f;
        if (_updateBubbleVisible) {
            DWORD el = GetTickCount() - _updateBubbleStartMs;
            if (el >= 4500u) bAlpha = 0.0f;
            else if (el > 4000u) bAlpha = 1.0f - static_cast<float>(el - 4000u) / 500.0f;
        }
        RenderUpdateOverlay(
            _rt, _brush, _bubbleFmt,
            static_cast<float>(_dibW), static_cast<float>(_dibH), _theme,
            true, _updateBubbleVisible && bAlpha > 0.01f, bAlpha, _state.BuildUpdateShortText());
    }
    HRESULT hr = _rt->EndDraw();
    if (hr == D2DERR_RECREATE_TARGET) {
        ReleaseD2DSurface();
        return;
    }

    POINT drawLoc{ _anchorX, _anchorY };
    if (dockSide != 0 && !_dragging && _engine.PeekProgress() > 0.005f) {
        float p = _engine.PeekProgress();
        float inv = 1.0f - p;
        float eased = 1.0f - inv * inv * inv;
        int slide = static_cast<int>(_winW * 0.38f * eased + 0.5f);
        drawLoc.x = (dockSide < 0) ? (_anchorX - slide) : (_anchorX + slide);
    }

    SIZE sz{ _dibW, _dibH };
    POINT ptSrc{ 0, 0 };
    BLENDFUNCTION bf{};
    bf.BlendOp = AC_SRC_OVER;
    bf.SourceConstantAlpha = 255;
    bf.AlphaFormat = AC_SRC_ALPHA;
    UpdateLayeredWindow(_hwnd, nullptr, &drawLoc, &sz, _memDc, &ptSrc, 0, &bf, ULW_ALPHA);
}

void PetWindow::ShowContextMenu(POINT screenPt) {
    bool is3b = (_state.petSkin == L"3b");
    std::wstring curCostume = SanitizePetCostume(_state.petCostume);
    std::wstring curFreq = SanitizePetIdleFreq(_state.petIdleFreq);
    int curSz = SanitizePetSizePx(_state.petSizePx);
    std::wstring syncLabel = L"配色跟随皮肤 (" + GetThemePresetDisplayName(_state.themePreset) + L")";

    ThemedMenuItemData wardrobeParent{ L"变身衣橱", false, (curCostume != L"auto"), false, true };
    wardrobeParent.subItems.push_back({ IDM_PET_COSTUME_AUTO, { L"随机惊喜（日常自动切换）", false, (curCostume == L"auto"), false, true } });
    for (int i = 0; i < kPetCostumeCount; ++i) {
        const PetCostumeSpec& cs = kPetCostumeTable[i];
        wardrobeParent.subItems.push_back({ static_cast<UINT>(IDM_PET_COSTUME_BASE + i), { cs.menuLabel, false, (curCostume == cs.key), false, true } });
    }

    ThemedMenuItemData freqParent{ L"自动互动频率", false, (curFreq != L"normal"), false, true };
    for (int i = 0; i < kPetIdleFreqCount; ++i) {
        const PetIdleFreqSpec& fs = kPetIdleFreqTable[i];
        freqParent.subItems.push_back({ static_cast<UINT>(IDM_PET_FREQ_BASE + i), { fs.menuLabel, false, (curFreq == fs.key), false, true } });
    }

    std::wstring festLabel = (_todayFestival != PetFestival::None)
        ? (std::wstring(L"节日彩蛋（当前：") + GetFestivalInfo(_todayFestival).name + L"）")
        : std::wstring(L"节日彩蛋（12 大节庆自动换装）");

    std::wstring hk = FormatHotkeyDisplay(_state.hotkeyCompanionPopover);
    std::wstring popLbl = hk.empty() ? L"快捷符号与开关面板" : (L"快捷符号与开关面板 (" + hk + L")");

    std::vector<std::pair<UINT, ThemedMenuItemData>> entries;
    if (_state.HasActiveUpdateNotice()) {
        entries.push_back({ IDM_PET_UPDATE, { _state.BuildUpdateMenuText(), false, false, true, true } });
        entries.push_back({ 0,              { L"", true, false, false, true } });
    }
    entries.push_back({ IDM_PET_POPOVER,      { popLbl, false, false, false, true } });
    entries.push_back({ IDM_PET_MANAGER,      { kOpenManagerLabelZh, false, false, !_state.HasActiveUpdateNotice(), true } });
    entries.push_back({ 0,                    { L"", true, false, false, true } });
    entries.push_back({ IDM_PET_SHUANG,       { L"白霜 · 温润白毛小狼", false, !is3b, false, true } });
    entries.push_back({ IDM_PET_SONGQING,     { L"拾光 · 手绘兜帽小狼", false, is3b, false, true } });
    entries.push_back({ 0,                    std::move(wardrobeParent) });
    entries.push_back({ 0,                    std::move(freqParent) });
    entries.push_back({ IDM_PET_FESTIVAL_EGG, { festLabel, false, _state.petFestivalEggEnabled, false, true } });
    entries.push_back({ IDM_PET_SYNC_COLOR,   { syncLabel, false, _state.petSyncSkinColor, false, true } });
    entries.push_back({ 0,                    { L"", true, false, false, true } });
    entries.push_back({ IDM_PET_SIZE_S,       { L"尺寸：小 (84px)", false, (curSz <= 95), false, true } });
    entries.push_back({ IDM_PET_SIZE_M,       { L"尺寸：中 (108px · 默认)", false, (curSz > 95 && curSz <= 122), false, true } });
    entries.push_back({ IDM_PET_SIZE_L,       { L"尺寸：大 (136px)", false, (curSz > 122), false, true } });
    entries.push_back({ IDM_PET_DOCK,         { L"靠边自动半隐藏", false, _state.petEdgeDock, false, true } });
    entries.push_back({ 0,                    { L"", true, false, false, true } });
    entries.push_back({ IDM_PET_HIDE,         { L"收起到系统托盘", false, false, false, true } });
    entries.push_back({ IDM_PET_EXIT,         { L"退出快捷助手", false, false, false, true } });

    HMENU hMenu = _menuHelper.Build(_theme, _dpi, entries);
    if (!hMenu) return;
    SetForegroundWindow(_hwnd);
    UINT cmd = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY, screenPt.x, screenPt.y, _hwnd, nullptr);
    DestroyMenu(hMenu);
    _menuHelper.Destroy();
    PostMessageW(_hwnd, WM_NULL, 0, 0);
    EnsureTopmostZOrder(true);

    if (cmd == IDM_PET_UPDATE && _cb.onOpenUpdateCheck) _cb.onOpenUpdateCheck();
    else if (cmd == IDM_PET_POPOVER && _cb.onPopoverRequested) _cb.onPopoverRequested();
    else if (cmd == IDM_PET_MANAGER && _cb.onOpenManager) _cb.onOpenManager();
    else if (cmd == IDM_PET_SHUANG && _cb.onSwitchSkin) _cb.onSwitchSkin(L"3a");
    else if (cmd == IDM_PET_SONGQING && _cb.onSwitchSkin) _cb.onSwitchSkin(L"3b");
    else if (cmd == IDM_PET_COSTUME_AUTO && _cb.onSelectCostume) _cb.onSelectCostume(L"auto");
    else if (cmd >= IDM_PET_COSTUME_BASE && cmd < static_cast<UINT>(IDM_PET_COSTUME_BASE + kPetCostumeCount)) {
        if (_cb.onSelectCostume) _cb.onSelectCostume(kPetCostumeTable[cmd - IDM_PET_COSTUME_BASE].key);
    }
    else if (cmd >= IDM_PET_FREQ_BASE && cmd < static_cast<UINT>(IDM_PET_FREQ_BASE + kPetIdleFreqCount)) {
        if (_cb.onSelectIdleFreq) _cb.onSelectIdleFreq(kPetIdleFreqTable[cmd - IDM_PET_FREQ_BASE].key);
    }
    else if (cmd == IDM_PET_FESTIVAL_EGG && _cb.onToggleFestivalEgg) _cb.onToggleFestivalEgg(!_state.petFestivalEggEnabled);
    else if (cmd == IDM_PET_SYNC_COLOR && _cb.onToggleSyncSkinColor) _cb.onToggleSyncSkinColor(!_state.petSyncSkinColor);
    else if (cmd == IDM_PET_SIZE_S || cmd == IDM_PET_SIZE_M || cmd == IDM_PET_SIZE_L) {
        int nextSz = (cmd == IDM_PET_SIZE_S) ? 84 : ((cmd == IDM_PET_SIZE_L) ? 136 : 108);
        _state.petSizePx = nextSz;
        UpdateWindowSizeFromState(true, false);
        _engine.TriggerAction(PetExpr::Happy, _theme, false);
        RenderLayeredFrame();
        _pendingSizeSave = true;
        FlushPendingSizeSave();
    }
    else if (cmd == IDM_PET_DOCK && _cb.onToggleEdgeDock) _cb.onToggleEdgeDock(!_state.petEdgeDock);
    else if (cmd == IDM_PET_HIDE && _cb.onHideToTray) _cb.onHideToTray();
    else if (cmd == IDM_PET_EXIT && _cb.onExitApp) _cb.onExitApp();
}

LRESULT PetWindow::WndProc(UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
        case WM_MOUSEACTIVATE:
            return MA_NOACTIVATE;

        case WM_TIMER:
            if (wParam == kTimerPetTick) {
                OnAnimTick();
            } else if (wParam == kTimerSingleClick) {
                bool fire = _hasPendingClick;
                CancelPendingSingleClick();
                if (fire && !_dragging && _cb.onPopoverRequested) {
                    _cb.onPopoverRequested();
                }
            } else if (wParam == kTimerSaveSize) {
                KillTimer(_hwnd, kTimerSaveSize);
                FlushPendingSizeSave();
            }
            return 0;

        case WM_DISPLAYCHANGE:
            ClampAndApplyPosition(false);
            RenderLayeredFrame();
            return 0;

        case WM_CAPTURECHANGED:
            if (_dragging) {
                _dragging = false;
                if (_movedDuringDrag) {
                    _movedDuringDrag = false;
                    ClampAndApplyPosition(true);
                }
                ApplyTickRate();
            }
            return 0;

        case kWmForegroundRecheck:
            ReevaluateActivityState();
            return 0;

        case WM_WTSSESSION_CHANGE:
            if (wParam == WTS_SESSION_LOCK) {
                _lockedSession = true;
                ReevaluateActivityState();
            } else if (wParam == WTS_SESSION_UNLOCK) {
                _lockedSession = false;
                RefreshActiveFestivalAndRestState(false);
                ReevaluateActivityState();
            }
            return 0;

        case WM_POWERBROADCAST:
            if (wParam == PBT_POWERSETTINGCHANGE && lParam) {
                auto ps = reinterpret_cast<const POWERBROADCAST_SETTING*>(lParam);
                if (ps->DataLength >= sizeof(DWORD)) {
                    DWORD dispState = *reinterpret_cast<const DWORD*>(ps->Data);
                    bool wasOff = _displayOff;
                    _displayOff = (dispState == 0);
                    if (wasOff && !_displayOff) RefreshActiveFestivalAndRestState(false);
                    ReevaluateActivityState();
                }
            }
            return TRUE;

        case WM_DPICHANGED: {
            UINT newDpi = HIWORD(wParam);
            if (newDpi >= 72) {
                _dpi = newDpi;
                auto pr = reinterpret_cast<const RECT*>(lParam);
                if (pr) {
                    _anchorX = pr->left;
                    _anchorY = pr->top;
                }
                UpdateWindowSizeFromState(false, false);
                RenderLayeredFrame();
            }
            return 0;
        }

        case WM_MOUSEMOVE: {
            if (!_trackingLeave) {
                TRACKMOUSEEVENT tme{ sizeof(tme), TME_LEAVE, _hwnd, 0 };
                TrackMouseEvent(&tme);
                _trackingLeave = true;
            }
            _lastInHotZoneMs = GetTickCount();
            if (!_mouseHover) {
                _mouseHover = true;
                ApplyTickRate();
            }
            if (_dragging) {
                POINT cur{};
                GetCursorPos(&cur);
                int dxTot = cur.x - _dragStartScreen.x;
                int dyTot = cur.y - _dragStartScreen.y;
                if (!_movedDuringDrag && (std::abs(dxTot) >= 5 || std::abs(dyTot) >= 5)) {
                    _movedDuringDrag = true;
                    if (_cb.onDismissPopover) _cb.onDismissPopover();
                }
                if (_movedDuringDrag) {
                    int stepDx = cur.x - _lastDragX;
                    _lastDragX = cur.x;
                    _engine.SetDragTilt(static_cast<float>(stepDx));
                    POINT nextLoc = ClampToWorkArea(_dragStartLoc.x + dxTot, _dragStartLoc.y + dyTot);
                    _anchorX = nextLoc.x;
                    _anchorY = nextLoc.y;
                    SetWindowPos(_hwnd, HWND_TOPMOST, _anchorX, _anchorY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                    DWORD nowDrag = GetTickCount();
                    if ((nowDrag - _lastDragRenderMs) >= 16u) {
                        _lastDragRenderMs = nowDrag;
                        RenderLayeredFrame();
                    }
                }
            } else {
                // Gentle head-stroke detection ("摸头杀") in upper pet region without opening popover
                POINT pt{ static_cast<short>(LOWORD(lParam)), static_cast<short>(HIWORD(lParam)) };
                if (pt.y >= static_cast<int>(_winH * 0.22f) && pt.y <= static_cast<int>(_winH * 0.72f)) {
                    if (_strokeHasPos) {
                        int dx = pt.x - _strokeLastX;
                        if (std::abs(dx) >= 2) {
                            DWORD now = GetTickCount();
                            int dir = (dx > 0) ? 1 : -1;
                            if (_strokeLastDir != 0 && dir != _strokeLastDir && (now - _strokeLastFlipMs) < 600u) {
                                ++_strokeFlips;
                            } else if ((now - _strokeLastFlipMs) > 700u) {
                                _strokeFlips = 1;
                                _strokeAccumPx = 0;
                            }
                            _strokeLastDir = dir;
                            _strokeLastFlipMs = now;
                            _strokeAccumPx += std::abs(dx);
                            int distReq = static_cast<int>(45.0f * ScaleFromDpi(_dpi));
                            if (_strokeFlips >= 3 && _strokeAccumPx >= distReq && (now - _strokeCooldownMs) > 1800u) {
                                _strokeCooldownMs = now;
                                _strokeFlips = 0;
                                _strokeAccumPx = 0;
                                _engine.NoteDirectUserInteraction();
                                _engine.TriggerAction(_engine.NextStrokeExpression(), _theme, true);
                                RenderLayeredFrame();
                                ApplyTickRate();
                            }
                        }
                    }
                    _strokeLastX = pt.x;
                    _strokeHasPos = true;
                } else {
                    _strokeHasPos = false;
                    _strokeFlips = 0;
                    _strokeAccumPx = 0;
                }
            }
            return 0;
        }

        case WM_MOUSEWHEEL: {
            bool ctrlDown = (GET_KEYSTATE_WPARAM(wParam) & MK_CONTROL) != 0 || (GetKeyState(VK_CONTROL) & 0x8000) != 0;
            if (ctrlDown) {
                short zDelta = GET_WHEEL_DELTA_WPARAM(wParam);
                int step = (zDelta > 0) ? 6 : -6;
                int nextSz = SanitizePetSizePx(_state.petSizePx + step);
                if (nextSz != SanitizePetSizePx(_state.petSizePx)) {
                    _state.petSizePx = nextSz;
                    UpdateWindowSizeFromState(true, false);
                    _engine.TriggerAction(PetExpr::Happy, _theme, false);
                    RenderLayeredFrame();
                    _pendingSizeSave = true;
                    SetTimer(_hwnd, kTimerSaveSize, 250, nullptr);
                }
                return 0;
            }
            return DefWindowProcW(_hwnd, msg, wParam, lParam);
        }

        case WM_MOUSELEAVE:
            _trackingLeave = false;
            _mouseHover = false;
            _strokeHasPos = false;
            _strokeFlips = 0;
            _strokeAccumPx = 0;
            _strokeLastDir = 0;
            if (IsCursorInEdgeHotZone()) {
                _lastInHotZoneMs = GetTickCount();
            }
            ApplyTickRate();
            return 0;

        case WM_LBUTTONDOWN: {
            POINT curPt{};
            GetCursorPos(&curPt);
            DWORD nowMs = GetTickCount();
            DWORD maxDblMs = EffectiveDoubleClickMaxMs();
            if (_hasPendingClick && IsStrictDoubleClick(_firstClickDownMs, nowMs, _firstClickScreen, curPt, maxDblMs)) {
                CancelPendingSingleClick();
                _dragging = false;
                _movedDuringDrag = false;
                _suppressNextClickUp = true;
                if (_cb.onDismissPopover) _cb.onDismissPopover();
                _engine.NoteDirectUserInteraction();
                _engine.TriggerAction(PetExpr::Cheer, _theme, true);
                RenderLayeredFrame();
                if (_cb.onOpenManager) _cb.onOpenManager();
                ApplyTickRate();
                return 0;
            }
            CancelPendingSingleClick();
            _suppressNextClickUp = false;
            _dragging = true;
            _movedDuringDrag = false;
            _firstClickDownMs = nowMs;
            _firstClickScreen = curPt;
            _dragStartScreen = curPt;
            _dragStartLoc = POINT{ _anchorX, _anchorY };
            _lastDragX = curPt.x;
            SetCapture(_hwnd);
            ApplyTickRate();
            return 0;
        }

        case WM_LBUTTONUP: {
            if (_suppressNextClickUp) {
                _suppressNextClickUp = false;
                return 0;
            }
            if (_dragging) {
                _dragging = false;
                ReleaseCapture();
                if (_movedDuringDrag) {
                    CancelPendingSingleClick();
                    ClampAndApplyPosition(true);
                    _dragDropAlt = !_dragDropAlt;
                    _engine.NoteDirectUserInteraction();
                    _engine.TriggerAction(_dragDropAlt ? PetExpr::Surprised : PetExpr::Curious, _theme, true);
                    RenderLayeredFrame();
                } else {
                    _engine.TriggerClickReaction(_theme);
                    RenderLayeredFrame();
                    DWORD nowMs = GetTickCount();
                    DWORD maxDblMs = EffectiveDoubleClickMaxMs();
                    DWORD elapsed = nowMs - _firstClickDownMs;
                    if (elapsed >= maxDblMs) {
                        CancelPendingSingleClick();
                        if (_cb.onPopoverRequested) _cb.onPopoverRequested();
                    } else {
                        _hasPendingClick = true;
                        UINT waitMs = static_cast<UINT>(maxDblMs - elapsed);
                        if (waitMs < 15u) waitMs = 15u;
                        SetTimer(_hwnd, kTimerSingleClick, waitMs, nullptr);
                    }
                }
                ApplyTickRate();
            }
            return 0;
        }

        case WM_RBUTTONUP: {
            CancelPendingSingleClick();
            POINT pt{};
            GetCursorPos(&pt);
            ShowContextMenu(pt);
            return 0;
        }

        case WM_MEASUREITEM:
            return _menuHelper.HandleMeasureItem(reinterpret_cast<MEASUREITEMSTRUCT*>(lParam)) ? TRUE : FALSE;

        case WM_DRAWITEM:
            return _menuHelper.HandleDrawItem(reinterpret_cast<const DRAWITEMSTRUCT*>(lParam)) ? TRUE : FALSE;

        default:
            break;
    }
    return DefWindowProcW(_hwnd, msg, wParam, lParam);
}

bool PetWindow::RenderAuditPng(
    ID2D1Factory* d2d,
    IDWriteFactory* dwrite,
    SpriteBank& sprites,
    const std::wstring& petSkin,
    const std::wstring& themePreset,
    bool syncSkinColor,
    bool darkTheme,
    const std::wstring& outPngPath,
    PetExpr expr,
    PetFestival forceFestival,
    bool testJumpPeak,
    bool showUpdateBadge,
    bool showUpdateBubble,
    UINT dpi) {
    if (!d2d || !dwrite) return false;
    if (!sprites.EnsurePetSkin(petSkin, themePreset, syncSkinColor)) return false;
    bool useFest = (forceFestival != PetFestival::None) &&
                   sprites.EnsureFestivalFrame(petSkin, static_cast<int>(forceFestival), themePreset, syncSkinColor);

    float s = ScaleFromDpi((dpi >= 72u) ? dpi : 96u);
    const int w = static_cast<int>(144.0f * s + 0.5f);
    const int h = static_cast<int>(184.0f * s + 0.5f);
    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = w;
    bmi.bmiHeader.biHeight = -h;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    HDC sDc = GetDC(nullptr);
    HDC mDc = CreateCompatibleDC(sDc);
    void* bits = nullptr;
    HBITMAP bmp = CreateDIBSection(sDc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
    ReleaseDC(nullptr, sDc);
    if (!mDc || !bmp || !bits) {
        if (bmp) DeleteObject(bmp);
        if (mDc) DeleteDC(mDc);
        return false;
    }
    HGDIOBJ oldB = SelectObject(mDc, bmp);

    D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties(
        D2D1_RENDER_TARGET_TYPE_DEFAULT,
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
        96.0f, 96.0f);
    ID2D1DCRenderTarget* rt = nullptr;
    ID2D1SolidColorBrush* br = nullptr;
    IDWriteTextFormat* pFmt = nullptr;
    IDWriteTextFormat* bFmt = nullptr;
    ID2D1Bitmap* bmps[kPetStripFrameCount]{};
    ID2D1Bitmap* festBmp = nullptr;
    bool ok = false;

    if (SUCCEEDED(d2d->CreateDCRenderTarget(&props, &rt)) && rt &&
        SUCCEEDED(rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), &br)) && br) {
        rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        dwrite->CreateTextFormat(L"Microsoft YaHei UI", nullptr, DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, 13.0f * s, L"zh-CN", &pFmt);
        if (SUCCEEDED(dwrite->CreateTextFormat(L"Microsoft YaHei UI", nullptr, DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, 13.6f * s, L"zh-CN", &bFmt)) && bFmt) {
            bFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
            bFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            bFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        }

        for (int i = 0; i < kPetStripFrameCount; ++i) {
            const SpriteBuffer* sb = sprites.GetPetFrame(i);
            if (sb && !sb->pbgra.empty()) {
                D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED), 96.0f, 96.0f);
                rt->CreateBitmap(D2D1::SizeU(sb->width, sb->height), sb->pbgra.data(), sb->width * 4, &bp, &bmps[i]);
            }
        }
        if (useFest) {
            const SpriteBuffer* fsb = sprites.GetFestivalFrame();
            if (fsb && !fsb->pbgra.empty()) {
                D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED), 96.0f, 96.0f);
                rt->CreateBitmap(D2D1::SizeU(fsb->width, fsb->height), fsb->pbgra.data(), fsb->width * 4, &bp, &festBmp);
            }
        }

        ThemeColors theme = ResolveThemeForSkin(darkTheme ? L"dark" : L"light", themePreset, syncSkinColor);
        PetMotionEngine eng;
        if (testJumpPeak) eng.SetAuditJumpPeak(expr, useFest && festBmp != nullptr);
        else eng.SetStaticForAudit(expr, useFest && festBmp != nullptr);
        RECT rc{ 0, 0, w, h };
        rt->BindDC(mDc, &rc);
        rt->BeginDraw();
        rt->Clear(ToD2D(theme.windowBg));
        eng.Render(rt, bmps, festBmp, static_cast<float>(w), static_cast<float>(h), theme, br, pFmt, true);
        if (showUpdateBadge || showUpdateBubble) {
            RenderUpdateOverlay(rt, br, bFmt, static_cast<float>(w), static_cast<float>(h), theme, showUpdateBadge, showUpdateBubble, 1.0f, L"松韵 v1.4.0");
        }
        if (SUCCEEDED(rt->EndDraw())) {
            bool topClear = true;
            if (testJumpPeak) {
                const uint8_t* px = static_cast<const uint8_t*>(bits);
                uint8_t bgB = px[0], bgG = px[1], bgR = px[2];
                int checkRows = (std::max)(2, static_cast<int>(2.0f * s + 0.5f));
                for (int y = 0; y < checkRows && y < h && topClear; ++y) {
                    const uint8_t* row = px + y * w * 4;
                    for (int x = 0; x < w; ++x) {
                        int dB = std::abs(static_cast<int>(row[x * 4 + 0]) - static_cast<int>(bgB));
                        int dG = std::abs(static_cast<int>(row[x * 4 + 1]) - static_cast<int>(bgG));
                        int dR = std::abs(static_cast<int>(row[x * 4 + 2]) - static_cast<int>(bgR));
                        if (dB > 2 || dG > 2 || dR > 2) {
                            topClear = false;
                            break;
                        }
                    }
                }
            }
            if (topClear) {
                ok = SpriteBank::SavePbgraToPngFile(outPngPath, static_cast<const uint8_t*>(bits), w, h, w * 4);
            }
        }
    }

    if (festBmp) festBmp->Release();
    for (int i = 0; i < kPetStripFrameCount; ++i) {
        if (bmps[i]) bmps[i]->Release();
    }
    if (bFmt) bFmt->Release();
    if (pFmt) pFmt->Release();
    if (br) br->Release();
    if (rt) rt->Release();
    SelectObject(mDc, oldB);
    DeleteObject(bmp);
    DeleteDC(mDc);
    return ok;
}

} // namespace rime
