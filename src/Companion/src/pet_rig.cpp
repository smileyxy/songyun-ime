#include "pet_rig.h"
#include "sprites.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <cwchar>

namespace rime {

namespace {

constexpr float kPi = 3.1415926535f;

float Rand01(uint32_t& s) {
    s ^= s << 13;
    s ^= s >> 17;
    s ^= s << 5;
    return static_cast<float>(s & 0x00FFFFFFu) / static_cast<float>(0x01000000u);
}

float ClampF(float v, float lo, float hi) {
    return (v < lo) ? lo : ((v > hi) ? hi : v);
}

float Clamp01(float v) {
    return ClampF(v, 0.0f, 1.0f);
}

float LerpF(float a, float b, float t) {
    return a + (b - a) * t;
}

float SmoothStep01(float t) {
    t = Clamp01(t);
    return t * t * (3.0f - 2.0f * t);
}

ID2D1Bitmap* RigBmp(ID2D1Bitmap* const rigBmps[kPetRigFrameCount], PetRigFrame f) {
    int idx = static_cast<int>(f);
    if (idx < 0 || idx >= kPetRigFrameCount) return nullptr;
    return rigBmps[idx];
}

ID2D1Bitmap* BodyBmpForMood(ID2D1Bitmap* const rigBmps[kPetRigFrameCount], TypingMood mood) {
    switch (mood) {
        case TypingMood::Focused:  return RigBmp(rigBmps, PetRigFrame::TypingBodyFocused);
        case TypingMood::Intense:  return RigBmp(rigBmps, PetRigFrame::TypingBodyIntense);
        case TypingMood::Overheat: return RigBmp(rigBmps, PetRigFrame::TypingBodyOverheat);
        default:                   return RigBmp(rigBmps, PetRigFrame::TypingBodyCalm);
    }
}

void DrawRigFxParticle(
    ID2D1RenderTarget* rt,
    ID2D1SolidColorBrush* brush,
    IDWriteTextFormat* keyCharFmt,
    const RigFxParticle& p,
    float spriteX,
    float spriteY,
    float spriteSize,
    const ThemeColors& pal) {
    float u = Clamp01(p.age / (std::max)(0.05f, p.life));
    float cx = spriteX + p.x * spriteSize;
    float cy = spriteY + p.y * spriteSize;
    float sz = p.size * spriteSize;

    switch (p.kind) {
        case RigFxKind::KeyGlow: {
            float alpha = (1.0f - u) * std::sqrt(1.0f - u) * 0.80f;
            float rx = sz * (0.72f + 0.92f * u);
            float ry = rx * 0.46f;
            float gy = cy + sz * 0.16f;
            // Forward-shifted contact glow + expanding hollow tap ripple ring clear of paw fingertips
            brush->SetColor(ToD2D(p.color, alpha * 0.30f));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx, gy), rx * 0.72f, ry * 0.72f), brush);
            brush->SetColor(ToD2D(p.color, alpha));
            rt->DrawEllipse(D2D1::Ellipse(D2D1::Point2F(cx, gy), rx, ry), brush, (std::max)(1.1f, spriteSize * 0.011f));
            break;
        }
        case RigFxKind::KeyCapPress: {
            float a = (1.0f - u) * (1.0f - u * 0.30f);
            float kw = (std::max)(4.8f, p.w * spriteSize);
            float kh = (std::max)(3.8f, p.h * spriteSize);
            float dip = (0.35f + 0.65f * (1.0f - u)) * (std::max)(2.2f, spriteSize * 0.019f);
            float rad = (std::max)(1.2f, kh * 0.24f);
            // 1. Wide ambient backlight spill peeking around key edges
            brush->SetColor(ToD2D(p.color, 0.34f * a));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx, cy + dip * 0.55f), kw * 0.96f, kh * 1.05f), brush);
            // 2. Deep unshifted mechanical switch-socket recess (crisp 2.5-3px dark step at top rim)
            D2D1_ROUNDED_RECT recess = D2D1::RoundedRect(
                D2D1::RectF(cx - kw * 0.54f, cy - kh * 0.58f, cx + kw * 0.54f, cy + kh * 0.48f),
                rad, rad);
            brush->SetColor(D2D1::ColorF(0.03f, 0.05f, 0.04f, 0.82f * a));
            rt->FillRoundedRectangle(recess, brush);
            // 3. Darker 3D front bottom skirt edge beneath depressed keycap
            D2D1_RECT_F capRc = D2D1::RectF(cx - kw * 0.50f, cy - kh * 0.50f + dip, cx + kw * 0.50f, cy + kh * 0.50f + dip);
            float skirtH = (std::max)(1.0f, kh * 0.26f);
            D2D1_ROUNDED_RECT skirt = D2D1::RoundedRect(
                D2D1::RectF(capRc.left, capRc.top + skirtH * 0.5f, capRc.right, capRc.bottom + skirtH * 0.55f),
                rad, rad);
            brush->SetColor(D2D1::ColorF(0.04f, 0.08f, 0.07f, 0.62f * a));
            rt->FillRoundedRectangle(skirt, brush);
            // 4. Vibrant depressed illuminated keycap face + specular highlight band + crisp white border
            D2D1_ROUNDED_RECT rr = D2D1::RoundedRect(capRc, rad, rad);
            brush->SetColor(ToD2D(p.color, 0.95f * a));
            rt->FillRoundedRectangle(rr, brush);
            D2D1_ROUNDED_RECT spec = D2D1::RoundedRect(
                D2D1::RectF(capRc.left + kw * 0.10f, capRc.top + kh * 0.10f, capRc.right - kw * 0.10f, capRc.top + kh * 0.52f),
                rad * 0.6f, rad * 0.6f);
            brush->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 0.34f * a));
            rt->FillRoundedRectangle(spec, brush);
            brush->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 0.96f * a));
            rt->DrawRoundedRectangle(rr, brush, (std::max)(1.15f, spriteSize * 0.011f));
            break;
        }
        case RigFxKind::KeyChar: {
            if (p.text[0] == L'\0') break;
            float fadeIn = (u < 0.14f) ? (u / 0.14f) : 1.0f;
            float fadeOut = (u > 0.62f) ? (1.0f - SmoothStep01((u - 0.62f) / 0.38f)) : 1.0f;
            float a = fadeIn * fadeOut;
            float popScale = (u < 0.18f) ? (0.72f + 0.36f * SmoothStep01(u / 0.18f)) : (1.08f - 0.12f * u);
            float baseH = (std::max)(8.5f, spriteSize * (p.isSpecial ? 0.096f : 0.102f)) * popScale;
            size_t len = std::wcslen(p.text);
            float baseW = baseH * ((len >= 2) ? 1.32f : 1.02f);
            float rad = (std::max)(2.5f, baseH * 0.26f);
            D2D1_RECT_F rc = D2D1::RectF(cx - baseW * 0.5f, cy - baseH * 0.5f, cx + baseW * 0.5f, cy + baseH * 0.5f);
            D2D1_ROUNDED_RECT rr = D2D1::RoundedRect(rc, rad, rad);

            // Subtle drop shadow + mini keycap body + accent/ember border
            D2D1_ROUNDED_RECT sh = D2D1::RoundedRect(
                D2D1::RectF(rc.left, rc.top + 1.2f, rc.right, rc.bottom + 1.2f), rad, rad);
            brush->SetColor(D2D1::ColorF(0.05f, 0.07f, 0.06f, 0.22f * a));
            rt->FillRoundedRectangle(sh, brush);

            if (pal.isDark) {
                brush->SetColor(D2D1::ColorF(0.11f, 0.14f, 0.13f, 0.90f * a));
            } else {
                brush->SetColor(D2D1::ColorF(1.0f, 1.0f, 0.99f, 0.94f * a));
            }
            rt->FillRoundedRectangle(rr, brush);

            brush->SetColor(ToD2D(p.color, 0.88f * a));
            rt->DrawRoundedRectangle(rr, brush, (std::max)(0.85f, spriteSize * 0.010f));

            if (p.text[0] == L'␣' && p.text[1] == L'\0') {
                // Crisp centered vector spacebar open-box icon (avoids YaHei UI baseline-hugging U+2423)
                float bw = baseW * 0.56f;
                float bh = baseH * 0.24f;
                float by = cy + bh * 0.35f;
                float sw = (std::max)(1.3f, baseH * 0.11f);
                brush->SetColor(ToD2D(p.color, 0.98f * a));
                rt->DrawLine(D2D1::Point2F(cx - bw * 0.5f, by - bh), D2D1::Point2F(cx - bw * 0.5f, by), brush, sw);
                rt->DrawLine(D2D1::Point2F(cx - bw * 0.5f, by), D2D1::Point2F(cx + bw * 0.5f, by), brush, sw);
                rt->DrawLine(D2D1::Point2F(cx + bw * 0.5f, by), D2D1::Point2F(cx + bw * 0.5f, by - bh), brush, sw);
            } else if (keyCharFmt) {
                COLORREF fg = p.isSpecial ? p.color : (pal.isDark ? RGB(241, 245, 243) : RGB(28, 36, 32));
                brush->SetColor(ToD2D(fg, 0.98f * a));
                rt->DrawTextW(p.text, static_cast<UINT32>(len), keyCharFmt, rc, brush);
            }
            break;
        }
        case RigFxKind::SmokePuff: {
            float fadeIn = (u < 0.22f) ? (u / 0.22f) : 1.0f;
            float fadeOut = 1.0f - SmoothStep01((u - 0.22f) / 0.78f);
            float a = fadeIn * fadeOut * 0.42f;
            float r = sz * (0.55f + 0.95f * u);
            float wobble = std::sin(p.phase + u * 5.6f) * sz * 0.38f;
            brush->SetColor(D2D1::ColorF(0.84f, 0.87f, 0.89f, a * 0.38f));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx + wobble, cy), r * 1.25f, r * 0.95f), brush);
            brush->SetColor(D2D1::ColorF(0.92f, 0.94f, 0.95f, a * 0.62f));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx + wobble - r * 0.32f, cy + r * 0.08f), r * 0.72f, r * 0.60f), brush);
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx + wobble + r * 0.28f, cy - r * 0.14f), r * 0.64f, r * 0.56f), brush);
            brush->SetColor(D2D1::ColorF(0.98f, 0.98f, 0.99f, a * 0.72f));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx + wobble * 0.7f, cy - r * 0.04f), r * 0.52f, r * 0.44f), brush);
            break;
        }
        case RigFxKind::HeatSpark: {
            float a = (1.0f - u) * 0.96f;
            float r = (std::max)(1.0f, sz * (1.25f - 0.55f * u));
            brush->SetColor(ToD2D(p.color, a * 0.38f));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx, cy), r * 1.9f, r * 1.9f), brush);
            brush->SetColor(ToD2D(p.color, a * 0.92f));
            rt->DrawLine(D2D1::Point2F(cx - r * 1.4f, cy), D2D1::Point2F(cx + r * 1.4f, cy), brush, (std::max)(0.8f, r * 0.42f));
            rt->DrawLine(D2D1::Point2F(cx, cy - r * 1.4f), D2D1::Point2F(cx, cy + r * 1.4f), brush, (std::max)(0.8f, r * 0.42f));
            brush->SetColor(D2D1::ColorF(1.0f, 0.96f, 0.78f, a));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx, cy), r * 0.68f, r * 0.68f), brush);
            break;
        }
        case RigFxKind::SweatDrop: {
            float fadeIn = (u < 0.14f) ? (u / 0.14f) : 1.0f;
            float fadeOut = (u > 0.72f) ? (1.0f - (u - 0.72f) / 0.28f) : 1.0f;
            float a = fadeIn * fadeOut * 0.94f;
            ID2D1Factory* factory = nullptr;
            rt->GetFactory(&factory);
            if (factory) {
                ID2D1PathGeometry* geo = nullptr;
                if (SUCCEEDED(factory->CreatePathGeometry(&geo)) && geo) {
                    ID2D1GeometrySink* sink = nullptr;
                    if (SUCCEEDED(geo->Open(&sink)) && sink) {
                        sink->BeginFigure(D2D1::Point2F(cx, cy - sz * 1.15f), D2D1_FIGURE_BEGIN_FILLED);
                        sink->AddBezier(D2D1::BezierSegment(
                            D2D1::Point2F(cx + sz * 0.78f, cy - sz * 0.15f),
                            D2D1::Point2F(cx + sz * 0.85f, cy + sz * 0.78f),
                            D2D1::Point2F(cx, cy + sz * 0.85f)));
                        sink->AddBezier(D2D1::BezierSegment(
                            D2D1::Point2F(cx - sz * 0.85f, cy + sz * 0.78f),
                            D2D1::Point2F(cx - sz * 0.78f, cy - sz * 0.15f),
                            D2D1::Point2F(cx, cy - sz * 1.15f)));
                        sink->EndFigure(D2D1_FIGURE_END_CLOSED);
                        if (SUCCEEDED(sink->Close())) {
                            D2D1_MATRIX_3X2_F prevXf;
                            bool rotated = (std::fabs(p.rotRad) > 0.01f);
                            if (rotated) {
                                rt->GetTransform(&prevXf);
                                rt->SetTransform(D2D1::Matrix3x2F::Rotation(p.rotRad * 57.29578f, D2D1::Point2F(cx, cy)) * prevXf);
                            }
                            brush->SetColor(D2D1::ColorF(0.28f, 0.74f, 0.97f, a));
                            rt->FillGeometry(geo, brush);
                            brush->SetColor(D2D1::ColorF(0.92f, 0.98f, 1.0f, a * 0.90f));
                            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx - sz * 0.22f, cy + sz * 0.12f), sz * 0.18f, sz * 0.28f), brush);
                            if (rotated) {
                                rt->SetTransform(prevXf);
                            }
                        }
                        sink->Release();
                    }
                    geo->Release();
                }
                factory->Release();
            }
            break;
        }
        case RigFxKind::WarmSteam: {
            float fadeIn = (u < 0.22f) ? (u / 0.22f) : 1.0f;
            float fadeOut = 1.0f - SmoothStep01((u - 0.22f) / 0.78f);
            float a = fadeIn * fadeOut * 0.44f;
            ID2D1Factory* factory = nullptr;
            rt->GetFactory(&factory);
            if (factory) {
                ID2D1PathGeometry* geo = nullptr;
                if (SUCCEEDED(factory->CreatePathGeometry(&geo)) && geo) {
                    ID2D1GeometrySink* sink = nullptr;
                    if (SUCCEEDED(geo->Open(&sink)) && sink) {
                        float sway = std::sin(p.phase + u * 5.2f) * sz * 0.7f;
                        sink->BeginFigure(D2D1::Point2F(cx, cy + sz * 1.4f), D2D1_FIGURE_BEGIN_HOLLOW);
                        sink->AddBezier(D2D1::BezierSegment(
                            D2D1::Point2F(cx - sway, cy + sz * 0.35f),
                            D2D1::Point2F(cx + sway, cy - sz * 0.60f),
                            D2D1::Point2F(cx - sway * 0.3f, cy - sz * 1.55f)));
                        sink->EndFigure(D2D1_FIGURE_END_OPEN);
                        if (SUCCEEDED(sink->Close())) {
                            brush->SetColor(D2D1::ColorF(1.0f, 0.98f, 0.93f, a));
                            rt->DrawGeometry(geo, brush, (std::max)(1.0f, sz * 0.34f));
                        }
                        sink->Release();
                    }
                    geo->Release();
                }
                factory->Release();
            }
            break;
        }
        case RigFxKind::SipSparkle: {
            float a = (u < 0.20f) ? (u / 0.20f) : (1.0f - (u - 0.20f) / 0.80f);
            float r = sz * (0.75f + 0.35f * std::sin(u * kPi));
            ID2D1Factory* factory = nullptr;
            rt->GetFactory(&factory);
            if (factory) {
                ID2D1PathGeometry* geo = nullptr;
                if (SUCCEEDED(factory->CreatePathGeometry(&geo)) && geo) {
                    ID2D1GeometrySink* sink = nullptr;
                    if (SUCCEEDED(geo->Open(&sink)) && sink) {
                        float ir = r * 0.32f;
                        for (int k = 0; k < 8; ++k) {
                            float ang = static_cast<float>(k) * (kPi * 0.25f) + p.phase;
                            float rr = ((k & 1) == 0) ? r : ir;
                            D2D1_POINT_2F pt = D2D1::Point2F(cx + std::cos(ang) * rr, cy + std::sin(ang) * rr);
                            if (k == 0) sink->BeginFigure(pt, D2D1_FIGURE_BEGIN_FILLED);
                            else sink->AddLine(pt);
                        }
                        sink->EndFigure(D2D1_FIGURE_END_CLOSED);
                        if (SUCCEEDED(sink->Close())) {
                            brush->SetColor(ToD2D(p.color, a * 0.92f));
                            rt->FillGeometry(geo, brush);
                        }
                        sink->Release();
                    }
                    geo->Release();
                }
                factory->Release();
            }
            break;
        }
    }
}

