#include "tray_host.h"
#include "product_identity.h"
#include "../res/resource.h"
#include <shellapi.h>

namespace rime {

namespace {

constexpr wchar_t kTrayClassName[] = L"RimeWeaselNativeTrayHostWnd";
constexpr UINT kWmTrayCallback = WM_APP + 10;
constexpr UINT kTrayIconId = 1;
constexpr int  kHotkeyToggleId = 0x524D; // 'RM'
constexpr UINT_PTR kTimerInitialTrim = 301;
constexpr UINT_PTR kTimerTraySingleClick = 302;
constexpr UINT_PTR kTimerQuietUpdateCheck = 303;

enum TrayMenuCmd {
    IDM_TRAY_UPDATE  = 2000,
    IDM_TRAY_POPOVER = 2001,
    IDM_TRAY_MANAGER = 2002,
    IDM_TRAY_PET     = 2003,
    IDM_TRAY_DEPLOY  = 2004,
    IDM_TRAY_SYNC    = 2005,
    IDM_TRAY_EXIT    = 2006
};

bool RegisterTrayClass() {
    static bool registered = false;
    if (registered) return true;
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = &TrayHost::WndProcStatic;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpszClassName = kTrayClassName;
    registered = (RegisterClassExW(&wc) != 0 || GetLastError() == ERROR_CLASS_ALREADY_EXISTS);
    return registered;
}

} // namespace

TrayHost::~TrayHost() {
    Shutdown();
}

LRESULT CALLBACK TrayHost::WndProcStatic(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    TrayHost* self = nullptr;
    if (msg == WM_NCCREATE) {
        auto cs = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = reinterpret_cast<TrayHost*>(cs->lpCreateParams);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        self->_hwnd = hwnd;
    } else {
        self = reinterpret_cast<TrayHost*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    }
    return self ? self->WndProc(msg, wParam, lParam) : DefWindowProcW(hwnd, msg, wParam, lParam);
}

bool TrayHost::CreateTrayWindow() {
    if (_hwnd) return true;
    if (!RegisterTrayClass()) return false;
    _msgTaskbarCreated = RegisterWindowMessageW(L"TaskbarCreated");

    // Top-level hidden window (not HWND_MESSAGE) so TaskbarCreated and WM_SETTINGCHANGE are received.
    HWND h = CreateWindowExW(
        WS_EX_TOOLWINDOW,
        kTrayClassName,
        L"RimeCompanionTrayHost",
        WS_OVERLAPPED,
        0, 0, 0, 0,
        nullptr, nullptr, GetModuleHandleW(nullptr), this);
    return h != nullptr;
}

bool TrayHost::Init(const std::wstring& statePath) {
    _statePath = statePath.empty() ? GetDefaultStatePath() : statePath;
    _exeDir = GetExeDir();
    _state = LoadCompanionState(_statePath);
    if (SanitizeCompanionMode(_state.companionMode) == L"off") {
        return false;
    }
    _theme = ResolveThemeForSkin(_state.uiThemeMode, _state.themePreset, _state.petSyncSkinColor);

    if (!CreateTrayWindow()) return false;

    int cx = GetSystemMetrics(SM_CXSMICON);
    int cy = GetSystemMetrics(SM_CYSMICON);
    _trayIcon = static_cast<HICON>(LoadImageW(
        GetModuleHandleW(nullptr),
        MAKEINTRESOURCEW(IDI_APP_ICON),
        IMAGE_ICON,
        cx > 0 ? cx : 16,
        cy > 0 ? cy : 16,
        LR_DEFAULTCOLOR));
    AddOrUpdateTrayIcon(true);
    ApplyGlobalHotkey();

    ApplyModeAndSyncState(false);

    // One-shot startup trim after shell registration settles so resident tray WSS stays minimal.
    SetTimer(_hwnd, kTimerInitialTrim, 1500, nullptr);
    if (_state.petUpdateNotifyEnabled) {
        _silentCheckInitialPending = true;
        SetTimer(_hwnd, kTimerQuietUpdateCheck, 60000, nullptr);
    }
    return true;
}

void TrayHost::Shutdown() {
    if (_hwnd) {
        KillTimer(_hwnd, kTimerInitialTrim);
        KillTimer(_hwnd, kTimerTraySingleClick);
        KillTimer(_hwnd, kTimerQuietUpdateCheck);
        _pendingTrayClick = false;
        if (_hotkeyRegistered) {
            UnregisterHotKey(_hwnd, kHotkeyToggleId);
            _hotkeyRegistered = false;
        }
    }
    _menuHelper.Destroy();
    if (_popover) {
        _popover->Hide();
        _popover.reset();
    }
    if (_pet) {
        _pet->StopAndDestroy();
        _pet.reset();
    }
    _sprites.ReleasePets();
    if (_dwrite) { _dwrite->Release(); _dwrite = nullptr; }
    if (_d2d)    { _d2d->Release();    _d2d = nullptr; }

    RemoveTrayIcon();
    if (_trayIcon) {
        DestroyIcon(_trayIcon);
        _trayIcon = nullptr;
    }
    if (_hwnd) {
        DestroyWindow(_hwnd);
        _hwnd = nullptr;
    }
}

void TrayHost::AddOrUpdateTrayIcon(bool add) {
    if (!_hwnd || !_trayIcon) return;
    NOTIFYICONDATAW nid{};
    nid.cbSize = sizeof(nid);
    nid.hWnd = _hwnd;
    nid.uID = kTrayIconId;
    nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
    nid.uCallbackMessage = kWmTrayCallback;
    nid.hIcon = _trayIcon;
    std::wstring hk = FormatHotkeyDisplay(_state.hotkeyCompanionPopover);
    std::wstring tip = hk.empty()
        ? std::wstring(kCompanionNameZh)
        : (std::wstring(kCompanionNameZh) + L" (" + hk + L")");
    if (_state.HasActiveUpdateNotice()) {
        tip += L" · 发现新版";
    }
    wcsncpy_s(nid.szTip, tip.c_str(), _TRUNCATE);
    BOOL ok = Shell_NotifyIconW(add ? NIM_ADD : NIM_MODIFY, &nid);
    if (!ok && !add) {
        ok = Shell_NotifyIconW(NIM_ADD, &nid);
    }
    if (ok) {
        _trayAdded = true;
    }
}

void TrayHost::ApplyGlobalHotkey() {
    if (!_hwnd) return;
    if (_hotkeyRegistered) {
        UnregisterHotKey(_hwnd, kHotkeyToggleId);
        _hotkeyRegistered = false;
    }
    UINT mods = 0, vk = 0;
    if (ParseCanonicalHotkey(_state.hotkeyCompanionPopover, mods, vk)) {
        _hotkeyRegistered = (RegisterHotKey(_hwnd, kHotkeyToggleId, mods | MOD_NOREPEAT, vk) == TRUE);
    }
}

void TrayHost::MaybeTriggerQuietUpdateCheck() {
    if (!_state.petUpdateNotifyEnabled) return;
    QUERY_USER_NOTIFICATION_STATE quns = QUNS_ACCEPTS_NOTIFICATIONS;
    if (SUCCEEDED(SHQueryUserNotificationState(&quns))) {
        if (quns == QUNS_BUSY || quns == QUNS_RUNNING_D3D_FULL_SCREEN ||
            quns == QUNS_PRESENTATION_MODE || quns == QUNS_NOT_PRESENT) {
            return;
        }
    }
    DWORD now = GetTickCount();
    if (_lastSilentCheckLaunchTick != 0 && (now - _lastSilentCheckLaunchTick) < 1800000u) {
        return;
    }
    if (!IsQuietUpdateCheckDue(_state.lastQuietUpdateCheckUtc, 24ULL)) {
        return;
    }
    _lastSilentCheckLaunchTick = now;
    LaunchSilentUpdateCheckAsync(_exeDir);
}

void TrayHost::DismissActiveUpdateNotice() {
    if (!_state.pendingSuiteUpdateVersion.empty()) {
        _state.dismissedSuiteUpdateVersion = _state.pendingSuiteUpdateVersion;
    }
    if (!_state.pendingWeaselUpdateVersion.empty()) {
        _state.dismissedWeaselUpdateVersion = _state.pendingWeaselUpdateVersion;
    }
    SaveCompanionFields(_statePath, _state);
    AddOrUpdateTrayIcon(false);
    if (_pet) _pet->SyncState(_state, _theme);
    if (_popover) _popover->SyncState(_state, _theme);
}

void TrayHost::RemoveTrayIcon() {
    if (!_hwnd || !_trayAdded) return;
    NOTIFYICONDATAW nid{};
    nid.cbSize = sizeof(nid);
    nid.hWnd = _hwnd;
    nid.uID = kTrayIconId;
    Shell_NotifyIconW(NIM_DELETE, &nid);
    _trayAdded = false;
}

bool TrayHost::EnsureGraphics() {
    if (!_d2d) {
        if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, &_d2d)) || !_d2d) {
            return false;
        }
    }
    if (!_dwrite) {
        if (FAILED(DWriteCreateFactory(
                DWRITE_FACTORY_TYPE_SHARED,
                __uuidof(IDWriteFactory),
                reinterpret_cast<IUnknown**>(&_dwrite))) || !_dwrite) {
            return false;
        }
    }
    return true;
}

