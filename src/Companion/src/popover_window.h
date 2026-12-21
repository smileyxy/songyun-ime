#pragma once

#include "pet_engine.h"
#include "sprites.h"
#include "state_store.h"
#include "theme.h"
#include <d2d1.h>
#include <dwrite.h>
#include <functional>
#include <string>
#include <vector>

namespace rime {

struct PopoverHostCallbacks {
    std::function<void()> onOpenManager;
    std::function<void()> onOpenUpdateCheck;
    std::function<void()> onDismissUpdateNotice;
    std::function<void()> onTogglePet;
    std::function<void(const std::vector<std::wstring>&)> onRecentChanged;
    std::function<void(PetExpr)> onPetReact;
};

class PopoverWindow {
public:
    PopoverWindow(ID2D1Factory* d2d, IDWriteFactory* dwrite, SpriteBank& sprites, PopoverHostCallbacks callbacks);
    ~PopoverWindow();

    void ShowAnchored(POINT anchorCenter, RECT avoidRect, const CompanionState& state, const ThemeColors& theme);
    void Hide();
    bool IsVisibleWindow() const;
    HWND Handle() const { return _hwnd; }
    void SetIgnoreOutsideHwnd(HWND h) { _ignoreOutsideHwnd = h; }
    DWORD LastAutoHideTick() const { return _lastAutoHideTick; }
    void SyncState(const CompanionState& state, const ThemeColors& theme);

    static bool RenderAuditPng(
        ID2D1Factory* d2d,
        IDWriteFactory* dwrite,
        SpriteBank& sprites,
        const CompanionState& state,
        bool darkTheme,
        const std::wstring& outPngPath,
        UINT dpi = 96);

    static LRESULT CALLBACK WndProcStatic(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);

private:
    enum HitKind {
        HIT_NONE = 0,
        HIT_CLOSE,
        HIT_UPDATE_OPEN,
        HIT_UPDATE_DISMISS,
        HIT_TRAD,
        HIT_PUNCT,
        HIT_DEPLOY,
        HIT_SYNC,
        HIT_TOGGLE_PET,
        HIT_OPEN_MGR,
        HIT_RECENT_CELL,
        HIT_CAT_TAB,
        HIT_GRID_CELL
    };

    struct HitId {
        HitKind kind = HIT_NONE;
        int index = -1;
        bool operator==(const HitId& o) const { return kind == o.kind && index == o.index; }
        bool operator!=(const HitId& o) const { return !(*this == o); }
    };

    struct LayoutRects {
        RECT brand{};
        RECT title{};
        RECT hint{};
        RECT closeBtn{};
        bool showUpdateBanner = false;
        RECT updateBar{};
        RECT updateUpgradeBtn{};
        RECT updateDismissBtn{};
        RECT tradBtn{};
        RECT punctBtn{};
        RECT deployBtn{};
        RECT syncBtn{};
        RECT div1{};
        RECT recentLbl{};
        RECT recentBox{};
        RECT segBox{};
        RECT gridBox{};
        RECT feedback{};
        RECT div2{};
        RECT togglePetBtn{};
        RECT openMgrBtn{};
        RECT recentCells[6]{};
        RECT catTabs[6]{};
        RECT gridCells[18]{};
    };

    LRESULT WndProc(UINT msg, WPARAM wParam, LPARAM lParam);

    bool EnsureWindowCreated(POINT anchorCenter);
    bool EnsureD2DSurface(int wPx, int hPx);
    void ReleaseD2DSurface();
    void EnsureTextFormats();
    void ReleaseTextFormats();
    void ComputeLayout(int wPx, int hPx, float s);

    HitId HitTest(POINT pt) const;
    void HandleClick(const HitId& id);
    void InsertSymbol(const std::wstring& sym);
    void RunQuickDeployAsync();
    void RunQuickSyncAsync();
    static DWORD WINAPI AsyncTaskThread(LPVOID param);

    void RenderSurface();
    static void DrawPopover(
        ID2D1DCRenderTarget* rt,
        ID2D1SolidColorBrush* br,
        ID2D1StrokeStyle* roundStroke,
        IDWriteTextFormat* fmtTitle,
        IDWriteTextFormat* fmtHint,
        IDWriteTextFormat* fmtBtn,
        IDWriteTextFormat* fmtBtnBold,
        IDWriteTextFormat* fmtSym,
        const CompanionState& state,
        const ThemeColors& theme,
        const LayoutRects& lr,
        int wPx,
        int hPx,
        float s,
        int selectedCat,
        const std::wstring& feedback,
        bool deployBusy,
        bool syncBusy,
        const HitId& hoverId,
        const HitId& pressId);

    void OnWatchTick();

    ID2D1Factory* _d2d = nullptr;
    IDWriteFactory* _dwrite = nullptr;
    PopoverHostCallbacks _cb;

    HWND _hwnd = nullptr;
    HWND _ignoreOutsideHwnd = nullptr;
    DWORD _lastAutoHideTick = 0;
    CompanionState _state;
    ThemeColors _theme = LightTheme();
    UINT _dpi = 96;
    int _winW = 324;
    int _winH = 384;

    int _selectedCat = 0;
    std::wstring _feedback = L"点击任意符号直接上屏，不抢当前窗口焦点";
    bool _deployBusy = false;
    bool _syncBusy = false;
    bool _symReactAlt = false;

    HitId _hoverId;
    HitId _pressId;
    bool _trackingLeave = false;
    bool _inShowAnchored = false;
    bool _prevLmb = false;
    bool _prevRmb = false;
    bool _prevEsc = false;

    LayoutRects _lr{};

    HDC _memDc = nullptr;
    HBITMAP _dibBmp = nullptr;
    HGDIOBJ _oldBmp = nullptr;
    uint8_t* _dibBits = nullptr;
    int _dibW = 0;
    int _dibH = 0;

    ID2D1DCRenderTarget* _rt = nullptr;
    ID2D1SolidColorBrush* _brush = nullptr;
    ID2D1StrokeStyle* _roundCapStroke = nullptr;
    IDWriteTextFormat* _fmtTitle = nullptr;
    IDWriteTextFormat* _fmtHint = nullptr;
    IDWriteTextFormat* _fmtBtn = nullptr;
    IDWriteTextFormat* _fmtBtnBold = nullptr;
    IDWriteTextFormat* _fmtSym = nullptr;
    UINT _fmtDpi = 0;
};

} // namespace rime