constexpr int kArmMeshN = 12;

struct SkinnedVert {
    float x = 0.0f;
    float y = 0.0f;
    float su = 0.0f;
    float sv = 0.0f;
};

struct ArmDeformParams {
    bool is3b = false;
    bool isLeft = true;
    float px = 0.0f, py = 0.0f;
    float dxPx = 0.0f, dyPx = 0.0f, pressPx = 0.0f;
    float wristCos = 1.0f, wristSin = 0.0f;
    float elbowDx = 0.0f;
    float tileX = 0.0f, tileY = 140.0f;

    // Outward-gated 2-bone anisotropic-axial unbending (keeps sleeve cross-width locked at 1.0x)
    float unbend = 0.0f;
    float sxR = 0.0f, syR = 0.0f, exR = 0.0f, eyR = 0.0f, pxR = 0.0f, pyR = 0.0f;
    float b1xR = 0.0f, b1yR = 0.0f, L1 = 1.0f, u1xR = 0.0f, u1yR = 1.0f;
    float b2xR = 0.0f, b2yR = 0.0f, L2 = 1.0f, u2xR = 0.0f, u2yR = 1.0f;
    float exN = 0.0f, eyN = 0.0f, pxN = 0.0f, pyN = 0.0f;
    float u1xN = 0.0f, u1yN = 1.0f, s1 = 1.0f;
    float u2xN = 0.0f, u2yN = 1.0f, s2 = 1.0f;
    float u3xN = 0.0f, u3yN = 1.0f;
    float pawR = 18.0f;
};

void TransformByBone(
    float qx, float qy,
    float axR, float ayR, float uxR, float uyR,
    float axN, float ayN, float uxN, float uyN,
    float axialScale,
    float& outX, float& outY) {
    float dx = qx - axR;
    float dy = qy - ayR;
    float para = dx * uxR + dy * uyR;
    float perp = -dx * uyR + dy * uxR;
    outX = axN + uxN * (para * axialScale) - uyN * perp;
    outY = ayN + uyN * (para * axialScale) + uxN * perp;
}

ArmDeformParams BuildArmDeformParams(
    const PetTypingRigGeom& g,
    bool is3b,
    bool isLeft,
    float offXNorm,
    float offYNorm,
    float pressAmt,
    float aimDeg) {
    ArmDeformParams dp{};
    dp.is3b = is3b;
    dp.isLeft = isLeft;
    float pawXNorm = isLeft ? g.leftPawX : g.rightPawX;
    dp.px = pawXNorm * 256.0f;
    dp.py = g.pawRestY * 256.0f;

    float tx = ClampF(std::isfinite(offXNorm) ? offXNorm : 0.0f, -0.215f, 0.215f);
    float ty = ClampF(std::isfinite(offYNorm) ? offYNorm : 0.0f, -0.065f, 0.120f);
    float pr = ClampF(std::isfinite(pressAmt) ? pressAmt : 0.0f, -0.10f, 1.25f);
    float wDeg = ClampF(std::isfinite(aimDeg) ? aimDeg : 0.0f, -6.5f, 6.5f);
    float wRad = wDeg * (kPi / 180.0f);

    dp.dxPx = tx * 256.0f;
    dp.dyPx = ty * 256.0f;
    dp.pressPx = pr * 4.2f;
    dp.wristCos = std::cos(wRad);
    dp.wristSin = std::sin(wRad);

    float inwardNorm = isLeft ? (dp.dxPx / 28.0f) : (-dp.dxPx / 28.0f);
    dp.elbowDx = (isLeft ? 1.0f : -1.0f) * ClampF(inwardNorm * 3.2f, -2.2f, 3.8f);
    dp.tileX = isLeft ? 0.0f : 80.0f;
    dp.tileY = 140.0f;

    if (is3b) {
        if (isLeft) {
            dp.sxR = 76.5f; dp.syR = 178.0f; dp.exR = 72.5f; dp.eyR = 198.0f;
        } else {
            dp.sxR = 178.5f; dp.syR = 178.0f; dp.exR = 182.5f; dp.eyR = 198.0f;
        }
        dp.pxR = dp.px;
        dp.pyR = dp.py;
        dp.pawR = 14.5f;
    } else {
        if (isLeft) {
            dp.sxR = 72.0f; dp.syR = 173.0f; dp.exR = 66.5f; dp.eyR = 201.0f;
        } else {
            dp.sxR = 183.0f; dp.syR = 173.0f; dp.exR = 188.5f; dp.eyR = 201.0f;
        }
        dp.pxR = dp.px;
        dp.pyR = dp.py;
        dp.pawR = 19.0f;
    }

    float totalDyPx = dp.dyPx + dp.pressPx;
    float outwardPx = isLeft ? (-dp.dxPx) : dp.dxPx;
    dp.unbend = SmoothStep01((outwardPx + (std::max)(0.0f, totalDyPx) * 0.35f - 2.0f) / 14.0f);

    dp.b1xR = dp.exR - dp.sxR;
    dp.b1yR = dp.eyR - dp.syR;
    dp.L1 = (std::max)(1e-3f, std::sqrt(dp.b1xR * dp.b1xR + dp.b1yR * dp.b1yR));
    dp.u1xR = dp.b1xR / dp.L1;
    dp.u1yR = dp.b1yR / dp.L1;

    dp.b2xR = dp.pxR - dp.exR;
    dp.b2yR = dp.pyR - dp.eyR;
    dp.L2 = (std::max)(1e-3f, std::sqrt(dp.b2xR * dp.b2xR + dp.b2yR * dp.b2yR));
    dp.u2xR = dp.b2xR / dp.L2;
    dp.u2yR = dp.b2yR / dp.L2;

    dp.pxN = dp.pxR + dp.dxPx;
    dp.pyN = dp.pyR + totalDyPx;
    float vx = dp.pxN - dp.sxR;
    float vy = dp.pyN - dp.syR;
    float dist = (std::max)(1.0f, std::sqrt(vx * vx + vy * vy));
    float maxReach = (dp.L1 + dp.L2) * 0.96f;
    float axialScale = (dist > maxReach) ? (dist / maxReach) : 1.0f;
    float a = dp.L1 * axialScale;
    float b = dp.L2 * axialScale;
    float cosA = ClampF((a * a + dist * dist - b * b) / (2.0f * a * dist), -0.98f, 0.98f);
    float sinA = std::sqrt((std::max)(0.0f, 1.0f - cosA * cosA));
    float dirX = vx / dist;
    float dirY = vy / dist;
    float bowSign = isLeft ? -1.0f : 1.0f;
    float outNx = dirY * bowSign;
    float outNy = -dirX * bowSign;

    dp.exN = dp.sxR + dirX * (cosA * a) + outNx * (sinA * a);
    dp.eyN = dp.syR + dirY * (cosA * a) + outNy * (sinA * a);

    float b1xN = dp.exN - dp.sxR;
    float b1yN = dp.eyN - dp.syR;
    float L1N = (std::max)(1e-3f, std::sqrt(b1xN * b1xN + b1yN * b1yN));
    dp.u1xN = b1xN / L1N;
    dp.u1yN = b1yN / L1N;
    dp.s1 = L1N / dp.L1;

    float b2xN = dp.pxN - dp.exN;
    float b2yN = dp.pyN - dp.eyN;
    float L2N = (std::max)(1e-3f, std::sqrt(b2xN * b2xN + b2yN * b2yN));
    dp.u2xN = b2xN / L2N;
    dp.u2yN = b2yN / L2N;
    dp.s2 = L2N / dp.L2;

    float ang2R = std::atan2(dp.u2yR, dp.u2xR);
    float ang2N = std::atan2(dp.u2yN, dp.u2xN);
    float dAng2 = ang2N - ang2R;
    while (dAng2 > kPi) dAng2 -= 2.0f * kPi;
    while (dAng2 < -kPi) dAng2 += 2.0f * kPi;
    float pawAngN = ang2R + ClampF(dAng2 * 0.42f, -0.52f, 0.52f);
    dp.u3xN = std::cos(pawAngN);
    dp.u3yN = std::sin(pawAngN);
    return dp;
}

void DeformArmPoint(float qx, float qy, float y0, const ArmDeformParams& dp, float& outX, float& outY) {
    float spanY = (std::max)(30.0f, (dp.py - 1.0f) - y0);
    float s = Clamp01((qy - y0) / spanY);
    float wp = SmoothStep01(s);                    // 0 at pinned shoulder (s=0), 1 at rigid paw (s=1), max slope 1.5
    float we = 4.0f * s * (1.0f - s) * 0.35f;      // smooth parabolic elbow arch nudge, 0 at both ends

    float rx = qx - dp.px, ry = qy - dp.py;
    float pawDeltaX = (rx * (dp.wristCos - 1.0f) - ry * dp.wristSin) + dp.dxPx;
    float pawDeltaY = (rx * dp.wristSin + ry * (dp.wristCos - 1.0f)) + dp.dyPx + dp.pressPx;

    outX = qx + wp * pawDeltaX + we * dp.elbowDx;
    outY = qy + wp * pawDeltaY;
}

