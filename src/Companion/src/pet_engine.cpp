#include "pet_engine.h"
#include <algorithm>
#include <cmath>

namespace rime {

namespace {
constexpr float kPi = 3.1415926535f;

uint32_t NextRand(uint32_t& s) {
    s ^= s << 13;
    s ^= s >> 17;
    s ^= s << 5;
    return s;
}

const PetIdleFreqSpec& GetIdleFreqSpec(PetIdleFreq freq) {
    int idx = static_cast<int>(freq);
    if (idx >= 0 && idx < kPetIdleFreqCount && kPetIdleFreqTable[idx].id == freq) {
        return kPetIdleFreqTable[idx];
    }
    for (int i = 0; i < kPetIdleFreqCount; ++i) {
        if (kPetIdleFreqTable[i].id == freq) return kPetIdleFreqTable[i];
    }
    return kPetIdleFreqTable[2];
}

COLORREF ResolveParticleColor(PetParticleColorRole role, const ThemeColors& pal) {
    switch (role) {
        case PetParticleColorRole::Gold: return RGB(245, 158, 11);
        case PetParticleColorRole::Rose: return RGB(244, 114, 182);
        case PetParticleColorRole::Sky:  return RGB(56, 189, 248);
        default:                         return pal.accent;
    }
}

void RefillSharedExprBag(std::vector<PetExpr>& bag, PetExpr avoidExprA, PetExpr avoidExprB, uint32_t& rng) {
    bag.clear();
    bag.reserve(kPetExprCount);
    for (int i = 0; i < kPetExprCount; ++i) {
        const PetExprSpec& s = kPetExprTable[i];
        if (s.inClickPool || s.inAutoPool) {
            bag.push_back(s.id);
        }
    }
    if (bag.empty()) {
        bag.push_back(PetExpr::Happy);
        return;
    }
    for (size_t i = bag.size() - 1; i > 0; --i) {
        size_t j = static_cast<size_t>(NextRand(rng)) % (i + 1);
        std::swap(bag[i], bag[j]);
    }
    if (bag.size() > 1 && (bag.back() == avoidExprA || (avoidExprB != PetExpr::Idle && bag.back() == avoidExprB))) {
        for (size_t k = 0; k + 1 < bag.size(); ++k) {
            if (bag[k] != avoidExprA && (avoidExprB == PetExpr::Idle || bag[k] != avoidExprB)) {
                std::swap(bag.back(), bag[k]);
                break;
            }
        }
    }
}

void RefillCostumeBag(std::vector<PetExpr>& bag, PetExpr avoidExprA, PetExpr avoidExprB, uint32_t& rng) {
    bag.assign({ PetExpr::RedHood, PetExpr::Wizard, PetExpr::Detective, PetExpr::Astronaut });
    for (size_t i = bag.size() - 1; i > 0; --i) {
        size_t j = static_cast<size_t>(NextRand(rng)) % (i + 1);
        std::swap(bag[i], bag[j]);
    }
    if (bag.size() > 1 && (bag.back() == avoidExprA || bag.back() == avoidExprB)) {
        for (size_t k = 0; k + 1 < bag.size(); ++k) {
            if (bag[k] != avoidExprA && bag[k] != avoidExprB) {
                std::swap(bag.back(), bag[k]);
                break;
            }
        }
    }
}

} // namespace

PetIdleFreq ParsePetIdleFreq(const std::wstring& key) {
    for (int i = 0; i < kPetIdleFreqCount; ++i) {
        if (key == kPetIdleFreqTable[i].key) return kPetIdleFreqTable[i].id;
    }
    return PetIdleFreq::Normal;
}

PetMotionEngine::PetMotionEngine() {
    uint32_t seed = 0x9E3779B9u ^ GetTickCount() ^ GetCurrentProcessId()
        ^ static_cast<uint32_t>(reinterpret_cast<uintptr_t>(this));
    _rngState = (seed != 0u) ? seed : 0x9E3779B9u;
    _nextIdleWaitSec = RollNextIdleWait();
}

bool PetMotionEngine::IsBurstActive() const {
    if (_fadeElapsed < kFadeDuration) return true;
    if (_hasAction) return true;
    if (_rig.IsHighFpsActive()) return true;
    if (std::fabs(_tiltDeg) > 0.2f || std::fabs(_targetTiltDeg) > 0.2f) return true;
    if (_petSquish > 0.004f || _targetPetSquish > 0.004f) return true;
    if (_swirlVisAlpha > 0.01f || _swirlPulseActive) return true;
    if (!_particles.empty()) return true;
    return false;
}

void PetMotionEngine::SetDragTilt(float velocityX) {
    _targetTiltDeg = std::max(-14.0f, std::min(14.0f, velocityX * 0.65f));
}

void PetMotionEngine::SetHoverTilt(float deg) {
    _targetTiltDeg = std::max(-7.5f, std::min(7.5f, deg));
}

void PetMotionEngine::SetPetSquish(float amount) {
    _targetPetSquish = std::max(0.0f, std::min(0.07f, amount));
}

void PetMotionEngine::EmitSwirlHintSparkle(const ThemeColors& pal) {
    AddParticle(L"✦", 0.26f, 0.28f, -12.0f, -18.0f, 0.65f, pal.accent);
    AddParticle(L"✧", 0.74f, 0.26f, 12.0f, -18.0f, 0.65f, RGB(245, 158, 11));
}

void PetMotionEngine::SetSwirlCharge(float targetProgress, float orbitAngleRad) {
    _swirlTargetProgress = std::max(0.0f, std::min(1.0f, targetProgress));
    if (_swirlTargetProgress > 0.01f) {
        _swirlOrbitAngle = orbitAngleRad;
    }
}

void PetMotionEngine::EmitSwirlOneCirclePulse(const ThemeColors& pal) {
    _swirlPulseActive = true;
    _swirlPulseElapsed = 0.0f;
    AddParticle(L"✦", 0.22f, 0.24f, -14.0f, -20.0f, 0.95f, RGB(245, 168, 24));
    AddParticle(L"★", 0.50f, 0.16f, 0.0f, -28.0f, 0.95f, RGB(245, 158, 11));
    AddParticle(L"✧", 0.78f, 0.24f, 14.0f, -20.0f, 0.95f, pal.accent);
    AddParticle(L"✦", 0.26f, 0.42f, -16.0f, -10.0f, 0.90f, pal.accent);
    AddParticle(L"★", 0.74f, 0.40f, 16.0f, -12.0f, 0.90f, RGB(245, 168, 24));
}

void PetMotionEngine::SetAuditSwirlCharge(float progress, float orbitAngleRad, bool pulseActive) {
    _swirlTargetProgress = std::max(0.0f, std::min(1.0f, progress));
    _swirlProgress = _swirlTargetProgress;
    _swirlVisAlpha = (_swirlTargetProgress > 0.01f) ? 1.0f : 0.0f;
    _swirlOrbitAngle = orbitAngleRad;
    _swirlPulseActive = pulseActive;
    _swirlPulseElapsed = pulseActive ? 0.14f : 0.0f;
}

float PetMotionEngine::RollNextIdleWait() {
    const PetIdleFreqSpec& spec = GetIdleFreqSpec(_idleFreq);
    uint32_t span = (spec.jitterWaitSec > 0u) ? spec.jitterWaitSec : 1u;
    return spec.minWaitSec + static_cast<float>(NextRand(_rngState) % span);
}

float PetMotionEngine::TypingCooldownSec() const {
    return GetIdleFreqSpec(_idleFreq).typingCooldownSec;
}

void PetMotionEngine::SetIdleFreq(PetIdleFreq freq) {
    _idleFreq = freq;
    _idleSinceAction = 0.0f;
    _nextIdleWaitSec = RollNextIdleWait();
    _typingReactCooldown = std::min(_typingReactCooldown, TypingCooldownSec());
    _typingBreakCooldown = std::min(_typingBreakCooldown, std::max(18.0f, TypingCooldownSec() * 3.0f));
    if (freq == PetIdleFreq::Off) {
        _isTypingCompanionActive = false;
        _typingCompanionElapsed = 0.0f;
        _rig.EndTypingSession();
    }
}

void PetMotionEngine::NoteDirectUserInteraction() {
    _sinceUserInteractSec = 0.0f;
}

bool PetMotionEngine::IsCandidateWindowRect(int widthPx, int heightPx, float dpiScale) {
    float sc = (dpiScale > 0.5f) ? dpiScale : 1.0f;
    return widthPx >= static_cast<int>(80.0f * sc) || heightPx >= static_cast<int>(92.0f * sc);
}

void PetMotionEngine::AddParticle(const wchar_t* text, float normX, float normY, float vx, float vy, float life, COLORREF color) {
    if (_particles.size() >= 10) {
        _particles.erase(_particles.begin());
    }
    _particles.push_back(PetParticle{ text, normX, normY, vx, vy, 0.0f, life, color });
}

void PetMotionEngine::EmitMagicStarburst(const ThemeColors& pal) {
    COLORREF cA = pal.accent;
    COLORREF cB = RGB(245, 158, 11);
    COLORREF cC = RGB(244, 114, 182);
    static const wchar_t* kGlyphs[6] = { L"✦", L"★", L"✧", L"✦", L"★", L"✧" };
    for (int i = 0; i < 6; ++i) {
        float ang = (kPi * 2.0f * static_cast<float>(i)) / 6.0f - 0.35f;
        float vx = std::cos(ang) * 30.0f;
        float vy = std::sin(ang) * 26.0f - 6.0f;
        COLORREF col = (i % 3 == 0) ? cA : ((i % 3 == 1) ? cB : cC);
        AddParticle(kGlyphs[i], 0.50f + std::cos(ang) * 0.14f, 0.44f + std::sin(ang) * 0.12f, vx, vy, 0.90f, col);
    }
}

void PetMotionEngine::EmitFestivalParticles() {
    const FestivalInfo& fi = GetFestivalInfo(_activeFestival);
    AddParticle(fi.particleA, 0.25f, 0.28f, -10.0f, -26.0f, 1.10f, fi.colorA);
    AddParticle(fi.particleB, 0.74f, 0.24f, 10.0f, -28.0f, 1.15f, fi.colorB);
    AddParticle(fi.particleA, 0.50f, 0.16f, 2.0f, -30.0f, 1.05f, fi.colorB);
}

void PetMotionEngine::SetRestState(PetExpr restCostumeExpr, PetFestival activeFestival, const ThemeColors& pal, bool triggerStarburst) {
    bool changed = (_restExpr != restCostumeExpr) || (_activeFestival != activeFestival);
    _restExpr = restCostumeExpr;
    _activeFestival = activeFestival;

    bool targetFest = IsRestingInFestival();
    if (!_hasAction && (_curExpr != _restExpr || _curIsFestival != targetFest)) {
        _prevExpr = _curExpr;
        _prevIsFestival = _curIsFestival;
        _curExpr = _restExpr;
        _curIsFestival = targetFest;
        _fadeElapsed = 0.0f;
    }

    if (changed && triggerStarburst) {
        TriggerMagicTransform(pal);
    }
}

void PetMotionEngine::TriggerMagicTransform(const ThemeColors& pal) {
    NoteDirectUserInteraction();
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    _idleSinceAction = 0.0f;
    bool targetFest = IsRestingInFestival();
    if (_curExpr != _restExpr || _curIsFestival != targetFest) {
        _prevExpr = _curExpr;
        _prevIsFestival = _curIsFestival;
        _curExpr = _restExpr;
        _curIsFestival = targetFest;
        _fadeElapsed = 0.0f;
    }
    _hasAction = true;
    _actionExpr = (_restExpr != PetExpr::Idle) ? _restExpr : PetExpr::Cheer;
    _actionElapsed = 0.0f;
    _actionDuration = 1.40f;
    EmitMagicStarburst(pal);
    if (targetFest) {
        EmitFestivalParticles();
    }
}

void PetMotionEngine::TriggerAction(PetExpr expr, const ThemeColors& pal, bool emitParticles) {
    _idleSinceAction = 0.0f;
    if (expr != _curExpr || _curIsFestival) {
        _prevExpr = _curExpr;
        _prevIsFestival = _curIsFestival;
        _curExpr = expr;
        _curIsFestival = false;
        _fadeElapsed = 0.0f;
    }

    const PetExprSpec& spec = GetPetExprSpec(expr);
    if (spec.inClickPool || spec.inAutoPool) {
        MarkExprShown(spec.id);
    }
    _hasAction = true;
    _actionExpr = spec.id;
    _actionElapsed = 0.0f;
    _actionDuration = (spec.id == PetExpr::MilkTea) ? PetRigAnimator::kMilkTeaDurationSec : spec.durationSec;

    if (spec.id == PetExpr::MilkTea) {
        _rig.BeginMilkTea();
    } else if (spec.id == PetExpr::Typing) {
        _rig.BeginTypingSession();
    } else {
        _rig.EndMilkTea();
        _rig.EndTypingSession();
    }

    if (emitParticles) {
        if (spec.emitMagicStarburst) {
            EmitMagicStarburst(pal);
        }
        int endIdx = spec.particleStart + spec.particleCount;
        for (int i = spec.particleStart; i < endIdx; ++i) {
            const PetParticleSpec& ps = kPetParticlePool[i];
            AddParticle(ps.text, ps.normX, ps.normY, ps.vx, ps.vy, ps.life, ResolveParticleColor(ps.colorRole, pal));
        }
    }
}

void PetMotionEngine::TriggerClickReaction(const ThemeColors& pal) {
    NoteDirectUserInteraction();
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    ++_clickSeq;
    if (_restExpr != PetExpr::Idle || _activeFestival != PetFestival::None) {
        bool targetFest = IsRestingInFestival();
        if ((_clickSeq % 10u) == 1u) {
            _idleSinceAction = 0.0f;
            if (_curExpr != _restExpr || _curIsFestival != targetFest) {
                _prevExpr = _curExpr;
                _prevIsFestival = _curIsFestival;
                _curExpr = _restExpr;
                _curIsFestival = targetFest;
                _fadeElapsed = 0.0f;
            }
            _hasAction = true;
            _actionExpr = ((_clickSeq % 2u) == 0u) ? PetExpr::Cheer : PetExpr::Happy;
            _actionElapsed = 0.0f;
            _actionDuration = 1.35f;
            if (targetFest) EmitFestivalParticles();
            else EmitMagicStarburst(pal);
        } else {
            PetExpr e = PopSharedRandomExpr(_restExpr);
            TriggerAction(e, pal, true);
        }
        return;
    }

    TriggerAction(NextClickExpression(), pal, true);
}

void PetMotionEngine::TriggerHoverReaction(const ThemeColors& pal) {
    TriggerClickReaction(pal);
}

void PetMotionEngine::TriggerHeadStrokeReaction(const ThemeColors& pal) {
    NoteDirectUserInteraction();
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    PetExpr pick = NextStrokeExpression();
    TriggerAction(pick, pal, true);
    if (pick == PetExpr::Happy) {
        AddParticle(L"♥", 0.50f, 0.22f, 3.0f, -24.0f, 1.05f, pal.isDark ? RGB(238, 128, 152) : RGB(217, 93, 122));
    }
}

void PetMotionEngine::TriggerBellyTickleReaction(const ThemeColors& pal) {
    NoteDirectUserInteraction();
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    ++_tickleSeq;
    TriggerAction(PetExpr::Tickle, pal, true);
    const wchar_t* extra = ((_tickleSeq % 2u) == 0u) ? L"嘻嘻~" : L"哈哈!";
    AddParticle(extra, 0.50f, 0.14f, ((_tickleSeq % 2u) == 0u) ? -5.0f : 5.0f, -26.0f, 0.95f, RGB(245, 158, 11));
}

void PetMotionEngine::TriggerCircleMagicReaction(const ThemeColors& pal) {
    NoteDirectUserInteraction();
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    ++_circleSeq;
    if (IsRestingInFestival() && (_circleSeq % 3u) == 0u) {
        _idleSinceAction = 0.0f;
        if (_curExpr != _restExpr || !_curIsFestival) {
            _prevExpr = _curExpr;
            _prevIsFestival = _curIsFestival;
            _curExpr = _restExpr;
            _curIsFestival = true;
            _fadeElapsed = 0.0f;
        }
        _hasAction = true;
        _actionExpr = PetExpr::Cheer;
        _actionElapsed = 0.0f;
        _actionDuration = 1.45f;
        EmitMagicStarburst(pal);
        EmitFestivalParticles();
        return;
    }

    if (_costumeBag.empty()) {
        RefillCostumeBag(_costumeBag, _curExpr, _lastCircleCostume, _rngState);
    }
    if (_costumeBag.back() == _curExpr || _costumeBag.back() == _lastCircleCostume) {
        bool swapped = false;
        for (size_t k = 0; k + 1 < _costumeBag.size(); ++k) {
            if (_costumeBag[k] != _curExpr && _costumeBag[k] != _lastCircleCostume) {
                std::swap(_costumeBag.back(), _costumeBag[k]);
                swapped = true;
                break;
            }
        }
        if (!swapped) {
            RefillCostumeBag(_costumeBag, _curExpr, _lastCircleCostume, _rngState);
        }
    }
    PetExpr pick = _costumeBag.back();
    _costumeBag.pop_back();
    _lastCircleCostume = pick;
    TriggerAction(pick, pal, true);
}

void PetMotionEngine::MarkExprShown(PetExpr expr) {
    _lastRandomExpr = expr;
    for (auto it = _sharedExprBag.begin(); it != _sharedExprBag.end(); ++it) {
        if (*it == expr) {
            _sharedExprBag.erase(it);
            break;
        }
    }
}

PetExpr PetMotionEngine::PopSharedRandomExpr(PetExpr excludeExpr) {
    if (_sharedExprBag.empty()) {
        RefillSharedExprBag(_sharedExprBag, _lastRandomExpr, excludeExpr, _rngState);
    }
    if (_sharedExprBag.back() == _lastRandomExpr ||
        (excludeExpr != PetExpr::Idle && _sharedExprBag.back() == excludeExpr)) {
        bool swapped = false;
        for (size_t k = 0; k + 1 < _sharedExprBag.size(); ++k) {
            if (_sharedExprBag[k] != _lastRandomExpr &&
                (excludeExpr == PetExpr::Idle || _sharedExprBag[k] != excludeExpr)) {
                std::swap(_sharedExprBag.back(), _sharedExprBag[k]);
                swapped = true;
                break;
            }
        }
        if (!swapped) {
            RefillSharedExprBag(_sharedExprBag, _lastRandomExpr, excludeExpr, _rngState);
        }
    }
    PetExpr next = _sharedExprBag.back();
    _sharedExprBag.pop_back();
    _lastRandomExpr = next;
    return next;
}

PetExpr PetMotionEngine::NextClickExpression() {
    return PopSharedRandomExpr(PetExpr::Idle);
}

PetExpr PetMotionEngine::NextAutoExpression(PetExpr excludeExpr) {
    return PopSharedRandomExpr(excludeExpr);
}

PetExpr PetMotionEngine::NextStrokeExpression() {
    std::vector<PetExpr> strokes;
    strokes.reserve(kPetExprCount);
    for (int i = 0; i < kPetExprCount; ++i) {
        if (kPetExprTable[i].inStrokePool) strokes.push_back(kPetExprTable[i].id);
    }
    if (strokes.empty()) return PetExpr::Snuggle;
    size_t idx = static_cast<size_t>(NextRand(_rngState)) % strokes.size();
    PetExpr pick = strokes[idx];
    if (pick == _curExpr && strokes.size() > 1) {
        pick = strokes[(idx + 1) % strokes.size()];
    }
    return pick;
}

void PetMotionEngine::SetStaticForAudit(PetExpr expr, bool useFestival) {
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    _restExpr = GetPetExprSpec(expr).isCostume ? expr : PetExpr::Idle;
    _curExpr = expr;
    _prevExpr = expr;
    _curIsFestival = useFestival;
    _prevIsFestival = useFestival;
    _fadeElapsed = kFadeDuration;
    _hasAction = false;
    _breathT = 0.2f;
    _tiltDeg = 0.0f;
    _targetTiltDeg = 0.0f;
    _particles.clear();
}

void PetMotionEngine::SetAuditJumpPeak(PetExpr expr, bool useFestival) {
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    _restExpr = GetPetExprSpec(expr).isCostume ? expr : PetExpr::Idle;
    _curExpr = expr;
    _prevExpr = expr;
    _curIsFestival = useFestival;
    _prevIsFestival = useFestival;
    _fadeElapsed = kFadeDuration;
    _hasAction = true;
    _actionExpr = PetExpr::Cheer;
    _actionDuration = 1.50f;
    _actionElapsed = 0.25f; // sin(u * pi * 3) = sin(pi/2) = 1.0 peak jump height
    _breathT = 0.0f;
    _tiltDeg = 0.0f;
    _targetTiltDeg = 0.0f;
    _particles.clear();
}

void PetMotionEngine::Step(float dt, bool allowAutoIdles, const ThemeColors& pal) {
    if (dt <= 0.0f) dt = 0.03f;
    if (dt > 0.15f) dt = 0.15f;

    _sinceUserInteractSec = std::min(36000.0f, _sinceUserInteractSec + dt);
    _typingReactCooldown = std::max(0.0f, _typingReactCooldown - dt);
    _typingBreakCooldown = std::max(0.0f, _typingBreakCooldown - dt);
    _poutBiasCooldown = std::max(0.0f, _poutBiasCooldown - dt);

    bool typingRigNow = _isTypingCompanionActive && _curExpr == PetExpr::Typing;
    bool milkTeaRigNow = _hasAction && _curExpr == PetExpr::MilkTea;
    _rig.Step(dt, typingRigNow, milkTeaRigNow, pal);

    _breathT = std::fmod(_breathT + dt, 6283.1853f);
    if (_fadeElapsed < kFadeDuration) {
        _fadeElapsed = std::min(kFadeDuration, _fadeElapsed + dt);
    }

    _tiltDeg += (_targetTiltDeg - _tiltDeg) * std::min(1.0f, dt * 14.0f);
    _targetTiltDeg *= std::max(0.0f, 1.0f - dt * 10.0f);
    _petSquish += (_targetPetSquish - _petSquish) * std::min(1.0f, dt * 16.0f);
    _targetPetSquish *= std::max(0.0f, 1.0f - dt * 8.0f);

    _swirlProgress += (_swirlTargetProgress - _swirlProgress) * std::min(1.0f, dt * 14.0f);
    if (_swirlTargetProgress >= 0.16f) {
        _swirlVisAlpha = std::min(1.0f, _swirlVisAlpha + dt * 9.0f);
    } else {
        _swirlVisAlpha = std::max(0.0f, _swirlVisAlpha - dt * 4.2f);
    }
    if (_swirlPulseActive) {
        _swirlPulseElapsed += dt;
        if (_swirlPulseElapsed >= 0.48f) {
            _swirlPulseActive = false;
            _swirlPulseElapsed = 0.0f;
        }
    }

    for (int i = static_cast<int>(_particles.size()) - 1; i >= 0; --i) {
        _particles[i].age += dt;
        if (_particles[i].age >= _particles[i].life) {
            _particles.erase(_particles.begin() + i);
        }
    }

    if (_hasAction) {
        if (_isTypingCompanionActive) {
            _typingCompanionElapsed += dt;
            _typingGapTime += dt;
            if (_typingGapTime >= 1.40f) {
                bool offerMilkTea = ShouldOfferMilkTeaAfterTyping();
                float sessPeakHeat = _rig.TypingPeakHeat();
                float sessDur = _rig.TypingSessionDuration();
                _isTypingCompanionActive = false;
                _typingCompanionElapsed = 0.0f;
                _typingGapTime = 0.0f;
                _typingActiveTime = 0.0f;
                _typingSessionPeakTime = 0.0f;
                _idleSinceAction = 0.0f;
                _rig.EndTypingSession();
                if (offerMilkTea && (NextRand(_rngState) % 100u) < 85u) {
                    (void)sessPeakHeat;
                    (void)sessDur;
                    TriggerAction(PetExpr::MilkTea, pal, true);
                    _typingBreakCooldown = 18.0f;
                } else {
                    _hasAction = false;
                    bool targetFest = IsRestingInFestival();
                    if (_curExpr != _restExpr || _curIsFestival != targetFest) {
                        _prevExpr = _curExpr;
                        _prevIsFestival = _curIsFestival;
                        _curExpr = _restExpr;
                        _curIsFestival = targetFest;
                        _fadeElapsed = 0.0f;
                    }
                }
            }
            return;
        }
        _actionElapsed += dt;
        if (_actionElapsed >= _actionDuration) {
            if (_curExpr == PetExpr::MilkTea) {
                _rig.EndMilkTea();
            }
            _hasAction = false;
            bool targetFest = IsRestingInFestival();
            if (_curExpr != _restExpr || _curIsFestival != targetFest) {
                _prevExpr = _curExpr;
                _prevIsFestival = _curIsFestival;
                _curExpr = _restExpr;
                _curIsFestival = targetFest;
                _fadeElapsed = 0.0f;
            }
        }
    } else if (allowAutoIdles && _idleFreq != PetIdleFreq::Off) {
        _idleSinceAction += dt;
        if (_idleSinceAction >= _nextIdleWaitSec) {
            _idleSinceAction = 0.0f;
            _nextIdleWaitSec = RollNextIdleWait();
            bool targetFest = IsRestingInFestival();
            if ((_restExpr != PetExpr::Idle || targetFest) &&
                (NextRand(_rngState) % 100u) < kPetInteractionConfig.costumeCelebrateChancePct) {
                if (_curExpr != _restExpr || _curIsFestival != targetFest) {
                    _prevExpr = _curExpr;
                    _prevIsFestival = _curIsFestival;
                    _curExpr = _restExpr;
                    _curIsFestival = targetFest;
                    _fadeElapsed = 0.0f;
                }
                static const PetExpr kCelebrate[3] = { PetExpr::Wave, PetExpr::Happy, PetExpr::Cheer };
                _hasAction = true;
                _actionExpr = kCelebrate[NextRand(_rngState) % 3u];
                _actionElapsed = 0.0f;
                _actionDuration = 1.35f;
                if (targetFest) EmitFestivalParticles();
                else EmitMagicStarburst(pal);
            } else {
                bool biasPout = (_sinceUserInteractSec >= kPetInteractionConfig.poutNeglectSec &&
                                 _typingActiveTime < 0.2f &&
                                 _poutBiasCooldown <= 0.0f &&
                                 _restExpr != PetExpr::Pout &&
                                 (NextRand(_rngState) % 4u) == 0u);
                PetExpr pick = biasPout ? PetExpr::Pout : NextAutoExpression(_restExpr);
                if (biasPout) _poutBiasCooldown = kPetInteractionConfig.poutCooldownSec;
                TriggerAction(pick, pal, true);
            }
        }
    }
}

bool PetMotionEngine::ShouldOfferMilkTeaAfterTyping() const {
    return (_rig.TypingSessionDuration() >= 12.0f || _rig.TypingPeakHeat() >= 0.55f) &&
           _typingBreakCooldown <= 0.0f;
}

void PetMotionEngine::OnTypingKeyStrike(const RawKeyStrike& strike, bool is3b, bool allowTyping, const ThemeColors& pal) {
    if (!allowTyping || _idleFreq == PetIdleFreq::Off) return;
    NoteDirectUserInteraction();
    _typingGapTime = 0.0f;
    _idleSinceAction = 0.0f;

    bool alreadyTyping = (_isTypingCompanionActive && _hasAction && _curExpr == PetExpr::Typing && !_curIsFestival);
    if (!alreadyTyping) {
        _prevExpr = _curExpr;
        _prevIsFestival = _curIsFestival;
        _curExpr = PetExpr::Typing;
        _curIsFestival = false;
        _fadeElapsed = 0.0f;
        _hasAction = true;
        _actionExpr = PetExpr::Typing;
        _actionElapsed = 0.0f;
        _actionDuration = 1.45f;
        _isTypingCompanionActive = true;
        _typingCompanionElapsed = 0.0f;
        _rig.EndMilkTea();
        _rig.BeginTypingSession();
    } else {
        _actionElapsed = 0.0f;
    }
    _rig.OnTypingKeyStrike(strike, is3b, pal);
}

void PetMotionEngine::OnTypingKeyHold(const RawKeyStrike& strike, bool is3b, bool allowTyping, const ThemeColors& pal) {
    if (!allowTyping || _idleFreq == PetIdleFreq::Off) return;
    NoteDirectUserInteraction();
    _typingGapTime = 0.0f;
    _idleSinceAction = 0.0f;

    bool alreadyTyping = (_isTypingCompanionActive && _hasAction && _curExpr == PetExpr::Typing && !_curIsFestival);
    if (!alreadyTyping) {
        _prevExpr = _curExpr;
        _prevIsFestival = _curIsFestival;
        _curExpr = PetExpr::Typing;
        _curIsFestival = false;
        _fadeElapsed = 0.0f;
        _hasAction = true;
        _actionExpr = PetExpr::Typing;
        _actionElapsed = 0.0f;
        _actionDuration = 1.45f;
        _isTypingCompanionActive = true;
        _typingCompanionElapsed = 0.0f;
        _rig.EndMilkTea();
        _rig.BeginTypingSession();
    } else {
        _actionElapsed = 0.0f;
    }
    _rig.OnTypingKeyHold(strike, is3b, pal);
}

void PetMotionEngine::OnTypingKeyRelease(KeyStrikeZone zone) {
    _rig.OnTypingKeyRelease(zone);
}

void PetMotionEngine::SetAuditTypingRig(TypingMood mood, float heat, float leftPress, float rightPress, const ThemeColors& pal, bool is3b) {
    _isTypingCompanionActive = true;
    _typingCompanionElapsed = 2.0f;
    _curExpr = PetExpr::Typing;
    _prevExpr = PetExpr::Typing;
    _curIsFestival = false;
    _prevIsFestival = false;
    _fadeElapsed = kFadeDuration;
    _hasAction = true;
    _actionExpr = PetExpr::Typing;
    _actionElapsed = 0.2f;
    _actionDuration = 1.45f;
    _breathT = 0.2f;
    _tiltDeg = 0.0f;
    _targetTiltDeg = 0.0f;
    _particles.clear();
    _rig.SetAuditTypingState(mood, heat, leftPress, rightPress, pal, is3b);
}

void PetMotionEngine::SetAuditTypingKeyShowcase(const RawKeyStrike& strike, bool is3b, const ThemeColors& pal) {
    _isTypingCompanionActive = true;
    _typingCompanionElapsed = 1.0f;
    _curExpr = PetExpr::Typing;
    _prevExpr = PetExpr::Typing;
    _curIsFestival = false;
    _prevIsFestival = false;
    _fadeElapsed = kFadeDuration;
    _hasAction = true;
    _actionExpr = PetExpr::Typing;
    _actionElapsed = 0.1f;
    _actionDuration = 1.45f;
    _breathT = 0.2f;
    _tiltDeg = 0.0f;
    _targetTiltDeg = 0.0f;
    _particles.clear();
    _rig.SetAuditTypingKeyShowcase(strike, is3b, pal);
}

void PetMotionEngine::SetAuditMilkTeaRig(float elapsedSec) {
    _isTypingCompanionActive = false;
    _typingCompanionElapsed = 0.0f;
    _curExpr = PetExpr::MilkTea;
    _prevExpr = PetExpr::MilkTea;
    _curIsFestival = false;
    _prevIsFestival = false;
    _fadeElapsed = kFadeDuration;
    _hasAction = true;
    _actionExpr = PetExpr::MilkTea;
    _actionElapsed = elapsedSec;
    _actionDuration = PetRigAnimator::kMilkTeaDurationSec;
    _breathT = 0.2f;
    _tiltDeg = 0.0f;
    _targetTiltDeg = 0.0f;
    _particles.clear();
    _rig.SetAuditMilkTeaState(elapsedSec);
}

void PetMotionEngine::UpdateTypingActivity(bool candidateVisible, float dt, bool allowAutoIdles, const ThemeColors& pal) {
    if (dt <= 0.0f) dt = 0.03f;
    if (dt > 0.25f) dt = 0.25f;

    if (!allowAutoIdles || _idleFreq == PetIdleFreq::Off) {
        _typingActiveTime = 0.0f;
        _typingSessionPeakTime = 0.0f;
        return;
    }

    if (candidateVisible) {
        _typingActiveTime += dt;
        if (_typingActiveTime > _typingSessionPeakTime) {
            _typingSessionPeakTime = _typingActiveTime;
        }
        if (!_isTypingCompanionActive && _typingActiveTime >= kPetInteractionConfig.typingTriggerSec) {
            ++_typingReactSeq;
            RawKeyStrike fb{};
            bool left = ((_typingReactSeq & 1u) == 0u);
            fb.zone = left ? KeyStrikeZone::Left : KeyStrikeZone::Right;
            fb.row = 2;
            fb.colNorm = left ? 0.28f : 0.68f;
            fb.widthNorm = 0.067f;
            fb.finger = FingerSlot::Index;
            OnTypingKeyStrike(fb, false, true, pal);
        }
    } else if (!_isTypingCompanionActive) {
        _typingGapTime += dt;
        if (_typingGapTime >= kPetInteractionConfig.typingResetGapSec) {
            _typingActiveTime = 0.0f;
            _typingSessionPeakTime = 0.0f;
        }
    }
}

void PetMotionEngine::UpdateEdgePeek(bool peeking, float dt) {
    constexpr float kPeekDurationSec = 0.15f;
    float step = (dt > 0.0f) ? (dt / kPeekDurationSec) : 0.0f;
    if (peeking) {
        _peekProgress = std::min(1.0f, _peekProgress + step);
    } else {
        _peekProgress = std::max(0.0f, _peekProgress - step);
    }
}

bool PetMotionEngine::IsEdgePeekTransitioning(bool targetPeeking) const {
    float target = targetPeeking ? 1.0f : 0.0f;
    return std::fabs(_peekProgress - target) > 0.001f;
}

void PetMotionEngine::ComputePose(float& outOffX, float& outOffY, float& outScaleX, float& outScaleY, float& outRotDeg) const {
    float slow = std::sin(_breathT * 2.2f);
    outScaleX = 1.0f + 0.018f * slow;
    outScaleY = 1.0f - 0.022f * slow;
    outOffX = 0.0f;
    outOffY = 0.0f;
    outRotDeg = _tiltDeg + 1.1f * std::sin(_breathT * 1.4f);

    if (!_hasAction || _actionDuration <= 0.0f) {
        if (_petSquish > 0.001f) {
            outScaleX *= (1.0f + _petSquish);
            outScaleY *= (1.0f - _petSquish);
            outOffY += _petSquish * 26.0f;
        }
        return;
    }

    float u = std::max(0.0f, std::min(1.0f, _actionElapsed / _actionDuration));
    const PetExprSpec& spec = GetPetExprSpec(_actionExpr);

    switch (spec.motionPreset) {
        case PetMotionPreset::BounceHop: {
            float arc = std::sin(u * kPi);
            outOffY = -arc * spec.motionAmp;
            float sq = (u > 0.72f) ? std::sin((u - 0.72f) / 0.28f * kPi) : 0.0f;
            outScaleX = 1.0f + 0.08f * sq - 0.04f * arc;
            outScaleY = 1.0f - 0.08f * sq + 0.05f * arc;
            outRotDeg += spec.motionFreq * std::sin(u * kPi * 2.0f);
            break;
        }
        case PetMotionPreset::MultiHop: {
            float hops = std::fabs(std::sin(u * kPi * 3.0f));
            outOffY = -hops * spec.motionAmp;
            outScaleX = 1.0f - 0.055f * hops;
            outScaleY = 1.0f + 0.065f * hops;
            outRotDeg += spec.motionFreq * std::sin(u * kPi * 6.0f);
            break;
        }
        case PetMotionPreset::CostumeSpring: {
            float spring = std::sin(std::min(1.0f, u * 1.8f) * kPi);
            outOffY = -spec.motionAmp * spring;
            float env = std::sin(u * kPi);
            outRotDeg += spec.motionFreq * std::sin(u * kPi * 3.0f) * env;
            outScaleX = 1.0f + 0.07f * std::sin(u * kPi * 2.0f) * (1.0f - u * 0.4f);
            outScaleY = 1.0f - 0.06f * std::sin(u * kPi * 2.0f) * (1.0f - u * 0.4f);
            break;
        }
        case PetMotionPreset::SwayBeat: {
            float env = std::sin(u * kPi);
            outRotDeg += spec.motionAmp * std::sin(u * kPi * 4.0f) * env;
            outOffY = -spec.motionFreq * std::fabs(std::sin(u * kPi * 4.0f)) * env;
            break;
        }
        case PetMotionPreset::PoutSink: {
            float d = std::sin(u * kPi);
            outScaleX = 1.0f + 0.04f * d;
            outScaleY = 1.0f - 0.045f * d;
            outOffY = spec.motionAmp * d;
            outRotDeg += -spec.motionFreq * d;
            break;
        }
        case PetMotionPreset::SipBounce: {
            float env = std::sin(u * kPi);
            outOffY = -spec.motionAmp * std::fabs(std::sin(u * kPi * 2.0f)) * env;
            outRotDeg += spec.motionFreq * std::sin(u * kPi * 2.0f) * env;
            break;
        }
        case PetMotionPreset::TypeTap: {
            float taps = std::fabs(std::sin(u * kPi * spec.motionFreq));
            float env = std::sin(u * kPi);
            outOffY = -spec.motionAmp * taps * env;
            outScaleY = 1.0f - 0.04f * taps * env;
            outScaleX = 1.0f + 0.035f * taps * env;
            break;
        }
        case PetMotionPreset::TickleSquirm: {
            float env = std::sin(u * kPi);
            float w = std::sin(u * kPi * spec.motionFreq);
            float hops = std::fabs(w);
            outRotDeg += spec.motionAmp * w * env;
            outOffX = 4.2f * w * env;
            outOffY = -6.5f * hops * env;
            outScaleX = 1.0f + 0.065f * hops * env;
            outScaleY = 1.0f - 0.055f * hops * env;
            break;
        }
        case PetMotionPreset::CuriousTilt: {
            float env = std::sin(u * kPi);
            outRotDeg += spec.motionAmp * env;
            outOffX = spec.motionFreq * env;
            outScaleX = 1.0f + 0.02f * env;
            break;
        }
        case PetMotionPreset::WaveRock: {
            float env = std::sin(u * kPi);
            outRotDeg += spec.motionAmp * std::sin(u * kPi * 4.0f) * env;
            outOffY = -spec.motionFreq * std::fabs(std::sin(u * kPi * 2.0f));
            break;
        }
        case PetMotionPreset::ShyWiggle: {
            float env = std::sin(u * kPi);
            outOffX = 3.5f * std::sin(u * kPi * 5.0f) * env;
            outScaleX = 1.0f + spec.motionAmp * env;
            outScaleY = 1.0f - spec.motionAmp * env;
            outOffY = spec.motionFreq * env;
            break;
        }
        case PetMotionPreset::CoolSlide: {
            float env = std::sin(u * kPi);
            outRotDeg += -spec.motionAmp * env + 3.0f * std::sin(u * kPi * 4.0f) * env;
            outOffY = -spec.motionFreq * std::fabs(std::sin(u * kPi * 2.0f));
            break;
        }
        case PetMotionPreset::SurprisedPop: {
            float pop = std::sin(std::min(1.0f, u * 3.0f) * kPi);
            outOffY = -spec.motionAmp * pop;
            outScaleX = 1.0f - 0.07f * pop;
            outScaleY = 1.0f + 0.09f * pop;
            outOffX = spec.motionFreq * std::sin(u * kPi * 10.0f) * (1.0f - u);
            break;
        }
        case PetMotionPreset::SleepyNod: {
            float d = std::sin(u * kPi);
            outScaleX = 1.0f + 0.035f * d;
            outScaleY = 1.0f - 0.04f * d;
            outOffY = spec.motionAmp * d;
            outRotDeg += spec.motionFreq * std::sin(u * kPi * 2.0f);
            break;
        }
        case PetMotionPreset::None:
        default:
            break;
    }
    if (_petSquish > 0.001f) {
        outScaleX *= (1.0f + _petSquish);
        outScaleY *= (1.0f - _petSquish);
        outOffY += _petSquish * 26.0f;
    }
}

void PetMotionEngine::Render(
    ID2D1RenderTarget* rt,
    ID2D1Bitmap* const frameBmps[kPetStripFrameCount],
    ID2D1Bitmap* festivalBmp,
    float width,
    float height,
    const ThemeColors& pal,
    ID2D1SolidColorBrush* sharedBrush,
    IDWriteTextFormat* particleFmt,
    bool drawShadow,
    ID2D1Bitmap* const rigBmps[kPetRigFrameCount],
    bool is3b,
    IDWriteTextFormat* keyCharFmt,
    const RigArmPatch* leftArmPatch,
    const RigArmPatch* rightArmPatch,
    ID2D1Bitmap* const dynArmBmps[2]) const {
    if (!rt || !sharedBrush || width <= 2.0f || height <= 2.0f) return;

    float offX = 0.0f, offY = 0.0f, sx = 1.0f, sy = 1.0f, rotDeg = 0.0f;
    ComputePose(offX, offY, sx, sy, rotDeg);

    float unitScale = std::max(0.35f, width / 108.0f);
    float padTop = 34.0f * unitScale;
    float padBot = 8.0f * unitScale;
    float spriteSize = std::min(width - 12.0f * unitScale, height - padTop - padBot);
    float spriteX = (width - spriteSize) * 0.5f;
    float spriteY = height - padBot - spriteSize;

    if (drawShadow) {
        float jumpFactor = std::max(0.45f, 1.0f - (-offY / 28.0f));
        float rx = (spriteSize * 0.56f * jumpFactor) * 0.5f;
        float ry = std::max(1.5f, spriteSize * 0.085f * jumpFactor * 0.5f);
        float cx = width * 0.5f + offX * unitScale * 0.4f;
        float cy = height - padBot + ry * 0.05f;
        float shAlpha = (pal.isDark ? (95.0f / 255.0f) : (46.0f / 255.0f)) * jumpFactor;
        sharedBrush->SetColor(D2D1::ColorF(12.0f / 255.0f, 18.0f / 255.0f, 15.0f / 255.0f, shAlpha));
        rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(cx, cy), rx, ry), sharedBrush);
    }

    bool useTypingRig = (!_curIsFestival && _curExpr == PetExpr::Typing && rigBmps != nullptr && rigBmps[0] != nullptr);
    bool useMilkTeaRig = (!_curIsFestival && _curExpr == PetExpr::MilkTea && rigBmps != nullptr && rigBmps[static_cast<int>(PetRigFrame::MilkTeaSipFull)] != nullptr);

    if (useTypingRig) {
        _rig.RenderTyping(rt, rigBmps, is3b, spriteX, spriteY, spriteSize, _breathT, _tiltDeg, pal, sharedBrush, keyCharFmt, leftArmPatch, rightArmPatch, dynArmBmps);
    } else if (useMilkTeaRig) {
        _rig.RenderMilkTea(rt, rigBmps, is3b, spriteX, spriteY, spriteSize, _breathT, _tiltDeg, pal, sharedBrush);
    } else {
        float pivotX = spriteX + spriteSize * 0.5f;
        float pivotY = spriteY + spriteSize * 0.92f;
        D2D1::Matrix3x2F mat =
            D2D1::Matrix3x2F::Translation(-pivotX, -pivotY) *
            D2D1::Matrix3x2F::Scale(sx, sy) *
            D2D1::Matrix3x2F::Rotation(rotDeg) *
            D2D1::Matrix3x2F::Translation(pivotX + offX * unitScale, pivotY + offY * unitScale);
        rt->SetTransform(mat);

        const PetExprSpec& curSpec = GetPetExprSpec(_curExpr);
        int sub = (curSpec.frameCount > 1 && curSpec.frameFps > 0 && _hasAction)
            ? (static_cast<int>(_actionElapsed * static_cast<float>(curSpec.frameFps)) % curSpec.frameCount)
            : 0;
        int curBase = (curSpec.firstFrame < 0) ? 0 : curSpec.firstFrame;
        int curIdx = std::max(0, std::min(kPetStripFrameCount - 1, curBase + sub));

        const PetExprSpec& prevSpec = GetPetExprSpec(_prevExpr);
        int prevBase = (prevSpec.firstFrame < 0) ? 0 : prevSpec.firstFrame;
        int prevIdx = std::max(0, std::min(kPetStripFrameCount - 1, prevBase));

        ID2D1Bitmap* curBmp = (_curIsFestival && festivalBmp) ? festivalBmp : (frameBmps[curIdx] ? frameBmps[curIdx] : frameBmps[0]);
        ID2D1Bitmap* prevBmp = (_prevIsFestival && festivalBmp) ? festivalBmp : (frameBmps[prevIdx] ? frameBmps[prevIdx] : curBmp);
        D2D1_RECT_F destRect = D2D1::RectF(spriteX, spriteY, spriteX + spriteSize, spriteY + spriteSize);
        float alpha = (_fadeElapsed >= kFadeDuration) ? 1.0f : std::max(0.0f, std::min(1.0f, _fadeElapsed / kFadeDuration));

        if (alpha < 0.99f && prevBmp && prevBmp != curBmp) {
            rt->DrawBitmap(prevBmp, destRect, 1.0f - alpha, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
            if (curBmp) {
                rt->DrawBitmap(curBmp, destRect, alpha, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
            }
        } else if (curBmp) {
            rt->DrawBitmap(curBmp, destRect, 1.0f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
        }

        rt->SetTransform(D2D1::Matrix3x2F::Identity());
    }

    // Direct2D progressive orbital magic charge halo for 2-circle transform
    if (_swirlVisAlpha > 0.01f || _swirlPulseActive) {
        ID2D1Factory* factory = nullptr;
        rt->GetFactory(&factory);
        ID2D1StrokeStyle* roundStroke = nullptr;
        if (factory) {
            D2D1_STROKE_STYLE_PROPERTIES ssp = D2D1::StrokeStyleProperties(
                D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND,
                D2D1_LINE_JOIN_ROUND, 2.0f);
            factory->CreateStrokeStyle(&ssp, nullptr, 0, &roundStroke);
        }

        const float ringCx = spriteX + spriteSize * 0.50f;
        const float ringCy = spriteY + spriteSize * 0.54f;
        const float orbR = spriteSize * 0.47f;

        if (_swirlVisAlpha > 0.01f) {
            // Subtle translucent background orbital track
            sharedBrush->SetColor(ToD2D(pal.accent, 0.18f * _swirlVisAlpha));
            rt->DrawEllipse(D2D1::Ellipse(D2D1::Point2F(ringCx, ringCy), orbR, orbR), sharedBrush, 2.0f * unitScale);

            const float p = std::max(0.06f, std::min(1.0f, _swirlProgress));
            const float sweepRad = p * 2.0f * kPi;
            const float startRad = -kPi * 0.5f;
            const float tipRad = startRad + sweepRad;
            const COLORREF ringCol = (p >= 0.50f) ? RGB(245, 168, 24) : pal.accent;

            if (factory) {
                ID2D1PathGeometry* arcGeo = nullptr;
                if (SUCCEEDED(factory->CreatePathGeometry(&arcGeo)) && arcGeo) {
                    ID2D1GeometrySink* sink = nullptr;
                    if (SUCCEEDED(arcGeo->Open(&sink)) && sink) {
                        auto ptAt = [&](float ang) -> D2D1_POINT_2F {
                            return D2D1::Point2F(ringCx + std::cos(ang) * orbR, ringCy + std::sin(ang) * orbR);
                        };
                        sink->BeginFigure(ptAt(startRad), D2D1_FIGURE_BEGIN_HOLLOW);
                        if (sweepRad >= 1.98f * kPi) {
                            float midRad = startRad + kPi;
                            sink->AddArc(D2D1::ArcSegment(ptAt(midRad), D2D1::SizeF(orbR, orbR), 0.0f, D2D1_SWEEP_DIRECTION_CLOCKWISE, D2D1_ARC_SIZE_SMALL));
                            sink->AddArc(D2D1::ArcSegment(ptAt(startRad + 1.98f * kPi), D2D1::SizeF(orbR, orbR), 0.0f, D2D1_SWEEP_DIRECTION_CLOCKWISE, D2D1_ARC_SIZE_SMALL));
                        } else {
                            D2D1_ARC_SIZE arcSz = (sweepRad > kPi) ? D2D1_ARC_SIZE_LARGE : D2D1_ARC_SIZE_SMALL;
                            sink->AddArc(D2D1::ArcSegment(ptAt(tipRad), D2D1::SizeF(orbR, orbR), 0.0f, D2D1_SWEEP_DIRECTION_CLOCKWISE, arcSz));
                        }
                        sink->EndFigure(D2D1_FIGURE_END_OPEN);
                        if (SUCCEEDED(sink->Close())) {
                            sharedBrush->SetColor(ToD2D(ringCol, 0.28f * _swirlVisAlpha));
                            rt->DrawGeometry(arcGeo, sharedBrush, 5.4f * unitScale, roundStroke);
                            sharedBrush->SetColor(ToD2D(ringCol, 0.94f * _swirlVisAlpha));
                            rt->DrawGeometry(arcGeo, sharedBrush, 2.4f * unitScale, roundStroke);
                        }
                        sink->Release();
                    }
                    arcGeo->Release();
                }

                // Trailing sparkle dots along the arc tail
                for (int t = 1; t <= 2; ++t) {
                    float ta = tipRad - 0.28f * static_cast<float>(t);
                    float tx = ringCx + std::cos(ta) * orbR;
                    float ty = ringCy + std::sin(ta) * orbR;
                    float tr = ((t == 1) ? 2.2f : 1.5f) * unitScale;
                    sharedBrush->SetColor(D2D1::ColorF(1.0f, 0.96f, 0.80f, ((t == 1) ? 0.82f : 0.56f) * _swirlVisAlpha));
                    rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(tx, ty), tr, tr), sharedBrush);
                }

                // Leading 4-point vector star spark at arc tip
                const float starPulse = 1.0f + 0.18f * std::sin(_breathT * 12.0f);
                const float starR = 4.9f * unitScale * starPulse;
                const float starX = ringCx + std::cos(tipRad) * orbR;
                const float starY = ringCy + std::sin(tipRad) * orbR;
                ID2D1PathGeometry* starGeo = nullptr;
                if (SUCCEEDED(factory->CreatePathGeometry(&starGeo)) && starGeo) {
                    ID2D1GeometrySink* ss = nullptr;
                    if (SUCCEEDED(starGeo->Open(&ss)) && ss) {
                        const float inR = starR * 0.34f;
                        const float rotBase = _swirlOrbitAngle * 0.35f;
                        for (int k = 0; k < 8; ++k) {
                            float ang = rotBase + static_cast<float>(k) * (kPi * 0.25f);
                            float rr = ((k & 1) == 0) ? starR : inR;
                            D2D1_POINT_2F pt = D2D1::Point2F(starX + std::cos(ang) * rr, starY + std::sin(ang) * rr);
                            if (k == 0) ss->BeginFigure(pt, D2D1_FIGURE_BEGIN_FILLED);
                            else ss->AddLine(pt);
                        }
                        ss->EndFigure(D2D1_FIGURE_END_CLOSED);
                        if (SUCCEEDED(ss->Close())) {
                            sharedBrush->SetColor(ToD2D(ringCol, 0.45f * _swirlVisAlpha));
                            rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(starX, starY), starR * 1.15f, starR * 1.15f), sharedBrush);
                            sharedBrush->SetColor(D2D1::ColorF(1.0f, 0.969f, 0.839f, 0.98f * _swirlVisAlpha));
                            rt->FillGeometry(starGeo, sharedBrush);
                        }
                        ss->Release();
                    }
                    starGeo->Release();
                }
            }
        }

        // Expanding golden pulse halo upon completing Circle 1
        if (_swirlPulseActive) {
            float pu = std::max(0.0f, std::min(1.0f, _swirlPulseElapsed / 0.48f));
            float pr = orbR * (0.86f + 0.22f * pu);
            float pa = (1.0f - pu) * 0.78f;
            float pw = (3.2f - 1.6f * pu) * unitScale;
            sharedBrush->SetColor(ToD2D(RGB(245, 168, 24), pa));
            rt->DrawEllipse(D2D1::Ellipse(D2D1::Point2F(ringCx, ringCy), pr, pr), sharedBrush, std::max(0.8f, pw));
        }

        if (roundStroke) roundStroke->Release();
        if (factory) factory->Release();
    }

    if (!_particles.empty() && particleFmt) {
        for (const auto& pt : _particles) {
            float u = std::max(0.0f, std::min(1.0f, pt.age / std::max(0.1f, pt.life)));
            float fade = (u < 0.25f) ? (u / 0.25f) : (1.0f - (u - 0.25f) / 0.75f);
            float px = spriteX + pt.normX * spriteSize + pt.vx * u * unitScale - 10.0f * unitScale;
            float py = spriteY + pt.normY * spriteSize + pt.vy * u * unitScale - 10.0f * unitScale;
            sharedBrush->SetColor(ToD2D(pt.color, std::max(0.0f, std::min(1.0f, fade))));
            D2D1_RECT_F tr = D2D1::RectF(px, py, px + 44.0f * unitScale, py + 28.0f * unitScale);
            rt->DrawTextW(pt.text.c_str(), static_cast<UINT32>(pt.text.size()), particleFmt, tr, sharedBrush);
        }
    }
}

} // namespace rime
