#pragma once

#include "pet_manifest_gen.h"
#include <windows.h>

namespace rime {

using FestivalInfo = FestivalSpec;

const FestivalInfo& GetFestivalInfo(PetFestival id);
PetFestival ResolveFestivalForDate(int year, int month, int day);
PetFestival ResolveTodayFestival();
bool RunFestivalCalendarSelfTest();

} // namespace rime