void TrayHost::EnsurePetCreated() {
    if (_pet) return;
    if (!EnsureGraphics()) return;

    PetHostCallbacks cb{};
    cb.onPopoverRequested = [this]() { TogglePopoverNearCursor(); };
    cb.onOpenManager = [this]() { OpenOrFocusManager(_exeDir); };
    cb.onOpenUpdateCheck = [this]() { OpenManagerCheckUpdate(_exeDir); };
    cb.onSwitchSkin = [this](const std::wstring& skin) {
        _state.petSkin = SanitizePetSkin(skin);
        SaveCompanionFields(_statePath, _state);
        if (_pet) _pet->SyncState(_state, _theme);
    };
    cb.onSelectCostume = [this](const std::wstring& costume) {
        _state.petCostume = SanitizePetCostume(costume);
        SaveCompanionFields(_statePath, _state);
        if (_pet) _pet->SyncState(_state, _theme);
    };
    cb.onSelectIdleFreq = [this](const std::wstring& idleFreq) {
        _state.petIdleFreq = SanitizePetIdleFreq(idleFreq);
        SaveCompanionFields(_statePath, _state);
        if (_pet) _pet->SyncState(_state, _theme);
    };
    cb.onToggleFestivalEgg = [this](bool enabled) {
        _state.petFestivalEggEnabled = enabled;
        SaveCompanionFields(_statePath, _state);
        if (_pet) _pet->SyncState(_state, _theme);
    };
    cb.onToggleSyncSkinColor = [this](bool syncCol) {
        _state.petSyncSkinColor = syncCol;
        SaveCompanionFields(_statePath, _state);
        _theme = ResolveThemeForSkin(_state.uiThemeMode, _state.themePreset, _state.petSyncSkinColor);
        if (_pet) _pet->SyncState(_state, _theme);
        if (_popover) _popover->SyncState(_state, _theme);
    };
    cb.onToggleEdgeDock = [this](bool dock) {
        _state.petEdgeDock = dock;
        SaveCompanionFields(_statePath, _state);
        if (_pet) _pet->SyncState(_state, _theme);
    };
    cb.onGestureHintShown = [this]() {
        _state.petGestureHintShown = true;
        SaveCompanionFields(_statePath, _state);
    };
    cb.onHideToTray = [this]() {
        _state.companionMode = L"tray";
        SaveCompanionFields(_statePath, _state);
        ApplyModeAndSyncState(false);
    };
    cb.onExitApp = [this]() {
        PostQuitMessage(0);
    };
    cb.onSavePosition = [this](int x, int y) {
        _state.petPosX = x;
        _state.petPosY = y;
        SaveCompanionFields(_statePath, _state);
    };
    cb.onSaveSize = [this](int sizePx, int posX, int posY) {
        _state.petSizePx = SanitizePetSizePx(sizePx);
        if (!(posX == -1 && posY == -1)) {
            _state.petPosX = posX;
            _state.petPosY = posY;
        }
        SaveCompanionFields(_statePath, _state);
    };
    cb.onDismissPopover = [this]() {
        if (_popover && _popover->IsVisibleWindow()) _popover->Hide();
    };
    cb.getPopoverHwnd = [this]() -> HWND {
        return (_popover && _popover->IsVisibleWindow()) ? _popover->Handle() : nullptr;
    };

    _pet.reset(new PetWindow(_d2d, _dwrite, _sprites, std::move(cb)));
}

