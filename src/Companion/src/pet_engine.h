#pragma once

#include "festival_calendar.h"
#include "theme.h"
#include <d2d1.h>
#include <dwrite.h>
#include <cstdint>
#include <string>
#include <vector>

namespace rime {

constexpr int kPetExprCount = 20;

enum class PetExpr {
    Idle = 0,
    Happy = 1,
    Curious = 2,
    Sleepy = 3,
    Wink = 4,
    Excited = 5,
    Wave = 6,
    Shy = 7,
    Cool = 8,
    Surprised = 9,
    Cheer = 10,
    Snuggle = 11,
    RedHood = 12,
    Wizard = 13,
    Detective = 14,
    Astronaut = 15,
    Music = 16,
    Pout = 17,
    MilkTea = 18,
    Typing = 19
};

enum class PetIdleFreq {
    Hyper = 0,
    Lively = 1,
    Normal = 2,
    Relaxed = 3,
    Minimal = 4,
    Off = 5
};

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
    bool IsEdgePeekTransitioning(bool targetPeeking) const;
    float PeekProgress() const { return _peekProgress; }

    void SetDragTilt(float velocityX);
    void SetIdleFreq(PetIdleFreq freq);
    void NoteDirectUserInteraction();
    void UpdateTypingActivity(bool candidateVisible, float dt, bool allowAutoIdles, const ThemeColors& pal);
    static bool IsCandidateWindowRect(int widthPx, int heightPx, float dpiScale);
    void SetRestState(PetExpr restCostumeExpr, PetFestival activeFestival, const ThemeColors& pal, bool triggerStarburst);
    void TriggerAction(PetExpr expr, const ThemeColors& pal, bool emitParticles);
    void TriggerMagicTransform(const ThemeColors& pal);
    void TriggerClickReaction(const ThemeColors& pal);
    PetExpr NextClickExpression();
    PetExpr NextAutoExpression(PetExpr excludeExpr = PetExpr::Idle);
    PetExpr NextStrokeExpression();
    PetExpr CurrentExpr() const { return _curExpr; }
    bool CurrentIsFestival() const { return _curIsFestival; }
    bool HasActiveAction() const { return _hasAction; }
    void SetStaticForAudit(PetExpr expr, bool useFestival = false);
    void SetAuditJumpPeak(PetExpr expr, bool useFestival = false);
    void Step(float dt, bool allowAutoIdles, const ThemeColors& pal);
    void UpdateEdgePeek(bool peeking, float dt);

    void Render(
        ID2D1RenderTarget* rt,
        ID2D1Bitmap* const frameBmps[kPetExprCount],
        ID2D1Bitmap* festivalBmp,
        float width,
        float height,
        const ThemeColors& pal,
        ID2D1SolidColorBrush* sharedBrush,
        IDWriteTextFormat* particleFmt,
        bool drawShadow) const;

private:
    bool IsRestingInFestival() const { return _restExpr == PetExpr::Idle && _activeFestival != PetFestival::None; }
    void EmitMagicStarburst(const ThemeColors& pal);
    void EmitFestivalParticles();
    void AddParticle(const wchar_t* text, float normX, float normY, float vx, float vy, float life, COLORREF color);
    void ComputePose(float& outOffX, float& outOffY, float& outScaleX, float& outScaleY, float& outRotDeg) const;
    float RollNextIdleWait();
    float TypingCooldownSec() const;

    static constexpr float kFadeDuration = 0.15f;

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
    float _peekProgress = 0.0f;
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
    uint32_t _typingReactSeq = 0;
    std::vector<PetExpr> _clickBag;
    std::vector<PetExpr> _autoBag;
    std::vector<PetParticle> _particles;
};

} // namespace rime
