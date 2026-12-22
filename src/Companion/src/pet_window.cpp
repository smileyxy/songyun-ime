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
constexpr UINT_PTR kTimerHoverEnter = 4;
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
    IDM_PET_FREQ_BASE          = 1200,
    IDM_PET_GUIDE_HOVER        = 1300,
    IDM_PET_GUIDE_STROKE       = 1301,
    IDM_PET_GUIDE_TICKLE       = 1302,
    IDM_PET_GUIDE_CIRCLE       = 1303,
    IDM_PET_GUIDE_SHORTCUTS    = 1304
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
    wc.hCursor = nullptr;
    wc.lpszClassName = kPetClassName;
    wc.style = 0;
    registered = (RegisterClassExW(&wc) != 0 || GetLastError() == ERROR_CLASS_ALREADY_EXISTS);
    return registered;
}

bool Is3bSkin(const std::wstring& skin) {
    return skin == L"3b";
}

float LerpF(float a, float b, float t) {
    return a + (b - a) * t;
}

float ClampF(float v, float lo, float hi) {
    return (v < lo) ? lo : ((v > hi) ? hi : v);
}

int CursorSizeForDpi(UINT dpi) {
    float s = ScaleFromDpi((dpi >= 72u) ? dpi : 96u);
    return (std::max)(22, (std::min)(56, static_cast<int>(24.0f * s + 0.5f)));
}

// Build one continuous organic cute hand silhouette in logical [0..32] space.
// curl=0.0: relaxed open petting hand; curl=1.0: naturally cupped grabbing hand.
ID2D1PathGeometry* BuildCuteHandGeometry(ID2D1Factory* d2d, float curl, float u, float ox, float oy) {
    if (!d2d) return nullptr;
    ID2D1PathGeometry* geo = nullptr;
    if (FAILED(d2d->CreatePathGeometry(&geo)) || !geo) return nullptr;
    ID2D1GeometrySink* sink = nullptr;
    if (FAILED(geo->Open(&sink)) || !sink) {
        geo->Release();
        return nullptr;
    }

    const float c = ClampF(curl, 0.0f, 1.0f);
    const float sx = 1.4f; // center horizontally inside [0..32]
    auto P = [&](float x, float y) -> D2D1_POINT_2F {
        return D2D1::Point2F((x + sx + ox) * u, (y + oy) * u);
    };

    // Anchor: lower-left wrist heel
    const float wristY = LerpF(26.8f, 26.8f, c);
    sink->BeginFigure(P(LerpF(11.3f, 11.4f, c), LerpF(26.1f, 25.9f, c)), D2D1_FIGURE_BEGIN_FILLED);

    // Lower-left palm -> plump thumb outer mound -> rounded thumb tip -> thumb-index webbing
    sink->AddBezier(D2D1::BezierSegment(
        P(LerpF(9.1f, 9.2f, c), LerpF(24.7f, 24.4f, c)),
        P(LerpF(8.3f, 8.6f, c), LerpF(22.9f, 22.6f, c)),
        P(LerpF(7.8f, 8.2f, c), LerpF(21.4f, 21.1f, c))));
    sink->AddBezier(D2D1::BezierSegment(
        P(LerpF(5.2f, 5.9f, c), LerpF(19.6f, 19.6f, c)),
        P(LerpF(4.3f, 5.4f, c), LerpF(17.1f, 17.2f, c)),
        P(LerpF(5.6f, 6.8f, c), LerpF(15.6f, 15.6f, c))));
    sink->AddBezier(D2D1::BezierSegment(
        P(LerpF(6.8f, 8.1f, c), LerpF(14.6f, 14.7f, c)),
        P(LerpF(8.2f, 9.0f, c), LerpF(15.4f, 15.5f, c)),
        P(LerpF(9.2f, 9.7f, c), LerpF(16.8f, 16.5f, c))));

    // Helper: add one plump rounded finger lobe rising from current point up to (tipX, tipY) and descending to (endX, endY)
    auto addFinger = [&](float curX, float curY, float tipX, float tipY, float endX, float endY, float halfW, float leanDeg) {
        const float rad = leanDeg * 3.14159265f / 180.0f;
        const float tx = std::sin(rad);
        const float ty = -std::cos(rad);
        const float nx = -ty;
        const float ny = tx;
        const float capH = halfW * 1.15f;
        const float lx = tipX - nx * halfW - tx * (capH * 0.52f);
        const float ly = tipY - ny * halfW - ty * (capH * 0.52f);
        const float rx = tipX + nx * halfW - tx * (capH * 0.52f);
        const float ry = tipY + ny * halfW - ty * (capH * 0.52f);

        // Rising left edge
        sink->AddBezier(D2D1::BezierSegment(
            P(LerpF(curX, lx, 0.25f), LerpF(curY, ly, 0.45f)),
            P(lx - tx * 1.1f, ly - ty * 1.1f),
            P(lx, ly)));
        // Smooth rounded dome cap
        sink->AddBezier(D2D1::BezierSegment(
            P(lx + tx * (capH * 1.08f), ly + ty * (capH * 1.08f)),
            P(rx + tx * (capH * 1.08f), ry + ty * (capH * 1.08f)),
            P(rx, ry)));
        // Descending right edge into valley
        sink->AddBezier(D2D1::BezierSegment(
            P(rx - tx * 1.1f, ry - ty * 1.1f),
            P(LerpF(rx, endX, 0.75f), LerpF(ry, endY, 0.55f)),
            P(endX, endY)));
    };

    // Index finger (plump cute chibi proportions, deeper crisp valleys, curled hand retains rounded height)
    const float iEndX = LerpF(12.6f, 12.9f, c);
    const float iEndY = LerpF(13.2f, 12.6f, c);
    addFinger(
        LerpF(9.2f, 9.7f, c), LerpF(16.8f, 16.5f, c),
        LerpF(10.4f, 11.2f, c), LerpF(7.6f, 9.8f, c),
        iEndX, iEndY,
        LerpF(1.72f, 1.76f, c),
        LerpF(-6.5f, -2.5f, c));

    // Middle finger (tallest)
    const float mEndX = LerpF(16.2f, 16.2f, c);
    const float mEndY = LerpF(12.6f, 12.2f, c);
    addFinger(
        iEndX, iEndY,
        LerpF(14.1f, 14.5f, c), LerpF(5.9f, 8.7f, c),
        mEndX, mEndY,
        LerpF(1.78f, 1.82f, c),
        LerpF(-1.5f, 0.0f, c));

    // Ring finger
    const float rEndX = LerpF(19.7f, 19.4f, c);
    const float rEndY = LerpF(13.5f, 12.9f, c);
    addFinger(
        mEndX, mEndY,
        LerpF(17.9f, 17.8f, c), LerpF(6.7f, 9.3f, c),
        rEndX, rEndY,
        LerpF(1.72f, 1.76f, c),
        LerpF(3.5f, 2.0f, c));

    // Pinky finger
    const float pEndX = LerpF(23.1f, 22.3f, c);
    const float pEndY = LerpF(17.2f, 16.6f, c);
    addFinger(
        rEndX, rEndY,
        LerpF(21.4f, 20.8f, c), LerpF(9.5f, 11.2f, c),
        pEndX, pEndY,
        LerpF(1.60f, 1.62f, c),
        LerpF(9.5f, 4.5f, c));

    // Right plump palm curving gracefully down to rounded wrist heel
    sink->AddBezier(D2D1::BezierSegment(
        P(LerpF(23.6f, 23.0f, c), LerpF(20.8f, 20.4f, c)),
        P(LerpF(22.7f, 22.3f, c), LerpF(24.2f, 24.0f, c)),
        P(LerpF(20.4f, 20.1f, c), LerpF(25.9f, 25.6f, c))));
    sink->AddBezier(D2D1::BezierSegment(
        P(LerpF(18.6f, 18.4f, c), wristY + 0.1f),
        P(LerpF(13.4f, 13.4f, c), wristY + 0.1f),
        P(LerpF(11.3f, 11.4f, c), LerpF(26.1f, 25.9f, c))));

    sink->EndFigure(D2D1_FIGURE_END_CLOSED);
    HRESULT hr = sink->Close();
    sink->Release();
    if (FAILED(hr)) {
        geo->Release();
        return nullptr;
    }
    return geo;
}