void TrayHost::EnsurePopoverCreated() {
    if (_popover) return;
    if (!EnsureGraphics()) return;

    PopoverHostCallbacks cb{};
    cb.onOpenManager = [this]() { OpenOrFocusManager(_exeDir); };
    cb.onOpenUpdateCheck = [this]() { OpenManagerCheckUpdate(_exeDir); };
    cb.onDismissUpdateNotice = [this]() { DismissActiveUpdateNotice(); };
    cb.onTogglePet = [this]() { TogglePetAndSave(); };
    cb.onRecentChanged = [this](const std::vector<std::wstring>& rec) {
        _state.recentSymbols = rec;
        SaveCompanionFields(_statePath, _state);
    };
    cb.onPetReact = [this](PetExpr expr) {
        if (_pet && _pet->IsVisibleWindow()) {
            _pet->TriggerExternalReaction(expr);
        }
    };

    _popover.reset(new PopoverWindow(_d2d, _dwrite, _sprites, std::move(cb)));
    _popover->SetIgnoreOutsideHwnd(_pet ? _pet->Handle() : nullptr);
}

void TrayHost::ApplyModeAndSyncState(bool reloadFromDisk) {
    if (reloadFromDisk) {
        bool loaded = false;
        CompanionState next = LoadCompanionState(_statePath, &loaded);
        if (loaded) _state = next;
    }
    _state.companionMode = SanitizeCompanionMode(_state.companionMode);
    _state.petSkin = SanitizePetSkin(_state.petSkin);
    _state.themePreset = SanitizeThemePreset(_state.themePreset);
    _theme = ResolveThemeForSkin(_state.uiThemeMode, _state.themePreset, _state.petSyncSkinColor);
    if (reloadFromDisk) {
        ApplyGlobalHotkey();
        AddOrUpdateTrayIcon(false);
        if (_hwnd) {
            if (_state.petUpdateNotifyEnabled) {
                SetTimer(_hwnd, kTimerQuietUpdateCheck, 1800000, nullptr);
            } else {
                KillTimer(_hwnd, kTimerQuietUpdateCheck);
                _silentCheckInitialPending = false;
            }
        }
    }

    if (_state.companionMode == L"off") {
        if (_popover) _popover->Hide();
        if (_pet) _pet->StopAndDestroy();
        _sprites.ReleasePets();
        PostQuitMessage(0);
        return;
    }

    if (_state.companionMode == L"pet") {
        bool hadPetWindow = (_pet && _pet->Handle() != nullptr);
        EnsurePetCreated();
        if (_pet) {
            if (hadPetWindow) {
                _pet->SyncState(_state, _theme);
            } else {
                _pet->StartVisible(_state, _theme);
            }
        }
    } else {
        if (_pet) {
            _pet->StopAndDestroy();
        }
        _sprites.ReleasePets();
        TrimWorkingSet();
    }

    if (_popover) {
        _popover->SyncState(_state, _theme);
    }
}

