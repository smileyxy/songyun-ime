#pragma once

#include "festival_calendar.h"
#include "pet_manifest_gen.h"
#include "theme.h"
#include <windows.h>
#include <wincodec.h>
#include <cstdint>
#include <string>
#include <vector>

namespace rime {

constexpr int kPetFrameCount = kPetStripFrameCount;

struct SpriteBuffer {
    int width = 0;
    int height = 0;
    std::vector<uint8_t> pbgra; // pre-multiplied 32-bit BGRA
};

struct RigArmPatch {
    int canvasX = 0;
    int canvasY = 0;
    int width = 0;
    int height = 0;
    std::vector<uint8_t> pbgra; // pre-multiplied 32-bit BGRA, tight bbox + 2px transparent border
};

class SpriteBank {
public:
    SpriteBank() = default;
    ~SpriteBank();

    bool EnsurePetSkin(const std::wstring& petSkin, const std::wstring& themePreset = L"warm_stone", bool syncSkinColor = false);
    void ReleasePets();
    void ReleasePetCpuBuffers();
    const SpriteBuffer* GetPetFrame(int exprIndex) const;

    bool EnsureFestivalFrame(const std::wstring& petSkin, int festIndex, const std::wstring& themePreset = L"warm_stone", bool syncSkinColor = false);
    void ReleaseFestivalFrame();
    bool EnsurePetRig(const std::wstring& petSkin, const std::wstring& themePreset = L"warm_stone", bool syncSkinColor = false);
    void ReleasePetRigCpuBuffers();
    void ReleasePetRig();
    const SpriteBuffer* GetPetRigFrame(int rigIndex) const;
    const RigArmPatch* GetRigArmPatch(bool isLeft) const;
    void ReleaseWicFactory();
    const SpriteBuffer* GetFestivalFrame() const;

    bool EnsureBrandMark();
    const SpriteBuffer* BrandMark() const { return (_brand.width > 0) ? &_brand : nullptr; }

    static bool SavePbgraToPngFile(const std::wstring& path, const uint8_t* pbgra, int width, int height, int strideBytes);

private:
    bool EnsureWicFactory();
    bool DecodeResourcePng(UINT resId, SpriteBuffer& outFull);
    bool DecodeResourcePngSlice(UINT resId, int sliceIndex, int totalSlices, SpriteBuffer& outSlice);

    IWICImagingFactory* _wic = nullptr;
    std::wstring _loadedSkinKey;
    SpriteBuffer _petFrames[kPetFrameCount];
    std::wstring _loadedFestKey;
    SpriteBuffer _festFrame;
    std::wstring _loadedRigKey;
    SpriteBuffer _rigFrames[kPetRigFrameCount];
    RigArmPatch _rigArmPatches[2]; // 0 = left arm, 1 = right arm (~40 KB total retained for 2D skinned mesh)
    SpriteBuffer _brand;
};

} // namespace rime
