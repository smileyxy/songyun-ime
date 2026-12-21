using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal sealed partial class MainForm : Form
    {
        private void LayoutActivePage()
        {
            if (_inLayout || _pageViewport == null || _activePageIndex < 0 || _activePageIndex >= _pages.Count) return;
            _inLayout = true;
            Point savedScroll = new Point(-_pageViewport.AutoScrollPosition.X, -_pageViewport.AutoScrollPosition.Y);
            bool hasSavedScroll = (savedScroll.X != 0 || savedScroll.Y != 0);
            try
            {
                Panel page = _pages[_activePageIndex];
                float s = UiDraw.GetControlScale(this);
                int padX = (int)Math.Round(20f * s);
                int gap = (int)Math.Round(12f * s);

                if (hasSavedScroll)
                {
                    _pageViewport.AutoScrollPosition = Point.Empty;
                }

                for (int pass = 0; pass < 2; pass++)
                {
                    int pageW = Math.Max((int)Math.Round(420f * s), _pageViewport.ClientSize.Width);
                    int cardW = Math.Max((int)Math.Round(380f * s), pageW - padX * 2);
                    int curY = (int)Math.Round(72f * s);
                    if (page.Controls.Count >= 2 && page.Controls[0] is Label && page.Controls[1] is Label)
                    {
                        Label lblT = (Label)page.Controls[0];
                        Label lblS = (Label)page.Controls[1];
                        lblT.Location = new Point(padX, (int)Math.Round(14f * s));
                        lblT.Width = cardW;
                        lblT.Height = UiDraw.MeasureTextForControl(lblT, lblT.Text, lblT.Font, new Size(cardW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(3f * s);
                        lblS.Location = new Point(padX, lblT.Bottom + (int)Math.Round(3f * s));
                        lblS.Width = cardW;
                        lblS.Height = UiDraw.MeasureTextForControl(lblS, lblS.Text, lblS.Font, new Size(cardW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(2f * s);
                        curY = Math.Max(curY, lblS.Bottom + (int)Math.Round(10f * s));
                    }

                    if (_activePageIndex == 0) LayoutOverviewPage(cardW, padX, gap, s, ref curY);
                    else if (_activePageIndex == 1) LayoutPerfPage(cardW, padX, gap, s, ref curY);
                    else if (_activePageIndex == 2) LayoutStylePage(cardW, padX, gap, s, ref curY);
                    else if (_activePageIndex == 3) LayoutKeysPage(cardW, padX, gap, s, ref curY);
                    else if (_activePageIndex == 4) LayoutToolsPage(cardW, padX, gap, s, ref curY);
                    else if (_activePageIndex == 5) LayoutSyncPage(cardW, padX, gap, s, ref curY);
                    else if (_activePageIndex == 6) LayoutCompanionPage(cardW, padX, gap, s, ref curY);
                    else LayoutDiagPage(cardW, padX, gap, s, ref curY);

                    page.Location = new Point(0, 0);
                    page.Size = new Size(pageW, curY + (int)Math.Round(14f * s));
                    _pageViewport.PerformLayout();
                    if (_pageViewport.ClientSize.Width == pageW || pass == 1) break;
                }

                if (hasSavedScroll)
                {
                    int maxY = Math.Max(0, page.Height - _pageViewport.ClientSize.Height);
                    int maxX = Math.Max(0, page.Width - _pageViewport.ClientSize.Width);
                    int rx = Math.Max(0, Math.Min(savedScroll.X, maxX));
                    int ry = Math.Max(0, Math.Min(savedScroll.Y, maxY));
                    if (rx != 0 || ry != 0)
                    {
                        _pageViewport.AutoScrollPosition = new Point(rx, ry);
                    }
                }
            }
            finally
            {
                _inLayout = false;
            }
        }

        private static int MeasureMaxCaptionWidth(Control[] labels, int minW, int extraPad)
        {
            int maxW = minW;
            if (labels == null) return maxW;
            for (int i = 0; i < labels.Length; i++)
            {
                Control c = labels[i];
                if (c == null) continue;
                int w = UiDraw.MeasureTextForControl(c, c.Text ?? "", c.Font, new Size(400, 80), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + extraPad;
                if (w > maxW) maxW = w;
            }
            return maxW;
        }

        private void LayoutOverviewPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int colGap = (int)Math.Round(18f * s);
            int colW = Math.Max(100, (innerW - colGap) / 2);
            int headerH = ModernCard.GetHeaderHeight(s);

            // Card 1: Status
            _cardStatus.Location = new Point(padX, curY);
            _cardStatus.Width = cardW;
            int stRowY = headerH + (int)Math.Round(10f * s);
            int stLineH = Math.Max(
                (int)Math.Round(22f * s),
                Math.Max(
                    UiDraw.MeasureLineHeight(_lblWeaselVer, _lblWeaselVer.Font, 18),
                    UiDraw.MeasureLineHeight(_lblIceVer, _lblIceVer.Font, 18)));
            int stRowGap = (int)Math.Round(4f * s);
            int col2X = inPad + colW + colGap;
            int col2W = Math.Max(100, innerW - colW - colGap);

            _lblWeaselVer.Bounds = new Rectangle(inPad, stRowY, colW, stLineH);
            _lblIceVer.Bounds = new Rectangle(col2X, stRowY, col2W, stLineH);
            int stRow2Y = stRowY + stLineH + stRowGap;
            _lblGramVer.Bounds = new Rectangle(inPad, stRow2Y, colW, stLineH);
            _lblLastUpdate.Bounds = new Rectangle(col2X, stRow2Y, col2W, stLineH);

            int pathsY = Math.Max(_lblGramVer.Bottom, _lblLastUpdate.Bottom) + (int)Math.Round(16f * s);
            int pathsH = UiDraw.MeasureWrappedHeight(_lblPaths, _lblPaths.Text, _lblPaths.Font, innerW, (int)Math.Round(38f * s));
            _lblPaths.Bounds = new Rectangle(inPad, pathsY, innerW, pathsH);
            _cardStatus.Height = _lblPaths.Bottom + (int)Math.Round(12f * s);
            curY = _cardStatus.Bottom + gap;

            // Card 2: Update
            _cardUpdate.Location = new Point(padX, curY);
            _cardUpdate.Width = cardW;
            int hdrBtnY, hdrBtnH;
            ModernCard.ComputeHeaderControlLayout(headerH, (int)Math.Round(25f * s), out hdrBtnY, out hdrBtnH);

            Size chkSz = UiDraw.MeasureTextForControl(_btnCheckUpdate, _btnCheckUpdate.Text ?? "", _btnCheckUpdate.Font, new Size(400, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int chkW = Math.Max((int)Math.Round(76f * s), chkSz.Width + (int)Math.Round(22f * s));
            _btnCheckUpdate.Bounds = new Rectangle(cardW - inPad - chkW, hdrBtnY, chkW, hdrBtnH);
            int rightBound = _btnCheckUpdate.Left;

            if (_btnUpgradeWeasel != null && _btnUpgradeWeasel.Visible)
            {
                ModernButtonVariant wantWeaselVar = (_btnUpgradeSuite != null && _btnUpgradeSuite.Visible)
                    ? ModernButtonVariant.Secondary
                    : ModernButtonVariant.Primary;
                if (_btnUpgradeWeasel.Variant != wantWeaselVar)
                {
                    _btnUpgradeWeasel.Variant = wantWeaselVar;
                    _btnUpgradeWeasel.ApplyTheme(_palette);
                }
                Size upgSz = UiDraw.MeasureTextForControl(_btnUpgradeWeasel, _btnUpgradeWeasel.Text ?? "", _btnUpgradeWeasel.Font, new Size(400, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int upgW = Math.Max((int)Math.Round(84f * s), upgSz.Width + (int)Math.Round(22f * s));
                int upgX = rightBound - (int)Math.Round(8f * s) - upgW;
                _btnUpgradeWeasel.Bounds = new Rectangle(upgX, hdrBtnY, upgW, hdrBtnH);
                rightBound = upgX;
            }

            if (_btnUpgradeSuite != null && _btnUpgradeSuite.Visible)
            {
                Size suiteSz = UiDraw.MeasureTextForControl(_btnUpgradeSuite, _btnUpgradeSuite.Text ?? "", _btnUpgradeSuite.Font, new Size(400, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int suiteW = Math.Max((int)Math.Round(88f * s), suiteSz.Width + (int)Math.Round(22f * s));
                int suiteX = rightBound - (int)Math.Round(8f * s) - suiteW;
                _btnUpgradeSuite.Bounds = new Rectangle(suiteX, hdrBtnY, suiteW, hdrBtnH);
                rightBound = suiteX;
            }

            if (_pnlUpdateStatusPill != null)
            {
                using (var hdrTitleFont = new Font(_cardUpdate.Font.FontFamily, _cardUpdate.Font.Size * 0.92f, FontStyle.Bold))
                {
                    Size hdrTitleSz = UiDraw.MeasureTextForControl(_cardUpdate, _cardUpdate.HeaderTitle ?? "", hdrTitleFont, new Size(600, headerH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int pillLeft = inPad + hdrTitleSz.Width + (int)Math.Round(10f * s);
                    int availPillW = rightBound - (int)Math.Round(10f * s) - pillLeft;
                    Font pillFnt = GetUpdatePillFont(_cardUpdate.Font);
                    Size pillTxtSz = UiDraw.MeasureTextForControl(_pnlUpdateStatusPill, _updateStatusText ?? "", pillFnt, new Size(400, headerH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int wantPillW = pillTxtSz.Width + (int)Math.Round(26f * s);
                    int pillW = Math.Min(Math.Max(0, availPillW), wantPillW);
                    int pillY, pillH;
                    ModernCard.ComputeHeaderControlLayout(headerH, (int)Math.Round(21f * s), out pillY, out pillH);
                    bool showPill = pillW >= (int)Math.Round(44f * s);
                    _pnlUpdateStatusPill.Visible = showPill;
                    if (showPill)
                    {
                        _pnlUpdateStatusPill.Bounds = new Rectangle(pillLeft, pillY, pillW, pillH);
                        _pnlUpdateStatusPill.Invalidate();
                    }
                }
            }

            int yUpd = headerH + (int)Math.Round(11f * s);
            int uTitleH = UiDraw.MeasureLineHeight(_lblWeeklyTitle, _lblWeeklyTitle.Font, (int)Math.Round(19f * s));
            int uSubH = UiDraw.MeasureLineHeight(_lblWeeklySub, _lblWeeklySub.Font, (int)Math.Round(17f * s));
            int uRowGap = (int)Math.Round(9f * s);
            int uTogW = (int)Math.Round(40f * s);
            int uTogH = (int)Math.Round(22f * s);

            int uTxt1W = Math.Max(140, innerW - uTogW - (int)Math.Round(14f * s));
            _lblWeeklyTitle.Bounds = new Rectangle(inPad, yUpd, uTxt1W, uTitleH);
            _lblWeeklySub.Bounds = new Rectangle(inPad, yUpd + uTitleH + (int)Math.Round(2f * s), uTxt1W, uSubH);
            _chkWeeklyAutoUpdate.Bounds = new Rectangle(cardW - inPad - uTogW, yUpd + Math.Max(0, (uTitleH + uSubH + (int)Math.Round(2f * s) - uTogH) / 2), uTogW, uTogH);
            yUpd = _lblWeeklySub.Bottom;

            if (_cmbUpdateFreq != null && _cmbUpdateFreq.Visible)
            {
                yUpd += (int)Math.Round(7f * s);
                int schedH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_cmbUpdateFreq, _cmbUpdateFreq.Font, 22) + (int)Math.Round(8f * s));
                int ctlGap = (int)Math.Round(8f * s);
                int sx = inPad;

                if (_lblUpdateSchedCap != null && _lblUpdateSchedCap.Visible)
                {
                    int capW = UiDraw.MeasureTextForControl(_lblUpdateSchedCap, _lblUpdateSchedCap.Text ?? "", _lblUpdateSchedCap.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(8f * s);
                    _lblUpdateSchedCap.Bounds = new Rectangle(sx, yUpd, capW, schedH);
                    sx = _lblUpdateSchedCap.Right + (int)Math.Round(2f * s);
                }

                int freqW = Math.Max((int)Math.Round(84f * s), UiDraw.MeasureTextForControl(_cmbUpdateFreq, "每月", _cmbUpdateFreq.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
                _cmbUpdateFreq.Bounds = new Rectangle(sx, yUpd, freqW, schedH);
                sx = _cmbUpdateFreq.Right + ctlGap;

                if (_cmbUpdateDay != null && _cmbUpdateDay.Visible)
                {
                    bool isMon = (_cmbUpdateFreq.SelectedIndex == 2);
                    int dayW = isMon
                        ? Math.Max((int)Math.Round(108f * s), UiDraw.MeasureTextForControl(_cmbUpdateDay, "每月 28 日", _cmbUpdateDay.Font, new Size(240, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s))
                        : Math.Max((int)Math.Round(82f * s), UiDraw.MeasureTextForControl(_cmbUpdateDay, "周三", _cmbUpdateDay.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
                    _cmbUpdateDay.Bounds = new Rectangle(sx, yUpd, dayW, schedH);
                    sx = _cmbUpdateDay.Right + ctlGap;
                }

                int timeW = (int)Math.Round(92f * s);
                if (_dtpUpdateTime != null)
                {
                    _dtpUpdateTime.Bounds = new Rectangle(sx, yUpd, timeW, schedH);
                }

                if (_btnApplyUpdateSched != null)
                {
                    int applyW = Math.Max((int)Math.Round(86f * s), UiDraw.MeasureTextForControl(_btnApplyUpdateSched, "应用计划", _btnApplyUpdateSched.Font, new Size(240, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(24f * s));
                    _btnApplyUpdateSched.Bounds = new Rectangle(cardW - inPad - applyW, yUpd, applyW, schedH);
                }
                yUpd += schedH;

                if (_chkAutoUpdateDicts != null && _chkAutoUpdateDicts.Visible && _lblAutoUpdateDicts != null &&
                    _chkAutoUpdateSuite != null && _lblAutoUpdateSuite != null)
                {
                    yUpd += (int)Math.Round(7f * s);
                    int subTogW = (int)Math.Round(34f * s);
                    int subTogH = (int)Math.Round(19f * s);
                    int subRowH = Math.Max(subTogH + (int)Math.Round(2f * s), UiDraw.MeasureLineHeight(_lblAutoUpdateDicts, _lblAutoUpdateDicts.Font, 18) + (int)Math.Round(2f * s));
                    int subGap = (int)Math.Round(6f * s);
                    int itemGap = (int)Math.Round(22f * s);
                    int lblDW = UiDraw.MeasureTextForControl(_lblAutoUpdateDicts, _lblAutoUpdateDicts.Text ?? "", _lblAutoUpdateDicts.Font, new Size(400, subRowH), TextFormatFlags.SingleLine).Width + (int)Math.Round(16f * s);
                    int lblSW = UiDraw.MeasureTextForControl(_lblAutoUpdateSuite, _lblAutoUpdateSuite.Text ?? "", _lblAutoUpdateSuite.Font, new Size(440, subRowH), TextFormatFlags.SingleLine).Width + (int)Math.Round(16f * s);
                    int pairTotalW = subTogW + subGap + lblDW + itemGap + subTogW + subGap + lblSW;

                    if (pairTotalW <= innerW)
                    {
                        int x1 = inPad;
                        _chkAutoUpdateDicts.Bounds = new Rectangle(x1, yUpd + (subRowH - subTogH) / 2, subTogW, subTogH);
                        _lblAutoUpdateDicts.Bounds = new Rectangle(_chkAutoUpdateDicts.Right + subGap, yUpd, lblDW, subRowH);
                        int x2 = _lblAutoUpdateDicts.Right + itemGap;
                        _chkAutoUpdateSuite.Bounds = new Rectangle(x2, yUpd + (subRowH - subTogH) / 2, subTogW, subTogH);
                        _lblAutoUpdateSuite.Bounds = new Rectangle(_chkAutoUpdateSuite.Right + subGap, yUpd, Math.Min(lblSW, Math.Max(60, cardW - inPad - (_chkAutoUpdateSuite.Right + subGap))), subRowH);
                        yUpd += subRowH;
                    }
                    else
                    {
                        int x1 = inPad;
                        _chkAutoUpdateDicts.Bounds = new Rectangle(x1, yUpd + (subRowH - subTogH) / 2, subTogW, subTogH);
                        _lblAutoUpdateDicts.Bounds = new Rectangle(_chkAutoUpdateDicts.Right + subGap, yUpd, Math.Max(80, cardW - inPad - (_chkAutoUpdateDicts.Right + subGap)), subRowH);
                        yUpd += subRowH + (int)Math.Round(4f * s);
                        _chkAutoUpdateSuite.Bounds = new Rectangle(x1, yUpd + (subRowH - subTogH) / 2, subTogW, subTogH);
                        _lblAutoUpdateSuite.Bounds = new Rectangle(_chkAutoUpdateSuite.Right + subGap, yUpd, Math.Max(80, cardW - inPad - (_chkAutoUpdateSuite.Right + subGap)), subRowH);
                        yUpd += subRowH;
                    }
                }
            }

            yUpd += uRowGap;
            _updateDiv1.Bounds = new Rectangle(inPad, yUpd, innerW, 1);
            yUpd += (int)Math.Round(8f * s);

            int maxSegTxtW = 0;
            if (_segMirrorMode != null && _segMirrorMode.Items != null)
            {
                using (var segBold = new Font(_segMirrorMode.Font, FontStyle.Bold))
                {
                    for (int si = 0; si < _segMirrorMode.Items.Length; si++)
                    {
                        Size sSz = UiDraw.MeasureTextForControl(_segMirrorMode, _segMirrorMode.Items[si] ?? "", segBold, new Size(400, 60), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        if (sSz.Width > maxSegTxtW) maxSegTxtW = sSz.Width;
                    }
                }
            }
            int segW = Math.Min(innerW / 2, Math.Max((int)Math.Round(228f * s), (maxSegTxtW + (int)Math.Round(22f * s)) * 3 + (int)Math.Round(8f * s)));
            int segH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_segMirrorMode, _segMirrorMode.Font, 24) + (int)Math.Round(8f * s));
            int uTxt2W = Math.Max(120, innerW - segW - (int)Math.Round(14f * s));
            _lblMirrorTitle.Bounds = new Rectangle(inPad, yUpd, uTxt2W, uTitleH);
            _lblMirrorSub.Bounds = new Rectangle(inPad, yUpd + uTitleH + (int)Math.Round(2f * s), uTxt2W, uSubH);
            _segMirrorMode.Bounds = new Rectangle(cardW - inPad - segW, yUpd + Math.Max(0, (uTitleH + uSubH + (int)Math.Round(2f * s) - segH) / 2), segW, segH);
            yUpd = _lblMirrorSub.Bottom;

            if (_txtCustomMirror != null && _txtCustomMirror.Visible)
            {
                yUpd += (int)Math.Round(8f * s);
                int boxH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_txtCustomMirror, _txtCustomMirror.Font, 22) + (int)Math.Round(10f * s));
                Size cSz = UiDraw.MeasureTextForControl(_lblCustomMirror, _lblCustomMirror.Text ?? "", _lblCustomMirror.Font, new Size(400, boxH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int lblCW = cSz.Width + (int)Math.Round(8f * s);
                _lblCustomMirror.Bounds = new Rectangle(inPad, yUpd, lblCW, boxH);
                int inpX = _lblCustomMirror.Right + (int)Math.Round(6f * s);
                _txtCustomMirror.Bounds = new Rectangle(inpX, yUpd, Math.Max(120, cardW - inPad - inpX), boxH);
                yUpd = _txtCustomMirror.Bottom;
            }

            _cardUpdate.Height = yUpd + (int)Math.Round(11f * s);
            curY = _cardUpdate.Bottom + gap;

            // Card 3: Quick actions
            _cardOverviewOps.Location = new Point(padX, curY);
            _cardOverviewOps.Width = cardW;
            int btnGap = (int)Math.Round(10f * s);
            int opBtnW = Math.Max(80, (innerW - btnGap * 3) / 4);
            int opBtnY = headerH + (int)Math.Round(14f * s);
            int opBtnH = Math.Max((int)Math.Round(34f * s), UiDraw.MeasureLineHeight(_btnOverviewSync, _btnOverviewSync.Font, 28) + (int)Math.Round(10f * s));
            ModernButton[] ops = new ModernButton[] { _btnOverviewSync, _btnPhrase, _btnOverviewRestart, _btnBackupConfig };
            for (int i = 0; i < ops.Length; i++)
            {
                int bx = inPad + i * (opBtnW + btnGap);
                int bw = (i == ops.Length - 1) ? (cardW - inPad - bx) : opBtnW;
                ops[i].Bounds = new Rectangle(bx, opBtnY, bw, opBtnH);
            }
            _cardOverviewOps.Height = opBtnY + opBtnH + (int)Math.Round(14f * s);
            curY = _cardOverviewOps.Bottom + gap;
        }

        private void LayoutPerfPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int gridGap = (int)Math.Round(12f * s);
            int tileW = Math.Max(140, (innerW - gridGap) / 2);
            int pHdrH = ModernCard.GetHeaderHeight(s);

            // Card 1: 2x2 preset cards
            _cardPerfPresets.Location = new Point(padX, curY);
            _cardPerfPresets.Width = cardW;
            int tileTop = pHdrH + (int)Math.Round(12f * s);
            int tileH = (int)Math.Round(66f * s);
            for (int i = 0; i < 4; i++)
            {
                if (_presetCards[i] != null)
                {
                    int prefW = (i % 2 == 1) ? (cardW - inPad - (inPad + tileW + gridGap)) : tileW;
                    int ph = _presetCards[i].MeasurePreferredHeight(prefW, s);
                    if (ph > tileH) tileH = ph;
                }
            }
            int rowGapP = (int)Math.Round(8f * s);
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                int x = inPad + col * (tileW + gridGap);
                int w = (col == 1) ? (cardW - inPad - x) : tileW;
                int y = tileTop + row * (tileH + rowGapP);
                _presetCards[i].Bounds = new Rectangle(x, y, w, tileH);
            }
            int descTop = tileTop + 2 * tileH + rowGapP + (int)Math.Round(10f * s);
            int descH = UiDraw.MeasureWrappedHeight(_lblPresetDesc, _lblPresetDesc.Text, _lblPresetDesc.Font, innerW, (int)Math.Round(34f * s));
            _lblPresetDesc.Bounds = new Rectangle(inPad, descTop, innerW, descH);
            _cardPerfPresets.Height = _lblPresetDesc.Bottom + (int)Math.Round(12f * s);
            curY = _cardPerfPresets.Bottom + gap;

            // Card 1b: Grammar model
            if (_cardPerfGrammar != null)
            {
                _cardPerfGrammar.Location = new Point(padX, curY);
                _cardPerfGrammar.Width = cardW;
                int gBtnY, gBtnH;
                ModernCard.ComputeHeaderControlLayout(pHdrH, (int)Math.Round(25f * s), out gBtnY, out gBtnH);
                if (_btnGrammarInstall != null)
                {
                    int iw = Math.Max((int)Math.Round(168f * s), UiDraw.MeasureTextForControl(_btnGrammarInstall, _btnGrammarInstall.Text ?? "", _btnGrammarInstall.Font, new Size(360, gBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
                    _btnGrammarInstall.Bounds = new Rectangle(cardW - inPad - iw, gBtnY, iw, gBtnH);
                }
                if (_btnGrammarRemove != null)
                {
                    int rw = Math.Max((int)Math.Round(126f * s), UiDraw.MeasureTextForControl(_btnGrammarRemove, _btnGrammarRemove.Text ?? "", _btnGrammarRemove.Font, new Size(360, gBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
                    _btnGrammarRemove.Bounds = new Rectangle(cardW - inPad - rw, gBtnY, rw, gBtnH);
                }
                int gTop = pHdrH + (int)Math.Round(10f * s);
                int gTogW = (int)Math.Round(40f * s);
                int gTogH = (int)Math.Round(22f * s);
                int gTitleH = _lblGramCardTitle != null ? UiDraw.MeasureLineHeight(_lblGramCardTitle, _lblGramCardTitle.Font, (int)Math.Round(20f * s)) : (int)Math.Round(20f * s);
                int gSubH = _lblGramCardSub != null ? UiDraw.MeasureLineHeight(_lblGramCardSub, _lblGramCardSub.Font, (int)Math.Round(18f * s)) : (int)Math.Round(18f * s);
                int gTxtW = Math.Max(120, innerW - gTogW - (int)Math.Round(14f * s));
                if (_lblGramCardTitle != null) _lblGramCardTitle.Bounds = new Rectangle(inPad, gTop, gTxtW, gTitleH);
                if (_lblGramCardSub != null) _lblGramCardSub.Bounds = new Rectangle(inPad, gTop + gTitleH + (int)Math.Round(2f * s), gTxtW, gSubH);
                if (_chkGrammarEnabled != null) _chkGrammarEnabled.Bounds = new Rectangle(cardW - inPad - gTogW, gTop + Math.Max(0, (gTitleH + gSubH + (int)Math.Round(2f * s) - gTogH) / 2), gTogW, gTogH);
                _cardPerfGrammar.Height = (_lblGramCardSub != null ? _lblGramCardSub.Bottom : (gTop + gTitleH + gSubH)) + (int)Math.Round(10f * s);
                curY = _cardPerfGrammar.Bottom + gap;
            }

            // Card 2: Collapsible advanced tuning drawer
            _cardPerfAdv.Location = new Point(padX, curY);
            _cardPerfAdv.Width = cardW;
            if (_btnTogglePerfAdv != null)
            {
                int advBtnY, advBtnH;
                ModernCard.ComputeHeaderControlLayout(pHdrH, (int)Math.Round(25f * s), out advBtnY, out advBtnH);
                int advBtnW = Math.Max((int)Math.Round(124f * s), UiDraw.MeasureTextForControl(_btnTogglePerfAdv, _btnTogglePerfAdv.Text ?? "", _btnTogglePerfAdv.Font, new Size(300, advBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
                _btnTogglePerfAdv.Bounds = new Rectangle(cardW - inPad - advBtnW, advBtnY, advBtnW, advBtnH);
            }
            int advTop = pHdrH + (int)Math.Round(12f * s);
            if (!_advPerfExpanded)
            {
                if (_lblPerfAdvCollapsed != null)
                {
                    _lblPerfAdvCollapsed.Visible = true;
                    int colH = UiDraw.MeasureWrappedHeight(_lblPerfAdvCollapsed, _lblPerfAdvCollapsed.Text, _lblPerfAdvCollapsed.Font, innerW, (int)Math.Round(22f * s));
                    _lblPerfAdvCollapsed.Bounds = new Rectangle(inPad, advTop, innerW, colH);
                    _cardPerfAdv.Height = _lblPerfAdvCollapsed.Bottom + (int)Math.Round(12f * s);
                }
                else
                {
                    _cardPerfAdv.Height = advTop + (int)Math.Round(34f * s);
                }
                if (_pnlPerfAdvBody != null) _pnlPerfAdvBody.Visible = false;
            }
            else
            {
                if (_lblPerfAdvCollapsed != null) _lblPerfAdvCollapsed.Visible = false;
                if (_pnlPerfAdvBody != null)
                {
                    _pnlPerfAdvBody.Visible = true;
                    _pnlPerfAdvBody.Location = new Point(inPad, advTop);
                    int bodyH = LayoutPerfAdvBody(innerW, s);
                    _pnlPerfAdvBody.Size = new Size(innerW, bodyH);
                    _cardPerfAdv.Height = _pnlPerfAdvBody.Top + bodyH + inPad;
                }
            }
            curY = _cardPerfAdv.Bottom + gap;
        }

        private int LayoutPerfAdvBody(int innerW, float s)
        {
            int capW = MeasureMaxCaptionWidth(new Control[] { _lblPipelineCaption, _lblDictScaleCaption }, (int)Math.Round(86f * s), (int)Math.Round(6f * s));
            int capGap = (int)Math.Round(6f * s);
            int segH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_segEnginePipeline, _segEnginePipeline.Font, 24) + (int)Math.Round(8f * s));
            int rowGap = (int)Math.Round(8f * s);
            int y = 0;

            _lblPipelineCaption.Bounds = new Rectangle(0, y, capW, segH);
            _segEnginePipeline.Bounds = new Rectangle(capW + capGap, y, Math.Max(160, innerW - capW - capGap), segH);
            y += segH + rowGap;

            _lblDictScaleCaption.Bounds = new Rectangle(0, y, capW, segH);
            _segDictScale.Bounds = new Rectangle(capW + capGap, y, Math.Max(160, innerW - capW - capGap), segH);
            y += segH + (int)Math.Round(10f * s);

            _perfDiv1.Bounds = new Rectangle(0, y, innerW, 1);
            y += (int)Math.Round(10f * s);

            LayoutDualLineRow(_lblRadicalTitle, _lblRadicalSub, _chkRadicalLookup, innerW, s, ref y);
            LayoutDualLineRow(_lblTradTitle, _lblTradSub, _chkTraditionalize, innerW, s, ref y);
            LayoutDualLineRow(_lblSuperAbbrevTitle, _lblSuperAbbrevSub, _chkSuperAbbrev, innerW, s, ref y);
            LayoutDualLineRow(_lblWordCompTitle, _lblWordCompSub, _chkWordCompletion, innerW, s, ref y);
            LayoutDualLineRow(_lblTypoTolTitle, _lblTypoTolSub, _chkTypoTolerance, innerW, s, ref y);

            _perfDiv2.Bounds = new Rectangle(0, y + (int)Math.Round(4f * s), innerW, 1);
            y += (int)Math.Round(14f * s);

            LayoutDualLineRow(_lblContextualTitle, _lblContextualSub, _chkContextual, innerW, s, ref y);

            int sldCapW = MeasureMaxCaptionWidth(new Control[] { _lblCollocCaption, _lblHomoPCaption, _lblHomoGCaption }, (int)Math.Round(176f * s), (int)Math.Round(8f * s));
            int sldH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_lblCollocCaption, _lblCollocCaption.Font, 22) + (int)Math.Round(6f * s));
            int sldW = Math.Max(140, innerW - sldCapW - capGap);
            LayoutSliderRow(_lblCollocCaption, _sldCollocMax, sldCapW, sldW, capGap, sldH, s, ref y);
            LayoutSliderRow(_lblHomoPCaption, _sldMaxHomophones, sldCapW, sldW, capGap, sldH, s, ref y);
            LayoutSliderRow(_lblHomoGCaption, _sldMaxHomographs, sldCapW, sldW, capGap, sldH, s, ref y);

            _perfDiv3.Bounds = new Rectangle(0, y + (int)Math.Round(4f * s), innerW, 1);
            y += (int)Math.Round(14f * s);

            int diskH = UiDraw.MeasureWrappedHeight(_lblDiskHint, _lblDiskHint.Text, _lblDiskHint.Font, innerW, (int)Math.Round(22f * s));
            _lblDiskHint.Bounds = new Rectangle(0, y, innerW, diskH);
            y += diskH + (int)Math.Round(8f * s);

            LayoutDualLineRow(_lblWarmupTitle, _lblWarmupSub, _chkWarmupCache, innerW, s, ref y);
            LayoutDualLineRow(_lblHighPrioTitle, _lblHighPrioSub, _chkHighPriority, innerW, s, ref y);
            LayoutDualLineRow(_lblSlimFontTitle, _lblSlimFontSub, _chkSlimFontChain, innerW, s, ref y);

            y += (int)Math.Round(6f * s);
            int btnH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_btnWarmupNow, _btnWarmupNow.Font, 24) + (int)Math.Round(10f * s));
            int btnW = Math.Max((int)Math.Round(146f * s), UiDraw.MeasureTextForControl(_btnWarmupNow, _btnWarmupNow.Text ?? "", _btnWarmupNow.Font, new Size(360, btnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(24f * s));
            _btnWarmupNow.Bounds = new Rectangle(0, y, btnW, btnH);
            int hintX = btnW + (int)Math.Round(12f * s);
            int hintW = Math.Max(60, innerW - hintX);
            int hintH = UiDraw.MeasureLineHeight(_lblWarmupBtnHint, _lblWarmupBtnHint.Font, (int)Math.Round(22f * s));
            _lblWarmupBtnHint.Bounds = new Rectangle(hintX, y + Math.Max(0, (btnH - hintH) / 2), hintW, hintH);
            return y + btnH + (int)Math.Round(4f * s);
        }

        private static void LayoutDualLineRow(Label lblTitle, Label lblSub, ModernToggle toggle, int innerW, float s, ref int y)
        {
            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int titleH = UiDraw.MeasureLineHeight(lblTitle, lblTitle.Font, (int)Math.Round(20f * s));
            int subH = UiDraw.MeasureLineHeight(lblSub, lblSub.Font, (int)Math.Round(18f * s));
            int textW = Math.Max(100, innerW - togW - (int)Math.Round(14f * s));

            lblTitle.Bounds = new Rectangle(0, y, textW, titleH);
            lblSub.Bounds = new Rectangle(0, y + titleH + (int)Math.Round(1f * s), textW, subH);
            toggle.Bounds = new Rectangle(innerW - togW - 2, y + Math.Max(0, (titleH + subH + (int)Math.Round(1f * s) - togH) / 2), togW, togH);
            y += titleH + subH + (int)Math.Round(11f * s);
        }

        private static void LayoutSliderRow(Label caption, ModernSlider slider, int capW, int sliderW, int gap, int h, float s, ref int y)
        {
            caption.Bounds = new Rectangle(0, y, capW, h);
            slider.Bounds = new Rectangle(capW + gap, y, sliderW, h);
            y += h + (int)Math.Round(6f * s);
        }

        private void LayoutStylePage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int styleGap = (int)Math.Round(10f * s);
            _candidatePreview.Location = new Point(padX, curY);
            _candidatePreview.Width = cardW;
            _candidatePreview.Height = (int)Math.Round(144f * s);
            curY = _candidatePreview.Bottom + styleGap;

            _cardStyleSkins.Location = new Point(padX, curY);
            _cardStyleSkins.Width = cardW;
            int chipPadX = (int)Math.Round(10f * s);
            int chipPadY = (int)Math.Round(8f * s);
            int chipGap = (int)Math.Round(4f * s);
            int chipH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_cardStyleSkins, Font, 22) + (int)Math.Round(6f * s));
            int cx = chipPadX;
            int cy = chipPadY;
            if (_skinChips != null)
            {
                for (int i = 0; i < _skinChips.Length; i++)
                {
                    int cw = _skinChips[i].MeasurePreferredWidth(Font, s);
                    if (i > 0 && cx + cw > cardW - chipPadX)
                    {
                        cx = chipPadX;
                        cy += chipH + chipGap;
                    }
                    _skinChips[i].Bounds = new Rectangle(cx, cy, cw, chipH);
                    cx += cw + chipGap;
                }
            }
            _cardStyleSkins.Height = cy + chipH + chipPadY;
            curY = _cardStyleSkins.Bottom + styleGap;

            _cardStyleVisual.Location = new Point(padX, curY);
            _cardStyleVisual.Width = cardW;

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int y = Math.Max((int)Math.Round(42f * s), ModernCard.GetHeaderHeight(s) + (int)Math.Round(8f * s));

            int segGap = (int)Math.Round(6f * s);
            int colGap = (int)Math.Round(20f * s);
            int lineH = UiDraw.MeasureLineHeight(_cardStyleVisual, Font, 18);
            int segH = Math.Max((int)Math.Round(28f * s), lineH + (int)Math.Round(6f * s));
            int sldH = Math.Max((int)Math.Round(26f * s), lineH + (int)Math.Round(4f * s));
            int capH = Math.Max((int)Math.Round(24f * s), lineH);

            Control[] styleCaps = new Control[]
            {
                _lblLabelFmt, _lblHoverType, _lblOrient, _lblPageSz,
                _lblFontCaption, _lblCornerCaption, _lblShadowCaption, _lblPaddingCaption
            };
            int capW = MeasureMaxCaptionWidth(styleCaps, (int)Math.Round(38f * s), (int)Math.Round(6f * s));

            int halfW = Math.Max(160, (innerW - colGap) / 2);
            int col1X = inPad;
            int ctl1X = col1X + capW + segGap;
            int ctl1W = Math.Max(110, halfW - capW - segGap);
            int col2X = inPad + halfW + colGap;
            int ctl2X = col2X + capW + segGap;
            int ctl2W = Math.Max(110, cardW - inPad - ctl2X);

            // Row 1: 序号 | 悬停
            _lblLabelFmt.Bounds = new Rectangle(col1X, y + (segH - capH) / 2, capW, capH);
            _segLabelFmt.Bounds = new Rectangle(ctl1X, y, ctl1W, segH);

            _lblHoverType.Bounds = new Rectangle(col2X, y + (segH - capH) / 2, capW, capH);
            _segHoverType.Bounds = new Rectangle(ctl2X, y, ctl2W, segH);
            y += segH + (int)Math.Round(7f * s);

            // Row 2: 排列 | 候选
            _lblOrient.Bounds = new Rectangle(col1X, y + (segH - capH) / 2, capW, capH);
            _segHorizontal.Bounds = new Rectangle(ctl1X, y, ctl1W, segH);

            _lblPageSz.Bounds = new Rectangle(col2X, y + (segH - capH) / 2, capW, capH);
            _segPageSize.Bounds = new Rectangle(ctl2X, y, ctl2W, segH);
            y += segH + (int)Math.Round(9f * s);

            if (_styleMidDivider != null)
            {
                _styleMidDivider.Bounds = new Rectangle(inPad, y, innerW, 1);
            }
            y += (int)Math.Round(10f * s);

            // Row 3: 字号 | 圆角
            _lblFontCaption.Bounds = new Rectangle(col1X, y + (sldH - capH) / 2, capW, capH);
            _sldFontPoint.Bounds = new Rectangle(ctl1X, y, ctl1W, sldH);

            _lblCornerCaption.Bounds = new Rectangle(col2X, y + (sldH - capH) / 2, capW, capH);
            _sldCornerRadius.Bounds = new Rectangle(ctl2X, y, ctl2W, sldH);
            y += sldH + (int)Math.Round(6f * s);

            // Row 4: 阴影 | 边距
            int row4H = Math.Max(sldH, segH);
            _lblShadowCaption.Bounds = new Rectangle(col1X, y + (row4H - capH) / 2, capW, capH);
            _sldShadowRadius.Bounds = new Rectangle(ctl1X, y + (row4H - sldH) / 2, ctl1W, sldH);

            _lblPaddingCaption.Bounds = new Rectangle(col2X, y + (row4H - capH) / 2, capW, capH);
            _segPaddingPreset.Bounds = new Rectangle(ctl2X, y + (row4H - segH) / 2, ctl2W, segH);
            y += row4H + (int)Math.Round(9f * s);

            _styleDivider.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += (int)Math.Round(10f * s);

            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int txtW = Math.Max(120, innerW - togW - (int)Math.Round(14f * s));
            int titleH = UiDraw.MeasureLineHeight(_lblInlineTitle, _lblInlineTitle.Font, (int)Math.Round(19f * s));
            int subH = UiDraw.MeasureLineHeight(_lblInlineSub, _lblInlineSub.Font, (int)Math.Round(17f * s));

            _lblInlineTitle.Bounds = new Rectangle(inPad, y, txtW, titleH);
            _lblInlineSub.Bounds = new Rectangle(inPad, y + titleH + (int)Math.Round(1f * s), txtW, subH);
            _chkInlinePreedit.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (titleH + subH + (int)Math.Round(1f * s) - togH) / 2), togW, togH);
            y = _lblInlineSub.Bottom + (int)Math.Round(8f * s);

            _lblEmojiTitle.Bounds = new Rectangle(inPad, y, txtW, titleH);
            _lblEmojiSub.Bounds = new Rectangle(inPad, y + titleH + (int)Math.Round(1f * s), txtW, subH);
            _chkEmoji.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (titleH + subH + (int)Math.Round(1f * s) - togH) / 2), togW, togH);

            _cardStyleVisual.Height = _lblEmojiSub.Bottom + (int)Math.Round(11f * s);
            curY = _cardStyleVisual.Bottom + styleGap;
        }

        private void LayoutCompanionPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int tileGap = (int)Math.Round(10f * s);
            int tileW = Math.Max(110, (cardW - tileGap * 3) / 4);
            int tileH = (int)Math.Round(108f * s);
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    int x = padX + i * (tileW + tileGap);
                    int w = (i == _companionCards.Length - 1) ? (padX + cardW - x) : tileW;
                    _companionCards[i].Bounds = new Rectangle(x, curY, w, tileH);
                }
            }
            curY += tileH + (int)Math.Round(5f * s);
            if (_pnlPetGestureStrip != null && _pnlPetGestureStrip.Visible)
            {
                string guideTxt = "互动：打字同步敲键盘 · 移入随机 · 摸头杀 · 挠痒痒 · 转两圈变身 ｜ 单击快捷面板 · 双击配置";
                Font guideFnt = _lblCompPopSub != null ? _lblCompPopSub.Font : _pnlPetGestureStrip.Font;
                int txtAvailW = Math.Max(40, cardW - (int)Math.Round(34f * s));
                int txtH = UiDraw.MeasureWrappedHeight(_pnlPetGestureStrip, guideTxt, guideFnt, txtAvailW, 14);
                int stripH = Math.Max((int)Math.Round(21f * s), txtH + (int)Math.Round(5f * s));
                _pnlPetGestureStrip.Bounds = new Rectangle(padX, curY, cardW, stripH);
                _pnlPetGestureStrip.Invalidate();
                curY += stripH + (int)Math.Round(3f * s);
            }
            else
            {
                curY += (int)Math.Round(3f * s);
            }

            _cardCompanionList.Location = new Point(padX, curY);
            _cardCompanionList.Width = cardW;

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int y = (int)Math.Round(2f * s);
            int titleH = Math.Max((int)Math.Round(16f * s), UiDraw.MeasureTextForControl(_lblCompPopTitle, "Ag中文Py", _lblCompPopTitle.Font, new Size(400, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height);
            int subH = Math.Max((int)Math.Round(14f * s), UiDraw.MeasureTextForControl(_lblCompPopSub, "Ag中文Py", _lblCompPopSub.Font, new Size(400, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height);
            int rowSpan = titleH + subH;
            int rowGap = Math.Max(1, (int)Math.Round(1f * s));
            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int ctlGap = (int)Math.Round(10f * s);
            int ctlH = Math.Max((int)Math.Round(24f * s), UiDraw.MeasureLineHeight(_btnOpenQuickPopover, _btnOpenQuickPopover.Font, 19) + (int)Math.Round(5f * s));

            int btnPopW = Math.Max((int)Math.Round(116f * s), UiDraw.MeasureTextForControl(_btnOpenQuickPopover, _btnOpenQuickPopover.Text ?? "", _btnOpenQuickPopover.Font, new Size(280, ctlH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
            int txt1W = Math.Max(140, innerW - btnPopW - (int)Math.Round(14f * s));
            _lblCompPopTitle.Bounds = new Rectangle(inPad, y, txt1W, titleH);
            _lblCompPopSub.Bounds = new Rectangle(inPad, y + titleH, txt1W, subH);
            _btnOpenQuickPopover.Bounds = new Rectangle(cardW - inPad - btnPopW, y + Math.Max(0, (rowSpan - ctlH) / 2), btnPopW, ctlH);
            y = _lblCompPopSub.Bottom + rowGap;

            _compDiv1.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int txt2W = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
            _lblCompanionAutoStart.Bounds = new Rectangle(inPad, y, txt2W, titleH);
            _lblCompanionAutoSub.Bounds = new Rectangle(inPad, y + titleH, txt2W, subH);
            _chkCompanionAutoStart.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (rowSpan - togH) / 2), togW, togH);
            y = _lblCompanionAutoSub.Bottom + rowGap;

            _compDiv2.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int btnRstW = Math.Max((int)Math.Round(108f * s), UiDraw.MeasureTextForControl(_btnResetPetPos, _btnResetPetPos.Text ?? "", _btnResetPetPos.Font, new Size(280, ctlH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
            int txt3W = Math.Max(140, innerW - btnRstW - ctlGap - togW - (int)Math.Round(14f * s));
            _lblPetEdgeDock.Bounds = new Rectangle(inPad, y, txt3W, titleH);
            _lblPetEdgeDockSub.Bounds = new Rectangle(inPad, y + titleH, txt3W, subH);
            _chkPetEdgeDock.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (rowSpan - togH) / 2), togW, togH);
            _btnResetPetPos.Bounds = new Rectangle(_chkPetEdgeDock.Left - ctlGap - btnRstW, y + Math.Max(0, (rowSpan - ctlH) / 2), btnRstW, ctlH);
            y = _lblPetEdgeDockSub.Bottom + rowGap;

            _compDiv3.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int sldW = Math.Min((int)Math.Round(232f * s), Math.Max((int)Math.Round(160f * s), innerW / 2));
            int txt4W = Math.Max(140, innerW - sldW - (int)Math.Round(16f * s));
            _lblPetSizeTitle.Bounds = new Rectangle(inPad, y, txt4W, titleH);
            _lblPetSizeSub.Bounds = new Rectangle(inPad, y + titleH, txt4W, subH);
            _sldPetSize.Bounds = new Rectangle(cardW - inPad - sldW, y + Math.Max(0, (rowSpan - ctlH) / 2), sldW, ctlH);
            y = _lblPetSizeSub.Bottom + rowGap;

            _compDiv4.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int swatchH = Math.Max((int)Math.Round(23f * s), UiDraw.MeasureLineHeight(_pnlPetSyncSwatch, GetCompanionPillFont(_cardCompanionList.Font), 18) + (int)Math.Round(4f * s));
            int swatchW = MeasureCompanionPillWidth(GetPetSyncSwatchText(), s, _cardCompanionList.Font);
            int txt5W = Math.Max(140, innerW - swatchW - ctlGap - togW - (int)Math.Round(14f * s));
            _lblPetSyncColorTitle.Bounds = new Rectangle(inPad, y, txt5W, titleH);
            _lblPetSyncColorSub.Bounds = new Rectangle(inPad, y + titleH, txt5W, subH);
            _chkPetSyncSkinColor.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (rowSpan - togH) / 2), togW, togH);
            _pnlPetSyncSwatch.Bounds = new Rectangle(_chkPetSyncSkinColor.Left - ctlGap - swatchW, y + Math.Max(0, (rowSpan - swatchH) / 2), swatchW, swatchH);
            _pnlPetSyncSwatch.Invalidate();
            y = _lblPetSyncColorSub.Bottom + rowGap;

            _compDiv5.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int cmbCostW = (int)Math.Round(148f * s);
            for (int ci = 0; ci < _cmbPetCostume.Items.Count; ci++)
            {
                int cw = UiDraw.MeasureTextForControl(_cmbPetCostume, _cmbPetCostume.Items[ci], _cmbPetCostume.Font, new Size(320, ctlH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s);
                if (cw > cmbCostW) cmbCostW = cw;
            }
            cmbCostW = Math.Min(innerW / 2, cmbCostW);
            int txt6W = Math.Max(140, innerW - cmbCostW - (int)Math.Round(14f * s));
            _lblPetCostumeTitle.Bounds = new Rectangle(inPad, y, txt6W, titleH);
            _lblPetCostumeSub.Bounds = new Rectangle(inPad, y + titleH, txt6W, subH);
            _cmbPetCostume.Bounds = new Rectangle(cardW - inPad - cmbCostW, y + Math.Max(0, (rowSpan - ctlH) / 2), cmbCostW, ctlH);
            y = _lblPetCostumeSub.Bottom + rowGap;

            _compDiv7.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int cmbFreqW = (int)Math.Round(210f * s);
            for (int fi = 0; fi < _cmbPetIdleFreq.Items.Count; fi++)
            {
                int fw = UiDraw.MeasureTextForControl(_cmbPetIdleFreq, _cmbPetIdleFreq.Items[fi], _cmbPetIdleFreq.Font, new Size(360, ctlH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s);
                if (fw > cmbFreqW) cmbFreqW = fw;
            }
            cmbFreqW = Math.Min(innerW / 2, cmbFreqW);
            int txt7W = Math.Max(140, innerW - cmbFreqW - (int)Math.Round(14f * s));
            _lblPetIdleFreqTitle.Bounds = new Rectangle(inPad, y, txt7W, titleH);
            _lblPetIdleFreqSub.Bounds = new Rectangle(inPad, y + titleH, txt7W, subH);
            _cmbPetIdleFreq.Bounds = new Rectangle(cardW - inPad - cmbFreqW, y + Math.Max(0, (rowSpan - ctlH) / 2), cmbFreqW, ctlH);
            y = _lblPetIdleFreqSub.Bottom + rowGap;

            _compDiv9.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int maxTSegW = 0;
            if (_segPetTypingSync != null && _segPetTypingSync.Items != null)
            {
                using (var segBold = new Font(_segPetTypingSync.Font, FontStyle.Bold))
                {
                    for (int si = 0; si < _segPetTypingSync.Items.Length; si++)
                    {
                        Size sSz = UiDraw.MeasureTextForControl(_segPetTypingSync, _segPetTypingSync.Items[si] ?? "", segBold, new Size(320, 60), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        if (sSz.Width > maxTSegW) maxTSegW = sSz.Width;
                    }
                }
            }
            int tSegW = Math.Min(innerW / 2, Math.Max((int)Math.Round(186f * s), (maxTSegW + (int)Math.Round(18f * s)) * 2 + (int)Math.Round(8f * s)));
            int tSegH = Math.Max((int)Math.Round(24f * s), UiDraw.MeasureLineHeight(_segPetTypingSync, _segPetTypingSync.Font, 19) + (int)Math.Round(6f * s));
            int charsLblW = 0;
            if (_lblPetTypingChars != null)
            {
                charsLblW = UiDraw.MeasureTextForControl(_lblPetTypingChars, _lblPetTypingChars.Text, _lblPetTypingChars.Font, new Size(200, ctlH), TextFormatFlags.SingleLine).Width + (int)Math.Round(4f * s);
            }
            int charsReserve = (_chkPetTypingChars != null && _lblPetTypingChars != null) ? (charsLblW + (int)Math.Round(6f * s) + togW + ctlGap) : 0;
            int txtTSW = Math.Max(140, innerW - tSegW - charsReserve - (int)Math.Round(12f * s));
            _lblPetTypingSyncTitle.Bounds = new Rectangle(inPad, y, txtTSW, titleH);
            _lblPetTypingSyncSub.Bounds = new Rectangle(inPad, y + titleH, txtTSW, subH);
            _segPetTypingSync.Bounds = new Rectangle(cardW - inPad - tSegW, y + Math.Max(0, (rowSpan - tSegH) / 2), tSegW, tSegH);
            if (_chkPetTypingChars != null && _lblPetTypingChars != null)
            {
                _chkPetTypingChars.Bounds = new Rectangle(_segPetTypingSync.Left - ctlGap - togW, y + Math.Max(0, (rowSpan - togH) / 2), togW, togH);
                _lblPetTypingChars.Bounds = new Rectangle(_chkPetTypingChars.Left - (int)Math.Round(6f * s) - charsLblW, y + Math.Max(0, (rowSpan - ctlH) / 2), charsLblW, ctlH);
            }
            y = _lblPetTypingSyncSub.Bottom + rowGap;

            _compDiv6.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int festPillH = swatchH;
            int festIdx = PetFestivalCalendar.ResolveTodayFestival();
            bool showFestPill = (_pnlPetFestPill != null && _pnlPetFestPill.Visible && festIdx >= 0);
            int festPillW = showFestPill ? MeasureCompanionPillWidth(PetFestivalCalendar.GetFestivalName(festIdx), s, _cardCompanionList.Font) : 0;
            int rightReserve8 = showFestPill ? (festPillW + ctlGap + togW) : togW;
            int txt8W = Math.Max(140, innerW - rightReserve8 - (int)Math.Round(14f * s));
            _lblPetFestTitle.Bounds = new Rectangle(inPad, y, txt8W, titleH);
            _lblPetFestSub.Bounds = new Rectangle(inPad, y + titleH, txt8W, subH);
            _chkPetFestivalEgg.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (rowSpan - togH) / 2), togW, togH);
            if (showFestPill)
            {
                _pnlPetFestPill.Bounds = new Rectangle(_chkPetFestivalEgg.Left - ctlGap - festPillW, y + Math.Max(0, (rowSpan - festPillH) / 2), festPillW, festPillH);
                _pnlPetFestPill.Invalidate();
            }
            y = _lblPetFestSub.Bottom + rowGap;

            _compDiv8.Bounds = new Rectangle(inPad, y, innerW, 1);
            y += rowGap + 1;

            int txt9W = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
            _lblPetUpdateNotifyTitle.Bounds = new Rectangle(inPad, y, txt9W, titleH);
            _lblPetUpdateNotifySub.Bounds = new Rectangle(inPad, y + titleH, txt9W, subH);
            _chkPetUpdateNotify.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (rowSpan - togH) / 2), togW, togH);

            _cardCompanionList.Height = _lblPetUpdateNotifySub.Bottom + (int)Math.Round(2f * s);
            curY = _cardCompanionList.Bottom + (int)Math.Round(2f * s);
        }

        private void LayoutKeysPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int hdrH = ModernCard.GetHeaderHeight(s);

            // Card 1: Composer shift/capslock + tooltip style
            _cardKeysComposer.Location = new Point(padX, curY);
            _cardKeysComposer.Width = cardW;

            int compGapX = (int)Math.Round(8f * s);
            int compRowGap = (int)Math.Round(8f * s);
            int compCtlH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_cardKeysComposer, Font, 22) + (int)Math.Round(10f * s));
            Control[] compCaps = new Control[] { _lblShiftL, _lblShiftR, _lblCaps, _lblTipStyle, _lblTipDur };
            int compCapW = MeasureMaxCaptionWidth(compCaps, (int)Math.Round(130f * s), (int)Math.Round(10f * s));
            compCapW = Math.Min(innerW / 2, compCapW);
            int compCtlX = inPad + compCapW + compGapX;
            int compCtlW = Math.Max(140, cardW - inPad - compCtlX);

            int ky = hdrH + (int)Math.Round(12f * s);
            if (_lblShiftL != null) _lblShiftL.Bounds = new Rectangle(inPad, ky, compCapW, compCtlH);
            _cmbShiftL.Bounds = new Rectangle(compCtlX, ky, compCtlW, compCtlH);
            ky += compCtlH + compRowGap;

            if (_lblShiftR != null) _lblShiftR.Bounds = new Rectangle(inPad, ky, compCapW, compCtlH);
            _cmbShiftR.Bounds = new Rectangle(compCtlX, ky, compCtlW, compCtlH);
            ky += compCtlH + compRowGap;

            if (_lblCaps != null) _lblCaps.Bounds = new Rectangle(inPad, ky, compCapW, compCtlH);
            _cmbCapsLock.Bounds = new Rectangle(compCtlX, ky, compCtlW, compCtlH);
            ky = _cmbCapsLock.Bottom + (int)Math.Round(18f * s);

            if (_lblTipStyle != null) _lblTipStyle.Bounds = new Rectangle(inPad, ky, compCapW, compCtlH);
            _segAsciiTipStyle.Bounds = new Rectangle(compCtlX, ky, compCtlW, compCtlH);
            ky += compCtlH + compRowGap;

            int durH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_lblTipDur, Font, 22) + (int)Math.Round(6f * s));
            if (_lblTipDur != null) _lblTipDur.Bounds = new Rectangle(inPad, ky, compCapW, durH);
            _sldAsciiTipDuration.Bounds = new Rectangle(compCtlX, ky, compCtlW, durH);
            ky = _sldAsciiTipDuration.Bottom + (int)Math.Round(10f * s);

            int tipPrevH = Math.Max((int)Math.Round(48f * s), UiDraw.MeasureLineHeight(_shiftTipInlinePreview, Font, 20) * 2 + (int)Math.Round(12f * s));
            _shiftTipInlinePreview.Bounds = new Rectangle(inPad, ky, innerW, tipPrevH);
            _cardKeysComposer.Height = _shiftTipInlinePreview.Bottom + inPad;
            curY = _cardKeysComposer.Bottom + gap;

            // Card 2: Shortcuts
            if (_cardKeysShortcuts != null)
            {
                _cardKeysShortcuts.Location = new Point(padX, curY);
                _cardKeysShortcuts.Width = cardW;
                if (_btnResetHotkeys != null)
                {
                    int ry, rh;
                    ModernCard.ComputeHeaderControlLayout(hdrH, (int)Math.Round(25f * s), out ry, out rh);
                    int rw = Math.Max((int)Math.Round(116f * s),
                        UiDraw.MeasureTextForControl(_btnResetHotkeys, _btnResetHotkeys.Text ?? "", _btnResetHotkeys.Font, new Size(300, rh),
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
                    _btnResetHotkeys.Bounds = new Rectangle(cardW - inPad - rw, ry, rw, rh);
                }

                int colGap = (int)Math.Round(18f * s);
                int colW = Math.Max(160, (innerW - colGap) / 2);
                int rightColW = Math.Max(160, innerW - colW - colGap);
                int lblW = MeasureMaxCaptionWidth(_lblShortcutCaptions, (int)Math.Round(96f * s), (int)Math.Round(6f * s));
                lblW = Math.Min(colW / 2, lblW);
                int ctlGapX = (int)Math.Round(6f * s);
                int ctlH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_cardKeysShortcuts, Font, 22) + (int)Math.Round(8f * s));
                int rowStep = ctlH + (int)Math.Round(8f * s);
                int y0 = hdrH + (int)Math.Round(11f * s);

                Control[] rowControls = new Control[]
                {
                    _hkDeleteCand, _hkCompanionPopover,
                    _cmbPagePreset, _cmbSelectCharPreset,
                    _hkTraditionalize, _hkAsciiPunct,
                    _hkFullShape, _hkSwitcher
                };
                for (int r = 0; r < 4; r++)
                {
                    int ry = y0 + r * rowStep;
                    for (int c = 0; c < 2; c++)
                    {
                        int idx = r * 2 + c;
                        int cx = (c == 0) ? inPad : (inPad + colW + colGap);
                        int cw = (c == 0) ? colW : rightColW;
                        if (_lblShortcutCaptions[idx] != null)
                        {
                            _lblShortcutCaptions[idx].Bounds = new Rectangle(cx, ry, lblW, ctlH);
                        }
                        Control ctl = rowControls[idx];
                        if (ctl != null)
                        {
                            ctl.Bounds = new Rectangle(cx + lblW + ctlGapX, ry, Math.Max(90, cw - lblW - ctlGapX), ctlH);
                        }
                    }
                }
                int footY = y0 + 4 * rowStep + (int)Math.Round(2f * s);
                if (_lblShortcutsFooter != null)
                {
                    int footH = UiDraw.MeasureWrappedHeight(_lblShortcutsFooter, _lblShortcutsFooter.Text, _lblShortcutsFooter.Font, innerW, (int)Math.Round(20f * s));
                    _lblShortcutsFooter.Bounds = new Rectangle(inPad, footY, innerW, footH);
                    _cardKeysShortcuts.Height = _lblShortcutsFooter.Bottom + (int)Math.Round(10f * s);
                }
                else
                {
                    _cardKeysShortcuts.Height = footY + (int)Math.Round(20f * s);
                }
                curY = _cardKeysShortcuts.Bottom + gap;
            }

            // Card 3: Per-app ASCII defaults
            _cardKeysApps.Location = new Point(padX, curY);
            _cardKeysApps.Width = cardW;

            int tileGap = (int)Math.Round(10f * s);
            int tileW = Math.Max(110, (innerW - tileGap * 2) / 3);
            int tileH = (int)Math.Round(76f * s);
            for (int i = 0; i < 3; i++)
            {
                if (_cardAppPresets[i] != null)
                {
                    int w = (i == 2) ? (cardW - inPad - (inPad + 2 * (tileW + tileGap))) : tileW;
                    int ph = _cardAppPresets[i].MeasurePreferredHeight(w, s);
                    if (ph > tileH) tileH = ph;
                }
            }
            int tileY = hdrH + (int)Math.Round(12f * s);
            for (int i = 0; i < 3; i++)
            {
                int x = inPad + i * (tileW + tileGap);
                _cardAppPresets[i].Bounds = new Rectangle(x, tileY, i == 2 ? (cardW - inPad - x) : tileW, tileH);
            }

            int divY = tileY + tileH + (int)Math.Round(10f * s);
            _appsDivider.Bounds = new Rectangle(inPad, divY, innerW, 1);

            int barY = divY + (int)Math.Round(10f * s);
            int barH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_txtCustomApp, _txtCustomApp.Font, 22) + (int)Math.Round(10f * s));
            int btnGap = (int)Math.Round(8f * s);
            int addW = Math.Max((int)Math.Round(68f * s), UiDraw.MeasureTextForControl(_btnAddCustomApp, _btnAddCustomApp.Text ?? "", _btnAddCustomApp.Font, new Size(200, barH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(24f * s));
            int pickW = Math.Max((int)Math.Round(152f * s), UiDraw.MeasureTextForControl(_btnPickRunningApp, _btnPickRunningApp.Text ?? "", _btnPickRunningApp.Font, new Size(340, barH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(24f * s));
            int txtW = Math.Max(120, innerW - addW - pickW - btnGap * 2);

            _txtCustomApp.Bounds = new Rectangle(inPad, barY, txtW, barH);
            _btnAddCustomApp.Bounds = new Rectangle(_txtCustomApp.Right + btnGap, barY, addW, barH);
            _btnPickRunningApp.Bounds = new Rectangle(_btnAddCustomApp.Right + btnGap, barY, Math.Max(80, cardW - inPad - (_btnAddCustomApp.Right + btnGap)), barH);

            int chipStartY = barY + barH + (int)Math.Round(12f * s);
            if (_appChips.Count == 0)
            {
                _lblNoCustomApps.Visible = true;
                int noH = UiDraw.MeasureWrappedHeight(_lblNoCustomApps, _lblNoCustomApps.Text, _lblNoCustomApps.Font, innerW, (int)Math.Round(22f * s));
                _lblNoCustomApps.Bounds = new Rectangle(inPad, chipStartY, innerW, noH);
                _cardKeysApps.Height = _lblNoCustomApps.Bottom + inPad;
            }
            else
            {
                _lblNoCustomApps.Visible = false;
                int cx = inPad;
                int cy = chipStartY;
                int chipGapX = (int)Math.Round(8f * s);
                int chipGapY = (int)Math.Round(8f * s);
                int rowBottom = chipStartY;

                for (int i = 0; i < _appChips.Count; i++)
                {
                    ModernAppChip chip = _appChips[i];
                    Size pref = chip.MeasurePreferredSize(s);
                    chip.Size = pref;
                    if (cx > inPad && cx + pref.Width > cardW - inPad)
                    {
                        cx = inPad;
                        cy = rowBottom + chipGapY;
                    }
                    chip.Location = new Point(cx, cy);
                    cx += pref.Width + chipGapX;
                    if (chip.Bottom > rowBottom) rowBottom = chip.Bottom;
                }
                _cardKeysApps.Height = rowBottom + inPad;
            }
            curY = _cardKeysApps.Bottom + gap;
        }

        private void LayoutToolsPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            Panel page = _pages[4];
            if (_segToolsSubTab != null)
            {
                int segH = Math.Max((int)Math.Round(32f * s), UiDraw.MeasureLineHeight(_segToolsSubTab, _segToolsSubTab.Font, 24) + (int)Math.Round(8f * s));
                int maxTabW = 0;
                using (var bFnt = new Font(_segToolsSubTab.Font, FontStyle.Bold))
                {
                    for (int ti = 0; ti < _segToolsSubTab.Items.Length; ti++)
                    {
                        int tw = UiDraw.MeasureTextForControl(_segToolsSubTab, _segToolsSubTab.Items[ti] ?? "", bFnt, new Size(300, segH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                        if (tw > maxTabW) maxTabW = tw;
                    }
                }
                int segW = Math.Max((int)Math.Round(236f * s), (maxTabW + (int)Math.Round(24f * s)) * 2 + (int)Math.Round(8f * s));
                _segToolsSubTab.Bounds = new Rectangle(padX + cardW - segW, (int)Math.Round(16f * s), segW, segH);
                if (page.Controls.Count >= 2 && page.Controls[0] is Label && page.Controls[1] is Label)
                {
                    Label lblT = (Label)page.Controls[0];
                    Label lblS = (Label)page.Controls[1];
                    int hdrW = Math.Max(80, _segToolsSubTab.Left - padX - (int)Math.Round(14f * s));
                    lblT.Width = hdrW;
                    lblT.Height = UiDraw.MeasureTextForControl(lblT, lblT.Text, lblT.Font, new Size(hdrW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(3f * s);
                    lblS.Location = new Point(padX, lblT.Bottom + (int)Math.Round(3f * s));
                    lblS.Width = hdrW;
                    lblS.Height = UiDraw.MeasureTextForControl(lblS, lblS.Text, lblS.Font, new Size(hdrW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(2f * s);
                    curY = Math.Max(curY, Math.Max(lblS.Bottom, _segToolsSubTab.Bottom) + (int)Math.Round(10f * s));
                }
            }

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int cardHdrH = ModernCard.GetHeaderHeight(s);
            TextFormatFlags capFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

            if (_toolsSubTabIndex == 0 && _cardPhraseQuickAdd != null && _cardPhraseList != null)
            {
                _cardPhraseQuickAdd.Location = new Point(padX, curY);
                _cardPhraseQuickAdd.Width = cardW;

                int rowY = Math.Max((int)Math.Round(48f * s), cardHdrH + (int)Math.Round(12f * s));
                int ctrlH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_txtPhraseCode, _txtPhraseCode.Font, 22) + (int)Math.Round(10f * s));
                int gapX = (int)Math.Round(8f * s);
                TextFormatFlags lblCapFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                int capPad = (int)Math.Round(2f * s);

                int capCodeW = UiDraw.MeasureTextForControl(_lblPhraseCode, _lblPhraseCode.Text, _lblPhraseCode.Font, new Size(200, ctrlH), lblCapFlags).Width + capPad;
                int capTextW = UiDraw.MeasureTextForControl(_lblPhraseText, _lblPhraseText.Text, _lblPhraseText.Font, new Size(200, ctrlH), lblCapFlags).Width + capPad;
                int capRankW = UiDraw.MeasureTextForControl(_lblPhraseRank, _lblPhraseRank.Text, _lblPhraseRank.Font, new Size(200, ctrlH), lblCapFlags).Width + capPad;

                int codeBoxW = (int)Math.Round(82f * s);
                int rankBoxW = (int)Math.Round(114f * s);
                for (int ri = 0; ri < _cmbPhraseRank.Items.Count; ri++)
                {
                    int rw = UiDraw.MeasureTextForControl(_cmbPhraseRank, _cmbPhraseRank.Items[ri], _cmbPhraseRank.Font, new Size(260, ctrlH), capFlags).Width + (int)Math.Round(32f * s);
                    if (rw > rankBoxW) rankBoxW = rw;
                }
                int addBtnW = Math.Max((int)Math.Round(78f * s), UiDraw.MeasureTextForControl(_btnPhraseAdd, _btnPhraseAdd.Text ?? "", _btnPhraseAdd.Font, new Size(200, ctrlH), capFlags).Width + (int)Math.Round(24f * s));

                int fixedW = capCodeW + codeBoxW + gapX + capTextW + gapX + capRankW + rankBoxW + gapX + addBtnW;
                int minTextW = (int)Math.Round(60f * s);
                if (fixedW + minTextW > innerW)
                {
                    int over = fixedW + minTextW - innerW;
                    int minCode = (int)Math.Round(56f * s);
                    int minRank = (int)Math.Round(88f * s);
                    int shrinkCode = Math.Min(Math.Max(0, codeBoxW - minCode), over / 2);
                    codeBoxW -= shrinkCode;
                    over -= shrinkCode;
                    int shrinkRank = Math.Min(Math.Max(0, rankBoxW - minRank), over);
                    rankBoxW -= shrinkRank;
                    over -= shrinkRank;
                    if (over > 0)
                    {
                        int extraCode = Math.Min(Math.Max(0, codeBoxW - minCode), over);
                        codeBoxW -= extraCode;
                    }
                    fixedW = capCodeW + codeBoxW + gapX + capTextW + gapX + capRankW + rankBoxW + gapX + addBtnW;
                }
                int textBoxW = Math.Max(minTextW, innerW - fixedW);

                int x = inPad;
                _lblPhraseCode.Bounds = new Rectangle(x, rowY, capCodeW, ctrlH);
                x += capCodeW;
                _txtPhraseCode.Bounds = new Rectangle(x, rowY, codeBoxW, ctrlH);
                x += codeBoxW + gapX;

                _lblPhraseText.Bounds = new Rectangle(x, rowY, capTextW, ctrlH);
                x += capTextW;
                _txtPhraseText.Bounds = new Rectangle(x, rowY, textBoxW, ctrlH);
                x += textBoxW + gapX;

                _lblPhraseRank.Bounds = new Rectangle(x, rowY, capRankW, ctrlH);
                x += capRankW;
                _cmbPhraseRank.Bounds = new Rectangle(x, rowY, rankBoxW, ctrlH);

                _btnPhraseAdd.Bounds = new Rectangle(cardW - inPad - addBtnW, rowY, addBtnW, ctrlH);

                int nextY = rowY + ctrlH + (int)Math.Round(8f * s);
                if (_lblPhraseAddConflict != null && _lblPhraseAddConflict.Visible)
                {
                    int cfH = UiDraw.MeasureLineHeight(_lblPhraseAddConflict, _lblPhraseAddConflict.Font, (int)Math.Round(18f * s));
                    _lblPhraseAddConflict.Bounds = new Rectangle(inPad, nextY, innerW, cfH);
                    nextY += cfH + (int)Math.Round(4f * s);
                }

                int stripH = Math.Max((int)Math.Round(34f * s), UiDraw.MeasureLineHeight(_phrasePreviewStrip, Font, 20) + (int)Math.Round(12f * s));
                _phrasePreviewStrip.Bounds = new Rectangle(inPad, nextY, innerW, stripH);
                _cardPhraseQuickAdd.Height = _phrasePreviewStrip.Bottom + (int)Math.Round(12f * s);
                curY = _cardPhraseQuickAdd.Bottom + gap;

                _cardPhraseList.Location = new Point(padX, curY);
                _cardPhraseList.Width = cardW;

                int hdrY, hdrCtrlH;
                ModernCard.ComputeHeaderControlLayout(cardHdrH, (int)Math.Round(25f * s), out hdrY, out hdrCtrlH);
                int openW = Math.Max((int)Math.Round(100f * s), UiDraw.MeasureTextForControl(_btnPhraseOpenFile, _btnPhraseOpenFile.Text, _btnPhraseOpenFile.Font, new Size(240, hdrCtrlH), capFlags).Width + (int)Math.Round(20f * s));
                _btnPhraseOpenFile.Bounds = new Rectangle(cardW - inPad - openW, hdrY, openW, hdrCtrlH);

                int searchW = (int)Math.Round(176f * s);
                _txtPhraseSearch.Bounds = new Rectangle(_btnPhraseOpenFile.Left - (int)Math.Round(8f * s) - searchW, hdrY, searchW, hdrCtrlH);

                int listY = Math.Max((int)Math.Round(48f * s), cardHdrH + (int)Math.Round(12f * s));
                if (_pnlPhraseConflictBanner != null && _pnlPhraseConflictBanner.Visible)
                {
                    int banH = Math.Max((int)Math.Round(34f * s), UiDraw.MeasureLineHeight(_lblPhraseConflictBanner, _lblPhraseConflictBanner.Font, 22) + (int)Math.Round(10f * s));
                    _pnlPhraseConflictBanner.Bounds = new Rectangle(inPad, listY, innerW, banH);
                    int jumpH = Math.Max((int)Math.Round(24f * s), UiDraw.MeasureLineHeight(_btnPhraseConflictJump, _btnPhraseConflictJump.Font, 18) + (int)Math.Round(6f * s));
                    int jumpW = Math.Max((int)Math.Round(112f * s), UiDraw.MeasureTextForControl(_btnPhraseConflictJump, _btnPhraseConflictJump.Text, _btnPhraseConflictJump.Font, new Size(240, jumpH), capFlags).Width + (int)Math.Round(18f * s));
                    _btnPhraseConflictJump.Bounds = new Rectangle(innerW - (int)Math.Round(8f * s) - jumpW, (banH - jumpH) / 2, jumpW, jumpH);
                    _lblPhraseConflictBanner.Bounds = new Rectangle((int)Math.Round(12f * s), (int)Math.Round(4f * s), Math.Max(80, _btnPhraseConflictJump.Left - (int)Math.Round(18f * s)), banH - (int)Math.Round(8f * s));
                    listY = _pnlPhraseConflictBanner.Bottom + (int)Math.Round(8f * s);
                }

                int bottomSafety = (int)Math.Round(18f * s);
                int availCard2H = _pageViewport.ClientSize.Height - curY - bottomSafety;
                int minCard2H = listY + (int)Math.Round(188f * s);
                int card2H = Math.Max(minCard2H, availCard2H);
                int listH = Math.Max((int)Math.Round(150f * s), card2H - listY - (int)Math.Round(12f * s));

                _phraseListCtrl.Bounds = new Rectangle(inPad, listY, innerW, listH);
                _cardPhraseList.Height = _phraseListCtrl.Bottom + (int)Math.Round(12f * s);
                curY = _cardPhraseList.Bottom;
                return;
            }

            if (_cardToolsNotice.Visible)
            {
                _cardToolsNotice.Location = new Point(padX, curY);
                _cardToolsNotice.Width = cardW;
                int nTop = Math.Max((int)Math.Round(42f * s), cardHdrH + (int)Math.Round(10f * s));
                int btnH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_btnToolsSwitchEngine, _btnToolsSwitchEngine.Font, 24) + (int)Math.Round(10f * s));
                int btnW = Math.Max((int)Math.Round(146f * s), UiDraw.MeasureTextForControl(_btnToolsSwitchEngine, _btnToolsSwitchEngine.Text ?? "", _btnToolsSwitchEngine.Font, new Size(340, btnH), capFlags).Width + (int)Math.Round(24f * s));
                _btnToolsSwitchEngine.Bounds = new Rectangle(cardW - inPad - btnW, nTop, btnW, btnH);
                int nTxtW = Math.Max(120, _btnToolsSwitchEngine.Left - inPad - (int)Math.Round(12f * s));
                int nTxtH = UiDraw.MeasureWrappedHeight(_lblToolsNotice, _lblToolsNotice.Text, _lblToolsNotice.Font, nTxtW, btnH);
                _lblToolsNotice.Bounds = new Rectangle(inPad, nTop, nTxtW, nTxtH);
                _cardToolsNotice.Height = Math.Max(_btnToolsSwitchEngine.Bottom, _lblToolsNotice.Bottom) + (int)Math.Round(14f * s);
                curY = _cardToolsNotice.Bottom + gap;
            }

            _cardToolsList.Location = new Point(padX, curY);
            _cardToolsList.Width = cardW;
            if (_btnResetTools != null)
            {
                int resetY, resetH;
                ModernCard.ComputeHeaderControlLayout(cardHdrH, (int)Math.Round(25f * s), out resetY, out resetH);
                int resetW = Math.Max((int)Math.Round(116f * s), UiDraw.MeasureTextForControl(_btnResetTools, _btnResetTools.Text ?? "", _btnResetTools.Font, new Size(300, resetH), capFlags).Width + (int)Math.Round(20f * s));
                _btnResetTools.Bounds = new Rectangle(cardW - inPad - resetW, resetY, resetW, resetH);
            }

            int y = Math.Max((int)Math.Round(48f * s), cardHdrH + (int)Math.Round(12f * s));
            if (_lblToolsDupWarn.Visible)
            {
                int dwH = UiDraw.MeasureWrappedHeight(_lblToolsDupWarn, _lblToolsDupWarn.Text, _lblToolsDupWarn.Font, innerW, (int)Math.Round(22f * s));
                _lblToolsDupWarn.Bounds = new Rectangle(inPad, y, innerW, dwH);
                y += dwH + (int)Math.Round(6f * s);
            }

            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int txtW = (int)Math.Round(76f * s);
            int txtH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_cardToolsList, Font, 22) + (int)Math.Round(10f * s));
            int trigCapW = (int)Math.Round(66f * s);
            if (_toolRows.Count > 0 && _toolRows[0].LblTrigCaption != null)
            {
                trigCapW = Math.Max(trigCapW, UiDraw.MeasureTextForControl(_toolRows[0].LblTrigCaption, _toolRows[0].LblTrigCaption.Text ?? "", _toolRows[0].LblTrigCaption.Font, new Size(200, txtH), capFlags).Width + (int)Math.Round(6f * s));
            }
            int ctrlGap = (int)Math.Round(8f * s);

            int togX = cardW - inPad - togW - 2;
            int txtX = togX - ctrlGap - txtW;
            int trigCapX = txtX - (int)Math.Round(4f * s) - trigCapW;
            int leftW = Math.Max(120, trigCapX - inPad - (int)Math.Round(10f * s));

            for (int i = 0; i < _toolRows.Count; i++)
            {
                ToolRowWidgets r = _toolRows[i];
                int titleH = UiDraw.MeasureLineHeight(r.LblTitle, r.LblTitle.Font, (int)Math.Round(20f * s));
                int subH = UiDraw.MeasureLineHeight(r.LblSub, r.LblSub.Font, (int)Math.Round(18f * s));
                int rowSpan = Math.Max(titleH + subH + (int)Math.Round(2f * s), txtH);

                r.LblTitle.Bounds = new Rectangle(inPad, y, leftW, titleH);
                r.LblSub.Bounds = new Rectangle(inPad, y + titleH + (int)Math.Round(2f * s), leftW, subH);

                int ctrlMid = y + Math.Max(0, (rowSpan - txtH) / 2);
                r.LblTrigCaption.Bounds = new Rectangle(trigCapX, ctrlMid, trigCapW, txtH);
                r.TxtTrigger.Bounds = new Rectangle(txtX, ctrlMid, txtW, txtH);
                r.Toggle.Bounds = new Rectangle(togX, ctrlMid + Math.Max(0, (txtH - togH) / 2), togW, togH);

                y += rowSpan + (int)Math.Round(10f * s);
                if (r.Divider != null)
                {
                    r.Divider.Bounds = new Rectangle(inPad, y, innerW, 1);
                    y += (int)Math.Round(10f * s);
                }
            }
            _cardToolsList.Height = y + (int)Math.Round(8f * s);
            curY = _cardToolsList.Bottom + gap;
        }

        private void LayoutSyncPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int headerH = ModernCard.GetHeaderHeight(s);
            int ctlGap = (int)Math.Round(8f * s);
            int rowGap = (int)Math.Round(10f * s);
            int ctlH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_cardSyncDevice, Font, 22) + (int)Math.Round(10f * s));
            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            TextFormatFlags singleFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

            // Card 1: Device ID + Sync Mode
            _cardSyncDevice.Location = new Point(padX, curY);
            _cardSyncDevice.Width = cardW;
            int sy = headerH + (int)Math.Round(12f * s);
            int idCapW = MeasureMaxCaptionWidth(new Control[] { _lblSyncId }, (int)Math.Round(104f * s), (int)Math.Round(6f * s));
            int modeCapW = MeasureMaxCaptionWidth(new Control[] { _lblSyncMode }, (int)Math.Round(78f * s), (int)Math.Round(6f * s));
            int idInpW = Math.Min((int)Math.Round(220f * s), Math.Max((int)Math.Round(140f * s), innerW - idCapW - (int)Math.Round(160f * s)));
            if (_lblSyncId != null) _lblSyncId.Bounds = new Rectangle(inPad, sy, idCapW, ctlH);
            _txtInstallId.Bounds = new Rectangle(inPad + idCapW + (int)Math.Round(4f * s), sy, idInpW, ctlH);

            int tipX = _txtInstallId.Right + (int)Math.Round(10f * s);
            int tipAvailW = cardW - inPad - tipX;
            if (_lblSyncIdTip != null)
            {
                if (tipAvailW >= (int)Math.Round(140f * s))
                {
                    int tipLineH = Math.Max(ctlH, UiDraw.MeasureLineHeight(_lblSyncIdTip, _lblSyncIdTip.Font, ctlH));
                    _lblSyncIdTip.Bounds = new Rectangle(tipX, sy, tipAvailW, tipLineH);
                    sy = Math.Max(_txtInstallId.Bottom, _lblSyncIdTip.Bottom) + rowGap;
                }
                else
                {
                    int tipY = _txtInstallId.Bottom + (int)Math.Round(4f * s);
                    int tipH = UiDraw.MeasureWrappedHeight(_lblSyncIdTip, _lblSyncIdTip.Text, _lblSyncIdTip.Font, innerW, (int)Math.Round(18f * s));
                    _lblSyncIdTip.Bounds = new Rectangle(inPad, tipY, innerW, tipH);
                    sy = _lblSyncIdTip.Bottom + rowGap;
                }
            }
            else
            {
                sy = _txtInstallId.Bottom + rowGap;
            }

            if (_lblSyncMode != null) _lblSyncMode.Bounds = new Rectangle(inPad, sy, modeCapW, ctlH);
            int segModeX = inPad + modeCapW + (int)Math.Round(4f * s);
            _segSyncMode.Bounds = new Rectangle(segModeX, sy, Math.Max(180, cardW - inPad - segModeX), ctlH);
            _cardSyncDevice.Height = _segSyncMode.Bottom + (int)Math.Round(14f * s);
            curY = _cardSyncDevice.Bottom + gap;

            // Card 2a: Local only
            if (_cardSyncLocal.Visible)
            {
                _cardSyncLocal.Location = new Point(padX, curY);
                _cardSyncLocal.Width = cardW;
                int ly = headerH + (int)Math.Round(12f * s);
                if (_lblSyncLocalDesc != null)
                {
                    int lDescH = UiDraw.MeasureWrappedHeight(_lblSyncLocalDesc, _lblSyncLocalDesc.Text, _lblSyncLocalDesc.Font, innerW, (int)Math.Round(120f * s));
                    _lblSyncLocalDesc.Bounds = new Rectangle(inPad, ly, innerW, lDescH);
                    _cardSyncLocal.Height = _lblSyncLocalDesc.Bottom + (int)Math.Round(14f * s);
                }
                curY = _cardSyncLocal.Bottom + gap;
            }
            // Card 2b: Local cloud folder
            else if (_cardSyncFolder.Visible)
            {
                _cardSyncFolder.Location = new Point(padX, curY);
                _cardSyncFolder.Width = cardW;
                int fy = headerH + (int)Math.Round(12f * s);
                int dirCapW = MeasureMaxCaptionWidth(new Control[] { _lblSyncDir }, (int)Math.Round(82f * s), (int)Math.Round(6f * s));
                int browseW = Math.Max((int)Math.Round(92f * s), UiDraw.MeasureTextForControl(_btnBrowseSyncDir, _btnBrowseSyncDir.Text ?? "", _btnBrowseSyncDir.Font, new Size(200, ctlH), singleFlags).Width + (int)Math.Round(24f * s));
                if (_lblSyncDir != null) _lblSyncDir.Bounds = new Rectangle(inPad, fy, dirCapW, ctlH);
                int dirInpX = inPad + dirCapW + (int)Math.Round(4f * s);
                int dirInpW = Math.Max(120, cardW - inPad - browseW - ctlGap - dirInpX);
                _txtSyncDir.Bounds = new Rectangle(dirInpX, fy, dirInpW, ctlH);
                _btnBrowseSyncDir.Bounds = new Rectangle(cardW - inPad - browseW, fy, browseW, ctlH);
                fy = _txtSyncDir.Bottom + (int)Math.Round(18f * s);

                if (_lblSyncCloudsTitle != null)
                {
                    int ctH = UiDraw.MeasureLineHeight(_lblSyncCloudsTitle, _lblSyncCloudsTitle.Font, (int)Math.Round(20f * s));
                    _lblSyncCloudsTitle.Bounds = new Rectangle(inPad, fy, innerW, ctH);
                    fy = _lblSyncCloudsTitle.Bottom + (int)Math.Round(6f * s);
                }

                int maxCloudBtnW = (int)Math.Round(238f * s);
                for (int ci = 0; ci < _cloudBtns.Count; ci++)
                {
                    int bw = UiDraw.MeasureTextForControl(_cloudBtns[ci], _cloudBtns[ci].Text ?? "", _cloudBtns[ci].Font, new Size(420, ctlH), singleFlags).Width + (int)Math.Round(24f * s);
                    if (bw > maxCloudBtnW) maxCloudBtnW = bw;
                }
                int cloudBtnW = Math.Min(Math.Max(160, (int)Math.Floor(innerW * 0.48f)), maxCloudBtnW);
                int cloudBtnH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_cardSyncFolder, Font, 22) + (int)Math.Round(8f * s));
                int cloudRowGap = (int)Math.Round(6f * s);
                int lastRowBottom = fy;
                for (int ci = 0; ci < _cloudBtns.Count; ci++)
                {
                    _cloudBtns[ci].Bounds = new Rectangle(inPad, fy, cloudBtnW, cloudBtnH);
                    if (ci < _cloudLabels.Count && _cloudLabels[ci] != null)
                    {
                        int lx = _cloudBtns[ci].Right + (int)Math.Round(10f * s);
                        int lw = Math.Max(80, cardW - inPad - lx);
                        _cloudLabels[ci].Bounds = new Rectangle(lx, fy, lw, cloudBtnH);
                    }
                    lastRowBottom = fy + cloudBtnH;
                    fy = lastRowBottom + cloudRowGap;
                }

                int guideY = lastRowBottom + (int)Math.Round(18f * s);
                if (_lblFolderGuide != null)
                {
                    int guideH = UiDraw.MeasureWrappedHeight(_lblFolderGuide, _lblFolderGuide.Text, _lblFolderGuide.Font, innerW, (int)Math.Round(72f * s));
                    _lblFolderGuide.Bounds = new Rectangle(inPad, guideY, innerW, guideH);
                    _cardSyncFolder.Height = _lblFolderGuide.Bottom + (int)Math.Round(14f * s);
                }
                else
                {
                    _cardSyncFolder.Height = guideY + (int)Math.Round(14f * s);
                }
                curY = _cardSyncFolder.Bottom + gap;
            }
            // Card 2c: WebDAV
            else
            {
                _cardSyncWebDav.Location = new Point(padX, curY);
                _cardSyncWebDav.Width = cardW;
                int wy = headerH + (int)Math.Round(12f * s);
                int wdCapW = MeasureMaxCaptionWidth(new Control[] { _lblWebDavPreset, _lblWebDavUrl, _lblWebDavRemoteDir, _lblWebDavUser }, (int)Math.Round(86f * s), (int)Math.Round(6f * s));
                int wdInpX = inPad + wdCapW + (int)Math.Round(4f * s);
                int wdFullW = Math.Max(160, cardW - inPad - wdInpX);
                int wdRowGap = (int)Math.Round(8f * s);

                // Preset row
                int testBtnW = Math.Max((int)Math.Round(116f * s), UiDraw.MeasureTextForControl(_btnWebDavTest, _btnWebDavTest.Text ?? "", _btnWebDavTest.Font, new Size(260, ctlH), singleFlags).Width + (int)Math.Round(24f * s));
                int presetW = Math.Min((int)Math.Round(254f * s), Math.Max(140, wdFullW - testBtnW - ctlGap));
                if (_lblWebDavPreset != null) _lblWebDavPreset.Bounds = new Rectangle(inPad, wy, wdCapW, ctlH);
                _cmbWebDavPreset.Bounds = new Rectangle(wdInpX, wy, presetW, ctlH);
                _btnWebDavTest.Bounds = new Rectangle(cardW - inPad - testBtnW, wy, testBtnW, ctlH);
                wy += ctlH + wdRowGap;

                // Server URL row
                if (_lblWebDavUrl != null) _lblWebDavUrl.Bounds = new Rectangle(inPad, wy, wdCapW, ctlH);
                _txtWebDavUrl.Bounds = new Rectangle(wdInpX, wy, wdFullW, ctlH);
                wy += ctlH + wdRowGap;

                // Remote dir row
                int remW = Math.Min((int)Math.Round(170f * s), Math.Max(110, wdFullW / 2));
                if (_lblWebDavRemoteDir != null) _lblWebDavRemoteDir.Bounds = new Rectangle(inPad, wy, wdCapW, ctlH);
                _txtWebDavRemoteDir.Bounds = new Rectangle(wdInpX, wy, remW, ctlH);
                if (_lblWebDavPreview != null)
                {
                    int px = _txtWebDavRemoteDir.Right + (int)Math.Round(10f * s);
                    _lblWebDavPreview.Bounds = new Rectangle(px, wy, Math.Max(80, cardW - inPad - px), ctlH);
                }
                wy += ctlH + wdRowGap;

                // Credentials row
                int userW = Math.Min((int)Math.Round(170f * s), Math.Max(100, wdFullW / 3));
                int passCapW = MeasureMaxCaptionWidth(new Control[] { _lblWebDavPass }, (int)Math.Round(46f * s), (int)Math.Round(4f * s));
                int showLblW = MeasureMaxCaptionWidth(new Control[] { _lblWebDavShowPass }, (int)Math.Round(36f * s), (int)Math.Round(4f * s));
                if (_lblWebDavUser != null) _lblWebDavUser.Bounds = new Rectangle(inPad, wy, wdCapW, ctlH);
                _txtWebDavUser.Bounds = new Rectangle(wdInpX, wy, userW, ctlH);
                int passCapX = _txtWebDavUser.Right + (int)Math.Round(10f * s);
                if (_lblWebDavPass != null) _lblWebDavPass.Bounds = new Rectangle(passCapX, wy, passCapW, ctlH);
                int showLblX = cardW - inPad - showLblW;
                int showTogX = showLblX - (int)Math.Round(4f * s) - togW;
                int passInpX = passCapX + passCapW + (int)Math.Round(4f * s);
                _txtWebDavPass.Bounds = new Rectangle(passInpX, wy, Math.Max(80, showTogX - (int)Math.Round(10f * s) - passInpX), ctlH);
                _chkShowWebDavPass.Bounds = new Rectangle(showTogX, wy + Math.Max(0, (ctlH - togH) / 2), togW, togH);
                if (_lblWebDavShowPass != null) _lblWebDavShowPass.Bounds = new Rectangle(showLblX, wy, showLblW, ctlH);
                wy += ctlH + (int)Math.Round(10f * s);

                // Insecure cert toggle row
                int insTxtW = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
                int insH = _lblWebDavInsecure != null ? UiDraw.MeasureWrappedHeight(_lblWebDavInsecure, _lblWebDavInsecure.Text, _lblWebDavInsecure.Font, insTxtW, Math.Max(togH, (int)Math.Round(22f * s))) : togH;
                if (_lblWebDavInsecure != null) _lblWebDavInsecure.Bounds = new Rectangle(inPad, wy, insTxtW, insH);
                _chkWebDavInsecure.Bounds = new Rectangle(cardW - inPad - togW, wy + Math.Max(0, (insH - togH) / 2), togW, togH);
                int afterIns = Math.Max(_chkWebDavInsecure.Bottom, _lblWebDavInsecure != null ? _lblWebDavInsecure.Bottom : _chkWebDavInsecure.Bottom);
                wy = afterIns + (int)Math.Round(18f * s);

                if (_lblWebDavHint != null)
                {
                    int whH = UiDraw.MeasureWrappedHeight(_lblWebDavHint, _lblWebDavHint.Text, _lblWebDavHint.Font, innerW, (int)Math.Round(90f * s));
                    _lblWebDavHint.Bounds = new Rectangle(inPad, wy, innerW, whH);
                    _cardSyncWebDav.Height = _lblWebDavHint.Bottom + (int)Math.Round(14f * s);
                }
                else
                {
                    _cardSyncWebDav.Height = wy + (int)Math.Round(14f * s);
                }
                curY = _cardSyncWebDav.Bottom + gap;
            }

            // Card 3: Schedule & status
            _cardSyncSchedule.Location = new Point(padX, curY);
            _cardSyncSchedule.Width = cardW;

            int y = headerH + (int)Math.Round(11f * s);
            int titleH = _lblDailySyncTitle != null ? UiDraw.MeasureLineHeight(_lblDailySyncTitle, _lblDailySyncTitle.Font, (int)Math.Round(19f * s)) : (int)Math.Round(19f * s);
            int subH = _lblDailySyncSub != null ? UiDraw.MeasureLineHeight(_lblDailySyncSub, _lblDailySyncSub.Font, (int)Math.Round(17f * s)) : (int)Math.Round(17f * s);

            int txtW = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
            if (_lblDailySyncTitle != null) _lblDailySyncTitle.Bounds = new Rectangle(inPad, y, txtW, titleH);
            if (_lblDailySyncSub != null) _lblDailySyncSub.Bounds = new Rectangle(inPad, y + titleH + (int)Math.Round(2f * s), txtW, subH);
            if (_chkDailySync != null) _chkDailySync.Bounds = new Rectangle(cardW - inPad - togW, y + Math.Max(0, (titleH + subH + (int)Math.Round(2f * s) - togH) / 2), togW, togH);

            y = (_lblDailySyncSub != null ? _lblDailySyncSub.Bottom : (y + titleH + subH)) + (int)Math.Round(8f * s);
            int schedH = Math.Max((int)Math.Round(28f * s), UiDraw.MeasureLineHeight(_cmbSyncFreq, _cmbSyncFreq.Font, 22) + (int)Math.Round(8f * s));
            int sx = inPad;

            if (_lblSyncSchedCap != null)
            {
                int capW = UiDraw.MeasureTextForControl(_lblSyncSchedCap, _lblSyncSchedCap.Text ?? "", _lblSyncSchedCap.Font, new Size(200, schedH), singleFlags).Width + (int)Math.Round(8f * s);
                _lblSyncSchedCap.Bounds = new Rectangle(sx, y, capW, schedH);
                sx = _lblSyncSchedCap.Right + (int)Math.Round(2f * s);
            }

            if (_cmbSyncFreq != null)
            {
                int freqW = Math.Max((int)Math.Round(116f * s), UiDraw.MeasureTextForControl(_cmbSyncFreq, "按小时间隔", _cmbSyncFreq.Font, new Size(240, schedH), singleFlags).Width + (int)Math.Round(34f * s));
                _cmbSyncFreq.Bounds = new Rectangle(sx, y, freqW, schedH);
                sx = _cmbSyncFreq.Right + ctlGap;
            }

            if (_cmbSyncInterval != null && _cmbSyncInterval.Visible)
            {
                int intW = Math.Max((int)Math.Round(108f * s), UiDraw.MeasureTextForControl(_cmbSyncInterval, "每 12 小时", _cmbSyncInterval.Font, new Size(240, schedH), singleFlags).Width + (int)Math.Round(34f * s));
                _cmbSyncInterval.Bounds = new Rectangle(sx, y, intW, schedH);
                sx = _cmbSyncInterval.Right + ctlGap;
            }

            if (_cmbSyncWeekday != null && _cmbSyncWeekday.Visible)
            {
                int wdW = Math.Max((int)Math.Round(82f * s), UiDraw.MeasureTextForControl(_cmbSyncWeekday, "周三", _cmbSyncWeekday.Font, new Size(200, schedH), singleFlags).Width + (int)Math.Round(34f * s));
                _cmbSyncWeekday.Bounds = new Rectangle(sx, y, wdW, schedH);
                sx = _cmbSyncWeekday.Right + ctlGap;
            }

            if (_dtpSyncTime != null && _dtpSyncTime.Visible)
            {
                int timeW = (int)Math.Round(92f * s);
                _dtpSyncTime.Bounds = new Rectangle(sx, y, timeW, schedH);
                sx = _dtpSyncTime.Right + ctlGap;
            }

            if (_lblSyncTimeTip != null)
            {
                int tipW = cardW - inPad - sx;
                _lblSyncTimeTip.Visible = tipW >= (int)Math.Round(80f * s);
                if (_lblSyncTimeTip.Visible)
                {
                    _lblSyncTimeTip.Bounds = new Rectangle(sx, y, tipW, schedH);
                }
            }

            y += schedH + (int)Math.Round(10f * s);
            if (_syncSchedDiv1 != null)
            {
                _syncSchedDiv1.Bounds = new Rectangle(inPad, y, innerW, 1);
                y += (int)Math.Round(10f * s);
            }

            if (_lblSyncStatus != null)
            {
                int statusH = UiDraw.MeasureLineHeight(_lblSyncStatus, _lblSyncStatus.Font, (int)Math.Round(22f * s));
                _lblSyncStatus.Bounds = new Rectangle(inPad, y, innerW, statusH);
                y = _lblSyncStatus.Bottom + (int)Math.Round(4f * s);
            }

            if (_lblSyncSummary != null)
            {
                int sumH = UiDraw.MeasureWrappedHeight(_lblSyncSummary, _lblSyncSummary.Text, _lblSyncSummary.Font, innerW, (int)Math.Round(40f * s));
                _lblSyncSummary.Bounds = new Rectangle(inPad, y, innerW, sumH);
                y = _lblSyncSummary.Bottom;
            }

            _cardSyncSchedule.Height = y + (int)Math.Round(12f * s);
            curY = _cardSyncSchedule.Bottom + gap;
        }

        private void LayoutDiagPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int headerH = ModernCard.GetHeaderHeight(s);
            int btnGap = (int)Math.Round(10f * s);
            int rowGap = (int)Math.Round(10f * s);
            int btnH = Math.Max((int)Math.Round(34f * s), UiDraw.MeasureLineHeight(_btnRestart, _btnRestart.Font, 28) + (int)Math.Round(10f * s));
            int btnW = Math.Max(100, (innerW - btnGap * 2) / 3);
            int row1Y = Math.Max((int)Math.Round(46f * s), headerH + (int)Math.Round(12f * s));
            int row2Y = row1Y + btnH + rowGap;

            _cardDiagOps.Location = new Point(padX, curY);
            _cardDiagOps.Width = cardW;

            if (_btnAboutLicense != null)
            {
                int hdrBtnY, hdrBtnH;
                ModernCard.ComputeHeaderControlLayout(headerH, (int)Math.Round(25f * s), out hdrBtnY, out hdrBtnH);
                int aboutW = Math.Max((int)Math.Round(124f * s), UiDraw.MeasureTextForControl(_btnAboutLicense, _btnAboutLicense.Text ?? "", _btnAboutLicense.Font, new Size(280, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
                _btnAboutLicense.Bounds = new Rectangle(cardW - inPad - aboutW, hdrBtnY, aboutW, hdrBtnH);
            }

            ModernButton[] row1 = new ModernButton[] { _btnRestart, _btnFixAcl, _btnOpenLogs };
            ModernButton[] row2 = new ModernButton[] { _btnOpenUser, _btnOfficialSettings, _btnImportBackup };
            for (int i = 0; i < 3; i++)
            {
                int x = inPad + i * (btnW + btnGap);
                int w = (i == 2) ? (cardW - inPad - x) : btnW;
                if (row1[i] != null) row1[i].Bounds = new Rectangle(x, row1Y, w, btnH);
                if (row2[i] != null) row2[i].Bounds = new Rectangle(x, row2Y, w, btnH);
            }

            if (_diagDiv != null)
            {
                int divY = row2Y + btnH + (int)Math.Round(12f * s);
                _diagDiv.Bounds = new Rectangle(inPad, divY, innerW, 1);
            }

            if (_lblDiagRootNote != null)
            {
                int noteY = (_diagDiv != null ? _diagDiv.Bottom : (row2Y + btnH)) + (int)Math.Round(11f * s);
                int migW = 0;
                int migH = Math.Max((int)Math.Round(32f * s), UiDraw.MeasureLineHeight(_btnMigrateUserData, _btnMigrateUserData.Font, 26) + (int)Math.Round(10f * s));
                if (_btnMigrateUserData != null)
                {
                    migW = Math.Max((int)Math.Round(148f * s), UiDraw.MeasureTextForControl(_btnMigrateUserData, _btnMigrateUserData.Text ?? "", _btnMigrateUserData.Font, new Size(300, migH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
                }
                int noteW = Math.Max(140, innerW - (migW > 0 ? (migW + (int)Math.Round(14f * s)) : 0));
                int noteH = UiDraw.MeasureWrappedHeight(_lblDiagRootNote, _lblDiagRootNote.Text, _lblDiagRootNote.Font, noteW, (int)Math.Round(36f * s));
                _lblDiagRootNote.Bounds = new Rectangle(inPad, noteY, noteW, noteH);
                if (_btnMigrateUserData != null)
                {
                    int migY = noteY + Math.Max(0, (noteH - migH) / 2);
                    _btnMigrateUserData.Bounds = new Rectangle(cardW - inPad - migW, migY, migW, migH);
                }
                int bottomMark = (_btnMigrateUserData != null) ? Math.Max(_lblDiagRootNote.Bottom, _btnMigrateUserData.Bottom) : _lblDiagRootNote.Bottom;
                _cardDiagOps.Height = bottomMark + (int)Math.Round(14f * s);
            }
            curY = _cardDiagOps.Bottom + gap;

            // Danger Uninstall Card
            _cardDiagUninstall.Location = new Point(padX, curY);
            _cardDiagUninstall.Width = cardW;
            int uY = headerH + (int)Math.Round(12f * s);
            if (_lblUninstDesc != null)
            {
                int uDescH = UiDraw.MeasureWrappedHeight(_lblUninstDesc, _lblUninstDesc.Text, _lblUninstDesc.Font, innerW, (int)Math.Round(42f * s));
                _lblUninstDesc.Bounds = new Rectangle(inPad, uY, innerW, uDescH);
                uY = _lblUninstDesc.Bottom + (int)Math.Round(14f * s);
            }
            if (_btnUninstall != null)
            {
                int uBtnH = Math.Max((int)Math.Round(36f * s), UiDraw.MeasureLineHeight(_btnUninstall, _btnUninstall.Font, 28) + (int)Math.Round(12f * s));
                int uBtnW = Math.Max((int)Math.Round(240f * s), UiDraw.MeasureTextForControl(_btnUninstall, _btnUninstall.Text ?? "", _btnUninstall.Font, new Size(480, uBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(28f * s));
                _btnUninstall.Bounds = new Rectangle(inPad, uY, Math.Min(innerW, uBtnW), uBtnH);
                _cardDiagUninstall.Height = _btnUninstall.Bottom + (int)Math.Round(16f * s);
            }
            else
            {
                _cardDiagUninstall.Height = uY + (int)Math.Round(16f * s);
            }
            curY = _cardDiagUninstall.Bottom + gap;
        }
    }
}
