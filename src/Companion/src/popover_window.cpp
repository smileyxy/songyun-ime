#include "popover_window.h"
#include "product_identity.h"
#include <algorithm>
#include <cmath>
#include <cstring>
#include <objbase.h>
#include <shellapi.h>

namespace rime {

namespace {

constexpr wchar_t kPopoverClassName[] = L"RimeWeaselNativePopoverWnd";
constexpr UINT_PTR kTimerPopoverWatch = 201;
constexpr UINT kWmAsyncDeployDone = WM_APP + 21;
constexpr UINT kWmAsyncSyncDone   = WM_APP + 22;

const wchar_t* kCatNames[6] = { L"常用", L"数学", L"箭头", L"序号", L"括号", L"货币" };

const wchar_t* kCatSymbols[6][18] = {
    { L"—", L"…", L"·", L"、", L"※", L"✓", L"✕", L"★", L"☆", L"•", L"°", L"℃", L"‰", L"№", L"§", L"¶", L"©", L"®" },
    { L"±", L"×", L"÷", L"≈", L"≠", L"≤", L"≥", L"∞", L"√", L"∑", L"∏", L"∫", L"∆", L"π", L"α", L"β", L"λ", L"Ω" },
    { L"→", L"←", L"↑", L"↓", L"↔", L"↕", L"⇒", L"⇐", L"⇔", L"↗", L"↘", L"↙", L"↖", L"➜", L"➤", L"▶", L"◀", L"↩" },
    { L"①", L"②", L"③", L"④", L"⑤", L"⑥", L"⑦", L"⑧", L"⑨", L"⑩", L"⑴", L"⑵", L"⑶", L"㈠", L"㈡", L"㈢", L"Ⅰ", L"Ⅱ" },
    { L"「", L"」", L"『", L"』", L"【", L"】", L"《", L"》", L"〈", L"〉", L"〔", L"〕", L"（", L"）", L"“", L"”", L"‘", L"’" },
    { L"¥", L"￥", L"$", L"€", L"£", L"₩", L"₽", L"฿", L"¢", L"㎡", L"㎥", L"㎏", L"㎞", L"㎜", L"㎎", L"ℓ", L"℉", L"™" }
};

bool PtIn(const RECT& r, POINT pt) {
    return pt.x >= r.left && pt.x < r.right && pt.y >= r.top && pt.y < r.bottom;
}

D2D1_RECT_F ToRectF(const RECT& r) {
    return D2D1::RectF(
        static_cast<float>(r.left),
        static_cast<float>(r.top),
        static_cast<float>(r.right),
        static_cast<float>(r.bottom));
}

int RoundI(float v) {
    return static_cast<int>(std::floor(v + 0.5f));
}

bool IsKeyDownAsync(int vKey) {
    return (GetAsyncKeyState(vKey) & 0x8000) != 0;
}

bool SendUnicodeTextNative(const std::wstring& text) {
    if (text.empty()) return false;
    std::vector<INPUT> inputs;
    inputs.reserve(text.size() * 2);
    for (wchar_t ch : text) {
        INPUT down{};
        down.type = INPUT_KEYBOARD;
        down.ki.wScan = static_cast<WORD>(ch);
        down.ki.dwFlags = KEYEVENTF_UNICODE;
        inputs.push_back(down);

        INPUT up{};
        up.type = INPUT_KEYBOARD;
        up.ki.wScan = static_cast<WORD>(ch);
        up.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
        inputs.push_back(up);
    }
    UINT sent = SendInput(static_cast<UINT>(inputs.size()), inputs.data(), sizeof(INPUT));
    return sent == static_cast<UINT>(inputs.size());
}

bool SendHotkeyChordNative(UINT mods, UINT vk) {
    if (vk == 0) return false;
    std::vector<INPUT> inputs;
    inputs.reserve(8);
    bool hasCtrl  = (mods & MOD_CONTROL) != 0;
    bool hasAlt   = (mods & MOD_ALT) != 0;
    bool hasShift = (mods & MOD_SHIFT) != 0;
    auto pushKey = [&](WORD k, DWORD flags) {
        INPUT in{};
        in.type = INPUT_KEYBOARD;
        in.ki.wVk = k;
        in.ki.dwFlags = flags;
        inputs.push_back(in);
    };
    if (hasCtrl)  pushKey(VK_CONTROL, 0);
    if (hasAlt)   pushKey(VK_MENU, 0);
    if (hasShift) pushKey(VK_SHIFT, 0);
    pushKey(static_cast<WORD>(vk), 0);
    pushKey(static_cast<WORD>(vk), KEYEVENTF_KEYUP);
    if (hasShift) pushKey(VK_SHIFT, KEYEVENTF_KEYUP);
    if (hasAlt)   pushKey(VK_MENU, KEYEVENTF_KEYUP);
    if (hasCtrl)  pushKey(VK_CONTROL, KEYEVENTF_KEYUP);
    UINT sent = SendInput(static_cast<UINT>(inputs.size()), inputs.data(), sizeof(INPUT));
    return sent == static_cast<UINT>(inputs.size());
}

bool FileExistsPopover(const std::wstring& p) {
    DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

struct AsyncTaskParam {
    HWND targetHwnd;
    UINT doneMsg;
    std::wstring exePath;
    std::wstring args;
    std::wstring workDir;
};

bool RegisterPopoverClass() {
    static bool registered = false;
    if (registered) return true;
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = &PopoverWindow::WndProcStatic;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.lpszClassName = kPopoverClassName;
    registered = (RegisterClassExW(&wc) != 0 || GetLastError() == ERROR_CLASS_ALREADY_EXISTS);
    return registered;
}

void DrawVectorBrandMark(
    ID2D1DCRenderTarget* rt,
    ID2D1SolidColorBrush* br,
    ID2D1StrokeStyle* roundStroke,
    const D2D1_RECT_F& rect,
    const ThemeColors& theme)
{
    float w = rect.right - rect.left;
    float h = rect.bottom - rect.top;
    float sz = (std::min)(w, h);
    if (sz <= 4.0f || !rt || !br) return;

    float x0 = rect.left + (w - sz) * 0.5f;
    float y0 = rect.top + (h - sz) * 0.5f;
    float rad = sz * 0.25f;

    D2D1_RECT_F card = D2D1::RectF(x0 + 0.5f, y0 + 0.5f, x0 + sz - 0.5f, y0 + sz - 0.5f);
    D2D1_ROUNDED_RECT rr = D2D1::RoundedRect(card, rad, rad);

    D2D1_COLOR_F fillCol = theme.isDark
        ? D2D1::ColorF(0.965f, 0.976f, 0.969f, 1.0f)
        : D2D1::ColorF(1.0f, 1.0f, 1.0f, 1.0f);
    D2D1_COLOR_F borderCol = theme.isDark
        ? D2D1::ColorF(1.0f, 1.0f, 1.0f, 0.22f)
        : D2D1::ColorF(0.824f, 0.843f, 0.831f, 1.0f);

    br->SetColor(fillCol);
    rt->FillRoundedRectangle(rr, br);
    br->SetColor(borderCol);
    rt->DrawRoundedRectangle(rr, br, 1.0f);

    float strokeW = (std::max)(1.9f, sz * 0.125f);
    D2D1_COLOR_F pineDark = D2D1::ColorF(14.0f / 255.0f, 115.0f / 255.0f, 78.0f / 255.0f, 1.0f);
    D2D1_COLOR_F pineDot  = D2D1::ColorF(19.0f / 255.0f, 135.0f / 255.0f, 92.0f / 255.0f, 1.0f);

    br->SetColor(pineDark);
    rt->DrawLine(
        D2D1::Point2F(x0 + sz * 0.525f, y0 + sz * 0.305f),
        D2D1::Point2F(x0 + sz * 0.285f, y0 + sz * 0.715f),
        br, strokeW, roundStroke);
    rt->DrawLine(
        D2D1::Point2F(x0 + sz * 0.640f, y0 + sz * 0.480f),
        D2D1::Point2F(x0 + sz * 0.502f, y0 + sz * 0.715f),
        br, strokeW, roundStroke);

    float dotR = (std::max)(1.3f, sz * 0.080f);
    br->SetColor(pineDot);
    rt->FillEllipse(
        D2D1::Ellipse(D2D1::Point2F(x0 + sz * 0.718f, y0 + sz * 0.305f), dotR, dotR),
        br);
}

} // namespace

PopoverWindow::PopoverWindow(ID2D1Factory* d2d, IDWriteFactory* dwrite, SpriteBank& sprites, PopoverHostCallbacks callbacks)
    : _d2d(d2d), _dwrite(dwrite), _cb(std::move(callbacks)) {
    (void)sprites;
}

PopoverWindow::~PopoverWindow() {
    Hide();
    ReleaseTextFormats();
    ReleaseD2DSurface();
    if (_hwnd) {
        DestroyWindow(_hwnd);
        _hwnd = nullptr;
    }
}

LRESULT CALLBACK PopoverWindow::WndProcStatic(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    PopoverWindow* self = nullptr;
    if (msg == WM_NCCREATE) {
        auto cs = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = reinterpret_cast<PopoverWindow*>(cs->lpCreateParams);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        self->_hwnd = hwnd;
    } else {
        self = reinterpret_cast<PopoverWindow*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    }
    return self ? self->WndProc(msg, wParam, lParam) : DefWindowProcW(hwnd, msg, wParam, lParam);
}

bool PopoverWindow::EnsureWindowCreated(POINT anchorCenter) {
    if (_hwnd) return true;
    if (!RegisterPopoverClass()) return false;

    _dpi = GetPointDpiSafe(anchorCenter);
    float s = ScaleFromDpi(_dpi);
    bool hasUpd = _state.HasActiveUpdateNotice();
    _winW = RoundI(324.0f * s);
    _winH = RoundI((hasUpd ? 418.0f : 384.0f) * s);

    HWND h = CreateWindowExW(
        WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE,
        kPopoverClassName,
        kCompanionNameZh,
        WS_POPUP,
        0, 0, _winW, _winH,
        nullptr, nullptr, GetModuleHandleW(nullptr), this);
    if (!h) return false;

    ComputeLayout(_winW, _winH, s);
    return true;
}

void PopoverWindow::ReleaseTextFormats() {
    if (_fmtTitle)   { _fmtTitle->Release();   _fmtTitle = nullptr; }
    if (_fmtHint)    { _fmtHint->Release();    _fmtHint = nullptr; }
    if (_fmtBtn)     { _fmtBtn->Release();     _fmtBtn = nullptr; }
    if (_fmtBtnBold) { _fmtBtnBold->Release(); _fmtBtnBold = nullptr; }
    if (_fmtSym)     { _fmtSym->Release();     _fmtSym = nullptr; }
    _fmtDpi = 0;
}

void PopoverWindow::EnsureTextFormats() {
    if (!_dwrite || (_fmtDpi == _dpi && _fmtTitle != nullptr)) return;
    ReleaseTextFormats();
    float s = ScaleFromDpi(_dpi);
    auto makeFmt = [&](float ptSize, DWRITE_FONT_WEIGHT weight, DWRITE_TEXT_ALIGNMENT hAlign, IDWriteTextFormat** outFmt) {
        // Convert WinForms points (pt * 96 / 72 * s) cleanly to DIPs (= px here since RT uses 96 DPI).
        float pxSize = ptSize * (96.0f / 72.0f) * s;
        if (SUCCEEDED(_dwrite->CreateTextFormat(
                L"Microsoft YaHei UI", nullptr, weight,
                DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                pxSize, L"zh-cn", outFmt))) {
            (*outFmt)->SetTextAlignment(hAlign);
            (*outFmt)->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            (*outFmt)->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
            DWRITE_TRIMMING trim{};
            trim.granularity = DWRITE_TRIMMING_GRANULARITY_CHARACTER;
            (*outFmt)->SetTrimming(&trim, nullptr);
        }
    };
    makeFmt(9.4f, DWRITE_FONT_WEIGHT_BOLD,   DWRITE_TEXT_ALIGNMENT_LEADING,  &_fmtTitle);
    makeFmt(7.9f, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_TEXT_ALIGNMENT_LEADING,  &_fmtHint);
    makeFmt(8.8f, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_TEXT_ALIGNMENT_CENTER,   &_fmtBtn);
    makeFmt(8.8f, DWRITE_FONT_WEIGHT_BOLD,   DWRITE_TEXT_ALIGNMENT_CENTER,   &_fmtBtnBold);
    makeFmt(9.6f, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_TEXT_ALIGNMENT_CENTER,   &_fmtSym);
    _fmtDpi = _dpi;
}

void PopoverWindow::ReleaseD2DSurface() {
    if (_roundCapStroke) { _roundCapStroke->Release(); _roundCapStroke = nullptr; }
    if (_brush)          { _brush->Release();          _brush = nullptr; }
    if (_rt)             { _rt->Release();             _rt = nullptr; }
    if (_memDc) {
        if (_oldBmp) { SelectObject(_memDc, _oldBmp); _oldBmp = nullptr; }
        if (_dibBmp) { DeleteObject(_dibBmp); _dibBmp = nullptr; }
        DeleteDC(_memDc);
        _memDc = nullptr;
    }
    _dibBits = nullptr;
    _dibW = _dibH = 0;
}

bool PopoverWindow::EnsureD2DSurface(int wPx, int hPx) {
    if (!_d2d || !_dwrite || wPx <= 0 || hPx <= 0) return false;
    EnsureTextFormats();
    if (_rt && _dibW == wPx && _dibH == hPx) return true;
    ReleaseD2DSurface();

    HDC screenDc = GetDC(nullptr);
    _memDc = CreateCompatibleDC(screenDc);
    ReleaseDC(nullptr, screenDc);
    if (!_memDc) return false;

    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = wPx;
    bmi.bmiHeader.biHeight = -hPx;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    void* bits = nullptr;
    _dibBmp = CreateDIBSection(_memDc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
    if (!_dibBmp || !bits) {
        ReleaseD2DSurface();
        return false;
    }
    _dibBits = static_cast<uint8_t*>(bits);
    _oldBmp = SelectObject(_memDc, _dibBmp);
    _dibW = wPx;
    _dibH = hPx;

    D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties(
        D2D1_RENDER_TARGET_TYPE_DEFAULT,
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE),
        96.0f, 96.0f,
        D2D1_RENDER_TARGET_USAGE_NONE,
        D2D1_FEATURE_LEVEL_DEFAULT);

    if (FAILED(_d2d->CreateDCRenderTarget(&props, &_rt)) || !_rt) {
        ReleaseD2DSurface();
        return false;
    }
    _rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_CLEARTYPE);
    _rt->CreateSolidColorBrush(ToD2D(_theme.ink), &_brush);