float EdgeCross(const SkinnedVert& a, const SkinnedVert& b, float px, float py) {
    return (b.x - a.x) * (py - a.y) - (b.y - a.y) * (px - a.x);
}

uint32_t SampleBilinearPbgra(const RigArmPatch& patch, float u, float v) {
    int pw = patch.width, ph = patch.height;
    if (u <= 0.0f || v <= 0.0f || u >= static_cast<float>(pw - 1) || v >= static_cast<float>(ph - 1)) {
        return 0u;
    }
    int x0 = static_cast<int>(u);
    int y0 = static_cast<int>(v);
    float fx = u - static_cast<float>(x0);
    float fy = v - static_cast<float>(y0);
    float ifx = 1.0f - fx;
    float ify = 1.0f - fy;

    const uint8_t* p00 = patch.pbgra.data() + (static_cast<size_t>(y0) * pw + x0) * 4u;
    const uint8_t* p10 = p00 + 4u;
    const uint8_t* p01 = p00 + static_cast<size_t>(pw) * 4u;
    const uint8_t* p11 = p01 + 4u;

    float w00 = ifx * ify;
    float w10 = fx * ify;
    float w01 = ifx * fy;
    float w11 = fx * fy;

    float b = p00[0] * w00 + p10[0] * w10 + p01[0] * w01 + p11[0] * w11;
    float g = p00[1] * w00 + p10[1] * w10 + p01[1] * w01 + p11[1] * w11;
    float r = p00[2] * w00 + p10[2] * w10 + p01[2] * w01 + p11[2] * w11;
    float a = p00[3] * w00 + p10[3] * w10 + p01[3] * w01 + p11[3] * w11;
    if (a < 1.0f) return 0u;

    uint32_t vb = static_cast<uint32_t>(ClampF(b + 0.5f, 0.0f, 255.0f));
    uint32_t vg = static_cast<uint32_t>(ClampF(g + 0.5f, 0.0f, 255.0f));
    uint32_t vr = static_cast<uint32_t>(ClampF(r + 0.5f, 0.0f, 255.0f));
    uint32_t va = static_cast<uint32_t>(ClampF(a + 0.5f, 0.0f, 255.0f));
    return vb | (vg << 8) | (vr << 16) | (va << 24);
}

void RasterizeSkinnedTri(
    const RigArmPatch& patch,
    const SkinnedVert& a,
    const SkinnedVert& b,
    const SkinnedVert& c,
    uint32_t* tileBuf,
    int tileW,
    int tileH) {
    float area2 = EdgeCross(a, b, c.x, c.y);
    if (area2 <= 1e-3f) return;
    float invArea = 1.0f / area2;

    int minX = (std::max)(0, static_cast<int>(std::floor((std::min)(a.x, (std::min)(b.x, c.x)))));
    int maxX = (std::min)(tileW - 1, static_cast<int>(std::ceil((std::max)(a.x, (std::max)(b.x, c.x)))));
    int minY = (std::max)(0, static_cast<int>(std::floor((std::min)(a.y, (std::min)(b.y, c.y)))));
    int maxY = (std::min)(tileH - 1, static_cast<int>(std::ceil((std::max)(a.y, (std::max)(b.y, c.y)))));

    for (int py = minY; py <= maxY; ++py) {
        float fy = static_cast<float>(py) + 0.5f;
        uint32_t* row = tileBuf + static_cast<size_t>(py) * tileW;
        for (int px = minX; px <= maxX; ++px) {
            float fx = static_cast<float>(px) + 0.5f;
            float w0 = EdgeCross(b, c, fx, fy);
            if (w0 < -1e-3f) continue;
            float w1 = EdgeCross(c, a, fx, fy);
            if (w1 < -1e-3f) continue;
            float w2 = EdgeCross(a, b, fx, fy);
            if (w2 < -1e-3f) continue;
            float su = (w0 * a.su + w1 * b.su + w2 * c.su) * invArea;
            float sv = (w0 * a.sv + w1 * b.sv + w2 * c.sv) * invArea;
            uint32_t col = SampleBilinearPbgra(patch, su, sv);
            if (col != 0u) row[px] = col;
        }
    }
}

void BuildSkinnedArmGrid(
    const RigArmPatch& patch,
    const ArmDeformParams& dp,
    std::array<SkinnedVert, (kArmMeshN + 1) * (kArmMeshN + 1)>& grid) {
    constexpr int kVertN = kArmMeshN + 1;
    constexpr int kTotalV = kVertN * kVertN;
    float y0 = static_cast<float>(patch.canvasY) + 4.0f;
    float spanW = static_cast<float>((std::max)(1, patch.width - 1));
    float spanH = static_cast<float>((std::max)(1, patch.height - 1));

    if (dp.unbend <= 1e-4f) {
        for (int j = 0; j <= kArmMeshN; ++j) {
            float sv = (static_cast<float>(j) / static_cast<float>(kArmMeshN)) * spanH;
            float qy = static_cast<float>(patch.canvasY) + sv;
            for (int i = 0; i <= kArmMeshN; ++i) {
                float su = (static_cast<float>(i) / static_cast<float>(kArmMeshN)) * spanW;
                float qx = static_cast<float>(patch.canvasX) + su;
                float dx = 0.0f, dy = 0.0f;
                DeformArmPoint(qx, qy, y0, dp, dx, dy);
                SkinnedVert& vt = grid[static_cast<size_t>(j) * kVertN + i];
                vt.x = dx - dp.tileX;
                vt.y = dy - dp.tileY;
                vt.su = su;
                vt.sv = sv;
            }
        }
        return;
    }

    // Smooth 2D rest-pose bone weights (wPin, w1 upper arm, w2 forearm, w3 rigid paw) + 3-pass binomial blur
    std::array<float, kTotalV> wPin{};
    std::array<float, kTotalV> w1{};
    std::array<float, kTotalV> w2{};
    std::array<float, kTotalV> w3{};
    float invL1Sq = 1.0f / (dp.L1 * dp.L1);
    float invL2Sq = 1.0f / (dp.L2 * dp.L2);
    float pinY0 = static_cast<float>(patch.canvasY) + 2.0f;

    for (int j = 0; j <= kArmMeshN; ++j) {
        float qy = static_cast<float>(patch.canvasY) + (static_cast<float>(j) / static_cast<float>(kArmMeshN)) * spanH;
        for (int i = 0; i <= kArmMeshN; ++i) {
            float qx = static_cast<float>(patch.canvasX) + (static_cast<float>(i) / static_cast<float>(kArmMeshN)) * spanW;
            size_t idx = static_cast<size_t>(j) * kVertN + i;

            float t1 = Clamp01(((qx - dp.sxR) * dp.b1xR + (qy - dp.syR) * dp.b1yR) * invL1Sq);
            float d1x = qx - (dp.sxR + dp.b1xR * t1);
            float d1y = qy - (dp.syR + dp.b1yR * t1);
            float dist1Sq = d1x * d1x + d1y * d1y + 64.0f;

            float t2 = Clamp01(((qx - dp.exR) * dp.b2xR + (qy - dp.eyR) * dp.b2yR) * invL2Sq);
            float d2x = qx - (dp.exR + dp.b2xR * t2);
            float d2y = qy - (dp.eyR + dp.b2yR * t2);
            float dist2Sq = d2x * d2x + d2y * d2y + 64.0f;

            float pin = 1.0f - SmoothStep01((qy - pinY0) / 11.0f);
            float dpPaw = std::sqrt((qx - dp.pxR) * (qx - dp.pxR) + (qy - dp.pyR) * (qy - dp.pyR));
            float pawW = (1.0f - SmoothStep01((dpPaw - dp.pawR * 0.45f) / (dp.pawR * 0.80f))) *
                SmoothStep01((t2 - 0.20f) / 0.55f);

            float inv1 = 1.0f / (dist1Sq * dist1Sq);
            float inv2 = 1.0f / (dist2Sq * dist2Sq);
            float f2 = inv2 / (inv1 + inv2);

            float rem = (1.0f - pin) * (1.0f - pawW);
            wPin[idx] = pin;
            w3[idx] = (1.0f - pin) * pawW;
            w1[idx] = rem * (1.0f - f2);
            w2[idx] = rem * f2;
        }
    }

    for (int pass = 0; pass < 3; ++pass) {
        std::array<float, kTotalV> nPin = wPin;
        std::array<float, kTotalV> n1 = w1;
        std::array<float, kTotalV> n2 = w2;
        std::array<float, kTotalV> n3 = w3;
        for (int j = 1; j <= kArmMeshN; ++j) {
            for (int i = 0; i <= kArmMeshN; ++i) {
                float sP = 0.0f, s1 = 0.0f, s2 = 0.0f, s3 = 0.0f, sw = 0.0f;
                for (int dj = -1; dj <= 1; ++dj) {
                    int jj = j + dj;
                    if (jj < 0) jj = 0;
                    if (jj > kArmMeshN) jj = kArmMeshN;
                    for (int di = -1; di <= 1; ++di) {
                        int ii = i + di;
                        if (ii < 0) ii = 0;
                        if (ii > kArmMeshN) ii = kArmMeshN;
                        float kw = (di == 0 && dj == 0) ? 4.0f : ((di == 0 || dj == 0) ? 2.0f : 1.0f);
                        size_t k = static_cast<size_t>(jj) * kVertN + ii;
                        sP += wPin[k] * kw;
                        s1 += w1[k] * kw;
                        s2 += w2[k] * kw;
                        s3 += w3[k] * kw;
                        sw += kw;
                    }
                }
                size_t idx = static_cast<size_t>(j) * kVertN + i;
                nPin[idx] = sP / sw;
                n1[idx] = s1 / sw;
                n2[idx] = s2 / sw;
                n3[idx] = s3 / sw;
            }
        }
        wPin = nPin;
        w1 = n1;
        w2 = n2;
        w3 = n3;
    }

    for (int j = 0; j <= kArmMeshN; ++j) {
        float sv = (static_cast<float>(j) / static_cast<float>(kArmMeshN)) * spanH;
        float qy = static_cast<float>(patch.canvasY) + sv;
        for (int i = 0; i <= kArmMeshN; ++i) {
            float su = (static_cast<float>(i) / static_cast<float>(kArmMeshN)) * spanW;
            float qx = static_cast<float>(patch.canvasX) + su;
            size_t idx = static_cast<size_t>(j) * kVertN + i;

            float c1x = 0.0f, c1y = 0.0f;
            DeformArmPoint(qx, qy, y0, dp, c1x, c1y);

            float x1 = 0.0f, y1 = 0.0f, x2 = 0.0f, y2 = 0.0f, x3 = 0.0f, y3 = 0.0f;
            TransformByBone(qx, qy, dp.sxR, dp.syR, dp.u1xR, dp.u1yR, dp.sxR, dp.syR, dp.u1xN, dp.u1yN, dp.s1, x1, y1);
            TransformByBone(qx, qy, dp.exR, dp.eyR, dp.u2xR, dp.u2yR, dp.exN, dp.eyN, dp.u2xN, dp.u2yN, dp.s2, x2, y2);
            TransformByBone(qx, qy, dp.pxR, dp.pyR, dp.u2xR, dp.u2yR, dp.pxN, dp.pyN, dp.u3xN, dp.u3yN, 1.0f,  x3, y3);
            float b2x = wPin[idx] * qx + w1[idx] * x1 + w2[idx] * x2 + w3[idx] * x3;
            float b2y = wPin[idx] * qy + w1[idx] * y1 + w2[idx] * y2 + w3[idx] * y3;

            SkinnedVert& vt = grid[idx];
            vt.x = LerpF(c1x, b2x, dp.unbend) - dp.tileX;
            vt.y = LerpF(c1y, b2y, dp.unbend) - dp.tileY;
            vt.su = su;
            vt.sv = sv;
        }
    }

    // Closed-form paw-pad pull-back compensation so smoothed bone weights never pull paw inward off key center
    float fu = Clamp01((dp.pxR - static_cast<float>(patch.canvasX)) / spanW) * static_cast<float>(kArmMeshN);
    float fv = Clamp01((dp.pyR - static_cast<float>(patch.canvasY)) / spanH) * static_cast<float>(kArmMeshN);
    int iu = (std::min)(kArmMeshN - 1, static_cast<int>(fu));
    int iv = (std::min)(kArmMeshN - 1, static_cast<int>(fv));
    float tu = fu - static_cast<float>(iu);
    float tv = fv - static_cast<float>(iv);
    size_t p00 = static_cast<size_t>(iv) * kVertN + iu;
    size_t p10 = p00 + 1;
    size_t p01 = p00 + kVertN;
    size_t p11 = p01 + 1;
    float w00 = (1.0f - tu) * (1.0f - tv);
    float w10 = tu * (1.0f - tv);
    float w01 = (1.0f - tu) * tv;
    float w11 = tu * tv;
    float curPx = grid[p00].x * w00 + grid[p10].x * w10 + grid[p01].x * w01 + grid[p11].x * w11;
    float curPy = grid[p00].y * w00 + grid[p10].y * w10 + grid[p01].y * w01 + grid[p11].y * w11;
    float pinAtPaw = wPin[p00] * w00 + wPin[p10] * w10 + wPin[p01] * w01 + wPin[p11] * w11;
    float wAtPaw = (1.0f - pinAtPaw) * SmoothStep01(fv / static_cast<float>(kArmMeshN));
    float corrX = (wAtPaw > 0.20f) ? ClampF(((dp.pxN - dp.tileX) - curPx) / wAtPaw, -12.0f, 12.0f) : 0.0f;
    float corrY = (wAtPaw > 0.20f) ? ClampF(((dp.pyN - dp.tileY) - curPy) / wAtPaw, -10.0f, 10.0f) : 0.0f;
    for (int j = 0; j <= kArmMeshN; ++j) {
        float gainV = SmoothStep01(static_cast<float>(j) / static_cast<float>(kArmMeshN));
        for (int i = 0; i <= kArmMeshN; ++i) {
            size_t idx = static_cast<size_t>(j) * kVertN + i;
            float gain = (1.0f - wPin[idx]) * gainV;
            grid[idx].x += corrX * gain;
            grid[idx].y += corrY * gain;
        }
    }
}

