#include "sprites.h"
#include "../res/resource.h"

#include <objbase.h>
#include <algorithm>
#include <cmath>
#include <cstring>

namespace rime {

namespace {

inline float SmoothStep(float e0, float e1, float x) {
    float t = std::max(0.0f, std::min(1.0f, (x - e0) / (e1 - e0)));
    return t * t * (3.0f - 2.0f * t);
}

inline void RgbFloatToHsl(float r, float g, float b, float& hDeg, float& s, float& l, float& chroma) {
    float mx = std::max(r, std::max(g, b));
    float mn = std::min(r, std::min(g, b));
    chroma = mx - mn;
    l = (mx + mn) * 0.5f;
    hDeg = 0.0f;
    s = 0.0f;
    if (chroma > 1e-5f) {
        s = (l > 0.5f) ? (chroma / (2.0f - mx - mn)) : (chroma / (mx + mn));
        if (mx == r)      hDeg = ((g - b) / chroma + (g < b ? 6.0f : 0.0f)) * 60.0f;
        else if (mx == g) hDeg = ((b - r) / chroma + 2.0f) * 60.0f;
        else              hDeg = ((r - g) / chroma + 4.0f) * 60.0f;
    }
}

inline float Hue2Rgb(float p, float q, float t) {
    if (t < 0.0f) t += 1.0f;
    if (t > 1.0f) t -= 1.0f;
    if (t < 1.0f / 6.0f) return p + (q - p) * 6.0f * t;
    if (t < 0.5f)        return q;
    if (t < 2.0f / 3.0f) return p + (q - p) * (2.0f / 3.0f - t) * 6.0f;
    return p;
}

inline void HslToRgbFloat(float hDeg, float s, float l, float& r, float& g, float& b) {
    float h = std::fmod(std::fmod(hDeg, 360.0f) + 360.0f, 360.0f) / 360.0f;
    if (s <= 1e-5f) {
        r = l; g = l; b = l;
        return;
    }
    float q = (l < 0.5f) ? (l * (1.0f + s)) : (l + s - l * s);
    float p = 2.0f * l - q;
    r = Hue2Rgb(p, q, h + 1.0f / 3.0f);
    g = Hue2Rgb(p, q, h);
    b = Hue2Rgb(p, q, h - 1.0f / 3.0f);
}

void RecolorPbgraAccessories(std::vector<uint8_t>& pbgra, const PetSkinSyncSpec& spec) {
    if (!spec.enabled) return;
    size_t count = pbgra.size();
    for (size_t i = 0; i + 3 < count; i += 4) {
        uint8_t aByte = pbgra[i + 3];
        if (aByte < 6) continue;
        float af = static_cast<float>(aByte) / 255.0f;
        float rf = std::min(1.0f, static_cast<float>(pbgra[i + 2]) / static_cast<float>(aByte));
        float gf = std::min(1.0f, static_cast<float>(pbgra[i + 1]) / static_cast<float>(aByte));
        float bf = std::min(1.0f, static_cast<float>(pbgra[i + 0]) / static_cast<float>(aByte));

        float h, s, l, chroma;
        RgbFloatToHsl(rf, gf, bf, h, s, l, chroma);
        float wH = SmoothStep(95.0f, 118.0f, h) * (1.0f - SmoothStep(182.0f, 208.0f, h));
        float wS = SmoothStep(0.08f, 0.17f, s) * SmoothStep(0.025f, 0.08f, chroma);
        float w = wH * wS;
        if (w <= 0.005f) continue;

        float ns = std::max(0.0f, std::min(1.0f, s * spec.satMul));
        float nl = spec.baseL + (l - 0.32f) * spec.lightSlope;
        if (l < 0.23f) {
            nl = std::min(nl, 0.22f + (l - 0.14f) * 1.1f);
        }
        nl = std::max(0.07f, std::min(0.95f, nl));

        float nrf, ngf, nbf;
        HslToRgbFloat(spec.targetH, ns, nl, nrf, ngf, nbf);
        rf = rf + (nrf - rf) * w;
        gf = gf + (ngf - gf) * w;
        bf = bf + (nbf - bf) * w;

        pbgra[i + 2] = static_cast<uint8_t>(std::round(std::max(0.0f, std::min(1.0f, rf * af)) * 255.0f));
        pbgra[i + 1] = static_cast<uint8_t>(std::round(std::max(0.0f, std::min(1.0f, gf * af)) * 255.0f));
        pbgra[i + 0] = static_cast<uint8_t>(std::round(std::max(0.0f, std::min(1.0f, bf * af)) * 255.0f));
    }
}

void RecolorPbgraBaseHeadFeatures(std::vector<uint8_t>& pbgra, int width, int height, const PetSkinSyncSpec& spec) {
    if (!spec.enabled || width <= 0 || height <= 0) return;
    size_t maxBytes = pbgra.size();
    for (int y = 0; y < height; ++y) {
        float yNorm = static_cast<float>(y) / static_cast<float>(height);
        float wY = 1.0f - SmoothStep(0.56f, 0.63f, yNorm);
        if (wY <= 0.005f) break;
        size_t rowOff = static_cast<size_t>(y) * static_cast<size_t>(width) * 4u;
        for (int x = 0; x < width; ++x) {
            size_t i = rowOff + static_cast<size_t>(x) * 4u;
            if (i + 3u >= maxBytes) break;
            uint8_t aByte = pbgra[i + 3];
            if (aByte < 6) continue;
            float af = static_cast<float>(aByte) / 255.0f;
            float rf = std::min(1.0f, static_cast<float>(pbgra[i + 2]) / static_cast<float>(aByte));
            float gf = std::min(1.0f, static_cast<float>(pbgra[i + 1]) / static_cast<float>(aByte));
            float bf = std::min(1.0f, static_cast<float>(pbgra[i + 0]) / static_cast<float>(aByte));

            float h, s, l, chroma;
            RgbFloatToHsl(rf, gf, bf, h, s, l, chroma);
            float wH = SmoothStep(126.0f, 138.0f, h) * (1.0f - SmoothStep(170.0f, 184.0f, h));
            float wS = SmoothStep(0.08f, 0.17f, s) * SmoothStep(0.025f, 0.08f, chroma);
            float w = wY * wH * wS;
            if (w <= 0.005f) continue;

            float ns = std::max(0.0f, std::min(1.0f, s * spec.satMul));
            float nl = spec.baseL + (l - 0.32f) * spec.lightSlope;
            if (l < 0.23f) {
                nl = std::min(nl, 0.22f + (l - 0.14f) * 1.1f);
            }
            nl = std::max(0.07f, std::min(0.95f, nl));

            float nrf, ngf, nbf;
            HslToRgbFloat(spec.targetH, ns, nl, nrf, ngf, nbf);
            rf = rf + (nrf - rf) * w;
            gf = gf + (ngf - gf) * w;
            bf = bf + (nbf - bf) * w;

            pbgra[i + 2] = static_cast<uint8_t>(std::round(std::max(0.0f, std::min(1.0f, rf * af)) * 255.0f));
            pbgra[i + 1] = static_cast<uint8_t>(std::round(std::max(0.0f, std::min(1.0f, gf * af)) * 255.0f));
            pbgra[i + 0] = static_cast<uint8_t>(std::round(std::max(0.0f, std::min(1.0f, bf * af)) * 255.0f));
        }
    }
}

void ExtractArmPatch(const SpriteBuffer& src, RigArmPatch& outPatch) {
    outPatch = RigArmPatch{};
    if (src.width <= 0 || src.height <= 0 || src.pbgra.size() < static_cast<size_t>(src.width) * src.height * 4u) {
        return;
    }
    int minX = src.width, minY = src.height, maxX = -1, maxY = -1;
    int stride = src.width * 4;
    for (int y = 0; y < src.height; ++y) {
        const uint8_t* row = src.pbgra.data() + static_cast<size_t>(y) * stride;
        for (int x = 0; x < src.width; ++x) {
            if (row[x * 4 + 3] >= 4) {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
    }
    if (maxX < minX || maxY < minY) return;
    int x0 = std::max(0, minX - 2);
    int y0 = std::max(0, minY - 2);
    int x1 = std::min(src.width - 1, maxX + 2);
    int y1 = std::min(src.height - 1, maxY + 2);
    int pw = x1 - x0 + 1;
    int ph = y1 - y0 + 1;
    outPatch.canvasX = x0;
    outPatch.canvasY = y0;
    outPatch.width = pw;
    outPatch.height = ph;
    outPatch.pbgra.resize(static_cast<size_t>(pw) * ph * 4u, 0u);
    for (int y = 0; y < ph; ++y) {
        const uint8_t* srcRow = src.pbgra.data() + static_cast<size_t>(y0 + y) * stride + static_cast<size_t>(x0) * 4u;
        uint8_t* dstRow = outPatch.pbgra.data() + static_cast<size_t>(y) * pw * 4u;
        std::memcpy(dstRow, srcRow, static_cast<size_t>(pw) * 4u);
    }
}

} // namespace

SpriteBank::~SpriteBank() {
    ReleasePets();
    _brand.pbgra.clear();
    if (_wic) {
        _wic->Release();
        _wic = nullptr;
    }
}

bool SpriteBank::EnsureWicFactory() {
    if (_wic) return true;
    HRESULT hr = CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&_wic));
    return SUCCEEDED(hr) && _wic != nullptr;
}

bool SpriteBank::DecodeResourcePng(UINT resId, SpriteBuffer& outFull) {
    outFull = SpriteBuffer{};
    if (!EnsureWicFactory()) return false;

    HMODULE hMod = GetModuleHandleW(nullptr);
    HRSRC hRes = FindResourceW(hMod, MAKEINTRESOURCEW(resId), RT_RCDATA);
    if (!hRes) return false;
    DWORD resSize = SizeofResource(hMod, hRes);
    HGLOBAL hMem = LoadResource(hMod, hRes);
    if (!hMem || resSize == 0) return false;
    const void* resPtr = LockResource(hMem);
    if (!resPtr) return false;

    IWICStream* stream = nullptr;
    IWICBitmapDecoder* decoder = nullptr;
    IWICBitmapFrameDecode* frame = nullptr;
    IWICFormatConverter* conv = nullptr;
    bool ok = false;

    if (SUCCEEDED(_wic->CreateStream(&stream)) && stream) {
        if (SUCCEEDED(stream->InitializeFromMemory(static_cast<WICInProcPointer>(const_cast<void*>(resPtr)), resSize))) {
            if (SUCCEEDED(_wic->CreateDecoderFromStream(stream, nullptr, WICDecodeMetadataCacheOnDemand, &decoder)) && decoder) {
                if (SUCCEEDED(decoder->GetFrame(0, &frame)) && frame) {
                    if (SUCCEEDED(_wic->CreateFormatConverter(&conv)) && conv) {
                        if (SUCCEEDED(conv->Initialize(frame, GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0.0, WICBitmapPaletteTypeCustom))) {
                            UINT w = 0, h = 0;
                            if (SUCCEEDED(conv->GetSize(&w, &h)) && w > 0 && h > 0) {
                                UINT stride = w * 4;
                                outFull.width = static_cast<int>(w);
                                outFull.height = static_cast<int>(h);
                                outFull.pbgra.resize(static_cast<size_t>(stride) * h);
                                if (SUCCEEDED(conv->CopyPixels(nullptr, stride, static_cast<UINT>(outFull.pbgra.size()), outFull.pbgra.data()))) {
                                    ok = true;
                                } else {
                                    outFull = SpriteBuffer{};
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    if (conv) conv->Release();
    if (frame) frame->Release();
    if (decoder) decoder->Release();
    if (stream) stream->Release();
    return ok;
}

bool SpriteBank::DecodeResourcePngSlice(UINT resId, int sliceIndex, int totalSlices, SpriteBuffer& outSlice) {
    outSlice = SpriteBuffer{};
    if (!EnsureWicFactory() || sliceIndex < 0 || totalSlices <= 0 || sliceIndex >= totalSlices) return false;

    HMODULE hMod = GetModuleHandleW(nullptr);
    HRSRC hRes = FindResourceW(hMod, MAKEINTRESOURCEW(resId), RT_RCDATA);
    if (!hRes) return false;
    DWORD resSize = SizeofResource(hMod, hRes);
    HGLOBAL hMem = LoadResource(hMod, hRes);
    if (!hMem || resSize == 0) return false;
    const void* resPtr = LockResource(hMem);
    if (!resPtr) return false;

    IWICStream* stream = nullptr;
    IWICBitmapDecoder* decoder = nullptr;
    IWICBitmapFrameDecode* frame = nullptr;
    IWICFormatConverter* conv = nullptr;
    bool ok = false;

    if (SUCCEEDED(_wic->CreateStream(&stream)) && stream) {
        if (SUCCEEDED(stream->InitializeFromMemory(static_cast<WICInProcPointer>(const_cast<void*>(resPtr)), resSize))) {
            if (SUCCEEDED(_wic->CreateDecoderFromStream(stream, nullptr, WICDecodeMetadataCacheOnDemand, &decoder)) && decoder) {
                if (SUCCEEDED(decoder->GetFrame(0, &frame)) && frame) {
                    if (SUCCEEDED(_wic->CreateFormatConverter(&conv)) && conv) {
                        if (SUCCEEDED(conv->Initialize(frame, GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0.0, WICBitmapPaletteTypeCustom))) {
                            UINT w = 0, h = 0;
                            if (SUCCEEDED(conv->GetSize(&w, &h)) && w >= static_cast<UINT>(totalSlices) && h > 0) {
                                int frameW = std::max(1, static_cast<int>(w) / totalSlices);
                                int frameH = static_cast<int>(h);
                                WICRect cropRect{ sliceIndex * frameW, 0, frameW, frameH };
                                UINT stride = static_cast<UINT>(frameW * 4);
                                outSlice.width = frameW;
                                outSlice.height = frameH;
                                outSlice.pbgra.resize(static_cast<size_t>(stride) * frameH);
                                if (SUCCEEDED(conv->CopyPixels(&cropRect, stride, static_cast<UINT>(outSlice.pbgra.size()), outSlice.pbgra.data()))) {
                                    ok = true;
                                } else {
                                    outSlice = SpriteBuffer{};
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    if (conv) conv->Release();
    if (frame) frame->Release();
    if (decoder) decoder->Release();
    if (stream) stream->Release();
    return ok;
}

bool SpriteBank::EnsurePetSkin(const std::wstring& petSkin, const std::wstring& themePreset, bool syncSkinColor) {
    std::wstring clean = (petSkin == L"3b") ? L"3b" : L"3a";
    PetSkinSyncSpec spec = GetPetSkinSyncSpec(themePreset, syncSkinColor);
    std::wstring targetKey = clean + L"|" + (spec.enabled ? themePreset : L"orig");
    if (_loadedSkinKey == targetKey && _petFrames[0].width > 0) {
        return true;
    }
    ReleasePets();

    SpriteBuffer strip;
    UINT resId = (clean == L"3b") ? IDR_PET_3B_PNG : IDR_PET_3A_PNG;
    if (!DecodeResourcePng(resId, strip)) return false;

    int frameW = std::max(1, strip.width / kPetFrameCount);
    int frameH = std::max(1, strip.height);
    int stripStride = strip.width * 4;
    int frameStride = frameW * 4;

    bool is3a = (clean == L"3a");
    for (int f = 0; f < kPetFrameCount; ++f) {
        _petFrames[f].width = frameW;
        _petFrames[f].height = frameH;
        _petFrames[f].pbgra.resize(static_cast<size_t>(frameStride) * frameH);
        int srcXByte = f * frameW * 4;
        for (int y = 0; y < frameH; ++y) {
            const uint8_t* srcRow = strip.pbgra.data() + static_cast<size_t>(y) * stripStride + srcXByte;
            uint8_t* dstRow = _petFrames[f].pbgra.data() + static_cast<size_t>(y) * frameStride;
            std::memcpy(dstRow, srcRow, static_cast<size_t>(frameStride));
        }
        // Apply per-frame chromatic sync policy from pet_manifest.json (costumes on 3a protect lower props)
        if (spec.enabled) {
            PetColorSyncPolicy pol = GetStripFrameColorSyncPolicy(f, is3a);
            if (pol == PetColorSyncPolicy::Full) {
                RecolorPbgraAccessories(_petFrames[f].pbgra, spec);
            } else if (pol == PetColorSyncPolicy::HeadOnly) {
                RecolorPbgraBaseHeadFeatures(_petFrames[f].pbgra, frameW, frameH, spec);
            }
        }
    }
    _loadedSkinKey = targetKey;
    return true;
}

void SpriteBank::ReleasePetCpuBuffers() {
    for (int i = 0; i < kPetFrameCount; ++i) {
        _petFrames[i].width = 0;
        _petFrames[i].height = 0;
        std::vector<uint8_t>().swap(_petFrames[i].pbgra);
    }
    _loadedSkinKey.clear();
}

void SpriteBank::ReleaseWicFactory() {
    if (_wic) {
        _wic->Release();
        _wic = nullptr;
    }
}

void SpriteBank::ReleasePets() {
    ReleasePetCpuBuffers();
    ReleasePetRig();
    ReleaseFestivalFrame();
}

const SpriteBuffer* SpriteBank::GetPetFrame(int exprIndex) const {
    if (exprIndex < 0 || exprIndex >= kPetFrameCount) exprIndex = 0;
    return (_petFrames[exprIndex].width > 0) ? &_petFrames[exprIndex] : nullptr;
}

bool SpriteBank::EnsureFestivalFrame(const std::wstring& petSkin, int festIndex, const std::wstring& themePreset, bool syncSkinColor) {
    if (festIndex < 0 || festIndex >= kPetFestivalCount) {
        ReleaseFestivalFrame();
        return false;
    }
    std::wstring clean = (petSkin == L"3b") ? L"3b" : L"3a";
    bool is3a = (clean == L"3a");
    const FestivalSpec& fSpec = kFestivalTable[festIndex];
    PetColorSyncPolicy pol = is3a ? fSpec.colorSync3a : fSpec.colorSync3b;
    PetSkinSyncSpec spec = GetPetSkinSyncSpec(themePreset, syncSkinColor);
    bool applySync = (spec.enabled && pol != PetColorSyncPolicy::None);
    std::wstring targetKey = clean + L"|" + std::to_wstring(festIndex) + L"|" + (applySync ? themePreset : L"orig");
    if (_loadedFestKey == targetKey && _festFrame.width > 0) {
        return true;
    }
    ReleaseFestivalFrame();
    UINT resId = is3a ? IDR_PET_FEST_3A_PNG : IDR_PET_FEST_3B_PNG;
    if (!DecodeResourcePngSlice(resId, festIndex, kPetFestivalCount, _festFrame)) {
        return false;
    }
    if (applySync) {
        if (pol == PetColorSyncPolicy::Full) {
            RecolorPbgraAccessories(_festFrame.pbgra, spec);
        } else if (pol == PetColorSyncPolicy::HeadOnly) {
            RecolorPbgraBaseHeadFeatures(_festFrame.pbgra, _festFrame.width, _festFrame.height, spec);
        }
    }
    _loadedFestKey = targetKey;
    return true;
}

void SpriteBank::ReleaseFestivalFrame() {
    _festFrame.width = 0;
    _festFrame.height = 0;
    std::vector<uint8_t>().swap(_festFrame.pbgra);
    _loadedFestKey.clear();
}

const SpriteBuffer* SpriteBank::GetFestivalFrame() const {
    return (_festFrame.width > 0 && !_festFrame.pbgra.empty()) ? &_festFrame : nullptr;
}

bool SpriteBank::EnsurePetRig(const std::wstring& petSkin, const std::wstring& themePreset, bool syncSkinColor) {
    std::wstring clean = (petSkin == L"3b") ? L"3b" : L"3a";
    PetSkinSyncSpec spec = GetPetSkinSyncSpec(themePreset, syncSkinColor);
    std::wstring targetKey = clean + L"|" + (spec.enabled ? themePreset : L"orig");
    if (_loadedRigKey == targetKey && _rigFrames[0].width > 0) {
        return true;
    }
    ReleasePetRigCpuBuffers();

    SpriteBuffer strip;
    bool is3a = (clean == L"3a");
    UINT resId = is3a ? IDR_PET_RIG_3A_PNG : IDR_PET_RIG_3B_PNG;
    if (!DecodeResourcePng(resId, strip)) return false;

    int frameW = std::max(1, strip.width / kPetRigFrameCount);
    int frameH = std::max(1, strip.height);
    int stripStride = strip.width * 4;
    int frameStride = frameW * 4;

    for (int f = 0; f < kPetRigFrameCount; ++f) {
        _rigFrames[f].width = frameW;
        _rigFrames[f].height = frameH;
        _rigFrames[f].pbgra.resize(static_cast<size_t>(frameStride) * frameH);
        int srcXByte = f * frameW * 4;
        for (int y = 0; y < frameH; ++y) {
            const uint8_t* srcRow = strip.pbgra.data() + static_cast<size_t>(y) * stripStride + srcXByte;
            uint8_t* dstRow = _rigFrames[f].pbgra.data() + static_cast<size_t>(y) * frameStride;
            std::memcpy(dstRow, srcRow, static_cast<size_t>(frameStride));
        }
        if (spec.enabled) {
            PetColorSyncPolicy pol = GetRigFrameColorSyncPolicy(f, is3a);
            if (pol == PetColorSyncPolicy::Full) {
                RecolorPbgraAccessories(_rigFrames[f].pbgra, spec);
            } else if (pol == PetColorSyncPolicy::HeadOnly) {
                RecolorPbgraBaseHeadFeatures(_rigFrames[f].pbgra, frameW, frameH, spec);
            }
        }
    }
    ExtractArmPatch(_rigFrames[static_cast<int>(PetRigFrame::TypingPawLeft)], _rigArmPatches[0]);
    ExtractArmPatch(_rigFrames[static_cast<int>(PetRigFrame::TypingPawRight)], _rigArmPatches[1]);
    _loadedRigKey = targetKey;
    return true;
}

void SpriteBank::ReleasePetRigCpuBuffers() {
    for (int i = 0; i < kPetRigFrameCount; ++i) {
        _rigFrames[i].width = 0;
        _rigFrames[i].height = 0;
        std::vector<uint8_t>().swap(_rigFrames[i].pbgra);
    }
    _loadedRigKey.clear();
}

void SpriteBank::ReleasePetRig() {
    ReleasePetRigCpuBuffers();
    for (int i = 0; i < 2; ++i) {
        _rigArmPatches[i].canvasX = 0;
        _rigArmPatches[i].canvasY = 0;
        _rigArmPatches[i].width = 0;
        _rigArmPatches[i].height = 0;
        std::vector<uint8_t>().swap(_rigArmPatches[i].pbgra);
    }
}

const SpriteBuffer* SpriteBank::GetPetRigFrame(int rigIndex) const {
    if (rigIndex < 0 || rigIndex >= kPetRigFrameCount) return nullptr;
    return (_rigFrames[rigIndex].width > 0) ? &_rigFrames[rigIndex] : nullptr;
}

const RigArmPatch* SpriteBank::GetRigArmPatch(bool isLeft) const {
    const RigArmPatch& p = _rigArmPatches[isLeft ? 0 : 1];
    return (p.width > 0 && p.height > 0 && !p.pbgra.empty()) ? &p : nullptr;
}

bool SpriteBank::EnsureBrandMark() {
    if (_brand.width > 0 && !_brand.pbgra.empty()) return true;
    return DecodeResourcePng(IDR_BRAND_PNG, _brand);
}

bool SpriteBank::SavePbgraToPngFile(const std::wstring& path, const uint8_t* pbgra, int width, int height, int strideBytes) {
    if (!pbgra || width <= 0 || height <= 0 || strideBytes < width * 4) return false;

    IWICImagingFactory* wic = nullptr;
    if (FAILED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&wic))) || !wic) {
        return false;
    }

    // Un-premultiply PBGRA -> straight BGRA for crisp PNG viewers
    std::vector<uint8_t> straight(static_cast<size_t>(width) * height * 4);
    for (int y = 0; y < height; ++y) {
        const uint8_t* src = pbgra + static_cast<size_t>(y) * strideBytes;
        uint8_t* dst = straight.data() + static_cast<size_t>(y) * width * 4;
        for (int x = 0; x < width; ++x) {
            uint8_t b = src[x * 4 + 0];
            uint8_t g = src[x * 4 + 1];
            uint8_t r = src[x * 4 + 2];
            uint8_t a = src[x * 4 + 3];
            if (a == 0) {
                dst[x * 4 + 0] = 0;
                dst[x * 4 + 1] = 0;
                dst[x * 4 + 2] = 0;
                dst[x * 4 + 3] = 0;
            } else if (a == 255) {
                dst[x * 4 + 0] = b;
                dst[x * 4 + 1] = g;
                dst[x * 4 + 2] = r;
                dst[x * 4 + 3] = 255;
            } else {
                dst[x * 4 + 0] = static_cast<uint8_t>(std::min(255, (static_cast<int>(b) * 255) / a));
                dst[x * 4 + 1] = static_cast<uint8_t>(std::min(255, (static_cast<int>(g) * 255) / a));
                dst[x * 4 + 2] = static_cast<uint8_t>(std::min(255, (static_cast<int>(r) * 255) / a));
                dst[x * 4 + 3] = a;
            }
        }
    }

    IWICStream* stream = nullptr;
    IWICBitmapEncoder* encoder = nullptr;
    IWICBitmapFrameEncode* frame = nullptr;
    bool ok = false;

    if (SUCCEEDED(wic->CreateStream(&stream)) && stream) {
        if (SUCCEEDED(stream->InitializeFromFilename(path.c_str(), GENERIC_WRITE))) {
            if (SUCCEEDED(wic->CreateEncoder(GUID_ContainerFormatPng, nullptr, &encoder)) && encoder) {
                if (SUCCEEDED(encoder->Initialize(stream, WICBitmapEncoderNoCache))) {
                    if (SUCCEEDED(encoder->CreateNewFrame(&frame, nullptr)) && frame) {
                        if (SUCCEEDED(frame->Initialize(nullptr)) && SUCCEEDED(frame->SetSize(static_cast<UINT>(width), static_cast<UINT>(height)))) {
                            WICPixelFormatGUID fmt = GUID_WICPixelFormat32bppBGRA;
                            if (SUCCEEDED(frame->SetPixelFormat(&fmt))) {
                                if (SUCCEEDED(frame->WritePixels(static_cast<UINT>(height), static_cast<UINT>(width * 4), static_cast<UINT>(straight.size()), straight.data()))) {
                                    if (SUCCEEDED(frame->Commit()) && SUCCEEDED(encoder->Commit())) {
                                        ok = true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    if (frame) frame->Release();
    if (encoder) encoder->Release();
    if (stream) stream->Release();
    wic->Release();
    return ok;
}

void ExtractArmPatch(const SpriteBuffer& src, RigArmPatch& outPatch) {
    outPatch = RigArmPatch{};
    if (src.width <= 0 || src.height <= 0 || src.pbgra.size() < static_cast<size_t>(src.width) * src.height * 4u) {
        return;
    }
    int minX = src.width, minY = src.height, maxX = -1, maxY = -1;
    int stride = src.width * 4;
    for (int y = 0; y < src.height; ++y) {
        const uint8_t* row = src.pbgra.data() + static_cast<size_t>(y) * stride;
        for (int x = 0; x < src.width; ++x) {
            if (row[x * 4 + 3] >= 4) {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
    }
    if (maxX < minX || maxY < minY) return;
    int x0 = std::max(0, minX - 2);
    int y0 = std::max(0, minY - 2);
    int x1 = std::min(src.width - 1, maxX + 2);
    int y1 = std::min(src.height - 1, maxY + 2);
    int pw = x1 - x0 + 1;
    int ph = y1 - y0 + 1;
    outPatch.canvasX = x0;
    outPatch.canvasY = y0;
    outPatch.width = pw;
    outPatch.height = ph;
    outPatch.pbgra.resize(static_cast<size_t>(pw) * ph * 4u, 0u);
    for (int y = 0; y < ph; ++y) {
        const uint8_t* srcRow = src.pbgra.data() + static_cast<size_t>(y0 + y) * stride + static_cast<size_t>(x0) * 4u;
        uint8_t* dstRow = outPatch.pbgra.data() + static_cast<size_t>(y) * pw * 4u;
        std::memcpy(dstRow, srcRow, static_cast<size_t>(pw) * 4u);
    }
}

} // namespace rime
