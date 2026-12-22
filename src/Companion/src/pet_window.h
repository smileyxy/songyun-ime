#pragma once

#include "menu_draw.h"
#include "pet_engine.h"
#include "sprites.h"
#include "state_store.h"
#include "theme.h"
#include <array>
#include <d2d1.h>
#include <dwrite.h>
#include <functional>

namespace rime {

struct PetHostCallbacks {
    std::function<void()> onPopoverRequested;
    std::function<void()> onOpenManager;
    std::function<void()> onOpenUpdateCheck;
    std::function<void(const std::wstring& skin)> onSwitchSkin;
    std::function<void(const std::wstring& costume)> onSelectCostume;
    std::function<void(const std::wstring& idleFreq)> onSelectIdleFreq;
    std::function<void(bool enabled)> onToggleFestivalEgg;
    std::function<void(bool syncColor)> onToggleSyncSkinColor;
    std::function<void(bool edgeDock)> onToggleEdgeDock;
    std::function<void()> onGestureHintShown;
    std::function<void()> onHideToTray;
    std::function<void()> onExitApp;
    std::function<void(int x, int y)> onSavePosition;
    std::function<void(int sizePx, int posX, int posY)> onSaveSize;
    std::function<void()> onDismissPopover;
    std::function<HWND()> getPopoverHwnd;
};

class PetWindow {
public:
    PetWindow(ID2D1Factory* d2d, IDWriteFactory* dwrite, SpriteBank& sprites, PetHostCallbacks callbacks);
    ~PetWindow();

    void StartVisible(const CompanionState& state, const ThemeColors& theme);
    void StopAndDestroy();
    void SyncState(const CompanionState& state, const ThemeColors& theme);
    void TriggerExternalReaction(PetExpr expr);

    bool IsVisibleWindow() const;
    HWND Handle() const { return _hwnd; }
    RECT Bounds() const;
    RECT VisualBounds() const;

    static bool RunCursorSelfTest(ID2D1Factory* d2d);
    static bool RenderCursorAuditPng(ID2D1Factory* d2d, UINT dpi, const std::wstring& outPngPath);
    static bool RenderAuditPng(
        ID2D1Factory* d2d,
        IDWriteFactory* dwrite,
        SpriteBank& sprites,
        const std::wstring& petSkin,
        const std::wstring& themePreset,
        bool syncSkinColor,
        bool darkTheme,
        const std::wstring& outPngPath,
        PetExpr expr = PetExpr::Idle,
        PetFestival forceFestival = PetFestival::None,
        bool testJumpPeak = false,
        bool showUpdateBadge = false,
        bool showUpdateBubble = false,
        UINT dpi = 96,
        const wchar_t* bubbleTextOverride = nullptr,
        float auditSwirlProgress = 0.0f);

    static bool RenderAuditRigPng(
        ID2D1Factory* d2d,
        IDWriteFactory* dwrite,
        SpriteBank& sprites,
        const std::wstring& petSkin,
        const std::wstring& themePreset,
        bool syncSkinColor,
        bool darkTheme,
        const std::wstring& outPngPath,
        bool isMilkTea,
        TypingMood mood,
        float heat,
        float leftPress,
        float rightPress,
        float milkTeaElapsedSec,
        UINT dpi = 144);
    static bool RenderAuditRigKeyPng(
        ID2D1Factory* d2d,
        IDWriteFactory* dwrite,
        SpriteBank& sprites,
        const std::wstring& petSkin,
        const std::wstring& themePreset,
        bool syncSkinColor,
        bool darkTheme,
        const std::wstring& outPngPath,
        const RawKeyStrike& strike,
        UINT dpi = 192);
    static bool ClassifyRawKey(
        USHORT makeCode,
        USHORT flags,
        bool shiftDown,
        bool capsOn,
        bool suppressChars,
        bool maskPassword,
        RawKeyStrike& outStrike);
    static bool IsPrivacyProcessName(const wchar_t* exeName);

    enum class PetTouchZone { Outside = 0, Head = 1, Belly = 2 };
    static PetTouchZone ClassifyTouchZone(int y, int winH);
    static bool StepCircleSwirlAccum(float prevAngleRad, float curAngleRad, bool hasPrev, float radiusPx, float minRadiusPx, DWORD gapMs, float& accumRad);
    static uint8_t ClassifySwirlQuadrantBit(float dxC, float dyC, float deadzonePx);
    static bool ShouldShowSwirlCharge(float absAccumRad, int spanX, int spanY, uint8_t quadrantMask, float dpiScale, bool requireAllFourQuadrants = false);
    static bool ShouldResetHoverVisitAfterLeave(DWORD lastLeaveMs, DWORD nowMs);
    static bool IsGestureInProgressForHover(int strokeFlips, int tickleFlips, float swirlAccumRad);