void WarpSkinnedArmPatch(
    const RigArmPatch& patch,
    const PetTypingRigGeom& g,
    bool is3b,
    bool isLeft,
    float offXNorm,
    float offYNorm,
    float pressAmt,
    float aimDeg,
    uint32_t* tileBuf,
    float& outTileX,
    float& outTileY,
    float& outTipCanvasX,
    float& outTipCanvasY) {
    std::fill_n(tileBuf, static_cast<size_t>(PetRigAnimator::kArmTileW) * PetRigAnimator::kArmTileH, 0u);
    ArmDeformParams dp = BuildArmDeformParams(g, is3b, isLeft, offXNorm, offYNorm, pressAmt, aimDeg);
    outTileX = dp.tileX;
    outTileY = dp.tileY;

    std::array<SkinnedVert, (kArmMeshN + 1) * (kArmMeshN + 1)> grid{};
    BuildSkinnedArmGrid(patch, dp, grid);

    for (int j = 0; j < kArmMeshN; ++j) {
        for (int i = 0; i < kArmMeshN; ++i) {
            const SkinnedVert& v00 = grid[static_cast<size_t>(j) * (kArmMeshN + 1) + i];
            const SkinnedVert& v10 = grid[static_cast<size_t>(j) * (kArmMeshN + 1) + i + 1];
            const SkinnedVert& v01 = grid[static_cast<size_t>(j + 1) * (kArmMeshN + 1) + i];
            const SkinnedVert& v11 = grid[static_cast<size_t>(j + 1) * (kArmMeshN + 1) + i + 1];
            RasterizeSkinnedTri(patch, v00, v10, v11, tileBuf, PetRigAnimator::kArmTileW, PetRigAnimator::kArmTileH);
            RasterizeSkinnedTri(patch, v00, v11, v01, tileBuf, PetRigAnimator::kArmTileW, PetRigAnimator::kArmTileH);
        }
    }

    float y0 = static_cast<float>(patch.canvasY) + 4.0f;
    float tipLocalY = (g.pawRestY + g.pawTipOffY) * 256.0f;
    float c1x = 0.0f, c1y = 0.0f;
    DeformArmPoint(dp.px, tipLocalY, y0, dp, c1x, c1y);
    outTipCanvasX = LerpF(c1x, dp.pxN, dp.unbend);
    outTipCanvasY = LerpF(c1y, dp.pyN + g.pawTipOffY * 256.0f, dp.unbend);
}

} // namespace

PetRigAnimator::PetRigAnimator() {
    _fx.reserve(56);
}

const PetTypingRigGeom& PetRigAnimator::GetTypingGeom(bool is3b) {
    return is3b ? kPetTypingGeom3b : kPetTypingGeom3a;
}

const PetMilkTeaRigGeom& PetRigAnimator::GetMilkTeaGeom(bool is3b) {
    return is3b ? kPetMilkTeaGeom3b : kPetMilkTeaGeom3a;
}

void PetRigAnimator::ProjectKeyToSprite(
    const PetTypingRigGeom& g,
    int row,
    float colNorm,
    float widthNorm,
    float& outX,
    float& outY,
    float& outW,
    float& outH) {
    int r = (row < 0) ? 0 : ((row > 4) ? 4 : row);
    // Keyboard faces the wolf: Row 4 (Spacebar) sits at keysTopY near chest, Row 0 (numbers) at keysBotY near viewer
    float rowNorm = (static_cast<float>(4 - r) + 0.5f) / 5.0f;
    float rowLeft = LerpF(g.kbTopLeftX, g.kbBotLeftX, rowNorm);
    float rowRight = LerpF(g.kbTopRightX, g.kbBotRightX, rowNorm);
    float rowW = rowRight - rowLeft;
    outX = rowLeft + Clamp01(colNorm) * rowW;
    outY = LerpF(g.keysTopY, g.keysBotY, rowNorm);
    outW = (std::max)(0.030f, ClampF(widthNorm, 0.04f, 0.48f) * rowW);
    outH = (g.keysBotY - g.keysTopY) / 5.0f * 0.90f;
}

float PetRigAnimator::FingerLateralBias(FingerSlot finger, bool isLeft) {
    float bias = 0.0f;
    switch (finger) {
        case FingerSlot::Pinky:  bias = 0.026f; break;
        case FingerSlot::Ring:   bias = 0.012f; break;
        case FingerSlot::Middle: bias = 0.000f; break;
        case FingerSlot::Index:  bias = -0.014f; break;
        case FingerSlot::Thumb:  bias = -0.024f; break;
    }
    return isLeft ? bias : -bias;
}

float PetRigAnimator::FingerWristRotDeg(FingerSlot finger, bool isLeft) {
    float deg = 0.0f;
    switch (finger) {
        case FingerSlot::Pinky:  deg = -15.0f; break;
        case FingerSlot::Ring:   deg = -7.0f; break;
        case FingerSlot::Middle: deg = 0.0f; break;
        case FingerSlot::Index:  deg = 8.0f; break;
        case FingerSlot::Thumb:  deg = 15.0f; break;
    }
    return isLeft ? deg : -deg;
}

size_t PetRigAnimator::KeyCharFxCount() const {
    size_t n = 0;
    for (const auto& p : _fx) {
        if (p.kind == RigFxKind::KeyChar) ++n;
    }
    return n;
}

size_t PetRigAnimator::SweatFxCount() const {
    size_t n = 0;
    for (const auto& p : _fx) {
        if (p.kind == RigFxKind::SweatDrop) ++n;
    }
    return n;
}

void PetRigAnimator::AddFx(const RigFxParticle& p) {
    if (p.kind == RigFxKind::KeyChar) {
        size_t chars = 0;
        int oldestCharIdx = -1;
        for (size_t i = 0; i < _fx.size(); ++i) {
            if (_fx[i].kind == RigFxKind::KeyChar) {
                if (oldestCharIdx < 0) oldestCharIdx = static_cast<int>(i);
                ++chars;
            }
        }
        if (chars >= 14 && oldestCharIdx >= 0) {
            _fx.erase(_fx.begin() + oldestCharIdx);
        }
    } else if (p.kind == RigFxKind::KeyCapPress) {
        size_t caps = 0;
        int oldestCapIdx = -1;
        for (size_t i = 0; i < _fx.size(); ++i) {
            if (_fx[i].kind == RigFxKind::KeyCapPress) {
                if (oldestCapIdx < 0) oldestCapIdx = static_cast<int>(i);
                ++caps;
            }
        }
        if (caps >= 10 && oldestCapIdx >= 0) {
            _fx.erase(_fx.begin() + oldestCapIdx);
        }
    }
    if (_fx.size() >= 56) {
        // Prefer evicting KeyChar/KeyCapPress before smoke/spark/sweat particles
        int evictIdx = 0;
        for (size_t i = 0; i < _fx.size(); ++i) {
            if (_fx[i].kind == RigFxKind::KeyChar || _fx[i].kind == RigFxKind::KeyGlow) {
                evictIdx = static_cast<int>(i);
                break;
            }
        }
        _fx.erase(_fx.begin() + evictIdx);
    }
    _fx.push_back(p);
}

void PetRigAnimator::EmitKeyCapPress(float kx, float ky, float kw, float kh, COLORREF col, bool refreshExisting) {
    if (refreshExisting) {
        for (auto& fx : _fx) {
            if (fx.kind == RigFxKind::KeyCapPress &&
                std::fabs(fx.x - kx) < 0.015f &&
                std::fabs(fx.y - ky) < 0.015f) {
                fx.age = 0.02f;
                fx.life = 0.24f;
                fx.color = col;
                return;
            }
        }
    }
    RigFxParticle p{};
    p.kind = RigFxKind::KeyCapPress;
    p.x = kx;
    p.y = ky;
    p.w = kw;
    p.h = kh;
    p.life = 0.30f;
    p.color = col;
    AddFx(p);

    if (!refreshExisting) {
        RigFxParticle ring{};
        ring.kind = RigFxKind::KeyGlow;
        ring.x = kx;
        ring.y = ky;
        ring.size = (std::max)(kw, kh) * 0.95f;
        ring.life = 0.25f;
        ring.color = col;
        AddFx(ring);
    }
}

void PetRigAnimator::EmitKeyCharPop(float kx, float ky, float kbTop, const RawKeyStrike& strike, COLORREF col) {
    if (strike.label[0] == L'\0') return;
    RigFxParticle p{};
    p.kind = RigFxKind::KeyChar;
    // Place floating mini keycap outward & clearly above the keyboard so it never obscures keycaps or mouth
    p.x = (kx < 0.48f) ? (std::min)(kx - 0.035f, 0.25f) : (std::max)(kx + 0.035f, 0.75f);
    p.y = (std::min)(ky - 0.115f, kbTop - 0.048f);
    p.vx = (p.x < 0.50f) ? -0.055f : 0.055f;
    p.vy = -0.24f;
    p.life = 0.60f;
    p.isSpecial = strike.isSpecial;
    p.isMasked = strike.isMasked;
    p.color = col;
    wcsncpy_s(p.text, 4, strike.label, _TRUNCATE);
    AddFx(p);
}

void PetRigAnimator::EmitSmokePuff(bool intense) {
    RigFxParticle p{};
    p.kind = RigFxKind::SmokePuff;
    bool leftSide = (Rand01(_rng) < 0.5f);
    p.x = leftSide ? (0.12f + Rand01(_rng) * 0.16f) : (0.72f + Rand01(_rng) * 0.16f);
    p.y = 0.77f + Rand01(_rng) * 0.04f;
    p.vx = leftSide ? (-0.04f - Rand01(_rng) * 0.03f) : (0.04f + Rand01(_rng) * 0.03f);
    p.vy = intense ? (-0.21f - Rand01(_rng) * 0.08f) : (-0.14f - Rand01(_rng) * 0.05f);
    p.size = intense ? (0.044f + Rand01(_rng) * 0.018f) : (0.034f + Rand01(_rng) * 0.013f);
    p.life = intense ? (0.95f + Rand01(_rng) * 0.35f) : (0.80f + Rand01(_rng) * 0.25f);
    p.phase = Rand01(_rng) * kPi * 2.0f;
    AddFx(p);
}

void PetRigAnimator::EmitHeatSpark() {
    RigFxParticle p{};
    p.kind = RigFxKind::HeatSpark;
    bool leftSide = (Rand01(_rng) < 0.5f);
    p.x = leftSide ? (0.13f + Rand01(_rng) * 0.20f) : (0.67f + Rand01(_rng) * 0.20f);
    p.y = 0.78f + Rand01(_rng) * 0.05f;
    p.vx = leftSide ? (-0.08f - Rand01(_rng) * 0.08f) : (0.08f + Rand01(_rng) * 0.08f);
    p.vy = -0.22f - Rand01(_rng) * 0.16f;
    p.size = 0.014f + Rand01(_rng) * 0.008f;
    p.life = 0.40f + Rand01(_rng) * 0.22f;
    p.color = (Rand01(_rng) > 0.45f) ? RGB(255, 166, 43) : RGB(244, 92, 44);
    AddFx(p);
}