    D2D1_STROKE_STYLE_PROPERTIES sp = D2D1::StrokeStyleProperties(
        D2D1_CAP_STYLE_ROUND,
        D2D1_CAP_STYLE_ROUND,
        D2D1_CAP_STYLE_ROUND,
        D2D1_LINE_JOIN_ROUND,
        10.0f,
        D2D1_DASH_STYLE_SOLID,
        0.0f);
    _d2d->CreateStrokeStyle(&sp, nullptr, 0, &_roundCapStroke);
    return (_brush != nullptr);
}

void PopoverWindow::ComputeLayout(int wPx, int hPx, float s) {
    (void)hPx;
    LayoutRects& r = _lr;
    int pad = RoundI(12.0f * s);
    int innerW = (std::max)(200, wPx - pad * 2);

    int markSz = RoundI(22.0f * s);
    int closeW = RoundI(32.0f * s);
    int hintW = RoundI(86.0f * s);
    int hdrY = RoundI(10.0f * s);
    int hdrH = RoundI(24.0f * s);

    r.brand = RECT{ pad, hdrY + (hdrH - markSz) / 2, pad + markSz, hdrY + (hdrH - markSz) / 2 + markSz };
    r.closeBtn = RECT{ wPx - pad - closeW, hdrY, wPx - pad, hdrY + hdrH };
    r.hint = RECT{ r.closeBtn.left - hintW - RoundI(4.0f * s), hdrY, r.closeBtn.left - RoundI(4.0f * s), hdrY + hdrH };
    int titleX = r.brand.right + RoundI(8.0f * s);
    r.title = RECT{ titleX, hdrY, (std::max)(titleX + 60, static_cast<int>(r.hint.left) - 4), hdrY + hdrH };

    int y = hdrY + hdrH + RoundI(10.0f * s);
    r.showUpdateBanner = _state.HasActiveUpdateNotice();
    if (r.showUpdateBanner) {
        y = hdrY + hdrH + RoundI(7.0f * s);
        int barH = RoundI(28.0f * s);
        r.updateBar = RECT{ pad, y, pad + innerW, y + barH };
        int disW = RoundI(22.0f * s);
        int upgW = RoundI(58.0f * s);
        int innerGap = RoundI(4.0f * s);
        r.updateDismissBtn = RECT{ r.updateBar.right - innerGap - disW, y + RoundI(3.0f * s), r.updateBar.right - innerGap, y + barH - RoundI(3.0f * s) };
        r.updateUpgradeBtn = RECT{ r.updateDismissBtn.left - innerGap - upgW, y + RoundI(3.0f * s), r.updateDismissBtn.left - innerGap, y + barH - RoundI(3.0f * s) };
        y += barH + RoundI(7.0f * s);
    } else {
        r.updateBar = RECT{};
        r.updateUpgradeBtn = RECT{};
        r.updateDismissBtn = RECT{};
    }
    int btnGap = RoundI(8.0f * s);
    int colW = (innerW - btnGap) / 2;
    int rightColW = innerW - colW - btnGap;
    int btnH = RoundI(28.0f * s);

    r.tradBtn  = RECT{ pad, y, pad + colW, y + btnH };
    r.punctBtn = RECT{ pad + colW + btnGap, y, pad + colW + btnGap + rightColW, y + btnH };
    y += btnH + RoundI(6.0f * s);
    r.deployBtn = RECT{ pad, y, pad + colW, y + btnH };
    r.syncBtn   = RECT{ pad + colW + btnGap, y, pad + colW + btnGap + rightColW, y + btnH };

    y += btnH + RoundI(8.0f * s);
    r.div1 = RECT{ pad, y, pad + innerW, y + 1 };
    y += RoundI(7.0f * s);

    int recLblW = RoundI(44.0f * s);
    int recH = RoundI(28.0f * s);
    r.recentLbl = RECT{ pad, y, pad + recLblW, y + recH };
    r.recentBox = RECT{ pad + recLblW + RoundI(4.0f * s), y, pad + innerW, y + recH };
    {
        float gap = 5.0f * s;
        float boxW = static_cast<float>(r.recentBox.right - r.recentBox.left);
        float cw = (std::max)(8.0f, (boxW - gap * 5.0f) / 6.0f);
        float ch = (std::max)(8.0f, static_cast<float>(recH));
        for (int c = 0; c < 6; ++c) {
            float cx = r.recentBox.left + c * (cw + gap);
            r.recentCells[c] = RECT{ RoundI(cx), y, RoundI(cx + (std::max)(4.0f, cw - 1.0f)), y + RoundI((std::max)(4.0f, ch - 1.0f)) };
        }
    }

    y += recH + RoundI(7.0f * s);
    int segH = RoundI(28.0f * s);
    r.segBox = RECT{ pad, y, pad + innerW, y + segH };
    {
        float segPad = 2.0f * s;
        float sw = (innerW - segPad * 2.0f) / 6.0f;
        for (int i = 0; i < 6; ++i) {
            int lx = RoundI(pad + segPad + i * sw);
            int rx = (i == 5) ? RoundI(pad + innerW - segPad) : RoundI(pad + segPad + (i + 1) * sw);
            r.catTabs[i] = RECT{ lx, RoundI(y + segPad), rx, RoundI(y + segH - segPad) };
        }
    }

    y += segH + RoundI(7.0f * s);
    int gridH = RoundI(108.0f * s);
    r.gridBox = RECT{ pad, y, pad + innerW, y + gridH };
    {
        float gap = 5.0f * s;
        float cw = (std::max)(8.0f, (innerW - gap * 5.0f) / 6.0f);
        float ch = (std::max)(8.0f, (gridH - gap * 2.0f) / 3.0f);
        for (int row = 0; row < 3; ++row) {
            for (int col = 0; col < 6; ++col) {
                int idx = row * 6 + col;
                float cx = pad + col * (cw + gap);
                float cy = y + row * (ch + gap);
                r.gridCells[idx] = RECT{
                    RoundI(cx), RoundI(cy),
                    RoundI(cx + (std::max)(4.0f, cw - 1.0f)),
                    RoundI(cy + (std::max)(4.0f, ch - 1.0f))
                };
            }
        }
    }

    y += gridH + RoundI(6.0f * s);
    int fbH = RoundI(18.0f * s);
    r.feedback = RECT{ pad, y, pad + innerW, y + fbH };

    y += fbH + RoundI(6.0f * s);
    r.div2 = RECT{ pad, y, pad + innerW, y + 1 };

    y += RoundI(8.0f * s);
    int ftrH = RoundI(30.0f * s);
    int petBtnW = RoundI(114.0f * s);
    int mgrBtnW = innerW - petBtnW - btnGap;
    r.togglePetBtn = RECT{ pad, y, pad + petBtnW, y + ftrH };
    r.openMgrBtn   = RECT{ pad + petBtnW + btnGap, y, pad + petBtnW + btnGap + mgrBtnW, y + ftrH };
}

void PopoverWindow::DrawPopover(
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
    const HitId& pressId)
{
    rt->Clear(ToD2D(theme.surface));

    // Crisp vector brand mark
    DrawVectorBrandMark(rt, br, roundStroke, ToRectF(lr.brand), theme);

    // Header text
    if (fmtTitle) {
        br->SetColor(ToD2D(theme.ink));
        const std::wstring ttl = kCompanionNameZh;
        rt->DrawTextW(ttl.c_str(), static_cast<UINT32>(ttl.size()), fmtTitle, ToRectF(lr.title), br);
    }
    if (fmtHint) {
        std::wstring hint = FormatHotkeyDisplay(state.hotkeyCompanionPopover);
        if (!hint.empty()) {
            fmtHint->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_TRAILING);
            br->SetColor(ToD2D(theme.muted));
            rt->DrawTextW(hint.c_str(), static_cast<UINT32>(hint.size()), fmtHint, ToRectF(lr.hint), br);
        }
    }

