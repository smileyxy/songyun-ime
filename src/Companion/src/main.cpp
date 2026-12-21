#include "menu_draw.h"
#include "pet_window.h"
#include "popover_window.h"
#include "sprites.h"
#include "state_store.h"
#include "theme.h"
#include "tray_host.h"

#include <d2d1.h>
#include <dwrite.h>
#include <objbase.h>
#include <shellapi.h>
#include <string>
#include <vector>

namespace {

void EnablePerMonitorDpiV2() {
    HMODULE u32 = GetModuleHandleW(L"user32.dll");
    if (u32) {
        using FnSetDpiCtx = BOOL(WINAPI*)(DPI_AWARENESS_CONTEXT);
        auto fn = reinterpret_cast<FnSetDpiCtx>(GetProcAddress(u32, "SetProcessDpiAwarenessContext"));
        if (fn && fn(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)) {
            return;
        }
        using FnLegacyDpi = BOOL(WINAPI*)();
        auto fnLegacy = reinterpret_cast<FnLegacyDpi>(GetProcAddress(u32, "SetProcessDPIAware"));
        if (fnLegacy) fnLegacy();
    }
}

void WriteStdOutUtf8(const std::string& msg) {
    HANDLE hOut = GetStdHandle(STD_OUTPUT_HANDLE);
    bool valid = (hOut != nullptr && hOut != INVALID_HANDLE_VALUE && GetFileType(hOut) != FILE_TYPE_UNKNOWN);
    if (!valid && AttachConsole(ATTACH_PARENT_PROCESS)) {
        hOut = GetStdHandle(STD_OUTPUT_HANDLE);
        valid = (hOut != nullptr && hOut != INVALID_HANDLE_VALUE);
    }
    if (valid) {
        DWORD written = 0;
        WriteFile(hOut, msg.c_str(), static_cast<DWORD>(msg.size()), &written, nullptr);
    }
}

bool FileHasBytes(const std::wstring& path) {
    WIN32_FILE_ATTRIBUTE_DATA fad{};
    if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &fad)) return false;
    return (fad.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0 && (fad.nFileSizeLow > 100 || fad.nFileSizeHigh > 0);
}

