// Quick Tools page: custom phrase visual editor and built-in Lua productivity tools.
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
        private void BuildToolsPage(Panel page)
        {
            AddPageHeader(page, "快捷工具", "可视化管理自定义短语与内置离线工具（更改于部署后生效）");

            _segToolsSubTab = new ModernSegmented
            {
                Items = new string[] { "自定义短语", "内置离线工具" },
                Location = new Point(450, 18),
                Size = new Size(236, 32)
            };
            _segToolsSubTab.SelectedIndexChanged += delegate
            {
                SelectToolsSubTab(_segToolsSubTab.SelectedIndex);
            };
            page.Controls.Add(_segToolsSubTab);

            // Sub-tab 0: Visual Custom Phrase Editor
            _cardPhraseQuickAdd = new ModernCard
            {
                HeaderTitle = "快速添加短语",
                HeaderRightText = "支持中文、英文、符号 · 回车快捷添加",
                Location = new Point(20, 72),
                Size = new Size(666, 148)
            };

            _lblPhraseCode = new Label
            {
                Text = "编码：",
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _txtPhraseCode = new ModernInputBox
            {
                PlaceholderText = "如 yx"
            };
            _lblPhraseText = new Label
            {
                Text = "内容：",
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _txtPhraseText = new ModernInputBox
            {
                PlaceholderText = "输入常用邮箱、电话、地址等"
            };
            _lblPhraseRank = new Label
            {
                Text = "排序：",
                AutoEllipsis = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _cmbPhraseRank = new ModernSelect();
            _cmbPhraseRank.AddRange(new object[] { "置顶 · 第1位", "靠前 · 前排", "普通 · 随词频" });
            _cmbPhraseRank.SelectedIndex = 0;

            _btnPhraseAdd = new ModernButton
            {
                Text = "+ 添加",
                Variant = ModernButtonVariant.Primary
            };
            _btnPhraseAdd.Click += OnAddPhraseClick;

            _lblPhraseAddConflict = new Label
            {
                Text = "",
                Tag = "danger",
                ForeColor = _palette.Danger,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Visible = false,
                BackColor = Color.Transparent
            };

            _phrasePreviewStrip = new PhraseCandidateStrip
            {
                RankIndex = 0
            };

            _txtPhraseCode.TextChanged += delegate { UpdatePhrasePreviewStrip(); };
            _txtPhraseText.TextChanged += delegate { UpdatePhrasePreviewStrip(); };
            _cmbPhraseRank.SelectedIndexChanged += delegate { UpdatePhrasePreviewStrip(); };
            _txtPhraseCode.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    _txtPhraseText.FocusInput();
                    _txtPhraseText.InnerTextBox.SelectAll();
                }
            };
            _txtPhraseText.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    OnAddPhraseClick(null, EventArgs.Empty);
                }
            };

            _cardPhraseQuickAdd.Controls.AddRange(new Control[]
            {
                _lblPhraseCode, _txtPhraseCode,
                _lblPhraseText, _txtPhraseText,
                _lblPhraseRank, _cmbPhraseRank,
                _btnPhraseAdd, _lblPhraseAddConflict,
                _phrasePreviewStrip
            });

            _cardPhraseList = new ModernCard
            {
                HeaderTitle = "短语清单（0 条）",
                Location = new Point(20, 232),
                Size = new Size(666, 320)
            };

            _txtPhraseSearch = new ModernInputBox
            {
                PlaceholderText = "搜索编码或内容...",
                Size = new Size(176, 26)
            };
            _txtPhraseSearch.TextChanged += delegate { RefreshPhraseListAndConflicts(); };

            _btnPhraseOpenFile = new ModernButton
            {
                Text = "打开源文件...",
                Variant = ModernButtonVariant.Secondary,
                Size = new Size(106, 26)
            };
            _btnPhraseOpenFile.Click += delegate
            {
                try
                {
                    if (_phrasesDirty && _customPhraseDoc != null)
                    {
                        DialogResult res = ShowMsg(
                            "当前自定义短语列表有尚未部署的改动，是否先写入 custom_phrase.txt 后再用记事本打开？\r\n\r\n" +
                            "• 是：写入文件并打开（仍需点击右下角部署才会在输入法生效）\r\n" +
                            "• 否：直接打开磁盘中当前的源文件",
                            ProductIdentity.ManagerTitleZh,
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question);
                        if (res == DialogResult.Cancel) return;
                        if (res == DialogResult.Yes)
                        {
                            CustomPhraseStore.Save(_state.UserDataDir, _customPhraseDoc);
                        }
                        _phrasesDirty = false;
                        MarkConfigDirty();
                    }
                    ConfigGenerator.EnsureCustomPhraseTxt(_state.UserDataDir);
                    Process.Start("notepad.exe", "\"" + Path.Combine(_state.UserDataDir, "custom_phrase.txt") + "\"");
                }
                catch (Exception ex)
                {
                    ShowMsg("无法打开自定义短语文件：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            _pnlPhraseConflictBanner = new Panel
            {
                BackColor = _palette.DangerSoft,
                Visible = false
            };
            _pnlPhraseConflictBanner.Paint += delegate(object s, PaintEventArgs pe)
            {
                float sc = UiDraw.GetScale(pe.Graphics, _pnlPhraseConflictBanner.Font);
                pe.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                RectangleF br = new RectangleF(0.5f, 0.5f, Math.Max(4f, _pnlPhraseConflictBanner.Width - 2f), Math.Max(4f, _pnlPhraseConflictBanner.Height - 2f));
                using (var bp = UiDraw.CreateRoundedRect(br, 6f * sc))
                using (var bg = new SolidBrush(_palette.DangerSoft))
                using (var pen = new Pen(_palette.DangerBorder, 1f))
                {
                    pe.Graphics.FillPath(bg, bp);
                    pe.Graphics.DrawPath(pen, bp);
                }
            };

            _lblPhraseConflictBanner = new Label
            {
                Text = "",
                Tag = "danger",
                ForeColor = _palette.Danger,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _btnPhraseConflictJump = new ModernButton
            {
                Text = "调整工具触发词",
                Variant = ModernButtonVariant.Secondary
            };
            _btnPhraseConflictJump.Click += delegate
            {
                if (_segToolsSubTab != null) _segToolsSubTab.SelectedIndex = 1;
                else SelectToolsSubTab(1);
            };
            _pnlPhraseConflictBanner.Controls.AddRange(new Control[] { _lblPhraseConflictBanner, _btnPhraseConflictJump });

            _phraseListCtrl = new CustomPhraseListControl();
            _phraseListCtrl.EntryEdited += delegate(CustomPhraseEntry entry, string newCode, string newText, int newRankIdx)
            {
                if (entry == null) return;
                if (_customPhraseDoc != null && _customPhraseDoc.Entries != null)
                {
                    for (int i = 0; i < _customPhraseDoc.Entries.Count; i++)
                    {
                        CustomPhraseEntry other = _customPhraseDoc.Entries[i];
                        if (other != null && !object.ReferenceEquals(other, entry) &&
                            string.Equals(other.Code, newCode, StringComparison.Ordinal) &&
                            string.Equals(other.Text, newText, StringComparison.Ordinal))
                        {
                            ShowToast("已存在相同编码与内容的短语，请修改后重试或保留其中一条", true);
                            return;
                        }
                    }
                }
                bool sameRank = (CustomPhraseStore.WeightToRankIndex(entry.Weight) == newRankIdx);
                entry.Code = newCode;
                entry.Text = newText;
                if (!sameRank)
                {
                    entry.Weight = CustomPhraseStore.RankIndexToWeight(newRankIdx);
                    entry.HasExplicitWeight = true;
                }
                _phrasesDirty = true;
                MarkConfigDirty();
                RefreshPhraseListAndConflicts();
                UpdatePhrasePreviewStrip();
                ShowToast("已更新短语「" + newCode + "」，请点击应用并部署", false);
            };
            _phraseListCtrl.EntryDeleted += delegate(CustomPhraseEntry entry)
            {
                if (_customPhraseDoc == null || _customPhraseDoc.Entries == null || entry == null) return;
                _customPhraseDoc.Entries.Remove(entry);
                _phrasesDirty = true;
                MarkConfigDirty();
                RefreshPhraseListAndConflicts();
                UpdatePhrasePreviewStrip();
                ShowToast("已删除短语「" + entry.Code + "」", false);
            };
            _phraseListCtrl.StarterChipClicked += delegate(string code, string tmplText)
            {
                _txtPhraseCode.Text = code ?? "";
                _txtPhraseText.Text = tmplText ?? "";
                _cmbPhraseRank.SelectedIndex = 0;
                UpdatePhrasePreviewStrip();
                _txtPhraseText.FocusInput();
                _txtPhraseText.InnerTextBox.SelectAll();
            };

            _cardPhraseList.Controls.AddRange(new Control[]
            {
                _txtPhraseSearch, _btnPhraseOpenFile, _pnlPhraseConflictBanner, _phraseListCtrl
            });

            // Sub-tab 1: Built-in Offline Lua Tools
            _cardToolsNotice = new ModernCard
            {
                HeaderTitle = "当前引擎模式提醒",
                Location = new Point(20, 72),
                Size = new Size(666, 86),
                Visible = false
            };

            _lblToolsNotice = new Label
            {
                Text = "当前使用极速精简内核，内置离线工具已暂停（自定义短语仍正常生效）。",
                Tag = "muted",
                Location = new Point(16, 44),
                Size = new Size(478, 28),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _btnToolsSwitchEngine = new ModernButton
            {
                Text = "切回均衡扩展引擎",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(504, 42),
                Size = new Size(146, 30)
            };
            _btnToolsSwitchEngine.Click += delegate
            {
                EnsurePageBuilt(1);
                if (_segEnginePipeline != null)
                {
                    _segEnginePipeline.SelectedIndex = 0;
                    UpdateToolsKernelNotice();
                    RefreshPhraseListAndConflicts();
                    UpdatePhrasePreviewStrip();
                    MarkConfigDirty();
                    LayoutActivePage();
                    ShowToast("已切回均衡扩展引擎，请点击右下角应用并部署", false);
                }
            };

            _cardToolsNotice.Controls.AddRange(new Control[] { _lblToolsNotice, _btnToolsSwitchEngine });

            _cardToolsList = new ModernCard
            {
                HeaderTitle = "内置离线工具与触发词设置",
                Location = new Point(20, 72),
                Size = new Size(666, 520),
                Visible = false
            };

            _btnResetTools = new ModernButton
            {
                Text = "恢复默认触发词",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(530, 5),
                Size = new Size(120, 25)
            };
            _btnResetTools.Click += OnResetQuickToolsClick;
            _cardToolsList.Controls.Add(_btnResetTools);

            _lblToolsDupWarn = new Label
            {
                Text = "",
                Tag = "danger",
                Location = new Point(16, 44),
                Size = new Size(634, 22),
                AutoEllipsis = true,
                Visible = false,
                BackColor = Color.Transparent
            };
            _cardToolsList.Controls.Add(_lblToolsDupWarn);

            string[,] specs = new string[,]
            {
                { "date", "日期输出", "快速插入当前年月日", "word", "rq" },
                { "time", "当前时间", "快速插入当前时分秒", "word", "sj" },
                { "week", "当前星期", "快速插入今天星期几", "word", "xq" },
                { "lunar", "农历与节气", "查询今日农历（关闭后同步停用 N+数字）", "word", "nl" },
                { "number", "人民币大写金额", "单字母前缀加数字转大写金额", "char", "R" },
                { "calc", "便携科学计算器", "前缀加算式直接求值（区分大小写 cC）", "prefix", "cC" },
                { "uuid", "生成随机编号", "一键生成全球唯一标识符", "word", "uuid" },
                { "unicode", "字符编码转换", "单字母前缀加十六进制码输入特殊符号", "char", "U" }
            };

            _toolRows.Clear();
            for (int i = 0; i < specs.GetLength(0); i++)
            {
                var row = new ToolRowWidgets
                {
                    KeyId = specs[i, 0],
                    ToolName = specs[i, 1],
                    BaseSubtitle = specs[i, 2],
                    SanitizeKind = specs[i, 3],
                    DefaultTrigger = specs[i, 4]
                };

                int rowY = 48 + i * 56;
                row.LblTitle = new Label
                {
                    Text = row.ToolName,
                    Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Bold),
                    Location = new Point(16, rowY),
                    Size = new Size(410, 20),
                    AutoEllipsis = true,
                    BackColor = Color.Transparent
                };

                row.LblSub = new Label
                {
                    Text = row.BaseSubtitle,
                    Tag = "muted",
                    Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular),
                    Location = new Point(16, rowY + 21),
                    Size = new Size(410, 18),
                    AutoEllipsis = true,
                    BackColor = Color.Transparent
                };

                row.LblTrigCaption = new Label
                {
                    Text = "触发词：",
                    Tag = "muted",
                    Location = new Point(444, rowY + 10),
                    Size = new Size(52, 22),
                    TextAlign = ContentAlignment.MiddleRight,
                    BackColor = Color.Transparent
                };

                row.TxtTrigger = new ModernInputBox
                {
                    Location = new Point(500, rowY + 6),
                    Size = new Size(92, 30),
                    PlaceholderText = row.DefaultTrigger
                };
                row.TxtTrigger.TextChanged += delegate
                {
                    UpdateToolRowSubtitle(row);
                    UpdateToolsDuplicateWarning();
                    RefreshPhraseListAndConflicts();
                    UpdatePhrasePreviewStrip();
                    MarkConfigDirty();
                };
                row.TxtTrigger.Leave += delegate
                {
                    string clean = SanitizeToolTriggerValue(row, row.TxtTrigger.Text);
                    if (row.TxtTrigger.Text != clean)
                    {
                        bool prevSup = _suppressConfigEvents;
                        _suppressConfigEvents = true;
                        row.TxtTrigger.Text = clean;
                        _suppressConfigEvents = prevSup;
                        UpdateToolRowSubtitle(row);
                        UpdateToolsDuplicateWarning();
                        RefreshPhraseListAndConflicts();
                        UpdatePhrasePreviewStrip();
                    }
                };

                row.Toggle = new ModernToggle();
                row.Toggle.CheckedChanged += delegate
                {
                    bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
                    row.TxtTrigger.Enabled = notBusy && row.Toggle.Checked;
                    UpdateToolRowSubtitle(row);
                    UpdateToolsDuplicateWarning();
                    RefreshPhraseListAndConflicts();
                    UpdatePhrasePreviewStrip();
                    MarkConfigDirty();
                };
                row.Toggle.Location = new Point(610, rowY + 10);
                row.Toggle.Size = new Size(40, 22);

                _cardToolsList.Controls.AddRange(new Control[]
                {
                    row.LblTitle, row.LblSub, row.LblTrigCaption, row.TxtTrigger, row.Toggle
                });

                if (i < specs.GetLength(0) - 1)
                {
                    row.Divider = new Panel
                    {
                        Location = new Point(16, rowY + 48),
                        Size = new Size(634, 1),
                        Tag = "hairline",
                        BackColor = _palette.Hairline
                    };
                    _cardToolsList.Controls.Add(row.Divider);
                }

                _toolRows.Add(row);
            }

            page.Controls.AddRange(new Control[]
            {
                _cardPhraseQuickAdd, _cardPhraseList,
                _cardToolsNotice, _cardToolsList
            });
            LoadToolsControlsFromState();
            ReloadCustomPhrasesFromDisk();
            SelectToolsSubTab(0);
        }

        private void SelectToolsSubTab(int subIdx)
        {
            int next = (subIdx == 1) ? 1 : 0;
            _toolsSubTabIndex = next;
            if (_segToolsSubTab != null && _segToolsSubTab.SelectedIndex != next)
            {
                _segToolsSubTab.SelectedIndex = next;
            }
            if (_phraseListCtrl != null && next != 0)
            {
                _phraseListCtrl.CancelInlineEdit();
            }
            bool showPhrases = (next == 0);
            if (_cardPhraseQuickAdd != null) _cardPhraseQuickAdd.Visible = showPhrases;
            if (_cardPhraseList != null) _cardPhraseList.Visible = showPhrases;
            if (_cardToolsList != null) _cardToolsList.Visible = !showPhrases;
            UpdateToolsKernelNotice();
            if (showPhrases)
            {
                RefreshPhraseListAndConflicts();
                UpdatePhrasePreviewStrip();
            }
            if (_pageViewport != null && _activePageIndex == 4)
            {
                _pageViewport.AutoScrollPosition = new Point(0, 0);
                LayoutActivePage();
            }
        }

        private void ReloadCustomPhrasesFromDiskIfChanged()
        {
            long curTicks = 0L;
            try
            {
                string fp = string.IsNullOrEmpty(_state.UserDataDir) ? "" : Path.Combine(_state.UserDataDir, "custom_phrase.txt");
                if (!string.IsNullOrEmpty(fp) && File.Exists(fp))
                {
                    curTicks = File.GetLastWriteTimeUtc(fp).Ticks;
                }
            }
            catch { }
            if (_customPhraseDoc != null && _lastPhrasesWriteTicks >= 0L && curTicks == _lastPhrasesWriteTicks)
            {
                return;
            }
            ReloadCustomPhrasesFromDisk();
        }

        private void ReloadCustomPhrasesFromDisk()
        {
            try
            {
                _customPhraseDoc = CustomPhraseStore.Load(_state.UserDataDir);
            }
            catch
            {
                _customPhraseDoc = new CustomPhraseDocument
                {
                    HeaderLines = CustomPhraseStore.CreateDefaultHeaderLines()
                };
            }
            try
            {
                string fp = string.IsNullOrEmpty(_state.UserDataDir) ? "" : Path.Combine(_state.UserDataDir, "custom_phrase.txt");
                _lastPhrasesWriteTicks = (!string.IsNullOrEmpty(fp) && File.Exists(fp))
                    ? File.GetLastWriteTimeUtc(fp).Ticks
                    : 0L;
            }
            catch { }
            RefreshPhraseListAndConflicts();
            UpdatePhrasePreviewStrip();
        }

        private string FindToolConflictForCode(string code)
        {
            string cleanCode = CustomPhraseStore.SanitizeField(code);
            if (string.IsNullOrEmpty(cleanCode)) return null;

            bool isCpp = (_pageBuilt[1] && _segEnginePipeline != null)
                ? (_segEnginePipeline.SelectedIndex == 1)
                : (InstalledState.SanitizeEnginePipelineMode(_state.EnginePipelineMode) == "cpp");
            if (isCpp) return null;

            for (int i = 0; i < _toolRows.Count; i++)
            {
                ToolRowWidgets r = _toolRows[i];
                if (r.Toggle == null || !r.Toggle.Checked) continue;
                string trig = SanitizeToolTriggerValue(r, r.TxtTrigger != null ? r.TxtTrigger.Text : r.DefaultTrigger);
                if (string.IsNullOrEmpty(trig)) continue;

                bool matched;
                if (r.SanitizeKind == "word")
                {
                    matched = string.Equals(cleanCode, trig, StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    matched = cleanCode.StartsWith(trig, StringComparison.Ordinal);
                }
                if (matched)
                {
                    return r.ToolName + "（" + trig + "）";
                }
            }
            return null;
        }

        private void RefreshPhraseListAndConflicts()
        {
            if (_cardPhraseList == null || _phraseListCtrl == null) return;
            List<CustomPhraseEntry> all = (_customPhraseDoc != null && _customPhraseDoc.Entries != null)
                ? _customPhraseDoc.Entries
                : new List<CustomPhraseEntry>();

            string query = _txtPhraseSearch != null ? _txtPhraseSearch.Text : "";
            _cardPhraseList.HeaderTitle = string.Format("短语清单（{0} 条）", all.Count);

            var conflictCodes = new List<string>();
            var conflictSet = new HashSet<string>(StringComparer.Ordinal);
            var conflictCache = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++)
            {
                CustomPhraseEntry entry = all[i];
                if (entry == null) continue;
                string codeKey = entry.Code ?? "";
                string conf;
                if (!conflictCache.TryGetValue(codeKey, out conf))
                {
                    conf = FindToolConflictForCode(codeKey);
                    conflictCache[codeKey] = conf;
                }
                if (!string.IsNullOrEmpty(conf) && conflictSet.Add(codeKey))
                {
                    conflictCodes.Add(codeKey);
                }
            }
            _phraseListCtrl.SetData(all, query, delegate(string codeArg)
            {
                string k = codeArg ?? "";
                string cached;
                return conflictCache.TryGetValue(k, out cached) ? cached : FindToolConflictForCode(k);
            });

            if (_pnlPhraseConflictBanner != null && _lblPhraseConflictBanner != null)
            {
                bool hasBanner = conflictCodes.Count > 0;
                bool changed = (_pnlPhraseConflictBanner.Visible != hasBanner);
                _pnlPhraseConflictBanner.Visible = hasBanner;
                if (hasBanner)
                {
                    _lblPhraseConflictBanner.Text = string.Format(
                        "编码「{0}」与内置工具触发词重复，打字时将优先触发工具。",
                        string.Join("、", conflictCodes.ToArray()));
                    _lblPhraseConflictBanner.ForeColor = _palette.Danger;
                }
                else
                {
                    _lblPhraseConflictBanner.Text = "";
                }
                if (changed && _activePageIndex == 4 && _toolsSubTabIndex == 0)
                {
                    LayoutActivePage();
                }
            }
        }

        private void UpdatePhrasePreviewStrip()
        {
            if (_phrasePreviewStrip == null) return;
            string rawCode = _txtPhraseCode != null ? CustomPhraseStore.SanitizeField(_txtPhraseCode.Text) : "";
            string rawText = _txtPhraseText != null ? CustomPhraseStore.SanitizeField(_txtPhraseText.Text) : "";
            int rankIdx = (_cmbPhraseRank != null && _cmbPhraseRank.SelectedIndex >= 0) ? _cmbPhraseRank.SelectedIndex : 0;

            string conf = string.IsNullOrEmpty(rawCode) ? null : FindToolConflictForCode(rawCode);
            bool hasConf = !string.IsNullOrEmpty(conf);

            _phrasePreviewStrip.PreviewCode = rawCode;
            _phrasePreviewStrip.PreviewText = rawText;
            _phrasePreviewStrip.RankIndex = rankIdx;
            _phrasePreviewStrip.HasConflict = hasConf;
            _phrasePreviewStrip.ConflictToolName = hasConf ? conf : "";

            if (_lblPhraseAddConflict != null)
            {
                bool changed = (_lblPhraseAddConflict.Visible != hasConf);
                _lblPhraseAddConflict.Visible = hasConf;
                _lblPhraseAddConflict.ForeColor = _palette.Danger;
                _lblPhraseAddConflict.Text = hasConf
                    ? string.Format("提醒：编码「{0}」与内置工具「{1}」重名，建议换用其他编码或调整工具触发词。", rawCode, conf)
                    : "";
                if (changed && _activePageIndex == 4 && _toolsSubTabIndex == 0)
                {
                    LayoutActivePage();
                }
            }
        }

        private void OnAddPhraseClick(object sender, EventArgs e)
        {
            if (_customPhraseDoc == null) ReloadCustomPhrasesFromDisk();
            string code = _txtPhraseCode != null ? CustomPhraseStore.SanitizeField(_txtPhraseCode.Text) : "";
            string text = _txtPhraseText != null ? CustomPhraseStore.SanitizeField(_txtPhraseText.Text) : "";
            if (string.IsNullOrEmpty(code))
            {
                ShowToast("请先输入短语编码（如 yx）", true);
                if (_txtPhraseCode != null) _txtPhraseCode.FocusInput();
                return;
            }
            if (string.IsNullOrEmpty(text))
            {
                ShowToast("请先输入短语内容", true);
                if (_txtPhraseText != null) _txtPhraseText.FocusInput();
                return;
            }

            int rankIdx = (_cmbPhraseRank != null && _cmbPhraseRank.SelectedIndex >= 0) ? _cmbPhraseRank.SelectedIndex : 0;
            int weight = CustomPhraseStore.RankIndexToWeight(rankIdx);

            CustomPhraseEntry existing = null;
            for (int i = 0; i < _customPhraseDoc.Entries.Count; i++)
            {
                CustomPhraseEntry item = _customPhraseDoc.Entries[i];
                if (item != null &&
                    string.Equals(item.Code, code, StringComparison.Ordinal) &&
                    string.Equals(item.Text, text, StringComparison.Ordinal))
                {
                    existing = item;
                    break;
                }
            }

            bool isUpdate = (existing != null);
            if (isUpdate)
            {
                existing.Weight = weight;
                existing.HasExplicitWeight = true;
            }
            else
            {
                var entry = new CustomPhraseEntry
                {
                    Code = code,
                    Text = text,
                    Weight = weight,
                    HasExplicitWeight = true
                };
                _customPhraseDoc.Entries.Insert(0, entry);
            }

            _phrasesDirty = true;
            MarkConfigDirty();
            if (_txtPhraseSearch != null && !string.IsNullOrEmpty(_txtPhraseSearch.Text))
            {
                _txtPhraseSearch.Text = "";
            }
            if (_txtPhraseCode != null) _txtPhraseCode.Text = "";
            if (_txtPhraseText != null) _txtPhraseText.Text = "";
            RefreshPhraseListAndConflicts();
            UpdatePhrasePreviewStrip();
            if (_txtPhraseCode != null) _txtPhraseCode.FocusInput();

            string conf = FindToolConflictForCode(code);
            if (!string.IsNullOrEmpty(conf))
            {
                ShowToast("已添加「" + code + "」（注意与 " + conf + " 冲突）", false);
            }
            else
            {
                ShowToast((isUpdate ? "已更新「" : "已添加「") + code + " → " + text + "」，点击应用并部署后生效", false);
            }
        }

        public void SetToolsSubTabForAudit(int subIdx)
        {
            EnsurePageBuilt(4);
            SelectToolsSubTab(subIdx);
        }

        public void SetSampleCustomPhrasesForAudit(string[] pipeEntries)
        {
            EnsurePageBuilt(4);
            var doc = new CustomPhraseDocument
            {
                HeaderLines = CustomPhraseStore.CreateDefaultHeaderLines()
            };
            if (pipeEntries != null)
            {
                for (int i = 0; i < pipeEntries.Length; i++)
                {
                    string raw = pipeEntries[i] ?? "";
                    string[] p = raw.Split('|');
                    if (p.Length < 2) continue;
                    int w = 100;
                    if (p.Length >= 3)
                    {
                        int parsed;
                        if (int.TryParse(p[2], out parsed) && parsed >= 0) w = parsed;
                    }
                    doc.Entries.Add(new CustomPhraseEntry
                    {
                        Code = CustomPhraseStore.SanitizeField(p[0]),
                        Text = CustomPhraseStore.SanitizeField(p[1]),
                        Weight = w,
                        HasExplicitWeight = true
                    });
                }
            }
            _customPhraseDoc = doc;
            if (_txtPhraseSearch != null) _txtPhraseSearch.Text = "";
            if (_txtPhraseCode != null) _txtPhraseCode.Text = "";
            if (_txtPhraseText != null) _txtPhraseText.Text = "";
            if (_phraseListCtrl != null) _phraseListCtrl.CancelInlineEdit();
            RefreshPhraseListAndConflicts();
            UpdatePhrasePreviewStrip();
            if (_activePageIndex == 4) LayoutActivePage();
        }

        private static string SanitizeToolTriggerValue(ToolRowWidgets row, string raw)
        {
            if (row.SanitizeKind == "char") return InstalledState.SanitizeSingleCharTrigger(raw, row.DefaultTrigger);
            if (row.SanitizeKind == "prefix") return InstalledState.SanitizePrefixTrigger(raw, row.DefaultTrigger);
            return InstalledState.SanitizeWordTrigger(raw, row.DefaultTrigger);
        }

        private static string BuildToolLiveExample(ToolRowWidgets row, string rawTrig)
        {
            string t = string.IsNullOrWhiteSpace(rawTrig) ? row.DefaultTrigger : rawTrig.Trim();
            if (row.KeyId == "date") return string.Format("例：{0} → 2026-12-15", t);
            if (row.KeyId == "time") return string.Format("例：{0} → 14:30:25", t);
            if (row.KeyId == "week") return string.Format("例：{0} → 星期二", t);
            if (row.KeyId == "lunar") return string.Format("例：{0} → 丙午年冬月初七", t);
            if (row.KeyId == "number") return string.Format("例：{0}125 → 壹佰贰拾伍元整", t);
            if (row.KeyId == "calc") return string.Format("例：{0}2+3*4 → 14", t);
            if (row.KeyId == "uuid") return string.Format("例：{0} → 550e8400-...", t);
            return string.Format("例：{0}62 → b", t);
        }

        private void UpdateToolRowSubtitle(ToolRowWidgets row)
        {
            if (row == null || row.LblSub == null) return;
            string trig = SanitizeToolTriggerValue(row, row.TxtTrigger != null ? row.TxtTrigger.Text : row.DefaultTrigger);
            string full = row.Toggle != null && !row.Toggle.Checked
                ? row.BaseSubtitle + "（当前已关闭，触发词恢复普通拼音输入）"
                : row.BaseSubtitle + " · " + BuildToolLiveExample(row, trig);
            row.LblSub.Text = full;
            _toolTip.SetToolTip(row.LblSub, full);
        }

        private void UpdateToolsDuplicateWarning()
        {
            if (_lblToolsDupWarn == null) return;
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string dupTrig = null;
            string dupTools = null;
            for (int i = 0; i < _toolRows.Count; i++)
            {
                ToolRowWidgets r = _toolRows[i];
                if (r.Toggle == null || !r.Toggle.Checked) continue;
                string clean = SanitizeToolTriggerValue(r, r.TxtTrigger != null ? r.TxtTrigger.Text : r.DefaultTrigger);
                string prevName;
                if (seen.TryGetValue(clean, out prevName))
                {
                    dupTrig = clean;
                    dupTools = prevName + " 与 " + r.ToolName;
                    break;
                }
                seen[clean] = r.ToolName;
            }

            bool hasDup = !string.IsNullOrEmpty(dupTrig);
            bool changed = (_lblToolsDupWarn.Visible != hasDup);
            _lblToolsDupWarn.Visible = hasDup;
            _lblToolsDupWarn.Text = hasDup
                ? string.Format("提示：检测到 {0} 使用了相同触发词「{1}」，建议修改以免触发冲突。", dupTools, dupTrig)
                : "";
            if (changed && _activePageIndex == 4)
            {
                LayoutActivePage();
            }
        }

        private void UpdateToolsKernelNotice()
        {
            if (_cardToolsNotice == null) return;
            bool isCpp = (_pageBuilt[1] && _segEnginePipeline != null)
                ? (_segEnginePipeline.SelectedIndex == 1)
                : (InstalledState.SanitizeEnginePipelineMode(_state.EnginePipelineMode) == "cpp");
            bool showNotice = (_toolsSubTabIndex == 1 && isCpp);
            if (_cardToolsNotice.Visible != showNotice)
            {
                _cardToolsNotice.Visible = showNotice;
                if (_activePageIndex == 4) LayoutActivePage();
            }
            RefreshPhraseListAndConflicts();
            UpdatePhrasePreviewStrip();
        }

        private void OnResetQuickToolsClick(object sender, EventArgs e)
        {
            _suppressConfigEvents = true;
            try
            {
                for (int i = 0; i < _toolRows.Count; i++)
                {
                    ToolRowWidgets r = _toolRows[i];
                    if (r.Toggle != null) r.Toggle.Checked = true;
                    if (r.TxtTrigger != null)
                    {
                        r.TxtTrigger.Text = r.DefaultTrigger;
                        r.TxtTrigger.Enabled = (Thread.VolatileRead(ref _busyFlag) == 0);
                    }
                    UpdateToolRowSubtitle(r);
                }
            }
            finally
            {
                _suppressConfigEvents = false;
            }
            UpdateToolsDuplicateWarning();
            RefreshPhraseListAndConflicts();
            UpdatePhrasePreviewStrip();
            MarkConfigDirty();
            ShowToast("已恢复 8 项快捷工具的默认触发词", false);
        }

        private void LoadToolsControlsFromState()
        {
            _state.NormalizeQuickTools();
            _suppressConfigEvents = true;
            try
            {
                bool[] en = new bool[]
                {
                    _state.ToolDateEnabled, _state.ToolTimeEnabled, _state.ToolWeekEnabled, _state.ToolLunarEnabled,
                    _state.ToolNumberEnabled, _state.ToolCalcEnabled, _state.ToolUuidEnabled, _state.ToolUnicodeEnabled
                };
                string[] tr = new string[]
                {
                    _state.ToolDateTrigger, _state.ToolTimeTrigger, _state.ToolWeekTrigger, _state.ToolLunarTrigger,
                    _state.ToolNumberTrigger, _state.ToolCalcTrigger, _state.ToolUuidTrigger, _state.ToolUnicodeTrigger
                };
                bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
                for (int i = 0; i < _toolRows.Count && i < en.Length; i++)
                {
                    ToolRowWidgets r = _toolRows[i];
                    r.Toggle.Checked = en[i];
                    r.TxtTrigger.Text = tr[i];
                    r.TxtTrigger.Enabled = notBusy && en[i];
                    UpdateToolRowSubtitle(r);
                }
                UpdateToolsDuplicateWarning();
                UpdateToolsKernelNotice();
            }
            finally
            {
                _suppressConfigEvents = false;
            }
        }
    }
}
