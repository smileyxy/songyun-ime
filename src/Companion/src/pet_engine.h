#pragma once

#include "festival_calendar.h"
#include "pet_manifest_gen.h"
#include "pet_rig.h"
#include "theme.h"
#include <d2d1.h>
#include <dwrite.h>
#include <cstdint>
#include <string>
#include <vector>

namespace rime {

struct RigArmPatch;

PetIdleFreq ParsePetIdleFreq(const std::wstring& key);

struct PetParticle {
    std::wstring text;
    float normX = 0.5f;
    float normY = 0.25f;
    float vx = 0.0f;
    float vy = -20.0f;
    float age = 0.0f;
    float life = 1.0f;
    COLORREF color = RGB(15, 122, 82);
};

class PetMotionEngine {
public:
    PetMotionEngine();

    bool IsBurstActive() const;
    bool IsHighFpsRigActive() const { return _rig.IsHighFpsActive(); }
    bool IsEdgePeekTransitioning(bool targetPeeking) const;
    float PeekProgress() const { return _peekProgress; }

    void SetDragTilt(float velocityX);
    void SetHoverTilt(float deg);
    void SetPetSquish(float amount);
    void SetIdleFreq(PetIdleFreq freq);
    void NoteDirectUserInteraction();
    void UpdateTypingActivity(bool candidateVisible, float dt, bool allowAutoIdles, const ThemeColors& pal);
    void OnTypingKeyStrike(const RawKeyStrike& strike, bool is3b, bool allowTyping, const ThemeColors& pal);
    void OnTypingKeyHold(const RawKeyStrike& strike, bool is3b, bool allowTyping, const ThemeColors& pal);
    void OnTypingKeyRelease(KeyStrikeZone zone);
    bool ShouldOfferMilkTeaAfterTyping() const;
    const PetRigAnimator& Rig() const { return _rig; }
    PetRigAnimator& RigMutable() { return _rig; }
    static bool IsCandidateWindowRect(int widthPx, int heightPx, float dpiScale);
    void SetRestState(PetExpr restCostumeExpr, PetFestival activeFestival, const ThemeColors& pal, bool triggerStarburst);
    void TriggerAction(PetExpr expr, const ThemeColors& pal, bool emitParticles);
    void TriggerMagicTransform(const ThemeColors& pal);
    void TriggerClickReaction(const ThemeColors& pal);
    void TriggerHoverReaction(const ThemeColors& pal);
    void TriggerHeadStrokeReaction(const ThemeColors& pal);
    void TriggerBellyTickleReaction(const ThemeColors& pal);
    void TriggerCircleMagicReaction(const ThemeColors& pal);
    void EmitSwirlHintSparkle(const ThemeColors& pal);
    void EmitSwirlOneCirclePulse(const ThemeColors& pal);
    void SetSwirlCharge(float targetProgress, float orbitAngleRad);
    float SwirlChargeVisual() const { return _swirlVisAlpha; }
    void SetAuditSwirlCharge(float progress, float orbitAngleRad, bool pulseActive);
    PetExpr NextClickExpression();
    PetExpr NextAutoExpression(PetExpr excludeExpr = PetExpr::Idle);
    PetExpr NextStrokeExpression();
    PetExpr CurrentExpr() const { return _curExpr; }
    bool CurrentIsFestival() const { return _curIsFestival; }
    bool HasActiveAction() const { return _hasAction; }
    size_t ParticleCount() const { return _particles.size(); }
    void SetStaticForAudit(PetExpr expr, bool useFestival = false);
    void SetAuditJumpPeak(PetExpr expr, bool useFestival = false);
    void SetAuditTypingRig(TypingMood mood, float heat, float leftPress, float rightPress, const ThemeColors& pal, bool is3b = false);
    void SetAuditTypingKeyShowcase(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal);
    void SetAuditMilkTeaRig(float elapsedSec);
    void Step(float dt, bool allowAutoIdles, const ThemeColors& pal);
    void UpdateEdgePeek(bool peeking, float dt);