bool RenderCuteHandPixels(
    ID2D1Factory* d2d,
    int outSz,
    bool is3b,
    float curl,
    float tiltDeg,
    std::vector<uint8_t>& outPbgra) {
    if (!d2d || outSz < 8 || outSz > 128) return false;
    constexpr int kSuper = 4;
    const int hiSz = outSz * kSuper;
    const float u = static_cast<float>(hiSz) / 32.0f;
    const float c = ClampF(curl, 0.0f, 1.0f);
    const float sx = 1.4f;

    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = hiSz;
    bmi.bmiHeader.biHeight = -hiSz;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    HDC screenDc = GetDC(nullptr);
    HDC memDc = CreateCompatibleDC(screenDc);
    void* hiBits = nullptr;
    HBITMAP hiBmp = CreateDIBSection(screenDc, &bmi, DIB_RGB_COLORS, &hiBits, nullptr, 0);
    ReleaseDC(nullptr, screenDc);
    if (!memDc || !hiBmp || !hiBits) {
        if (hiBmp) DeleteObject(hiBmp);
        if (memDc) DeleteDC(memDc);
        return false;
    }
    HGDIOBJ oldBmp = SelectObject(memDc, hiBmp);

    D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties(
        D2D1_RENDER_TARGET_TYPE_DEFAULT,
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
        96.0f, 96.0f);

    ID2D1DCRenderTarget* rt = nullptr;
    ID2D1SolidColorBrush* br = nullptr;
    ID2D1StrokeStyle* roundStroke = nullptr;
    ID2D1PathGeometry* handGeo = nullptr;
    ID2D1PathGeometry* shadowGeo1 = nullptr;
    ID2D1PathGeometry* shadowGeo2 = nullptr;
    ID2D1GradientStopCollection* bodyStops = nullptr;
    ID2D1RadialGradientBrush* bodyBrush = nullptr;
    ID2D1GradientStopCollection* blushStops = nullptr;
    ID2D1RadialGradientBrush* blushBrush = nullptr;
    ID2D1Layer* clipLayer = nullptr;
    bool ok = false;

    D2D1_STROKE_STYLE_PROPERTIES ssp = D2D1::StrokeStyleProperties(
        D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND,
        D2D1_LINE_JOIN_ROUND, 2.0f);
    d2d->CreateStrokeStyle(&ssp, nullptr, 0, &roundStroke);

    handGeo = BuildCuteHandGeometry(d2d, c, u, 0.0f, 0.0f);
    shadowGeo1 = BuildCuteHandGeometry(d2d, c, u, is3b ? 0.65f : 0.55f, is3b ? 1.20f : 1.25f);
    shadowGeo2 = is3b ? nullptr : BuildCuteHandGeometry(d2d, c, u, 0.90f, 1.95f);

    if (handGeo && shadowGeo1 &&
        SUCCEEDED(d2d->CreateDCRenderTarget(&props, &rt)) && rt &&
        SUCCEEDED(rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), &br)) && br) {
        rt->SetAntialiasMode(D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
        RECT rc{ 0, 0, hiSz, hiSz };
        rt->BindDC(memDc, &rc);
        rt->BeginDraw();
        rt->Clear(D2D1::ColorF(0, 0, 0, 0));

        const float baseRot = (-7.0f * (1.0f - c) + 5.0f * c) + tiltDeg;
        const D2D1_POINT_2F piv = D2D1::Point2F((15.8f + sx) * u, 18.0f * u);
        rt->SetTransform(D2D1::Matrix3x2F::Rotation(baseRot, piv));

        // 1. Soft drop shadow
        if (!is3b && shadowGeo2) {
            br->SetColor(D2D1::ColorF(0.07f, 0.09f, 0.13f, 0.08f));
            rt->FillGeometry(shadowGeo2, br);
        }
        br->SetColor(is3b
            ? D2D1::ColorF(0.227f, 0.149f, 0.102f, 0.22f)
            : D2D1::ColorF(0.07f, 0.09f, 0.13f, 0.19f));
        rt->FillGeometry(shadowGeo1, br);

        // 2. Main silhouette fill
        if (!is3b) {
            D2D1_GRADIENT_STOP gStops[3]{};
            gStops[0].position = 0.00f;
            gStops[0].color = D2D1::ColorF(1.000f, 0.992f, 0.976f, 1.0f); // #FFFDF9
            gStops[1].position = 0.58f;
            gStops[1].color = D2D1::ColorF(0.961f, 0.941f, 0.910f, 1.0f); // #F5F0E8
            gStops[2].position = 1.00f;
            gStops[2].color = D2D1::ColorF(0.863f, 0.831f, 0.784f, 1.0f); // #DCD4C8
            if (SUCCEEDED(rt->CreateGradientStopCollection(gStops, 3, &bodyStops)) && bodyStops) {
                D2D1_RADIAL_GRADIENT_BRUSH_PROPERTIES rgp = D2D1::RadialGradientBrushProperties(
                    D2D1::Point2F((12.8f + sx) * u, 11.4f * u),
                    D2D1::Point2F(-1.5f * u, -1.5f * u),
                    14.8f * u, 16.0f * u);
                rt->CreateRadialGradientBrush(rgp, bodyStops, &bodyBrush);
            }
            if (bodyBrush) rt->FillGeometry(handGeo, bodyBrush);
            else {
                br->SetColor(D2D1::ColorF(0.961f, 0.941f, 0.910f, 1.0f));
                rt->FillGeometry(handGeo, br);
            }
        } else {
            br->SetColor(D2D1::ColorF(1.000f, 0.969f, 0.902f, 1.0f)); // #FFF7E6
            rt->FillGeometry(handGeo, br);
        }

        // 3. Clipped interior shading, palm blush, specular highlight & realistic curled-finger creases
        if (SUCCEEDED(rt->CreateLayer(nullptr, &clipLayer)) && clipLayer) {
            rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), handGeo), clipLayer);

            if (is3b) {
                // 2D storybook lower-right cel-shade crescent
                br->SetColor(D2D1::ColorF(0.941f, 0.871f, 0.753f, 1.0f)); // #F0DEC0
                rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F((19.5f + sx) * u, 25.4f * u), 7.4f * u, 4.4f * u), br);
                // Playful coral-peach palm blush oval
                br->SetColor(D2D1::ColorF(0.949f, 0.596f, 0.525f, 0.44f));
                rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F((16.0f + sx) * u, 21.3f * u), 3.2f * u, 2.15f * u), br);
            } else {
                // Soft radial peachy-pink blush inside palm
                D2D1_GRADIENT_STOP bStops[2]{};
                bStops[0].position = 0.0f;
                bStops[0].color = D2D1::ColorF(0.957f, 0.675f, 0.675f, 0.36f);
                bStops[1].position = 1.0f;
                bStops[1].color = D2D1::ColorF(0.957f, 0.675f, 0.675f, 0.0f);
                if (SUCCEEDED(rt->CreateGradientStopCollection(bStops, 2, &blushStops)) && blushStops) {
                    D2D1_RADIAL_GRADIENT_BRUSH_PROPERTIES rgp = D2D1::RadialGradientBrushProperties(
                        D2D1::Point2F((16.0f + sx) * u, 21.2f * u),
                        D2D1::Point2F(0.0f, 0.0f),
                        4.5f * u, 3.2f * u);
                    rt->CreateRadialGradientBrush(rgp, blushStops, &blushBrush);
                }
                if (blushBrush) {
                    rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F((16.0f + sx) * u, 21.2f * u), 4.5f * u, 3.2f * u), blushBrush);
                }
                // Soft pearly highlight along upper-left palm ridge
                br->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 0.70f));
                ID2D1PathGeometry* specGeo = nullptr;
                if (SUCCEEDED(d2d->CreatePathGeometry(&specGeo)) && specGeo) {
                    ID2D1GeometrySink* ss = nullptr;
                    if (SUCCEEDED(specGeo->Open(&ss)) && ss) {
                        ss->BeginFigure(D2D1::Point2F((10.8f + sx) * u, 16.5f * u), D2D1_FIGURE_BEGIN_HOLLOW);
                        ss->AddQuadraticBezier(D2D1::QuadraticBezierSegment(
                            D2D1::Point2F((12.4f + sx) * u, 14.0f * u),
                            D2D1::Point2F((16.2f + sx) * u, 13.7f * u)));
                        ss->EndFigure(D2D1_FIGURE_END_OPEN);
                        if (SUCCEEDED(ss->Close())) {
                            rt->DrawGeometry(specGeo, br, 0.90f * u, roundStroke);
                        }
                        ss->Release();
                    }
                    specGeo->Release();
                }
            }

            // Inter-finger valley ticks when hand is relaxed open (fade cleanly as fingers curl)
            if (c < 0.35f) {
                const float alphaFade = 1.0f - (c / 0.35f);
                br->SetColor(is3b
                    ? D2D1::ColorF(0.310f, 0.208f, 0.157f, 0.78f * alphaFade)
                    : D2D1::ColorF(0.431f, 0.376f, 0.337f, 0.50f * alphaFade));
                const float tickLen = 1.65f * alphaFade;
                const float vx[3] = { 12.6f, 16.2f, 19.7f };
                const float vy[3] = { 12.6f, 12.0f, 12.9f };
                const float vdx[3] = { 0.15f, 0.0f, -0.15f };
                for (int k = 0; k < 3; ++k) {
                    rt->DrawLine(
                        D2D1::Point2F((vx[k] + sx) * u, vy[k] * u),
                        D2D1::Point2F((vx[k] + vdx[k] + sx) * u, (vy[k] + tickLen) * u),
                        br, (is3b ? 1.00f : 0.80f) * u, roundStroke);
                }
            }

            // Organic scalloped curled-finger pads + subtle per-finger drop shadow + curved thumb clasp
            if (c > 0.14f) {
                const float ct = ClampF((c - 0.14f) / 0.86f, 0.0f, 1.0f);
                const float smooth = ct * ct * (3.0f - 2.0f * ct);
                const float padBaseY = LerpF(12.2f, 14.5f, smooth);
                const float fx[4] = { 11.2f, 14.5f, 17.7f, 20.6f };
                const float fyOff[4] = { 0.8f, -0.5f, 0.1f, 1.55f };
                const float fHalf[4] = { 1.38f, 1.46f, 1.36f, 1.18f };
                const float fDepth = LerpF(0.90f, 2.25f, smooth);

                // Individual scalloped soft under-finger shadows (avoids stiff horizontal bar!)
                br->SetColor(is3b
                    ? D2D1::ColorF(0.898f, 0.808f, 0.678f, 0.72f * smooth)
                    : D2D1::ColorF(0.510f, 0.455f, 0.412f, 0.22f * smooth));
                for (int k = 0; k < 4; ++k) {
                    const float cxF = fx[k] + sx;
                    const float cyF = padBaseY + fyOff[k] + 0.55f * fDepth;
                    rt->FillEllipse(D2D1::Ellipse(
                        D2D1::Point2F(cxF * u, cyF * u),
                        (fHalf[k] * 1.08f) * u, (0.95f + 0.55f * smooth) * u), br);
                }

                // 4 curved downward-cupped fingertip arcs showing plump fingers curling softly into the palm
                br->SetColor(is3b
                    ? D2D1::ColorF(0.310f, 0.208f, 0.157f, 0.88f * smooth)
                    : D2D1::ColorF(0.365f, 0.318f, 0.282f, 0.62f * smooth));
                const float foldW = (is3b ? 1.08f : 0.90f) * u;

                for (int k = 0; k < 4; ++k) {
                    const float cxF = fx[k] + sx;
                    const float cyF = padBaseY + fyOff[k];
                    ID2D1PathGeometry* arc = nullptr;
                    if (SUCCEEDED(d2d->CreatePathGeometry(&arc)) && arc) {
                        ID2D1GeometrySink* as = nullptr;
                        if (SUCCEEDED(arc->Open(&as)) && as) {
                            as->BeginFigure(D2D1::Point2F((cxF - fHalf[k]) * u, (cyF - 0.55f * fDepth) * u), D2D1_FIGURE_BEGIN_HOLLOW);
                            as->AddBezier(D2D1::BezierSegment(
                                D2D1::Point2F((cxF - fHalf[k] * 0.92f) * u, (cyF + fDepth * 1.05f) * u),
                                D2D1::Point2F((cxF + fHalf[k] * 0.92f) * u, (cyF + fDepth * 1.05f) * u),
                                D2D1::Point2F((cxF + fHalf[k]) * u, (cyF - 0.55f * fDepth) * u)));
                            as->EndFigure(D2D1_FIGURE_END_OPEN);
                            if (SUCCEEDED(as->Close())) {
                                rt->DrawGeometry(arc, br, foldW, roundStroke);
                            }
                            as->Release();
                        }
                        arc->Release();
                    }
                }

                // Short rounded inter-finger knuckle creases dipping down from the dorsal valleys
                if (smooth > 0.22f) {
                    const float ka = (smooth - 0.22f) / 0.78f;
                    br->SetColor(is3b
                        ? D2D1::ColorF(0.310f, 0.208f, 0.157f, 0.62f * ka)
                        : D2D1::ColorF(0.365f, 0.318f, 0.282f, 0.42f * ka));
                    const float kx[3] = { 12.9f, 16.2f, 19.3f };
                    const float ky[3] = { 12.5f, 12.0f, 12.8f };
                    for (int k = 0; k < 3; ++k) {
                        rt->DrawLine(
                            D2D1::Point2F((kx[k] + sx) * u, ky[k] * u),
                            D2D1::Point2F((kx[k] + sx) * u, (ky[k] + 2.0f * ka) * u),
                            br, (is3b ? 0.92f : 0.78f) * u, roundStroke);
                    }
                }

                // Opposing curved thumb clasp sweeping boldly inward across the left palm
                ID2D1PathGeometry* tArc = nullptr;
                if (SUCCEEDED(d2d->CreatePathGeometry(&tArc)) && tArc) {
                    ID2D1GeometrySink* ts = nullptr;
                    if (SUCCEEDED(tArc->Open(&ts)) && ts) {
                        ts->BeginFigure(D2D1::Point2F((9.2f + sx) * u, 21.4f * u), D2D1_FIGURE_BEGIN_HOLLOW);
                        ts->AddBezier(D2D1::BezierSegment(
                            D2D1::Point2F((LerpF(9.6f, 11.4f, smooth) + sx) * u, LerpF(19.0f, 17.6f, smooth) * u),
                            D2D1::Point2F((LerpF(10.0f, 13.4f, smooth) + sx) * u, LerpF(17.8f, 17.4f, smooth) * u),
                            D2D1::Point2F((LerpF(10.4f, 14.0f, smooth) + sx) * u, LerpF(17.4f, 18.8f, smooth) * u)));
                        ts->EndFigure(D2D1_FIGURE_END_OPEN);
                        if (SUCCEEDED(ts->Close())) {
                            br->SetColor(is3b
                                ? D2D1::ColorF(0.310f, 0.208f, 0.157f, 0.84f * smooth)
                                : D2D1::ColorF(0.365f, 0.318f, 0.282f, 0.56f * smooth));
                            rt->DrawGeometry(tArc, br, foldW, roundStroke);
                        }
                        ts->Release();
                    }
                    tArc->Release();
                }
            }

            rt->PopLayer();
        }

        // 4. Unified smooth outer contour outline
        br->SetColor(is3b
            ? D2D1::ColorF(0.243f, 0.161f, 0.122f, 1.0f)   // #3E291F bold storybook brown
            : D2D1::ColorF(0.361f, 0.322f, 0.286f, 1.0f)); // #5C5249 refined warm taupe
        rt->DrawGeometry(handGeo, br, (is3b ? 1.65f : 1.25f) * u, roundStroke);
        rt->SetTransform(D2D1::Matrix3x2F::Identity());

        ok = SUCCEEDED(rt->EndDraw());
    }

    if (clipLayer) clipLayer->Release();
    if (blushBrush) blushBrush->Release();
    if (blushStops) blushStops->Release();
    if (bodyBrush) bodyBrush->Release();
    if (bodyStops) bodyStops->Release();
    if (shadowGeo2) shadowGeo2->Release();
    if (shadowGeo1) shadowGeo1->Release();
    if (handGeo) handGeo->Release();
    if (roundStroke) roundStroke->Release();
    if (br) br->Release();
    if (rt) rt->Release();

    if (ok) {
        GdiFlush();
        outPbgra.assign(static_cast<size_t>(outSz) * outSz * 4u, 0u);
        const uint8_t* src = static_cast<const uint8_t*>(hiBits);
        for (int y = 0; y < outSz; ++y) {
            for (int x = 0; x < outSz; ++x) {
                uint32_t sb = 0, sg = 0, sr = 0, sa = 0;
                for (int dy = 0; dy < kSuper; ++dy) {
                    const uint8_t* row = src + (static_cast<size_t>(y * kSuper + dy) * hiSz + x * kSuper) * 4u;
                    for (int dx = 0; dx < kSuper; ++dx) {
                        sb += row[dx * 4u + 0u];
                        sg += row[dx * 4u + 1u];
                        sr += row[dx * 4u + 2u];
                        sa += row[dx * 4u + 3u];
                    }
                }
                uint8_t* dst = outPbgra.data() + (static_cast<size_t>(y) * outSz + x) * 4u;
                dst[0] = static_cast<uint8_t>((sb + 8u) / 16u);
                dst[1] = static_cast<uint8_t>((sg + 8u) / 16u);
                dst[2] = static_cast<uint8_t>((sr + 8u) / 16u);
                dst[3] = static_cast<uint8_t>((sa + 8u) / 16u);
            }
        }
    }

    SelectObject(memDc, oldBmp);
    DeleteObject(hiBmp);
    DeleteDC(memDc);
    return ok;
}

