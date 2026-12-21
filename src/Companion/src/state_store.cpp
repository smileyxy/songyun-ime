#include "state_store.h"
#include "pet_manifest_gen.h"

#include <shellapi.h>
#include <shlobj.h>
#include <algorithm>
#include <cctype>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <map>
#include <sstream>
#include <utility>

namespace rime {

namespace {

std::wstring Utf8ToWide(const std::string& s) {
    if (s.empty()) return L"";
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), static_cast<int>(s.size()), nullptr, 0);
    if (n <= 0) return L"";
    std::wstring out(n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.data(), static_cast<int>(s.size()), &out[0], n);
    return out;
}

std::string WideToUtf8(const std::wstring& ws) {
    if (ws.empty()) return "";
    int n = WideCharToMultiByte(CP_UTF8, 0, ws.data(), static_cast<int>(ws.size()), nullptr, 0, nullptr, nullptr);
    if (n <= 0) return "";
    std::string out(n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, ws.data(), static_cast<int>(ws.size()), &out[0], n, nullptr, nullptr);
    return out;
}

std::wstring TrimLower(std::wstring s) {
    auto isSpace = [](wchar_t c) { return c == L' ' || c == L'\t' || c == L'\r' || c == L'\n'; };
    while (!s.empty() && isSpace(s.front())) s.erase(s.begin());
    while (!s.empty() && isSpace(s.back())) s.pop_back();
    for (wchar_t& c : s) {
        if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c - L'A' + L'a');
    }
    return s;
}

bool ReadFileUtf8(const std::wstring& path, std::string& out) {
    out.clear();
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    LARGE_INTEGER sz{};
    bool ok = false;
    if (GetFileSizeEx(h, &sz) && sz.QuadPart >= 0 && sz.QuadPart <= 16 * 1024 * 1024) {
        std::string buf(static_cast<size_t>(sz.QuadPart), '\0');
        DWORD totalRead = 0;
        while (totalRead < static_cast<DWORD>(sz.QuadPart)) {
            DWORD chunk = 0;
            if (!ReadFile(h, &buf[totalRead], static_cast<DWORD>(sz.QuadPart) - totalRead, &chunk, nullptr) || chunk == 0) break;
            totalRead += chunk;
        }
        if (totalRead == static_cast<DWORD>(sz.QuadPart)) {
            if (buf.size() >= 3 && static_cast<unsigned char>(buf[0]) == 0xEF && static_cast<unsigned char>(buf[1]) == 0xBB && static_cast<unsigned char>(buf[2]) == 0xBF) {
                buf.erase(0, 3);
            }
            out = std::move(buf);
            ok = true;
        }
    }
    CloseHandle(h);
    return ok;
}