    void Render(
        ID2D1RenderTarget* rt,
        ID2D1Bitmap* const frameBmps[kPetStripFrameCount],
        ID2D1Bitmap* festivalBmp,
        float width,
        float height,
        const ThemeColors& pal,
        ID2D1SolidColorBrush* sharedBrush,
        IDWriteTextFormat* particleFmt,
        bool drawShadow,
        ID2D1Bitmap* const rigBmps[kPetRigFrameCount] = nullptr,
        bool is3b = false,
        IDWriteTextFormat* keyCharFmt = nullptr,
        const RigArmPatch* leftArmPatch = nullptr,
        const RigArmPatch* rightArmPatch = nullptr,
        ID2D1Bitmap* const dynArmBmps[2] = nullptr) const;

private:
    bool IsRestingInFestival() const { return _restExpr == PetExpr::Idle && _activeFestival != PetFestival::None; }
    void EmitMagicStarburst(const ThemeColors& pal);
    void EmitFestivalParticles();
    void AddParticle(const wchar_t* text, float normX, float normY, float vx, float vy, float life, COLORREF color);
    PetExpr PopSharedRandomExpr(PetExpr excludeExpr);
    void MarkExprShown(PetExpr expr);
    void ComputePose(float& outOffX, float& outOffY, float& outScaleX, float& outScaleY, float& outRotDeg) const;
    float RollNextIdleWait();
    float TypingCooldownSec() const;

    static constexpr float kFadeDuration = kPetInteractionConfig.fadeDurationSec;

    PetIdleFreq _idleFreq = PetIdleFreq::Normal;
    PetExpr _restExpr = PetExpr::Idle;
    PetFestival _activeFestival = PetFestival::None;
    PetExpr _curExpr = PetExpr::Idle;
    PetExpr _prevExpr = PetExpr::Idle;
    bool _curIsFestival = false;
    bool _prevIsFestival = false;
    float _fadeElapsed = 0.2f;

    float _breathT = 0.0f;
    bool _hasAction = false;
    PetExpr _actionExpr = PetExpr::Idle;
    float _actionElapsed = 0.0f;
    float _actionDuration = 0.0f;

    float _tiltDeg = 0.0f;
    float _targetTiltDeg = 0.0f;
    float _petSquish = 0.0f;
    float _targetPetSquish = 0.0f;
    float _peekProgress = 0.0f;
    float _swirlTargetProgress = 0.0f;
    float _swirlProgress = 0.0f;
    float _swirlVisAlpha = 0.0f;
    float _swirlOrbitAngle = -1.5707963f;
    float _swirlPulseElapsed = 0.0f;
    bool _swirlPulseActive = false;
    float _idleSinceAction = 0.0f;
    float _nextIdleWaitSec = 20.0f;
    float _typingActiveTime = 0.0f;
    float _typingGapTime = 0.0f;
    float _typingSessionPeakTime = 0.0f;
    float _typingReactCooldown = 0.0f;
    float _typingBreakCooldown = 0.0f;
    bool _isTypingCompanionActive = false;
    float _typingCompanionElapsed = 0.0f;
    float _sinceUserInteractSec = 0.0f;
    float _poutBiasCooldown = 0.0f;
    uint32_t _rngState = 0x9E3779B9u;
    uint32_t _clickSeq = 0;
    uint32_t _tickleSeq = 0;
    uint32_t _circleSeq = 0;
    uint32_t _typingReactSeq = 0;
    PetExpr _lastCircleCostume = PetExpr::Idle;
    PetExpr _lastRandomExpr = PetExpr::Idle;
    std::vector<PetExpr> _sharedExprBag;
    std::vector<PetExpr> _costumeBag;
    std::vector<PetParticle> _particles;
    PetRigAnimator _rig;
};

} // namespace rime