    if (lr.showUpdateBanner) {
        D2D1_RECT_F brc = ToRectF(lr.updateBar);
        br->SetColor(ToD2D(theme.accentSoft));
        rt->FillRoundedRectangle(D2D1::RoundedRect(brc, 7.0f * s, 7.0f * s), br);
        br->SetColor(ToD2D(theme.accent, 0.72f));
        rt->DrawRoundedRectangle(D2D1::RoundedRect(brc, 7.0f * s, 7.0f * s), br, 1.0f);

        float dotR = 3.0f * s;
        float dotCx = brc.left + 10.0f * s;
        float dotCy = (brc.top + brc.bottom) * 0.5f;
        br->SetColor(ToD2D(theme.accent));
        rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(dotCx, dotCy), dotR, dotR), br);

        std::wstring bannerTxt = state.BuildUpdateBannerText();
        if (fmtHint && !bannerTxt.empty()) {
            fmtHint->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
            D2D1_RECT_F txtR = D2D1::RectF(dotCx + dotR + 6.0f * s, brc.top, static_cast<float>(lr.updateUpgradeBtn.left) - 4.0f * s, brc.bottom);
            br->SetColor(ToD2D(theme.accentInk));
            rt->DrawTextW(bannerTxt.c_str(), static_cast<UINT32>(bannerTxt.size()), fmtHint, txtR, br);
        }

        bool hovU = (hoverId.kind == HIT_UPDATE_OPEN);
        bool prsU = (pressId.kind == HIT_UPDATE_OPEN);
        D2D1_RECT_F uRc = ToRectF(lr.updateUpgradeBtn);
        if (prsU) { uRc.top += 1.0f; uRc.bottom += 1.0f; }
        br->SetColor((hovU || prsU) ? ToD2D(theme.accentHover) : ToD2D(theme.accent));
        rt->FillRoundedRectangle(D2D1::RoundedRect(uRc, 5.5f * s, 5.5f * s), br);
        if (fmtBtnBold) {
            br->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 1.0f));
            const std::wstring goLbl = L"去升级";
            rt->DrawTextW(goLbl.c_str(), static_cast<UINT32>(goLbl.size()), fmtBtnBold, uRc, br);
        }

        bool hovD = (hoverId.kind == HIT_UPDATE_DISMISS);
        bool prsD = (pressId.kind == HIT_UPDATE_DISMISS);
        D2D1_RECT_F dRc = ToRectF(lr.updateDismissBtn);
        if (prsD) { dRc.top += 1.0f; dRc.bottom += 1.0f; }
        if (hovD || prsD) {
            br->SetColor(ToD2D(theme.surface));
            rt->FillRoundedRectangle(D2D1::RoundedRect(dRc, 5.0f * s, 5.0f * s), br);
        }
        if (fmtBtnBold) {
            br->SetColor(ToD2D(hovD ? theme.ink : theme.muted));
            const std::wstring xLbl = L"×";
            rt->DrawTextW(xLbl.c_str(), static_cast<UINT32>(xLbl.size()), fmtBtnBold, dRc, br);
        }
    }

    // Button helper
    auto drawBtn = [&](const RECT& rc, const std::wstring& label, HitKind hk, bool primary, bool ghost, bool enabled) {
        bool hov = enabled && (hoverId.kind == hk);
        bool prs = enabled && (pressId.kind == hk);
        D2D1_RECT_F fr = ToRectF(rc);
        if (prs) { fr.top += 1.0f; fr.bottom += 1.0f; }

        if (primary) {
            D2D1_COLOR_F fill = prs ? ToD2D(theme.accentHover) : (hov ? ToD2D(theme.accentHover) : ToD2D(theme.accent));
            if (!enabled) fill.a = 0.55f;
            br->SetColor(fill);
            rt->FillRoundedRectangle(D2D1::RoundedRect(fr, 7.0f * s, 7.0f * s), br);
            if (fmtBtnBold) {
                br->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, enabled ? 1.0f : 0.8f));
                rt->DrawTextW(label.c_str(), static_cast<UINT32>(label.size()), fmtBtnBold, fr, br);
            }
        } else if (ghost) {
            if (prs || hov) {
                br->SetColor(ToD2D(theme.surfaceAlt));
                rt->FillRoundedRectangle(D2D1::RoundedRect(fr, 6.0f * s, 6.0f * s), br);
            }
            if (fmtBtnBold) {
                br->SetColor(ToD2D(hov ? theme.ink : theme.muted));
                rt->DrawTextW(label.c_str(), static_cast<UINT32>(label.size()), fmtBtnBold, fr, br);
            }
        } else {
            D2D1_COLOR_F fill = prs ? ToD2D(theme.accentSoft) : (hov ? ToD2D(theme.accentSoft) : ToD2D(theme.surfaceAlt));
            D2D1_COLOR_F bdr  = (hov || prs) ? ToD2D(theme.accent) : ToD2D(theme.hairline);
            D2D1_COLOR_F fg   = (hov || prs) ? ToD2D(theme.accentInk) : ToD2D(enabled ? theme.ink : theme.muted);
            br->SetColor(fill);
            rt->FillRoundedRectangle(D2D1::RoundedRect(fr, 7.0f * s, 7.0f * s), br);
            br->SetColor(bdr);
            rt->DrawRoundedRectangle(D2D1::RoundedRect(fr, 7.0f * s, 7.0f * s), br, 1.0f);
            if (fmtBtn) {
                br->SetColor(fg);
                rt->DrawTextW(label.c_str(), static_cast<UINT32>(label.size()), fmtBtn, fr, br);
            }
        }
    };

    drawBtn(lr.closeBtn,  L"×",           HIT_CLOSE,  false, true,  true);
    drawBtn(lr.tradBtn,   L"简 / 繁切换", HIT_TRAD,   false, false, true);
    drawBtn(lr.punctBtn,  L"中 / 英标点", HIT_PUNCT,  false, false, true);
    drawBtn(lr.deployBtn, deployBusy ? L"部署中..." : L"重新部署", HIT_DEPLOY, false, false, !deployBusy);
    drawBtn(lr.syncBtn,   syncBusy   ? L"同步中..." : L"立即同步", HIT_SYNC,   false, false, !syncBusy);

    // Hairline divider 1
    br->SetColor(ToD2D(theme.hairline));
    rt->DrawLine(D2D1::Point2F(static_cast<float>(lr.div1.left), static_cast<float>(lr.div1.top) + 0.5f),
                 D2D1::Point2F(static_cast<float>(lr.div1.right), static_cast<float>(lr.div1.top) + 0.5f), br, 1.0f);

    // Recent caption
    if (fmtHint) {
        fmtHint->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        br->SetColor(ToD2D(theme.muted));
        const std::wstring cap = L"最近：";
        rt->DrawTextW(cap.c_str(), static_cast<UINT32>(cap.size()), fmtHint, ToRectF(lr.recentLbl), br);
    }

    // Recent cells + Category grid cells helper
    auto drawSymCell = [&](const RECT& rc, const std::wstring& sym, HitKind hk, int idx) {
        bool hov = (hoverId.kind == hk && hoverId.index == idx);
        bool prs = (pressId.kind == hk && pressId.index == idx);
        D2D1_RECT_F fr = ToRectF(rc);
        if (prs) { fr.top += 1.0f; fr.bottom += 1.0f; }

        br->SetColor(prs ? ToD2D(theme.accent) : (hov ? ToD2D(theme.accentSoft) : ToD2D(theme.surfaceAlt)));
        rt->FillRoundedRectangle(D2D1::RoundedRect(fr, 6.0f * s, 6.0f * s), br);
        br->SetColor((hov || prs) ? ToD2D(theme.accent) : ToD2D(theme.hairline));
        rt->DrawRoundedRectangle(D2D1::RoundedRect(fr, 6.0f * s, 6.0f * s), br, 1.0f);
        if (fmtSym) {
            br->SetColor(prs ? D2D1::ColorF(1.0f, 1.0f, 1.0f, 1.0f) : ToD2D(hov ? theme.accentInk : theme.ink));
            rt->DrawTextW(sym.c_str(), static_cast<UINT32>(sym.size()), fmtSym, fr, br);
        }
    };

    for (size_t i = 0; i < state.recentSymbols.size() && i < 6; ++i) {
        drawSymCell(lr.recentCells[i], state.recentSymbols[i], HIT_RECENT_CELL, static_cast<int>(i));
    }

    // Category segmented control
    {
        D2D1_RECT_F track = ToRectF(lr.segBox);
        br->SetColor(ToD2D(theme.pillTrack));
        rt->FillRoundedRectangle(D2D1::RoundedRect(track, 8.0f * s, 8.0f * s), br);
        br->SetColor(ToD2D(theme.hairline));
        rt->DrawRoundedRectangle(D2D1::RoundedRect(track, 8.0f * s, 8.0f * s), br, 1.0f);

        for (int i = 0; i < 6; ++i) {
            D2D1_RECT_F tabF = ToRectF(lr.catTabs[i]);
            bool sel = (i == selectedCat);
            bool hov = (hoverId.kind == HIT_CAT_TAB && hoverId.index == i);
            if (sel) {
                br->SetColor(ToD2D(theme.surface));
                rt->FillRoundedRectangle(D2D1::RoundedRect(tabF, 6.0f * s, 6.0f * s), br);
                br->SetColor(ToD2D(theme.hairline));
                rt->DrawRoundedRectangle(D2D1::RoundedRect(tabF, 6.0f * s, 6.0f * s), br, 1.0f);
            } else if (hov) {
                br->SetColor(ToD2D(theme.surfaceAlt));
                rt->FillRoundedRectangle(D2D1::RoundedRect(tabF, 6.0f * s, 6.0f * s), br);
            }
            IDWriteTextFormat* tf = sel ? fmtBtnBold : fmtBtn;
            if (tf) {
                br->SetColor(ToD2D((sel || hov) ? theme.ink : theme.muted));
                const std::wstring lbl = kCatNames[i];
                rt->DrawTextW(lbl.c_str(), static_cast<UINT32>(lbl.size()), tf, tabF, br);
            }
        }
    }

    // Category 6x3 grid
    int cat = (selectedCat >= 0 && selectedCat < 6) ? selectedCat : 0;
    for (int i = 0; i < 18; ++i) {
        drawSymCell(lr.gridCells[i], kCatSymbols[cat][i], HIT_GRID_CELL, i);
    }

    // Feedback caption
    if (fmtHint && !feedback.empty()) {
        fmtHint->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        br->SetColor(ToD2D(theme.muted));
        rt->DrawTextW(feedback.c_str(), static_cast<UINT32>(feedback.size()), fmtHint, ToRectF(lr.feedback), br);
    }

    // Hairline divider 2
    br->SetColor(ToD2D(theme.hairline));
    rt->DrawLine(D2D1::Point2F(static_cast<float>(lr.div2.left), static_cast<float>(lr.div2.top) + 0.5f),
                 D2D1::Point2F(static_cast<float>(lr.div2.right), static_cast<float>(lr.div2.top) + 0.5f), br, 1.0f);

    // Footer buttons
    std::wstring petBtnText = (SanitizeCompanionMode(state.companionMode) == L"pet") ? L"收起桌宠到托盘" : L"唤出桌面小狼";
    drawBtn(lr.togglePetBtn, petBtnText,               HIT_TOGGLE_PET, false, false, true);
    drawBtn(lr.openMgrBtn,   kOpenManagerLabelZh,     HIT_OPEN_MGR,   true,  false, true);

    // Outer hairline frame (inset 0.5px so 1px stroke lands cleanly on pixel edge)
    br->SetColor(ToD2D(theme.hairline));
    D2D1_RECT_F frameRect = D2D1::RectF(0.5f, 0.5f, static_cast<float>(wPx) - 0.5f, static_cast<float>(hPx) - 0.5f);
    rt->DrawRectangle(frameRect, br, 1.0f);
}