bool WriteFileAtomicUtf8(const std::wstring& path, const std::string& data) {
    std::wstring tmp = path + L"." + std::to_wstring(GetCurrentProcessId()) + L"." + std::to_wstring(GetTickCount()) + L".tmp";
    HANDLE h = CreateFileW(tmp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD written = 0;
    BOOL wrOk = data.empty() ? TRUE : WriteFile(h, data.data(), static_cast<DWORD>(data.size()), &written, nullptr);
    if (wrOk && written == data.size()) {
        FlushFileBuffers(h);
        CloseHandle(h);
        std::wstring bak = path + L".bak";
        if (GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES) {
            if (ReplaceFileW(path.c_str(), tmp.c_str(), bak.c_str(), REPLACEFILE_IGNORE_MERGE_ERRORS, nullptr, nullptr)) {
                return true;
            }
            CopyFileW(path.c_str(), bak.c_str(), FALSE);
        }
        if (MoveFileExW(tmp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
            return true;
        }
    } else {
        CloseHandle(h);
    }
    DeleteFileW(tmp.c_str());
    return false;
}

struct ScopedStateIoMutex {
    HANDLE mtx = nullptr;
    ScopedStateIoMutex() {
        mtx = CreateMutexW(nullptr, FALSE, kStateIoMutexName);
        if (mtx) {
            DWORD waitRes = WaitForSingleObject(mtx, 1500);
            if (waitRes != WAIT_OBJECT_0 && waitRes != WAIT_ABANDONED) {
                CloseHandle(mtx);
                mtx = nullptr;
            }
        }
    }
    ~ScopedStateIoMutex() {
        if (mtx) {
            ReleaseMutex(mtx);
            CloseHandle(mtx);
        }
    }
};

size_t SkipWs(const std::string& s, size_t i) {
    while (i < s.size() && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) ++i;
    return i;
}

bool ParseHex4(const std::string& s, size_t pos, uint32_t& out) {
    if (pos + 4 > s.size()) return false;
    uint32_t v = 0;
    for (int k = 0; k < 4; ++k) {
        char c = s[pos + k];
        v <<= 4;
        if (c >= '0' && c <= '9') v |= static_cast<uint32_t>(c - '0');
        else if (c >= 'a' && c <= 'f') v |= static_cast<uint32_t>(c - 'a' + 10);
        else if (c >= 'A' && c <= 'F') v |= static_cast<uint32_t>(c - 'A' + 10);
        else return false;
    }
    out = v;
    return true;
}

bool ParseJsonString(const std::string& s, size_t& pos, std::wstring& out) {
    out.clear();
    if (pos >= s.size() || s[pos] != '"') return false;
    ++pos;
    std::string rawBytes;
    auto flushRaw = [&]() {
        if (!rawBytes.empty()) {
            out += Utf8ToWide(rawBytes);
            rawBytes.clear();
        }
    };
    while (pos < s.size()) {
        char c = s[pos++];
        if (c == '"') {
            flushRaw();
            return true;
        }
        if (c == '\\') {
            if (pos >= s.size()) return false;
            char esc = s[pos++];
            switch (esc) {
                case '"': rawBytes.push_back('"'); break;
                case '\\': rawBytes.push_back('\\'); break;
                case '/': rawBytes.push_back('/'); break;
                case 'b': rawBytes.push_back('\b'); break;
                case 'f': rawBytes.push_back('\f'); break;
                case 'n': rawBytes.push_back('\n'); break;
                case 'r': rawBytes.push_back('\r'); break;
                case 't': rawBytes.push_back('\t'); break;
                case 'u': {
                    uint32_t code = 0;
                    if (!ParseHex4(s, pos, code)) return false;
                    pos += 4;
                    flushRaw();
                    out.push_back(static_cast<wchar_t>(code));
                    break;
                }
                default: rawBytes.push_back(esc); break;
            }
        } else {
            rawBytes.push_back(c);
        }
    }
    return false;
}

bool SkipJsonValue(const std::string& s, size_t& pos) {
    pos = SkipWs(s, pos);
    if (pos >= s.size()) return false;
    char c = s[pos];
    if (c == '"') {
        std::wstring dummy;
        return ParseJsonString(s, pos, dummy);
    }
    if (c == '{' || c == '[') {
        char openCh = c;
        char closeCh = (c == '{') ? '}' : ']';
        int depth = 1;
        ++pos;
        while (pos < s.size() && depth > 0) {
            char k = s[pos];
            if (k == '"') {
                std::wstring dummy;
                if (!ParseJsonString(s, pos, dummy)) return false;
            } else if (k == openCh) {
                ++depth;
                ++pos;
            } else if (k == closeCh) {
                --depth;
                ++pos;
            } else {
                ++pos;
            }
        }
        return depth == 0;
    }
    while (pos < s.size()) {
        char k = s[pos];
        if (k == ',' || k == '}' || k == ']' || k == ' ' || k == '\t' || k == '\r' || k == '\n') break;
        ++pos;
    }
    return true;
}

struct JsonValueSpan {
    size_t start = 0;
    size_t end = 0;
    std::string raw;
};

bool ScanTopLevelObject(const std::string& json, std::map<std::string, JsonValueSpan>& spans, size_t& outObjOpen, size_t& outObjClose) {
    spans.clear();
    outObjOpen = std::string::npos;
    outObjClose = std::string::npos;
    size_t i = SkipWs(json, 0);
    if (i >= json.size() || json[i] != '{') return false;
    outObjOpen = i;
    ++i;
    while (true) {
        i = SkipWs(json, i);
        if (i >= json.size()) return false;
        if (json[i] == '}') {
            outObjClose = i;
            return true;
        }
        if (json[i] == ',') {
            ++i;
            continue;
        }
        std::wstring wKey;
        if (!ParseJsonString(json, i, wKey)) return false;
        std::string key = WideToUtf8(wKey);
        i = SkipWs(json, i);
        if (i >= json.size() || json[i] != ':') return false;
        ++i;
        i = SkipWs(json, i);
        size_t valStart = i;
        if (!SkipJsonValue(json, i)) return false;
        size_t valEnd = i;
        spans[key] = JsonValueSpan{ valStart, valEnd, json.substr(valStart, valEnd - valStart) };
    }
}

std::string EncodeJsonString(const std::wstring& ws) {
    std::string utf8 = WideToUtf8(ws);
    std::string out = "\"";
    for (unsigned char c : utf8) {
        switch (c) {
            case '"': out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\b': out += "\\b"; break;
            case '\f': out += "\\f"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:
                if (c < 0x20) {
                    char buf[8];
                    std::snprintf(buf, sizeof(buf), "\\u%04x", static_cast<unsigned int>(c));
                    out += buf;
                } else {
                    out.push_back(static_cast<char>(c));
                }
                break;
        }
    }
    out += "\"";
    return out;
}

std::string EncodeJsonStringArray(const std::vector<std::wstring>& vec) {
    std::string out = "[";
    for (size_t i = 0; i < vec.size(); ++i) {
        if (i > 0) out += ",";
        out += EncodeJsonString(vec[i]);
    }
    out += "]";
    return out;
}

bool TryGetStringField(const std::map<std::string, JsonValueSpan>& spans, const char* key, std::wstring& out) {
    auto it = spans.find(key);
    if (it == spans.end()) return false;
    const std::string& raw = it->second.raw;
    if (raw == "null") { out.clear(); return true; }
    size_t p = 0;
    return ParseJsonString(raw, p, out);
}

bool TryGetIntField(const std::map<std::string, JsonValueSpan>& spans, const char* key, int& out) {
    auto it = spans.find(key);
    if (it == spans.end()) return false;
    try {
        out = std::stoi(it->second.raw);
        return true;
    } catch (...) {
        return false;
    }
}

bool TryGetBoolField(const std::map<std::string, JsonValueSpan>& spans, const char* key, bool& out) {
    auto it = spans.find(key);
    if (it == spans.end()) return false;
    if (it->second.raw == "true") { out = true; return true; }
    if (it->second.raw == "false") { out = false; return true; }
    return false;
}

bool TryGetStringArrayField(const std::map<std::string, JsonValueSpan>& spans, const char* key, std::vector<std::wstring>& out) {
    auto it = spans.find(key);
    if (it == spans.end()) return false;
    const std::string& raw = it->second.raw;
    out.clear();
    if (raw == "null") return true;
    size_t i = SkipWs(raw, 0);
    if (i >= raw.size() || raw[i] != '[') return false;
    ++i;
    while (true) {
        i = SkipWs(raw, i);
        if (i >= raw.size()) return false;
        if (raw[i] == ']') return true;
        if (raw[i] == ',') { ++i; continue; }
        std::wstring item;
        if (!ParseJsonString(raw, i, item)) return false;
        out.push_back(item);
    }
}

} // namespace

bool CompanionState::IsSyncConfigured() const {
    if (syncMode == L"webdav") return !webDavUrl.empty();
    return syncMode != L"local" && !syncDir.empty();
}

std::wstring GetSelfExePath() {
    wchar_t buf[MAX_PATH * 4]{};
    DWORD n = GetModuleFileNameW(nullptr, buf, ARRAYSIZE(buf));
    if (n == 0 || n >= ARRAYSIZE(buf)) return L"";
    return std::wstring(buf, n);
}

std::wstring GetExeDir() {
    std::wstring self = GetSelfExePath();
    size_t pos = self.find_last_of(L"\\/");
    return (pos == std::wstring::npos) ? L"." : self.substr(0, pos);
}

std::wstring GetDefaultStatePath() {
    return GetExeDir() + L"\\state.json";
}

std::wstring SanitizeCompanionMode(const std::wstring& raw) {
    std::wstring m = TrimLower(raw);
    if (m == L"pet") return L"pet";
    if (m == L"off") return L"off";
    return L"tray";
}

std::wstring SanitizePetSkin(const std::wstring& raw) {
    std::wstring s = TrimLower(raw);
    return (s == L"3b") ? L"3b" : L"3a";
}

std::wstring SanitizePetCostume(const std::wstring& raw) {
    std::wstring c = TrimLower(raw);
    for (int i = 0; i < kPetCostumeCount; ++i) {
        if (c == kPetCostumeTable[i].key) return c;
    }
    return L"auto";
}

std::wstring SanitizePetIdleFreq(const std::wstring& raw) {
    std::wstring f = TrimLower(raw);
    for (int i = 0; i < kPetIdleFreqCount; ++i) {
        if (f == kPetIdleFreqTable[i].key) return f;
    }
    return L"normal";
}

std::wstring SanitizePetTypingSyncMode(const std::wstring& raw) {
    std::wstring m = TrimLower(raw);
    return (m == L"candidate_only") ? L"candidate_only" : L"raw_input";
}

int SanitizePetSizePx(int raw) {
    if (raw <= 0) return 108;
    if (raw < 72) return 72;
    if (raw > 144) return 144;
    return raw;
}

std::wstring SanitizeUiThemeMode(const std::wstring& raw) {
    std::wstring m = TrimLower(raw);
    if (m == L"light") return L"light";
    if (m == L"dark") return L"dark";
    return L"auto";
}

std::wstring SanitizeThemePreset(const std::wstring& raw) {
    std::wstring p = TrimLower(raw);
    if (p == L"apple_sequoia" || p == L"apple_glass" || p == L"apple_graphite" ||
        p == L"warm_stone" || p == L"peach_blossom" || p == L"lilac_mist" || p == L"wechat") {
        return p;
    }
    return L"wechat";
}

std::vector<std::wstring> NormalizeRecentSymbols(const std::vector<std::wstring>& raw) {
    static const wchar_t* kDefaults[] = { L"—", L"…", L"✓", L"→", L"¥", L"°" };
    std::vector<std::wstring> out;
    auto pushUnique = [&](const std::wstring& sym) {
        if (sym.empty() || out.size() >= 6) return;
        for (const auto& existing : out) {
            if (existing == sym) return;
        }
        out.push_back(sym);
    };
    for (const auto& s : raw) pushUnique(s);
    for (const wchar_t* d : kDefaults) pushUnique(d);
    return out;
}

CompanionState LoadCompanionState(const std::wstring& statePath, bool* outLoaded) {
    if (outLoaded) *outLoaded = false;
    CompanionState st;
    st.recentSymbols = NormalizeRecentSymbols({});
    if (statePath.empty()) return st;

    ScopedStateIoMutex ioLock;
    std::string utf8;
    std::map<std::string, JsonValueSpan> spans;
    auto tryParseFile = [&](const std::wstring& p) -> bool {
        std::string buf;
        for (int attempt = 0; attempt < 3; ++attempt) {
            if (ReadFileUtf8(p, buf) && !buf.empty()) {
                std::map<std::string, JsonValueSpan> s;
                size_t oOpen = 0, oClose = 0;
                if (ScanTopLevelObject(buf, s, oOpen, oClose)) {
                    utf8 = std::move(buf);
                    spans = std::move(s);
                    return true;
                }
            }
            if (attempt < 2) Sleep(25);
        }
        return false;
    };

    if (!tryParseFile(statePath)) {
        if (!tryParseFile(statePath + L".bak")) {
            return st;
        }
    }

    if (outLoaded) *outLoaded = true;
    std::wstring tmpW;
    if (TryGetStringField(spans, "CompanionMode", tmpW)) st.companionMode = SanitizeCompanionMode(tmpW);
    if (TryGetStringField(spans, "PetSkin", tmpW)) st.petSkin = SanitizePetSkin(tmpW);
    if (TryGetStringField(spans, "PetCostume", tmpW)) st.petCostume = SanitizePetCostume(tmpW);
    if (TryGetStringField(spans, "PetIdleFreq", tmpW)) st.petIdleFreq = SanitizePetIdleFreq(tmpW);
    TryGetBoolField(spans, "PetFestivalEggEnabled", st.petFestivalEggEnabled);
    TryGetBoolField(spans, "PetGestureHintShown", st.petGestureHintShown);
    TryGetIntField(spans, "PetPosX", st.petPosX);
    TryGetIntField(spans, "PetPosY", st.petPosY);
    if (TryGetIntField(spans, "PetSizePx", st.petSizePx)) {
        st.petSizePx = SanitizePetSizePx(st.petSizePx);
    }
    TryGetBoolField(spans, "PetEdgeDock", st.petEdgeDock);
    TryGetBoolField(spans, "PetSyncSkinColor", st.petSyncSkinColor);
    TryGetBoolField(spans, "CompanionAutoStart", st.companionAutoStart);
    if (TryGetStringField(spans, "UiThemeMode", tmpW)) st.uiThemeMode = SanitizeUiThemeMode(tmpW);
    if (TryGetStringField(spans, "ThemePreset", tmpW)) st.themePreset = SanitizeThemePreset(tmpW);
    if (TryGetStringField(spans, "HotkeyCompanionPopover", tmpW)) st.hotkeyCompanionPopover = tmpW;
    if (TryGetStringField(spans, "HotkeyTraditionalize", tmpW)) st.hotkeyTraditionalize = tmpW;
    if (TryGetStringField(spans, "HotkeyAsciiPunct", tmpW)) st.hotkeyAsciiPunct = tmpW;
    TryGetBoolField(spans, "PetUpdateNotifyEnabled", st.petUpdateNotifyEnabled);
    if (TryGetStringField(spans, "PetTypingSyncMode", tmpW)) st.petTypingSyncMode = SanitizePetTypingSyncMode(tmpW);
    TryGetBoolField(spans, "PetTypingShowChars", st.petTypingShowChars);
    if (TryGetStringField(spans, "PendingSuiteUpdateVersion", tmpW)) st.pendingSuiteUpdateVersion = tmpW;
    if (TryGetStringField(spans, "PendingWeaselUpdateVersion", tmpW)) st.pendingWeaselUpdateVersion = tmpW;
    if (TryGetStringField(spans, "DismissedSuiteUpdateVersion", tmpW)) st.dismissedSuiteUpdateVersion = tmpW;
    if (TryGetStringField(spans, "DismissedWeaselUpdateVersion", tmpW)) st.dismissedWeaselUpdateVersion = tmpW;
    if (TryGetStringField(spans, "LastQuietUpdateCheckUtc", tmpW)) st.lastQuietUpdateCheckUtc = tmpW;
    std::vector<std::wstring> rec;
    if (TryGetStringArrayField(spans, "RecentSymbols", rec)) {
        st.recentSymbols = NormalizeRecentSymbols(rec);
    }

    if (TryGetStringField(spans, "RootDir", tmpW)) st.rootDir = tmpW;
    if (TryGetStringField(spans, "WeaselDir", tmpW)) st.weaselDir = tmpW;
    if (TryGetStringField(spans, "SyncMode", tmpW)) st.syncMode = TrimLower(tmpW);
    if (TryGetStringField(spans, "SyncDir", tmpW)) st.syncDir = tmpW;
    if (TryGetStringField(spans, "WebDavUrl", tmpW)) st.webDavUrl = tmpW;
    if (st.syncMode.empty()) st.syncMode = st.syncDir.empty() ? L"local" : L"folder";

    return st;
}

std::string PatchJsonObjectFieldsUtf8(const std::string& origUtf8, const CompanionState& state) {
    std::string base = origUtf8;
    std::map<std::string, JsonValueSpan> spans;
    size_t objOpen = 0, objClose = 0;
    if (base.empty() || !ScanTopLevelObject(base, spans, objOpen, objClose)) {
        base = "{}";
        ScanTopLevelObject(base, spans, objOpen, objClose);
    }

    std::vector<std::pair<std::string, std::string>> updates = {
        { "CompanionMode", EncodeJsonString(SanitizeCompanionMode(state.companionMode)) },
        { "PetSkin", EncodeJsonString(SanitizePetSkin(state.petSkin)) },
        { "PetCostume", EncodeJsonString(SanitizePetCostume(state.petCostume)) },
        { "PetIdleFreq", EncodeJsonString(SanitizePetIdleFreq(state.petIdleFreq)) },
        { "PetTypingSyncMode", EncodeJsonString(SanitizePetTypingSyncMode(state.petTypingSyncMode)) },
        { "PetTypingShowChars", state.petTypingShowChars ? "true" : "false" },
        { "PetFestivalEggEnabled", state.petFestivalEggEnabled ? "true" : "false" },
        { "PetGestureHintShown", state.petGestureHintShown ? "true" : "false" },
        { "PetPosX", std::to_string(state.petPosX) },
        { "PetPosY", std::to_string(state.petPosY) },
        { "PetSizePx", std::to_string(SanitizePetSizePx(state.petSizePx)) },
        { "PetEdgeDock", state.petEdgeDock ? "true" : "false" },
        { "PetSyncSkinColor", state.petSyncSkinColor ? "true" : "false" },
        { "CompanionAutoStart", state.companionAutoStart ? "true" : "false" },
        { "DismissedSuiteUpdateVersion", EncodeJsonString(state.dismissedSuiteUpdateVersion) },
        { "DismissedWeaselUpdateVersion", EncodeJsonString(state.dismissedWeaselUpdateVersion) },
        { "RecentSymbols", EncodeJsonStringArray(NormalizeRecentSymbols(state.recentSymbols)) }
    };

    struct Edit {
        size_t s;
        size_t e;
        std::string rep;
    };
    std::vector<Edit> edits;
    std::vector<std::pair<std::string, std::string>> missing;

    for (const auto& kv : updates) {
        auto it = spans.find(kv.first);
        if (it != spans.end()) {
            edits.push_back(Edit{ it->second.start, it->second.end, kv.second });
        } else {
            missing.push_back(kv);
        }
    }

    std::sort(edits.begin(), edits.end(), [](const Edit& a, const Edit& b) {
        return a.s > b.s;
    });

    std::string patched = base;
    for (const auto& ed : edits) {
        patched.replace(ed.s, ed.e - ed.s, ed.rep);
    }

    if (!missing.empty()) {
        std::map<std::string, JsonValueSpan> postSpans;
        size_t pOpen = 0, pClose = 0;
        if (ScanTopLevelObject(patched, postSpans, pOpen, pClose)) {
            bool hasAny = !postSpans.empty();
            std::string insertTxt;
            for (size_t k = 0; k < missing.size(); ++k) {
                if (hasAny || k > 0) insertTxt += ",";
                insertTxt += "\"" + missing[k].first + "\":" + missing[k].second;
            }
            patched.insert(pClose, insertTxt);
        }
    }
    return patched;
}

bool SaveCompanionFields(const std::wstring& statePath, const CompanionState& state) {
    if (statePath.empty()) return false;
    ScopedStateIoMutex ioLock;

    std::string orig;
    bool fileExists = (GetFileAttributesW(statePath.c_str()) != INVALID_FILE_ATTRIBUTES);
    bool readOk = false;
    for (int attempt = 0; attempt < 3; ++attempt) {
        if (ReadFileUtf8(statePath, orig) && !orig.empty()) {
            std::map<std::string, JsonValueSpan> spans;
            size_t oOpen = 0, oClose = 0;
            if (ScanTopLevelObject(orig, spans, oOpen, oClose)) {
                readOk = true;
                break;
            }
        }
        if (attempt < 2) Sleep(40);
    }
    if (fileExists && !readOk) {
        return false; // Refuse to overwrite existing unreadable or corrupt state.json
    }
    std::string updated = PatchJsonObjectFieldsUtf8(readOk ? orig : "{}", state);
    return WriteFileAtomicUtf8(statePath, updated);
}

bool IsNamedMutexRunning(const wchar_t* mutexName) {
    if (!mutexName) return false;
    HANDLE h = OpenMutexW(SYNCHRONIZE, FALSE, mutexName);
    if (h) {
        CloseHandle(h);
        return true;
    }
    return GetLastError() == ERROR_ACCESS_DENIED;
}

void SignalNamedEvent(const wchar_t* eventName) {
    if (!eventName) return;
    HANDLE h = OpenEventW(EVENT_MODIFY_STATE, FALSE, eventName);
    if (h) {
        SetEvent(h);
        CloseHandle(h);
    }
}

void OpenOrFocusManager(const std::wstring& exeDir) {
    if (IsNamedMutexRunning(kManagerGuiMutexName)) {
        SignalNamedEvent(kManagerShowEvent);
        return;
    }
    std::wstring mgrExe = exeDir + L"\\RimeManager.exe";
    if (GetFileAttributesW(mgrExe.c_str()) != INVALID_FILE_ATTRIBUTES) {
        ShellExecuteW(nullptr, L"open", mgrExe.c_str(), nullptr, exeDir.c_str(), SW_SHOWNORMAL);
    }
}

void OpenManagerCheckUpdate(const std::wstring& exeDir) {
    if (IsNamedMutexRunning(kManagerGuiMutexName)) {
        SignalNamedEvent(kManagerCheckUpdateEvent);
        return;
    }
    std::wstring mgrExe = exeDir + L"\\RimeManager.exe";
    if (GetFileAttributesW(mgrExe.c_str()) != INVALID_FILE_ATTRIBUTES) {
        ShellExecuteW(nullptr, L"open", mgrExe.c_str(), L"--check-update", exeDir.c_str(), SW_SHOWNORMAL);
    }
}

void LaunchSilentUpdateCheckAsync(const std::wstring& exeDir) {
    std::wstring mgrExe = exeDir + L"\\RimeManager.exe";
    DWORD attr = GetFileAttributesW(mgrExe.c_str());
    if (attr == INVALID_FILE_ATTRIBUTES || (attr & FILE_ATTRIBUTE_DIRECTORY) != 0) return;

    std::wstring cmdLine = L"\"" + mgrExe + L"\" --check-update-silent";
    std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
    cmdBuf.push_back(L'\0');

    STARTUPINFOW si{};
    si.cb = sizeof(si);
    si.dwFlags = STARTF_USESHOWWINDOW;
    si.wShowWindow = SW_HIDE;
    PROCESS_INFORMATION pi{};
    if (CreateProcessW(
            mgrExe.c_str(),
            cmdBuf.data(),
            nullptr,
            nullptr,
            FALSE,
            CREATE_NO_WINDOW | BELOW_NORMAL_PRIORITY_CLASS,
            nullptr,
            exeDir.c_str(),
            &si,
            &pi)) {
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
    }
}

namespace {

std::vector<int> SplitVersionParts(const std::wstring& v) {
    std::vector<int> parts;
    size_t i = 0;
    while (i < v.size() && (v[i] == L'v' || v[i] == L'V' || v[i] == L' ')) ++i;
    while (i < v.size()) {
        int val = 0;
        bool hasDigit = false;
        while (i < v.size() && v[i] >= L'0' && v[i] <= L'9') {
            hasDigit = true;
            if (val < 1000000) val = val * 10 + (v[i] - L'0');
            ++i;
        }
        parts.push_back(hasDigit ? val : 0);
        while (i < v.size() && v[i] != L'.') ++i;
        if (i < v.size() && v[i] == L'.') ++i;
    }
    return parts;
}

std::wstring StripLeadingV(const std::wstring& v) {
    size_t i = 0;
    while (i < v.size() && (v[i] == L'v' || v[i] == L'V' || v[i] == L' ')) ++i;
    return v.substr(i);
}

UINT TokenToVk(const std::wstring& tok, std::wstring& outCleanName) {
    std::wstring low = TrimLower(tok);
    if (low.empty()) return 0;
    if (low.size() == 1) {
        wchar_t c = low[0];
        if (c >= L'a' && c <= L'z') {
            outCleanName = std::wstring(1, static_cast<wchar_t>(c - L'a' + L'A'));
            return static_cast<UINT>(outCleanName[0]);
        }
        if (c >= L'0' && c <= L'9') {
            outCleanName = std::wstring(1, c);
            return static_cast<UINT>(c);
        }
        return 0;
    }
    if (low[0] == L'f' && low.size() <= 3) {
        int fn = 0;
        bool ok = true;
        for (size_t k = 1; k < low.size(); ++k) {
            if (low[k] < L'0' || low[k] > L'9') { ok = false; break; }
            fn = fn * 10 + (low[k] - L'0');
        }
        if (ok && fn >= 1 && fn <= 12) {
            outCleanName = L"F" + std::to_wstring(fn);
            return static_cast<UINT>(VK_F1 + (fn - 1));
        }
    }
    if (low == L"delete" || low == L"del")          { outCleanName = L"Delete";    return VK_DELETE; }
    if (low == L"backspace" || low == L"bs")        { outCleanName = L"Backspace"; return VK_BACK; }
    if (low == L"insert" || low == L"ins")          { outCleanName = L"Insert";    return VK_INSERT; }
    if (low == L"home")                             { outCleanName = L"Home";      return VK_HOME; }
    if (low == L"end")                              { outCleanName = L"End";       return VK_END; }
    if (low == L"page_up" || low == L"prior" || low == L"pgup") { outCleanName = L"PageUp";   return VK_PRIOR; }
    if (low == L"page_down" || low == L"next" || low == L"pgdn") { outCleanName = L"PageDown"; return VK_NEXT; }
    if (low == L"tab")                              { outCleanName = L"Tab";       return VK_TAB; }
    if (low == L"space")                            { outCleanName = L"Space";     return VK_SPACE; }
    if (low == L"grave")                            { outCleanName = L"`";         return VK_OEM_3; }
    if (low == L"minus")                            { outCleanName = L"-";         return VK_OEM_MINUS; }
    if (low == L"equal")                            { outCleanName = L"=";         return VK_OEM_PLUS; }
    if (low == L"bracketleft")                      { outCleanName = L"[";         return VK_OEM_4; }
    if (low == L"bracketright")                     { outCleanName = L"]";         return VK_OEM_6; }
    if (low == L"backslash")                        { outCleanName = L"\\";        return VK_OEM_5; }
    if (low == L"semicolon")                        { outCleanName = L";";         return VK_OEM_1; }
    if (low == L"apostrophe")                       { outCleanName = L"'";         return VK_OEM_7; }
    if (low == L"comma")                            { outCleanName = L",";         return VK_OEM_COMMA; }
    if (low == L"period")                           { outCleanName = L".";         return VK_OEM_PERIOD; }
    if (low == L"slash")                            { outCleanName = L"/";         return VK_OEM_2; }
    return 0;
}

} // namespace

int CompareVersionStrings(const std::wstring& a, const std::wstring& b) {
    if (a.empty() && b.empty()) return 0;
    if (b.empty()) return 1;
    if (a.empty()) return -1;
    std::vector<int> pa = SplitVersionParts(a);
    std::vector<int> pb = SplitVersionParts(b);
    size_t n = std::max(pa.size(), pb.size());
    for (size_t i = 0; i < n; ++i) {
        int va = (i < pa.size()) ? pa[i] : 0;
        int vb = (i < pb.size()) ? pb[i] : 0;
        if (va != vb) return (va > vb) ? 1 : -1;
    }
    return 0;
}

bool CompanionState::HasActiveSuiteUpdate() const {
    if (!petUpdateNotifyEnabled || pendingSuiteUpdateVersion.empty()) return false;
    return CompareVersionStrings(pendingSuiteUpdateVersion, dismissedSuiteUpdateVersion) > 0;
}

bool CompanionState::HasActiveWeaselUpdate() const {
    if (!petUpdateNotifyEnabled || pendingWeaselUpdateVersion.empty()) return false;
    return CompareVersionStrings(pendingWeaselUpdateVersion, dismissedWeaselUpdateVersion) > 0;
}

bool CompanionState::HasActiveUpdateNotice() const {
    return HasActiveSuiteUpdate() || HasActiveWeaselUpdate();
}

std::wstring CompanionState::BuildUpdateKey() const {
    if (!HasActiveUpdateNotice()) return L"";
    std::wstring s = HasActiveSuiteUpdate() ? StripLeadingV(pendingSuiteUpdateVersion) : L"";
    std::wstring w = HasActiveWeaselUpdate() ? StripLeadingV(pendingWeaselUpdateVersion) : L"";
    return s + L"|" + w;
}

std::wstring CompanionState::BuildUpdateShortText() const {
    bool hs = HasActiveSuiteUpdate();
    bool hw = HasActiveWeaselUpdate();
    if (hs && hw) return L"发现双端新版";
    if (hs) return L"松韵 v" + StripLeadingV(pendingSuiteUpdateVersion);
    if (hw) return L"小狼毫 " + StripLeadingV(pendingWeaselUpdateVersion);
    return L"";
}

std::wstring CompanionState::BuildUpdateBannerText() const {
    bool hs = HasActiveSuiteUpdate();
    bool hw = HasActiveWeaselUpdate();
    if (hs && hw) {
        return L"发现松韵 v" + StripLeadingV(pendingSuiteUpdateVersion) + L" 与小狼毫 " + StripLeadingV(pendingWeaselUpdateVersion);
    }
    if (hs) return L"发现松韵新版本 v" + StripLeadingV(pendingSuiteUpdateVersion);
    if (hw) return L"发现小狼毫新版本 " + StripLeadingV(pendingWeaselUpdateVersion);
    return L"";
}

std::wstring CompanionState::BuildUpdateMenuText() const {
    bool hs = HasActiveSuiteUpdate();
    bool hw = HasActiveWeaselUpdate();
    if (hs && hw) return L"发现双端新版 · 点击查看更新";
    if (hs) return L"发现松韵 v" + StripLeadingV(pendingSuiteUpdateVersion) + L" · 立即升级";
    if (hw) return L"发现小狼毫 " + StripLeadingV(pendingWeaselUpdateVersion) + L" · 点击更新";
    return L"";
}

bool ParseCanonicalHotkey(const std::wstring& canonical, UINT& outMods, UINT& outVk) {
    outMods = 0;
    outVk = 0;
    std::wstring clean = TrimLower(canonical);
    if (clean.empty()) return false;

    bool hasCtrl = false, hasAlt = false, hasShift = false;
    std::wstring baseTok;
    size_t start = 0;
    while (start < clean.size()) {
        size_t plus = clean.find(L'+', start);
        std::wstring part = (plus == std::wstring::npos) ? clean.substr(start) : clean.substr(start, plus - start);
        part = TrimLower(part);
        if (!part.empty()) {
            if (part == L"control" || part == L"ctrl" || part == L"control_l" || part == L"control_r") {
                hasCtrl = true;
            } else if (part == L"alt" || part == L"meta" || part == L"alt_l" || part == L"alt_r") {
                hasAlt = true;
            } else if (part == L"shift" || part == L"shift_l" || part == L"shift_r") {
                hasShift = true;
            } else {
                if (!baseTok.empty()) return false;
                baseTok = part;
            }
        }
        if (plus == std::wstring::npos) break;
        start = plus + 1;
    }

    std::wstring cleanKey;
    UINT vk = TokenToVk(baseTok, cleanKey);
    if (vk == 0) return false;
    if (hasCtrl)  outMods |= MOD_CONTROL;
    if (hasAlt)   outMods |= MOD_ALT;
    if (hasShift) outMods |= MOD_SHIFT;
    outVk = vk;
    return true;
}

std::wstring FormatHotkeyDisplay(const std::wstring& canonical) {
    UINT mods = 0, vk = 0;
    if (!ParseCanonicalHotkey(canonical, mods, vk)) return L"";
    std::wstring clean = TrimLower(canonical);
    std::wstring baseTok;
    size_t lastPlus = clean.rfind(L'+');
    baseTok = (lastPlus == std::wstring::npos) ? clean : clean.substr(lastPlus + 1);
    std::wstring baseDisp;
    if (TokenToVk(baseTok, baseDisp) == 0 || baseDisp.empty()) return L"";

    std::wstring out;
    if ((mods & MOD_CONTROL) != 0) out += L"Ctrl+";
    if ((mods & MOD_ALT) != 0)     out += L"Alt+";
    if ((mods & MOD_SHIFT) != 0)   out += L"Shift+";
    out += baseDisp;
    return out;
}

bool IsQuietUpdateCheckDue(const std::wstring& lastCheckUtc, ULONGLONG minIntervalHours) {
    if (lastCheckUtc.empty()) return true;
    int yr = 0, mo = 0, dy = 0, hr = 0, mn = 0, sc = 0;
    if (swscanf_s(lastCheckUtc.c_str(), L"%d-%d-%dT%d:%d:%d", &yr, &mo, &dy, &hr, &mn, &sc) != 6) {
        return true;
    }
    if (yr < 2020 || mo < 1 || mo > 12 || dy < 1 || dy > 31 || hr < 0 || hr > 23 || mn < 0 || mn > 59 || sc < 0 || sc > 59) {
        return true;
    }
    SYSTEMTIME stLast{};
    stLast.wYear = static_cast<WORD>(yr);
    stLast.wMonth = static_cast<WORD>(mo);
    stLast.wDay = static_cast<WORD>(dy);
    stLast.wHour = static_cast<WORD>(hr);
    stLast.wMinute = static_cast<WORD>(mn);
    stLast.wSecond = static_cast<WORD>(sc);
    FILETIME ftLast{};
    if (!SystemTimeToFileTime(&stLast, &ftLast)) return true;

    FILETIME ftNow{};
    GetSystemTimeAsFileTime(&ftNow);
    ULARGE_INTEGER uLast{}, uNow{};
    uLast.LowPart = ftLast.dwLowDateTime;
    uLast.HighPart = ftLast.dwHighDateTime;
    uNow.LowPart = ftNow.dwLowDateTime;
    uNow.HighPart = ftNow.dwHighDateTime;

    constexpr ULONGLONG kTicksPerHour = 3600ULL * 10000000ULL;
    if (uLast.QuadPart > uNow.QuadPart) {
        return (uLast.QuadPart - uNow.QuadPart) >= kTicksPerHour;
    }
    return (uNow.QuadPart - uLast.QuadPart) >= (minIntervalHours * kTicksPerHour);
}

namespace {

bool FileExists(const std::wstring& p) {
    DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

std::wstring ScanWeaselUnderRoot(const std::wstring& root) {
    if (root.empty()) return L"";
    std::wstring direct = root + L"\\Weasel";
    if (FileExists(direct + L"\\WeaselDeployer.exe")) return direct;
    std::wstring pattern = direct + L"\\weasel-*";
    WIN32_FIND_DATAW fd{};
    HANDLE hFind = FindFirstFileW(pattern.c_str(), &fd);
    std::wstring best;
    if (hFind != INVALID_HANDLE_VALUE) {
        do {
            if ((fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0) {
                std::wstring cand = direct + L"\\" + fd.cFileName;
                if (FileExists(cand + L"\\WeaselDeployer.exe")) {
                    best = cand;
                }
            }
        } while (FindNextFileW(hFind, &fd));
        FindClose(hFind);
    }
    return best;
}

} // namespace

std::wstring ResolveWeaselDirFallback(const std::wstring& weaselDir, const std::wstring& rootDir) {
    if (!weaselDir.empty() && FileExists(weaselDir + L"\\WeaselDeployer.exe")) {
        return weaselDir;
    }
    std::wstring found = ScanWeaselUnderRoot(rootDir);
    if (!found.empty()) return found;
    found = ScanWeaselUnderRoot(L"D:\\Program Files\\Rime");
    if (!found.empty()) return found;
    found = ScanWeaselUnderRoot(L"C:\\Program Files\\Rime");
    if (!found.empty()) return found;
    return weaselDir;
}

void LaunchWeaselDeployAsync(const CompanionState& state) {
    std::wstring weaselDir = ResolveWeaselDirFallback(state.weaselDir, state.rootDir);
    if (weaselDir.empty()) return;
    std::wstring deployer = weaselDir + L"\\WeaselDeployer.exe";
    if (!FileExists(deployer)) return;
    ShellExecuteW(nullptr, L"open", deployer.c_str(), L"/deploy", weaselDir.c_str(), SW_HIDE);
}

void TriggerQuickSyncOrOpenManager(const CompanionState& state, const std::wstring& exeDir) {
    if (!state.IsSyncConfigured()) {
        OpenOrFocusManager(exeDir);
        return;
    }
    std::wstring mgrExe = exeDir + L"\\RimeManager.exe";
    if (FileExists(mgrExe)) {
        ShellExecuteW(nullptr, L"open", mgrExe.c_str(), L"--auto-sync", exeDir.c_str(), SW_HIDE);
    }
}

bool RunStateStoreSelfTest() {
    // 1. Surgical patch preservation check (preserve untouched keys & UTF-8 Chinese/WebDAV fields)
    const std::string sample =
        "{\"PackageVersion\":\"1.0.0\",\"ThemePreset\":\"peach_blossom\",\"WebDavPasswordEncrypted\":\"AQAA_SECRET\",\"CustomAsciiApps\":[\"code.exe\",\"wt.exe\"],\"CompanionMode\":\"tray\",\"PetSkin\":\"3a\",\"PetPosX\":100,\"PetPosY\":200,\"PetEdgeDock\":false,\"PetSyncSkinColor\":true,\"CompanionAutoStart\":true,\"RecentSymbols\":[\"—\",\"…\"]}";
    CompanionState st;
    st.companionMode = L"pet";
    st.petSkin = L"3b";
    st.petCostume = L"wizard";
    st.petIdleFreq = L"lively";
    st.petTypingSyncMode = L"candidate_only";
    st.petTypingShowChars = false;
    st.petFestivalEggEnabled = false;
    st.petGestureHintShown = true;
    st.petPosX = 1234;
    st.petPosY = 760;
    st.petSizePx = 132;
    st.petEdgeDock = true;
    st.petSyncSkinColor = false;
    st.companionAutoStart = false;
    st.recentSymbols = { L"★", L"—", L"…" };

    std::string patched = PatchJsonObjectFieldsUtf8(sample, st);
    if (patched.find("\"WebDavPasswordEncrypted\":\"AQAA_SECRET\"") == std::string::npos) return false;
    if (patched.find("\"ThemePreset\":\"peach_blossom\"") == std::string::npos) return false;
    if (patched.find("\"CustomAsciiApps\":[\"code.exe\",\"wt.exe\"]") == std::string::npos) return false;
    if (patched.find("\"PackageVersion\":\"1.0.0\"") == std::string::npos) return false;

    std::map<std::string, JsonValueSpan> spans;
    size_t o1 = 0, o2 = 0;
    if (!ScanTopLevelObject(patched, spans, o1, o2)) return false;
    std::wstring mW, sW, tW, cW, fW;
    int px = 0, py = 0;
    bool dock = false, syncCol = true, autoS = true, festEgg = true, hintShown = false;
    std::vector<std::wstring> rec;
    if (!TryGetStringField(spans, "CompanionMode", mW) || mW != L"pet") return false;
    if (!TryGetStringField(spans, "PetSkin", sW) || sW != L"3b") return false;
    if (!TryGetStringField(spans, "PetCostume", cW) || cW != L"wizard") return false;
    if (!TryGetStringField(spans, "PetIdleFreq", fW) || fW != L"lively") return false;
    std::wstring tsW;
    bool showChars = true;
    if (!TryGetStringField(spans, "PetTypingSyncMode", tsW) || tsW != L"candidate_only") return false;
    if (!TryGetBoolField(spans, "PetTypingShowChars", showChars) || showChars) return false;
    if (!TryGetBoolField(spans, "PetFestivalEggEnabled", festEgg) || festEgg) return false;
    if (!TryGetBoolField(spans, "PetGestureHintShown", hintShown) || !hintShown) return false;
    if (!TryGetStringField(spans, "ThemePreset", tW) || tW != L"peach_blossom") return false;
    if (!TryGetIntField(spans, "PetPosX", px) || px != 1234) return false;
    if (!TryGetIntField(spans, "PetPosY", py) || py != 760) return false;
    int pSz = 0;
    if (!TryGetIntField(spans, "PetSizePx", pSz) || pSz != 132) return false;
    if (SanitizePetSizePx(10) != 72 || SanitizePetSizePx(300) != 144 || SanitizePetSizePx(0) != 108) return false;
    if (!TryGetBoolField(spans, "PetEdgeDock", dock) || !dock) return false;
    if (!TryGetBoolField(spans, "PetSyncSkinColor", syncCol) || syncCol) return false;
    if (!TryGetBoolField(spans, "CompanionAutoStart", autoS) || autoS) return false;
    if (!TryGetStringArrayField(spans, "RecentSymbols", rec) || rec.size() < 3 || rec[0] != L"★") return false;

    // 2. Patch with missing keys + \uXXXX escape parsing + default PetSyncSkinColor=true when absent
    const std::string minimal = "{\"RootDir\":\"D:\\\\Rime\",\"UiThemeMode\":\"dark\"}";
    CompanionState st2;
    st2.companionMode = L"tray";
    st2.petSkin = L"3a";
    std::string patched2 = PatchJsonObjectFieldsUtf8(minimal, st2);
    if (patched2.find("\"RootDir\":\"D:\\\\Rime\"") == std::string::npos) return false;
    if (patched2.find("\"UiThemeMode\":\"dark\"") == std::string::npos) return false;
    if (patched2.find("\"CompanionMode\":\"tray\"") == std::string::npos) return false;
    if (patched2.find("\"PetSyncSkinColor\":true") == std::string::npos) return false;
    if (patched2.find("\"PetCostume\":\"auto\"") == std::string::npos) return false;
    if (patched2.find("\"PetIdleFreq\":\"normal\"") == std::string::npos) return false;
    if (patched2.find("\"PetTypingSyncMode\":\"raw_input\"") == std::string::npos) return false;
    if (patched2.find("\"PetTypingShowChars\":true") == std::string::npos) return false;
    if (SanitizePetTypingSyncMode(L"CANDIDATE_ONLY") != L"candidate_only" || SanitizePetTypingSyncMode(L"bad") != L"raw_input") return false;
    if (patched2.find("\"PetFestivalEggEnabled\":true") == std::string::npos) return false;
    if (patched2.find("\"PetGestureHintShown\":false") == std::string::npos) return false;
    if (SanitizePetCostume(L"REDHOOD") != L"redhood" || SanitizePetCostume(L"unknown") != L"auto") return false;
    if (SanitizePetIdleFreq(L"HYPER") != L"hyper" || SanitizePetIdleFreq(L"bad") != L"normal") return false;
    if (SanitizeThemePreset(L"invalid") != L"wechat" || SanitizeThemePreset(L"APPLE_GLASS") != L"apple_glass") return false;

    // 3. Hotkey codec + update notice dismissal/comparison checks
    UINT hkMods = 0, hkVk = 0;
    if (!ParseCanonicalHotkey(L"Control+Alt+r", hkMods, hkVk) || hkMods != (MOD_CONTROL | MOD_ALT) || hkVk != 'R') return false;
    if (!ParseCanonicalHotkey(L"Control+Shift+4", hkMods, hkVk) || hkMods != (MOD_CONTROL | MOD_SHIFT) || hkVk != '4') return false;
    if (ParseCanonicalHotkey(L"", hkMods, hkVk)) return false;
    if (FormatHotkeyDisplay(L"Control+Alt+r") != L"Ctrl+Alt+R") return false;
    if (FormatHotkeyDisplay(L"Control+grave") != L"Ctrl+`") return false;
    if (!FormatHotkeyDisplay(L"").empty()) return false;
    if (CompareVersionStrings(L"1.4.0", L"1.3.1") <= 0 || CompareVersionStrings(L"v1.4.0", L"1.4.0") != 0) return false;

    CompanionState upSt;
    upSt.petUpdateNotifyEnabled = true;
    upSt.pendingSuiteUpdateVersion = L"1.4.0";
    if (!upSt.HasActiveUpdateNotice() || !upSt.HasActiveSuiteUpdate()) return false;
    upSt.dismissedSuiteUpdateVersion = L"1.4.0";
    if (upSt.HasActiveUpdateNotice()) return false;
    upSt.pendingSuiteUpdateVersion = L"1.4.1";
    if (!upSt.HasActiveUpdateNotice()) return false;
    upSt.petUpdateNotifyEnabled = false;
    if (upSt.HasActiveUpdateNotice()) return false;
    upSt.petUpdateNotifyEnabled = true;
    std::string upPatched = PatchJsonObjectFieldsUtf8(minimal, upSt);
    if (upPatched.find("\"DismissedSuiteUpdateVersion\":\"1.4.0\"") == std::string::npos) return false;
    if (!IsQuietUpdateCheckDue(L"", 24) || !IsQuietUpdateCheckDue(L"2020-01-01T00:00:00Z", 24)) return false;

    return true;
}

} // namespace rime