void PetRigAnimator::EmitSweatDrop() {
    // Option C (极限爆汗 · 狂飙漫画风): alternating left/right forehead & temples, clear of eyes
    bool isRight = ((_sweatSideSeq++ & 1) == 0);
    bool isFling = (Rand01(_rng) < 0.58f);
    RigFxParticle p{};
    p.kind = RigFxKind::SweatDrop;
    if (isFling) {
        p.x = isRight ? (0.76f + Rand01(_rng) * 0.06f) : (0.18f + Rand01(_rng) * 0.06f);
        p.y = 0.27f + Rand01(_rng) * 0.10f;
        p.vx = (isRight ? 1.0f : -1.0f) * (0.14f + Rand01(_rng) * 0.12f);
        p.vy = -(0.14f + Rand01(_rng) * 0.10f);
        p.gravity = 0.68f;
        p.size = 0.017f + Rand01(_rng) * 0.008f;
        p.life = 0.52f + Rand01(_rng) * 0.18f;
        p.rotRad = isRight ? -0.55f : 0.55f;
    } else {
        p.x = isRight ? (0.73f + Rand01(_rng) * 0.09f) : (0.18f + Rand01(_rng) * 0.09f);
        p.y = 0.24f + Rand01(_rng) * 0.12f;
        p.vx = isRight ? 0.015f : -0.015f;
        p.vy = 0.19f + Rand01(_rng) * 0.05f;
        p.gravity = 0.06f;
        p.size = 0.019f + Rand01(_rng) * 0.014f;
        p.life = 0.72f + Rand01(_rng) * 0.24f;
        p.rotRad = 0.0f;
    }
    AddFx(p);
}

void PetRigAnimator::EmitWarmSteam(bool is3b) {
    const PetMilkTeaRigGeom& g = GetMilkTeaGeom(is3b);
    RigFxParticle p{};
    p.kind = RigFxKind::WarmSteam;
    p.x = g.strawCenterX + (Rand01(_rng) - 0.5f) * 0.14f;
    p.y = g.steamY - 0.02f;
    p.vx = (Rand01(_rng) - 0.5f) * 0.02f;
    p.vy = -0.09f - Rand01(_rng) * 0.03f;
    p.size = 0.028f + Rand01(_rng) * 0.010f;
    p.life = 1.15f + Rand01(_rng) * 0.30f;
    p.phase = Rand01(_rng) * kPi * 2.0f;
    AddFx(p);
}

void PetRigAnimator::EmitSipSparkle(const ThemeColors& pal) {
    for (int i = 0; i < 2; ++i) {
        RigFxParticle p{};
        p.kind = RigFxKind::SipSparkle;
        p.x = (i == 0) ? 0.16f : 0.84f;
        p.y = 0.42f - 0.04f * static_cast<float>(i);
        p.vx = (i == 0) ? -0.05f : 0.05f;
        p.vy = -0.09f;
        p.size = 0.032f;
        p.life = 0.68f;
        p.phase = 0.25f * static_cast<float>(i);
        p.color = (i == 0) ? RGB(245, 168, 24) : pal.accent;
        AddFx(p);
    }
}

void PetRigAnimator::PruneOldStrikes(float nowSec) {
    constexpr float kWindowSec = 2.50f;
    while (_strikeCount > 0) {
        int oldestIdx = (_strikeHead - _strikeCount + kStrikeBufLen) % kStrikeBufLen;
        if (nowSec - _strikeTimes[oldestIdx] > kWindowSec) {
            --_strikeCount;
        } else {
            break;
        }
    }
    _cps = static_cast<float>(_strikeCount) / kWindowSec;
}

void PetRigAnimator::UpdateTypingMood() {
    TypingMood next = TypingMood::Calm;
    if (_typingHeat >= 0.88f) {
        next = TypingMood::Overheat;
    } else if (_typingMood == TypingMood::Overheat && _typingHeat >= 0.74f) {
        next = TypingMood::Overheat;
    } else if (_typingHeat >= 0.56f) {
        next = TypingMood::Intense;
    } else if (_typingMood == TypingMood::Intense && _typingHeat >= 0.44f) {
        next = TypingMood::Intense;
    } else if (_typingHeat >= 0.24f) {
        next = TypingMood::Focused;
    } else if (_typingMood == TypingMood::Focused && _typingHeat >= 0.16f) {
        next = TypingMood::Focused;
    }

    if (next != _typingMood) {
        _prevTypingMood = _typingMood;
        _typingMood = next;
        _moodFadeElapsed = 0.0f;
        if (next == TypingMood::Overheat) {
            EmitSweatDrop();
            EmitSweatDrop();
        }
    }
}

void PetRigAnimator::ResetTypingMetrics() {
    _typingSessionSec = 0.0f;
    _typingIdleTailSec = 0.0f;
    _typingHeat = 0.0f;
    _typingPeakHeat = 0.0f;
    _cps = 0.0f;
    _strikeCount = 0;
    _strikeHead = 0;
    _typingMood = TypingMood::Calm;
    _prevTypingMood = TypingMood::Calm;
    _moodFadeElapsed = kTypingMoodFadeSec;
    _smokeSpawnAccum = 0.0f;
    _sparkSpawnAccum = 0.0f;
    _sweatSpawnAccum = 0.0f;
    _sweatSideSeq = 0;
    _lastStrikeSec = -10.0f;
    _lastLeftStrikeSec = -10.0f;
    _lastRightStrikeSec = -10.0f;
    _pawLeftX.target = 0.0f;
    _pawLeftY.target = 0.0f;
    _pawLeftPress.target = 0.0f;
    _pawLeftRot.target = 0.0f;
    _pawRightX.target = 0.0f;
    _pawRightY.target = 0.0f;
    _pawRightPress.target = 0.0f;
    _pawRightRot.target = 0.0f;
    _bodyShiftX.target = 0.0f;
    _bodyTilt.target = 0.0f;
    _kbRock.target = 0.0f;
}

void PetRigAnimator::BeginTypingSession() {
    if (!_typingActive) {
        _typingActive = true;
        ResetTypingMetrics();
        _milkTeaActive = false;
        _milkTeaElapsed = 0.0f;
        _lastSipCyclePopped = -1;
    }
}

void PetRigAnimator::EndTypingSession() {
    _typingActive = false;
    ResetTypingMetrics();
}

void PetRigAnimator::BeginMilkTea() {
    _typingActive = false;
    ResetTypingMetrics();
    _milkTeaActive = true;
    _milkTeaElapsed = 0.0f;
    _steamSpawnAccum = 0.12f;
    _lastSipCyclePopped = -1;
}

void PetRigAnimator::EndMilkTea() {
    _milkTeaActive = false;
    _milkTeaElapsed = 0.0f;
    _lastSipCyclePopped = -1;
}

void PetRigAnimator::TargetPawForStrike(const RawKeyStrike& strike, bool is3b, bool targetLeft, bool targetRight, float pressVel) {
    const PetTypingRigGeom& g = GetTypingGeom(is3b);
    float kx = 0.5f, ky = 0.84f, kw = 0.05f, kh = 0.03f;
    ProjectKeyToSprite(g, strike.row, strike.colNorm, strike.widthNorm, kx, ky, kw, kh);

    bool isSpace = (strike.finger == FingerSlot::Thumb && strike.widthNorm > 0.25f);
    float restTipY = g.pawRestY + g.pawTipOffY;
    // Unified key-center rule across wide & 1u keys; Spacebar keeps natural right-paw offset
    float rimFactor = isSpace ? 0.08f : 0.06f;
    float baseTipTargetY = ky - kh * rimFactor;

    auto calcAimDeg = [](float shX, float shY, float rx, float ry, float tx, float ty) -> float {
        float rdx = rx - shX, rdy = ry - shY;
        float tdx = tx - shX, tdy = ty - shY;
        float aRest = std::atan2(rdy, rdx);
        float aTgt  = std::atan2(tdy, tdx);
        float diff = aTgt - aRest;
        while (diff > kPi)  diff -= 2.0f * kPi;
        while (diff < -kPi) diff += 2.0f * kPi;
        return ClampF(diff * 57.29578f, -6.5f, 6.5f);
    };

    if (targetLeft) {
        float pawTargetX = kx;
        float estRawDx = pawTargetX - g.leftPawX;
        float tiltTarget = ClampF(estRawDx * 14.0f, -2.2f, 2.2f);
        float tiltRad = tiltTarget * (kPi / 180.0f);
        float bShiftEst = ClampF(estRawDx * 0.24f, -0.036f, 0.036f);
        float tipTargetY = baseTipTargetY - (pawTargetX - bShiftEst - 0.50f) * std::sin(tiltRad);
        float preRotX = pawTargetX + (tipTargetY - 0.84f) * std::sin(tiltRad);
        float rawDx = preRotX - g.leftPawX;
        float bShift = ClampF(rawDx * 0.24f, -0.036f, 0.036f);
        float dx = ClampF(rawDx - bShift, -0.215f, 0.215f);
        float tyTarget = ClampF(tipTargetY - restTipY, -0.065f, 0.120f);

        _pawLeftX.target = dx;
        _pawLeftY.target = tyTarget;
        _pawLeftRot.target = calcAimDeg(g.shoulderLX, g.shoulderY, g.leftPawX, restTipY, pawTargetX, tipTargetY);
        _bodyShiftX.target = bShift;
        _bodyTilt.target = tiltTarget;
        if (pressVel > 0.0f) {
            // Option 1: forward velocity impulse so paw reaches >=85% of key right at peak press depth
            _pawLeftX.vel = (dx - _pawLeftX.pos) * 56.0f;
            _pawLeftY.vel = (tyTarget - _pawLeftY.pos) * 56.0f;
            _bodyShiftX.vel = (bShift - _bodyShiftX.pos) * 46.0f;
            _pawLeftPress.pos = (std::max)(_pawLeftPress.pos, 0.0f);
            _pawLeftPress.vel = pressVel;
            _pawLeftPress.target = 0.0f;
        }
        _lastLeftStrikeSec = _clockSec;
        _lastLeftTipX = kx;
        _lastLeftTipY = tipTargetY;
    }
    if (targetRight) {
        float pawTargetX = isSpace ? (kx + 0.045f) : kx;
        float estRawDx = pawTargetX - g.rightPawX;
        float tiltTarget = ClampF(estRawDx * 14.0f, -2.2f, 2.2f);
        float tiltRad = tiltTarget * (kPi / 180.0f);
        float bShiftEst = ClampF(estRawDx * 0.24f, -0.036f, 0.036f);
        float tipTargetY = baseTipTargetY - (pawTargetX - bShiftEst - 0.50f) * std::sin(tiltRad);
        float preRotX = pawTargetX + (tipTargetY - 0.84f) * std::sin(tiltRad);
        float rawDx = preRotX - g.rightPawX;
        float bShift = ClampF(rawDx * 0.24f, -0.036f, 0.036f);
        float dx = ClampF(rawDx - bShift, -0.215f, 0.215f);
        float tyTarget = ClampF(tipTargetY - restTipY, -0.065f, 0.120f);

        _pawRightX.target = dx;
        _pawRightY.target = tyTarget;
        _pawRightRot.target = calcAimDeg(g.shoulderRX, g.shoulderY, g.rightPawX, restTipY, pawTargetX, tipTargetY);
        _bodyShiftX.target = bShift;
        _bodyTilt.target = tiltTarget;
        if (pressVel > 0.0f) {
            _pawRightX.vel = (dx - _pawRightX.pos) * 56.0f;
            _pawRightY.vel = (tyTarget - _pawRightY.pos) * 56.0f;
            _bodyShiftX.vel = (bShift - _bodyShiftX.pos) * 46.0f;
            _pawRightPress.pos = (std::max)(_pawRightPress.pos, 0.0f);
            _pawRightPress.vel = pressVel;
            _pawRightPress.target = 0.0f;
        }
        _lastRightStrikeSec = _clockSec;
        _lastRightTipX = kx;
        _lastRightTipY = tipTargetY;
    }
}

void PetRigAnimator::OnTypingKeyStrike(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal) {
    BeginTypingSession();
    _typingIdleTailSec = 0.0f;
    _lastStrikeSec = _clockSec;

    _strikeTimes[_strikeHead] = _clockSec;
    _strikeHead = (_strikeHead + 1) % kStrikeBufLen;
    if (_strikeCount < kStrikeBufLen) ++_strikeCount;
    PruneOldStrikes(_clockSec);

    float speedFactor = Clamp01((_cps - 2.8f) / 7.2f);
    float heatGain = 0.0082f + 0.0158f * speedFactor;
    if (strike.zone == KeyStrikeZone::Both) heatGain *= 1.08f;
    _typingHeat = Clamp01(_typingHeat + heatGain);
    if (_typingHeat > _typingPeakHeat) _typingPeakHeat = _typingHeat;

    const PetTypingRigGeom& g = GetTypingGeom(is3b);
    float kx = 0.5f, ky = 0.84f, kw = 0.05f, kh = 0.03f;
    ProjectKeyToSprite(g, strike.row, strike.colNorm, strike.widthNorm, kx, ky, kw, kh);

    bool doLeft = (strike.zone == KeyStrikeZone::Left || strike.zone == KeyStrikeZone::Both);
    bool doRight = (strike.zone == KeyStrikeZone::Right || strike.zone == KeyStrikeZone::Both);
    float pressVel = (strike.zone == KeyStrikeZone::Both) ? 33.0f : 31.0f;
    TargetPawForStrike(strike, is3b, doLeft, doRight, pressVel);

    // Keyboard stays 100% stationary across all 4 moods (zero dip, rock, or shake!)
    _kbDip.Snap(0.0f);
    _kbRock.Snap(0.0f);
    float tiltKick = (strike.zone == KeyStrikeZone::Left) ? -1.4f : ((strike.zone == KeyStrikeZone::Right) ? 1.4f : 0.0f);
    _bodyTilt.vel += tiltKick * 5.0f;

    COLORREF keyCol = (_typingHeat >= 0.56f) ? RGB(255, 148, 42) : pal.accent;
    EmitKeyCapPress(kx, ky, kw, kh, keyCol, false);
    EmitKeyCharPop(kx, ky, g.kbTop, strike, keyCol);

    if (_typingHeat >= 0.72f) {
        EmitHeatSpark();
    }
    UpdateTypingMood();
}

