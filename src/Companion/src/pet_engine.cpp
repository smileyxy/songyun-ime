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

void RefillExprBag(std::vector<PetExpr>& bag, PetExpr avoidBack, bool autoPool, uint32_t& rng) {
    bag.clear();
    bag.reserve(kPetExprCount);
    for (int i = 0; i < kPetExprCount; ++i) {
        const PetExprSpec& s = kPetExprTable[i];
        if (autoPool ? s.inAutoPool : s.inClickPool) {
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
    if (bag.back() == avoidBack && bag.size() > 1) {
        std::swap(bag.back(), bag.front());
    }
}

PetExpr PopFromExprBag(std::vector<PetExpr>& bag, PetExpr avoidBack, PetExpr excludeExpr, bool autoPool, uint32_t& rng) {
    if (bag.empty()) {
        RefillExprBag(bag, avoidBack, autoPool, rng);
    }
    if (excludeExpr != PetExpr::Idle && bag.back() == excludeExpr) {
        if (bag.size() > 1) {
            std::swap(bag.back(), bag.front());
        } else {
            bag.pop_back();
            RefillExprBag(bag, avoidBack, autoPool, rng);
            if (bag.back() == excludeExpr && bag.size() > 1) {
                std::swap(bag.back(), bag.front());
            }
        }
    }
    PetExpr next = bag.back();
    bag.pop_back();
    return next;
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
    if (std::fabs(_tiltDeg) > 0.2f || std::fabs(_targetTiltDeg) > 0.2f) return true;
    if (!_particles.empty()) return true;
    return false;
}

void PetMotionEngine::SetDragTilt(float velocityX) {
    _targetTiltDeg = std::max(-14.0f, std::min(14.0f, velocityX * 0.65f));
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
    _hasAction = true;
    _actionExpr = spec.id;
    _actionElapsed = 0.0f;
    _actionDuration = spec.durationSec;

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
        if ((_clickSeq % 3u) == 1u) {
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
            PetExpr e = PopFromExprBag(_clickBag, _curExpr, _restExpr, false, _rngState);
            TriggerAction(e, pal, true);
        }
        return;
    }

    TriggerAction(NextClickExpression(), pal, true);
}

PetExpr PetMotionEngine::NextClickExpression() {
    return PopFromExprBag(_clickBag, _curExpr, PetExpr::Idle, false, _rngState);
}

PetExpr PetMotionEngine::NextAutoExpression(PetExpr excludeExpr) {
    return PopFromExprBag(_autoBag, _curExpr, excludeExpr, true, _rngState);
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

    _breathT = std::fmod(_breathT + dt, 6283.1853f);
    if (_fadeElapsed < kFadeDuration) {
        _fadeElapsed = std::min(kFadeDuration, _fadeElapsed + dt);
    }

    _tiltDeg += (_targetTiltDeg - _tiltDeg) * std::min(1.0f, dt * 14.0f);
    _targetTiltDeg *= std::max(0.0f, 1.0f - dt * 10.0f);

    for (int i = static_cast<int>(_particles.size()) - 1; i >= 0; --i) {
        _particles[i].age += dt;
        if (_particles[i].age >= _particles[i].life) {
            _particles.erase(_particles.begin() + i);
        }
    }

    if (_hasAction) {
        if (_isTypingCompanionActive) {
            _typingCompanionElapsed += dt;
        }
        _actionElapsed += dt;
        if (_actionElapsed >= _actionDuration) {
            if (_isTypingCompanionActive && allowAutoIdles && _idleFreq != PetIdleFreq::Off &&
                _typingGapTime < kPetInteractionConfig.typingGapContinueSec &&
                _typingCompanionElapsed < kPetInteractionConfig.typingCompanionMaxSec) {
                _actionElapsed = 0.0f;
                const wchar_t* glyph = (_actionExpr == PetExpr::Music) ? L"♪" : L"✦";
                AddParticle(glyph, 0.72f, 0.24f, 6.0f, -24.0f, 0.90f, pal.accent);
            } else {
                if (_isTypingCompanionActive) {
                    _isTypingCompanionActive = false;
                    _typingCompanionElapsed = 0.0f;
                    _typingReactCooldown = TypingCooldownSec();
                    _idleSinceAction = 0.0f;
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

void PetMotionEngine::UpdateTypingActivity(bool candidateVisible, float dt, bool allowAutoIdles, const ThemeColors& pal) {
    if (dt <= 0.0f) dt = 0.03f;
    if (dt > 0.25f) dt = 0.25f;

    if (!allowAutoIdles || _idleFreq == PetIdleFreq::Off) {
        _typingActiveTime = 0.0f;
        _typingGapTime = 0.0f;
        _typingSessionPeakTime = 0.0f;
        _isTypingCompanionActive = false;
        _typingCompanionElapsed = 0.0f;
        return;
    }

    if (candidateVisible) {
        _typingGapTime = 0.0f;
        _typingActiveTime += dt;
        if (_typingActiveTime > _typingSessionPeakTime) {
            _typingSessionPeakTime = _typingActiveTime;
        }
        if (!_hasAction && !_isTypingCompanionActive &&
            _typingActiveTime >= kPetInteractionConfig.typingTriggerSec && _typingReactCooldown <= 0.0f) {
            ++_typingReactSeq;
            PetExpr pick = ((_typingReactSeq % 3u) == 0u) ? PetExpr::Music : PetExpr::Typing;
            TriggerAction(pick, pal, true);
            _isTypingCompanionActive = true;
            _typingCompanionElapsed = 0.0f;
            _idleSinceAction = 0.0f;
        }
    } else {
        _typingGapTime += dt;
        if (!_hasAction && !_isTypingCompanionActive &&
            _typingSessionPeakTime >= kPetInteractionConfig.typingBreakPeakSec &&
            _typingGapTime >= kPetInteractionConfig.typingBreakGapSec && _typingBreakCooldown <= 0.0f) {
            _typingSessionPeakTime = 0.0f;
            _typingActiveTime = 0.0f;
            if ((NextRand(_rngState) % 2u) == 0u) {
                TriggerAction(PetExpr::MilkTea, pal, true);
                _typingBreakCooldown = std::max(18.0f, TypingCooldownSec() * 3.0f);
                _idleSinceAction = 0.0f;
            } else {
                _typingBreakCooldown = std::max(8.0f, TypingCooldownSec() * 1.2f);
            }
        }
        if (!_isTypingCompanionActive && _typingGapTime >= kPetInteractionConfig.typingResetGapSec) {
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

    if (!_hasAction || _actionDuration <= 0.0f) return;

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
    bool drawShadow) const {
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
    int curIdx = std::max(0, std::min(kPetStripFrameCount - 1, curSpec.firstFrame + sub));

    const PetExprSpec& prevSpec = GetPetExprSpec(_prevExpr);
    int prevIdx = std::max(0, std::min(kPetStripFrameCount - 1, prevSpec.firstFrame));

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
