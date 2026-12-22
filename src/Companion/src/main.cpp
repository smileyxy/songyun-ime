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
        if (!sprites.EnsurePetRig(skins[s], L"warm_stone", false)) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: pet rig decode\n");
            return 1;
        }
        for (int rf = 0; rf < rime::kPetRigFrameCount; ++rf) {
            const rime::SpriteBuffer* rb = sprites.GetPetRigFrame(rf);
            if (!rb || rb->width != 256 || rb->height != 256 || rb->pbgra.empty()) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: expected 256x256 rig sprite frame\n");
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
    if (dailyPoolCount != 13 ||
        rime::GetPetExprSpec(rime::PetExpr::Typing).inClickPool ||
        rime::GetPetExprSpec(rime::PetExpr::MilkTea).inClickPool) {
        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: expected 13 daily expressions excluding Typing and MilkTea\n");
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
        // Verify manifest rig-only cleanup (19 strip frames, 10 rig frames, MilkTea/Typing use rig)
        if (rime::kPetStripFrameCount != 19 || rime::kPetRigFrameCount != 10 ||
            !rime::GetPetExprSpec(rime::PetExpr::MilkTea).usesRig ||
            rime::GetPetExprSpec(rime::PetExpr::MilkTea).firstFrame != -1 ||
            !rime::GetPetExprSpec(rime::PetExpr::Typing).usesRig ||
            rime::GetPetExprSpec(rime::PetExpr::Typing).firstFrame != -1) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: manifest rig-only invariant check\n");
            return 1;
        }
        // Verify zero-overhead privacy process basename filter
        if (!rime::PetWindow::IsPrivacyProcessName(L"C:\\Program Files\\1Password\\1Password.exe") ||
            !rime::PetWindow::IsPrivacyProcessName(L"Bitwarden.exe") ||
            !rime::PetWindow::IsPrivacyProcessName(L"KeePassXC.exe") ||
            !rime::PetWindow::IsPrivacyProcessName(L"CredentialUIBroker.exe") ||
            rime::PetWindow::IsPrivacyProcessName(L"notepad.exe") ||
            rime::PetWindow::IsPrivacyProcessName(L"chrome.exe")) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: IsPrivacyProcessName check\n");
            return 1;
        }
        // Verify Spring1D stability across large wake-up dt spikes (prevents NaN head/paw loss)
        {
            rime::Spring1D sp;
            sp.vel = 40.0f;
            sp.Step(0.12f, 520.0f, 25.0f);
            sp.Step(0.35f, 520.0f, 25.0f);
            sp.Step(1.50f, 220.0f, 16.0f);
            if (!std::isfinite(sp.pos) || !std::isfinite(sp.vel) || std::fabs(sp.pos) > 5.0f) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Spring1D large-dt instability\n");
                return 1;
            }
            rime::PetMotionEngine wakeEng;
            wakeEng.SetIdleFreq(rime::PetIdleFreq::Normal);
            wakeEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
            rime::RawKeyStrike ws{};
            rime::PetWindow::ClassifyRawKey(0x19, 0, false, false, false, false, ws);
            wakeEng.OnTypingKeyStrike(ws, false, true, testPal);
            wakeEng.Step(0.12f, true, testPal);
            wakeEng.Step(0.12f, true, testPal);
            wakeEng.Step(0.25f, true, testPal);
            if (!std::isfinite(wakeEng.Rig().LastRightPawPress()) ||
                !std::isfinite(wakeEng.Rig().RightPawOffX()) ||
                std::fabs(wakeEng.Rig().RightPawOffX()) > 1.0f) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: rig spring diverged after wake-up dt\n");
                return 1;
            }
        }

        // Verify Raw Input 5-row ANSI scan-code classification, Shift/Caps, password masking & suppression
        rime::RawKeyStrike ks{};
        if (!rime::PetWindow::ClassifyRawKey(0x10, 0, false, false, false, false, ks) ||
            ks.row != 1 || ks.zone != rime::KeyStrikeZone::Left || ks.finger != rime::FingerSlot::Pinky || ks.label[0] != L'q' ||
            !rime::PetWindow::ClassifyRawKey(0x19, 0, false, false, false, false, ks) ||
            ks.row != 1 || ks.zone != rime::KeyStrikeZone::Right || ks.finger != rime::FingerSlot::Pinky || ks.label[0] != L'p' ||
            !rime::PetWindow::ClassifyRawKey(0x02, 0, true, false, false, false, ks) || ks.label[0] != L'!' ||
            !rime::PetWindow::ClassifyRawKey(0x1E, 0, true, false, false, false, ks) || ks.label[0] != L'A' ||
            !rime::PetWindow::ClassifyRawKey(0x1E, 0, false, true, false, false, ks) || ks.label[0] != L'A' ||
            !rime::PetWindow::ClassifyRawKey(0x1C, 0, false, false, false, false, ks) || ks.label[0] != L'↵' || !ks.isSpecial ||
            !rime::PetWindow::ClassifyRawKey(0x39, 0, false, false, false, false, ks) || ks.zone != rime::KeyStrikeZone::Right || ks.label[0] != L'␣' ||
            !rime::PetWindow::ClassifyRawKey(0x1E, 0, false, false, true, false, ks) || ks.label[0] != L'\0' ||
            !rime::PetWindow::ClassifyRawKey(0x1E, 0, false, false, false, true, ks) || ks.label[0] != L'•' || !ks.isMasked ||
            rime::PetWindow::ClassifyRawKey(0x1E, RI_KEY_BREAK, false, false, false, false, ks) ||
            rime::PetWindow::ClassifyRawKey(0x2A, 0, false, false, false, false, ks) ||
            rime::PetWindow::ClassifyRawKey(0x1D, 0, false, false, false, false, ks)) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: ClassifyRawKey check\n");
            return 1;
        }
    }
    {
        // Verify hold-key immunity (zero tier/heat/char spam on key repeat)
        rime::PetMotionEngine holdEng;
        holdEng.SetIdleFreq(rime::PetIdleFreq::Normal);
        holdEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        rime::RawKeyStrike holdKey{};
        rime::PetWindow::ClassifyRawKey(0x1E, 0, false, false, false, false, holdKey);
        holdEng.OnTypingKeyStrike(holdKey, false, true, testPal);
        for (int i = 0; i < 40; ++i) {
            holdEng.OnTypingKeyHold(holdKey, false, true, testPal);
            holdEng.Step(0.05f, true, testPal);
        }
        if (holdEng.Rig().CurrentTypingMood() != rime::TypingMood::Calm ||
            holdEng.Rig().TypingHeat() >= 0.05f ||
            holdEng.Rig().KeyCharFxCount() > 1u) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: hold-key repeat raised tier/heat or spammed KeyChar\n");
            return 1;
        }
    }
    {
        // Verify gradual 4-mood progression, zero-delay preemption of MilkTea, and clean reset to Calm after stop
        rime::PetMotionEngine typeEng;
        typeEng.SetIdleFreq(rime::PetIdleFreq::Normal);
        typeEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::Christmas, testPal, false);
        bool fastTriggered = false;
        bool stayedTyping = true;
        bool sawFocused = false, sawIntense = false, sawOverheat = false;
        for (int i = 0; i < 4; ++i) {
            typeEng.Step(0.1f, true, testPal);
            typeEng.UpdateTypingActivity(true, 0.1f, true, testPal);
            if (typeEng.HasActiveAction() && typeEng.CurrentExpr() == rime::PetExpr::Typing && !typeEng.CurrentIsFestival()) {
                fastTriggered = true;
            }
        }
        // First 8 casual strikes MUST stay Calm
        for (int i = 0; i < 8; ++i) {
            rime::RawKeyStrike ks{};
            rime::PetWindow::ClassifyRawKey(static_cast<USHORT>(0x1E + (i % 6)), 0, false, false, false, false, ks);
            typeEng.OnTypingKeyStrike(ks, false, true, testPal);
            typeEng.Step(0.28f, true, testPal);
        }
        if (typeEng.Rig().CurrentTypingMood() != rime::TypingMood::Calm) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: casual 8 strikes escalated out of Calm too fast\n");
            return 1;
        }
        // Sustained rapid burst gradually ramps Calm -> Focused -> Intense -> Overheat
        for (int i = 0; i < 120; ++i) {
            rime::RawKeyStrike ks{};
            USHORT code = (i % 5 == 0) ? 0x39 : static_cast<USHORT>(0x10 + (i % 10));
            rime::PetWindow::ClassifyRawKey(code, 0, false, false, false, false, ks);
            typeEng.OnTypingKeyStrike(ks, false, true, testPal);
            typeEng.Step(0.095f, true, testPal);
            if (typeEng.CurrentExpr() != rime::PetExpr::Typing) stayedTyping = false;
            auto m = typeEng.Rig().CurrentTypingMood();
            if (m == rime::TypingMood::Focused) sawFocused = true;
            if (m == rime::TypingMood::Intense) sawIntense = true;
            if (m == rime::TypingMood::Overheat) sawOverheat = true;
        }
        if (!fastTriggered || !stayedTyping) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: fixed Typing rig entry/hold\n");
            return 1;
        }
        // Verify inverted vertical row projection (Spacebar row 4 higher on screen than Number row 0; Q left of P)
        {
            float qx = 0, qy = 0, qw = 0, qh = 0, px = 0, py = 0, pw = 0, ph = 0, sx = 0, sy = 0, sw = 0, sh = 0, nx = 0, ny = 0, nw = 0, nh = 0;
            rime::PetRigAnimator::ProjectKeyToSprite(rime::kPetTypingGeom3a, 1, 2.0f / 15.0f, 1.0f / 15.0f, qx, qy, qw, qh);
            rime::PetRigAnimator::ProjectKeyToSprite(rime::kPetTypingGeom3a, 1, 11.0f / 15.0f, 1.0f / 15.0f, px, py, pw, ph);
            rime::PetRigAnimator::ProjectKeyToSprite(rime::kPetTypingGeom3a, 4, 7.5f / 15.0f, 6.0f / 15.0f, sx, sy, sw, sh);
            rime::PetRigAnimator::ProjectKeyToSprite(rime::kPetTypingGeom3a, 0, 5.5f / 15.0f, 1.0f / 15.0f, nx, ny, nw, nh);
            if (!(sy < ny && qx < px)) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: inverted keyboard row projection\n");
                return 1;
            }
        }
        // Verify real-time spring press impulse physics produces crisp tap while keyboard stays 100% stationary
        {
            rime::PetMotionEngine tapEng;
            tapEng.SetIdleFreq(rime::PetIdleFreq::Normal);
            tapEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
            rime::RawKeyStrike kA{};
            rime::PetWindow::ClassifyRawKey(0x1E, 0, false, false, false, false, kA);
            tapEng.OnTypingKeyStrike(kA, false, true, testPal);
            float maxPawPress = 0.0f;
            bool kbMoved = false;
            for (int i = 0; i < 6; ++i) {
                tapEng.Step(0.016f, true, testPal);
                if (tapEng.Rig().LastLeftPawPress() > maxPawPress) maxPawPress = tapEng.Rig().LastLeftPawPress();
                if (std::fabs(tapEng.Rig().KbDip()) >= 0.001f) kbMoved = true;
            }
            if (maxPawPress < 0.35f || kbMoved) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: live key strike impulse too weak or keyboard moved\n");
                return 1;
            }
        }
        // Verify compact CPU arm patches survive ReleasePetRigCpuBuffers() & 12x12 skinned mesh never folds on extreme keys
        {
            const USHORT kExtremes[] = { 0x10, 0x2C, 0x02, 0x22, 0x39, 0x19, 0x1C, 0x0E, 0x3A, 0x0F, 0x01, 0x2B }; // Q, Z, 1, G, Space, P, Enter, Backspace, Caps, Tab, Esc, backslash
            const wchar_t* rSkinsMesh[2] = { L"3a", L"3b" };
            for (int si = 0; si < 2; ++si) {
                bool is3bMesh = (si == 1);
                if (!sprites.EnsurePetRig(rSkinsMesh[si], L"apple_sequoia", true)) {
                    WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: EnsurePetRig for skinned mesh test\n");
                    return 1;
                }
                sprites.ReleasePetRigCpuBuffers();
                const rime::RigArmPatch* lp = sprites.GetRigArmPatch(true);
                const rime::RigArmPatch* rp = sprites.GetRigArmPatch(false);
                if (!lp || !rp || lp->pbgra.empty() || rp->pbgra.empty()) {
                    WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: RigArmPatch not retained after ReleasePetRigCpuBuffers\n");
                    return 1;
                }
                const rime::PetTypingRigGeom& gm = is3bMesh ? rime::kPetTypingGeom3b : rime::kPetTypingGeom3a;
                for (USHORT sc : kExtremes) {
                    rime::RawKeyStrike ks{};
                    rime::PetWindow::ClassifyRawKey(sc, 0, false, false, false, false, ks);
                    float kx = 0, ky = 0, kw = 0, kh = 0;
                    rime::PetRigAnimator::ProjectKeyToSprite(gm, ks.row, ks.colNorm, ks.widthNorm, kx, ky, kw, kh);
                    bool isLeft = (ks.zone != rime::KeyStrikeZone::Right);
                    bool isSpace = (ks.finger == rime::FingerSlot::Thumb && ks.widthNorm > 0.25f);
                    float restTipY = gm.pawRestY + gm.pawTipOffY;
                    float rimFactor = isSpace ? 0.08f : 0.06f;
                    float ty = (ky - kh * rimFactor) - restTipY;
                    float targetX = isSpace ? (kx + 0.045f) : kx;
                    float rawDx = targetX - (isLeft ? gm.leftPawX : gm.rightPawX);
                    float bShift = (rawDx * 0.24f < -0.036f) ? -0.036f : ((rawDx * 0.24f > 0.036f) ? 0.036f : rawDx * 0.24f);
                    float dx = rawDx - bShift;
                    if (dx < -0.215f) dx = -0.215f;
                    if (dx >  0.215f) dx =  0.215f;
                    const rime::RigArmPatch& pUse = isLeft ? *lp : *rp;
                    if (!rime::PetRigAnimator::VerifyArmMeshNoFold(pUse, is3bMesh, isLeft, dx, ty, 0.0f, -6.5f) ||
                        !rime::PetRigAnimator::VerifyArmMeshNoFold(pUse, is3bMesh, isLeft, dx, ty, 0.0f,  6.5f) ||
                        !rime::PetRigAnimator::VerifyArmMeshNoFold(pUse, is3bMesh, isLeft, dx, ty, 0.85f, -6.5f) ||
                        !rime::PetRigAnimator::VerifyArmMeshNoFold(pUse, is3bMesh, isLeft, dx, ty, 0.85f,  6.5f)) {
                        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: 12x12 skinned arm mesh fold or NaN on extreme key\n");
                        return 1;
                    }
                }
            }
        }
        // Verify wide & regular 1u keys land squarely within 2px (0.008f) of key center after body tilt
        {
            const USHORT kCenterKeys[] = { 0x3A, 0x0E, 0x1C, 0x0F, 0x10, 0x22 }; // CapsLock, Backspace, Enter, Tab, Q, G
            for (int si = 0; si < 2; ++si) {
                bool is3bChk = (si == 1);
                const rime::PetTypingRigGeom& gm = is3bChk ? rime::kPetTypingGeom3b : rime::kPetTypingGeom3a;
                for (USHORT sc : kCenterKeys) {
                    rime::PetMotionEngine outerEng;
                    outerEng.SetIdleFreq(rime::PetIdleFreq::Normal);
                    outerEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
                    rime::RawKeyStrike ok{};
                    rime::PetWindow::ClassifyRawKey(sc, 0, false, false, false, false, ok);
                    outerEng.OnTypingKeyStrike(ok, is3bChk, true, testPal);
                    for (int t = 0; t < 12; ++t) outerEng.Step(0.029f, true, testPal);
                    float kx = 0, ky = 0, kw = 0, kh = 0;
                    rime::PetRigAnimator::ProjectKeyToSprite(gm, ok.row, ok.colNorm, ok.widthNorm, kx, ky, kw, kh);
                    bool isLeft = (ok.zone != rime::KeyStrikeZone::Right);
                    float pawLocalX = isLeft ? (gm.leftPawX + outerEng.Rig().LeftPawOffX()) : (gm.rightPawX + outerEng.Rig().RightPawOffX());
                    float estRawDx = kx - (isLeft ? gm.leftPawX : gm.rightPawX);
                    float estTiltRad = std::max(-2.2f, std::min(2.2f, estRawDx * 14.0f)) * (3.14159265f / 180.0f);
                    float landedX = pawLocalX - (ky - 0.84f) * std::sin(estTiltRad) + outerEng.Rig().BodyShiftX();
                    if (!std::isfinite(landedX) || std::fabs(landedX - kx) > 0.008f) {
                        WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: key missed center beyond 0.008\n");
                        return 1;
                    }
                }
            }
        }
        // Verify live Option-1 impulse arrival: at peak press depth of Backspace on 3b, paw already covered >=85% of distance
        {
            rime::PetMotionEngine syncEng;
            syncEng.SetIdleFreq(rime::PetIdleFreq::Normal);
            syncEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
            rime::RawKeyStrike kBk{};
            rime::PetWindow::ClassifyRawKey(0x0E, 0, false, false, false, false, kBk);
            float kx = 0, ky = 0, kw = 0, kh = 0;
            rime::PetRigAnimator::ProjectKeyToSprite(rime::kPetTypingGeom3b, kBk.row, kBk.colNorm, kBk.widthNorm, kx, ky, kw, kh);
            syncEng.OnTypingKeyStrike(kBk, true, true, testPal);
            float bestPress = 0.0f, fracAtPeak = 0.0f;
            float totalSpan = kx - rime::kPetTypingGeom3b.rightPawX;
            for (int f = 1; f <= 6; ++f) {
                syncEng.Step(0.016f, true, testPal);
                float pr = syncEng.Rig().LastRightPawPress();
                if (pr > bestPress) {
                    bestPress = pr;
                    float moved = syncEng.Rig().RightPawOffX() + syncEng.Rig().BodyShiftX();
                    fracAtPeak = (std::fabs(totalSpan) > 1e-4f) ? (moved / totalSpan) : 1.0f;
                }
            }
            if (bestPress < 0.35f || fracAtPeak < 0.85f) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Option-1 impulse paw lagged behind peak press (<85%)\n");
                return 1;
            }
        }
        // Verify center key (G) & Spacebar keep body shift and paw reach strictly bounded (anti-stretch)
        {
            rime::PetMotionEngine reachEng;
            reachEng.SetIdleFreq(rime::PetIdleFreq::Normal);
            reachEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
            rime::RawKeyStrike kG{}, kSp{};
            rime::PetWindow::ClassifyRawKey(0x22, 0, false, false, false, false, kG);
            rime::PetWindow::ClassifyRawKey(0x39, 0, false, false, false, false, kSp);
            reachEng.OnTypingKeyStrike(kG, false, true, testPal);
            for (int i = 0; i < 20; ++i) reachEng.Step(0.03f, true, testPal);
            if (!std::isfinite(reachEng.Rig().BodyShiftX()) ||
                std::fabs(reachEng.Rig().BodyShiftX()) > 0.045f ||
                std::fabs(reachEng.Rig().LeftPawOffX()) > 0.14f) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: center-key G arm stretch/shift out of bounds\n");
                return 1;
            }
            reachEng.OnTypingKeyStrike(kSp, false, true, testPal);
            for (int i = 0; i < 20; ++i) reachEng.Step(0.03f, true, testPal);
            if (!std::isfinite(reachEng.Rig().RightPawOffX()) ||
                std::fabs(reachEng.Rig().RightPawOffX()) > 0.14f) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Spacebar paw reach out of bounds\n");
                return 1;
            }
        }
        if (!sawFocused || !sawIntense || !sawOverheat || !typeEng.ShouldOfferMilkTeaAfterTyping() ||
            typeEng.Rig().FxCount() == 0 || typeEng.Rig().SweatFxCount() < 4u) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: gradual typing 4-mood heat progression, smoke/spark or dense Option-C sweat FX\n");
            return 1;
        }
        // Stop typing -> exits Typing after 1.4s tail AND resets heat/mood cleanly back to Calm!
        for (int i = 0; i < 20; ++i) {
            typeEng.Step(0.1f, true, testPal);
        }
        if (typeEng.CurrentExpr() == rime::PetExpr::Typing ||
            typeEng.Rig().TypingHeat() > 0.001f ||
            typeEng.Rig().CurrentTypingMood() != rime::TypingMood::Calm) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Typing did not exit or failed to reset heat/mood to Calm\n");
            return 1;
        }
        // Verify instant zero-delay preemption of MilkTea by a single keystrike starts fresh at Calm
        typeEng.TriggerAction(rime::PetExpr::MilkTea, testPal, true);
        if (typeEng.CurrentExpr() != rime::PetExpr::MilkTea) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: MilkTea action entry\n");
            return 1;
        }
        rime::RawKeyStrike firstKey{};
        rime::PetWindow::ClassifyRawKey(0x1E, 0, false, false, false, false, firstKey);
        typeEng.OnTypingKeyStrike(firstKey, false, true, testPal);
        if (typeEng.CurrentExpr() != rime::PetExpr::Typing || typeEng.Rig().CurrentTypingMood() != rime::TypingMood::Calm) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: fresh keystroke failed to preempt MilkTea at Calm\n");
            return 1;
        }
    }
    {
        rime::PetMotionEngine offEng;
        offEng.SetIdleFreq(rime::PetIdleFreq::Off);
        offEng.SetRestState(rime::PetExpr::Idle, rime::PetFestival::None, testPal, false);
        rime::RawKeyStrike ks{};
        rime::PetWindow::ClassifyRawKey(0x1E, 0, false, false, false, false, ks);
        offEng.OnTypingKeyStrike(ks, false, true, testPal);
        if (offEng.HasActiveAction()) {
            WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: Off mode triggered on OnTypingKeyStrike\n");
            return 1;
        }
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
        // Verify vertical up-down scrub NEVER shows swirl energy bar, while genuine circular orbit DOES
        {
            float vAccum = 0.0f, prevA = 0.0f;
            uint8_t vMask = 0u;
            int minX = 999, maxX = -999, minY = 999, maxY = -999;
            for (int step = 0; step < 25; ++step) {
                float dxC = 18.0f;
                float dyC = (step <= 12) ? (-45.0f + 7.5f * step) : (45.0f - 7.5f * (step - 12));
                float a = std::atan2(dyC, dxC);
                float r = std::sqrt(dxC * dxC + dyC * dyC);
                rime::PetWindow::StepCircleSwirlAccum(prevA, a, step > 0, r, 9.0f, 30u, vAccum);
                vMask |= rime::PetWindow::ClassifySwirlQuadrantBit(dxC, dyC, 4.0f);
                if (static_cast<int>(dxC) < minX) minX = static_cast<int>(dxC);
                if (static_cast<int>(dxC) > maxX) maxX = static_cast<int>(dxC);
                if (static_cast<int>(dyC) < minY) minY = static_cast<int>(dyC);
                if (static_cast<int>(dyC) > maxY) maxY = static_cast<int>(dyC);
                prevA = a;
                if (rime::PetWindow::ShouldShowSwirlCharge(std::fabs(vAccum), maxX - minX, maxY - minY, vMask, 1.0f, false)) {
                    WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: vertical scrub triggered swirl energy bar\n");
                    return 1;
                }
            }
            float cAccum = 0.0f, cPrev = 0.0f;
            uint8_t cMask = 0u;
            int cMinX = 999, cMaxX = -999, cMinY = 999, cMaxY = -999;
            bool sawCharge = false, sawFull = false;
            for (int step = 0; step < 20; ++step) {
                float a = step * 0.40f;
                float dxC = 36.0f * std::cos(a);
                float dyC = 36.0f * std::sin(a);
                rime::PetWindow::StepCircleSwirlAccum(cPrev, a, step > 0, 36.0f, 9.0f, 30u, cAccum);
                cMask |= rime::PetWindow::ClassifySwirlQuadrantBit(dxC, dyC, 4.0f);
                int ix = static_cast<int>(dxC), iy = static_cast<int>(dyC);
                if (ix < cMinX) cMinX = ix;
                if (ix > cMaxX) cMaxX = ix;
                if (iy < cMinY) cMinY = iy;
                if (iy > cMaxY) cMaxY = iy;
                cPrev = a;
                if (rime::PetWindow::ShouldShowSwirlCharge(std::fabs(cAccum), cMaxX - cMinX, cMaxY - cMinY, cMask, 1.0f, false)) sawCharge = true;
                if (rime::PetWindow::ShouldShowSwirlCharge(std::fabs(cAccum), cMaxX - cMinX, cMaxY - cMinY, cMask, 1.0f, true)) sawFull = true;
            }
            if (!sawCharge || !sawFull) {
                WriteStdOutUtf8("COMPANION-SELF-TEST FAIL: genuine circular orbit failed to trigger swirl charge/full\n");
                return 1;
            }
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

    // Rig audit sheets for dual-style Typing (key targeting + 4 moods) & MilkTea (sip occlusion + chew)
    {
        rime::RawKeyStrike kQ{}, kP{}, kG{}, kSp{}, kCaps{}, kEnter{}, kBksp{}, kEsc{};
        rime::PetWindow::ClassifyRawKey(0x10, 0, true, false, false, false, kQ);
        rime::PetWindow::ClassifyRawKey(0x19, 0, true, false, false, false, kP);
        rime::PetWindow::ClassifyRawKey(0x22, 0, true, false, false, false, kG);
        rime::PetWindow::ClassifyRawKey(0x39, 0, false, false, false, false, kSp);
        rime::PetWindow::ClassifyRawKey(0x3A, 0, false, false, false, false, kCaps);
        rime::PetWindow::ClassifyRawKey(0x1C, 0, false, false, false, false, kEnter);
        rime::PetWindow::ClassifyRawKey(0x0E, 0, false, false, false, false, kBksp);
        rime::PetWindow::ClassifyRawKey(0x01, 0, false, false, false, false, kEsc);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_q.png", kQ, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_p.png", kP, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_g.png", kG, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_space.png", kSp, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_caps.png", kCaps, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_enter.png", kEnter, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_bksp.png", kBksp, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3a", L"apple_sequoia", true, false, outDir + L"\\rig_3a_typing_key_esc.png", kEsc, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_key_q.png", kQ, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_key_g.png", kG, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_space.png", kSp, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_key_caps.png", kCaps, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_key_enter.png", kEnter, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_key_bksp.png", kBksp, 192u);
        ok &= rime::PetWindow::RenderAuditRigKeyPng(d2d, dwrite, sprites, L"3b", L"apple_sequoia", true, true,  outDir + L"\\rig_3b_typing_key_esc.png", kEsc, 192u);
    }
    const wchar_t* rSkins[2] = { L"3a", L"3b" };
    for (int si = 0; si < 2; ++si) {
        std::wstring sk = rSkins[si];
        bool dark = (si == 1);
        ok &= rime::PetWindow::RenderAuditRigPng(d2d, dwrite, sprites, sk, L"apple_sequoia", true, dark, outDir + L"\\rig_" + sk + L"_typing_calm.png",     false, rime::TypingMood::Calm,     0.12f, 0.85f, 0.00f, 0.0f, 192u);
        ok &= rime::PetWindow::RenderAuditRigPng(d2d, dwrite, sprites, sk, L"apple_sequoia", true, dark, outDir + L"\\rig_" + sk + L"_typing_focused.png",  false, rime::TypingMood::Focused,  0.40f, 0.00f, 0.85f, 0.0f, 192u);
        ok &= rime::PetWindow::RenderAuditRigPng(d2d, dwrite, sprites, sk, L"apple_sequoia", true, dark, outDir + L"\\rig_" + sk + L"_typing_intense.png",  false, rime::TypingMood::Intense,  0.70f, 0.90f, 0.10f, 0.0f, 192u);
        ok &= rime::PetWindow::RenderAuditRigPng(d2d, dwrite, sprites, sk, L"apple_sequoia", true, dark, outDir + L"\\rig_" + sk + L"_typing_overheat.png", false, rime::TypingMood::Overheat, 0.96f, 0.45f, 0.95f, 0.0f, 192u);
        ok &= rime::PetWindow::RenderAuditRigPng(d2d, dwrite, sprites, sk, L"apple_sequoia", true, dark, outDir + L"\\rig_" + sk + L"_milktea_sip.png",     true,  rime::TypingMood::Calm,     0.00f, 0.00f, 0.00f, 0.55f, 192u);
        ok &= rime::PetWindow::RenderAuditRigPng(d2d, dwrite, sprites, sk, L"apple_sequoia", true, dark, outDir + L"\\rig_" + sk + L"_milktea_chew.png",    true,  rime::TypingMood::Calm,     0.00f, 0.00f, 0.00f, 1.56f, 192u);
    }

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
