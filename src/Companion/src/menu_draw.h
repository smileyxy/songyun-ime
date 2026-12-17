#pragma once

#include "theme.h"
#include <windows.h>
#include <string>
#include <vector>

namespace rime {

struct ThemedMenuItemData {
    std::wstring text;
    bool isSeparator = false;
    bool isChecked = false;
    bool isBold = false;
    bool enabled = true;
    std::vector<std::pair<UINT, ThemedMenuItemData>> subItems;
};

class ThemedMenuHelper {
public:
    ~ThemedMenuHelper();

    HMENU Build(const ThemeColors& theme, UINT dpi, const std::vector<std::pair<UINT, ThemedMenuItemData>>& entries);
    void Destroy();

    bool HandleMeasureItem(MEASUREITEMSTRUCT* mis) const;
    bool HandleDrawItem(const DRAWITEMSTRUCT* dis) const;

private:
    bool PopulateMenu(HMENU menu, const std::vector<std::pair<UINT, ThemedMenuItemData>>& entries);

    ThemeColors _theme = LightTheme();
    UINT _dpi = 96;
    HFONT _regFont = nullptr;
    HFONT _boldFont = nullptr;
    HBRUSH _bgBrush = nullptr;
    std::vector<ThemedMenuItemData> _items;
};

} // namespace rime