void PopoverWindow::RenderSurface() {
    for (int pass = 0; pass < 2; ++pass) {
        if (!_hwnd || !EnsureD2DSurface(_winW, _winH)) return;
        RECT rc{ 0, 0, _dibW, _dibH };
        _rt->BindDC(_memDc, &rc);
        _rt->BeginDraw();
        DrawPopover(
            _rt, _brush, _roundCapStroke,
            _fmtTitle, _fmtHint, _fmtBtn, _fmtBtnBold, _fmtSym,
            _state, _theme, _lr,
            _dibW, _dibH, ScaleFromDpi(_dpi),
            _selectedCat, _feedback, _deployBusy, _syncBusy, _hoverId, _pressId);
        HRESULT hr = _rt->EndDraw();
        if (hr == D2DERR_RECREATE_TARGET && pass == 0) {
            ReleaseD2DSurface();
            continue;
        }
        if (hr == D2DERR_RECREATE_TARGET) {
            ReleaseD2DSurface();
            return;
        }
        break;
    }
    InvalidateRect(_hwnd, nullptr, FALSE);
}

PopoverWindow::HitId PopoverWindow::HitTest(POINT pt) const {
    if (_lr.showUpdateBanner) {
        if (PtIn(_lr.updateDismissBtn, pt)) return HitId{ HIT_UPDATE_DISMISS, 0 };
        if (PtIn(_lr.updateUpgradeBtn, pt)) return HitId{ HIT_UPDATE_OPEN, 0 };
        if (PtIn(_lr.updateBar, pt))        return HitId{ HIT_UPDATE_OPEN, 0 };
    }
    if (PtIn(_lr.closeBtn, pt))     return HitId{ HIT_CLOSE, 0 };
    if (PtIn(_lr.tradBtn, pt))      return HitId{ HIT_TRAD, 0 };
    if (PtIn(_lr.punctBtn, pt))     return HitId{ HIT_PUNCT, 0 };
    if (PtIn(_lr.deployBtn, pt))    return HitId{ HIT_DEPLOY, 0 };
    if (PtIn(_lr.syncBtn, pt))      return HitId{ HIT_SYNC, 0 };
    if (PtIn(_lr.togglePetBtn, pt)) return HitId{ HIT_TOGGLE_PET, 0 };
    if (PtIn(_lr.openMgrBtn, pt))   return HitId{ HIT_OPEN_MGR, 0 };

    for (size_t i = 0; i < _state.recentSymbols.size() && i < 6; ++i) {
        if (PtIn(_lr.recentCells[i], pt)) return HitId{ HIT_RECENT_CELL, static_cast<int>(i) };
    }
    for (int i = 0; i < 6; ++i) {
        if (PtIn(_lr.catTabs[i], pt)) return HitId{ HIT_CAT_TAB, i };
    }
    for (int i = 0; i < 18; ++i) {
        if (PtIn(_lr.gridCells[i], pt)) return HitId{ HIT_GRID_CELL, i };
    }
    return HitId{};
}