int RunSelfTest() {
    if (!rime::RunStateStoreSelfTest()) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: state_store\n");
        return 1;
    }
    if (!rime::RunFestivalCalendarSelfTest()) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: festival_calendar\n");
        return 1;
    }

    // Verify TrayHost menu entries always enable interactive items in both tray & pet modes (including active update state)
    for (int m = 0; m < 3; ++m) {
        rime::CompanionState mst;
        mst.companionMode = (m >= 1) ? L"pet" : L"tray";
        if (m == 2) mst.pendingSuiteUpdateVersion = L"1.4.0";
        auto entries = rime::TrayHost::BuildTrayMenuEntries(mst);
        for (const auto& pair : entries) {
            const auto& item = pair.second;
            if (!item.isSeparator && !item.enabled) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: tray menu item disabled\n");
                return 1;
            }
        }
        if (m == 2 && (entries.empty() || entries[0].second.text.find(L"1.4.0") == std::wstring::npos)) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: update menu entry missing\n");
            return 1;
        }
    }

    // Verify SaveCompanionFields refuses to wipe corrupt existing state.json and LoadCompanionState falls back to .bak
    wchar_t tmpStateDir[MAX_PATH]{};
    GetTempPathW(MAX_PATH, tmpStateDir);
    std::wstring corruptPath = std::wstring(tmpStateDir) + L"rime_comp_corrupt_test.json";
    std::wstring bakPath = corruptPath + L".bak";
    DeleteFileW(corruptPath.c_str());
    DeleteFileW(bakPath.c_str());
    auto writeRawFile = [](const std::wstring& p, const std::string& data) {
        HANDLE h = CreateFileW(p.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (h == INVALID_HANDLE_VALUE) return;
        DWORD w = 0;
        WriteFile(h, data.data(), static_cast<DWORD>(data.size()), &w, nullptr);
        CloseHandle(h);
    };
    writeRawFile(corruptPath, "CORRUPT_NOT_JSON");
    writeRawFile(bakPath, "{\"CompanionMode\":\"pet\",\"PetSkin\":\"3b\",\"PetPosX\":321}");
    rime::CompanionState dummySave;
    dummySave.companionMode = L"tray";
    if (rime::SaveCompanionFields(corruptPath, dummySave)) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: SaveCompanionFields overwrote corrupt file\n");
        return 1;
    }
    bool bakLoaded = false;
    rime::CompanionState recovered = rime::LoadCompanionState(corruptPath, &bakLoaded);
    DeleteFileW(corruptPath.c_str());
    DeleteFileW(bakPath.c_str());
    if (!bakLoaded || recovered.companionMode != L"pet" || recovered.petSkin != L"3b" || recovered.petPosX != 321) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: .bak fallback load\n");
        return 1;
    }

    rime::SpriteBank sprites;
    if (!sprites.EnsureBrandMark()) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: brand mark decode\n");
        return 1;
    }
    const wchar_t* skins[2] = { L"3a", L"3b" };
    for (int s = 0; s < 2; ++s) {
        if (!sprites.EnsurePetSkin(skins[s], L"warm_stone", false)) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: pet skin decode\n");
            return 1;
        }
        for (int f = 0; f < rime::kPetFrameCount; ++f) {
            const rime::SpriteBuffer* fb = sprites.GetPetFrame(f);
            if (!fb || fb->width != 256 || fb->height != 256 || fb->pbgra.empty()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: expected 256x256 pet sprite frame\n");
                return 1;
            }
        }
        for (int ff = 0; ff < rime::kPetFestivalCount; ++ff) {
            if (!sprites.EnsureFestivalFrame(skins[s], ff)) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: festival frame decode\n");
                return 1;
            }
            const rime::SpriteBuffer* fsb = sprites.GetFestivalFrame();
            if (!fsb || fsb->width != 256 || fsb->height != 256 || fsb->pbgra.empty()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: expected 256x256 festival frame\n");
                return 1;
            }
        }
        sprites.ReleaseFestivalFrame();
        if (sprites.GetFestivalFrame() != nullptr) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: ReleaseFestivalFrame failed\n");
            return 1;
        }
    }

    // Verify chromatic skin sync recolors accessories on normal frames AND recolors only 3a upper-head ear tips & eyes on costumes/festivals while preserving props & 3b costumes
    std::vector<uint8_t> origA = sprites.EnsurePetSkin(L"3a", L"warm_stone", false) && sprites.GetPetFrame(0)
        ? sprites.GetPetFrame(0)->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> origRedHoodA = sprites.GetPetFrame(12) ? sprites.GetPetFrame(12)->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> origFestA = sprites.EnsureFestivalFrame(L"3a", 0, L"warm_stone", false) && sprites.GetFestivalFrame()
        ? sprites.GetFestivalFrame()->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> peachA = sprites.EnsurePetSkin(L"3a", L"peach_blossom", true) && sprites.GetPetFrame(0)
        ? sprites.GetPetFrame(0)->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> peachRedHoodA = sprites.GetPetFrame(12) ? sprites.GetPetFrame(12)->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> appleFestA = sprites.EnsureFestivalFrame(L"3a", 0, L"apple_sequoia", true) && sprites.GetFestivalFrame()
        ? sprites.GetFestivalFrame()->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> origRedHoodB = sprites.EnsurePetSkin(L"3b", L"warm_stone", false) && sprites.GetPetFrame(12)
        ? sprites.GetPetFrame(12)->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> peachRedHoodB = sprites.EnsurePetSkin(L"3b", L"peach_blossom", true) && sprites.GetPetFrame(12)
        ? sprites.GetPetFrame(12)->pbgra : std::vector<uint8_t>{};
    std::vector<uint8_t> graphB = sprites.GetPetFrame(8) ? sprites.GetPetFrame(8)->pbgra : std::vector<uint8_t>{};
    const size_t topHeadBytes = static_cast<size_t>(92) * 256u * 4u;
    const size_t botPropOff = static_cast<size_t>(164) * 256u * 4u;
    bool redHood3aHeadChanged = origRedHoodA.size() > botPropOff && peachRedHoodA.size() == origRedHoodA.size() &&
        !std::equal(origRedHoodA.begin(), origRedHoodA.begin() + topHeadBytes, peachRedHoodA.begin());
    bool redHood3aCloakPreserved = origRedHoodA.size() > botPropOff && peachRedHoodA.size() == origRedHoodA.size() &&
        std::equal(origRedHoodA.begin() + botPropOff, origRedHoodA.end(), peachRedHoodA.begin() + botPropOff);
    bool fest3aHeadChanged = origFestA.size() > botPropOff && appleFestA.size() == origFestA.size() &&
        !std::equal(origFestA.begin(), origFestA.begin() + topHeadBytes, appleFestA.begin());
    bool fest3aGiftPreserved = origFestA.size() > botPropOff && appleFestA.size() == origFestA.size() &&
        std::equal(origFestA.begin() + botPropOff, origFestA.end(), appleFestA.begin() + botPropOff);
    if (origA.empty() || peachA.empty() || graphB.empty() || origA == peachA ||
        origRedHoodB.empty() || origRedHoodB != peachRedHoodB ||
        !redHood3aHeadChanged || !redHood3aCloakPreserved || !fest3aHeadChanged || !fest3aGiftPreserved) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: chromatic skin sync / head feature preservation\n");
        return 1;
    }

    // Verify unified 15-expression non-repeating shuffle bag shared between hover/click & auto-idle
    int dailyPoolCount = 0;
    for (int k = 0; k < rime::kPetExprCount; ++k) {
        if (rime::kPetExprTable[k].inClickPool) ++dailyPoolCount;
        if (rime::kPetExprTable[k].inClickPool != rime::kPetExprTable[k].inAutoPool) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: click/auto pools must be unified\n");
            return 1;
        }
    }
    if (dailyPoolCount != 15) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: expected exactly 15 daily expressions in shared pool\n");
        return 1;
    }
    rime::PetMotionEngine bagTest;
    bool seenExpr[rime::kPetExprCount]{};
    rime::PetExpr prevClick = rime::PetExpr::Idle;
    for (int c = 0; c < dailyPoolCount; ++c) {
        rime::PetExpr e = bagTest.NextClickExpression();
        if (e == rime::PetExpr::Idle || e == prevClick || seenExpr[static_cast<int>(e)] ||
            !rime::GetPetExprSpec(e).inClickPool) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: shared shuffle bag repeated, skipped, or leaked excluded expr\n");
            return 1;
        }
        seenExpr[static_cast<int>(e)] = true;
        prevClick = e;
    }
    rime::PetMotionEngine interleaveBag;
    rime::PetExpr prevInter = rime::PetExpr::Idle;
    for (int cycle = 0; cycle < 2; ++cycle) {
        bool seenCycle[rime::kPetExprCount]{};
        for (int c = 0; c < dailyPoolCount; ++c) {
            rime::PetExpr e = ((c & 1) == 0) ? interleaveBag.NextClickExpression() : interleaveBag.NextAutoExpression();
            if (e == rime::PetExpr::Idle || e == prevInter || seenCycle[static_cast<int>(e)] ||
                !rime::GetPetExprSpec(e).inClickPool) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: interleaved shared bag repeated across hover/auto or cycle boundary\n");
                return 1;
            }
            seenCycle[static_cast<int>(e)] = true;
            prevInter = e;
        }
    }

    // Verify auto-idle completeness (normal, festival, pinned costume), festival click completeness, and idle frequency bounds
    rime::ThemeColors testPal = rime::LightTheme();
    auto testFirstTriggerSec = [&](rime::PetIdleFreq f) -> float {
        rime::PetMotionEngine eng;
        eng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        eng.SetIdleFreq(f);
        float t = 0.0f;
        for (int step = 0; step < 6000; ++step) {
            eng.Step(0.1f, true, testPal);
            t += 0.1f;
            if (eng.HasActiveAction()) return t;
        }
        return -1.0f;
    };
    float tOff = testFirstTriggerSec(rime::PetIdleFreq::Off);
    float tHyper = testFirstTriggerSec(rime::PetIdleFreq::Hyper);
    float tNorm = testFirstTriggerSec(rime::PetIdleFreq::Normal);
    if (tOff >= 0.0f || tHyper < 7.5f || tHyper > 12.6f || tNorm < 19.5f || tNorm > 29.6f) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: idle frequency interval bounds\n");
        return 1;
    }

    auto verifyFullIdleCoverage = [&](rime::PetExpr restExpr, rime::PetFestival fest) -> bool {
        rime::PetMotionEngine eng;
        eng.SetIdleFreq(rime::PetIdleFreq::Hyper);
        eng.SetRestState(restExpr, fest, testPal, false);
        bool seen[rime::kPetExprCount]{};
        bool sawFestRestAction = false;
        bool sawPinnedBurst = false;
        for (int step = 0; step < 18000; ++step) {
            eng.Step(0.1f, true, testPal);
            if (eng.HasActiveAction()) {
                if (fest != rime::PetFestival::None && eng.CurrentIsFestival()) sawFestRestAction = true;
                else if (restExpr != rime::PetExpr::Idle && eng.CurrentExpr() == restExpr) sawPinnedBurst = true;
                seen[static_cast<int>(eng.CurrentExpr())] = true;
            }
        }
        for (int k = 1; k < rime::kPetExprCount; ++k) {
            if (rime::kPetExprTable[k].inAutoPool && !seen[k]) return false;
        }
        if (fest != rime::PetFestival::None && !sawFestRestAction) return false;
        if (restExpr != rime::PetExpr::Idle && !sawPinnedBurst) return false;
        return true;
    };
    if (!verifyFullIdleCoverage(rime::PetExpr::Idle, rime::PetFestival::None) ||
        !verifyFullIdleCoverage(rime::PetExpr::Idle, rime::PetFestival::Christmas) ||
        !verifyFullIdleCoverage(rime::PetExpr::RedHood, rime::PetFestival::None)) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: full 15-expression auto-idle / festival coverage\n");
        return 1;
    }

    rime::PetMotionEngine festClickEng;
    festClickEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::Christmas, testPal, false);
    bool seenFestClick[rime::kPetExprCount]{};
    bool sawFestClickRest = false;
    for (int c = 0; c < 120; ++c) {
        festClickEng.TriggerClickReaction(testPal);
        if (festClickEng.CurrentIsFestival()) sawFestClickRest = true;
        else seenFestClick[static_cast<int>(festClickEng.CurrentExpr())] = true;
    }
    if (!sawFestClickRest) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: festival click celebration missing\n");
        return 1;
    }
    for (int k = 1; k < rime::kPetExprCount; ++k) {
        if (rime::kPetExprTable[k].inClickPool && !seenFestClick[k]) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: festival click skipped daily expression\n");
            return 1;
        }
    }

    // Verify real-time follow-along Weasel typing perception: candidate rect filtering, Shift-tip immunity, 0.30s trigger + sustained hold + 6s cooldown, MilkTea break, & Off silence
    if (rime::PetMotionEngine::IsCandidateWindowRect(43, 60, 1.0f) ||
        !rime::PetMotionEngine::IsCandidateWindowRect(88, 40, 1.0f) ||
        !rime::PetMotionEngine::IsCandidateWindowRect(320, 42, 1.0f) ||
        !rime::PetMotionEngine::IsCandidateWindowRect(120, 190, 1.0f) ||
        rime::PetMotionEngine::IsCandidateWindowRect(65, 80, 1.5f) ||
        !rime::PetMotionEngine::IsCandidateWindowRect(130, 50, 1.5f)) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: candidate rect size threshold\n");
        return 1;
    }
    if (!rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_CLIPSIBLINGS | WS_VISIBLE, 0x08080088, L"ATL:00007FFE9C2A3C50", 0) ||
        !rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x080000A8, L"ATL:00007FF7B5515CB0", 0) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x08080088, L"RimeCompanionPetWindow", 0) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x08080088, L"CiceroUIWndFrame", 0) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x00080088, L"tooltips_class32", 0) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x08080088, L"ATL:00007FFE9C2A3C50", 4) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x08080080, L"ATL:00007FFE9C2A3C50", 0) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, 0x08080008, L"ATL:00007FFE9C2A3C50", 0) ||
        rime::PetWindow::MatchesWeaselPanelSignature(WS_CHILD | WS_VISIBLE, 0x08080088, L"ATL:00007FFE9C2A3C50", 0) ||
        !rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_CLIPSIBLINGS | WS_VISIBLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | 0x00200000L, L"WeaselPanel", 11) ||
        !rime::PetWindow::MatchesWeaselPanelSignature(WS_POPUP | WS_VISIBLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | 0x00200000L, L"WeaselPanel", 0) ||
        !rime::PetWindow::MatchesGenericCandidatePopupSignature(WS_POPUP | WS_VISIBLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | 0x00200000L, L"FutureWeaselCand", 0) ||
        rime::PetWindow::MatchesGenericCandidatePopupSignature(WS_POPUP | WS_VISIBLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | 0x00200000L, L"tooltips_class32", 0) ||
        rime::PetWindow::MatchesGenericCandidatePopupSignature(WS_POPUP | WS_VISIBLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | 0x00200000L, L"RimeCompanionPetWindow", 0)) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: TSF/Weasel candidate window signature check\n");
        return 1;
    }
    // Verify smart Z-order occluding check & per-monitor fullscreen discrimination
    {
        RECT mon{ 0, 0, 1920, 1080 };
        RECT work{ 0, 0, 1920, 1040 };
        RECT maxAntigravity{ -8, -8, 1928, 1048 };
        RECT autoHideMax{ -8, -8, 1928, 1088 };
        RECT borderlessFull{ 0, 0, 1920, 1080 };
        if (!rime::PetWindow::IsNormalOccludingWindow(WS_OVERLAPPEDWINDOW | WS_VISIBLE, WS_EX_APPWINDOW, true, false, false, false, L"Chrome_WidgetWin_1") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_POPUP | WS_VISIBLE, WS_EX_TOPMOST, true, false, false, false, L"WeaselPanel") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_OVERLAPPEDWINDOW | WS_VISIBLE, 0, true, true, false, false, L"Chrome_WidgetWin_1") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_OVERLAPPEDWINDOW | WS_VISIBLE, 0, true, false, true, false, L"ApplicationFrameWindow") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_OVERLAPPEDWINDOW | WS_VISIBLE, 0, true, false, false, true, L"RimeCompanionPetWindow") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_POPUP | WS_VISIBLE, 0, true, false, false, false, L"Progman") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_POPUP | WS_VISIBLE, 0, true, false, false, false, L"WorkerW") ||
            rime::PetWindow::IsNormalOccludingWindow(WS_CHILD | WS_VISIBLE, 0, true, false, false, false, L"Static")) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: IsNormalOccludingWindow check\n");
            return 1;
        }
        if (rime::PetWindow::IsWindowCoveringMonitorAsFullscreen(maxAntigravity, mon, work, WS_OVERLAPPEDWINDOW | WS_VISIBLE, true, L"Chrome_WidgetWin_1", true) ||
            rime::PetWindow::IsWindowCoveringMonitorAsFullscreen(autoHideMax, mon, mon, WS_OVERLAPPEDWINDOW | WS_VISIBLE, true, L"Chrome_WidgetWin_1", false) ||
            !rime::PetWindow::IsWindowCoveringMonitorAsFullscreen(borderlessFull, mon, work, WS_POPUP | WS_VISIBLE, false, L"Chrome_WidgetWin_1", false) ||
            !rime::PetWindow::IsWindowCoveringMonitorAsFullscreen(autoHideMax, mon, mon, WS_OVERLAPPEDWINDOW | WS_VISIBLE, true, L"UnityWndClass", true) ||
            rime::PetWindow::IsWindowCoveringMonitorAsFullscreen(borderlessFull, mon, work, WS_POPUP | WS_VISIBLE, false, L"Progman", true) ||
            rime::PetWindow::IsWindowCoveringMonitorAsFullscreen(borderlessFull, mon, work, WS_POPUP | WS_VISIBLE, false, L"WorkerW", true)) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: IsWindowCoveringMonitorAsFullscreen check\n");
            return 1;
        }
    }
    {
        rime::PetMotionEngine tipEng;
        tipEng.SetIdleFreq(rime::PetIdleFreq::Hyper);
        tipEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        for (int i = 0; i < 2; ++i) {
            tipEng.Step(0.1f, true, testPal);
            tipEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (tipEng.HasActiveAction()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Shift tip triggered typing action\n");
                return 1;
            }
        }
        for (int i = 0; i < 55; ++i) {
            tipEng.Step(0.1f, true, testPal);
            tipEng.UpdateTypingActivity(false, 0.1f, true, testPal);
            if (tipEng.HasActiveAction()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Shift tip decay triggered action\n");
                return 1;
            }
        }
    }
    {
        rime::PetMotionEngine typeEng;
        typeEng.SetIdleFreq(rime::PetIdleFreq::Normal);
        typeEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::Christmas, testPal, false);
        bool fastTriggered = false;
        bool stayedActiveDuringTyping = true;
        for (int i = 0; i < 4; ++i) {
            typeEng.Step(0.1f, true, testPal);
            bool wasAct = typeEng.HasActiveAction();
            typeEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (!wasAct && typeEng.HasActiveAction() &&
                (typeEng.CurrentExpr() == rime::PetExpr::Typing || typeEng.CurrentExpr() == rime::PetExpr::Music) &&
                !typeEng.CurrentIsFestival()) {
                fastTriggered = true;
            }
        }
        for (int i = 0; i < 30; ++i) {
            typeEng.Step(0.1f, true, testPal);
            typeEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (!typeEng.HasActiveAction()) stayedActiveDuringTyping = false;
        }
        for (int i = 0; i < 48; ++i) {
            typeEng.Step(0.1f, true, testPal);
            typeEng.UpdateTypingActivity(false, 0.1f, true, testPal);
        }
        bool returnedFest = (!typeEng.HasActiveAction() && typeEng.CurrentIsFestival());
        bool cdRepeated = false;
        for (int i = 0; i < 20; ++i) {
            typeEng.Step(0.1f, true, testPal);
            bool wasAct = typeEng.HasActiveAction();
            typeEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (!wasAct && typeEng.HasActiveAction()) cdRepeated = true;
        }
        bool secondBurst = false;
        for (int i = 0; i < 45; ++i) {
            typeEng.Step(0.1f, true, testPal);
            bool wasAct = typeEng.HasActiveAction();
            typeEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (!wasAct && typeEng.HasActiveAction()) secondBurst = true;
        }
        if (!fastTriggered || !stayedActiveDuringTyping || !returnedFest || cdRepeated || !secondBurst) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: real-time follow-along typing trigger/hold/fade/6s-cooldown\n");
            return 1;
        }
    }
    {
        rime::PetMotionEngine varEng;
        varEng.SetIdleFreq(rime::PetIdleFreq::Hyper);
        varEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        bool sawTyping = false, sawMusic = false, sawMilkTea = false;
        for (int burst = 0; burst < 18 && !(sawTyping && sawMusic && sawMilkTea); ++burst) {
            for (int i = 0; i < 32; ++i) {
                varEng.Step(0.1f, true, testPal);
                bool wasAct = varEng.HasActiveAction();
                varEng.UpdateTypingActivity(true, 0.1f, true, testPal);
                if (!wasAct && varEng.HasActiveAction()) {
                    if (varEng.CurrentExpr() == rime::PetExpr::Typing) sawTyping = true;
                    if (varEng.CurrentExpr() == rime::PetExpr::Music) sawMusic = true;
                }
            }
            for (int i = 0; i < 30; ++i) {
                varEng.Step(0.1f, true, testPal);
                bool wasAct = varEng.HasActiveAction();
                varEng.UpdateTypingActivity(false, 0.1f, true, testPal);
                if (!wasAct && varEng.HasActiveAction() && varEng.CurrentExpr() == rime::PetExpr::MilkTea) {
                    sawMilkTea = true;
                }
            }
            for (int i = 0; i < 300; ++i) {
                varEng.Step(0.1f, true, testPal);
                varEng.UpdateTypingActivity(false, 0.1f, true, testPal);
            }
        }
        if (!sawTyping || !sawMusic || !sawMilkTea) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Typing/Music/MilkTea reactions incomplete\n");
            return 1;
        }
    }
    {
        rime::PetMotionEngine offEng;
        offEng.SetIdleFreq(rime::PetIdleFreq::Off);
        offEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        for (int i = 0; i < 100; ++i) {
            offEng.Step(0.1f, true, testPal);
            offEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (offEng.HasActiveAction()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Off mode triggered during typing\n");
                return 1;
            }
        }
        for (int i = 0; i < 30; ++i) {
            offEng.Step(0.1f, true, testPal);
            offEng.UpdateTypingActivity(false, 0.1f, true, testPal);
            if (offEng.HasActiveAction()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Off mode triggered break action\n");
                return 1;
            }
        }
    }

    // Verify owner-drawn submenu arrow renders vector chevron and clips item rect against Win32 duplicate native triangle
    {
        rime::ThemedMenuHelper menuHelper;
        rime::ThemedMenuItemData subItem{ L"变身衣橱", false, false, false, true };
        subItem.subItems = { { 101u, { L"常驻 · 变身小红帽", false, false, false, true } } };
        std::vector<std::pair<UINT, rime::ThemedMenuItemData>> entries = {
            { 0u, std::move(subItem) },
            { 102u, { L"退出", false, false, false, true } }
        };
        HMENU hTestMenu = menuHelper.Build(testPal, 96u, entries);
        MENUITEMINFOW miiSub{};
        miiSub.cbSize = sizeof(miiSub);
        miiSub.fMask = MIIM_DATA;
        MENUITEMINFOW miiLeaf{};
        miiLeaf.cbSize = sizeof(miiLeaf);
        miiLeaf.fMask = MIIM_DATA;
        bool gotSub = hTestMenu && GetMenuItemInfoW(hTestMenu, 0, TRUE, &miiSub);
        bool gotLeaf = hTestMenu && GetMenuItemInfoW(hTestMenu, 1, TRUE, &miiLeaf);

        const int mw = 240, mh = 28;
        BITMAPINFO bmi{};
        bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = mw;
        bmi.bmiHeader.biHeight = -mh;
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = BI_RGB;
        HDC sDc = GetDC(nullptr);
        HDC mDc = CreateCompatibleDC(sDc);
        void* bits = nullptr;
        HBITMAP dib = CreateDIBSection(sDc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
        ReleaseDC(nullptr, sDc);

        bool menuOk = gotSub && gotLeaf && mDc && dib && bits;
        if (menuOk) {
            HGDIOBJ oldB = SelectObject(mDc, dib);
            const auto hasBandInk = [&](COLORREF baseBg) -> bool {
                GdiFlush();
                const uint8_t* px = static_cast<const uint8_t*>(bits);
                uint8_t br = GetRValue(baseBg), bg = GetGValue(baseBg), bb = GetBValue(baseBg);
                for (int y = 8; y <= 20; ++y) {
                    for (int x = 218; x <= 234; ++x) {
                        const uint8_t* p = px + (static_cast<size_t>(y) * mw + x) * 4u;
                        if (p[0] != bb || p[1] != bg || p[2] != br) return true;
                    }
                }
                return false;
            };

            DRAWITEMSTRUCT dis{};
            dis.CtlType = ODT_MENU;
            dis.itemID = 0;
            dis.itemData = miiSub.dwItemData;
            dis.hDC = mDc;
            dis.rcItem = RECT{ 0, 0, mw, 28 };

            dis.itemState = 0;
            SelectClipRgn(mDc, nullptr);
            bool d1 = menuHelper.HandleDrawItem(&dis);
            RECT clip1{};
            int clipType1 = GetClipBox(mDc, &clip1);
            bool ink1 = hasBandInk(testPal.surface);

            dis.itemState = ODS_SELECTED;
            SelectClipRgn(mDc, nullptr);
            bool d2 = menuHelper.HandleDrawItem(&dis);
            RECT clip2{};
            int clipType2 = GetClipBox(mDc, &clip2);
            bool ink2 = hasBandInk(testPal.accentSoft);

            dis.itemID = 102u;
            dis.itemData = miiLeaf.dwItemData;
            dis.itemState = 0;
            SelectClipRgn(mDc, nullptr);
            bool d3 = menuHelper.HandleDrawItem(&dis);
            RECT clip3{};
            int clipType3 = GetClipBox(mDc, &clip3);

            menuOk = d1 && d2 && d3 &&
                (clipType1 == NULLREGION) && (clipType2 == NULLREGION) && (clipType3 != NULLREGION) &&
                ink1 && ink2;
            SelectObject(mDc, oldB);
        }
        if (dib) DeleteObject(dib);
        if (mDc) DeleteDC(mDc);
        if (hTestMenu) DestroyMenu(hTestMenu);
        menuHelper.Destroy();
        if (!menuOk) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: menu vector chevron draw / ExcludeClipRect guard\n");
            return 1;
        }
    }

    // Verify strict 200ms / <=6px desktop pet double-click guard + GetTickCount wrap-around safety
    POINT ptOrigin{ 100, 100 };
    POINT ptNear{ 104, 104 };
    POINT ptEdge{ 106, 106 };
    POINT ptFar{ 107, 100 };
    if (!rime::PetWindow::IsStrictDoubleClick(1000u, 1120u, ptOrigin, ptNear, rime::PetWindow::kDoubleClickMaxMs) ||
        !rime::PetWindow::IsStrictDoubleClick(1000u, 1200u, ptOrigin, ptEdge, rime::PetWindow::kDoubleClickMaxMs) ||
        rime::PetWindow::IsStrictDoubleClick(1000u, 1201u, ptOrigin, ptOrigin, rime::PetWindow::kDoubleClickMaxMs) ||
        rime::PetWindow::IsStrictDoubleClick(1000u, 1350u, ptOrigin, ptOrigin, rime::PetWindow::kDoubleClickMaxMs) ||
        rime::PetWindow::IsStrictDoubleClick(1000u, 1150u, ptOrigin, ptFar, rime::PetWindow::kDoubleClickMaxMs) ||
        !rime::PetWindow::IsStrictDoubleClick(0xFFFFFFB0u, 0x00000050u, ptOrigin, ptNear, rime::PetWindow::kDoubleClickMaxMs)) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: strict double-click timing/distance bounds\n");
        return 1;
    }

    // Verify 4-gesture pools, touch zones, and swirl accumulator
    {
        rime::PetMotionEngine gEng;
        gEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        rime::PetExpr prevE = rime::PetExpr::Idle;
        for (int i = 0; i < 12; ++i) {
            gEng.TriggerHeadStrokeReaction(testPal);
            rime::PetExpr cur = gEng.CurrentExpr();
            bool valid = (cur == rime::PetExpr::Happy || cur == rime::PetExpr::Shy || cur == rime::PetExpr::Snuggle);
            if (!valid || cur == prevE) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: head stroke pool or repeat check\n");
                return 1;
            }
            prevE = cur;
        }
        for (int i = 0; i < 6; ++i) {
            gEng.TriggerBellyTickleReaction(testPal);
            if (gEng.CurrentExpr() != rime::PetExpr::Tickle || gEng.ParticleCount() == 0) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: belly tickle must trigger Tickle with laugh particles\n");
                return 1;
            }
        }
        prevE = rime::PetExpr::Idle;
        bool seenCostumeCycle[4]{};
        for (int i = 0; i < 4; ++i) {
            gEng.TriggerCircleMagicReaction(testPal);
            rime::PetExpr cur = gEng.CurrentExpr();
            int ci = -1;
            if (cur == rime::PetExpr::RedHood) ci = 0;
            else if (cur == rime::PetExpr::Wizard) ci = 1;
            else if (cur == rime::PetExpr::Detective) ci = 2;
            else if (cur == rime::PetExpr::Astronaut) ci = 3;
            if (ci < 0 || seenCostumeCycle[ci] || cur == prevE || gEng.ParticleCount() == 0) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: circle magic 4-costume cycle/starburst check\n");
                return 1;
            }
            seenCostumeCycle[ci] = true;
            prevE = cur;
        }
        for (int i = 0; i < 8; ++i) {
            gEng.TriggerCircleMagicReaction(testPal);
            rime::PetExpr cur = gEng.CurrentExpr();
            bool valid = (cur == rime::PetExpr::RedHood || cur == rime::PetExpr::Wizard ||
                          cur == rime::PetExpr::Detective || cur == rime::PetExpr::Astronaut);
            if (!valid || cur == prevE || gEng.ParticleCount() == 0) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: circle magic pool/repeat check\n");
                return 1;
            }
            prevE = cur;
        }
        rime::PetMotionEngine festCircle;
        festCircle.SetRestState(rime::PetExpr::Idle, rime::PetFestival::Christmas, testPal, false);
        bool sawFestMagic = false;
        for (int i = 0; i < 6; ++i) {
            festCircle.TriggerCircleMagicReaction(testPal);
            if (festCircle.CurrentIsFestival() && festCircle.ParticleCount() > 0) sawFestMagic = true;
        }
        if (!sawFestMagic) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: festival circle magic celebration missing\n");
            return 1;
        }

        if (rime::PetWindow::ClassifyTouchZone(20, 138) != rime::PetWindow::PetTouchZone::Outside ||
            rime::PetWindow::ClassifyTouchZone(136, 138) != rime::PetWindow::PetTouchZone::Outside ||
            rime::PetWindow::ClassifyTouchZone(60, 138) != rime::PetWindow::PetTouchZone::Head ||
            rime::PetWindow::ClassifyTouchZone(112, 138) != rime::PetWindow::PetTouchZone::Belly) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: touch zone classification\n");
            return 1;
        }

        float accumOne = 0.0f;
        bool firedOne = false;
        for (int k = 1; k <= 13; ++k) {
            float prevA = (k - 1) * 0.5f;
            float curA = k * 0.5f;
            if (rime::PetWindow::StepCircleSwirlAccum(prevA, curA, k > 1, 24.0f, 10.0f, 30u, accumOne)) {
                firedOne = true;
                break;
            }
        }
        float accum = 0.0f;
        bool firedCw = false;
        for (int k = 1; k <= 25; ++k) {
            float prevA = (k - 1) * 0.5f;
            float curA = k * 0.5f;
            if (rime::PetWindow::StepCircleSwirlAccum(prevA, curA, k > 1, 24.0f, 10.0f, 30u, accum)) {
                firedCw = true;
                break;
            }
        }
        float accumCcw = 0.0f;
        bool firedCcw = false;
        for (int k = 1; k <= 25; ++k) {
            float prevA = -(k - 1) * 0.5f;
            float curA = -k * 0.5f;
            if (rime::PetWindow::StepCircleSwirlAccum(prevA, curA, k > 1, 24.0f, 10.0f, 30u, accumCcw)) {
                firedCcw = true;
                break;
            }
        }
        float accumSmall = 0.0f;
        bool firedSmall = rime::PetWindow::StepCircleSwirlAccum(0.0f, 1.0f, true, 5.0f, 10.0f, 30u, accumSmall);
        float accumKeep = 2.0f;
        rime::PetWindow::StepCircleSwirlAccum(0.0f, 0.5f, true, 24.0f, 10.0f, 600u, accumKeep);
        float accumGap = 2.0f;
        rime::PetWindow::StepCircleSwirlAccum(0.0f, 1.0f, true, 24.0f, 10.0f, 720u, accumGap);
        float accumRev = 3.0f;
        rime::PetWindow::StepCircleSwirlAccum(1.0f, 0.2f, true, 24.0f, 10.0f, 30u, accumRev);
        if (firedOne || !firedCw || !firedCcw || firedSmall || accumKeep <= 2.0f || accumGap != 0.0f || accumRev > 0.0f) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: 2-circle swirl accumulator\n");
            return 1;
        }
        if (!rime::PetWindow::ShouldResetHoverVisitAfterLeave(0u, 500u) ||
            rime::PetWindow::ShouldResetHoverVisitAfterLeave(1000u, 1500u) ||
            !rime::PetWindow::ShouldResetHoverVisitAfterLeave(1000u, 1950u) ||
            !rime::PetWindow::ShouldResetHoverVisitAfterLeave(0xFFFFFE00u, 0x00000200u) ||
            rime::PetWindow::IsGestureInProgressForHover(0, 0, 0.0f) ||
            rime::PetWindow::IsGestureInProgressForHover(1, 0, 0.5f) ||
            rime::PetWindow::IsGestureInProgressForHover(0, 1, 1.2f) ||
            !rime::PetWindow::IsGestureInProgressForHover(2, 0, 0.0f) ||
            !rime::PetWindow::IsGestureInProgressForHover(0, 2, 0.0f) ||
            !rime::PetWindow::IsGestureInProgressForHover(0, 0, -2.0f)) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: hover leave debounce / gesture progress guard\n");
            return 1;
        }
        rime::PetMotionEngine chargeEng;
        chargeEng.SetAuditSwirlCharge(0.68f, 1.2f, true);
        chargeEng.EmitSwirlOneCirclePulse(testPal);
        if (!chargeEng.IsBurstActive() || chargeEng.SwirlChargeVisual() <= 0.5f || chargeEng.ParticleCount() < 5u) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: swirl magic charge visual/pulse check\n");
            return 1;
        }
    }

    ID2D1Factory* d2d = nullptr;
    IDWriteFactory* dwrite = nullptr;
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, &d2d)) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(&dwrite)))) {
        if (dwrite) dwrite->Release();
        if (d2d) d2d->Release();
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: d2d/dwrite factory\n");
        return 1;
    }

    wchar_t tmpDir[MAX_PATH]{};
    GetTempPathW(MAX_PATH, tmpDir);
    std::wstring tmpPop = std::wstring(tmpDir) + L"rime_companion_selftest_popover.png";
    std::wstring tmpPopUpd = std::wstring(tmpDir) + L"rime_companion_selftest_popover_upd.png";
    std::wstring tmpPet = std::wstring(tmpDir) + L"rime_companion_selftest_pet.png";
    std::wstring tmpPetUpd = std::wstring(tmpDir) + L"rime_companion_selftest_pet_upd.png";
    std::wstring tmpFest = std::wstring(tmpDir) + L"rime_companion_selftest_fest.png";
    std::wstring tmpCostume = std::wstring(tmpDir) + L"rime_companion_selftest_redhood.png";
    std::wstring tmpJumpWiz = std::wstring(tmpDir) + L"rime_companion_selftest_jump_wiz.png";
    std::wstring tmpJumpFest = std::wstring(tmpDir) + L"rime_companion_selftest_jump_fest.png";
    std::wstring tmpHintBubble = std::wstring(tmpDir) + L"rime_companion_selftest_hint.png";
    std::wstring tmpCursors = std::wstring(tmpDir) + L"rime_companion_selftest_cursors.png";
    std::wstring tmpSwirlCharge = std::wstring(tmpDir) + L"rime_companion_selftest_swirl.png";

    rime::CompanionState sample;
    sample.companionMode = L"tray";
    sample.petSkin = L"3a";
    sample.themePreset = L"apple_sequoia";
    sample.petSyncSkinColor = true;
    sample.recentSymbols = { L"—", L"…", L"★", L"✓", L"→", L"①" };

    rime::CompanionState sampleUpd = sample;
    sampleUpd.pendingSuiteUpdateVersion = L"1.4.0";

    bool okPop = rime::PopoverWindow::RenderAuditPng(d2d, dwrite, sprites, sample, false, tmpPop) && FileHasBytes(tmpPop);
    bool okPopUpd = rime::PopoverWindow::RenderAuditPng(d2d, dwrite, sprites, sampleUpd, false, tmpPopUpd) && FileHasBytes(tmpPopUpd);
    bool okPet = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3b", L"peach_blossom", true, true, tmpPet) && FileHasBytes(tmpPet);
    bool okPetUpd = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, tmpPetUpd, rime::PetExpr::Wave, rime::PetFestival::None, false, true, true) && FileHasBytes(tmpPetUpd);
    bool okFest = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, tmpFest, rime::PetExpr::Idle, rime::PetFestival::Christmas) && FileHasBytes(tmpFest);
    bool okCostume = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3b", L"peach_blossom", true, true, tmpCostume, rime::PetExpr::RedHood, rime::PetFestival::None) && FileHasBytes(tmpCostume);
    bool okJumpWiz = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, false, tmpJumpWiz, rime::PetExpr::Wizard, rime::PetFestival::None, true) && FileHasBytes(tmpJumpWiz);
    bool okJumpFest = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, tmpJumpFest, rime::PetExpr::Idle, rime::PetFestival::Christmas, true) && FileHasBytes(tmpJumpFest);
    bool okHintBubble = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, tmpHintBubble, rime::PetExpr::Wave, rime::PetFestival::None, false, false, true, 96, L"摸头·挠痒·转两圈") && FileHasBytes(tmpHintBubble);
    bool okCursors = rime::PetWindow::RunCursorSelfTest(d2d) &&
        rime::PetWindow::RenderCursorAuditPng(d2d, 96u, tmpCursors) && FileHasBytes(tmpCursors);
    bool okSwirlCharge = rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, true, tmpSwirlCharge, rime::PetExpr::Idle, rime::PetFestival::None, false, false, false, 96, nullptr, 0.68f) && FileHasBytes(tmpSwirlCharge);

    DeleteFileW(tmpPop.c_str());
    DeleteFileW(tmpPopUpd.c_str());
    DeleteFileW(tmpPet.c_str());
    DeleteFileW(tmpPetUpd.c_str());
    DeleteFileW(tmpFest.c_str());
    DeleteFileW(tmpCostume.c_str());
    DeleteFileW(tmpJumpWiz.c_str());
    DeleteFileW(tmpJumpFest.c_str());
    DeleteFileW(tmpHintBubble.c_str());
    DeleteFileW(tmpCursors.c_str());
    DeleteFileW(tmpSwirlCharge.c_str());

    dwrite->Release();
    d2d->Release();

    if (!okPop || !okPopUpd || !okPet || !okPetUpd || !okFest || !okCostume || !okJumpWiz || !okJumpFest || !okHintBubble || !okCursors || !okSwirlCharge) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: headless D2D render, cursor audit or top jump clipping\n");
        return 1;
    }

    WriteStdOutUtf8("COMPANION-SELF-TEST PASS\n");
    return 0;
}

