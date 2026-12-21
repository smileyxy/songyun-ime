#pragma once

#include <windows.h>
#include <string>
#include <vector>

namespace rime {

constexpr wchar_t kCompanionMutexName[]       = L"Local\\RimeWeaselSuite_CompanionMutex";
constexpr wchar_t kNativeCompanionMutexName[] = L"Local\\RimeWeaselSuite_NativeCompanionMutex";
constexpr wchar_t kCompanionReloadEvent[]     = L"Local\\RimeWeaselSuite_CompanionReload";
constexpr wchar_t kCompanionExitEvent[]       = L"Local\\RimeWeaselSuite_CompanionExit";
constexpr wchar_t kCompanionPopoverEvent[]    = L"Local\\RimeWeaselSuite_CompanionPopover";
constexpr wchar_t kManagerGuiMutexName[]      = L"Local\\RimeWeaselSuite_ManagerGuiMutex";
constexpr wchar_t kManagerShowEvent[]         = L"Local\\RimeWeaselSuite_ShowManager";
constexpr wchar_t kManagerCheckUpdateEvent[]  = L"Local\\RimeWeaselSuite_ManagerCheckUpdate";
constexpr wchar_t kStateIoMutexName[]         = L"Local\\RimeWeaselSuiteStateIoLock";

struct CompanionState {
    std::wstring companionMode = L"tray";
    std::wstring petSkin = L"3a";
    std::wstring petCostume = L"auto";
    std::wstring petIdleFreq = L"normal";
    bool petFestivalEggEnabled = true;
    bool petGestureHintShown = false;
    int petPosX = -1;
    int petPosY = -1;
    int petSizePx = 108;
    bool petEdgeDock = false;
    bool petSyncSkinColor = true;
    bool companionAutoStart = true;
    std::wstring uiThemeMode = L"auto";
    std::wstring themePreset = L"apple_sequoia";
    std::vector<std::wstring> recentSymbols;

    // Dynamic shortcuts & update notification state
    std::wstring hotkeyCompanionPopover = L"Control+Alt+r";
    std::wstring hotkeyTraditionalize = L"Control+Shift+4";
    std::wstring hotkeyAsciiPunct = L"Control+Shift+3";
    bool petUpdateNotifyEnabled = true;
    std::wstring petTypingSyncMode = L"raw_input";
    bool petTypingShowChars = true;
    std::wstring pendingSuiteUpdateVersion;
    std::wstring pendingWeaselUpdateVersion;
    std::wstring dismissedSuiteUpdateVersion;
    std::wstring dismissedWeaselUpdateVersion;
    std::wstring lastQuietUpdateCheckUtc;

    // Contextual fields needed for deploy / sync / process launch
    std::wstring rootDir;
    std::wstring weaselDir;
    std::wstring syncMode = L"local";
    std::wstring syncDir;
    std::wstring webDavUrl;

    bool IsSyncConfigured() const;
    bool HasActiveSuiteUpdate() const;
    bool HasActiveWeaselUpdate() const;
    bool HasActiveUpdateNotice() const;
    std::wstring BuildUpdateKey() const;
    std::wstring BuildUpdateShortText() const;
    std::wstring BuildUpdateBannerText() const;
    std::wstring BuildUpdateMenuText() const;
};

std::wstring GetExeDir();
std::wstring GetSelfExePath();
std::wstring GetDefaultStatePath();

std::wstring SanitizeCompanionMode(const std::wstring& raw);
std::wstring SanitizePetSkin(const std::wstring& raw);
std::wstring SanitizePetCostume(const std::wstring& raw);
std::wstring SanitizePetIdleFreq(const std::wstring& raw);
std::wstring SanitizePetTypingSyncMode(const std::wstring& raw);
int SanitizePetSizePx(int raw);
std::wstring SanitizeUiThemeMode(const std::wstring& raw);
std::wstring SanitizeThemePreset(const std::wstring& raw);
std::vector<std::wstring> NormalizeRecentSymbols(const std::vector<std::wstring>& raw);
int CompareVersionStrings(const std::wstring& a, const std::wstring& b);
bool ParseCanonicalHotkey(const std::wstring& canonical, UINT& outMods, UINT& outVk);
std::wstring FormatHotkeyDisplay(const std::wstring& canonical);
bool IsQuietUpdateCheckDue(const std::wstring& lastCheckUtc, ULONGLONG minIntervalHours);

CompanionState LoadCompanionState(const std::wstring& statePath, bool* outLoaded = nullptr);
bool SaveCompanionFields(const std::wstring& statePath, const CompanionState& state);
std::wstring ResolveWeaselDirFallback(const std::wstring& weaselDir, const std::wstring& rootDir);

bool IsNamedMutexRunning(const wchar_t* mutexName);
void SignalNamedEvent(const wchar_t* eventName);

void OpenOrFocusManager(const std::wstring& exeDir);
void OpenManagerCheckUpdate(const std::wstring& exeDir);
void LaunchSilentUpdateCheckAsync(const std::wstring& exeDir);
void LaunchWeaselDeployAsync(const CompanionState& state);
void TriggerQuickSyncOrOpenManager(const CompanionState& state, const std::wstring& exeDir);

// Exposed for --self-test verification
std::string PatchJsonObjectFieldsUtf8(const std::string& origUtf8, const CompanionState& state);
bool RunStateStoreSelfTest();

} // namespace rime