void TrayHost::TogglePopoverNearCursor() {
    if (_popover && _popover->IsVisibleWindow()) {
        _popover->Hide();
        return;
    }
    if (_popover && (GetTickCount() - _popover->LastAutoHideTick()) < 260u) {
        return;
    }

    bool loaded = false;
    CompanionState nextSt = LoadCompanionState(_statePath, &loaded);
    if (loaded) _state = nextSt;
    _theme = ResolveThemeForSkin(_state.uiThemeMode, _state.themePreset, _state.petSyncSkinColor);
    EnsurePopoverCreated();
    if (!_popover) return;
    _popover->SetIgnoreOutsideHwnd((_pet && _pet->IsVisibleWindow()) ? _pet->Handle() : nullptr);

    POINT anchor{};
    RECT avoid{};
    if (_pet && _pet->IsVisibleWindow()) {
        avoid = _pet->VisualBounds();
        anchor = POINT{ (avoid.left + avoid.right) / 2, avoid.top };
    } else {
        GetCursorPos(&anchor);
    }
    _popover->ShowAnchored(anchor, avoid, _state, _theme);
}

void TrayHost::TogglePetAndSave() {
    std::wstring cur = SanitizeCompanionMode(_state.companionMode);
    _state.companionMode = (cur == L"pet") ? L"tray" : L"pet";
    SaveCompanionFields(_statePath, _state);
    ApplyModeAndSyncState(false);
}

