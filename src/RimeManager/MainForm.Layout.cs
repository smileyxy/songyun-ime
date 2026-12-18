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
                        lblT.Height = TextRenderer.MeasureText(lblT.Text, lblT.Font, new Size(cardW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(3f * s);
                        lblS.Location = new Point(padX, lblT.Bottom + (int)Math.Round(3f * s));
                        lblS.Width = cardW;
                        lblS.Height = TextRenderer.MeasureText(lblS.Text, lblS.Font, new Size(cardW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(2f * s);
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

        private void LayoutOverviewPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int colGap = (int)Math.Round(18f * s);
            int colW = Math.Max(100, (innerW - colGap) / 2);

            _cardStatus.Location = new Point(padX, curY);
            _cardStatus.Width = cardW;
            _lblWeaselVer.Width = colW;
            _lblGramVer.Width = colW;
            _lblIceVer.Location = new Point(inPad + colW + colGap, _lblIceVer.Top);
            _lblIceVer.Width = innerW - colW - colGap;
            _lblLastUpdate.Location = new Point(inPad + colW + colGap, _lblLastUpdate.Top);
            _lblLastUpdate.Width = innerW - colW - colGap;
            curY = _cardStatus.Bottom + gap;

            _cardUpdate.Location = new Point(padX, curY);
            _cardUpdate.Width = cardW;
            int headerH = ModernCard.GetHeaderHeight(s);
            int hdrBtnY, hdrBtnH;
            ModernCard.ComputeHeaderControlLayout(headerH, (int)Math.Round(25f * s), out hdrBtnY, out hdrBtnH);

            Size chkSz = TextRenderer.MeasureText(_btnCheckUpdate.Text ?? "", _btnCheckUpdate.Font, new Size(400, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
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
                Size upgSz = TextRenderer.MeasureText(_btnUpgradeWeasel.Text ?? "", _btnUpgradeWeasel.Font, new Size(400, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int upgW = Math.Max((int)Math.Round(84f * s), upgSz.Width + (int)Math.Round(22f * s));
                int upgX = rightBound - (int)Math.Round(8f * s) - upgW;
                _btnUpgradeWeasel.Bounds = new Rectangle(upgX, hdrBtnY, upgW, hdrBtnH);
                rightBound = upgX;
            }

            if (_btnUpgradeSuite != null && _btnUpgradeSuite.Visible)
            {
                Size suiteSz = TextRenderer.MeasureText(_btnUpgradeSuite.Text ?? "", _btnUpgradeSuite.Font, new Size(400, hdrBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int suiteW = Math.Max((int)Math.Round(88f * s), suiteSz.Width + (int)Math.Round(22f * s));
                int suiteX = rightBound - (int)Math.Round(8f * s) - suiteW;
                _btnUpgradeSuite.Bounds = new Rectangle(suiteX, hdrBtnY, suiteW, hdrBtnH);
                rightBound = suiteX;
            }

            if (_pnlUpdateStatusPill != null)
            {
                using (var hdrTitleFont = new Font(_cardUpdate.Font.FontFamily, _cardUpdate.Font.Size * 0.92f, FontStyle.Bold))
                {
                    Size hdrTitleSz = TextRenderer.MeasureText(_cardUpdate.HeaderTitle ?? "", hdrTitleFont, new Size(600, headerH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int pillLeft = inPad + hdrTitleSz.Width + (int)Math.Round(10f * s);
                    int availPillW = rightBound - (int)Math.Round(10f * s) - pillLeft;
                    Font pillFnt = GetUpdatePillFont(_cardUpdate.Font);
                    Size pillTxtSz = TextRenderer.MeasureText(_updateStatusText ?? "", pillFnt, new Size(400, headerH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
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
            int uTitleH = (int)Math.Round(19f * s);
            int uSubH = (int)Math.Round(17f * s);
            int uRowGap = (int)Math.Round(9f * s);
            int uTogW = (int)Math.Round(40f * s);
            int uTogH = (int)Math.Round(22f * s);

            int uTxt1W = Math.Max(140, innerW - uTogW - (int)Math.Round(14f * s));
            _lblWeeklyTitle.Bounds = new Rectangle(inPad, yUpd, uTxt1W, uTitleH);
            _lblWeeklySub.Bounds = new Rectangle(inPad, yUpd + uTitleH + (int)Math.Round(2f * s), uTxt1W, uSubH);
            _chkWeeklyAutoUpdate.Bounds = new Rectangle(cardW - inPad - uTogW, yUpd + (int)Math.Round(7f * s), uTogW, uTogH);
            yUpd = _lblWeeklySub.Bottom;

            if (_cmbUpdateFreq != null && _cmbUpdateFreq.Visible)
            {
                yUpd += (int)Math.Round(7f * s);
                int schedH = (int)Math.Round(28f * s);
                int ctlGap = (int)Math.Round(8f * s);
                int sx = inPad;

                if (_lblUpdateSchedCap != null && _lblUpdateSchedCap.Visible)
                {
                    int capW = TextRenderer.MeasureText(_lblUpdateSchedCap.Text ?? "", _lblUpdateSchedCap.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(4f * s);
                    _lblUpdateSchedCap.Bounds = new Rectangle(sx, yUpd, capW, schedH);
                    sx = _lblUpdateSchedCap.Right + (int)Math.Round(2f * s);
                }

                int freqW = Math.Max((int)Math.Round(84f * s), TextRenderer.MeasureText("每月", _cmbUpdateFreq.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
                _cmbUpdateFreq.Bounds = new Rectangle(sx, yUpd, freqW, schedH);
                sx = _cmbUpdateFreq.Right + ctlGap;

                if (_cmbUpdateDay != null && _cmbUpdateDay.Visible)
                {
                    bool isMon = (_cmbUpdateFreq.SelectedIndex == 2);
                    int dayW = isMon
                        ? Math.Max((int)Math.Round(108f * s), TextRenderer.MeasureText("每月 28 日", _cmbUpdateDay.Font, new Size(240, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s))
                        : Math.Max((int)Math.Round(82f * s), TextRenderer.MeasureText("周三", _cmbUpdateDay.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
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
                    int applyW = Math.Max((int)Math.Round(86f * s), TextRenderer.MeasureText("应用计划", _btnApplyUpdateSched.Font, new Size(240, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(24f * s));
                    _btnApplyUpdateSched.Bounds = new Rectangle(cardW - inPad - applyW, yUpd, applyW, schedH);
                }
                yUpd += schedH;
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
                        Size sSz = TextRenderer.MeasureText(_segMirrorMode.Items[si] ?? "", segBold, new Size(400, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        if (sSz.Width > maxSegTxtW) maxSegTxtW = sSz.Width;
                    }
                }
            }
            int segW = Math.Min(innerW / 2, Math.Max((int)Math.Round(228f * s), (maxSegTxtW + (int)Math.Round(22f * s)) * 3 + (int)Math.Round(8f * s)));
            int segH = (int)Math.Round(28f * s);
            int uTxt2W = Math.Max(120, innerW - segW - (int)Math.Round(14f * s));
            _lblMirrorTitle.Bounds = new Rectangle(inPad, yUpd, uTxt2W, uTitleH);
            _lblMirrorSub.Bounds = new Rectangle(inPad, yUpd + uTitleH + (int)Math.Round(2f * s), uTxt2W, uSubH);
            _segMirrorMode.Bounds = new Rectangle(cardW - inPad - segW, yUpd + (int)Math.Round(5f * s), segW, segH);
            yUpd = _lblMirrorSub.Bottom;

            if (_txtCustomMirror != null && _txtCustomMirror.Visible)
            {
                yUpd += (int)Math.Round(8f * s);
                int boxH = (int)Math.Round(30f * s);
                Size cSz = TextRenderer.MeasureText(_lblCustomMirror.Text ?? "", _lblCustomMirror.Font, new Size(400, boxH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int lblCW = cSz.Width + (int)Math.Round(8f * s);
                _lblCustomMirror.Bounds = new Rectangle(inPad, yUpd, lblCW, boxH);
                int inpX = _lblCustomMirror.Right + (int)Math.Round(6f * s);
                _txtCustomMirror.Bounds = new Rectangle(inpX, yUpd, Math.Max(120, cardW - inPad - inpX), boxH);
                yUpd = _txtCustomMirror.Bottom;
            }

            _cardUpdate.Height = yUpd + (int)Math.Round(11f * s);
            curY = _cardUpdate.Bottom + gap;

            _cardOverviewOps.Location = new Point(padX, curY);
            _cardOverviewOps.Width = cardW;
            int btnGap = (int)Math.Round(10f * s);
            int opBtnW = Math.Max(80, (innerW - btnGap * 3) / 4);
            ModernButton[] ops = new ModernButton[] { _btnOverviewSync, _btnPhrase, _btnOverviewRestart, _btnBackupConfig };
            for (int i = 0; i < ops.Length; i++)
            {
                ops[i].Left = inPad + i * (opBtnW + btnGap);
                ops[i].Width = (i == ops.Length - 1) ? (cardW - inPad - ops[i].Left) : opBtnW;
            }
            curY = _cardOverviewOps.Bottom + gap;
        }

        private void LayoutPerfPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int gridGap = (int)Math.Round(12f * s);
            int tileW = Math.Max(140, (innerW - gridGap) / 2);

            _cardPerfPresets.Location = new Point(padX, curY);
            _cardPerfPresets.Width = cardW;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int x = inPad + col * (tileW + gridGap);
                _presetCards[i].Left = x;
                _presetCards[i].Width = (col == 1) ? (cardW - inPad - x) : tileW;
            }
            curY = _cardPerfPresets.Bottom + gap;

            if (_cardPerfGrammar != null)
            {
                _cardPerfGrammar.Location = new Point(padX, curY);
                _cardPerfGrammar.Width = cardW;
                int gHdrH = ModernCard.GetHeaderHeight(s);
                int gBtnY, gBtnH;
                ModernCard.ComputeHeaderControlLayout(gHdrH, (int)Math.Round(25f * s), out gBtnY, out gBtnH);
                if (_btnGrammarInstall != null)
                {
                    int iw = Math.Max((int)Math.Round(168f * s), TextRenderer.MeasureText(_btnGrammarInstall.Text ?? "", _btnGrammarInstall.Font, new Size(320, gBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
                    _btnGrammarInstall.Bounds = new Rectangle(cardW - inPad - iw, gBtnY, iw, gBtnH);
                }
                if (_btnGrammarRemove != null)
                {
                    int rw = Math.Max((int)Math.Round(126f * s), TextRenderer.MeasureText(_btnGrammarRemove.Text ?? "", _btnGrammarRemove.Font, new Size(320, gBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
                    _btnGrammarRemove.Bounds = new Rectangle(cardW - inPad - rw, gBtnY, rw, gBtnH);
                }
                int gTop = gHdrH + (int)Math.Round(10f * s);
                int gTogW = (int)Math.Round(40f * s);
                int gTogH = (int)Math.Round(22f * s);
                int gTitleH = (int)Math.Round(20f * s);
                int gSubH = (int)Math.Round(18f * s);
                int gTxtW = Math.Max(120, innerW - gTogW - (int)Math.Round(14f * s));
                if (_lblGramCardTitle != null) _lblGramCardTitle.Bounds = new Rectangle(inPad, gTop, gTxtW, gTitleH);
                if (_lblGramCardSub != null) _lblGramCardSub.Bounds = new Rectangle(inPad, gTop + gTitleH + (int)Math.Round(2f * s), gTxtW, gSubH);
                if (_chkGrammarEnabled != null) _chkGrammarEnabled.Bounds = new Rectangle(cardW - inPad - gTogW, gTop + (int)Math.Round(8f * s), gTogW, gTogH);
                _cardPerfGrammar.Height = (_lblGramCardSub != null ? _lblGramCardSub.Bottom : (gTop + gTitleH + gSubH)) + (int)Math.Round(10f * s);
                curY = _cardPerfGrammar.Bottom + gap;
            }

            _cardPerfAdv.Location = new Point(padX, curY);
            _cardPerfAdv.Width = cardW;
            if (_btnTogglePerfAdv != null)
            {
                int perfHdrH = ModernCard.GetHeaderHeight(s);
                int advBtnY, advBtnH;
                ModernCard.ComputeHeaderControlLayout(perfHdrH, (int)Math.Round(25f * s), out advBtnY, out advBtnH);
                int advBtnW = Math.Max((int)Math.Round(124f * s), TextRenderer.MeasureText(_btnTogglePerfAdv.Text ?? "", _btnTogglePerfAdv.Font, new Size(300, advBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
                _btnTogglePerfAdv.Bounds = new Rectangle(cardW - inPad - advBtnW, advBtnY, advBtnW, advBtnH);
            }
            if (!_advPerfExpanded)
            {
                if (_lblPerfAdvCollapsed != null)
                {
                    _lblPerfAdvCollapsed.Visible = true;
                    _lblPerfAdvCollapsed.Location = new Point(inPad, (int)Math.Round(46f * s));
                    _lblPerfAdvCollapsed.Width = innerW;
                }
                if (_pnlPerfAdvBody != null) _pnlPerfAdvBody.Visible = false;
                _cardPerfAdv.Height = (int)Math.Round(82f * s);
            }
            else
            {
                if (_lblPerfAdvCollapsed != null) _lblPerfAdvCollapsed.Visible = false;
                if (_pnlPerfAdvBody != null)
                {
                    _pnlPerfAdvBody.Visible = true;
                    _pnlPerfAdvBody.Location = new Point(inPad, (int)Math.Round(46f * s));
                    int bodyH = LayoutPerfAdvBody(innerW, s);
                    _pnlPerfAdvBody.Size = new Size(innerW, bodyH);
                    _cardPerfAdv.Height = _pnlPerfAdvBody.Top + bodyH + inPad;
                }
            }
            curY = _cardPerfAdv.Bottom + gap;
        }

        private int LayoutPerfAdvBody(int innerW, float s)
        {
            int capW = (int)Math.Round(86f * s);
            int capGap = (int)Math.Round(6f * s);
            int segH = (int)Math.Round(30f * s);
            int rowGap = (int)Math.Round(8f * s);
            int y = 0;

            _lblPipelineCaption.Location = new Point(0, y + (int)Math.Round(2f * s));
            _lblPipelineCaption.Size = new Size(capW, (int)Math.Round(26f * s));
            _segEnginePipeline.Location = new Point(capW + capGap, y);
            _segEnginePipeline.Size = new Size(Math.Max(160, innerW - capW - capGap), segH);
            y += segH + rowGap;

            _lblDictScaleCaption.Location = new Point(0, y + (int)Math.Round(2f * s));
            _lblDictScaleCaption.Size = new Size(capW, (int)Math.Round(26f * s));
            _segDictScale.Location = new Point(capW + capGap, y);
            _segDictScale.Size = new Size(Math.Max(160, innerW - capW - capGap), segH);
            y += segH + (int)Math.Round(10f * s);

            _perfDiv1.Location = new Point(0, y);
            _perfDiv1.Size = new Size(innerW, 1);
            y += (int)Math.Round(10f * s);

            LayoutDualLineRow(_lblRadicalTitle, _lblRadicalSub, _chkRadicalLookup, innerW, s, ref y);
            LayoutDualLineRow(_lblTradTitle, _lblTradSub, _chkTraditionalize, innerW, s, ref y);
            LayoutDualLineRow(_lblSuperAbbrevTitle, _lblSuperAbbrevSub, _chkSuperAbbrev, innerW, s, ref y);
            LayoutDualLineRow(_lblWordCompTitle, _lblWordCompSub, _chkWordCompletion, innerW, s, ref y);
            LayoutDualLineRow(_lblTypoTolTitle, _lblTypoTolSub, _chkTypoTolerance, innerW, s, ref y);

            _perfDiv2.Location = new Point(0, y + (int)Math.Round(4f * s));
            _perfDiv2.Size = new Size(innerW, 1);
            y += (int)Math.Round(14f * s);

            LayoutDualLineRow(_lblContextualTitle, _lblContextualSub, _chkContextual, innerW, s, ref y);

            int sldCapW = (int)Math.Round(176f * s);
            int sldH = (int)Math.Round(28f * s);
            int sldW = Math.Max(140, innerW - sldCapW - capGap);
            LayoutSliderRow(_lblCollocCaption, _sldCollocMax, sldCapW, sldW, capGap, sldH, s, ref y);
            LayoutSliderRow(_lblHomoPCaption, _sldMaxHomophones, sldCapW, sldW, capGap, sldH, s, ref y);
            LayoutSliderRow(_lblHomoGCaption, _sldMaxHomographs, sldCapW, sldW, capGap, sldH, s, ref y);

            _perfDiv3.Location = new Point(0, y + (int)Math.Round(4f * s));
            _perfDiv3.Size = new Size(innerW, 1);
            y += (int)Math.Round(14f * s);

            _lblDiskHint.Location = new Point(0, y);
            _lblDiskHint.Size = new Size(innerW, (int)Math.Round(22f * s));
            y += (int)Math.Round(28f * s);

            LayoutDualLineRow(_lblWarmupTitle, _lblWarmupSub, _chkWarmupCache, innerW, s, ref y);
            LayoutDualLineRow(_lblHighPrioTitle, _lblHighPrioSub, _chkHighPriority, innerW, s, ref y);
            LayoutDualLineRow(_lblSlimFontTitle, _lblSlimFontSub, _chkSlimFontChain, innerW, s, ref y);

            y += (int)Math.Round(6f * s);
            int btnW = (int)Math.Round(146f * s);
            int btnH = (int)Math.Round(30f * s);
            _btnWarmupNow.Location = new Point(0, y);
            _btnWarmupNow.Size = new Size(btnW, btnH);
            _lblWarmupBtnHint.Location = new Point(btnW + (int)Math.Round(12f * s), y + (int)Math.Round(4f * s));
            _lblWarmupBtnHint.Size = new Size(Math.Max(60, innerW - btnW - (int)Math.Round(12f * s)), (int)Math.Round(22f * s));
            return y + btnH + (int)Math.Round(4f * s);
        }

        private static void LayoutDualLineRow(Label lblTitle, Label lblSub, ModernToggle toggle, int innerW, float s, ref int y)
        {
            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int titleH = (int)Math.Round(20f * s);
            int subH = (int)Math.Round(18f * s);
            int textW = Math.Max(100, innerW - togW - (int)Math.Round(14f * s));

            lblTitle.Location = new Point(0, y);
            lblTitle.Size = new Size(textW, titleH);
            lblSub.Location = new Point(0, y + titleH + (int)Math.Round(1f * s));
            lblSub.Size = new Size(textW, subH);
            toggle.Location = new Point(innerW - togW - 2, y + (int)Math.Round(9f * s));
            toggle.Size = new Size(togW, togH);
            y += titleH + subH + (int)Math.Round(11f * s);
        }

        private static void LayoutSliderRow(Label caption, ModernSlider slider, int capW, int sliderW, int gap, int h, float s, ref int y)
        {
            caption.Location = new Point(0, y + (int)Math.Round(2f * s));
            caption.Size = new Size(capW, (int)Math.Round(24f * s));
            slider.Location = new Point(capW + gap, y);
            slider.Size = new Size(sliderW, h);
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
            int chipH = (int)Math.Round(28f * s);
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
                    _skinChips[i].Location = new Point(cx, cy);
                    _skinChips[i].Size = new Size(cw, chipH);
                    cx += cw + chipGap;
                }
            }
            _cardStyleSkins.Height = cy + chipH + chipPadY;
            curY = _cardStyleSkins.Bottom + styleGap;

            _cardStyleVisual.Location = new Point(padX, curY);
            _cardStyleVisual.Width = cardW;

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int y = (int)Math.Round(42f * s);

            int segGap = (int)Math.Round(6f * s);
            int colGap = (int)Math.Round(20f * s);
            int segH = (int)Math.Round(28f * s);
            int sldH = (int)Math.Round(26f * s);
            int capH = (int)Math.Round(24f * s);

            int capW = (int)Math.Round(38f * s);
            Label[] styleCaps = new Label[]
            {
                _lblLabelFmt, _lblHoverType, _lblOrient, _lblPageSz,
                _lblFontCaption, _lblCornerCaption, _lblShadowCaption, _lblPaddingCaption
            };
            for (int i = 0; i < styleCaps.Length; i++)
            {
                if (styleCaps[i] != null)
                {
                    int w = TextRenderer.MeasureText(styleCaps[i].Text, styleCaps[i].Font, new Size(200, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(6f * s);
                    if (w > capW) capW = w;
                }
            }

            int halfW = Math.Max(160, (innerW - colGap) / 2);
            int col1X = inPad;
            int ctl1X = col1X + capW + segGap;
            int ctl1W = Math.Max(110, halfW - capW - segGap);
            int col2X = inPad + halfW + colGap;
            int ctl2X = col2X + capW + segGap;
            int ctl2W = Math.Max(110, cardW - inPad - ctl2X);

            // Row 1: 序号 | 悬停
            _lblLabelFmt.Location = new Point(col1X, y + (segH - capH) / 2);
            _lblLabelFmt.Size = new Size(capW, capH);
            _segLabelFmt.Location = new Point(ctl1X, y);
            _segLabelFmt.Size = new Size(ctl1W, segH);

            _lblHoverType.Location = new Point(col2X, y + (segH - capH) / 2);
            _lblHoverType.Size = new Size(capW, capH);
            _segHoverType.Location = new Point(ctl2X, y);
            _segHoverType.Size = new Size(ctl2W, segH);
            y += segH + (int)Math.Round(7f * s);

            // Row 2: 排列 | 候选
            _lblOrient.Location = new Point(col1X, y + (segH - capH) / 2);
            _lblOrient.Size = new Size(capW, capH);
            _segHorizontal.Location = new Point(ctl1X, y);
            _segHorizontal.Size = new Size(ctl1W, segH);

            _lblPageSz.Location = new Point(col2X, y + (segH - capH) / 2);
            _lblPageSz.Size = new Size(capW, capH);
            _segPageSize.Location = new Point(ctl2X, y);
            _segPageSize.Size = new Size(ctl2W, segH);
            y += segH + (int)Math.Round(9f * s);

            if (_styleMidDivider != null)
            {
                _styleMidDivider.Location = new Point(inPad, y);
                _styleMidDivider.Size = new Size(innerW, 1);
            }
            y += (int)Math.Round(10f * s);

            // Row 3: 字号 | 圆角
            _lblFontCaption.Location = new Point(col1X, y + (sldH - capH) / 2);
            _lblFontCaption.Size = new Size(capW, capH);
            _sldFontPoint.Location = new Point(ctl1X, y);
            _sldFontPoint.Size = new Size(ctl1W, sldH);

            _lblCornerCaption.Location = new Point(col2X, y + (sldH - capH) / 2);
            _lblCornerCaption.Size = new Size(capW, capH);
            _sldCornerRadius.Location = new Point(ctl2X, y);
            _sldCornerRadius.Size = new Size(ctl2W, sldH);
            y += sldH + (int)Math.Round(6f * s);

            // Row 4: 阴影 | 边距
            int row4H = Math.Max(sldH, segH);
            _lblShadowCaption.Location = new Point(col1X, y + (row4H - capH) / 2);
            _lblShadowCaption.Size = new Size(capW, capH);
            _sldShadowRadius.Location = new Point(ctl1X, y + (row4H - sldH) / 2);
            _sldShadowRadius.Size = new Size(ctl1W, sldH);

            _lblPaddingCaption.Location = new Point(col2X, y + (row4H - capH) / 2);
            _lblPaddingCaption.Size = new Size(capW, capH);
            _segPaddingPreset.Location = new Point(ctl2X, y + (row4H - segH) / 2);
            _segPaddingPreset.Size = new Size(ctl2W, segH);
            y += row4H + (int)Math.Round(9f * s);

            _styleDivider.Location = new Point(inPad, y);
            _styleDivider.Size = new Size(innerW, 1);
            y += (int)Math.Round(10f * s);

            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int txtW = Math.Max(120, innerW - togW - (int)Math.Round(14f * s));
            int titleH = (int)Math.Round(19f * s);
            int subH = (int)Math.Round(17f * s);

            _lblInlineTitle.Location = new Point(inPad, y);
            _lblInlineTitle.Size = new Size(txtW, titleH);
            _lblInlineSub.Location = new Point(inPad, y + titleH + (int)Math.Round(1f * s));
            _lblInlineSub.Size = new Size(txtW, subH);
            _chkInlinePreedit.Size = new Size(togW, togH);
            _chkInlinePreedit.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(7f * s));
            y = _lblInlineSub.Bottom + (int)Math.Round(8f * s);

            _lblEmojiTitle.Location = new Point(inPad, y);
            _lblEmojiTitle.Size = new Size(txtW, titleH);
            _lblEmojiSub.Location = new Point(inPad, y + titleH + (int)Math.Round(1f * s));
            _lblEmojiSub.Size = new Size(txtW, subH);
            _chkEmoji.Size = new Size(togW, togH);
            _chkEmoji.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(7f * s));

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
                    _companionCards[i].Location = new Point(x, curY);
                    _companionCards[i].Size = new Size(w, tileH);
                }
            }
            curY += tileH + (int)Math.Round(8f * s);

            _cardCompanionList.Location = new Point(padX, curY);
            _cardCompanionList.Width = cardW;

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int y = (int)Math.Round(7f * s);
            int titleH = (int)Math.Round(18f * s);
            int subH = (int)Math.Round(17f * s);
            int rowGap = (int)Math.Round(3f * s);
            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int ctlGap = (int)Math.Round(10f * s);

            int btnPopW = (int)Math.Round(116f * s);
            int btnPopH = (int)Math.Round(26f * s);
            int txt1W = Math.Max(140, innerW - btnPopW - (int)Math.Round(14f * s));
            _lblCompPopTitle.Location = new Point(inPad, y);
            _lblCompPopTitle.Size = new Size(txt1W, titleH);
            _lblCompPopSub.Location = new Point(inPad, y + titleH);
            _lblCompPopSub.Size = new Size(txt1W, subH);
            _btnOpenQuickPopover.Size = new Size(btnPopW, btnPopH);
            _btnOpenQuickPopover.Location = new Point(cardW - inPad - btnPopW, y + (int)Math.Round(3f * s));
            y = _lblCompPopSub.Bottom + rowGap;

            _compDiv1.Location = new Point(inPad, y);
            _compDiv1.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int txt2W = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
            _lblCompanionAutoStart.Location = new Point(inPad, y);
            _lblCompanionAutoStart.Size = new Size(txt2W, titleH);
            _lblCompanionAutoSub.Location = new Point(inPad, y + titleH);
            _lblCompanionAutoSub.Size = new Size(txt2W, subH);
            _chkCompanionAutoStart.Size = new Size(togW, togH);
            _chkCompanionAutoStart.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(5f * s));
            y = _lblCompanionAutoSub.Bottom + rowGap;

            _compDiv2.Location = new Point(inPad, y);
            _compDiv2.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int btnRstW = (int)Math.Round(108f * s);
            int btnRstH = (int)Math.Round(25f * s);
            int txt3W = Math.Max(140, innerW - btnRstW - ctlGap - togW - (int)Math.Round(14f * s));
            _lblPetEdgeDock.Location = new Point(inPad, y);
            _lblPetEdgeDock.Size = new Size(txt3W, titleH);
            _lblPetEdgeDockSub.Location = new Point(inPad, y + titleH);
            _lblPetEdgeDockSub.Size = new Size(txt3W, subH);
            _chkPetEdgeDock.Size = new Size(togW, togH);
            _chkPetEdgeDock.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(5f * s));
            _btnResetPetPos.Size = new Size(btnRstW, btnRstH);
            _btnResetPetPos.Location = new Point(_chkPetEdgeDock.Left - ctlGap - btnRstW, y + (int)Math.Round(3f * s));
            y = _lblPetEdgeDockSub.Bottom + rowGap;

            _compDiv3.Location = new Point(inPad, y);
            _compDiv3.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int sldW = Math.Min((int)Math.Round(232f * s), Math.Max((int)Math.Round(160f * s), innerW / 2));
            int sldSizeH = (int)Math.Round(25f * s);
            int txt4W = Math.Max(140, innerW - sldW - (int)Math.Round(16f * s));
            _lblPetSizeTitle.Location = new Point(inPad, y);
            _lblPetSizeTitle.Size = new Size(txt4W, titleH);
            _lblPetSizeSub.Location = new Point(inPad, y + titleH);
            _lblPetSizeSub.Size = new Size(txt4W, subH);
            _sldPetSize.Size = new Size(sldW, sldSizeH);
            _sldPetSize.Location = new Point(cardW - inPad - sldW, y + (int)Math.Round(3f * s));
            y = _lblPetSizeSub.Bottom + rowGap;

            _compDiv4.Location = new Point(inPad, y);
            _compDiv4.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int swatchH = (int)Math.Round(23f * s);
            int swatchW = MeasureCompanionPillWidth(GetPetSyncSwatchText(), s, _cardCompanionList.Font);
            int txt5W = Math.Max(140, innerW - swatchW - ctlGap - togW - (int)Math.Round(14f * s));
            _lblPetSyncColorTitle.Location = new Point(inPad, y);
            _lblPetSyncColorTitle.Size = new Size(txt5W, titleH);
            _lblPetSyncColorSub.Location = new Point(inPad, y + titleH);
            _lblPetSyncColorSub.Size = new Size(txt5W, subH);
            _chkPetSyncSkinColor.Size = new Size(togW, togH);
            _chkPetSyncSkinColor.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(5f * s));
            _pnlPetSyncSwatch.Size = new Size(swatchW, swatchH);
            _pnlPetSyncSwatch.Location = new Point(_chkPetSyncSkinColor.Left - ctlGap - swatchW, y + (int)Math.Round(4f * s));
            _pnlPetSyncSwatch.Invalidate();
            y = _lblPetSyncColorSub.Bottom + rowGap;

            _compDiv5.Location = new Point(inPad, y);
            _compDiv5.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int cmbCostW = (int)Math.Round(148f * s);
            int cmbCostH = (int)Math.Round(25f * s);
            int txt6W = Math.Max(140, innerW - cmbCostW - (int)Math.Round(14f * s));
            _lblPetCostumeTitle.Location = new Point(inPad, y);
            _lblPetCostumeTitle.Size = new Size(txt6W, titleH);
            _lblPetCostumeSub.Location = new Point(inPad, y + titleH);
            _lblPetCostumeSub.Size = new Size(txt6W, subH);
            _cmbPetCostume.Size = new Size(cmbCostW, cmbCostH);
            _cmbPetCostume.Location = new Point(cardW - inPad - cmbCostW, y + (int)Math.Round(3f * s));
            y = _lblPetCostumeSub.Bottom + rowGap;

            _compDiv7.Location = new Point(inPad, y);
            _compDiv7.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int cmbFreqW = (int)Math.Round(210f * s);
            int cmbFreqH = (int)Math.Round(25f * s);
            int txt7W = Math.Max(140, innerW - cmbFreqW - (int)Math.Round(14f * s));
            _lblPetIdleFreqTitle.Location = new Point(inPad, y);
            _lblPetIdleFreqTitle.Size = new Size(txt7W, titleH);
            _lblPetIdleFreqSub.Location = new Point(inPad, y + titleH);
            _lblPetIdleFreqSub.Size = new Size(txt7W, subH);
            _cmbPetIdleFreq.Size = new Size(cmbFreqW, cmbFreqH);
            _cmbPetIdleFreq.Location = new Point(cardW - inPad - cmbFreqW, y + (int)Math.Round(3f * s));
            y = _lblPetIdleFreqSub.Bottom + rowGap;

            _compDiv6.Location = new Point(inPad, y);
            _compDiv6.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int festPillH = (int)Math.Round(23f * s);
            int festIdx = PetFestivalCalendar.ResolveTodayFestival();
            bool showFestPill = (_pnlPetFestPill != null && _pnlPetFestPill.Visible && festIdx >= 0);
            int festPillW = showFestPill ? MeasureCompanionPillWidth(PetFestivalCalendar.GetFestivalName(festIdx), s, _cardCompanionList.Font) : 0;
            int rightReserve8 = showFestPill ? (festPillW + ctlGap + togW) : togW;
            int txt8W = Math.Max(140, innerW - rightReserve8 - (int)Math.Round(14f * s));
            _lblPetFestTitle.Location = new Point(inPad, y);
            _lblPetFestTitle.Size = new Size(txt8W, titleH);
            _lblPetFestSub.Location = new Point(inPad, y + titleH);
            _lblPetFestSub.Size = new Size(txt8W, subH);
            _chkPetFestivalEgg.Size = new Size(togW, togH);
            _chkPetFestivalEgg.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(5f * s));
            if (showFestPill)
            {
                _pnlPetFestPill.Size = new Size(festPillW, festPillH);
                _pnlPetFestPill.Location = new Point(_chkPetFestivalEgg.Left - ctlGap - festPillW, y + (int)Math.Round(4f * s));
                _pnlPetFestPill.Invalidate();
            }
            y = _lblPetFestSub.Bottom + rowGap;

            _compDiv8.Location = new Point(inPad, y);
            _compDiv8.Size = new Size(innerW, 1);
            y += rowGap + 1;

            int txt9W = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
            _lblPetUpdateNotifyTitle.Location = new Point(inPad, y);
            _lblPetUpdateNotifyTitle.Size = new Size(txt9W, titleH);
            _lblPetUpdateNotifySub.Location = new Point(inPad, y + titleH);
            _lblPetUpdateNotifySub.Size = new Size(txt9W, subH);
            _chkPetUpdateNotify.Size = new Size(togW, togH);
            _chkPetUpdateNotify.Location = new Point(cardW - inPad - togW, y + (int)Math.Round(5f * s));

            _cardCompanionList.Height = _lblPetUpdateNotifySub.Bottom + (int)Math.Round(7f * s);
            curY = _cardCompanionList.Bottom + gap;
        }

        private void LayoutKeysPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;

            _cardKeysComposer.Location = new Point(padX, curY);
            _cardKeysComposer.Width = cardW;
            _shiftTipInlinePreview.Location = new Point(inPad, _sldAsciiTipDuration.Bottom + (int)Math.Round(10f * s));
            _shiftTipInlinePreview.Size = new Size(innerW, (int)Math.Round(48f * s));
            _cardKeysComposer.Height = _shiftTipInlinePreview.Bottom + inPad;
            curY = _cardKeysComposer.Bottom + gap;

            if (_cardKeysShortcuts != null)
            {
                _cardKeysShortcuts.Location = new Point(padX, curY);
                _cardKeysShortcuts.Width = cardW;
                if (_btnResetHotkeys != null)
                {
                    int hdrH = ModernCard.GetHeaderHeight(s);
                    int ry, rh;
                    ModernCard.ComputeHeaderControlLayout(hdrH, (int)Math.Round(25f * s), out ry, out rh);
                    int rw = Math.Max((int)Math.Round(116f * s),
                        TextRenderer.MeasureText(_btnResetHotkeys.Text ?? "", _btnResetHotkeys.Font, new Size(300, rh),
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
                    _btnResetHotkeys.Bounds = new Rectangle(cardW - inPad - rw, ry, rw, rh);
                }

                int colGap = (int)Math.Round(18f * s);
                int colW = Math.Max(160, (innerW - colGap) / 2);
                int rightColW = Math.Max(160, innerW - colW - colGap);
                int lblW = (int)Math.Round(96f * s);
                int ctlGapX = (int)Math.Round(6f * s);
                int ctlH = (int)Math.Round(28f * s);
                int rowStep = (int)Math.Round(36f * s);
                int y0 = (int)Math.Round(44f * s);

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
                            _lblShortcutCaptions[idx].Location = new Point(cx, ry + (int)Math.Round(1f * s));
                            _lblShortcutCaptions[idx].Size = new Size(lblW, ctlH - (int)Math.Round(2f * s));
                        }
                        Control ctl = rowControls[idx];
                        if (ctl != null)
                        {
                            ctl.Location = new Point(cx + lblW + ctlGapX, ry);
                            ctl.Size = new Size(Math.Max(90, cw - lblW - ctlGapX), ctlH);
                        }
                    }
                }
                int footY = y0 + 4 * rowStep;
                if (_lblShortcutsFooter != null)
                {
                    _lblShortcutsFooter.Location = new Point(inPad, footY);
                    _lblShortcutsFooter.Size = new Size(innerW, (int)Math.Round(20f * s));
                }
                _cardKeysShortcuts.Height = footY + (int)Math.Round(20f * s) + (int)Math.Round(10f * s);
                curY = _cardKeysShortcuts.Bottom + gap;
            }

            _cardKeysApps.Location = new Point(padX, curY);
            _cardKeysApps.Width = cardW;

            int tileGap = (int)Math.Round(10f * s);
            int tileW = Math.Max(110, (innerW - tileGap * 2) / 3);
            int tileH = (int)Math.Round(72f * s);
            int tileY = (int)Math.Round(46f * s);
            for (int i = 0; i < 3; i++)
            {
                int x = inPad + i * (tileW + tileGap);
                _cardAppPresets[i].Location = new Point(x, tileY);
                _cardAppPresets[i].Size = new Size(i == 2 ? (cardW - inPad - x) : tileW, tileH);
            }

            int divY = tileY + tileH + (int)Math.Round(10f * s);
            _appsDivider.Location = new Point(inPad, divY);
            _appsDivider.Size = new Size(innerW, 1);

            int barY = divY + (int)Math.Round(10f * s);
            int barH = (int)Math.Round(30f * s);
            int btnGap = (int)Math.Round(8f * s);
            int addW = (int)Math.Round(68f * s);
            int pickW = (int)Math.Round(152f * s);
            int txtW = Math.Max(120, innerW - addW - pickW - btnGap * 2);

            _txtCustomApp.Location = new Point(inPad, barY);
            _txtCustomApp.Size = new Size(txtW, barH);
            _btnAddCustomApp.Location = new Point(_txtCustomApp.Right + btnGap, barY);
            _btnAddCustomApp.Size = new Size(addW, barH);
            _btnPickRunningApp.Location = new Point(_btnAddCustomApp.Right + btnGap, barY);
            _btnPickRunningApp.Size = new Size(cardW - inPad - _btnPickRunningApp.Left, barH);

            int chipStartY = barY + barH + (int)Math.Round(12f * s);
            if (_appChips.Count == 0)
            {
                _lblNoCustomApps.Visible = true;
                _lblNoCustomApps.Location = new Point(inPad, chipStartY);
                _lblNoCustomApps.Size = new Size(innerW, (int)Math.Round(22f * s));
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
                int segW = (int)Math.Round(236f * s);
                int segH = (int)Math.Round(32f * s);
                _segToolsSubTab.Bounds = new Rectangle(padX + cardW - segW, (int)Math.Round(16f * s), segW, segH);
                if (page.Controls.Count >= 2 && page.Controls[0] is Label && page.Controls[1] is Label)
                {
                    Label lblT = (Label)page.Controls[0];
                    Label lblS = (Label)page.Controls[1];
                    int hdrW = Math.Max((int)Math.Round(160f * s), _segToolsSubTab.Left - padX - (int)Math.Round(14f * s));
                    lblT.Width = hdrW;
                    lblT.Height = TextRenderer.MeasureText(lblT.Text, lblT.Font, new Size(hdrW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(3f * s);
                    lblS.Location = new Point(padX, lblT.Bottom + (int)Math.Round(3f * s));
                    lblS.Width = hdrW;
                    lblS.Height = TextRenderer.MeasureText(lblS.Text, lblS.Font, new Size(hdrW, 200), TextFormatFlags.NoPadding).Height + (int)Math.Round(2f * s);
                    curY = Math.Max(curY, Math.Max(lblS.Bottom, _segToolsSubTab.Bottom) + (int)Math.Round(10f * s));
                }
            }

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;

            if (_toolsSubTabIndex == 0 && _cardPhraseQuickAdd != null && _cardPhraseList != null)
            {
                _cardPhraseQuickAdd.Location = new Point(padX, curY);
                _cardPhraseQuickAdd.Width = cardW;

                int rowY = (int)Math.Round(48f * s);
                int ctrlH = (int)Math.Round(30f * s);
                int gapX = (int)Math.Round(8f * s);
                int capPad = (int)Math.Round(2f * s);

                TextFormatFlags capFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                int capCodeW = TextRenderer.MeasureText(_lblPhraseCode.Text, _lblPhraseCode.Font, new Size(200, ctrlH), capFlags).Width + capPad;
                int capTextW = TextRenderer.MeasureText(_lblPhraseText.Text, _lblPhraseText.Font, new Size(200, ctrlH), capFlags).Width + capPad;
                int capRankW = TextRenderer.MeasureText(_lblPhraseRank.Text, _lblPhraseRank.Font, new Size(200, ctrlH), capFlags).Width + capPad;

                int codeBoxW = (int)Math.Round(82f * s);
                int rankBoxW = (int)Math.Round(114f * s);
                int addBtnW = (int)Math.Round(78f * s);

                int fixedW = capCodeW + codeBoxW + gapX + capTextW + gapX + capRankW + rankBoxW + gapX + addBtnW;
                int textBoxW = Math.Max((int)Math.Round(96f * s), innerW - fixedW);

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
                x += rankBoxW + gapX;

                _btnPhraseAdd.Bounds = new Rectangle(cardW - inPad - addBtnW, rowY, addBtnW, ctrlH);

                int nextY = rowY + ctrlH + (int)Math.Round(8f * s);
                if (_lblPhraseAddConflict != null && _lblPhraseAddConflict.Visible)
                {
                    _lblPhraseAddConflict.Bounds = new Rectangle(inPad, nextY, innerW, (int)Math.Round(18f * s));
                    nextY += (int)Math.Round(22f * s);
                }

                _phrasePreviewStrip.Bounds = new Rectangle(inPad, nextY, innerW, (int)Math.Round(34f * s));
                _cardPhraseQuickAdd.Height = _phrasePreviewStrip.Bottom + (int)Math.Round(12f * s);
                curY = _cardPhraseQuickAdd.Bottom + gap;

                _cardPhraseList.Location = new Point(padX, curY);
                _cardPhraseList.Width = cardW;

                int phraseHdrH = ModernCard.GetHeaderHeight(s);
                int hdrY, hdrCtrlH;
                ModernCard.ComputeHeaderControlLayout(phraseHdrH, (int)Math.Round(25f * s), out hdrY, out hdrCtrlH);
                int openW = Math.Max((int)Math.Round(100f * s), TextRenderer.MeasureText(_btnPhraseOpenFile.Text, _btnPhraseOpenFile.Font, new Size(240, hdrCtrlH), capFlags).Width + (int)Math.Round(20f * s));
                _btnPhraseOpenFile.Bounds = new Rectangle(cardW - inPad - openW, hdrY, openW, hdrCtrlH);

                int searchW = (int)Math.Round(176f * s);
                _txtPhraseSearch.Bounds = new Rectangle(_btnPhraseOpenFile.Left - (int)Math.Round(8f * s) - searchW, hdrY, searchW, hdrCtrlH);

                int listY = (int)Math.Round(48f * s);
                if (_pnlPhraseConflictBanner != null && _pnlPhraseConflictBanner.Visible)
                {
                    int banH = (int)Math.Round(34f * s);
                    _pnlPhraseConflictBanner.Bounds = new Rectangle(inPad, listY, innerW, banH);
                    int jumpW = Math.Max((int)Math.Round(112f * s), TextRenderer.MeasureText(_btnPhraseConflictJump.Text, _btnPhraseConflictJump.Font, new Size(200, 24), capFlags).Width + (int)Math.Round(18f * s));
                    int jumpH = (int)Math.Round(24f * s);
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
                int btnW = (int)Math.Round(146f * s);
                int btnH = (int)Math.Round(30f * s);
                _btnToolsSwitchEngine.Size = new Size(btnW, btnH);
                _btnToolsSwitchEngine.Location = new Point(cardW - inPad - btnW, (int)Math.Round(42f * s));
                _lblToolsNotice.Location = new Point(inPad, (int)Math.Round(42f * s));
                _lblToolsNotice.Size = new Size(Math.Max(120, _btnToolsSwitchEngine.Left - inPad - (int)Math.Round(12f * s)), (int)Math.Round(32f * s));
                _cardToolsNotice.Height = Math.Max(_btnToolsSwitchEngine.Bottom, _lblToolsNotice.Bottom) + (int)Math.Round(14f * s);
                curY = _cardToolsNotice.Bottom + gap;
            }

            _cardToolsList.Location = new Point(padX, curY);
            _cardToolsList.Width = cardW;
            if (_btnResetTools != null)
            {
                int toolsHdrH = ModernCard.GetHeaderHeight(s);
                int resetY, resetH;
                ModernCard.ComputeHeaderControlLayout(toolsHdrH, (int)Math.Round(25f * s), out resetY, out resetH);
                int resetW = Math.Max((int)Math.Round(116f * s), TextRenderer.MeasureText(_btnResetTools.Text ?? "", _btnResetTools.Font, new Size(300, resetH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s));
                _btnResetTools.Bounds = new Rectangle(cardW - inPad - resetW, resetY, resetW, resetH);
            }

            int y = (int)Math.Round(48f * s);
            if (_lblToolsDupWarn.Visible)
            {
                _lblToolsDupWarn.Location = new Point(inPad, y);
                _lblToolsDupWarn.Size = new Size(innerW, (int)Math.Round(22f * s));
                y += (int)Math.Round(28f * s);
            }

            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);
            int txtW = (int)Math.Round(76f * s);
            int txtH = (int)Math.Round(30f * s);
            int trigCapW = (int)Math.Round(66f * s);
            int ctrlGap = (int)Math.Round(8f * s);
            int titleH = (int)Math.Round(20f * s);
            int subH = (int)Math.Round(18f * s);

            int togX = cardW - inPad - togW - 2;
            int txtX = togX - ctrlGap - txtW;
            int trigCapX = txtX - (int)Math.Round(4f * s) - trigCapW;
            int leftW = Math.Max(120, trigCapX - inPad - (int)Math.Round(10f * s));

            for (int i = 0; i < _toolRows.Count; i++)
            {
                ToolRowWidgets r = _toolRows[i];
                r.LblTitle.Location = new Point(inPad, y);
                r.LblTitle.Size = new Size(leftW, titleH);
                r.LblSub.Location = new Point(inPad, y + titleH + (int)Math.Round(2f * s));
                r.LblSub.Size = new Size(leftW, subH);

                int ctrlMid = y + (int)Math.Round(6f * s);
                r.LblTrigCaption.Location = new Point(trigCapX, ctrlMid + (int)Math.Round(3f * s));
                r.LblTrigCaption.Size = new Size(trigCapW, (int)Math.Round(22f * s));
                r.TxtTrigger.Location = new Point(txtX, ctrlMid);
                r.TxtTrigger.Size = new Size(txtW, txtH);
                r.Toggle.Location = new Point(togX, ctrlMid + (int)Math.Round(3f * s));
                r.Toggle.Size = new Size(togW, togH);

                y += titleH + subH + (int)Math.Round(10f * s);
                if (r.Divider != null)
                {
                    r.Divider.Location = new Point(inPad, y);
                    r.Divider.Size = new Size(innerW, 1);
                    y += (int)Math.Round(10f * s);
                }
            }
            _cardToolsList.Height = y + (int)Math.Round(8f * s);
            curY = _cardToolsList.Bottom + gap;
        }

        private void LayoutSyncPage(int cardW, int padX, int gap, float s, ref int curY)
        {
            _cardSyncDevice.Location = new Point(padX, curY);
            _cardSyncDevice.Width = cardW;
            curY = _cardSyncDevice.Bottom + gap;

            ModernCard activeModeCard = _cardSyncFolder.Visible
                ? _cardSyncFolder
                : (_cardSyncWebDav.Visible ? _cardSyncWebDav : _cardSyncLocal);

            activeModeCard.Location = new Point(padX, curY);
            activeModeCard.Width = cardW;
            curY = activeModeCard.Bottom + gap;

            _cardSyncSchedule.Location = new Point(padX, curY);
            _cardSyncSchedule.Width = cardW;

            int inPad = (int)Math.Round(16f * s);
            int innerW = cardW - inPad * 2;
            int headerH = ModernCard.GetHeaderHeight(s);
            int y = headerH + (int)Math.Round(11f * s);
            int titleH = (int)Math.Round(19f * s);
            int subH = (int)Math.Round(17f * s);
            int togW = (int)Math.Round(40f * s);
            int togH = (int)Math.Round(22f * s);

            int txtW = Math.Max(140, innerW - togW - (int)Math.Round(14f * s));
            if (_lblDailySyncTitle != null) _lblDailySyncTitle.Bounds = new Rectangle(inPad, y, txtW, titleH);
            if (_lblDailySyncSub != null) _lblDailySyncSub.Bounds = new Rectangle(inPad, y + titleH + (int)Math.Round(2f * s), txtW, subH);
            if (_chkDailySync != null) _chkDailySync.Bounds = new Rectangle(cardW - inPad - togW, y + (int)Math.Round(7f * s), togW, togH);

            y = (_lblDailySyncSub != null ? _lblDailySyncSub.Bottom : (y + titleH + subH)) + (int)Math.Round(8f * s);
            int schedH = (int)Math.Round(28f * s);
            int ctlGap = (int)Math.Round(8f * s);
            int sx = inPad;

            if (_lblSyncSchedCap != null)
            {
                int capW = TextRenderer.MeasureText(_lblSyncSchedCap.Text ?? "", _lblSyncSchedCap.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(4f * s);
                _lblSyncSchedCap.Bounds = new Rectangle(sx, y, capW, schedH);
                sx = _lblSyncSchedCap.Right + (int)Math.Round(2f * s);
            }

            if (_cmbSyncFreq != null)
            {
                int freqW = Math.Max((int)Math.Round(116f * s), TextRenderer.MeasureText("按小时间隔", _cmbSyncFreq.Font, new Size(240, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
                _cmbSyncFreq.Bounds = new Rectangle(sx, y, freqW, schedH);
                sx = _cmbSyncFreq.Right + ctlGap;
            }

            if (_cmbSyncInterval != null && _cmbSyncInterval.Visible)
            {
                int intW = Math.Max((int)Math.Round(108f * s), TextRenderer.MeasureText("每 12 小时", _cmbSyncInterval.Font, new Size(240, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
                _cmbSyncInterval.Bounds = new Rectangle(sx, y, intW, schedH);
                sx = _cmbSyncInterval.Right + ctlGap;
            }

            if (_cmbSyncWeekday != null && _cmbSyncWeekday.Visible)
            {
                int wdW = Math.Max((int)Math.Round(82f * s), TextRenderer.MeasureText("周三", _cmbSyncWeekday.Font, new Size(200, schedH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(34f * s));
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
                _lblSyncStatus.Bounds = new Rectangle(inPad, y, innerW, (int)Math.Round(22f * s));
                y = _lblSyncStatus.Bottom + (int)Math.Round(4f * s);
            }

            if (_lblSyncSummary != null)
            {
                int sumH = Math.Max(
                    (int)Math.Round(40f * s),
                    TextRenderer.MeasureText(_lblSyncSummary.Text ?? "", _lblSyncSummary.Font, new Size(innerW, 300), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + (int)Math.Round(6f * s));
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
            int btnGap = (int)Math.Round(10f * s);
            int rowGap = (int)Math.Round(10f * s);
            int btnH = (int)Math.Round(34f * s);
            int btnW = Math.Max(100, (innerW - btnGap * 2) / 3);
            int row1Y = (int)Math.Round(46f * s);
            int row2Y = row1Y + btnH + rowGap;

            _cardDiagOps.Location = new Point(padX, curY);
            _cardDiagOps.Width = cardW;

            if (_btnAboutLicense != null)
            {
                int hdrBtnY, hdrBtnH;
                ModernCard.ComputeHeaderControlLayout(ModernCard.GetHeaderHeight(s), (int)Math.Round(25f * s), out hdrBtnY, out hdrBtnH);
                int aboutW = (int)Math.Round(124f * s);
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
                int migH = (int)Math.Round(32f * s);
                if (_btnMigrateUserData != null)
                {
                    migW = Math.Max((int)Math.Round(148f * s), TextRenderer.MeasureText(_btnMigrateUserData.Text ?? "", _btnMigrateUserData.Font, new Size(300, migH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(22f * s));
                }
                int noteW = Math.Max(140, innerW - (migW > 0 ? (migW + (int)Math.Round(14f * s)) : 0));
                int noteH = TextRenderer.MeasureText(
                    _lblDiagRootNote.Text,
                    _lblDiagRootNote.Font,
                    new Size(noteW, 400),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + (int)Math.Round(4f * s);
                noteH = Math.Max((int)Math.Round(36f * s), noteH);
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

            _cardDiagUninstall.Location = new Point(padX, curY);
            _cardDiagUninstall.Width = cardW;
            curY = _cardDiagUninstall.Bottom + gap;
        }
    }
}
