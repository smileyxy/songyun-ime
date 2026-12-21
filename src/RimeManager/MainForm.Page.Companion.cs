// Desktop Assistant page: tray hotkey, companion mascot appearance, edge docking, and festival skins.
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
        private void BuildCompanionPage(Panel page)
        {
            AddPageHeader(page, "桌面助手", "快速打开配置中心、随时输入特殊符号与切换简繁体（修改即时生效）");

            _companionCards = new ModernCompanionCard[]
            {
                new ModernCompanionCard
                {
                    ChoiceKey = "tray",
                    CardTitle = "托盘与热键",
                    CornerTag = "默认",
                    Subtitle = "托盘图标与 Ctrl+Alt+R",
                    CompactMode = false
                },
                new ModernCompanionCard
                {
                    ChoiceKey = "pet_3a",
                    CardTitle = "白霜",
                    CornerTag = "",
                    Subtitle = "温润白毛小狼",
                    CompactMode = false
                },
                new ModernCompanionCard
                {
                    ChoiceKey = "pet_3b",
                    CardTitle = "拾光",
                    CornerTag = "",
                    Subtitle = "手绘兜帽小狼",
                    CompactMode = false
                },
                new ModernCompanionCard
                {
                    ChoiceKey = "off",
                    CardTitle = "暂不开启",
                    CornerTag = "",
                    Subtitle = "仅从开始菜单进入",
                    CompactMode = false
                }
            };

            for (int i = 0; i < _companionCards.Length; i++)
            {
                ModernCompanionCard card = _companionCards[i];
                card.Click += delegate
                {
                    if (_suppressCompanionEvents) return;
                    if (card.ChoiceKey == "pet_3a")
                    {
                        _state.CompanionMode = "pet";
                        _state.PetSkin = "3a";
                        card.TriggerBounce();
                    }
                    else if (card.ChoiceKey == "pet_3b")
                    {
                        _state.CompanionMode = "pet";
                        _state.PetSkin = "3b";
                        card.TriggerBounce();
                    }
                    else if (card.ChoiceKey == "off")
                    {
                        _state.CompanionMode = "off";
                    }
                    else
                    {
                        _state.CompanionMode = "tray";
                    }
                    ApplyCompanionSettingsLive(true);
                };
                page.Controls.Add(card);
            }

            _pnlPetGestureStrip = new Panel
            {
                BackColor = Color.Transparent,
                Visible = true
            };
            _pnlPetGestureStrip.Paint += delegate(object sender, PaintEventArgs pe)
            {
                if (_pnlPetGestureStrip == null || !_pnlPetGestureStrip.Visible) return;
                Graphics g = pe.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                float sc = UiDraw.GetControlScale(_pnlPetGestureStrip);
                ThemePalette pal = _palette ?? ThemePalette.Light;
                RectangleF bar = new RectangleF(0.5f, 0.5f, Math.Max(12f, _pnlPetGestureStrip.Width - 1.5f), Math.Max(12f, _pnlPetGestureStrip.Height - 1.5f));
                Color border = Color.FromArgb(pal.IsDark ? 92 : 68, pal.Accent);
                using (var path = UiDraw.CreateRoundedRect(bar, Math.Min(bar.Height * 0.5f, 8f * sc)))
                using (var br = new SolidBrush(pal.AccentSoft))
                using (var pen = new Pen(border, 1f))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }

                float dotSz = 6f * sc;
                float dotX = 11f * sc;
                int padXText = (int)Math.Round(dotX + dotSz + 7f * sc);
                int availW = Math.Max(20, _pnlPetGestureStrip.Width - padXText - (int)Math.Round(10f * sc));
                string guideTxt = "互动：打字同步敲键盘 · 移入随机 · 摸头杀 · 挠痒痒 · 转两圈变身 ｜ 单击快捷面板 · 双击配置";
                Font baseFnt = _lblCompPopSub != null ? _lblCompPopSub.Font : _pnlPetGestureStrip.Font;
                int singleH = UiDraw.MeasureTextForControl(_pnlPetGestureStrip, guideTxt, baseFnt, new Size(4000, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
                int multiW = UiDraw.MeasureTextForControl(_pnlPetGestureStrip, guideTxt, baseFnt, new Size(4000, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                bool isSingle = (multiW <= availW + 1);
                float dotY = isSingle ? ((_pnlPetGestureStrip.Height - dotSz) * 0.5f) : ((float)Math.Round(6f * sc) + Math.Max(0f, (singleH - dotSz) * 0.5f));
                using (var dotBr = new SolidBrush(pal.Accent))
                {
                    g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                }
                Rectangle txtRc = isSingle
                    ? new Rectangle(padXText, 0, availW, _pnlPetGestureStrip.Height)
                    : new Rectangle(padXText, (int)Math.Round(5f * sc), availW, Math.Max(12, _pnlPetGestureStrip.Height - (int)Math.Round(10f * sc)));
                TextFormatFlags tff = isSingle
                    ? (TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding)
                    : (TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, guideTxt, baseFnt, txtRc, pal.AccentInk, tff);
            };
            page.Controls.Add(_pnlPetGestureStrip);

            _cardCompanionList = new ModernCard
            {
                HeaderTitle = "",
                Location = new Point(20, 216),
                Size = new Size(666, 206)
            };

            _lblCompPopTitle = new Label
            {
                Text = "快捷面板（特殊符号 · 简繁与标点切换）",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblCompPopSub = new Label
            {
                Text = "点击托盘图标、单击桌面小狼或按 Ctrl+Alt+R 呼出，输入过程不抢窗口焦点",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _btnOpenQuickPopover = new ModernButton
            {
                Text = "打开快捷面板",
                Variant = ModernButtonVariant.Secondary,
                Size = new Size(116, 28)
            };
            _btnOpenQuickPopover.Click += OnOpenQuickPopoverFromManagerClick;

            _compDiv1 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _chkCompanionAutoStart = new ModernToggle { Size = new Size(40, 22) };
            _chkCompanionAutoStart.CheckedChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.CompanionAutoStart = _chkCompanionAutoStart.Checked;
                ApplyCompanionSettingsLive(false);
            };
            _lblCompanionAutoStart = new Label
            {
                Text = "开机静默启动桌面助手",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblCompanionAutoSub = new Label
            {
                Text = "原生 C++ 极轻驻留；全屏与锁屏自动休眠零唤醒",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            EventHandler toggleAutoHandler = delegate
            {
                if (_chkCompanionAutoStart.Enabled) _chkCompanionAutoStart.Checked = !_chkCompanionAutoStart.Checked;
            };
            _lblCompanionAutoStart.Click += toggleAutoHandler;
            _lblCompanionAutoSub.Click += toggleAutoHandler;

            _compDiv2 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _chkPetEdgeDock = new ModernToggle { Size = new Size(40, 22) };
            _chkPetEdgeDock.CheckedChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetEdgeDock = _chkPetEdgeDock.Checked;
                ApplyCompanionSettingsLive(false);
            };
            _lblPetEdgeDock = new Label
            {
                Text = "靠边自动半隐藏",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblPetEdgeDockSub = new Label
            {
                Text = "拖近屏幕左右边缘时自动缩进露出半身；全屏与锁屏默认自动隐身休眠",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            EventHandler toggleDockHandler = delegate
            {
                if (_chkPetEdgeDock.Enabled) _chkPetEdgeDock.Checked = !_chkPetEdgeDock.Checked;
            };
            _lblPetEdgeDock.Click += toggleDockHandler;
            _lblPetEdgeDockSub.Click += toggleDockHandler;

            _btnResetPetPos = new ModernButton
            {
                Text = "重置到右下角",
                Variant = ModernButtonVariant.Secondary,
                Size = new Size(108, 28)
            };
            _btnResetPetPos.Click += delegate
            {
                _state.PetPosX = -1;
                _state.PetPosY = -1;
                if (InstalledState.SanitizeCompanionMode(_state.CompanionMode) != "pet")
                {
                    _state.CompanionMode = "pet";
                }
                ApplyCompanionSettingsLive(false, true);
                ShowToast("已将桌面小狼重置回屏幕右下角默认位置", false);
            };

            _compDiv3 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetSizeTitle = new Label
            {
                Text = "桌宠显示尺寸",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblPetSizeSub = new Label
            {
                Text = "支持 72–144 px 缩放，也可在桌宠上按住 Ctrl + 滚轮微调",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _sldPetSize = new ModernSlider
            {
                Minimum = 72,
                Maximum = 144,
                Value = InstalledState.SanitizePetSizePx(_state.PetSizePx),
                ValueSuffix = " px",
                ReadoutWidth = 48,
                Size = new Size(220, 26)
            };
            _sldPetSize.ValueChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetSizePx = InstalledState.SanitizePetSizePx(_sldPetSize.Value);
                if (_petSizeDebounceTimer == null)
                {
                    _petSizeDebounceTimer = new System.Windows.Forms.Timer { Interval = 100 };
                    _petSizeDebounceTimer.Tick += delegate
                    {
                        if (_petSizeDebounceTimer != null) _petSizeDebounceTimer.Stop();
                        if (!IsDisposed && _state != null) ApplyCompanionSettingsLive(false);
                    };
                }
                _petSizeDebounceTimer.Stop();
                _petSizeDebounceTimer.Start();
            };

            _compDiv4 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetSyncColorTitle = new Label
            {
                Text = "与皮肤色彩同步",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblPetSyncColorSub = new Label
            {
                Text = "默认开启 · 随当前输入法皮肤同步桌宠配饰、粒子与快捷面板高亮色",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _pnlPetSyncSwatch = new Panel
            {
                Size = new Size(122, 24),
                BackColor = Color.Transparent
            };
            _pnlPetSyncSwatch.Paint += delegate(object sender, PaintEventArgs pe)
            {
                if (_pnlPetSyncSwatch == null) return;
                Graphics g = pe.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                float s = UiDraw.GetControlScale(_pnlPetSyncSwatch);
                ThemePalette pal = _palette ?? ThemePalette.Light;
                string preset = InstalledState.SanitizeThemePreset(_state != null ? _state.ThemePreset : "warm_stone");
                bool syncOn = (_state == null) || _state.PetSyncSkinColor;
                Color accent = syncOn ? PetSpriteBank.GetSkinAccentColor(preset, pal.IsDark) : pal.Muted;
                string label = GetPetSyncSwatchText();

                RectangleF pill = new RectangleF(0.5f, 0.5f, Math.Max(8f, _pnlPetSyncSwatch.Width - 1.5f), Math.Max(8f, _pnlPetSyncSwatch.Height - 1.5f));
                Color fill = syncOn ? Color.FromArgb(pal.IsDark ? 36 : 22, accent) : pal.SurfaceAlt;
                Color border = syncOn ? Color.FromArgb(pal.IsDark ? 120 : 96, accent) : pal.Hairline;
                using (var path = UiDraw.CreateRoundedRect(pill, pill.Height * 0.5f))
                using (var br = new SolidBrush(fill))
                using (var pen = new Pen(border, 1f))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }

                float dotSz = 7f * s;
                float dotX = 9f * s;
                float dotY = (_pnlPetSyncSwatch.Height - dotSz) * 0.5f;
                using (var dotBr = new SolidBrush(accent))
                {
                    g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                }

                int textX = (int)Math.Round(dotX + dotSz + 5f * s);
                Rectangle textRc = new Rectangle(textX, 0, Math.Max(12, _pnlPetSyncSwatch.Width - textX - (int)Math.Round(7f * s)), _pnlPetSyncSwatch.Height);
                Font fnt = GetCompanionPillFont(_cardCompanionList != null ? _cardCompanionList.Font : _pnlPetSyncSwatch.Font);
                TextRenderer.DrawText(g, label, fnt, textRc, syncOn ? pal.Ink : pal.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            };
            _chkPetSyncSkinColor = new ModernToggle { Checked = _state.PetSyncSkinColor, Size = new Size(40, 22) };
            _chkPetSyncSkinColor.CheckedChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetSyncSkinColor = _chkPetSyncSkinColor.Checked;
                ApplyCompanionSettingsLive(false);
                ShowToast(_state.PetSyncSkinColor
                    ? ("已开启「与皮肤色彩同步」 · 当前同步「" + PetSpriteBank.GetSkinDisplayName(_state.ThemePreset) + "」")
                    : "已关闭色彩同步 · 恢复桌面小狼默认原色", false);
            };

            _compDiv5 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetCostumeTitle = new Label
            {
                Text = "日常变身衣橱",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblPetCostumeSub = new Label
            {
                Text = "移入桌宠轮换 15 款日常表情，绕身转两圈魔法变身，也可在此常驻",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _cmbPetCostume = new ModernSelect
            {
                Size = new Size(148, 28)
            };
            _cmbPetCostume.AddRange(PetManifest.CostumeDropdownLabels);
            _cmbPetCostume.SelectedIndexChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                int idx = _cmbPetCostume.SelectedIndex;
                if (idx < 0 || idx >= PetCostumeKeys.Length) idx = 0;
                _state.PetCostume = PetCostumeKeys[idx];
                ApplyCompanionSettingsLive(false);
                if (_companionCards != null)
                {
                    for (int ci = 0; ci < _companionCards.Length; ci++)
                    {
                        if (_companionCards[ci] != null && _companionCards[ci].Selected) _companionCards[ci].TriggerBounce();
                    }
                }
                string chosen = (_cmbPetCostume.SelectedItem != null) ? _cmbPetCostume.SelectedItem.ToString() : "随机惊喜";
                ShowToast("桌宠日常变身衣橱已切换为「" + chosen + "」", false);
            };

            _compDiv7 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetIdleFreqTitle = new Label
            {
                Text = "自动互动频率",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblPetIdleFreqSub = new Label
            {
                Text = "空闲自动轮换 21 款互动；非关闭状态下打字均实时同步敲键盘",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _cmbPetIdleFreq = new ModernSelect
            {
                Size = new Size(210, 26)
            };
            _cmbPetIdleFreq.AddRange(PetManifest.IdleFreqDropdownLabels);
            _cmbPetIdleFreq.SelectedIndexChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                int idx = _cmbPetIdleFreq.SelectedIndex;
                if (idx < 0 || idx >= PetIdleFreqKeys.Length) idx = 2;
                _state.PetIdleFreq = PetIdleFreqKeys[idx];
                ApplyCompanionSettingsLive(false);
                string chosen = (_cmbPetIdleFreq.SelectedItem != null) ? _cmbPetIdleFreq.SelectedItem.ToString() : "标准 · 默认";
                ShowToast("桌宠自动互动频率已设为「" + chosen + "」", false);
            };

            _compDiv6 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetFestTitle = new Label
            {
                Text = "节日彩蛋装扮",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblPetFestSub = new Label
            {
                Text = "涵盖春节、元宵、端午、七夕、中秋、国庆、圣诞、万圣等 12 大节庆",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _pnlPetFestPill = new Panel
            {
                Size = new Size(112, 24),
                BackColor = Color.Transparent
            };
            _pnlPetFestPill.Paint += delegate(object sender, PaintEventArgs pe)
            {
                if (_pnlPetFestPill == null || !_pnlPetFestPill.Visible) return;
                int festIdx = PetFestivalCalendar.ResolveTodayFestival();
                if (festIdx < 0) return;
                Graphics g = pe.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                float sc = UiDraw.GetControlScale(_pnlPetFestPill);
                ThemePalette pal = _palette ?? ThemePalette.Light;
                bool active = (_state == null) || _state.PetFestivalEggEnabled;
                Color dotCol = active ? pal.Accent : pal.Muted;
                Color fill = active ? pal.AccentSoft : pal.SurfaceAlt;
                Color border = active ? pal.Accent : pal.Hairline;

                RectangleF pill = new RectangleF(0.5f, 0.5f, Math.Max(8f, _pnlPetFestPill.Width - 1.5f), Math.Max(8f, _pnlPetFestPill.Height - 1.5f));
                using (var path = UiDraw.CreateRoundedRect(pill, pill.Height * 0.5f))
                using (var br = new SolidBrush(fill))
                using (var pen = new Pen(border, 1f))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }

                float dotSz = 7f * sc;
                float dotX = 9f * sc;
                float dotY = (_pnlPetFestPill.Height - dotSz) * 0.5f;
                using (var dotBr = new SolidBrush(dotCol))
                {
                    g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                }

                Font fnt = GetCompanionPillFont(_cardCompanionList != null ? _cardCompanionList.Font : _pnlPetFestPill.Font);
                int textX = (int)Math.Round(dotX + dotSz + 5f * sc);
                Rectangle textRc = new Rectangle(textX, 0, Math.Max(12, _pnlPetFestPill.Width - textX - (int)Math.Round(7f * sc)), _pnlPetFestPill.Height);
                TextRenderer.DrawText(g, PetFestivalCalendar.GetFestivalName(festIdx), fnt, textRc, active ? pal.AccentInk : pal.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            };
            _chkPetFestivalEgg = new ModernToggle { Checked = _state.PetFestivalEggEnabled, Size = new Size(40, 22) };
            _chkPetFestivalEgg.CheckedChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetFestivalEggEnabled = _chkPetFestivalEgg.Checked;
                ApplyCompanionSettingsLive(false);
                int festIdx = PetFestivalCalendar.ResolveTodayFestival();
                if (_state.PetFestivalEggEnabled)
                {
                    ShowToast(festIdx >= 0
                        ? ("已开启「节日彩蛋」 · 今日正是「" + PetFestivalCalendar.GetFestivalName(festIdx) + "」")
                        : "已开启「节日彩蛋」 · 进入节日期间将自动换装庆祝", false);
                }
                else
                {
                    ShowToast("已暂停节日彩蛋 · 桌宠恢复日常形态", false);
                }
            };
            EventHandler toggleFestHandler = delegate
            {
                if (_chkPetFestivalEgg.Enabled) _chkPetFestivalEgg.Checked = !_chkPetFestivalEgg.Checked;
            };
            _lblPetFestTitle.Click += toggleFestHandler;
            _lblPetFestSub.Click += toggleFestHandler;

            _compDiv8 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetUpdateNotifyTitle = new Label
            {
                Text = "新版本静默提醒",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblPetUpdateNotifySub = new Label
            {
                Text = "每 24 小时后台静默检查一次版本号（全屏顺延），有新版时由桌宠与快捷面板提醒",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkPetUpdateNotify = new ModernToggle { Checked = _state.PetUpdateNotifyEnabled, Size = new Size(40, 22) };
            _chkPetUpdateNotify.CheckedChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetUpdateNotifyEnabled = _chkPetUpdateNotify.Checked;
                ApplyCompanionSettingsLive(false);
                ShowToast(_state.PetUpdateNotifyEnabled
                    ? "已开启「新版本静默提醒」 · 将每 24 小时温和检查松韵与引擎新版"
                    : "已关闭桌宠与快捷面板静默更新提醒（仍可随时在总览页手动检查）", false);
            };
            EventHandler toggleNotifyHandler = delegate
            {
                if (_chkPetUpdateNotify.Enabled) _chkPetUpdateNotify.Checked = !_chkPetUpdateNotify.Checked;
            };
            _lblPetUpdateNotifyTitle.Click += toggleNotifyHandler;
            _lblPetUpdateNotifySub.Click += toggleNotifyHandler;

            _compDiv9 = new Panel { Tag = "hairline", Size = new Size(634, 1) };

            _lblPetTypingSyncTitle = new Label
            {
                Text = "打字同步动作",
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _lblPetTypingSyncSub = new Label
            {
                Text = "全键盘逐键定位敲击并弹出对应字符（密码框自动脱敏为 •）",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            };
            _lblPetTypingChars = new Label
            {
                Text = "按键飘字",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleRight,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _chkPetTypingChars = new ModernToggle
            {
                Checked = _state.PetTypingShowChars,
                Size = new Size(40, 22)
            };
            _chkPetTypingChars.CheckedChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetTypingShowChars = _chkPetTypingChars.Checked;
                ApplyCompanionSettingsLive(false);
                ShowToast(_state.PetTypingShowChars
                    ? "已开启「按键飘字」 · 密码框自动脱敏为 •，组合快捷键不显字"
                    : "已关闭「按键飘字」 · 仍保留逐键指法敲击与键帽高亮", false);
            };
            _lblPetTypingChars.Click += delegate
            {
                if (_chkPetTypingChars.Enabled) _chkPetTypingChars.Checked = !_chkPetTypingChars.Checked;
            };
            _segPetTypingSync = new ModernSegmented
            {
                Items = new string[] { "全键盘节拍", "仅中文候选窗" },
                Size = new Size(192, 26),
                SelectedIndex = (InstalledState.SanitizePetTypingSyncMode(_state.PetTypingSyncMode) == "candidate_only") ? 1 : 0
            };
            _segPetTypingSync.SelectedIndexChanged += delegate
            {
                if (_suppressCompanionEvents) return;
                _state.PetTypingSyncMode = (_segPetTypingSync.SelectedIndex == 1) ? "candidate_only" : "raw_input";
                bool allowChars = (_state.PetTypingSyncMode == "raw_input") && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
                if (_chkPetTypingChars != null) _chkPetTypingChars.Enabled = allowChars;
                if (_lblPetTypingChars != null) _lblPetTypingChars.Enabled = allowChars;
                ApplyCompanionSettingsLive(false);
                ShowToast(_state.PetTypingSyncMode == "candidate_only"
                    ? "打字同步已切换为「仅中文候选窗」模式"
                    : "打字同步已切换为「全键盘节拍」模式（支持逐键指法与可选飘字）", false);
            };

            _cardCompanionList.Controls.AddRange(new Control[]
            {
                _lblCompPopTitle, _lblCompPopSub, _btnOpenQuickPopover, _compDiv1,
                _lblCompanionAutoStart, _lblCompanionAutoSub, _chkCompanionAutoStart, _compDiv2,
                _lblPetEdgeDock, _lblPetEdgeDockSub, _btnResetPetPos, _chkPetEdgeDock, _compDiv3,
                _lblPetSizeTitle, _lblPetSizeSub, _sldPetSize, _compDiv4,
                _lblPetSyncColorTitle, _lblPetSyncColorSub, _pnlPetSyncSwatch, _chkPetSyncSkinColor, _compDiv5,
                _lblPetCostumeTitle, _lblPetCostumeSub, _cmbPetCostume, _compDiv7,
                _lblPetIdleFreqTitle, _lblPetIdleFreqSub, _cmbPetIdleFreq, _compDiv9,
                _lblPetTypingSyncTitle, _lblPetTypingSyncSub, _lblPetTypingChars, _chkPetTypingChars, _segPetTypingSync, _compDiv6,
                _lblPetFestTitle, _lblPetFestSub, _pnlPetFestPill, _chkPetFestivalEgg,
                _compDiv8, _lblPetUpdateNotifyTitle, _lblPetUpdateNotifySub, _chkPetUpdateNotify
            });

            page.Controls.Add(_cardCompanionList);
            SyncCompanionControlsFromState();
        }

        private Font GetCompanionPillFont(Font hostFont)
        {
            float basePt = hostFont != null ? hostFont.Size : 9.5f;
            float pt = (float)Math.Round(Math.Max(7.6f, basePt * 0.82f), 2);
            if (_cachedSwatchFont == null || Math.Abs(_cachedSwatchFontPt - pt) > 0.05f)
            {
                if (_cachedSwatchFont != null) { try { _cachedSwatchFont.Dispose(); } catch { } }
                FontFamily fam = hostFont != null ? hostFont.FontFamily : FontFamily.GenericSansSerif;
                _cachedSwatchFont = new Font(fam, pt, FontStyle.Bold);
                _cachedSwatchFontPt = pt;
            }
            return _cachedSwatchFont;
        }

        private string GetPetSyncSwatchText()
        {
            string preset = InstalledState.SanitizeThemePreset(_state != null ? _state.ThemePreset : "warm_stone");
            bool syncOn = (_state == null) || _state.PetSyncSkinColor;
            return syncOn ? PetSpriteBank.GetSkinDisplayName(preset) : "原生原色";
        }

        private int MeasureCompanionPillWidth(string text, float s, Font hostFont)
        {
            Font fnt = GetCompanionPillFont(hostFont);
            int pillH = (int)Math.Round(24f * s);
            int txtW = TextRenderer.MeasureText(text ?? "", fnt, new Size(400, pillH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
            int rawW = (int)Math.Ceiling(9f * s + 7f * s + 5f * s + txtW + 10f * s);
            return Math.Min((int)Math.Round(184f * s), Math.Max((int)Math.Round(52f * s), rawW));
        }
    }
}