int RunAuditRender(const std::wstring& outDir, UINT dpi = 96) {
    if (outDir.empty()) {
        WriteStdOutUtf8("COMPANION-AUDIT-RENDER FAIL: missing outDir\n");
        return 1;
    }
    CreateDirectoryW(outDir.c_str(), nullptr);

    ID2D1Factory* d2d = nullptr;
    IDWriteFactory* dwrite = nullptr;
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, &d2d)) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(&dwrite)))) {
        if (dwrite) dwrite->Release();
        if (d2d) d2d->Release();
        WriteStdOutUtf8("COMPANION-AUDIT-RENDER FAIL: d2d/dwrite factory\n");
        return 1;
    }

    rime::SpriteBank sprites;
    rime::CompanionState st;
    st.companionMode = L"tray";
    st.petSkin = L"3a";
    st.themePreset = L"apple_sequoia";
    st.petSyncSkinColor = true;
    st.recentSymbols = { L"—", L"…", L"★", L"✓", L"→", L"①" };

    std::wstring p1 = outDir + L"\\companion_popover_light.png";
    std::wstring p2 = outDir + L"\\companion_popover_dark.png";
    std::wstring p3 = outDir + L"\\companion_pet_shuang_light.png";
    std::wstring p4 = outDir + L"\\companion_pet_songqing_dark.png";
    std::wstring p5 = outDir + L"\\companion_pet_shuang_christmas.png";
    std::wstring p6 = outDir + L"\\companion_pet_songqing_redhood.png";
    std::wstring p7 = outDir + L"\\companion_pet_update.png";
    std::wstring p8 = outDir + L"\\companion_popover_update.png";
    std::wstring p9 = outDir + L"\\companion_cursors_audit.png";
    std::wstring p10 = outDir + L"\\companion_pet_swirl_charge.png";

    rime::CompanionState stUpd = st;
    stUpd.pendingSuiteUpdateVersion = L"1.4.0";

    bool ok = true;
    ok &= rime::PopoverWindow::RenderAuditPng(d2d, dwrite, sprites, st, false, p1, dpi) && FileHasBytes(p1);
    ok &= rime::PopoverWindow::RenderAuditPng(d2d, dwrite, sprites, st, true,  p2, dpi) && FileHasBytes(p2);
    ok &= rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, p3, rime::PetExpr::Idle, rime::PetFestival::None, false, false, false, dpi) && FileHasBytes(p3);
    ok &= rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3b", L"peach_blossom", true, true,  p4, rime::PetExpr::Idle, rime::PetFestival::None, false, false, false, dpi) && FileHasBytes(p4);
    ok &= rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, p5, rime::PetExpr::Idle, rime::PetFestival::Christmas, false, false, false, dpi) && FileHasBytes(p5);
    ok &= rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3b", L"peach_blossom", true, true,  p6, rime::PetExpr::RedHood, rime::PetFestival::None, false, false, false, dpi) && FileHasBytes(p6);
    ok &= rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, p7, rime::PetExpr::Wave, rime::PetFestival::None, false, true, true, dpi) && FileHasBytes(p7);
    ok &= rime::PopoverWindow::RenderAuditPng(d2d, dwrite, sprites, stUpd, false, p8, dpi) && FileHasBytes(p8);
    ok &= rime::PetWindow::RenderCursorAuditPng(d2d, dpi, p9) && FileHasBytes(p9);
    ok &= rime::PetWindow::RenderAuditPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, true, p10, rime::PetExpr::Idle, rime::PetFestival::None, false, false, false, dpi, nullptr, 0.68f) && FileHasBytes(p10);

    dwrite->Release();
    d2d->Release();

    if (!ok) {
        WriteStdOutUtf8("COMPANION-AUDIT-RENDER FAIL: render output\n");
        return 1;
    }
    WriteStdOutUtf8("COMPANION-AUDIT-RENDER PASS\n");
    return 0;
}

} // namespace

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    EnablePerMonitorDpiV2();
    HRESULT hrCom = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE);

    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);

    bool selfTest = false;
    bool openPopover = false;
    std::wstring auditDir;
    UINT auditDpi = 96;
    std::wstring statePathOverride;

    if (argv) {
        for (int i = 1; i < argc; ++i) {
            std::wstring a = argv[i] ? argv[i] : L"";
            if (a == L"--self-test") {
                selfTest = true;
            } else if (a == L"--popover") {
                openPopover = true;
            } else if (a == L"--audit-render" && i + 1 < argc) {
                auditDir = argv[++i];
            } else if (a == L"--dpi" && i + 1 < argc) {
                int v = _wtoi(argv[++i]);
                if (v < 96) v = 96;
                if (v > 288) v = 288;
                auditDpi = static_cast<UINT>(v);
            } else if (a == L"--state" && i + 1 < argc) {
                statePathOverride = argv[++i];
            }
        }
        LocalFree(argv);
    }

    int exitCode = 0;
    if (selfTest) {
        exitCode = RunSelfTest();
        if (SUCCEEDED(hrCom)) CoUninitialize();
        return exitCode;
    }
    if (!auditDir.empty()) {
        exitCode = RunAuditRender(auditDir, auditDpi);
        if (SUCCEEDED(hrCom)) CoUninitialize();
        return exitCode;
    }

    SetPriorityClass(GetCurrentProcess(), BELOW_NORMAL_PRIORITY_CLASS);

    HANDLE mtxPrimary = CreateMutexW(nullptr, TRUE, rime::kCompanionMutexName);
    DWORD errPrimary = GetLastError();
    HANDLE mtxNative = CreateMutexW(nullptr, TRUE, rime::kNativeCompanionMutexName);
    DWORD errNative = GetLastError();

    if (!mtxPrimary || !mtxNative ||
        errPrimary == ERROR_ALREADY_EXISTS || errNative == ERROR_ALREADY_EXISTS ||
        errPrimary == ERROR_ACCESS_DENIED  || errNative == ERROR_ACCESS_DENIED) {
        if (openPopover) {
            rime::SignalNamedEvent(rime::kCompanionPopoverEvent);
        }
        if (mtxNative) CloseHandle(mtxNative);
        if (mtxPrimary) CloseHandle(mtxPrimary);
        if (SUCCEEDED(hrCom)) CoUninitialize();
        return 0;
    }

    HANDLE evReload  = CreateEventW(nullptr, FALSE, FALSE, rime::kCompanionReloadEvent);
    HANDLE evExit    = CreateEventW(nullptr, FALSE, FALSE, rime::kCompanionExitEvent);
    HANDLE evPopover = CreateEventW(nullptr, FALSE, FALSE, rime::kCompanionPopoverEvent);

    {
        rime::TrayHost host;
        if (host.Init(statePathOverride)) {
            if (openPopover) {
                host.OnExternalPopoverSignal();
            }

            HANDLE waitHandles[3]{};
            int eventKind[3]{};
            DWORD waitCount = 0;
            if (evReload)  { waitHandles[waitCount] = evReload;  eventKind[waitCount++] = 0; }
            if (evExit)    { waitHandles[waitCount] = evExit;    eventKind[waitCount++] = 1; }
            if (evPopover) { waitHandles[waitCount] = evPopover; eventKind[waitCount++] = 2; }

            bool running = true;
            while (running) {
                MSG msg{};
                while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) {
                    if (msg.message == WM_QUIT) {
                        running = false;
                        break;
                    }
                    TranslateMessage(&msg);
                    DispatchMessageW(&msg);
                }
                if (!running) break;

                DWORD res = MsgWaitForMultipleObjects(waitCount, waitCount > 0 ? waitHandles : nullptr, FALSE, INFINITE, QS_ALLINPUT);
                if (res >= WAIT_OBJECT_0 && res < WAIT_OBJECT_0 + waitCount) {
                    int kind = eventKind[res - WAIT_OBJECT_0];
                    if (kind == 0) host.OnExternalReloadSignal();
                    else if (kind == 1) running = false;
                    else if (kind == 2) host.OnExternalPopoverSignal();
                } else if (res == WAIT_OBJECT_0 + waitCount) {
                    continue;
                } else if (res == WAIT_FAILED) {
                    break;
                }
            }
            host.Shutdown();
        } else {
            exitCode = 0;
        }
    }

    if (evPopover) CloseHandle(evPopover);
    if (evExit)    CloseHandle(evExit);
    if (evReload)  CloseHandle(evReload);
    if (mtxNative) CloseHandle(mtxNative);
    if (mtxPrimary) CloseHandle(mtxPrimary);
    if (SUCCEEDED(hrCom)) CoUninitialize();
    return exitCode;
}
