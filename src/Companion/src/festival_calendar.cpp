#include "festival_calendar.h"

namespace rime {

namespace {

struct LunarYearEntry {
    int year;
    int cnyM, cnyD;
    int qmD;
    int duanM, duanD;
    int qixiM, qixiD;
    int midM, midD;
};

// Verified against .NET ChineseLunisolarCalendar (2025-2040)
const LunarYearEntry kLunarTable[] = {
    { 2025, 1, 29, 4, 5, 31, 8, 29, 10,  6 },
    { 2026, 2, 17, 5, 6, 19, 8, 19,  9, 25 },
    { 2027, 2,  6, 5, 6,  9, 8,  8,  9, 15 },
    { 2028, 1, 26, 4, 5, 28, 8, 26, 10,  3 },
    { 2029, 2, 13, 4, 6, 16, 8, 16,  9, 22 },
    { 2030, 2,  3, 5, 6,  5, 8,  5,  9, 12 },
    { 2031, 1, 23, 5, 6, 24, 8, 24, 10,  1 },
    { 2032, 2, 11, 4, 6, 12, 8, 12,  9, 19 },
    { 2033, 1, 31, 4, 6,  1, 8,  1,  9,  8 },
    { 2034, 2, 19, 5, 6, 20, 8, 20,  9, 27 },
    { 2035, 2,  8, 5, 6, 10, 8, 10,  9, 16 },
    { 2036, 1, 28, 4, 5, 30, 8, 28, 10,  4 },
    { 2037, 2, 15, 4, 6, 18, 8, 17,  9, 24 },
    { 2038, 2,  4, 5, 6,  7, 8,  7,  9, 13 },
    { 2039, 1, 24, 5, 5, 27, 8, 26, 10,  2 },
    { 2040, 2, 12, 4, 6, 14, 8, 14,  9, 20 }
};

int ToJdn(int y, int m, int d) {
    int a = (14 - m) / 12;
    int y2 = y + 4800 - a;
    int m2 = m + 12 * a - 3;
    return d + (153 * m2 + 2) / 5 + 365 * y2 + y2 / 4 - y2 / 100 + y2 / 400 - 32045;
}

const LunarYearEntry* FindLunarYear(int year) {
    for (const auto& e : kLunarTable) {
        if (e.year == year) return &e;
    }
    return nullptr;
}

int ComputeQingmingDay(int year, const LunarYearEntry* entry) {
    if (entry) return entry->qmD;
    if (year >= 2000 && year <= 2099) {
        int yy = year % 100;
        return static_cast<int>(yy * 0.2422 + 4.81) - (yy / 4);
    }
    return 5;
}

const FestivalInfo kNoneInfo = {
    PetFestival::None, L"none", L"日常", L"", L"✦", L"★",
    RGB(15, 122, 82), RGB(245, 158, 11)
};

const FestivalInfo kFestivalInfos[kPetFestivalCount] = {
    { PetFestival::Christmas,       L"christmas",  L"圣诞暖冬季", L"12/12–12/28",     L"❄", L"✦", RGB(214, 69, 69),  RGB(30, 122, 80) },
    { PetFestival::NewYear,         L"newyear",    L"元旦迎新季", L"12/29–01/04",     L"✦", L"★", RGB(224, 168, 46), RGB(45, 75, 142) },
    { PetFestival::SpringFestival,  L"spring",     L"春节大年季", L"除夕前5–正月十一", L"★", L"✦", RGB(217, 59, 43),  RGB(232, 168, 40) },
    { PetFestival::LanternFestival, L"lantern",    L"元宵灯会季", L"正月十二–正月十七", L"✦", L"●", RGB(232, 116, 72), RGB(242, 174, 48) },
    { PetFestival::Valentine,       L"valentine",  L"浪漫情人季", L"02/11–02/16",     L"♥", L"❀", RGB(217, 93, 122), RGB(232, 139, 160) },
    { PetFestival::Qingming,        L"qingming",   L"清明踏青季", L"清明前3–后3",     L"✿", L"✦", RGB(63, 146, 86),  RGB(140, 196, 98) },
    { PetFestival::MayDay,          L"mayday",     L"五一春游季", L"04/28–05/06",     L"✦", L"★", RGB(214, 154, 50), RGB(76, 158, 217) },
    { PetFestival::DragonBoat,      L"dragonboat", L"端午安康季", L"五月初一–初八",   L"✦", L"✿", RGB(47, 136, 80),  RGB(224, 162, 46) },
    { PetFestival::Qixi,            L"qixi",       L"七夕鹊桥季", L"七月初五–初十",   L"★", L"✦", RGB(136, 101, 199),RGB(239, 195, 70) },
    { PetFestival::MidAutumn,       L"midautumn",  L"中秋团圆季", L"八月十一–十九",   L"★", L"✿", RGB(216, 150, 43), RGB(230, 184, 75) },
    { PetFestival::NationalDay,     L"national",   L"国庆欢庆季", L"09/26–10/08",     L"★", L"✦", RGB(214, 56, 56),  RGB(234, 179, 43) },
    { PetFestival::Halloween,       L"halloween",  L"万圣奇幻夜", L"10/24–11/02",     L"★", L"◆", RGB(235, 120, 40), RGB(117, 72, 181) }
};

} // namespace

const FestivalInfo& GetFestivalInfo(PetFestival id) {
    int idx = static_cast<int>(id);
    if (idx < 0 || idx >= kPetFestivalCount) return kNoneInfo;
    return kFestivalInfos[idx];
}

PetFestival ResolveFestivalForDate(int year, int month, int day) {
    if (month < 1 || month > 12 || day < 1 || day > 31) return PetFestival::None;
    int jdn = ToJdn(year, month, day);
    const LunarYearEntry* lunar = FindLunarYear(year);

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
        { 2026,  2, 11, PetFestival::SpringFestival }, // CNY=02-17, cny-6
        { 2026,  2, 14, PetFestival::Valentine },      // 02/14 peak beats non-peak CNY window
        { 2026,  2, 27, PetFestival::SpringFestival }, // cny+10 = 正月十一
        { 2026,  2, 28, PetFestival::LanternFestival },// cny+11 = 正月十二
        { 2026,  3,  5, PetFestival::LanternFestival },// cny+16 = 正月十七
        { 2029,  2, 14, PetFestival::SpringFestival }, // CNY=02-13 peak beats Valentine 02-14
        { 2026,  4,  5, PetFestival::Qingming },
        { 2026,  5,  1, PetFestival::MayDay },
        { 2026,  6, 19, PetFestival::DragonBoat },
        { 2026,  8, 19, PetFestival::Qixi },
        { 2025, 10,  1, PetFestival::NationalDay },    // 10/01 exact peak beats MidAutumn (10/06)
        { 2025, 10,  6, PetFestival::MidAutumn },      // 10/06 peak beats NationalDay
        { 2026, 10, 31, PetFestival::Halloween },
        { 2045, 12, 20, PetFestival::Christmas },      // Out-of-table fallback still resolves solar holidays safely
        { 2045,  4,  5, PetFestival::Qingming }        // Formula fallback outside 2025-2040
    };
    for (const auto& c : cases) {
        if (ResolveFestivalForDate(c.y, c.m, c.d) != c.want) return false;
    }
    return true;
}

} // namespace rime