void TrayHost::OnExternalReloadSignal() {
    ApplyModeAndSyncState(true);
}

void TrayHost::OnExternalPopoverSignal() {
    TogglePopoverNearCursor();
}

void TrayHost::TrimWorkingSet() {
    SetProcessWorkingSetSize(GetCurrentProcess(), static_cast<SIZE_T>(-1), static_cast<SIZE_T>(-1));
}

std::vector<std::pair<UINT, ThemedMenuItemData>> TrayHost::BuildTrayMenuEntries(bool isPet) {
    CompanionState dummy;
    dummy.companionMode = isPet ? L"pet" : L"tray";
    return BuildTrayMenuEntries(dummy);
}

std::vector<std::pair<UINT, ThemedMenuItemData>> TrayHost::BuildTrayMenuEntries(const CompanionState& state) {
    bool isPet = (SanitizeCompanionMode(state.companionMode) == L"pet");
    std::wstring hk = FormatHotkeyDisplay(state.hotkeyCompanionPopover);
    std::wstring popLbl = hk.empty() ? L"打开松韵快捷面板" : (L"打开松韵快捷面板 (" + hk + L")");

    std::vector<std::pair<UINT, ThemedMenuItemData>> entries;
    if (state.HasActiveUpdateNotice()) {
        entries.push_back({ IDM_TRAY_UPDATE, { state.BuildUpdateMenuText(), false, false, true, true } });
        entries.push_back({ 0,               { L"", true, false, false, false } });
    }
    entries.push_back({ IDM_TRAY_POPOVER, { popLbl, false, false, !state.HasActiveUpdateNotice(), true } });
    entries.push_back({ IDM_TRAY_MANAGER, { kOpenManagerLabelZh, false, false, false, true } });
    entries.push_back({ 0,                { L"", true, false, false, false } });
    entries.push_back({ IDM_TRAY_PET,     { isPet ? L"切换：收起桌宠到托盘" : L"切换：唤出桌面小狼", false, isPet, false, true } });
    entries.push_back({ 0,                { L"", true, false, false, false } });
    entries.push_back({ IDM_TRAY_DEPLOY,  { L"立即触发重新部署", false, false, false, true } });
    entries.push_back({ IDM_TRAY_SYNC,    { L"立即同步多端词库", false, false, false, true } });
    entries.push_back({ 0,                { L"", true, false, false, false } });
    entries.push_back({ IDM_TRAY_EXIT,    { L"退出快捷助手", false, false, false, true } });
    return entries;
}

void TrayHost::ShowTrayContextMenu(POINT pt) {
    bool loaded = false;
    CompanionState latest = LoadCompanionState(_statePath, &loaded);
    if (loaded) _state = latest;
    _theme = ResolveThemeForSkin(_state.uiThemeMode, _state.themePreset, _state.petSyncSkinColor);

    UINT dpi = GetPointDpiSafe(pt);
    std::vector<std::pair<UINT, ThemedMenuItemData>> entries = BuildTrayMenuEntries(_state);

    HMENU hMenu = _menuHelper.Build(_theme, dpi, entries);
    if (!hMenu) return;

    SetForegroundWindow(_hwnd);
    UINT cmd = TrackPopupMenuEx(
        hMenu,
        TPM_RIGHTALIGN | TPM_BOTTOMALIGN | TPM_RETURNCMD | TPM_RIGHTBUTTON,
        pt.x, pt.y, _hwnd, nullptr);
    PostMessageW(_hwnd, WM_NULL, 0, 0);

    DestroyMenu(hMenu);
    _menuHelper.Destroy();

    switch (cmd) {
        case IDM_TRAY_UPDATE:
            OpenManagerCheckUpdate(_exeDir);
            break;
        case IDM_TRAY_POPOVER:
            TogglePopoverNearCursor();
            break;
        case IDM_TRAY_MANAGER:
            OpenOrFocusManager(_exeDir);
            break;
        case IDM_TRAY_PET:
            TogglePetAndSave();
            break;
        case IDM_TRAY_DEPLOY:
            LaunchWeaselDeployAsync(_state);
            break;
        case IDM_TRAY_SYNC:
            TriggerQuickSyncOrOpenManager(_state, _exeDir);
            break;
        case IDM_TRAY_EXIT:
            PostQuitMessage(0);
            break;
        default:
            break;
    }
}

