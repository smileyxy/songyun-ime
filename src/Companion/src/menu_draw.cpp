#include "menu_draw.h"
#include <algorithm>

namespace rime {

ThemedMenuHelper::~ThemedMenuHelper() {
    Destroy();
}

void ThemedMenuHelper::Destroy() {
    if (_regFont) { DeleteObject(_regFont); _regFont = nullptr; }
    if (_boldFont) { DeleteObject(_boldFont); _boldFont = nullptr; }
    if (_bgBrush) { DeleteObject(_bgBrush); _bgBrush = nullptr; }
    _items.clear();
}

bool ThemedMenuHelper::PopulateMenu(HMENU menu, const std::vector<std::pair<UINT, ThemedMenuItemData>>& entries) {
    if (!menu) return false;
    MENUINFO mi{};
    mi.cbSize = sizeof(mi);
    mi.fMask = MIM_BACKGROUND | MIM_STYLE;
    mi.dwStyle = MNS_NOCHECK;
    mi.hbrBack = _bgBrush;
    SetMenuInfo(menu, &mi);

    for (size_t i = 0; i < entries.size(); ++i) {
        size_t itemIndex = _items.size();
        _items.push_back(entries[i].second);
        const bool hasSub = !_items[itemIndex].subItems.empty();
        const bool isSep = _items[itemIndex].isSeparator;
        const bool enabled = _items[itemIndex].enabled;

        ULONG_PTR dataPtr = static_cast<ULONG_PTR>(itemIndex);
        UINT flags = MF_OWNERDRAW;
        if (isSep) {
            flags |= MF_SEPARATOR | MF_DISABLED;
            AppendMenuW(menu, flags, 0, reinterpret_cast<LPCWSTR>(dataPtr));
        } else if (hasSub) {
            HMENU sub = CreatePopupMenu();
            if (!sub) return false;
            std::vector<std::pair<UINT, ThemedMenuItemData>> children = _items[itemIndex].subItems;
            if (!PopulateMenu(sub, children)) {
                DestroyMenu(sub);
                return false;
            }
            flags |= MF_POPUP;
            if (!enabled) flags |= MF_GRAYED;
            AppendMenuW(menu, flags, reinterpret_cast<UINT_PTR>(sub), reinterpret_cast<LPCWSTR>(dataPtr));
        } else {
            if (!enabled) flags |= MF_GRAYED;
            AppendMenuW(menu, flags, entries[i].first, reinterpret_cast<LPCWSTR>(dataPtr));
        }
    }
    return true;
}

HMENU ThemedMenuHelper::Build(const ThemeColors& theme, UINT dpi, const std::vector<std::pair<UINT, ThemedMenuItemData>>& entries) {
    Destroy();
    _theme = theme;
    _dpi = (dpi >= 72) ? dpi : 96;
    float s = ScaleFromDpi(_dpi);

    LOGFONTW lf{};
    lf.lfHeight = -static_cast<LONG>(12.0f * s + 0.5f);
    lf.lfWeight = FW_NORMAL;
    lf.lfQuality = CLEARTYPE_QUALITY;
    wcscpy_s(lf.lfFaceName, L"Microsoft YaHei UI");
    _regFont = CreateFontIndirectW(&lf);
    lf.lfWeight = FW_BOLD;
    _boldFont = CreateFontIndirectW(&lf);

    HMENU menu = CreatePopupMenu();
    if (!menu) return nullptr;

    _bgBrush = CreateSolidBrush(_theme.surface);
    if (!PopulateMenu(menu, entries)) {
        DestroyMenu(menu);
        return nullptr;
    }
    return menu;
}

bool ThemedMenuHelper::HandleMeasureItem(MEASUREITEMSTRUCT* mis) const {
    if (!mis || mis->CtlType != ODT_MENU) return false;
    size_t idx = static_cast<size_t>(mis->itemData);
    if (idx >= _items.size()) return false;
    const ThemedMenuItemData& item = _items[idx];
    float s = ScaleFromDpi(_dpi);

    if (item.isSeparator) {
        mis->itemWidth = static_cast<UINT>(180.0f * s);
        mis->itemHeight = static_cast<UINT>(9.0f * s);
        return true;
    }

    HDC dc = GetDC(nullptr);
    HFONT oldF = static_cast<HFONT>(SelectObject(dc, item.isBold ? _boldFont : _regFont));
    RECT rc{ 0, 0, 800, 100 };
    DrawTextW(dc, item.text.c_str(), static_cast<int>(item.text.size()), &rc, DT_CALCRECT | DT_SINGLELINE | DT_NOPREFIX);
    SelectObject(dc, oldF);
    ReleaseDC(nullptr, dc);

    int extraRight = item.subItems.empty() ? 44 : 58;
    mis->itemWidth = static_cast<UINT>(rc.right - rc.left + static_cast<int>(extraRight * s));
    mis->itemHeight = static_cast<UINT>(28.0f * s);
    return true;
}

bool ThemedMenuHelper::HandleDrawItem(const DRAWITEMSTRUCT* dis) const {
    if (!dis || dis->CtlType != ODT_MENU) return false;
    size_t idx = static_cast<size_t>(dis->itemData);
    if (idx >= _items.size()) return false;
    const ThemedMenuItemData& item = _items[idx];
    HDC hdc = dis->hDC;
    RECT rc = dis->rcItem;
    float s = ScaleFromDpi(_dpi);

    if (_bgBrush) {
        FillRect(hdc, &rc, _bgBrush);
    } else {
        HBRUSH bgBr = CreateSolidBrush(_theme.surface);
        FillRect(hdc, &rc, bgBr);
        DeleteObject(bgBr);
    }

    if (item.isSeparator) {
        int midY = (rc.top + rc.bottom) / 2;
        HPEN pen = CreatePen(PS_SOLID, 1, _theme.hairline);
        HPEN oldP = static_cast<HPEN>(SelectObject(hdc, pen));
        MoveToEx(hdc, rc.left + static_cast<int>(8.0f * s), midY, nullptr);
        LineTo(hdc, rc.right - static_cast<int>(8.0f * s), midY);
        SelectObject(hdc, oldP);
        DeleteObject(pen);
        return true;
    }

    bool selected = (dis->itemState & ODS_SELECTED) != 0 && item.enabled;
    if (selected) {
        RECT hiRc = rc;
        InflateRect(&hiRc, -static_cast<int>(3.0f * s), -static_cast<int>(2.0f * s));
        HBRUSH hiBr = CreateSolidBrush(_theme.accentSoft);
        HPEN hiPen = CreatePen(PS_SOLID, 1, _theme.accent);
        HBRUSH oldB = static_cast<HBRUSH>(SelectObject(hdc, hiBr));
        HPEN oldP = static_cast<HPEN>(SelectObject(hdc, hiPen));
        RoundRect(hdc, hiRc.left, hiRc.top, hiRc.right, hiRc.bottom, static_cast<int>(6.0f * s), static_cast<int>(6.0f * s));
        SelectObject(hdc, oldP);
        SelectObject(hdc, oldB);
        DeleteObject(hiPen);
        DeleteObject(hiBr);
    }

    if (item.isChecked) {
        HPEN chkPen = CreatePen(PS_SOLID, std::max(1, static_cast<int>(1.8f * s + 0.5f)), selected ? _theme.accentInk : _theme.accent);
        HPEN oldP = static_cast<HPEN>(SelectObject(hdc, chkPen));
        int cx = rc.left + static_cast<int>(12.0f * s);
        int cy = (rc.top + rc.bottom) / 2;
        MoveToEx(hdc, cx - static_cast<int>(3.5f * s), cy, nullptr);
        LineTo(hdc, cx - static_cast<int>(1.0f * s), cy + static_cast<int>(3.0f * s));
        LineTo(hdc, cx + static_cast<int>(4.5f * s), cy - static_cast<int>(3.0f * s));
        SelectObject(hdc, oldP);
        DeleteObject(chkPen);
    }

    SetBkMode(hdc, TRANSPARENT);
    SetTextColor(hdc, !item.enabled ? _theme.muted : (selected ? _theme.accentInk : _theme.ink));
    HFONT oldF = static_cast<HFONT>(SelectObject(hdc, item.isBold ? _boldFont : _regFont));
    RECT tRc = rc;
    tRc.left += static_cast<int>(24.0f * s);
    tRc.right -= static_cast<int>((item.subItems.empty() ? 12.0f : 24.0f) * s);
    DrawTextW(hdc, item.text.c_str(), static_cast<int>(item.text.size()), &tRc, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);
    if (!item.subItems.empty()) {
        COLORREF arrCol = !item.enabled ? _theme.muted : (selected ? _theme.accentInk : _theme.muted);
        DWORD penW = static_cast<DWORD>(std::max(1, static_cast<int>(1.5f * s + 0.5f)));
        LOGBRUSH lb{ BS_SOLID, arrCol, 0 };
        HPEN arrPen = ExtCreatePen(PS_GEOMETRIC | PS_SOLID | PS_ENDCAP_ROUND | PS_JOIN_ROUND, penW, &lb, 0, nullptr);
        if (!arrPen) {
            arrPen = CreatePen(PS_SOLID, static_cast<int>(penW), arrCol);
        }
        HPEN oldP = static_cast<HPEN>(SelectObject(hdc, arrPen));
        int ax = rc.right - static_cast<int>(14.0f * s);
        int ay = (rc.top + rc.bottom) / 2;
        int ah = std::max(3, static_cast<int>(3.6f * s + 0.5f));
        int aw = std::max(2, static_cast<int>(3.0f * s + 0.5f));
        POINT pts[3] = {
            { ax - aw / 2, ay - ah },
            { ax + aw / 2, ay },
            { ax - aw / 2, ay + ah }
        };
        Polyline(hdc, pts, 3);
        SelectObject(hdc, oldP);
        DeleteObject(arrPen);
    }
    SelectObject(hdc, oldF);
    if (!item.subItems.empty()) {
        ExcludeClipRect(hdc, rc.left, rc.top, rc.right, rc.bottom);
    }
    return true;
}

} // namespace rime