void PopoverWindow::InsertSymbol(const std::wstring& sym) {
    if (sym.empty()) return;
    if (!SendUnicodeTextNative(sym)) {
        _feedback = L"当前窗口权限受限，未能注入「" + sym + L"」";
        RenderSurface();
        return;
    }
    _feedback = L"已插入「" + sym + L"」";

    std::vector<std::wstring> updated;
    updated.push_back(sym);
    for (const auto& s : _state.recentSymbols) {
        if (updated.size() >= 6) break;
        if (s != sym) updated.push_back(s);
    }
    _state.recentSymbols = NormalizeRecentSymbols(updated);
    if (_cb.onRecentChanged) _cb.onRecentChanged(_state.recentSymbols);
    _symReactAlt = !_symReactAlt;
    if (_cb.onPetReact) _cb.onPetReact(_symReactAlt ? PetExpr::Cheer : PetExpr::Wink);
    RenderSurface();
}

DWORD WINAPI PopoverWindow::AsyncTaskThread(LPVOID param) {
    AsyncTaskParam* p = static_cast<AsyncTaskParam*>(param);
    HRESULT hrCom = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    WPARAM statusCode = 0; // 0 = failed, 1 = ok, 2 = timeout still running
    if (p && !p->exePath.empty()) {
        SHELLEXECUTEINFOW sei{};
        sei.cbSize = sizeof(sei);
        sei.fMask = SEE_MASK_NOCLOSEPROCESS;
        sei.lpVerb = L"open";
        sei.lpFile = p->exePath.c_str();
        sei.lpParameters = p->args.empty() ? nullptr : p->args.c_str();
        sei.lpDirectory = p->workDir.empty() ? nullptr : p->workDir.c_str();
        sei.nShow = SW_HIDE;
        if (ShellExecuteExW(&sei)) {
            if (sei.hProcess) {
                DWORD waitRes = WaitForSingleObject(sei.hProcess, 45000);
                if (waitRes == WAIT_TIMEOUT) {
                    statusCode = 2;
                } else {
                    DWORD exitCode = 1;
                    if (GetExitCodeProcess(sei.hProcess, &exitCode)) {
                        statusCode = (exitCode == 0) ? 1 : 0;
                    }
                }
                CloseHandle(sei.hProcess);
            } else {
                statusCode = 1;
            }
        }
    }
    if (p && p->targetHwnd && IsWindow(p->targetHwnd)) {
        PostMessageW(p->targetHwnd, p->doneMsg, statusCode, 0);
    }
    delete p;
    if (SUCCEEDED(hrCom)) CoUninitialize();
    return 0;
}