void PetRigAnimator::OnTypingKeyHold(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal) {
    BeginTypingSession();
    _typingIdleTailSec = 0.0f;
    // Keep paw gently holding down the active key — ZERO CPS/heat/mood/KeyChar increment!
    bool doLeft = (strike.zone == KeyStrikeZone::Left || strike.zone == KeyStrikeZone::Both);
    bool doRight = (strike.zone == KeyStrikeZone::Right || strike.zone == KeyStrikeZone::Both);
    TargetPawForStrike(strike, is3b, doLeft, doRight, 0.0f);
    if (doLeft) _pawLeftPress.target = 0.35f;
    if (doRight) _pawRightPress.target = 0.35f;

    const PetTypingRigGeom& g = GetTypingGeom(is3b);
    float kx = 0.5f, ky = 0.84f, kw = 0.05f, kh = 0.03f;
    ProjectKeyToSprite(g, strike.row, strike.colNorm, strike.widthNorm, kx, ky, kw, kh);
    COLORREF keyCol = (_typingHeat >= 0.56f) ? RGB(255, 148, 42) : pal.accent;
    EmitKeyCapPress(kx, ky, kw, kh, keyCol, true);
}

void PetRigAnimator::OnTypingKeyRelease(KeyStrikeZone zone) {
    if (zone == KeyStrikeZone::Left || zone == KeyStrikeZone::Both) {
        _pawLeftPress.target = 0.0f;
    }
    if (zone == KeyStrikeZone::Right || zone == KeyStrikeZone::Both) {
        _pawRightPress.target = 0.0f;
    }
}

void PetRigAnimator::Step(float dt, bool typingActive, bool milkTeaActive, const ThemeColors& pal) {
    if (dt <= 0.0f) dt = 0.016f;
    if (dt > 0.12f) dt = 0.12f;
    _clockSec += dt;
    _typingActive = typingActive;
    _milkTeaActive = milkTeaActive;

    PruneOldStrikes(_clockSec);

    if (_moodFadeElapsed < kTypingMoodFadeSec) {
        _moodFadeElapsed = (std::min)(kTypingMoodFadeSec, _moodFadeElapsed + dt);
    }

    if (_typingActive) {
        _typingSessionSec += dt;
        _typingIdleTailSec = 0.0f;
        float sinceLastStrike = _clockSec - _lastStrikeSec;
        float steadyCool = (sinceLastStrike > 0.65f || _cps < 2.2f) ? 0.095f
            : ((_cps < 4.2f) ? 0.022f : ((_cps < 6.0f) ? 0.012f : 0.006f));
        _typingHeat = Clamp01(_typingHeat - steadyCool * dt);
        if (_typingHeat > _typingPeakHeat) _typingPeakHeat = _typingHeat;
        UpdateTypingMood();

        // Smooth return to home row F/J after 0.38s idle on each hand
        if (_clockSec - _lastLeftStrikeSec > 0.38f) {
            _pawLeftX.target = 0.0f;
            _pawLeftY.target = 0.0f;
            _pawLeftRot.target = 0.0f;
            _pawLeftPress.target = 0.0f;
        }
        if (_clockSec - _lastRightStrikeSec > 0.38f) {
            _pawRightX.target = 0.0f;
            _pawRightY.target = 0.0f;
            _pawRightRot.target = 0.0f;
            _pawRightPress.target = 0.0f;
        }
        if (_clockSec - _lastStrikeSec > 0.38f) {
            _bodyShiftX.target = 0.0f;
            _bodyTilt.target = 0.0f;
            _kbRock.target = 0.0f;
        }
    } else {
        _typingIdleTailSec += dt;
        _pawLeftX.target = 0.0f;
        _pawLeftY.target = 0.0f;
        _pawLeftRot.target = 0.0f;
        _pawLeftPress.target = 0.0f;
        _pawRightX.target = 0.0f;
        _pawRightY.target = 0.0f;
        _pawRightRot.target = 0.0f;
        _pawRightPress.target = 0.0f;
        _bodyShiftX.target = 0.0f;
        _bodyTilt.target = 0.0f;
        _kbRock.target = 0.0f;
    }

    // Option 1 snappy 60fps damped springs: fast impulse glide to target key, softer return to home row
    bool leftActive = _typingActive && (_clockSec - _lastLeftStrikeSec <= 0.38f);
    bool rightActive = _typingActive && (_clockSec - _lastRightStrikeSec <= 0.38f);
    bool anyActive = _typingActive && (_clockSec - _lastStrikeSec <= 0.38f);
    _pawLeftX.Step(dt, leftActive ? 3600.0f : 340.0f, leftActive ? 120.0f : 28.0f);
    _pawLeftY.Step(dt, leftActive ? 3600.0f : 340.0f, leftActive ? 120.0f : 28.0f);
    _pawLeftPress.Step(dt, 680.0f, 36.0f);
    _pawLeftRot.Step(dt, 320.0f, 24.0f);
    _pawRightX.Step(dt, rightActive ? 3600.0f : 340.0f, rightActive ? 120.0f : 28.0f);
    _pawRightY.Step(dt, rightActive ? 3600.0f : 340.0f, rightActive ? 120.0f : 28.0f);
    _pawRightPress.Step(dt, 680.0f, 36.0f);
    _pawRightRot.Step(dt, 320.0f, 24.0f);
    _kbDip.Snap(0.0f);
    _kbRock.Snap(0.0f);
    _bodyTilt.Step(dt, 240.0f, 18.0f);
    _bodyShiftX.Step(dt, anyActive ? 2400.0f : 240.0f, anyActive ? 98.0f : 24.0f);

    // Emit smoke/sparks/sweat while hot typing
    if (_typingActive && _typingHeat >= 0.56f) {
        bool hot = (_typingHeat >= 0.88f);
        _smokeSpawnAccum += dt;
        float interval = hot ? 0.14f : 0.28f;
        if (_smokeSpawnAccum >= interval) {
            _smokeSpawnAccum = 0.0f;
            EmitSmokePuff(hot);
        }
    }
    if (_typingActive && _typingHeat >= 0.72f) {
        _sparkSpawnAccum += dt;
        float sInt = (_typingHeat >= 0.88f) ? 0.18f : 0.36f;
        if (_sparkSpawnAccum >= sInt) {
            _sparkSpawnAccum = 0.0f;
            EmitHeatSpark();
        }
    }
    if (_typingActive && _typingMood == TypingMood::Overheat) {
        _sweatSpawnAccum += dt;
        if (_sweatSpawnAccum >= 0.13f) {
            _sweatSpawnAccum = 0.0f;
            EmitSweatDrop();
        }
    }

    // Milk tea sip -> chew cycle progression + steam + sparkle on pearl pop
    if (_milkTeaActive) {
        _milkTeaElapsed += dt;
        int curCycle = static_cast<int>(_milkTeaElapsed / kMilkTeaCycleSec);
        float p = std::fmod(_milkTeaElapsed, kMilkTeaCycleSec) / kMilkTeaCycleSec;
        if (curCycle >= 0 && curCycle <= 1 && p >= 0.70f && _lastSipCyclePopped != curCycle) {
            _lastSipCyclePopped = curCycle;
            EmitSipSparkle(pal);
        }
        _steamSpawnAccum += dt;
        if (_steamSpawnAccum >= 0.52f) {
            _steamSpawnAccum = 0.0f;
            EmitWarmSteam(false);
        }
    }

    for (int i = static_cast<int>(_fx.size()) - 1; i >= 0; --i) {
        RigFxParticle& p = _fx[i];
        p.age += dt;
        if (p.age >= p.life) {
            _fx.erase(_fx.begin() + i);
            continue;
        }
        p.x += p.vx * dt;
        p.y += p.vy * dt;
        if (p.kind == RigFxKind::HeatSpark) {
            p.vy += 0.42f * dt;
        } else if (p.kind == RigFxKind::SweatDrop) {
            p.vy += p.gravity * dt;
        } else if (p.kind == RigFxKind::KeyChar) {
            p.vy *= (std::max)(0.0f, 1.0f - 1.4f * dt);
            p.vx *= (std::max)(0.0f, 1.0f - 0.8f * dt);
        }
    }
}

bool PetRigAnimator::HasLingeringTypingFx() const {
    for (const auto& p : _fx) {
        if (p.kind == RigFxKind::SmokePuff || p.kind == RigFxKind::HeatSpark ||
            p.kind == RigFxKind::KeyCapPress || p.kind == RigFxKind::KeyChar ||
            p.kind == RigFxKind::KeyGlow || p.kind == RigFxKind::SweatDrop) {
            return true;
        }
    }
    return false;
}

bool PetRigAnimator::IsHighFpsActive() const {
    if (_typingActive || _milkTeaActive) return true;
    if (HasLingeringTypingFx()) return true;
    if (std::fabs(_pawLeftPress.pos) > 0.004f || std::fabs(_pawRightPress.pos) > 0.004f ||
        std::fabs(_pawLeftX.pos) > 0.003f || std::fabs(_pawRightX.pos) > 0.003f ||
        std::fabs(_kbDip.pos) > 0.003f) return true;
    return false;
}

void PetRigAnimator::SetAuditTypingState(TypingMood mood, float heat, float leftPress, float rightPress, const ThemeColors& pal, bool is3b) {
    _typingActive = true;
    _milkTeaActive = false;
    _typingMood = mood;
    _prevTypingMood = mood;
    _moodFadeElapsed = kTypingMoodFadeSec;
    _typingHeat = Clamp01(heat);
    _typingPeakHeat = _typingHeat;
    _cps = (mood == TypingMood::Overheat) ? 10.5f : ((mood == TypingMood::Intense) ? 7.2f : ((mood == TypingMood::Focused) ? 4.2f : 1.5f));
    _pawLeftX.Snap(0.0f);
    _pawLeftY.Snap(0.0f);
    _pawLeftPress.Snap(leftPress);
    _pawLeftRot.Snap(0.0f);
    _pawRightX.Snap(0.0f);
    _pawRightY.Snap(0.0f);
    _pawRightPress.Snap(rightPress);
    _pawRightRot.Snap(0.0f);
    _kbDip.Snap(0.0f);
    _kbRock.Snap(0.0f);
    _bodyTilt.Snap((mood == TypingMood::Overheat) ? -1.8f : ((mood == TypingMood::Intense) ? 1.5f : 0.0f));
    _fx.clear();

    const PetTypingRigGeom& g = GetTypingGeom(is3b);
    float kx = 0.5f, ky = 0.84f, kw = 0.05f, kh = 0.03f;
    int colRow = (leftPress >= rightPress) ? 2 : 1;
    float colNorm = (leftPress >= rightPress) ? 0.25f : 0.72f;
    ProjectKeyToSprite(g, colRow, colNorm, 0.067f, kx, ky, kw, kh);
    COLORREF kCol = (heat >= 0.56f) ? RGB(255, 148, 42) : pal.accent;
    EmitKeyCapPress(kx, ky, kw, kh, kCol, false);

    if (mood == TypingMood::Intense || mood == TypingMood::Overheat) {
        RawKeyStrike s1{};
        s1.label[0] = L'A';
        EmitKeyCharPop(0.24f, 0.76f, g.kbTop, s1, kCol);
        RawKeyStrike s2{};
        s2.label[0] = L'7';
        EmitKeyCharPop(0.76f, 0.74f, g.kbTop, s2, kCol);
        for (auto& p : _fx) {
            if (p.kind == RigFxKind::KeyChar) { p.age = 0.20f; }
        }

        static const float kSmokeXs6[6] = { 0.13f, 0.21f, 0.17f, 0.79f, 0.87f, 0.83f };
        static const float kSmokeYs6[6] = { 0.72f, 0.64f, 0.56f, 0.71f, 0.63f, 0.55f };
        static const float kSmokeXs3[3] = { 0.16f, 0.82f, 0.86f };
        static const float kSmokeYs3[3] = { 0.70f, 0.68f, 0.60f };
        int puffs = (mood == TypingMood::Overheat) ? 6 : 3;
        for (int i = 0; i < puffs; ++i) {
            RigFxParticle sm{};
            sm.kind = RigFxKind::SmokePuff;
            sm.x = (mood == TypingMood::Overheat) ? kSmokeXs6[i] : kSmokeXs3[i];
            sm.y = (mood == TypingMood::Overheat) ? kSmokeYs6[i] : kSmokeYs3[i];
            sm.size = (mood == TypingMood::Overheat) ? 0.056f : 0.044f;
            sm.age = 0.26f + 0.08f * (i % 3);
            sm.life = 1.0f;
            sm.phase = static_cast<float>(i) * 1.3f;
            AddFx(sm);
        }
        static const float kSparkXs[5] = { 0.15f, 0.25f, 0.74f, 0.84f, 0.50f };
        static const float kSparkYs[5] = { 0.67f, 0.74f, 0.72f, 0.66f, 0.76f };
        int sparks = (mood == TypingMood::Overheat) ? 5 : 2;
        for (int i = 0; i < sparks; ++i) {
            RigFxParticle sp{};
            sp.kind = RigFxKind::HeatSpark;
            sp.x = kSparkXs[(mood == TypingMood::Overheat) ? i : (i * 2)];
            sp.y = kSparkYs[(mood == TypingMood::Overheat) ? i : (i * 2)];
            sp.size = 0.020f;
            sp.age = 0.10f;
            sp.life = 0.50f;
            sp.color = (i % 2 == 0) ? RGB(255, 166, 43) : RGB(244, 92, 44);
            AddFx(sp);
        }
    }
    if (mood == TypingMood::Overheat) {
        static const struct { float x, y, sz, age, life, rot; } kSweatAudit[7] = {
            { 0.76f, 0.29f, 0.029f, 0.22f, 0.86f,  0.00f },
            { 0.81f, 0.36f, 0.024f, 0.35f, 0.88f,  0.00f },
            { 0.23f, 0.30f, 0.027f, 0.26f, 0.86f,  0.00f },
            { 0.19f, 0.39f, 0.022f, 0.40f, 0.84f,  0.00f },
            { 0.84f, 0.24f, 0.020f, 0.18f, 0.62f, -0.55f },
            { 0.15f, 0.25f, 0.019f, 0.20f, 0.60f,  0.55f },
            { 0.74f, 0.42f, 0.021f, 0.45f, 0.82f,  0.00f }
        };
        for (int i = 0; i < 7; ++i) {
            RigFxParticle sw{};
            sw.kind = RigFxKind::SweatDrop;
            sw.x = kSweatAudit[i].x;
            sw.y = kSweatAudit[i].y;
            sw.size = kSweatAudit[i].sz;
            sw.age = kSweatAudit[i].age;
            sw.life = kSweatAudit[i].life;
            sw.rotRad = kSweatAudit[i].rot;
            AddFx(sw);
        }
    }
}