    static constexpr DWORD kDoubleClickMaxMs = 200;
    static constexpr int kDoubleClickMaxDistPx = 6;
    static bool IsStrictDoubleClick(DWORD firstDownMs, DWORD secondDownMs, POINT firstPt, POINT secondPt, DWORD maxIntervalMs);
    static bool MatchesWeaselPanelSignature(LONG style, LONG exStyle, const wchar_t* className, int titleLen);
    static bool MatchesGenericCandidatePopupSignature(LONG style, LONG exStyle, const wchar_t* className, int titleLen);
    static bool IsNormalOccludingWindow(LONG style, LONG exStyle, bool visible, bool iconic, bool cloaked, bool sameProcess, const wchar_t* className);
    static bool IsWindowCoveringMonitorAsFullscreen(const RECT& winRect, const RECT& monitorRect, const RECT& workRect, LONG style, bool isZoomed, const wchar_t* className, bool qunsReportsFullscreen);

    static LRESULT CALLBACK WndProcStatic(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);
    static void CALLBACK WinEventProcStatic(HWINEVENTHOOK hook, DWORD event, HWND hwnd, LONG idObject, LONG idChild, DWORD idThread, DWORD dwmsEventTime);

private:
    LRESULT WndProc(UINT msg, WPARAM wParam, LPARAM lParam);

    bool EnsureWindowCreated();
    bool EnsureD2DSurface(int wPx, int hPx);
    void ReleaseD2DSurface();
    bool EnsureD2DFrameBitmaps(const std::wstring& skin, const std::wstring& themePreset, bool syncSkinColor);
    bool EnsureD2DRigBitmaps(const std::wstring& skin, const std::wstring& themePreset, bool syncSkinColor);
    bool EnsureD2DFestivalBitmap(const std::wstring& skin, PetFestival activeFest, const std::wstring& themePreset, bool syncSkinColor);
    void ReleaseD2DFestivalBitmap();
    void ReleaseD2DRigBitmaps();
    void ReleaseD2DFrameBitmaps();
    void UpdateRawInputRegistration();
    void ResetRawKeyState();
    bool IsFocusedControlPassword(bool forceRefresh);
    void RefreshActiveFestivalAndRestState(bool triggerStarburst);

    void RenderLayeredFrame();
    void ApplyTickRate();
    void ApplyTickRateCached(int dockSide, bool cursorInHotZone, bool wantPeek);
    void ReevaluateActivityState();
    bool QueryIsFullscreenOnPetMonitor() const;
    bool HasVisibleNormalWindowAbove() const;
    void EnsureTopmostZOrder(bool forceReassert);
    bool ProbeWeaselCandidateVisible(DWORD nowMs);
    bool PollWeaselServerIoActive(DWORD nowMs);
    void CloseWeaselProcHandle();
    void OnAnimTick();
    void FlushPendingSizeSave();
    void RenderAtCurrentLocation(int dockSide);
    void MaybeStartUpdateBubble();
    static void RenderUpdateOverlay(
        ID2D1RenderTarget* rt,
        ID2D1SolidColorBrush* brush,
        IDWriteTextFormat* bubbleFmt,
        float w,
        float h,
        const ThemeColors& theme,
        bool showBadge,
        bool showBubble,
        float bubbleAlpha,
        const std::wstring& bubbleText);

    POINT ClampToWorkArea(int rawX, int rawY) const;
    int GetDockSide(RECT& outWork) const;
    bool IsCursorInEdgeHotZone() const;
    bool WantEdgePeekAt(DWORD nowMs, bool updateTimestamp);
    void UpdateWindowSizeFromState(bool keepEdgeAnchor, bool savePos);
    void ClampAndApplyPosition(bool savePos);
    void RestoreSavedPosition();
    void ShowContextMenu(POINT screenPt);
    DWORD EffectiveDoubleClickMaxMs() const;
    void CancelPendingSingleClick();
    void ResetTouchGestures();
    void ResetSwirlTracker();
    void CancelHoverEnterTimer();
    bool CanTriggerHoverReaction(DWORD nowMs) const;
    bool ProcessSwirlPoint(POINT pt, DWORD nowMs, float s, bool& outSwirlingNow);
    void EnsureCustomCursors(UINT dpi, bool is3b);
    void ReleaseCustomCursors();
    HCURSOR SelectActiveCursor(DWORD nowMs) const;
    void ApplyActiveCursor(DWORD nowMs);
    void StepCursorAnimation(float dt, DWORD nowMs);
    bool IsPopoverVisible() const;

    ID2D1Factory* _d2d = nullptr;
    IDWriteFactory* _dwrite = nullptr;
    SpriteBank& _sprites;
    PetHostCallbacks _cb;

    HWND _hwnd = nullptr;
    HWINEVENTHOOK _fgHook = nullptr;
    HPOWERNOTIFY _powerNotify = nullptr;
    bool _wtsRegistered = false;

    CompanionState _state;
    ThemeColors _theme = LightTheme();
    UINT _dpi = 96;
    int _winW = 108;
    int _winH = 138;
    int _anchorX = 0;
    int _anchorY = 0;

    PetMotionEngine _engine;
    HDC _memDc = nullptr;
    HBITMAP _dibBmp = nullptr;
    HGDIOBJ _oldBmp = nullptr;
    uint8_t* _dibBits = nullptr;
    int _dibW = 0;
    int _dibH = 0;