LRESULT TrayHost::WndProc(UINT msg, WPARAM wParam, LPARAM lParam) {
    if (_msgTaskbarCreated != 0 && msg == _msgTaskbarCreated) {
        AddOrUpdateTrayIcon(true);
        return 0;
    }

    switch (msg) {
        case WM_HOTKEY:
            if (static_cast<int>(wParam) == kHotkeyToggleId) {
                TogglePopoverNearCursor();
                return 0;
            }
            break;

        case WM_TIMER:
            if (wParam == kTimerInitialTrim) {
                KillTimer(_hwnd, kTimerInitialTrim);
                TrimWorkingSet();
                return 0;
            }
            if (wParam == kTimerTraySingleClick) {
                KillTimer(_hwnd, kTimerTraySingleClick);
                bool fire = _pendingTrayClick;
                _pendingTrayClick = false;
                if (fire) TogglePopoverNearCursor();
                return 0;
            }
            if (wParam == kTimerQuietUpdateCheck) {
                if (_silentCheckInitialPending) {
                    _silentCheckInitialPending = false;
                    SetTimer(_hwnd, kTimerQuietUpdateCheck, 1800000, nullptr);
                }
                MaybeTriggerQuietUpdateCheck();
                return 0;
            }
            break;

        case WM_SETTINGCHANGE: {
            if (SanitizeUiThemeMode(_state.uiThemeMode) == L"auto") {
                const wchar_t* area = reinterpret_cast<const wchar_t*>(lParam);
                if (!area || wcscmp(area, L"ImmersiveColorSet") == 0) {
                    _theme = ResolveThemeForSkin(_state.uiThemeMode, _state.themePreset, _state.petSyncSkinColor);
                    if (_pet) _pet->SyncState(_state, _theme);
                    if (_popover) _popover->SyncState(_state, _theme);
                }
            }
            return 0;
        }

        case WM_MEASUREITEM: {
            auto mis = reinterpret_cast<MEASUREITEMSTRUCT*>(lParam);
            if (_menuHelper.HandleMeasureItem(mis)) return TRUE;
            break;
        }

        case WM_DRAWITEM: {
            auto dis = reinterpret_cast<const DRAWITEMSTRUCT*>(lParam);
            if (_menuHelper.HandleDrawItem(dis)) return TRUE;
            break;
        }

        case kWmTrayCallback: {
            UINT ev = LOWORD(lParam);
            if (ev == WM_LBUTTONUP) {
                if (_suppressNextTrayUp) {
                    _suppressNextTrayUp = false;
                    return 0;
                }
                _pendingTrayClick = true;
                SetTimer(_hwnd, kTimerTraySingleClick, 200, nullptr);
                return 0;
            }
            if (ev == WM_LBUTTONDBLCLK) {
                KillTimer(_hwnd, kTimerTraySingleClick);
                _pendingTrayClick = false;
                _suppressNextTrayUp = true;
                if (_popover && _popover->IsVisibleWindow()) _popover->Hide();
                OpenOrFocusManager(_exeDir);
                return 0;
            }
            if (ev == WM_RBUTTONUP || ev == WM_CONTEXTMENU) {
                KillTimer(_hwnd, kTimerTraySingleClick);
                _pendingTrayClick = false;
                if (_popover && _popover->IsVisibleWindow()) _popover->Hide();
                POINT pt{};
                GetCursorPos(&pt);
                ShowTrayContextMenu(pt);
                return 0;
            }
            break;
        }
    }
    return DefWindowProcW(_hwnd, msg, wParam, lParam);
}

} // namespace rime