void PetRigAnimator::SetAuditTypingKeyShowcase(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal) {
    _typingActive = true;
    _milkTeaActive = false;
    _typingMood = TypingMood::Focused;
    _prevTypingMood = TypingMood::Focused;
    _moodFadeElapsed = kTypingMoodFadeSec;
    _typingHeat = 0.30f;
    _typingPeakHeat = 0.30f;
    _cps = 3.8f;
    _fx.clear();

    _pawLeftX.Snap(0.0f); _pawLeftY.Snap(0.0f); _pawLeftPress.Snap(0.0f); _pawLeftRot.Snap(0.0f);
    _pawRightX.Snap(0.0f); _pawRightY.Snap(0.0f); _pawRightPress.Snap(0.0f); _pawRightRot.Snap(0.0f);
    _bodyShiftX.Snap(0.0f); _bodyTilt.Snap(0.0f);

    const PetTypingRigGeom& g = GetTypingGeom(is3b);
    float kx = 0.5f, ky = 0.84f, kw = 0.05f, kh = 0.03f;
    ProjectKeyToSprite(g, strike.row, strike.colNorm, strike.widthNorm, kx, ky, kw, kh);

    bool doLeft = (strike.zone == KeyStrikeZone::Left || strike.zone == KeyStrikeZone::Both);
    bool doRight = (strike.zone == KeyStrikeZone::Right || strike.zone == KeyStrikeZone::Both);
    TargetPawForStrike(strike, is3b, doLeft, doRight, 0.0f);
    if (doLeft) {
        _pawLeftX.Snap(_pawLeftX.target);
        _pawLeftY.Snap(_pawLeftY.target);
        _pawLeftRot.Snap(_pawLeftRot.target);
        _pawLeftPress.Snap(0.55f);
    }
    if (doRight) {
        _pawRightX.Snap(_pawRightX.target);
        _pawRightY.Snap(_pawRightY.target);
        _pawRightRot.Snap(_pawRightRot.target);
        _pawRightPress.Snap(0.55f);
    }
    _kbDip.Snap(0.0f);
    _kbRock.Snap(0.0f);
    _bodyShiftX.Snap(_bodyShiftX.target);
    _bodyTilt.Snap(_bodyTilt.target);

    EmitKeyCapPress(kx, ky, kw, kh, pal.accent, false);
    EmitKeyCharPop(kx, ky, g.kbTop, strike, pal.accent);
    for (auto& fx : _fx) {
        if (fx.kind == RigFxKind::KeyChar) {
            fx.age = 0.19f;
            fx.x += fx.vx * fx.age * 1.4f;
            fx.y += fx.vy * fx.age * 1.6f;
        }
    }
}

void PetRigAnimator::SetAuditMilkTeaState(float elapsedSec) {
    _typingActive = false;
    _milkTeaActive = true;
    _milkTeaElapsed = elapsedSec;
    _fx.clear();

    RigFxParticle st1{};
    st1.kind = RigFxKind::WarmSteam;
    st1.x = 0.42f;
    st1.y = 0.68f;
    st1.size = 0.030f;
    st1.age = 0.35f;
    st1.life = 1.2f;
    st1.phase = 0.4f;
    AddFx(st1);

    RigFxParticle st2{};
    st2.kind = RigFxKind::WarmSteam;
    st2.x = 0.58f;
    st2.y = 0.66f;
    st2.size = 0.026f;
    st2.age = 0.52f;
    st2.life = 1.2f;
    st2.phase = 2.1f;
    AddFx(st2);

    float p = std::fmod((std::max)(0.0f, elapsedSec), kMilkTeaCycleSec) / kMilkTeaCycleSec;
    if (p >= 0.70f) {
        RigFxParticle sp{};
        sp.kind = RigFxKind::SipSparkle;
        sp.x = 0.84f;
        sp.y = 0.42f;
        sp.size = 0.036f;
        sp.age = 0.22f;
        sp.life = 0.7f;
        sp.color = RGB(245, 168, 24);
        AddFx(sp);
    }
}

bool PetRigAnimator::VerifyArmMeshNoFold(
    const RigArmPatch& patch,
    bool is3b,
    bool isLeft,
    float offXNorm,
    float offYNorm,
    float pressAmt,
    float aimDeg) {
    if (patch.width <= 1 || patch.height <= 1 || patch.pbgra.empty()) return false;
    const PetTypingRigGeom& g = GetTypingGeom(is3b);
    ArmDeformParams dp = BuildArmDeformParams(g, is3b, isLeft, offXNorm, offYNorm, pressAmt, aimDeg);
    std::array<SkinnedVert, (kArmMeshN + 1) * (kArmMeshN + 1)> grid{};
    BuildSkinnedArmGrid(patch, dp, grid);
    for (const auto& v : grid) {
        if (!std::isfinite(v.x) || !std::isfinite(v.y)) return false;
    }
    for (int j = 0; j < kArmMeshN; ++j) {
        for (int i = 0; i < kArmMeshN; ++i) {
            const SkinnedVert& v00 = grid[static_cast<size_t>(j) * (kArmMeshN + 1) + i];
            const SkinnedVert& v10 = grid[static_cast<size_t>(j) * (kArmMeshN + 1) + i + 1];
            const SkinnedVert& v01 = grid[static_cast<size_t>(j + 1) * (kArmMeshN + 1) + i];
            const SkinnedVert& v11 = grid[static_cast<size_t>(j + 1) * (kArmMeshN + 1) + i + 1];
            if (EdgeCross(v00, v10, v11.x, v11.y) <= 0.0f) return false;
            if (EdgeCross(v00, v11, v01.x, v01.y) <= 0.0f) return false;
        }
    }
    return true;
}