    ID2D1DCRenderTarget* _rt = nullptr;
    ID2D1SolidColorBrush* _brush = nullptr;
    IDWriteTextFormat* _partFmt = nullptr;
    IDWriteTextFormat* _bubbleFmt = nullptr;
    IDWriteTextFormat* _keyCharFmt = nullptr;
    ID2D1Bitmap* _frameBmps[kPetStripFrameCount]{};
    ID2D1Bitmap* _rigBmps[kPetRigFrameCount]{};
    ID2D1Bitmap* _dynArmBmps[2]{};
    ID2D1Bitmap* _festBmp = nullptr;
    std::wstring _gpuSkinKey;
    std::wstring _gpuRigKey;
    std::wstring _gpuFestKey;
    bool _rawInputRegistered = false;
    std::array<bool, 512> _pressedKeys{};
    std::array<ULONGLONG, 512> _pressedKeyTicks{};
    bool _lShiftDown = false;
    bool _rShiftDown = false;
    bool _ctrlDown = false;
    bool _altDown = false;
    bool _winDown = false;
    bool _focusedIsPassword = false;
    HWND _lastPwdCheckFg = nullptr;
    ULONGLONG _lastPwdCheckTick = 0;
    uint32_t _ioFallbackStrikeSeq = 0;
    ULONGLONG _lastIoStrikeOps = 0;
    PetFestival _todayFestival = PetFestival::None;
    PetFestival _activeFestival = PetFestival::None;
    int _lastCheckedYmd = 0;
    DWORD _lastDateCheckMs = 0;

    bool _dragging = false;
    bool _movedDuringDrag = false;
    POINT _dragStartScreen{};
    POINT _dragStartLoc{};
    int _lastDragX = 0;
    int _strokeLastX = 0;
    int _strokeLastDir = 0;
    int _strokeFlips = 0;
    int _strokeAccumPx = 0;
    DWORD _strokeLastFlipMs = 0;
    DWORD _strokeCooldownMs = 0;
    bool _strokeHasPos = false;
    int _tickleLastX = 0;
    int _tickleLastY = 0;
    int _tickleLastDirX = 0;
    int _tickleLastDirY = 0;
    int _tickleFlips = 0;
    int _tickleAccumPx = 0;
    DWORD _tickleLastFlipMs = 0;
    DWORD _tickleCooldownMs = 0;
    bool _tickleHasPos = false;
    bool _swirlHasAngle = false;
    float _swirlLastAngle = 0.0f;
    float _swirlAccumRad = 0.0f;
    float _swirlPeakAccumRad = 0.0f;
    uint8_t _swirlQuadrantMask = 0u;
    DWORD _swirlLastMoveMs = 0;
    DWORD _swirlCooldownMs = 0;
    int _swirlMinX = 0;
    int _swirlMaxX = 0;
    int _swirlMinY = 0;
    int _swirlMaxY = 0;
    bool _swirlMidSparkleSent = false;
    DWORD _gestureGlobalCooldownMs = 0;
    bool _hoverEnteredThisVisit = false;
    bool _hoverTimerArmed = false;
    DWORD _hoverCooldownMs = 0;
    DWORD _lastMouseLeaveMs = 0;
    POINT _hoverSettlePt{};
    static constexpr int kGrabCursorFrames = 5;
    static constexpr int kPetCursorFrames = 3;
    HCURSOR _cursorGrab[kGrabCursorFrames]{};
    HCURSOR _cursorPet[kPetCursorFrames]{};
    UINT _cursorDpi = 0;
    bool _cursorIs3b = false;
    float _cursorCurl = 0.0f;
    DWORD _activePetCursorUntilMs = 0;
    int _petCursorPose = 1;
    HCURSOR _lastAppliedCursor = nullptr;
    bool _dragDropAlt = false;
    bool _mouseHover = false;
    bool _trackingLeave = false;
    bool _hasPendingClick = false;
    bool _suppressNextClickUp = false;
    DWORD _firstClickDownMs = 0;
    POINT _firstClickScreen{};

    bool _hiddenByFullscreen = false;
    bool _lockedSession = false;
    bool _displayOff = false;
    bool _pendingSizeSave = false;
    UINT _curIntervalMs = 0;
    DWORD _lastTickMs = 0;
    DWORD _lastDragRenderMs = 0;
    DWORD _lastFsCheckMs = 0;
    DWORD _lastInHotZoneMs = 0;
    std::wstring _lastNotifiedUpdateKey;
    DWORD _updateBubbleStartMs = 0;
    bool _updateBubbleVisible = false;
    DWORD _gestureHintStartMs = 0;
    bool _gestureHintVisible = false;
    HWND _weaselIpcHwnd = nullptr;
    DWORD _weaselPid = 0;
    DWORD _lastWeaselProbeMs = 0;
    HANDLE _weaselProcHandle = nullptr;
    DWORD _weaselProcHandlePid = 0;
    ULONGLONG _lastWeaselIoOps = 0;
    bool _hasWeaselIoBaseline = false;
    DWORD _lastWeaselIoActiveMs = 0;

    ThemedMenuHelper _menuHelper;

    static PetWindow* s_activeForHook;
};

} // namespace rime
