#pragma once

#include <windows.h>

namespace rime {

constexpr int kPetFestivalCount = 12;

enum class PetFestival : int {
    None = -1,
    Christmas = 0,
    NewYear = 1,
    SpringFestival = 2,
    LanternFestival = 3,
    Valentine = 4,
    Qingming = 5,
    MayDay = 6,
    DragonBoat = 7,
    Qixi = 8,
    MidAutumn = 9,
    NationalDay = 10,
    Halloween = 11
};

struct FestivalInfo {
    PetFestival id;
    const wchar_t* key;
    const wchar_t* name;
    const wchar_t* windowDesc;
    const wchar_t* particleA;
    const wchar_t* particleB;
    COLORREF colorA;
    COLORREF colorB;
};

const FestivalInfo& GetFestivalInfo(PetFestival id);
PetFestival ResolveFestivalForDate(int year, int month, int day);
PetFestival ResolveTodayFestival();
bool RunFestivalCalendarSelfTest();

} // namespace rime