HCURSOR CreateCuteHandCursor(ID2D1Factory* d2d, UINT dpi, bool is3b, float curl, float tiltDeg) {
    if (!d2d) return nullptr;
    const int sz = CursorSizeForDpi(dpi);
    std::vector<uint8_t> pbgra;
    if (!RenderCuteHandPixels(d2d, sz, is3b, curl, tiltDeg, pbgra)) return nullptr;

    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = sz;
    bmi.bmiHeader.biHeight = -sz;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    HDC screenDc = GetDC(nullptr);
    void* bits = nullptr;
    HBITMAP colorBmp = CreateDIBSection(screenDc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
    ReleaseDC(nullptr, screenDc);
    if (!colorBmp || !bits) {
        if (colorBmp) DeleteObject(colorBmp);
        return nullptr;
    }
    memcpy(bits, pbgra.data(), static_cast<size_t>(sz) * sz * 4u);

    HCURSOR hCur = nullptr;
    const size_t maskBytes = static_cast<size_t>(((sz + 15) / 16) * 2 * sz);
    std::vector<uint8_t> zeros(maskBytes, 0u);
    HBITMAP maskBmp = CreateBitmap(sz, sz, 1, 1, zeros.data());
    if (maskBmp) {
        const float c = ClampF(curl, 0.0f, 1.0f);
        ICONINFO ii{};
        ii.fIcon = FALSE;
        ii.xHotspot = static_cast<DWORD>(sz * (0.44f + 0.05f * c));
        ii.yHotspot = static_cast<DWORD>(sz * (0.24f + 0.16f * c));
        ii.hbmMask = maskBmp;
        ii.hbmColor = colorBmp;
        hCur = CreateIconIndirect(&ii);
        DeleteObject(maskBmp);
    }
    DeleteObject(colorBmp);
    return hCur;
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

PetWindow::PetTouchZone PetWindow::ClassifyTouchZone(int y, int winH) {
    if (winH <= 0) return PetTouchZone::Outside;
    int topCut = static_cast<int>(winH * 0.22f);
    int botCut = static_cast<int>(winH * 0.96f);
    if (y < topCut || y > botCut) return PetTouchZone::Outside;
    int midCut = static_cast<int>(winH * 0.66f);
    return (y < midCut) ? PetTouchZone::Head : PetTouchZone::Belly;
}

bool PetWindow::StepCircleSwirlAccum(
    float prevAngleRad,
    float curAngleRad,
    bool hasPrev,
    float radiusPx,
    float minRadiusPx,
    DWORD gapMs,
    float& accumRad) {
    constexpr float kPetPi = 3.1415926535f;
    if (radiusPx < minRadiusPx) {
        return false;
    }
    if (!hasPrev || gapMs > 650u) {
        accumRad = 0.0f;
        return false;
    }
    float d = curAngleRad - prevAngleRad;
    while (d > kPetPi) d -= 2.0f * kPetPi;
    while (d <= -kPetPi) d += 2.0f * kPetPi;
    if (std::fabs(d) < 0.03f) {
        return false;
    }
    if (accumRad != 0.0f && (accumRad * d) < 0.0f && std::fabs(d) > 0.45f) {
        accumRad = d;
        return false;
    }
    accumRad += d;
    return std::fabs(accumRad) >= 11.4f;
}

uint8_t PetWindow::ClassifySwirlQuadrantBit(float dxC, float dyC, float deadzonePx) {
    if (std::fabs(dxC) < deadzonePx || std::fabs(dyC) < deadzonePx) return 0u;
    if (dxC > 0.0f && dyC < 0.0f) return 0x01u;
    if (dxC > 0.0f && dyC > 0.0f) return 0x02u;
    if (dxC < 0.0f && dyC > 0.0f) return 0x04u;
    return 0x08u;
}

bool PetWindow::ShouldShowSwirlCharge(float absAccumRad, int spanX, int spanY, uint8_t quadrantMask, float dpiScale, bool requireAllFourQuadrants) {
    const int qCount = ((quadrantMask & 0x01u) ? 1 : 0) +
                       ((quadrantMask & 0x02u) ? 1 : 0) +
                       ((quadrantMask & 0x04u) ? 1 : 0) +
                       ((quadrantMask & 0x08u) ? 1 : 0);
    const int minReqQ = requireAllFourQuadrants ? 4 : 3;
    const float minAng = requireAllFourQuadrants ? 5.7f : 4.0f;
    const int minSpan = static_cast<int>(24.0f * dpiScale);
    if (absAccumRad < minAng || qCount < minReqQ || spanX < minSpan || spanY < minSpan) {
        return false;
    }
    const float fx = static_cast<float>(spanX);
    const float fy = static_cast<float>(spanY);
    return (fx >= fy * 0.52f) && (fy >= fx * 0.52f);
}

bool PetWindow::ShouldResetHoverVisitAfterLeave(DWORD lastLeaveMs, DWORD nowMs) {
    return (lastLeaveMs == 0u) || ((nowMs - lastLeaveMs) >= 900u);
}

bool PetWindow::IsGestureInProgressForHover(int strokeFlips, int tickleFlips, float swirlAccumRad) {
    // strokeFlips==1 / tickleFlips==1 is only the initial 2px linear entry seed, NOT a back-and-forth gesture.
    return (strokeFlips >= 2) || (tickleFlips >= 2) || (std::fabs(swirlAccumRad) >= 1.8f);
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

void PetWindow::CancelHoverEnterTimer() {
    if (_hoverTimerArmed && _hwnd) {
        KillTimer(_hwnd, kTimerHoverEnter);
    }
    _hoverTimerArmed = false;
}

void PetWindow::ResetSwirlTracker() {
    _swirlHasAngle = false;
    _swirlAccumRad = 0.0f;
    _swirlPeakAccumRad = 0.0f;
    _swirlQuadrantMask = 0u;
    _swirlMinX = 0;
    _swirlMaxX = 0;
    _swirlMinY = 0;
    _swirlMaxY = 0;
    _swirlMidSparkleSent = false;
}

void PetWindow::ResetTouchGestures() {
    _strokeHasPos = false;
    _strokeFlips = 0;
    _strokeAccumPx = 0;
    _strokeLastDir = 0;
    _tickleHasPos = false;
    _tickleFlips = 0;
    _tickleAccumPx = 0;
    _tickleLastDirX = 0;
    _tickleLastDirY = 0;
    ResetSwirlTracker();
}

void PetWindow::EnsureCustomCursors(UINT dpi, bool is3b) {
    UINT targetDpi = (dpi >= 72u) ? dpi : 96u;
    if (_cursorDpi == targetDpi && _cursorIs3b == is3b && _cursorGrab[0] != nullptr) return;
    ReleaseCustomCursors();
    for (int i = 0; i < kGrabCursorFrames; ++i) {
        float curl = static_cast<float>(i) / static_cast<float>(kGrabCursorFrames - 1);
        _cursorGrab[i] = CreateCuteHandCursor(_d2d, targetDpi, is3b, curl, 0.0f);
    }
    const float petTilts[kPetCursorFrames] = { -9.5f, 0.0f, 9.5f };
    for (int i = 0; i < kPetCursorFrames; ++i) {
        _cursorPet[i] = CreateCuteHandCursor(_d2d, targetDpi, is3b, 0.20f, petTilts[i]);
    }
    _cursorDpi = targetDpi;
    _cursorIs3b = is3b;
}

void PetWindow::ReleaseCustomCursors() {
    for (int i = 0; i < kGrabCursorFrames; ++i) {
        if (_cursorGrab[i]) { DestroyCursor(_cursorGrab[i]); _cursorGrab[i] = nullptr; }
    }
    for (int i = 0; i < kPetCursorFrames; ++i) {
        if (_cursorPet[i]) { DestroyCursor(_cursorPet[i]); _cursorPet[i] = nullptr; }
    }
    _cursorDpi = 0;
    _cursorIs3b = false;
    _lastAppliedCursor = nullptr;
}

HCURSOR PetWindow::SelectActiveCursor(DWORD nowMs) const {
    if (_dragging || _cursorCurl > 0.02f) {
        int idx = static_cast<int>(_cursorCurl * static_cast<float>(kGrabCursorFrames - 1) + 0.5f);
        idx = (std::max)(0, (std::min)(kGrabCursorFrames - 1, idx));
        if (_cursorGrab[idx]) return _cursorGrab[idx];
    }
    if (nowMs < _activePetCursorUntilMs) {
        int pose = (std::max)(0, (std::min)(kPetCursorFrames - 1, _petCursorPose));
        if (_cursorPet[pose]) return _cursorPet[pose];
    }
    return _cursorGrab[0];
}

void PetWindow::ApplyActiveCursor(DWORD nowMs) {
    EnsureCustomCursors(_dpi, Is3bSkin(_state.petSkin));
    HCURSOR cur = SelectActiveCursor(nowMs);
    if (!cur) cur = LoadCursorW(nullptr, IDC_HAND);
    if (cur != _lastAppliedCursor) {
        SetCursor(cur);
        _lastAppliedCursor = cur;
    }
}

void PetWindow::StepCursorAnimation(float dt, DWORD nowMs) {
    const float target = _dragging ? 1.0f : 0.0f;
    if (_cursorCurl < target) {
        _cursorCurl = (std::min)(target, _cursorCurl + dt * 9.5f);
    } else if (_cursorCurl > target) {
        _cursorCurl = (std::max)(target, _cursorCurl - dt * 8.0f);
    }
    if (_dragging) {
        ApplyActiveCursor(nowMs);
    } else if (_mouseHover && _hwnd) {
        POINT curPt{};
        if (GetCursorPos(&curPt) && WindowFromPoint(curPt) == _hwnd) {
            ApplyActiveCursor(nowMs);
        }
    }
}

bool PetWindow::RunCursorSelfTest(ID2D1Factory* d2d) {
    if (!d2d) return false;
    const UINT dpis[2] = { 96u, 144u };
    const float curls[3] = { 0.0f, 0.5f, 1.0f };
    for (int s = 0; s < 2; ++s) {
        const bool is3b = (s == 1);
        for (int d = 0; d < 2; ++d) {
            for (int c = 0; c < 3; ++c) {
                HCURSOR hCur = CreateCuteHandCursor(d2d, dpis[d], is3b, curls[c], 0.0f);
                if (!hCur) return false;
                DestroyCursor(hCur);
            }
        }
    }

    const int sz = CursorSizeForDpi(96u);
    std::vector<uint8_t> open3a, grab3a, open3b;
    if (!RenderCuteHandPixels(d2d, sz, false, 0.0f, 0.0f, open3a) ||
        !RenderCuteHandPixels(d2d, sz, false, 1.0f, 0.0f, grab3a) ||
        !RenderCuteHandPixels(d2d, sz, true, 0.0f, 0.0f, open3b)) {
        return false;
    }

    auto checkBuffer = [&](const std::vector<uint8_t>& buf) -> bool {
        int opaque = 0;
        for (int y = 0; y < sz; ++y) {
            for (int x = 0; x < sz; ++x) {
                uint8_t a = buf[(static_cast<size_t>(y) * sz + x) * 4u + 3u];
                if (a > 24u) ++opaque;
                // Ensure outer 1px border stays clean (no clipped fingers/shadows)
                if ((x == 0 || x == sz - 1 || y == 0 || y == sz - 1) && a > 32u) return false;
            }
        }
        float ratio = static_cast<float>(opaque) / static_cast<float>(sz * sz);
        return ratio >= 0.15f && ratio <= 0.75f;
    };

    if (!checkBuffer(open3a) || !checkBuffer(grab3a) || !checkBuffer(open3b)) return false;

    auto diffRatio = [&](const std::vector<uint8_t>& a, const std::vector<uint8_t>& b) -> float {
        int diff = 0;
        for (size_t i = 0; i < static_cast<size_t>(sz) * sz; ++i) {
            size_t o = i * 4u;
            int d = std::abs(static_cast<int>(a[o]) - static_cast<int>(b[o])) +
                    std::abs(static_cast<int>(a[o + 1u]) - static_cast<int>(b[o + 1u])) +
                    std::abs(static_cast<int>(a[o + 2u]) - static_cast<int>(b[o + 2u])) +
                    std::abs(static_cast<int>(a[o + 3u]) - static_cast<int>(b[o + 3u]));
            if (d > 24) ++diff;
        }
        return static_cast<float>(diff) / static_cast<float>(sz * sz);
    };

    return diffRatio(open3a, open3b) > 0.05f && diffRatio(open3a, grab3a) > 0.05f;
}

bool PetWindow::RenderCursorAuditPng(ID2D1Factory* d2d, UINT dpi, const std::wstring& outPngPath) {
    if (!d2d || outPngPath.empty()) return false;
    const int sz = CursorSizeForDpi(dpi);
    const int cols = 8; // 5 grab curls + 3 pet tilts
    const int zoom = 4;
    const int cellW = sz * zoom + 16;
    const int blockH = sz * zoom + sz + 26;
    const int W = cols * cellW + 16;
    const int H = blockH * 4 + 16; // 3a dark, 3a light, 3b dark, 3b light

    std::vector<uint8_t> canvas(static_cast<size_t>(W) * H * 4u, 0u);
    auto fillRect = [&](int rx, int ry, int rw, int rh, uint8_t b, uint8_t g, uint8_t r) {
        for (int y = ry; y < ry + rh && y < H; ++y) {
            for (int x = rx; x < rx + rw && x < W; ++x) {
                if (x < 0 || y < 0) continue;
                uint8_t* p = canvas.data() + (static_cast<size_t>(y) * W + x) * 4u;
                p[0] = b; p[1] = g; p[2] = r; p[3] = 255u;
            }
        }
    };
    auto blit = [&](const std::vector<uint8_t>& src, int dx, int dy, int scale) {
        for (int sy = 0; sy < sz; ++sy) {
            for (int sx = 0; sx < sz; ++sx) {
                const uint8_t* sp = src.data() + (static_cast<size_t>(sy) * sz + sx) * 4u;
                const float invA = 1.0f - (static_cast<float>(sp[3]) / 255.0f);
                for (int zy = 0; zy < scale; ++zy) {
                    int yy = dy + sy * scale + zy;
                    if (yy < 0 || yy >= H) continue;
                    for (int zx = 0; zx < scale; ++zx) {
                        int xx = dx + sx * scale + zx;
                        if (xx < 0 || xx >= W) continue;
                        uint8_t* dp = canvas.data() + (static_cast<size_t>(yy) * W + xx) * 4u;
                        dp[0] = static_cast<uint8_t>((std::min)(255.0f, sp[0] + dp[0] * invA));
                        dp[1] = static_cast<uint8_t>((std::min)(255.0f, sp[1] + dp[1] * invA));
                        dp[2] = static_cast<uint8_t>((std::min)(255.0f, sp[2] + dp[2] * invA));
                        dp[3] = 255u;
                    }
                }
            }
        }
    };

    const float curls[cols] = { 0.0f, 0.25f, 0.50f, 0.75f, 1.0f, 0.20f, 0.20f, 0.20f };
    const float tilts[cols] = { 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, -9.5f, 0.0f, 9.5f };

    fillRect(0, 0, W, H, 0x26, 0x1B, 0x16);
    for (int band = 0; band < 4; ++band) {
        const bool is3b = (band >= 2);
        const bool dark = ((band & 1) == 0);
        const int by = 8 + band * blockH;
        if (dark) fillRect(0, by, W, blockH, 0x26, 0x1B, 0x16);
        else fillRect(0, by, W, blockH, 0xF9, 0xF6, 0xF4);

        // Subtle vertical divider between grab 5 frames and pet 3 frames
        const int divX = 8 + 5 * cellW - 2;
        if (dark) fillRect(divX, by + 6, 2, blockH - 12, 0x52, 0x42, 0x38);
        else fillRect(divX, by + 6, 2, blockH - 12, 0xDC, 0xD2, 0xCC);

        for (int c = 0; c < cols; ++c) {
            std::vector<uint8_t> px;
            if (!RenderCuteHandPixels(d2d, sz, is3b, curls[c], tilts[c], px)) return false;
            const int cx = 8 + c * cellW + 8;
            blit(px, cx, by + 8, zoom);
            blit(px, cx + (sz * zoom - sz) / 2, by + 8 + sz * zoom + 8, 1);
        }
    }

    return SpriteBank::SavePbgraToPngFile(outPngPath, canvas.data(), W, H, W * 4);
}

bool PetWindow::CanTriggerHoverReaction(DWORD nowMs) const {
    if (!_mouseHover || _dragging || IsPopoverVisible() || _hoverEnteredThisVisit) return false;
    if (_engine.HasActiveAction()) return false;
    if (IsGestureInProgressForHover(_strokeFlips, _tickleFlips, _swirlAccumRad)) return false;
    if (_hoverCooldownMs != 0u && (nowMs - _hoverCooldownMs) < 1800u) return false;
    if (_gestureGlobalCooldownMs != 0u && (nowMs - _gestureGlobalCooldownMs) < 2200u) return false;
    if (_strokeCooldownMs != 0u && (nowMs - _strokeCooldownMs) < 2200u) return false;
    if (_tickleCooldownMs != 0u && (nowMs - _tickleCooldownMs) < 2200u) return false;
    if (_swirlCooldownMs != 0u && (nowMs - _swirlCooldownMs) < 2200u) return false;
    return true;
}

bool PetWindow::ProcessSwirlPoint(POINT pt, DWORD nowMs, float s, bool& outSwirlingNow) {
    outSwirlingNow = false;
    const float cx = static_cast<float>(_winW) * 0.50f;
    const float cy = static_cast<float>(_winH) * 0.60f;
    const float dxC = static_cast<float>(pt.x) - cx;
    const float dyC = static_cast<float>(pt.y) - cy;
    const float rad = std::sqrt(dxC * dxC + dyC * dyC);
    const float minRad = 9.0f * s;
    const float maxRad = static_cast<float>((std::max)(_winW, _winH)) * 1.85f;
    if (rad < minRad || rad > maxRad) {
        return false;
    }

    const float angle = std::atan2(dyC, dxC);
    const DWORD gapMs = _swirlHasAngle ? (nowMs - _swirlLastMoveMs) : 0u;
    const bool resetting = (!_swirlHasAngle || gapMs > 650u);
    const float prevAccum = _swirlAccumRad;
    const bool triggeredSwirl = StepCircleSwirlAccum(_swirlLastAngle, angle, _swirlHasAngle, rad, minRad, gapMs, _swirlAccumRad);
    const uint8_t qBit = ClassifySwirlQuadrantBit(dxC, dyC, 4.0f * s);
    if (resetting || (prevAccum != 0.0f && ((prevAccum * _swirlAccumRad) < 0.0f || std::fabs(_swirlAccumRad) < std::fabs(prevAccum) * 0.5f))) {
        _swirlPeakAccumRad = _swirlAccumRad;
        _swirlQuadrantMask = qBit;
        _swirlMinX = _swirlMaxX = pt.x;
        _swirlMinY = _swirlMaxY = pt.y;
        _swirlMidSparkleSent = false;
    } else {
        if ((_swirlAccumRad >= 0.0f && _swirlAccumRad > _swirlPeakAccumRad) ||
            (_swirlAccumRad < 0.0f && _swirlAccumRad < _swirlPeakAccumRad)) {
            _swirlPeakAccumRad = _swirlAccumRad;
        } else if ((_swirlPeakAccumRad > 0.0f && (_swirlPeakAccumRad - _swirlAccumRad) >= 0.55f) ||
                   (_swirlPeakAccumRad < 0.0f && (_swirlAccumRad - _swirlPeakAccumRad) >= 0.55f)) {
            _swirlAccumRad = 0.0f;
            _swirlPeakAccumRad = 0.0f;
            _swirlQuadrantMask = qBit;
            _swirlMinX = _swirlMaxX = pt.x;
            _swirlMinY = _swirlMaxY = pt.y;
            _swirlMidSparkleSent = false;
            _engine.SetSwirlCharge(0.0f, 0.0f);
            _swirlLastAngle = angle;
            _swirlHasAngle = true;
            _swirlLastMoveMs = nowMs;
            return false;
        }
        _swirlQuadrantMask |= qBit;
        if (pt.x < _swirlMinX) _swirlMinX = pt.x;
        if (pt.x > _swirlMaxX) _swirlMaxX = pt.x;
        if (pt.y < _swirlMinY) _swirlMinY = pt.y;
        if (pt.y > _swirlMaxY) _swirlMaxY = pt.y;
    }
    _swirlLastAngle = angle;
    _swirlHasAngle = true;
    _swirlLastMoveMs = nowMs;

    const int spanX = _swirlMaxX - _swirlMinX;
    const int spanY = _swirlMaxY - _swirlMinY;
    const float absAccum = std::fabs(_swirlAccumRad);
    const bool showCharge = ShouldShowSwirlCharge(absAccum, spanX, spanY, _swirlQuadrantMask, s, false);
    const bool fullCircleOk = ShouldShowSwirlCharge(absAccum, spanX, spanY, _swirlQuadrantMask, s, true);

    if (showCharge) {
        const float prog = (std::min)(1.0f, absAccum / 11.4f);
        _engine.SetSwirlCharge(prog, angle);
        outSwirlingNow = true;
    } else {
        _engine.SetSwirlCharge(0.0f, 0.0f);
    }

    if (!_swirlMidSparkleSent && fullCircleOk) {
        _swirlMidSparkleSent = true;
        _engine.EmitSwirlOneCirclePulse(_theme);
        RenderLayeredFrame();
        ApplyTickRate();
    }

    if (triggeredSwirl && fullCircleOk &&
        (_swirlCooldownMs == 0u || (nowMs - _swirlCooldownMs) >= 1800u) &&
        (_gestureGlobalCooldownMs == 0u || (nowMs - _gestureGlobalCooldownMs) >= 300u)) {
        _swirlCooldownMs = nowMs;
        _gestureGlobalCooldownMs = nowMs;
        _hoverEnteredThisVisit = true;
        _activePetCursorUntilMs = nowMs + 280u;
        _petCursorPose = 1;
        _engine.SetSwirlCharge(0.0f, 0.0f);
        ApplyActiveCursor(nowMs);
        CancelHoverEnterTimer();
        ResetTouchGestures();
        _engine.TriggerCircleMagicReaction(_theme);
        RenderLayeredFrame();
        ApplyTickRate();
        return true;
    }
    return false;
}

bool PetWindow::IsPopoverVisible() const {
    return _cb.getPopoverHwnd && _cb.getPopoverHwnd() != nullptr;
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

void PetWindow::ReleaseD2DRigBitmaps() {
    for (int i = 0; i < 2; ++i) {
        if (_dynArmBmps[i]) {
            _dynArmBmps[i]->Release();
            _dynArmBmps[i] = nullptr;
        }
    }
    for (int i = 0; i < kPetRigFrameCount; ++i) {
        if (_rigBmps[i]) {
            _rigBmps[i]->Release();
            _rigBmps[i] = nullptr;
        }
    }
    _gpuRigKey.clear();
}

void PetWindow::ReleaseD2DFrameBitmaps() {
    for (int i = 0; i < kPetStripFrameCount; ++i) {
        if (_frameBmps[i]) {
            _frameBmps[i]->Release();
            _frameBmps[i] = nullptr;
        }
    }
    _gpuSkinKey.clear();
    ReleaseD2DRigBitmaps();
    ReleaseD2DFestivalBitmap();
}

bool PetWindow::EnsureD2DRigBitmaps(const std::wstring& skin, const std::wstring& themePreset, bool syncSkinColor) {
    if (!_rt) return false;
    std::wstring clean = (skin == L"3b") ? L"3b" : L"3a";
    PetSkinSyncSpec spec = GetPetSkinSyncSpec(themePreset, syncSkinColor);
    std::wstring targetKey = clean + L"|" + (spec.enabled ? themePreset : L"orig");
    if (_gpuRigKey == targetKey && _rigBmps[0] != nullptr) return true;

    ReleaseD2DRigBitmaps();
    if (!_sprites.EnsurePetRig(clean, themePreset, syncSkinColor)) {
        _sprites.ReleaseWicFactory();
        return false;
    }
    D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
        96.0f, 96.0f);
    bool allOk = true;
    for (int i = 0; i < kPetRigFrameCount; ++i) {
        const SpriteBuffer* sb = _sprites.GetPetRigFrame(i);
        if (!sb || sb->pbgra.empty()) {
            allOk = false;
            continue;
        }
        if (FAILED(_rt->CreateBitmap(D2D1::SizeU(sb->width, sb->height), sb->pbgra.data(), sb->width * 4, &bp, &_rigBmps[i]))) {
            _rigBmps[i] = nullptr;
            allOk = false;
        }
    }
    for (int sIdx = 0; sIdx < 2; ++sIdx) {
        if (!_dynArmBmps[sIdx]) {
            std::vector<uint32_t> emptyTile(static_cast<size_t>(PetRigAnimator::kArmTileW) * PetRigAnimator::kArmTileH, 0u);
            if (FAILED(_rt->CreateBitmap(
                    D2D1::SizeU(PetRigAnimator::kArmTileW, PetRigAnimator::kArmTileH),
                    emptyTile.data(),
                    PetRigAnimator::kArmTileW * 4,
                    &bp,
                    &_dynArmBmps[sIdx]))) {
                _dynArmBmps[sIdx] = nullptr;
            }
        }
    }
    _sprites.ReleasePetRigCpuBuffers();
    _sprites.ReleaseWicFactory();
    if (allOk) _gpuRigKey = targetKey;
    return _rigBmps[0] != nullptr;
}

void PetWindow::ResetRawKeyState() {
    _pressedKeys.fill(false);
    _pressedKeyTicks.fill(0);
    _lShiftDown = false;
    _rShiftDown = false;
    _ctrlDown = false;
    _altDown = false;
    _winDown = false;
    _focusedIsPassword = false;
    _lastPwdCheckFg = nullptr;
    _lastPwdCheckTick = 0;
}

bool PetWindow::IsPrivacyProcessName(const wchar_t* exeName) {
    if (!exeName || exeName[0] == L'\0') return false;
    static const wchar_t* const kPrivacyExes[] = {
        L"1password.exe",
        L"bitwarden.exe",
        L"keepass.exe",
        L"keepassxc.exe",
        L"enpass.exe",
        L"dashlane.exe",
        L"lastpass.exe",
        L"roboform.exe",
        L"protonpass.exe",
        L"credentialuibroker.exe"
    };
    const wchar_t* base = exeName;
    for (const wchar_t* p = exeName; *p != L'\0'; ++p) {
        if (*p == L'\\' || *p == L'/') base = p + 1;
    }
    for (size_t i = 0; i < ARRAYSIZE(kPrivacyExes); ++i) {
        if (EqualsIgnoreCase(base, kPrivacyExes[i])) return true;
    }
    return false;
}

bool PetWindow::IsFocusedControlPassword(bool forceRefresh) {
    ULONGLONG now = GetTickCount64();
    HWND fg = GetForegroundWindow();
    if (!forceRefresh && fg == _lastPwdCheckFg && (now - _lastPwdCheckTick) < 350ULL) {
        return _focusedIsPassword;
    }
    _lastPwdCheckFg = fg;
    _lastPwdCheckTick = now;
    _focusedIsPassword = false;

    if (!fg) return false;

    DWORD fgPid = 0;
    DWORD fgTid = GetWindowThreadProcessId(fg, &fgPid);
    if (fgPid != 0) {
        HANDLE hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, fgPid);
        if (hProc) {
            wchar_t imgPath[MAX_PATH]{};
            DWORD imgLen = MAX_PATH;
            if (QueryFullProcessImageNameW(hProc, 0, imgPath, &imgLen) && imgLen > 0) {
                if (IsPrivacyProcessName(imgPath)) {
                    CloseHandle(hProc);
                    _focusedIsPassword = true;
                    return true;
                }
            }
            CloseHandle(hProc);
        }
    }

    GUITHREADINFO gti{};
    gti.cbSize = sizeof(gti);
    if (fgTid != 0 && GetGUIThreadInfo(fgTid, &gti) && gti.hwndFocus) {
        LONG style = GetWindowLongW(gti.hwndFocus, GWL_STYLE);
        wchar_t cls[64]{};
        GetClassNameW(gti.hwndFocus, cls, 64);
        if ((EqualsIgnoreCase(cls, L"Edit") || ContainsIgnoreCase(cls, L"Edit")) && (style & ES_PASSWORD) != 0) {
            _focusedIsPassword = true;
            return true;
        }
        DWORD_PTR pwChar = 0;
        if (SendMessageTimeoutW(gti.hwndFocus, EM_GETPASSWORDCHAR, 0, 0, SMTO_ABORTIFHUNG, 15, &pwChar) != 0 && pwChar != 0) {
            _focusedIsPassword = true;
            return true;
        }
    }
    return false;
}

bool PetWindow::ClassifyRawKey(
    USHORT makeCode,
    USHORT flags,
    bool shiftDown,
    bool capsOn,
    bool suppressChars,
    bool maskPassword,
    RawKeyStrike& outStrike) {
    outStrike = RawKeyStrike{};
    const bool isBreak = (flags & RI_KEY_BREAK) != 0;
    const bool isE0 = (flags & RI_KEY_E0) != 0;
    const bool isE1 = (flags & RI_KEY_E1) != 0;
    if (isBreak || isE1 || makeCode == 0) return false;

    // Ignore pure modifier holds (Shift, Ctrl, Alt, Win, Menu)
    if (makeCode == 0x2A || makeCode == 0x36 || makeCode == 0x1D || makeCode == 0x38 ||
        makeCode == 0x5B || makeCode == 0x5C || makeCode == 0x5D) {
        return false;
    }

    auto setChar = [&](wchar_t ch, bool special) {
        outStrike.label[0] = ch;
        outStrike.label[1] = L'\0';
        outStrike.isSpecial = special;
    };
    auto setLetter = [&](wchar_t lower) {
        wchar_t ch = (shiftDown != capsOn) ? static_cast<wchar_t>(lower - L'a' + L'A') : lower;
        setChar(ch, false);
    };
    auto setPair = [&](wchar_t base, wchar_t shifted) {
        setChar(shiftDown ? shifted : base, false);
    };

    // Extended E0 keys (arrows, delete, numpad enter, numpad slash)
    if (isE0) {
        switch (makeCode) {
            case 0x48: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 3; outStrike.colNorm = 13.0f / 15.0f; outStrike.widthNorm = 1.0f / 15.0f; outStrike.finger = FingerSlot::Ring;  setChar(L'↑', true); break;
            case 0x50: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 4; outStrike.colNorm = 13.0f / 15.0f; outStrike.widthNorm = 1.0f / 15.0f; outStrike.finger = FingerSlot::Ring;  setChar(L'↓', true); break;
            case 0x4B: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 4; outStrike.colNorm = 12.0f / 15.0f; outStrike.widthNorm = 1.0f / 15.0f; outStrike.finger = FingerSlot::Middle; setChar(L'←', true); break;
            case 0x4D: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 4; outStrike.colNorm = 14.0f / 15.0f; outStrike.widthNorm = 1.0f / 15.0f; outStrike.finger = FingerSlot::Pinky; setChar(L'→', true); break;
            case 0x53: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 0; outStrike.colNorm = 14.0f / 15.0f; outStrike.widthNorm = 2.0f / 15.0f; outStrike.finger = FingerSlot::Pinky; setChar(L'⌫', true); break;
            case 0x1C: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 2; outStrike.colNorm = 13.875f / 15.0f; outStrike.widthNorm = 2.25f / 15.0f; outStrike.finger = FingerSlot::Pinky; setChar(L'↵', true); break;
            case 0x35: outStrike.zone = KeyStrikeZone::Right; outStrike.row = 3; outStrike.colNorm = 12.25f / 15.0f; outStrike.widthNorm = 1.0f / 15.0f; outStrike.finger = FingerSlot::Pinky; setChar(L'/', false); break;
            default:
                outStrike.zone = KeyStrikeZone::Right;
                outStrike.row = 4;
                outStrike.colNorm = 0.78f;
                outStrike.widthNorm = 1.0f / 15.0f;
                outStrike.finger = FingerSlot::Ring;
                break;
        }
    } else {
        switch (makeCode) {
            // Row 0: ` 1..0 - = Backspace
            case 0x29: outStrike = { KeyStrikeZone::Left,  0, 0.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'`', L'~'); break;
            case 0x02: outStrike = { KeyStrikeZone::Left,  0, 1.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'1', L'!'); break;
            case 0x03: outStrike = { KeyStrikeZone::Left,  0, 2.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setPair(L'2', L'@'); break;
            case 0x04: outStrike = { KeyStrikeZone::Left,  0, 3.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setPair(L'3', L'#'); break;
            case 0x05: outStrike = { KeyStrikeZone::Left,  0, 4.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setPair(L'4', L'$'); break;
            case 0x06: outStrike = { KeyStrikeZone::Left,  0, 5.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setPair(L'5', L'%'); break;
            case 0x07: outStrike = { KeyStrikeZone::Right, 0, 6.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setPair(L'6', L'^'); break;
            case 0x08: outStrike = { KeyStrikeZone::Right, 0, 7.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setPair(L'7', L'&'); break;
            case 0x09: outStrike = { KeyStrikeZone::Right, 0, 8.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setPair(L'8', L'*'); break;
            case 0x0A: outStrike = { KeyStrikeZone::Right, 0, 9.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setPair(L'9', L'('); break;
            case 0x0B: outStrike = { KeyStrikeZone::Right, 0, 10.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'0', L')'); break;
            case 0x0C: outStrike = { KeyStrikeZone::Right, 0, 11.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'-', L'_'); break;
            case 0x0D: outStrike = { KeyStrikeZone::Right, 0, 12.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'=', L'+'); break;
            case 0x0E: outStrike = { KeyStrikeZone::Right, 0, 14.0f / 15.0f, 2.0f / 15.0f, FingerSlot::Pinky };  setChar(L'⌫', true); break;

            // Row 1: Tab Q..P [ ] backslash
            case 0x0F: outStrike = { KeyStrikeZone::Left,  1, 0.75f  / 15.0f, 1.5f / 15.0f, FingerSlot::Pinky };  setChar(L'⇥', true); break;
            case 0x10: outStrike = { KeyStrikeZone::Left,  1, 2.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setLetter(L'q'); break;
            case 0x11: outStrike = { KeyStrikeZone::Left,  1, 3.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setLetter(L'w'); break;
            case 0x12: outStrike = { KeyStrikeZone::Left,  1, 4.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setLetter(L'e'); break;
            case 0x13: outStrike = { KeyStrikeZone::Left,  1, 5.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'r'); break;
            case 0x14: outStrike = { KeyStrikeZone::Left,  1, 6.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L't'); break;
            case 0x15: outStrike = { KeyStrikeZone::Right, 1, 7.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'y'); break;
            case 0x16: outStrike = { KeyStrikeZone::Right, 1, 8.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'u'); break;
            case 0x17: outStrike = { KeyStrikeZone::Right, 1, 9.0f   / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setLetter(L'i'); break;
            case 0x18: outStrike = { KeyStrikeZone::Right, 1, 10.0f  / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setLetter(L'o'); break;
            case 0x19: outStrike = { KeyStrikeZone::Right, 1, 11.0f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setLetter(L'p'); break;
            case 0x1A: outStrike = { KeyStrikeZone::Right, 1, 12.0f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'[', L'{'); break;
            case 0x1B: outStrike = { KeyStrikeZone::Right, 1, 13.0f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L']', L'}'); break;
            case 0x2B: outStrike = { KeyStrikeZone::Right, 1, 14.25f / 15.0f, 1.5f / 15.0f, FingerSlot::Pinky };  setPair(L'\\', L'|'); break;

            // Row 2: Caps A..L ; ' Enter
            case 0x3A: outStrike = { KeyStrikeZone::Left,  2, 0.875f  / 15.0f, 1.75f / 15.0f, FingerSlot::Pinky }; break;
            case 0x1E: outStrike = { KeyStrikeZone::Left,  2, 2.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Pinky };  setLetter(L'a'); break;
            case 0x1F: outStrike = { KeyStrikeZone::Left,  2, 3.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Ring };   setLetter(L's'); break;
            case 0x20: outStrike = { KeyStrikeZone::Left,  2, 4.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Middle }; setLetter(L'd'); break;
            case 0x21: outStrike = { KeyStrikeZone::Left,  2, 5.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Index };  setLetter(L'f'); break;
            case 0x22: outStrike = { KeyStrikeZone::Left,  2, 6.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Index };  setLetter(L'g'); break;
            case 0x23: outStrike = { KeyStrikeZone::Right, 2, 7.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Index };  setLetter(L'h'); break;
            case 0x24: outStrike = { KeyStrikeZone::Right, 2, 8.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Index };  setLetter(L'j'); break;
            case 0x25: outStrike = { KeyStrikeZone::Right, 2, 9.25f   / 15.0f, 1.0f  / 15.0f, FingerSlot::Middle }; setLetter(L'k'); break;
            case 0x26: outStrike = { KeyStrikeZone::Right, 2, 10.25f  / 15.0f, 1.0f  / 15.0f, FingerSlot::Ring };   setLetter(L'l'); break;
            case 0x27: outStrike = { KeyStrikeZone::Right, 2, 11.25f  / 15.0f, 1.0f  / 15.0f, FingerSlot::Pinky };  setPair(L';', L':'); break;
            case 0x28: outStrike = { KeyStrikeZone::Right, 2, 12.25f  / 15.0f, 1.0f  / 15.0f, FingerSlot::Pinky };  setPair(L'\'', L'"'); break;
            case 0x1C: outStrike = { KeyStrikeZone::Right, 2, 13.875f / 15.0f, 2.25f / 15.0f, FingerSlot::Pinky };  setChar(L'↵', true); break;

            // Row 3: Z..M , . /
            case 0x2C: outStrike = { KeyStrikeZone::Left,  3, 2.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setLetter(L'z'); break;
            case 0x2D: outStrike = { KeyStrikeZone::Left,  3, 3.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setLetter(L'x'); break;
            case 0x2E: outStrike = { KeyStrikeZone::Left,  3, 4.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setLetter(L'c'); break;
            case 0x2F: outStrike = { KeyStrikeZone::Left,  3, 5.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'v'); break;
            case 0x30: outStrike = { KeyStrikeZone::Left,  3, 6.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'b'); break;
            case 0x31: outStrike = { KeyStrikeZone::Right, 3, 7.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'n'); break;
            case 0x32: outStrike = { KeyStrikeZone::Right, 3, 8.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setLetter(L'm'); break;
            case 0x33: outStrike = { KeyStrikeZone::Right, 3, 9.75f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setPair(L',', L'<'); break;
            case 0x34: outStrike = { KeyStrikeZone::Right, 3, 10.75f / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setPair(L'.', L'>'); break;
            case 0x35: outStrike = { KeyStrikeZone::Right, 3, 11.75f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setPair(L'/', L'?'); break;

            // Row 4: Space (single right paw thumb press, centered Spacebar highlight)
            case 0x39: outStrike = { KeyStrikeZone::Right, 4, 7.5f / 15.0f, 6.0f / 15.0f, FingerSlot::Thumb }; setChar(L'␣', true); break;

            // Numpad digits & operators mapped onto top-row numbers / punctuation
            case 0x47: outStrike = { KeyStrikeZone::Right, 0, 7.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setChar(L'7', false); break;
            case 0x48: outStrike = { KeyStrikeZone::Right, 0, 8.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setChar(L'8', false); break;
            case 0x49: outStrike = { KeyStrikeZone::Right, 0, 9.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setChar(L'9', false); break;
            case 0x4A: outStrike = { KeyStrikeZone::Right, 0, 11.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setChar(L'-', false); break;
            case 0x4B: outStrike = { KeyStrikeZone::Left,  0, 4.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setChar(L'4', false); break;
            case 0x4C: outStrike = { KeyStrikeZone::Left,  0, 5.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setChar(L'5', false); break;
            case 0x4D: outStrike = { KeyStrikeZone::Right, 0, 6.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Index };  setChar(L'6', false); break;
            case 0x4E: outStrike = { KeyStrikeZone::Right, 0, 12.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setChar(L'+', false); break;
            case 0x4F: outStrike = { KeyStrikeZone::Left,  0, 1.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setChar(L'1', false); break;
            case 0x50: outStrike = { KeyStrikeZone::Left,  0, 2.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };   setChar(L'2', false); break;
            case 0x51: outStrike = { KeyStrikeZone::Left,  0, 3.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setChar(L'3', false); break;
            case 0x52: outStrike = { KeyStrikeZone::Right, 0, 10.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky };  setChar(L'0', false); break;
            case 0x53: outStrike = { KeyStrikeZone::Right, 3, 10.75f / 15.0f, 1.0f / 15.0f, FingerSlot::Ring };  setChar(L'.', false); break;
            case 0x37: outStrike = { KeyStrikeZone::Right, 0, 8.5f  / 15.0f, 1.0f / 15.0f, FingerSlot::Middle }; setChar(L'*', false); break;

            // Function keys / Escape / other non-char keys: animate paw cleanly without floating char
            case 0x01: outStrike = { KeyStrikeZone::Left, 0, 0.5f / 15.0f, 1.0f / 15.0f, FingerSlot::Pinky }; break;
            default:
                outStrike = { KeyStrikeZone::Right, 2, 0.55f, 1.0f / 15.0f, FingerSlot::Middle };
                break;
        }
    }

    if (suppressChars) {
        outStrike.label[0] = L'\0';
        outStrike.isMasked = false;
    } else if (maskPassword && !outStrike.isSpecial && outStrike.label[0] != L'\0') {
        outStrike.label[0] = L'•';
        outStrike.label[1] = L'\0';
        outStrike.isMasked = true;
    }
    return true;
}

void PetWindow::UpdateRawInputRegistration() {
    if (!_hwnd) return;
    bool wantReg = (SanitizePetTypingSyncMode(_state.petTypingSyncMode) == L"raw_input") &&
                   (SanitizePetIdleFreq(_state.petIdleFreq) != L"off");
    if (wantReg == _rawInputRegistered) return;

    RAWINPUTDEVICE rid{};
    rid.usUsagePage = 0x01; // Generic Desktop Controls
    rid.usUsage = 0x06;     // Keyboard
    if (wantReg) {
        rid.dwFlags = RIDEV_INPUTSINK;
        rid.hwndTarget = _hwnd;
    } else {
        rid.dwFlags = RIDEV_REMOVE;
        rid.hwndTarget = nullptr;
        ResetRawKeyState();
    }
    if (RegisterRawInputDevices(&rid, 1, sizeof(rid)) == TRUE) {
        _rawInputRegistered = wantReg;
    }
}

void PetWindow::ReleaseD2DSurface() {
    ReleaseD2DFrameBitmaps();
    if (_keyCharFmt) { _keyCharFmt->Release(); _keyCharFmt = nullptr; }
    if (_bubbleFmt)  { _bubbleFmt->Release();  _bubbleFmt = nullptr; }
    if (_partFmt)    { _partFmt->Release();    _partFmt = nullptr; }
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
    float kcDip = std::max(7.2f, 8.6f * (static_cast<float>(wPx) / 108.0f));
    if (SUCCEEDED(_dwrite->CreateTextFormat(
            L"Microsoft YaHei UI", nullptr,
            DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
            kcDip, L"zh-CN", &_keyCharFmt)) && _keyCharFmt) {
        _keyCharFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
        _keyCharFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        _keyCharFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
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
    if (!_state.petGestureHintShown && !_state.HasActiveUpdateNotice()) {
        _gestureHintVisible = true;
        _gestureHintStartMs = GetTickCount();
        _state.petGestureHintShown = true;
        _engine.TriggerAction(PetExpr::Wave, _theme, true);
        if (_cb.onGestureHintShown) _cb.onGestureHintShown();
    }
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
    UpdateRawInputRegistration();
    ApplyTickRate();
}

void PetWindow::StopAndDestroy() {
    if (_hwnd) {
        _state.petTypingSyncMode = L"candidate_only";
        UpdateRawInputRegistration();
        KillTimer(_hwnd, kTimerPetTick);
        KillTimer(_hwnd, kTimerSaveSize);
        CancelHoverEnterTimer();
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
        ReleaseCustomCursors();
        ReleaseD2DSurface();
        DestroyWindow(_hwnd);
        _hwnd = nullptr;
    } else {
        ReleaseCustomCursors();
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
    bool typingModeChanged = (SanitizePetTypingSyncMode(_state.petTypingSyncMode) != SanitizePetTypingSyncMode(state.petTypingSyncMode));
    bool festToggleChanged = (_state.petFestivalEggEnabled != state.petFestivalEggEnabled);
    bool dockChanged = (_state.petEdgeDock != state.petEdgeDock);
    bool posChanged  = (_state.petPosX != state.petPosX || _state.petPosY != state.petPosY);
    int oldSz = SanitizePetSizePx(_state.petSizePx);
    int newSz = SanitizePetSizePx(state.petSizePx);
    _state = state;
    _state.petSizePx = newSz;
    _state.petCostume = SanitizePetCostume(_state.petCostume);
    _state.petIdleFreq = SanitizePetIdleFreq(_state.petIdleFreq);
    _state.petTypingSyncMode = SanitizePetTypingSyncMode(_state.petTypingSyncMode);
    _theme = theme;
    if (_hwnd) {
        if (skinChanged || colorChanged) {
            ReleaseD2DFrameBitmaps();
        }
        if (skinChanged) {
            ReleaseCustomCursors();
            EnsureCustomCursors(_dpi, Is3bSkin(_state.petSkin));
            if (_mouseHover || _dragging) ApplyActiveCursor(GetTickCount());
        }
        if (idleFreqChanged) {
            _engine.SetIdleFreq(ParsePetIdleFreq(_state.petIdleFreq));
        }
        if (idleFreqChanged || typingModeChanged) {
            UpdateRawInputRegistration();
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
        CancelHoverEnterTimer();
        if (_curIntervalMs != 0) {
            KillTimer(_hwnd, kTimerPetTick);
            _curIntervalMs = 0;
        }
        return;
    }

    DWORD now = GetTickCount();
    bool inEdgeDelay = (dockSide != 0 && !cursorInHotZone && _lastInHotZoneMs != 0 && (now - _lastInHotZoneMs) < 180u);

    UINT desired = 166u;
    bool cursorAnimating = (_dragging && _cursorCurl < 0.999f) || (!_dragging && _cursorCurl > 0.001f) || (now < _activePetCursorUntilMs);
    bool swirlAnimating = (_engine.SwirlChargeVisual() > 0.01f) || (_swirlHasAngle && std::fabs(_swirlAccumRad) >= 1.0f);
    if (_engine.IsEdgePeekTransitioning(wantPeek) || cursorAnimating || swirlAnimating || _engine.IsHighFpsRigActive()) {
        desired = 16u;
    } else if (_engine.IsBurstActive() || _dragging || _mouseHover || inEdgeDelay || _updateBubbleVisible || _gestureHintVisible) {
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
    if (_gestureHintVisible && (now - _gestureHintStartMs) >= 4500u) {
        _gestureHintVisible = false;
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
    StepCursorAnimation(dt, now);
    if (!_dragging && !IsPopoverVisible() && _swirlHasAngle && std::fabs(_swirlAccumRad) >= 1.0f) {
        if ((now - _swirlLastMoveMs) > 650u) {
            _swirlHasAngle = false;
            _swirlAccumRad = 0.0f;
            _swirlMidSparkleSent = false;
            _engine.SetSwirlCharge(0.0f, 0.0f);
        } else if (!_mouseHover) {
            POINT scr{};
            if (GetCursorPos(&scr) && ScreenToClient(_hwnd, &scr)) {
                bool dummySwirl = false;
                if (ProcessSwirlPoint(scr, now, ScaleFromDpi(_dpi), dummySwirl)) {
                    return;
                }
            }
        }
    } else if (!_swirlHasAngle || std::fabs(_swirlAccumRad) < 1.8f) {
        _engine.SetSwirlCharge(0.0f, 0.0f);
    }
    bool useCandidateMode = (SanitizePetTypingSyncMode(_state.petTypingSyncMode) == L"candidate_only") || !_rawInputRegistered;
    if (useCandidateMode) {
        bool typingCand = (!_dragging && SanitizePetIdleFreq(_state.petIdleFreq) != L"off")
            ? ProbeWeaselCandidateVisible(now)
            : false;
        if (typingCand && _lastWeaselIoOps > _lastIoStrikeOps) {
            _lastIoStrikeOps = _lastWeaselIoOps;
            ++_ioFallbackStrikeSeq;
            RawKeyStrike fb{};
            bool left = ((_ioFallbackStrikeSeq & 1u) == 0u);
            fb.zone = left ? KeyStrikeZone::Left : KeyStrikeZone::Right;
            fb.row = 2;
            fb.colNorm = left ? (0.20f + 0.14f * static_cast<float>(_ioFallbackStrikeSeq % 3u)) : (0.58f + 0.14f * static_cast<float>(_ioFallbackStrikeSeq % 3u));
            fb.widthNorm = 1.0f / 15.0f;
            fb.finger = left ? FingerSlot::Index : FingerSlot::Middle;
            _engine.OnTypingKeyStrike(fb, Is3bSkin(_state.petSkin), !_dragging, _theme);
        }
        _engine.UpdateTypingActivity(typingCand, dt, !_dragging, _theme);
    }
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
    EnsureD2DRigBitmaps(_state.petSkin, _state.themePreset, _state.petSyncSkinColor);
    if (_activeFestival != PetFestival::None) {
        EnsureD2DFestivalBitmap(_state.petSkin, _activeFestival, _state.themePreset, _state.petSyncSkinColor);
    }

    RECT rc{ 0, 0, _dibW, _dibH };
    _rt->BindDC(_memDc, &rc);
    _rt->BeginDraw();
    _rt->Clear(D2D1::ColorF(0, 0, 0, 0));
    _engine.Render(_rt, _frameBmps, _festBmp, static_cast<float>(_dibW), static_cast<float>(_dibH), _theme, _brush, _partFmt, true, _rigBmps, Is3bSkin(_state.petSkin), _keyCharFmt, _sprites.GetRigArmPatch(true), _sprites.GetRigArmPatch(false), _dynArmBmps);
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
    } else if (_gestureHintVisible) {
        float gAlpha = 1.0f;
        DWORD el = GetTickCount() - _gestureHintStartMs;
        if (el >= 4500u) gAlpha = 0.0f;
        else if (el > 4000u) gAlpha = 1.0f - static_cast<float>(el - 4000u) / 500.0f;
        if (gAlpha > 0.01f) {
            RenderUpdateOverlay(
                _rt, _brush, _bubbleFmt,
                static_cast<float>(_dibW), static_cast<float>(_dibH), _theme,
                false, true, gAlpha, L"摸头·挠痒·转两圈");
        }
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

    ThemedMenuItemData styleParent{ L"桌宠风格", false, false, false, true };
    styleParent.subItems.push_back({ IDM_PET_SHUANG,   { L"白霜 · 温润白毛小狼", false, !is3b, false, true } });
    styleParent.subItems.push_back({ IDM_PET_SONGQING, { L"拾光 · 手绘兜帽小狼", false, is3b, false, true } });

    ThemedMenuItemData sizeParent{ L"显示尺寸", false, false, false, true };
    sizeParent.subItems.push_back({ IDM_PET_SIZE_S, { L"小 (84px)", false, (curSz <= 95), false, true } });
    sizeParent.subItems.push_back({ IDM_PET_SIZE_M, { L"中 (108px · 默认)", false, (curSz > 95 && curSz <= 122), false, true } });
    sizeParent.subItems.push_back({ IDM_PET_SIZE_L, { L"大 (136px)", false, (curSz > 122), false, true } });

    ThemedMenuItemData guideParent{ L"互动手势指南", false, false, false, true };
    guideParent.subItems.push_back({ IDM_PET_GUIDE_HOVER,     { L"移入轻触 · 15 款日常随机表情（点此试看）", false, false, false, true } });
    guideParent.subItems.push_back({ IDM_PET_GUIDE_STROKE,    { L"头部左右轻抚 · 摸头杀（点此试看）", false, false, false, true } });
    guideParent.subItems.push_back({ IDM_PET_GUIDE_TICKLE,    { L"肚皮来回搓动 · 挠痒痒（点此试看）", false, false, false, true } });
    guideParent.subItems.push_back({ IDM_PET_GUIDE_CIRCLE,    { L"绕身转两圈 · 魔法奇装变身（点此试看）", false, false, false, true } });
    guideParent.subItems.push_back({ 0,                       { L"", true, false, false, true } });
    guideParent.subItems.push_back({ IDM_PET_GUIDE_SHORTCUTS, { L"单击面板 · 双击配置 · Ctrl+滚轮缩放", false, false, false, false } });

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
    entries.push_back({ 0,                    std::move(styleParent) });
    entries.push_back({ 0,                    std::move(wardrobeParent) });
    entries.push_back({ 0,                    std::move(freqParent) });
    entries.push_back({ 0,                    std::move(guideParent) });
    entries.push_back({ IDM_PET_FESTIVAL_EGG, { festLabel, false, _state.petFestivalEggEnabled, false, true } });
    entries.push_back({ IDM_PET_SYNC_COLOR,   { syncLabel, false, _state.petSyncSkinColor, false, true } });
    entries.push_back({ 0,                    { L"", true, false, false, true } });
    entries.push_back({ 0,                    std::move(sizeParent) });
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
    else if (cmd == IDM_PET_GUIDE_HOVER) {
        _engine.TriggerHoverReaction(_theme);
        RenderLayeredFrame();
        ApplyTickRate();
    }
    else if (cmd == IDM_PET_GUIDE_STROKE) {
        _engine.TriggerHeadStrokeReaction(_theme);
        RenderLayeredFrame();
        ApplyTickRate();
    }
    else if (cmd == IDM_PET_GUIDE_TICKLE) {
        _engine.TriggerBellyTickleReaction(_theme);
        RenderLayeredFrame();
        ApplyTickRate();
    }
    else if (cmd == IDM_PET_GUIDE_CIRCLE) {
        _engine.TriggerCircleMagicReaction(_theme);
        RenderLayeredFrame();
        ApplyTickRate();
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

        case WM_INPUT: {
            if (_hiddenByFullscreen || _lockedSession || _displayOff || _dragging) return 0;
            if (SanitizePetIdleFreq(_state.petIdleFreq) == L"off" ||
                SanitizePetTypingSyncMode(_state.petTypingSyncMode) != L"raw_input") {
                return 0;
            }
            UINT sz = 0;
            GetRawInputData(reinterpret_cast<HRAWINPUT>(lParam), RID_INPUT, nullptr, &sz, sizeof(RAWINPUTHEADER));
            if (sz == 0 || sz > 256u) return 0;
            BYTE rawBuf[256]{};
            if (GetRawInputData(reinterpret_cast<HRAWINPUT>(lParam), RID_INPUT, rawBuf, &sz, sizeof(RAWINPUTHEADER)) != sz) {
                return 0;
            }
            const RAWINPUT* ri = reinterpret_cast<const RAWINPUT*>(rawBuf);
            if (ri->header.dwType == RIM_TYPEKEYBOARD) {
                const USHORT makeCode = ri->data.keyboard.MakeCode;
                const USHORT flags = ri->data.keyboard.Flags;
                const bool isBreak = (flags & RI_KEY_BREAK) != 0;
                const bool isE0 = (flags & RI_KEY_E0) != 0;
                const bool isE1 = (flags & RI_KEY_E1) != 0;
                if (!isE1 && makeCode != 0) {
                    const ULONGLONG now = GetTickCount64();
                    // Sync modifier flags (with stale guard against missed breaks)
                    if (makeCode == 0x2A) _lShiftDown = !isBreak;
                    else if (makeCode == 0x36) _rShiftDown = !isBreak;
                    else if (makeCode == 0x1D) _ctrlDown = !isBreak;
                    else if (makeCode == 0x38) _altDown = !isBreak;
                    else if (isE0 && (makeCode == 0x5B || makeCode == 0x5C)) _winDown = !isBreak;
                    else {
                        if (_lShiftDown && (GetAsyncKeyState(VK_LSHIFT) & 0x8000) == 0) _lShiftDown = false;
                        if (_rShiftDown && (GetAsyncKeyState(VK_RSHIFT) & 0x8000) == 0) _rShiftDown = false;
                        if (_ctrlDown && (GetAsyncKeyState(VK_CONTROL) & 0x8000) == 0) _ctrlDown = false;
                        if (_altDown && (GetAsyncKeyState(VK_MENU) & 0x8000) == 0) _altDown = false;
                        if (_winDown && (GetAsyncKeyState(VK_LWIN) & 0x8000) == 0 && (GetAsyncKeyState(VK_RWIN) & 0x8000) == 0) _winDown = false;
                    }

                    const size_t idx = static_cast<size_t>(makeCode & 0xFFu) | (isE0 ? 256u : 0u);
                    if (isBreak) {
                        _pressedKeys[idx] = false;
                        _pressedKeyTicks[idx] = 0;
                        RawKeyStrike rel{};
                        if (ClassifyRawKey(makeCode, static_cast<USHORT>(flags & ~RI_KEY_BREAK), false, false, true, false, rel)) {
                            _engine.OnTypingKeyRelease(rel.zone);
                        }
                    } else {
                        const bool isRepeat = _pressedKeys[idx] && (now - _pressedKeyTicks[idx] < 10000ULL);
                        _pressedKeys[idx] = true;
                        _pressedKeyTicks[idx] = now;

                        const bool suppressChars = !_state.petTypingShowChars || _ctrlDown || _altDown || _winDown;
                        const bool maskPwd = (!suppressChars) && IsFocusedControlPassword(false);
                        const bool capsOn = (GetKeyState(VK_CAPITAL) & 1) != 0;
                        RawKeyStrike strike{};
                        if (ClassifyRawKey(makeCode, flags, (_lShiftDown || _rShiftDown), capsOn, suppressChars, maskPwd, strike)) {
                            if (isRepeat) {
                                _engine.OnTypingKeyHold(strike, Is3bSkin(_state.petSkin), true, _theme);
                            } else {
                                _engine.OnTypingKeyStrike(strike, Is3bSkin(_state.petSkin), true, _theme);
                            }
                            ApplyTickRate();
                        }
                    }
                }
            }
            return 0;
        }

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
            } else if (wParam == kTimerHoverEnter) {
                CancelHoverEnterTimer();
                if (_mouseHover && !_dragging && !IsPopoverVisible() && !_hoverEnteredThisVisit) {
                    if (_engine.PeekProgress() >= 0.20f) {
                        SetTimer(_hwnd, kTimerHoverEnter, 140, nullptr);
                        _hoverTimerArmed = true;
                    } else {
                        DWORD now = GetTickCount();
                        if (CanTriggerHoverReaction(now)) {
                            _hoverEnteredThisVisit = true;
                            _hoverCooldownMs = now;
                            _engine.TriggerHoverReaction(_theme);
                            RenderLayeredFrame();
                            ApplyTickRate();
                        }
                    }
                }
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
                ResetRawKeyState();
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
                    if (_displayOff) ResetRawKeyState();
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
                ReleaseCustomCursors();
                EnsureCustomCursors(_dpi, Is3bSkin(_state.petSkin));
                UpdateWindowSizeFromState(false, false);
                RenderLayeredFrame();
            }
            return 0;
        }

        case WM_SETCURSOR:
            if (LOWORD(lParam) == HTCLIENT) {
                EnsureCustomCursors(_dpi, Is3bSkin(_state.petSkin));
                HCURSOR cur = SelectActiveCursor(GetTickCount());
                SetCursor(cur ? cur : LoadCursorW(nullptr, IDC_HAND));
                _lastAppliedCursor = cur;
                return TRUE;
            }
            return DefWindowProcW(_hwnd, msg, wParam, lParam);

        case WM_MOUSEMOVE: {
            if (!_trackingLeave) {
                TRACKMOUSEEVENT tme{ sizeof(tme), TME_LEAVE, _hwnd, 0 };
                TrackMouseEvent(&tme);
                _trackingLeave = true;
            }
            _lastInHotZoneMs = GetTickCount();
            POINT ptMove{ static_cast<short>(LOWORD(lParam)), static_cast<short>(HIWORD(lParam)) };
            if (!_mouseHover) {
                DWORD enterNow = GetTickCount();
                _mouseHover = true;
                if (ShouldResetHoverVisitAfterLeave(_lastMouseLeaveMs, enterNow)) {
                    _hoverEnteredThisVisit = false;
                }
                _hoverSettlePt = ptMove;
                if (CanTriggerHoverReaction(enterNow)) {
                    SetTimer(_hwnd, kTimerHoverEnter, 190, nullptr);
                    _hoverTimerArmed = true;
                }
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
                if (IsPopoverVisible()) {
                    CancelHoverEnterTimer();
                    ResetTouchGestures();
                    return 0;
                }
                POINT pt = ptMove;
                DWORD now = GetTickCount();
                float s = ScaleFromDpi(_dpi);
                float cx = static_cast<float>(_winW) * 0.5f;
                float normX = std::max(-1.0f, std::min(1.0f, (static_cast<float>(pt.x) - cx) / std::max(1.0f, cx)));
                _engine.SetHoverTilt(normX * 5.5f);

                // Priority 1: Wide-area 2-circle swirl gesture -> progressive vector magic halo + 1-circle pulse + costume transform
                bool swirlingNow = false;
                if (ProcessSwirlPoint(pt, now, s, swirlingNow)) {
                    return 0;
                }

                if (_hoverTimerArmed) {
                    if (_strokeFlips >= 2 || _tickleFlips >= 2 || swirlingNow || _engine.HasActiveAction()) {
                        CancelHoverEnterTimer();
                        _hoverEnteredThisVisit = true;
                    } else if (std::abs(pt.x - _hoverSettlePt.x) + std::abs(pt.y - _hoverSettlePt.y) >= static_cast<int>(20.0f * s)) {
                        _hoverSettlePt = pt;
                        SetTimer(_hwnd, kTimerHoverEnter, 190, nullptr);
                    }
                }

                if (swirlingNow) {
                    _strokeHasPos = false;
                    _strokeFlips = 0;
                    _strokeAccumPx = 0;
                    _strokeLastDir = 0;
                    _tickleHasPos = false;
                    _tickleFlips = 0;
                    _tickleAccumPx = 0;
                    _tickleLastDirX = 0;
                    _tickleLastDirY = 0;
                    return 0;
                }

                // Priority 2: Anatomical Head Stroke (22%..66%) vs Belly Tickle (66%..96%)
                PetTouchZone zone = ClassifyTouchZone(pt.y, _winH);
                if (zone == PetTouchZone::Head) {
                    _tickleHasPos = false;
                    _tickleFlips = 0;
                    _tickleAccumPx = 0;
                    _tickleLastDirX = 0;
                    _tickleLastDirY = 0;
                    if (_strokeHasPos) {
                        int dx = pt.x - _strokeLastX;
                        if (std::abs(dx) >= 2) {
                            int dir = (dx > 0) ? 1 : -1;
                            if (_strokeLastDir != 0 && dir != _strokeLastDir && (now - _strokeLastFlipMs) < 650u) {
                                ++_strokeFlips;
                            } else if ((now - _strokeLastFlipMs) > 700u) {
                                _strokeFlips = 1;
                                _strokeAccumPx = 0;
                            }
                            _strokeLastDir = dir;
                            _strokeLastFlipMs = now;
                            _strokeAccumPx += std::abs(dx);
                            if (_strokeFlips >= 1) {
                                _engine.SetPetSquish(0.045f);
                                _activePetCursorUntilMs = now + 260u;
                                _petCursorPose = (dir < 0) ? 0 : 2;
                                ApplyActiveCursor(now);
                            }
                            int distReq = static_cast<int>(32.0f * s);
                            if (_strokeFlips >= 2 && _strokeAccumPx >= distReq &&
                                (_strokeCooldownMs == 0 || (now - _strokeCooldownMs) >= 1400u) &&
                                (_gestureGlobalCooldownMs == 0 || (now - _gestureGlobalCooldownMs) >= 300u)) {
                                _strokeCooldownMs = now;
                                _gestureGlobalCooldownMs = now;
                                _hoverEnteredThisVisit = true;
                                _activePetCursorUntilMs = now + 320u;
                                _petCursorPose = (dir < 0) ? 0 : 2;
                                ApplyActiveCursor(now);
                                CancelHoverEnterTimer();
                                ResetTouchGestures();
                                _engine.TriggerHeadStrokeReaction(_theme);
                                RenderLayeredFrame();
                                ApplyTickRate();
                            }
                        }
                    }
                    _strokeLastX = pt.x;
                    _strokeHasPos = true;
                } else if (zone == PetTouchZone::Belly) {
                    _strokeHasPos = false;
                    _strokeFlips = 0;
                    _strokeAccumPx = 0;
                    _strokeLastDir = 0;
                    if (_tickleHasPos) {
                        int dx = pt.x - _tickleLastX;
                        int dy = pt.y - _tickleLastY;
                        int dirX = (std::abs(dx) >= 2) ? ((dx > 0) ? 1 : -1) : 0;
                        int dirY = (std::abs(dy) >= 2) ? ((dy > 0) ? 1 : -1) : 0;
                        if (dirX != 0 || dirY != 0) {
                            bool flipped = false;
                            if (dirX != 0 && _tickleLastDirX != 0 && dirX != _tickleLastDirX) flipped = true;
                            if (dirY != 0 && _tickleLastDirY != 0 && dirY != _tickleLastDirY) flipped = true;
                            if (flipped && (now - _tickleLastFlipMs) < 550u) {
                                ++_tickleFlips;
                            } else if ((now - _tickleLastFlipMs) > 650u) {
                                _tickleFlips = 1;
                                _tickleAccumPx = 0;
                            }
                            if (dirX != 0) _tickleLastDirX = dirX;
                            if (dirY != 0) _tickleLastDirY = dirY;
                            if (flipped || _tickleFlips == 1) _tickleLastFlipMs = now;
                            _tickleAccumPx += std::abs(dx) + std::abs(dy);
                            if (_tickleFlips >= 1) {
                                _activePetCursorUntilMs = now + 260u;
                                _petCursorPose = (dirX < 0) ? 0 : ((dirX > 0) ? 2 : ((_tickleFlips & 1) ? 0 : 2));
                                ApplyActiveCursor(now);
                                _engine.SetHoverTilt(static_cast<float>(dirX != 0 ? dirX : 1) * 4.5f);
                            }
                            int distReq = static_cast<int>(26.0f * s);
                            if (_tickleFlips >= 2 && _tickleAccumPx >= distReq &&
                                (_tickleCooldownMs == 0 || (now - _tickleCooldownMs) >= 1400u) &&
                                (_gestureGlobalCooldownMs == 0 || (now - _gestureGlobalCooldownMs) >= 300u)) {
                                _tickleCooldownMs = now;
                                _gestureGlobalCooldownMs = now;
                                _hoverEnteredThisVisit = true;
                                _activePetCursorUntilMs = now + 320u;
                                _petCursorPose = (dirX < 0) ? 0 : ((dirX > 0) ? 2 : ((_tickleFlips & 1) ? 0 : 2));
                                ApplyActiveCursor(now);
                                CancelHoverEnterTimer();
                                ResetTouchGestures();
                                _engine.TriggerBellyTickleReaction(_theme);
                                RenderLayeredFrame();
                                ApplyTickRate();
                            }
                        }
                    }
                    _tickleLastX = pt.x;
                    _tickleLastY = pt.y;
                    _tickleHasPos = true;
                } else {
                    _strokeHasPos = false;
                    _strokeFlips = 0;
                    _strokeAccumPx = 0;
                    _strokeLastDir = 0;
                    _tickleHasPos = false;
                    _tickleFlips = 0;
                    _tickleAccumPx = 0;
                    _tickleLastDirX = 0;
                    _tickleLastDirY = 0;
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
            _lastMouseLeaveMs = GetTickCount();
            _activePetCursorUntilMs = 0;
            _lastAppliedCursor = nullptr;
            CancelHoverEnterTimer();
            // Keep swirl tracker & _hoverEnteredThisVisit alive across brief edge-grazes!
            _strokeHasPos = false;
            _strokeFlips = 0;
            _strokeAccumPx = 0;
            _strokeLastDir = 0;
            _tickleHasPos = false;
            _tickleFlips = 0;
            _tickleAccumPx = 0;
            _tickleLastDirX = 0;
            _tickleLastDirY = 0;
            if (IsCursorInEdgeHotZone()) {
                _lastInHotZoneMs = GetTickCount();
            }
            ApplyTickRate();
            return 0;

        case WM_LBUTTONDOWN: {
            CancelHoverEnterTimer();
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
            _cursorCurl = (std::max)(_cursorCurl, 0.22f);
            ApplyActiveCursor(nowMs);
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
                    CancelHoverEnterTimer();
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
            CancelHoverEnterTimer();
            if (_cb.onDismissPopover) _cb.onDismissPopover();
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
    UINT dpi,
    const wchar_t* bubbleTextOverride,
    float auditSwirlProgress) {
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
        if (auditSwirlProgress > 0.01f) {
            eng.SetAuditSwirlCharge(auditSwirlProgress, -1.5707963f + auditSwirlProgress * 6.2831853f, auditSwirlProgress >= 0.50f);
        }
        RECT rc{ 0, 0, w, h };
        rt->BindDC(mDc, &rc);
        rt->BeginDraw();
        rt->Clear(ToD2D(theme.windowBg));
        eng.Render(rt, bmps, festBmp, static_cast<float>(w), static_cast<float>(h), theme, br, pFmt, true);
        if (showUpdateBadge || showUpdateBubble) {
            std::wstring bTxt = (bubbleTextOverride && bubbleTextOverride[0] != L'\0') ? bubbleTextOverride : L"松韵 v1.4.0";
            RenderUpdateOverlay(rt, br, bFmt, static_cast<float>(w), static_cast<float>(h), theme, showUpdateBadge, showUpdateBubble, 1.0f, bTxt);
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

bool PetWindow::RenderAuditRigPng(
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
    UINT dpi) {
    if (!d2d || !dwrite) return false;
    if (!sprites.EnsurePetSkin(petSkin, themePreset, syncSkinColor)) return false;
    if (!sprites.EnsurePetRig(petSkin, themePreset, syncSkinColor)) return false;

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
    ID2D1Bitmap* bmps[kPetStripFrameCount]{};
    ID2D1Bitmap* rigBmps[kPetRigFrameCount]{};
    bool ok = false;

    if (SUCCEEDED(d2d->CreateDCRenderTarget(&props, &rt)) && rt &&
        SUCCEEDED(rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), &br)) && br) {
        D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED), 96.0f, 96.0f);
        for (int i = 0; i < kPetRigFrameCount; ++i) {
            const SpriteBuffer* sb = sprites.GetPetRigFrame(i);
            if (sb && !sb->pbgra.empty()) {
                rt->CreateBitmap(D2D1::SizeU(sb->width, sb->height), sb->pbgra.data(), sb->width * 4, &bp, &rigBmps[i]);
            }
        }
        ThemeColors theme = ResolveThemeForSkin(darkTheme ? L"dark" : L"light", themePreset, syncSkinColor);
        IDWriteTextFormat* kcFmt = nullptr;
        float kcDip = std::max(7.2f, 8.6f * (static_cast<float>(w) / 108.0f));
        if (SUCCEEDED(dwrite->CreateTextFormat(
                L"Microsoft YaHei UI", nullptr,
                DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                kcDip, L"zh-CN", &kcFmt)) && kcFmt) {
            kcFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
            kcFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            kcFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        }
        PetMotionEngine eng;
        if (isMilkTea) eng.SetAuditMilkTeaRig(milkTeaElapsedSec);
        else eng.SetAuditTypingRig(mood, heat, leftPress, rightPress, theme, Is3bSkin(petSkin));

        RECT rc{ 0, 0, w, h };
        rt->BindDC(mDc, &rc);
        rt->BeginDraw();
        rt->Clear(ToD2D(theme.windowBg));
        eng.Render(rt, bmps, nullptr, static_cast<float>(w), static_cast<float>(h), theme, br, pFmt, true, rigBmps, Is3bSkin(petSkin), kcFmt, sprites.GetRigArmPatch(true), sprites.GetRigArmPatch(false), nullptr);
        if (SUCCEEDED(rt->EndDraw())) {
            ok = SpriteBank::SavePbgraToPngFile(outPngPath, static_cast<const uint8_t*>(bits), w, h, w * 4);
        }
        if (kcFmt) kcFmt->Release();
    }

    for (int i = 0; i < kPetRigFrameCount; ++i) {
        if (rigBmps[i]) rigBmps[i]->Release();
    }
    if (pFmt) pFmt->Release();
    if (br) br->Release();
    if (rt) rt->Release();
    SelectObject(mDc, oldB);
    DeleteObject(bmp);
    DeleteDC(mDc);
    return ok;
}

bool PetWindow::RenderAuditRigKeyPng(
    ID2D1Factory* d2d,
    IDWriteFactory* dwrite,
    SpriteBank& sprites,
    const std::wstring& petSkin,
    const std::wstring& themePreset,
    bool syncSkinColor,
    bool darkTheme,
    const std::wstring& outPngPath,
    const RawKeyStrike& strike,
    UINT dpi) {
    if (!d2d || !dwrite) return false;
    if (!sprites.EnsurePetSkin(petSkin, themePreset, syncSkinColor)) return false;
    if (!sprites.EnsurePetRig(petSkin, themePreset, syncSkinColor)) return false;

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
    IDWriteTextFormat* kcFmt = nullptr;
    ID2D1Bitmap* bmps[kPetStripFrameCount]{};
    ID2D1Bitmap* rigBmps[kPetRigFrameCount]{};
    bool ok = false;

    if (SUCCEEDED(d2d->CreateDCRenderTarget(&props, &rt)) && rt &&
        SUCCEEDED(rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), &br)) && br) {
        D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED), 96.0f, 96.0f);
        for (int i = 0; i < kPetRigFrameCount; ++i) {
            const SpriteBuffer* sb = sprites.GetPetRigFrame(i);
            if (sb && !sb->pbgra.empty()) {
                rt->CreateBitmap(D2D1::SizeU(sb->width, sb->height), sb->pbgra.data(), sb->width * 4, &bp, &rigBmps[i]);
            }
        }
        float kcDip = std::max(7.2f, 8.6f * (static_cast<float>(w) / 108.0f));
        if (SUCCEEDED(dwrite->CreateTextFormat(
                L"Microsoft YaHei UI", nullptr,
                DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                kcDip, L"zh-CN", &kcFmt)) && kcFmt) {
            kcFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
            kcFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            kcFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        }
        ThemeColors theme = ResolveThemeForSkin(darkTheme ? L"dark" : L"light", themePreset, syncSkinColor);
        PetMotionEngine eng;
        eng.SetAuditTypingKeyShowcase(strike, Is3bSkin(petSkin), theme);

        RECT rc{ 0, 0, w, h };
        rt->BindDC(mDc, &rc);
        rt->BeginDraw();
        rt->Clear(ToD2D(theme.windowBg));
        eng.Render(rt, bmps, nullptr, static_cast<float>(w), static_cast<float>(h), theme, br, nullptr, true, rigBmps, Is3bSkin(petSkin), kcFmt, sprites.GetRigArmPatch(true), sprites.GetRigArmPatch(false), nullptr);
        if (SUCCEEDED(rt->EndDraw())) {
            ok = SpriteBank::SavePbgraToPngFile(outPngPath, static_cast<const uint8_t*>(bits), w, h, w * 4);
        }
    }

    for (int i = 0; i < kPetRigFrameCount; ++i) {
        if (rigBmps[i]) rigBmps[i]->Release();
    }
    if (kcFmt) kcFmt->Release();
    if (br) br->Release();
    if (rt) rt->Release();
    SelectObject(mDc, oldB);
    DeleteObject(bmp);
    DeleteDC(mDc);
    return ok;
}

} // namespace rime