void PopoverWindow::RunQuickDeployAsync() {
    if (_deployBusy) return;
    std::wstring weaselDir = ResolveWeaselDirFallback(_state.weaselDir, _state.rootDir);
    std::wstring deployer = weaselDir.empty() ? L"" : (weaselDir + L"\\WeaselDeployer.exe");
    if (deployer.empty() || !FileExistsPopover(deployer)) {
        _feedback = L"未找到 WeaselDeployer.exe";
        RenderSurface();
        return;
    }

    _deployBusy = true;
    _feedback = L"正在后台触发小狼毫部署...";
    RenderSurface();

    auto* p = new AsyncTaskParam{ _hwnd, kWmAsyncDeployDone, deployer, L"/deploy", weaselDir };
    HANDLE hThread = CreateThread(nullptr, 0, &PopoverWindow::AsyncTaskThread, p, 0, nullptr);
    if (hThread) {
        CloseHandle(hThread);
    } else {
        delete p;
        _deployBusy = false;
        _feedback = L"启动后台部署线程失败";
        RenderSurface();
    }
}

void PopoverWindow::RunQuickSyncAsync() {
    if (_syncBusy) return;
    if (!_state.IsSyncConfigured()) {
        _feedback = L"尚未配置云盘或 WebDAV 同步，即将打开设置...";
        Hide();
        if (_cb.onOpenManager) _cb.onOpenManager();
        return;
    }

    std::wstring exeDir = GetExeDir();
    std::wstring mgrExe = exeDir + L"\\RimeManager.exe";
    if (!FileExistsPopover(mgrExe)) {
        _feedback = L"未找到 RimeManager.exe";
        RenderSurface();
        return;
    }

    _syncBusy = true;
    _feedback = L"正在执行多端词库同步...";
    RenderSurface();

    auto* p = new AsyncTaskParam{ _hwnd, kWmAsyncSyncDone, mgrExe, L"--auto-sync", exeDir };
    HANDLE hThread = CreateThread(nullptr, 0, &PopoverWindow::AsyncTaskThread, p, 0, nullptr);
    if (hThread) {
        CloseHandle(hThread);
    } else {
        delete p;
        _syncBusy = false;
        _feedback = L"启动后台同步线程失败";
        RenderSurface();
    }
}

