#include "festival_calendar.h"

namespace rime {

namespace {

int ToJdn(int y, int m, int d) {
    int a = (14 - m) / 12;
    int y2 = y + 4800 - a;
    int m2 = m + 12 * a - 3;
    return d + (153 * m2 + 2) / 5 + 365 * y2 + y2 / 4 - y2 / 100 + y2 / 400 - 32045;
}

const LunarYearSpec* FindLunarYear(int year) {
    for (int i = 0; i < kPetLunarYearCount; ++i) {
        if (kLunarYearTable[i].year == year) return &kLunarYearTable[i];
    }
    return nullptr;
}

int ComputeQingmingDay(int year, const LunarYearSpec* entry) {
    if (entry) return entry->qmD;
    if (year >= 2000 && year <= 2099) {
        int yy = year % 100;
        return static_cast<int>(yy * 0.2422 + 4.81) - (yy / 4);
    }
    return 5;
}

const FestivalInfo kNoneInfo = {
    PetFestival::None, L"none", L"日常", L"", L"✦", L"★",
    RGB(15, 122, 82), RGB(245, 158, 11),
    PetColorSyncPolicy::None, PetColorSyncPolicy::None
};

} // namespace

const FestivalInfo& GetFestivalInfo(PetFestival id) {
    int idx = static_cast<int>(id);
    if (idx < 0 || idx >= kPetFestivalCount) return kNoneInfo;
    return kFestivalTable[idx];
}

PetFestival ResolveFestivalForDate(int year, int month, int day) {
    if (month < 1 || month > 12 || day < 1 || day > 31) return PetFestival::None;
    int jdn = ToJdn(year, month, day);
    const LunarYearSpec* lunar = FindLunarYear(year);

    int cnyJdn = lunar ? ToJdn(year, lunar->cnyM, lunar->cnyD) : -1;
    int qmJdn = ToJdn(year, 4, ComputeQingmingDay(year, lunar));
    int duanJdn = lunar ? ToJdn(year, lunar->duanM, lunar->duanD) : -1;
    int qixiJdn = lunar ? ToJdn(year, lunar->qixiM, lunar->qixiD) : -1;
    int midJdn = lunar ? ToJdn(year, lunar->midM, lunar->midD) : -1;

    // 1. Core exact peaks resolve overlaps first
    if (cnyJdn > 0 && jdn >= cnyJdn - 1 && jdn <= cnyJdn + 3) return PetFestival::SpringFestival;
    if (month == 10 && day == 1) return PetFestival::NationalDay;
    if (midJdn > 0 && jdn >= midJdn - 1 && jdn <= midJdn + 1) return PetFestival::MidAutumn;
    if (month == 2 && day == 14) return PetFestival::Valentine;

    // 2. Extended holiday windows (~115 days/year)
    if (cnyJdn > 0 && jdn >= cnyJdn - 6 && jdn <= cnyJdn + 10) return PetFestival::SpringFestival;
    if (cnyJdn > 0 && jdn >= cnyJdn + 11 && jdn <= cnyJdn + 16) return PetFestival::LanternFestival;
    if (midJdn > 0 && jdn >= midJdn - 4 && jdn <= midJdn + 4) return PetFestival::MidAutumn;
    if (jdn >= ToJdn(year, 9, 26) && jdn <= ToJdn(year, 10, 8)) return PetFestival::NationalDay;
    if (month == 12 && day >= 12 && day <= 28) return PetFestival::Christmas;
    if ((month == 12 && day >= 29) || (month == 1 && day <= 4)) return PetFestival::NewYear;
    if (duanJdn > 0 && jdn >= duanJdn - 4 && jdn <= duanJdn + 3) return PetFestival::DragonBoat;
    if (qixiJdn > 0 && jdn >= qixiJdn - 2 && jdn <= qixiJdn + 3) return PetFestival::Qixi;
    if (jdn >= qmJdn - 3 && jdn <= qmJdn + 3) return PetFestival::Qingming;
    if (jdn >= ToJdn(year, 4, 28) && jdn <= ToJdn(year, 5, 6)) return PetFestival::MayDay;
    if (month == 2 && day >= 11 && day <= 16) return PetFestival::Valentine;
    if (jdn >= ToJdn(year, 10, 24) && jdn <= ToJdn(year, 11, 2)) return PetFestival::Halloween;

    return PetFestival::None;
}

PetFestival ResolveTodayFestival() {
    SYSTEMTIME st{};
    GetLocalTime(&st);
    return ResolveFestivalForDate(st.wYear, st.wMonth, st.wDay);
}

bool RunFestivalCalendarSelfTest() {
    struct Case { int y, m, d; PetFestival want; };
    const Case cases[] = {
        { 2026, 12, 11, PetFestival::None },
        { 2026, 12, 16, PetFestival::Christmas },
        { 2026, 12, 28, PetFestival::Christmas },
        { 2026, 12, 29, PetFestival::NewYear },
        { 2027,  1,  4, PetFestival::NewYear },
        { 2026,  2, 11, PetFestival::SpringFestival },
        { 2026,  2, 14, PetFestival::Valentine },
        { 2026,  2, 27, PetFestival::SpringFestival },
        { 2026,  2, 28, PetFestival::LanternFestival },
        { 2026,  3,  5, PetFestival::LanternFestival },
        { 2029,  2, 14, PetFestival::SpringFestival },
        { 2026,  4,  5, PetFestival::Qingming },
        { 2026,  5,  1, PetFestival::MayDay },
        { 2026,  6, 19, PetFestival::DragonBoat },
        { 2026,  8, 19, PetFestival::Qixi },
        { 2025, 10,  1, PetFestival::NationalDay },
        { 2025, 10,  6, PetFestival::MidAutumn },
        { 2026, 10, 31, PetFestival::Halloween },
        { 2045, 12, 20, PetFestival::Christmas },
        { 2045,  4,  5, PetFestival::Qingming }
    };
    for (const auto& c : cases) {
        if (ResolveFestivalForDate(c.y, c.m, c.d) != c.want) return false;
    }
    return true;
}

} // namespace rime
