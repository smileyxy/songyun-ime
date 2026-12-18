#pragma once

#include "menu_draw.h"
#include "pet_window.h"
#include "popover_window.h"
#include "sprites.h"
#include "state_store.h"
#include "theme.h"
#include <d2d1.h>
#include <dwrite.h>
#include <memory>
#include <string>

namespace rime {

class TrayHost {
public:
    TrayHost() = default;
    ~TrayHost();

    bool Init(const std::wstring& statePath);
    void Shutdown();

    void OnExternalReloadSignal();
    void OnExternalPopoverSignal();

    static std::vector<std::pair<UINT, ThemedMenuItemData>> BuildTrayMenuEntries(bool isPet);
    static std::vector<std::pair<UINT, ThemedMenuItemData>> BuildTrayMenuEntries(const CompanionState& state);
    static LRESULT CALLBACK WndProcStatic(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);

private:
    LRESULT WndProc(UINT msg, WPARAM wParam, LPARAM lParam);

    bool CreateTrayWindow();
    void AddOrUpdateTrayIcon(bool add);
    void RemoveTrayIcon();
    void ApplyGlobalHotkey();
    void MaybeTriggerQuietUpdateCheck();
    void DismissActiveUpdateNotice();

    bool EnsureGraphics();
    void EnsurePetCreated();
    void EnsurePopoverCreated();

    void ApplyModeAndSyncState(bool reloadFromDisk);
    void TogglePopoverNearCursor();
    void TogglePetAndSave();
    void ShowTrayContextMenu(POINT pt);
    void TrimWorkingSet();

    std::wstring _statePath;
    std::wstring _exeDir;
    CompanionState _state;
    ThemeColors _theme = LightTheme();

    HWND _hwnd = nullptr;
    HICON _trayIcon = nullptr;
    UINT _msgTaskbarCreated = 0;
    bool _hotkeyRegistered = false;
    bool _trayAdded = false;
    bool _pendingTrayClick = false;
    bool _suppressNextTrayUp = false;
    bool _silentCheckInitialPending = false;
    DWORD _lastSilentCheckLaunchTick = 0;

    ID2D1Factory* _d2d = nullptr;
    IDWriteFactory* _dwrite = nullptr;
    SpriteBank _sprites;
    std::unique_ptr<PetWindow> _pet;
    std::unique_ptr<PopoverWindow> _popover;
    ThemedMenuHelper _menuHelper;
};

} // namespace rime