void PetRigAnimator::RenderTyping(
    ID2D1RenderTarget* rt,
    ID2D1Bitmap* const rigBmps[kPetRigFrameCount],
    bool is3b,
    float spriteX,
    float spriteY,
    float spriteSize,
    float breathT,
    float extraTiltDeg,
    const ThemeColors& pal,
    ID2D1SolidColorBrush* brush,
    IDWriteTextFormat* keyCharFmt,
    const RigArmPatch* leftArmPatch,
    const RigArmPatch* rightArmPatch,
    ID2D1Bitmap* const dynArmBmps[2]) const {
    if (!rt || !brush) return;
    const PetTypingRigGeom& g = GetTypingGeom(is3b);

    float slow = std::sin(breathT * 2.2f);
    float bodyBobY = -std::fabs(std::sin(breathT * ((_typingMood >= TypingMood::Intense) ? 7.5f : 3.2f))) *
        ((_typingMood == TypingMood::Overheat) ? 0.014f : ((_typingMood == TypingMood::Intense) ? 0.011f : 0.005f)) * spriteSize;
    float sx = 1.0f + 0.010f * slow;
    float sy = 1.0f - 0.012f * slow;
    float rotDeg = extraTiltDeg + _bodyTilt.pos + 0.7f * std::sin(breathT * 1.6f);

    float pivotX = spriteX + spriteSize * 0.50f;
    float pivotY = spriteY + spriteSize * 0.84f;
    D2D1_RECT_F destRect = D2D1::RectF(spriteX, spriteY, spriteX + spriteSize, spriteY + spriteSize);

    // 1. Body layer with smooth mood crossfade + horizontal weight shift (defensive finiteness + angle clamps)
    float rotDegClamped = ClampF(std::isfinite(rotDeg) ? rotDeg : 0.0f, -22.0f, 22.0f);
    float bodyShiftPx = ClampF(std::isfinite(_bodyShiftX.pos) ? _bodyShiftX.pos : 0.0f, -0.036f, 0.036f) * spriteSize;
    D2D1::Matrix3x2F bodyMat =
        D2D1::Matrix3x2F::Translation(-pivotX, -pivotY) *
        D2D1::Matrix3x2F::Scale(sx, sy) *
        D2D1::Matrix3x2F::Rotation(rotDegClamped) *
        D2D1::Matrix3x2F::Translation(pivotX + bodyShiftPx, pivotY + bodyBobY);
    rt->SetTransform(bodyMat);

    ID2D1Bitmap* curBody = BodyBmpForMood(rigBmps, _typingMood);
    ID2D1Bitmap* prevBody = BodyBmpForMood(rigBmps, _prevTypingMood);
    float fadeA = (_moodFadeElapsed >= kTypingMoodFadeSec) ? 1.0f : Clamp01(_moodFadeElapsed / kTypingMoodFadeSec);
    if (fadeA < 0.99f && prevBody && prevBody != curBody) {
        rt->DrawBitmap(prevBody, destRect, 1.0f - fadeA, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
        if (curBody) rt->DrawBitmap(curBody, destRect, fadeA, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
    } else if (curBody) {
        rt->DrawBitmap(curBody, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
    }
    rt->SetTransform(D2D1::Matrix3x2F::Identity());

    // 2. Warm heat glow bed underneath stationary keyboard when intense / overheating (NO keyboard shaking!)
    float kbCx = spriteX + (g.kbLeft + g.kbRight) * 0.5f * spriteSize;
    if (_typingHeat >= 0.48f) {
        float hNorm = Clamp01((_typingHeat - 0.48f) / 0.52f);
        float glowCy = spriteY + (g.kbTop + (g.kbBottom - g.kbTop) * 0.34f) * spriteSize;
        float glowRx = (g.kbRight - g.kbLeft) * 0.49f * spriteSize;
        float glowRy = (g.kbBottom - g.kbTop) * 0.46f * spriteSize;
        COLORREF glowCol = (_typingHeat >= 0.88f) ? RGB(244, 86, 42) : RGB(250, 160, 48);
        brush->SetColor(ToD2D(glowCol, 0.14f * hNorm));
        rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(kbCx, glowCy), glowRx * 1.10f, glowRy * 1.15f), brush);
        brush->SetColor(ToD2D(glowCol, 0.22f * hNorm));
        rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(kbCx, glowCy), glowRx * 0.86f, glowRy * 0.82f), brush);
    }

    // 3. Rock-solid stationary keyboard layer across all 4 moods
    if (ID2D1Bitmap* kbBmp = RigBmp(rigBmps, PetRigFrame::TypingKeyboard)) {
        rt->DrawBitmap(kbBmp, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
    }

    // 4. Physical 3D depressed keycap + dark switch socket + forward tap ripple ON TOP of keyboard, UNDER paws
    for (const auto& p : _fx) {
        if (p.kind == RigFxKind::KeyCapPress || p.kind == RigFxKind::KeyGlow) {
            DrawRigFxParticle(rt, brush, keyCharFmt, p, spriteX, spriteY, spriteSize, pal);
        }
    }

    // 5. 12x12 Pinned-Shoulder 2D Skinned Mesh outer-embracing arms (shoulder 100% locked to bodyMat, paw rigid!)
    auto drawSkinnedArm = [&](int sideIdx, PetRigFrame frame, bool isLeft, const RigArmPatch* patch, float offXNorm, float offYNorm, float pressAmt, float aimDeg) {
        float pr = ClampF(std::isfinite(pressAmt) ? pressAmt : 0.0f, -0.10f, 1.25f);
        if (patch && patch->width > 1 && patch->height > 1 && !patch->pbgra.empty()) {
            std::vector<uint32_t> tileBuf(static_cast<size_t>(kArmTileW) * kArmTileH, 0u);
            float tileX = 0.0f, tileY = 0.0f, tipCx = 0.0f, tipCy = 0.0f;
            WarpSkinnedArmPatch(*patch, g, is3b, isLeft, offXNorm, offYNorm, pr, aimDeg, tileBuf.data(), tileX, tileY, tipCx, tipCy);

            // Soft contact shadow ellipse beneath transformed fingertip on stationary keyboard
            D2D1_POINT_2F tipLocal = D2D1::Point2F(
                spriteX + (tipCx / 256.0f) * spriteSize,
                spriteY + (tipCy / 256.0f) * spriteSize);
            D2D1_POINT_2F tipNow = bodyMat.TransformPoint(tipLocal);
            float shAlpha = (is3b ? 0.22f : 0.34f) * Clamp01(0.42f + pr * 0.58f);
            brush->SetColor(D2D1::ColorF(0.04f, 0.05f, 0.06f, shAlpha));
            rt->FillEllipse(D2D1::Ellipse(tipNow, 0.036f * spriteSize, 0.015f * spriteSize), brush);

            ID2D1Bitmap* targetBmp = dynArmBmps ? dynArmBmps[sideIdx] : nullptr;
            bool tempBmp = false;
            if (!targetBmp) {
                D2D1_BITMAP_PROPERTIES bp = D2D1::BitmapProperties(
                    D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
                    96.0f, 96.0f);
                if (SUCCEEDED(rt->CreateBitmap(D2D1::SizeU(kArmTileW, kArmTileH), tileBuf.data(), kArmTileW * 4, &bp, &targetBmp)) && targetBmp) {
                    tempBmp = true;
                }
            } else {
                D2D1_RECT_U dstU = D2D1::RectU(0, 0, kArmTileW, kArmTileH);
                targetBmp->CopyFromMemory(&dstU, tileBuf.data(), kArmTileW * 4);
            }
            if (targetBmp) {
                D2D1_RECT_F tileDest = D2D1::RectF(
                    spriteX + (tileX / 256.0f) * spriteSize,
                    spriteY + (tileY / 256.0f) * spriteSize,
                    spriteX + ((tileX + kArmTileW) / 256.0f) * spriteSize,
                    spriteY + ((tileY + kArmTileH) / 256.0f) * spriteSize);
                rt->SetTransform(bodyMat);
                rt->DrawBitmap(targetBmp, tileDest, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
                rt->SetTransform(D2D1::Matrix3x2F::Identity());
                if (tempBmp) targetBmp->Release();
            }
            return;
        }
        // Safe fallback if patch unavailable
        if (ID2D1Bitmap* pb = RigBmp(rigBmps, frame)) {
            rt->SetTransform(bodyMat);
            rt->DrawBitmap(pb, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
            rt->SetTransform(D2D1::Matrix3x2F::Identity());
        }
    };
    drawSkinnedArm(0, PetRigFrame::TypingPawLeft,  true,  leftArmPatch,  _pawLeftX.pos,  _pawLeftY.pos,  _pawLeftPress.pos,  _pawLeftRot.pos);
    drawSkinnedArm(1, PetRigFrame::TypingPawRight, false, rightArmPatch, _pawRightX.pos, _pawRightY.pos, _pawRightPress.pos, _pawRightRot.pos);

    // 6. Collar foreground overlay strictly under faces & above kbTop so scarf/neckerchief overlaps pinned shoulder roots!
    if (ID2D1Bitmap* collarBmp = RigBmp(rigBmps, PetRigFrame::TypingCollarOverlay)) {
        rt->SetTransform(bodyMat);
        rt->DrawBitmap(collarBmp, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
        rt->SetTransform(D2D1::Matrix3x2F::Identity());
    }

    // 7. Smoke puffs, sparks, sweat drops, then outward floating KeyChar mini-caps on top
    for (const auto& p : _fx) {
        if (p.kind == RigFxKind::SmokePuff || p.kind == RigFxKind::HeatSpark || p.kind == RigFxKind::SweatDrop) {
            DrawRigFxParticle(rt, brush, keyCharFmt, p, spriteX, spriteY, spriteSize, pal);
        }
    }
    for (const auto& p : _fx) {
        if (p.kind == RigFxKind::KeyChar) {
            DrawRigFxParticle(rt, brush, keyCharFmt, p, spriteX, spriteY, spriteSize, pal);
        }
    }
}

void PetRigAnimator::RenderMilkTea(
    ID2D1RenderTarget* rt,
    ID2D1Bitmap* const rigBmps[kPetRigFrameCount],
    bool is3b,
    float spriteX,
    float spriteY,
    float spriteSize,
    float breathT,
    float extraTiltDeg,
    const ThemeColors& pal,
    ID2D1SolidColorBrush* brush) const {
    if (!rt || !brush) return;
    const PetMilkTeaRigGeom& g = GetMilkTeaGeom(is3b);

    float p = std::fmod((std::max)(0.0f, _milkTeaElapsed), kMilkTeaCycleSec) / kMilkTeaCycleSec;
    bool inSip = (p < 0.68f);
    bool inTrans = (p >= 0.68f && p < 0.78f);
    float suckEnv = inSip ? std::sin((p / 0.68f) * kPi) : 0.0f;
    float suckPulse = 0.70f + 0.30f * std::sin(p * 20.0f);
    float chewFade = inSip ? 0.0f : (inTrans ? ((p - 0.68f) / 0.10f) : 1.0f);
    float chewU = (p >= 0.78f) ? ((p - 0.78f) / 0.22f) : 0.0f;
    float chewBeat = (p >= 0.78f) ? std::sin(chewU * 2.0f * kPi) : 0.0f;

    float sx = 1.0f + 0.010f * std::sin(breathT * 2.2f);
    float sy = 1.0f - 0.010f * std::sin(breathT * 2.2f);
    if (inSip) {
        sx -= 0.028f * suckEnv * suckPulse;
        sy += 0.018f * suckEnv * suckPulse;
    } else if (!inTrans) {
        sx += 0.040f * std::fabs(chewBeat);
        sy -= 0.030f * std::fabs(chewBeat);
    }
    float happyNodDeg = (p >= 0.72f) ? std::sin(((p - 0.72f) / 0.28f) * kPi) * 2.2f : 0.0f;
    float bodySway = ClampF(std::isfinite(extraTiltDeg) ? extraTiltDeg : 0.0f, -20.0f, 20.0f) +
        std::sin(breathT * 2.6f) * 1.1f + happyNodDeg;
    float sipLift = inSip ? (std::sin((p / 0.68f) * kPi) * 0.008f) : 0.0f;

    float pivotX = spriteX + spriteSize * 0.50f;
    float pivotY = spriteY + spriteSize * 0.88f;
    float bodyOffY = -sipLift * spriteSize;
    D2D1_RECT_F destRect = D2D1::RectF(spriteX, spriteY, spriteX + spriteSize, spriteY + spriteSize);

    D2D1::Matrix3x2F bodyMat =
        D2D1::Matrix3x2F::Translation(-pivotX, -pivotY) *
        D2D1::Matrix3x2F::Scale(sx, sy) *
        D2D1::Matrix3x2F::Rotation(bodySway) *
        D2D1::Matrix3x2F::Translation(pivotX, pivotY + bodyOffY);

    // Layer 1: Unified seamless full-body MilkTeaSipFull <-> MilkTeaChewFull crossfade
    rt->SetTransform(bodyMat);
    ID2D1Bitmap* sipBmp = RigBmp(rigBmps, PetRigFrame::MilkTeaSipFull);
    ID2D1Bitmap* chewBmp = RigBmp(rigBmps, PetRigFrame::MilkTeaChewFull);
    if (chewFade <= 0.01f || !chewBmp) {
        if (sipBmp) rt->DrawBitmap(sipBmp, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
    } else if (chewFade >= 0.99f) {
        rt->DrawBitmap(chewBmp, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
    } else {
        if (sipBmp) rt->DrawBitmap(sipBmp, destRect, 1.0f - chewFade, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
        rt->DrawBitmap(chewBmp, destRect, chewFade, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
    }

    // Layer 2: Rising dark brown sugar boba pearls + suction bubbles strictly inside the vertical straw shaft
    if (chewFade < 0.85f) {
        float shaftCx = spriteX + g.strawCenterX * spriteSize;
        float shaftW = (std::max)(3.0f, g.strawWidth * spriteSize);
        float shaftTop = spriteY + g.strawTopY * spriteSize;
        float shaftBot = spriteY + g.strawBottomY * spriteSize;
        D2D1_RECT_F clipRc = D2D1::RectF(shaftCx - shaftW * 0.48f, shaftTop, shaftCx + shaftW * 0.48f, shaftBot);
        rt->PushAxisAlignedClip(clipRc, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);

        brush->SetColor(D2D1::ColorF(0.98f, 0.96f, 0.92f, 0.16f * (1.0f - chewFade)));
        rt->FillRectangle(D2D1::RectF(shaftCx - shaftW * 0.42f, shaftTop, shaftCx + shaftW * 0.42f, shaftBot), brush);

        auto drawRisingPearl = [&](float normStart, float normEnd, float delay, float radiusScale) {
            float localP = (p - delay) / (std::max)(0.05f, 0.68f - delay);
            if (localP < 0.0f || localP > 1.02f) return;
            float eased = localP * localP * 0.55f + localP * 0.45f;
            float py = shaftBot + (shaftTop - shaftBot) * (normStart + (normEnd - normStart) * eased);
            float pr = shaftW * 0.42f * radiusScale;
            float fade = (localP > 0.88f) ? (1.0f - (localP - 0.88f) / 0.14f) : 1.0f;
            fade = Clamp01(fade) * (1.0f - chewFade);
            brush->SetColor(D2D1::ColorF(0.32f, 0.18f, 0.09f, 0.90f * fade));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(shaftCx, py), pr * 1.02f, pr * 1.06f), brush);
            brush->SetColor(D2D1::ColorF(0.14f, 0.07f, 0.04f, 0.96f * fade));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(shaftCx, py), pr * 0.84f, pr * 0.88f), brush);
            brush->SetColor(D2D1::ColorF(1.0f, 0.97f, 0.92f, 0.86f * fade));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(shaftCx - pr * 0.28f, py - pr * 0.28f), (std::max)(0.65f, pr * 0.26f), (std::max)(0.65f, pr * 0.26f)), brush);
        };
        drawRisingPearl(0.08f, 1.02f, 0.00f, 1.00f);
        drawRisingPearl(0.00f, 0.82f, 0.16f, 0.92f);

        for (int bi = 0; bi < 2; ++bi) {
            float bp = std::fmod(p * 1.45f + 0.35f * static_cast<float>(bi), 1.0f);
            float by = shaftBot + (shaftTop - shaftBot) * bp;
            float bx = shaftCx + ((bi == 0) ? -shaftW * 0.20f : shaftW * 0.22f);
            float br = (std::max)(0.6f, shaftW * 0.12f);
            brush->SetColor(D2D1::ColorF(1.0f, 0.96f, 0.88f, 0.58f * (1.0f - bp * 0.5f) * (1.0f - chewFade)));
            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(bx, by), br, br), brush);
        }

        float glW = (std::max)(0.65f, shaftW * 0.12f);
        brush->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 0.44f * (1.0f - chewFade)));
        rt->FillRectangle(D2D1::RectF(shaftCx - shaftW * 0.38f, shaftTop, shaftCx - shaftW * 0.38f + glW, shaftBot), brush);
        brush->SetColor(D2D1::ColorF(1.0f, 1.0f, 1.0f, 0.22f * (1.0f - chewFade)));
        rt->FillRectangle(D2D1::RectF(shaftCx + shaftW * 0.26f, shaftTop, shaftCx + shaftW * 0.26f + glW * 0.7f, shaftBot), brush);

        rt->PopAxisAlignedClip();
    }
    rt->SetTransform(D2D1::Matrix3x2F::Identity());

    // Layer 3: Rising warm steam & sip sparkle particles
    for (const auto& fx : _fx) {
        if (fx.kind == RigFxKind::WarmSteam || fx.kind == RigFxKind::SipSparkle) {
            DrawRigFxParticle(rt, brush, nullptr, fx, spriteX, spriteY, spriteSize, pal);
        }
    }
}

} // namespace rime
