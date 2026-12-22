#pragma once

#include "pet_manifest_gen.h"
#include "theme.h"
#include <d2d1.h>
#include <dwrite.h>
#include <cmath>
#include <cstdint>
#include <vector>

namespace rime {

struct RigArmPatch;

enum class KeyStrikeZone : int {
    Left = 0,
    Right = 1,
    Both = 2
};

enum class FingerSlot : int {
    Pinky = 0,
    Ring = 1,
    Middle = 2,
    Index = 3,
    Thumb = 4
};

struct RawKeyStrike {
    KeyStrikeZone zone = KeyStrikeZone::Left;
    int row = 2;              // 0..4 (top number row -> bottom space row)
    float colNorm = 0.5f;     // 0..1 across 15u ANSI keyboard
    float widthNorm = 0.067f; // relative width in 0..1
    FingerSlot finger = FingerSlot::Index;
    wchar_t label[4]{};       // e.g. L"a", L"A", L"!", L"7", L"↵", L"•", or L""
    bool isSpecial = false;   // true for ↵ ⌫ ␣ ⇥ ↑↓←→
    bool isMasked = false;    // true when masked as • in password field
};

enum class TypingMood : int {
    Calm = 0,
    Focused = 1,
    Intense = 2,
    Overheat = 3
};

enum class RigFxKind : int {
    KeyGlow = 0,
    KeyCapPress = 1,
    KeyChar = 2,
    SmokePuff = 3,
    HeatSpark = 4,
    SweatDrop = 5,
    WarmSteam = 6,
    SipSparkle = 7
};

struct Spring1D {
    float pos = 0.0f;
    float vel = 0.0f;
    float target = 0.0f;

    void Step(float dt, float stiffness, float damping) {
        if (!std::isfinite(pos) || !std::isfinite(vel) || !std::isfinite(target)) {
            Snap(std::isfinite(target) ? target : 0.0f);
            return;
        }
        if (dt <= 0.0f) return;
        if (dt > 0.25f) dt = 0.25f;
        int steps = static_cast<int>(std::ceil(dt / 0.004f));
        if (steps < 1) steps = 1;
        if (steps > 64) steps = 64;
        float h = dt / static_cast<float>(steps);
        for (int i = 0; i < steps; ++i) {
            float acc = (target - pos) * stiffness - vel * damping;
            vel += acc * h;
            pos += vel * h;
        }
        if (!std::isfinite(pos) || !std::isfinite(vel)) {
            Snap(target);
        }
    }

    void Snap(float v) {
        if (!std::isfinite(v)) v = 0.0f;
        pos = v;
        target = v;
        vel = 0.0f;
    }
};

struct RigFxParticle {
    RigFxKind kind = RigFxKind::SmokePuff;
    float x = 0.5f;      // normalized 0..1 inside sprite square
    float y = 0.5f;
    float w = 0.06f;     // normalized width for KeyCapPress
    float h = 0.04f;     // normalized height for KeyCapPress
    float vx = 0.0f;
    float vy = 0.0f;
    float size = 0.04f;  // normalized relative to spriteSize
    float age = 0.0f;
    float life = 1.0f;
    float phase = 0.0f;
    float gravity = 0.0f;
    float rotRad = 0.0f;
    wchar_t text[4]{};
    bool isSpecial = false;
    bool isMasked = false;
    COLORREF color = RGB(240, 240, 240);
};

class PetRigAnimator {
public:
    PetRigAnimator();

    void OnTypingKeyStrike(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal);
    void OnTypingKeyHold(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal);
    void OnTypingKeyRelease(KeyStrikeZone zone);
    void BeginTypingSession();
    void EndTypingSession();
    void BeginMilkTea();
    void EndMilkTea();

    void Step(float dt, bool typingActive, bool milkTeaActive, const ThemeColors& pal);

    bool IsHighFpsActive() const;
    bool HasLingeringTypingFx() const;
    bool IsTypingActive() const { return _typingActive; }
    TypingMood CurrentTypingMood() const { return _typingMood; }
    float TypingHeat() const { return _typingHeat; }
    float TypingPeakHeat() const { return _typingPeakHeat; }
    float TypingSessionDuration() const { return _typingSessionSec; }
    float CurrentCps() const { return _cps; }
    float MilkTeaElapsed() const { return _milkTeaElapsed; }
    float LastLeftPawPress() const { return _pawLeftPress.pos; }
    float LastRightPawPress() const { return _pawRightPress.pos; }
    float LeftPawOffX() const { return _pawLeftX.pos; }
    float RightPawOffX() const { return _pawRightX.pos; }
    float KbDip() const { return _kbDip.pos; }
    float BodyShiftX() const { return _bodyShiftX.pos; }
    size_t FxCount() const { return _fx.size(); }
    size_t KeyCharFxCount() const;
    size_t SweatFxCount() const;