void PopoverWindow::HandleClick(const HitId& id) {
    switch (id.kind) {
        case HIT_CLOSE:
            Hide();
            break;
        case HIT_UPDATE_OPEN:
            Hide();
            if (_cb.onOpenUpdateCheck) _cb.onOpenUpdateCheck();
            break;
        case HIT_UPDATE_DISMISS:
            _feedback = L"已忽略当前版本提醒（可在配置中心随时检查）";
            if (_cb.onDismissUpdateNotice) _cb.onDismissUpdateNotice();
            break;
        case HIT_TRAD: {
            UINT mods = 0, vk = 0;
            if (!ParseCanonicalHotkey(_state.hotkeyTraditionalize, mods, vk)) {
                _feedback = L"当前未绑定简繁切换快捷键，请在配置中心设置";
            } else if (SendHotkeyChordNative(mods, vk)) {
                _feedback = L"已发送简繁切换热键 (" + FormatHotkeyDisplay(_state.hotkeyTraditionalize) + L")";
                if (_cb.onPetReact) _cb.onPetReact(PetExpr::Happy);
            } else {
                _feedback = L"当前窗口权限受限，未能发送切换热键";
            }
            RenderSurface();
            break;
        }
        case HIT_PUNCT: {
            UINT mods = 0, vk = 0;
            if (!ParseCanonicalHotkey(_state.hotkeyAsciiPunct, mods, vk)) {
                _feedback = L"当前未绑定标点切换快捷键，请在配置中心设置";
            } else if (SendHotkeyChordNative(mods, vk)) {
                _feedback = L"已发送标点切换热键 (" + FormatHotkeyDisplay(_state.hotkeyAsciiPunct) + L")";
                if (_cb.onPetReact) _cb.onPetReact(PetExpr::Cool);
            } else {
                _feedback = L"当前窗口权限受限，未能发送标点热键";
            }
            RenderSurface();
            break;
        }
        case HIT_DEPLOY:
            RunQuickDeployAsync();
            break;
        case HIT_SYNC:
            RunQuickSyncAsync();
            break;
        case HIT_TOGGLE_PET:
            if (_cb.onTogglePet) _cb.onTogglePet();
            break;
        case HIT_OPEN_MGR:
            Hide();
            if (_cb.onOpenManager) _cb.onOpenManager();
            break;
        case HIT_RECENT_CELL:
            if (id.index >= 0 && static_cast<size_t>(id.index) < _state.recentSymbols.size()) {
                InsertSymbol(_state.recentSymbols[id.index]);
            }
            break;
        case HIT_CAT_TAB:
            if (id.index >= 0 && id.index < 6 && id.index != _selectedCat) {
                _selectedCat = id.index;
                RenderSurface();
            }
            break;
        case HIT_GRID_CELL:
            if (id.index >= 0 && id.index < 18) {
                int cat = (_selectedCat >= 0 && _selectedCat < 6) ? _selectedCat : 0;
                InsertSymbol(kCatSymbols[cat][id.index]);
            }
            break;
        default:
            break;
    }
}

void PopoverWindow::OnWatchTick() {
    if (!_hwnd || !IsWindowVisible(_hwnd)) {
        if (_hwnd) KillTimer(_hwnd, kTimerPopoverWatch);
        return;
    }
    bool esc = IsKeyDownAsync(VK_ESCAPE);
    if (esc && !_prevEsc) {
        _prevEsc = true;
        Hide();
        return;
    }
    _prevEsc = esc;

    bool l = IsKeyDownAsync(VK_LBUTTON);
    bool r = IsKeyDownAsync(VK_RBUTTON);
    bool pressedOutside = false;
    if ((l && !_prevLmb) || (r && !_prevRmb)) {
        POINT cur{};
        GetCursorPos(&cur);
        RECT wr{};
        GetWindowRect(_hwnd, &wr);
        if (!PtInRect(&wr, cur)) {
            bool onIgnoredPet = false;
            if (_ignoreOutsideHwnd && IsWindowVisible(_ignoreOutsideHwnd)) {
                RECT petR{};
                if (GetWindowRect(_ignoreOutsideHwnd, &petR) && PtInRect(&petR, cur)) {
                    onIgnoredPet = true;
                }
            }
            if (!onIgnoredPet) {
                pressedOutside = true;
            }
        }
    }
    _prevLmb = l;
    _prevRmb = r;
    if (pressedOutside) {
        _lastAutoHideTick = GetTickCount();
        Hide();
    }
}

LRESULT PopoverWindow::WndProc(UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
        case WM_MOUSEACTIVATE:
            return MA_NOACTIVATE;

        case WM_ERASEBKGND:
            return 1;

        case WM_PAINT: {
            PAINTSTRUCT ps{};
            HDC dc = BeginPaint(_hwnd, &ps);
            if (_memDc && _dibW == _winW && _dibH == _winH) {
                BitBlt(dc, 0, 0, _winW, _winH, _memDc, 0, 0, SRCCOPY);
            } else {
                HBRUSH br = CreateSolidBrush(_theme.surface);
                FillRect(dc, &ps.rcPaint, br);
                DeleteObject(br);
            }
            EndPaint(_hwnd, &ps);
            return 0;
        }

        case WM_DPICHANGED: {
            if (_inShowAnchored) return 0;
            UINT newDpi = HIWORD(wParam);
            if (newDpi >= 72) {
                _dpi = newDpi;
                float s = ScaleFromDpi(_dpi);
                bool hasUpd = _state.HasActiveUpdateNotice();
                _winW = RoundI(324.0f * s);
                _winH = RoundI((hasUpd ? 418.0f : 384.0f) * s);
                ComputeLayout(_winW, _winH, s);
                auto pr = reinterpret_cast<const RECT*>(lParam);
                if (pr) SetWindowPos(_hwnd, HWND_TOPMOST, pr->left, pr->top, _winW, _winH, SWP_NOACTIVATE);
                RenderSurface();
            }
            return 0;
        }

        case WM_SETCURSOR:
            if (LOWORD(lParam) == HTCLIENT) {
                SetCursor(LoadCursorW(nullptr, (_hoverId.kind != HIT_NONE) ? IDC_HAND : IDC_ARROW));
                return TRUE;
            }
            break;

        case WM_CAPTURECHANGED:
            if (_pressId.kind != HIT_NONE) {
                _pressId = HitId{};
                RenderSurface();
            }
            return 0;

        case WM_MOUSEMOVE: {
            if (!_trackingLeave) {
                TRACKMOUSEEVENT tme{ sizeof(tme), TME_LEAVE, _hwnd, 0 };
                TrackMouseEvent(&tme);
                _trackingLeave = true;
            }
            POINT pt{ static_cast<short>(LOWORD(lParam)), static_cast<short>(HIWORD(lParam)) };
            HitId h = HitTest(pt);
            if (h != _hoverId) {
                _hoverId = h;
                SetCursor(LoadCursorW(nullptr, (h.kind != HIT_NONE) ? IDC_HAND : IDC_ARROW));
                RenderSurface();
            }
            return 0;
        }

        case WM_MOUSELEAVE:
            _trackingLeave = false;
            if (GetCapture() == _hwnd) ReleaseCapture();
            if (_hoverId.kind != HIT_NONE || _pressId.kind != HIT_NONE) {
                _hoverId = HitId{};
                _pressId = HitId{};
                RenderSurface();
            }
            return 0;

        case WM_LBUTTONDOWN: {
            POINT pt{ static_cast<short>(LOWORD(lParam)), static_cast<short>(HIWORD(lParam)) };
            _pressId = HitTest(pt);
            if (_pressId.kind != HIT_NONE) {
                SetCapture(_hwnd);
                RenderSurface();
            }
            return 0;
        }

        case WM_LBUTTONUP: {
            HitId down = _pressId;
            if (_pressId.kind != HIT_NONE) {
                _pressId = HitId{};
                ReleaseCapture();
                RenderSurface();
            }
            POINT pt{ static_cast<short>(LOWORD(lParam)), static_cast<short>(HIWORD(lParam)) };
            HitId up = HitTest(pt);
            if (down.kind != HIT_NONE && down == up) {
                HandleClick(up);
            }
            return 0;
        }

        case WM_TIMER:
            if (wParam == kTimerPopoverWatch) {
                OnWatchTick();
                return 0;
            }
            break;

        case kWmAsyncDeployDone:
            _deployBusy = false;
            if (wParam == 1) {
                _feedback = L"小狼毫重新部署已完成";
                if (_cb.onPetReact) _cb.onPetReact(PetExpr::Cheer);
            } else if (wParam == 2) {
                _feedback = L"后台部署耗时较长，仍在继续执行，请稍候";
            } else {
                _feedback = L"部署返回非零或未找到程序";
            }
            RenderSurface();
            return 0;

        case kWmAsyncSyncDone:
            _syncBusy = false;
            if (wParam == 1) {
                _feedback = L"多端词库同步已完成";
                if (_cb.onPetReact) _cb.onPetReact(PetExpr::Excited);
            } else if (wParam == 2) {
                _feedback = L"后台同步仍在继续执行，请稍候";
            } else {
                _feedback = L"同步未成功或无变更";
            }
            RenderSurface();
            return 0;
    }
    return DefWindowProcW(_hwnd, msg, wParam, lParam);
}