    static void ProjectKeyToSprite(
        const PetTypingRigGeom& g,
        int row,
        float colNorm,
        float widthNorm,
        float& outX,
        float& outY,
        float& outW,
        float& outH);

    void SetAuditTypingState(TypingMood mood, float heat, float leftPress, float rightPress, const ThemeColors& pal, bool is3b = false);
    void SetAuditTypingKeyShowcase(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal);
    void SetAuditMilkTeaState(float elapsedSec);

    static constexpr int kArmTileW = 176;
    static constexpr int kArmTileH = 116;
    static bool VerifyArmMeshNoFold(
        const RigArmPatch& patch,
        bool is3b,
        bool isLeft,
        float offXNorm,
        float offYNorm,
        float pressAmt,
        float aimDeg);

    void RenderTyping(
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
        const RigArmPatch* leftArmPatch = nullptr,
        const RigArmPatch* rightArmPatch = nullptr,
        ID2D1Bitmap* const dynArmBmps[2] = nullptr) const;

    void RenderMilkTea(
        ID2D1RenderTarget* rt,
        ID2D1Bitmap* const rigBmps[kPetRigFrameCount],
        bool is3b,
        float spriteX,
        float spriteY,
        float spriteSize,
        float breathT,
        float extraTiltDeg,
        const ThemeColors& pal,
        ID2D1SolidColorBrush* brush) const;

    static constexpr float kMilkTeaDurationSec = 3.60f;
    static constexpr float kMilkTeaCycleSec = 1.80f;
    static constexpr float kTypingMoodFadeSec = 0.14f;

private:
    static const PetTypingRigGeom& GetTypingGeom(bool is3b);
    static const PetMilkTeaRigGeom& GetMilkTeaGeom(bool is3b);
    static float FingerLateralBias(FingerSlot finger, bool isLeft);
    static float FingerWristRotDeg(FingerSlot finger, bool isLeft);
    void TargetPawForStrike(const RawKeyStrike& strike, bool is3b, bool targetLeft, bool targetRight, float pressVel);
    void AddFx(const RigFxParticle& p);
    void EmitKeyCapPress(float kx, float ky, float kw, float kh, COLORREF col, bool refreshExisting);
    void EmitKeyCharPop(float kx, float ky, float kbTop, const RawKeyStrike& strike, COLORREF col);
    void EmitSmokePuff(bool intense);
    void EmitHeatSpark();
    void EmitSweatDrop();
    void EmitWarmSteam(bool is3b);
    void EmitSipSparkle(const ThemeColors& pal);
    void PruneOldStrikes(float nowSec);
    void UpdateTypingMood();
    void ResetTypingMetrics();

    uint32_t _rng = 0x51A7F3C9u;
    float _clockSec = 0.0f;

    // Typing rig state
    bool _typingActive = false;
    float _typingSessionSec = 0.0f;
    float _typingIdleTailSec = 0.0f;
    float _typingHeat = 0.0f;
    float _typingPeakHeat = 0.0f;
    float _cps = 0.0f;
    TypingMood _typingMood = TypingMood::Calm;
    TypingMood _prevTypingMood = TypingMood::Calm;
    float _moodFadeElapsed = kTypingMoodFadeSec;
    float _smokeSpawnAccum = 0.0f;
    float _sparkSpawnAccum = 0.0f;
    float _sweatSpawnAccum = 0.0f;
    int _sweatSideSeq = 0;
    float _lastStrikeSec = -10.0f;
    float _lastLeftStrikeSec = -10.0f;
    float _lastRightStrikeSec = -10.0f;
    float _lastLeftTipX = 0.326f;
    float _lastLeftTipY = 0.855f;
    float _lastRightTipX = 0.670f;
    float _lastRightTipY = 0.855f;

    Spring1D _pawLeftX;
    Spring1D _pawLeftY;
    Spring1D _pawLeftPress;
    Spring1D _pawLeftRot;
    Spring1D _pawRightX;
    Spring1D _pawRightY;
    Spring1D _pawRightPress;
    Spring1D _pawRightRot;
    Spring1D _kbDip;
    Spring1D _kbRock;
    Spring1D _bodyTilt;
    Spring1D _bodyShiftX;

    static constexpr int kStrikeBufLen = 64;
    float _strikeTimes[kStrikeBufLen]{};
    int _strikeHead = 0;
    int _strikeCount = 0;

    // Milk tea rig state
    bool _milkTeaActive = false;
    float _milkTeaElapsed = 0.0f;
    float _steamSpawnAccum = 0.0f;
    int _lastSipCyclePopped = -1;

    std::vector<RigFxParticle> _fx;
};

} // namespace rime