void PopoverWindow::ShowAnchored(POINT anchorCenter, RECT avoidRect, const CompanionState& state, const ThemeColors& theme) {
    _state = state;
    _state.recentSymbols = NormalizeRecentSymbols(_state.recentSymbols);
    _theme = theme;
    if (!EnsureWindowCreated(anchorCenter)) return;

    UINT targetDpi = GetPointDpiSafe(anchorCenter);
    float s = ScaleFromDpi(targetDpi);
    int desiredW = RoundI(324.0f * s);
    int desiredH = RoundI((_state.HasActiveUpdateNotice() ? 418.0f : 384.0f) * s);
    if (targetDpi != _dpi || desiredW != _winW || desiredH != _winH || _lr.showUpdateBanner != _state.HasActiveUpdateNotice()) {
        _dpi = targetDpi;
        _winW = desiredW;
        _winH = desiredH;
        ComputeLayout(_winW, _winH, s);
    }

    MONITORINFO mi{ sizeof(mi) };
    HMONITOR mon = MonitorFromPoint(anchorCenter, MONITOR_DEFAULTTONEAREST);
    RECT work{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
    if (mon && GetMonitorInfoW(mon, &mi)) work = mi.rcWork;

    bool hasAvoid = (avoidRect.right > avoidRect.left && avoidRect.bottom > avoidRect.top);
    int x = anchorCenter.x - _winW / 2;
    int y = (hasAvoid ? avoidRect.top : anchorCenter.y) - _winH - 10;
    if (y < work.top + 8 && hasAvoid) y = avoidRect.bottom + 10;
    if (x + _winW > work.right - 8) x = work.right - _winW - 8;
    if (x < work.left + 8) x = work.left + 8;
    if (y + _winH > work.bottom - 8) y = work.bottom - _winH - 8;
    if (y < work.top + 8) y = work.top + 8;

    _hoverId = HitId{};
    _pressId = HitId{};
    _prevLmb = IsKeyDownAsync(VK_LBUTTON);
    _prevRmb = IsKeyDownAsync(VK_RBUTTON);
    _prevEsc = IsKeyDownAsync(VK_ESCAPE);

    RenderSurface();
    _inShowAnchored = true;
    SetWindowPos(_hwnd, HWND_TOPMOST, x, y, _winW, _winH, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    _inShowAnchored = false;
    SetTimer(_hwnd, kTimerPopoverWatch, 55, nullptr);
}

void PopoverWindow::Hide() {
    if (_hwnd) {
        if (GetCapture() == _hwnd) ReleaseCapture();
        _pressId = HitId{};
        KillTimer(_hwnd, kTimerPopoverWatch);
        if (IsWindowVisible(_hwnd)) ShowWindow(_hwnd, SW_HIDE);
    }
}

bool PopoverWindow::IsVisibleWindow() const {
    return _hwnd != nullptr && IsWindowVisible(_hwnd) == TRUE;
}

void PopoverWindow::SyncState(const CompanionState& state, const ThemeColors& theme) {
    _state = state;
    _state.recentSymbols = NormalizeRecentSymbols(_state.recentSymbols);
    _theme = theme;
    if (_hwnd && IsWindowVisible(_hwnd)) {
        float s = ScaleFromDpi(_dpi);
        int desiredW = RoundI(324.0f * s);
        int desiredH = RoundI((_state.HasActiveUpdateNotice() ? 418.0f : 384.0f) * s);
        if (desiredW != _winW || desiredH != _winH || _lr.showUpdateBanner != _state.HasActiveUpdateNotice()) {
            _winW = desiredW;
            _winH = desiredH;
            ComputeLayout(_winW, _winH, s);
            SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, _winW, _winH, SWP_NOMOVE | SWP_NOACTIVATE);
        }
        RenderSurface();
    }
}

bool PopoverWindow::RenderAuditPng(
    ID2D1Factory* d2d,
    IDWriteFactory* dwrite,
    SpriteBank& sprites,
    const CompanionState& state,
    bool darkTheme,
    const std::wstring& outPngPath,
    UINT dpi)
{
    if (!d2d || !dwrite) return false;
    (void)sprites;
    ThemeColors theme = ResolveThemeForSkin(darkTheme ? L"dark" : L"light", state.themePreset, state.petSyncSkinColor);

    PopoverWindow dummy(d2d, dwrite, sprites, PopoverHostCallbacks{});
    dummy._state = state;
    dummy._state.recentSymbols = NormalizeRecentSymbols(dummy._state.recentSymbols);
    dummy._theme = theme;
    dummy._dpi = (dpi >= 72u) ? dpi : 96u;
    float s = ScaleFromDpi(dummy._dpi);
    const int wPx = RoundI(324.0f * s);
    const int hPx = RoundI((dummy._state.HasActiveUpdateNotice() ? 418.0f : 384.0f) * s);
    dummy._winW = wPx;
    dummy._winH = hPx;
    dummy.ComputeLayout(wPx, hPx, s);
    if (!dummy.EnsureD2DSurface(wPx, hPx)) return false;

    RECT rc{ 0, 0, wPx, hPx };
    dummy._rt->BindDC(dummy._memDc, &rc);
    dummy._rt->BeginDraw();
    DrawPopover(
        dummy._rt, dummy._brush, dummy._roundCapStroke,
        dummy._fmtTitle, dummy._fmtHint, dummy._fmtBtn, dummy._fmtBtnBold, dummy._fmtSym,
        dummy._state, theme, dummy._lr,
        wPx, hPx, s,
        0, L"点击任意符号直接上屏，不抢当前窗口焦点",
        false, false, HitId{ HIT_GRID_CELL, 7 }, HitId{});
    HRESULT hr = dummy._rt->EndDraw();
    if (FAILED(hr) || !dummy._dibBits) return false;

    // Make opaque BGRA copy since D2D1_ALPHA_MODE_IGNORE leaves alpha channel zero.
    std::vector<uint8_t> opaque(static_cast<size_t>(wPx) * hPx * 4);
    std::memcpy(opaque.data(), dummy._dibBits, opaque.size());
    for (size_t i = 3; i < opaque.size(); i += 4) {
        opaque[i] = 0xFF;
    }
    return SpriteBank::SavePbgraToPngFile(outPngPath, opaque.data(), wPx, hPx, wPx * 4);
}

} // namespace rime
