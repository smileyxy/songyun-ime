using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal sealed partial class MainForm : Form
    {
        private readonly InstalledState _state;
        private readonly string _statePath;
        private readonly object _stateLock = new object();
        private readonly ModernToolTip _toolTip = new ModernToolTip();

        private ThemePalette _palette = ThemePalette.Light;
        private UserPreferenceChangedEventHandler _userPrefHandler;

        // Shell chrome
        private Panel _sidebar;
        private Panel _rightHost;
        private Panel _pageViewport;
        private Panel _footerBar;
        private Panel _logDrawer;
        private ModernToast _toast;
        private readonly List<Panel> _pages = new List<Panel>();
        private readonly bool[] _pageBuilt = new bool[8];
        private readonly List<ModernNavButton> _navButtons = new List<ModernNavButton>();
        private int _activePageIndex = 0;
        private bool _inLayout = false;
        private bool _hasProbedTasks = false;
        private bool _probedDailySync = false;
        private bool _probedWeeklyUpdate = false;

        private const int WM_DPICHANGED = 0x02E0;
        private const int WM_SETREDRAW = 0x000B;
        private const uint RDW_ALL_FOR_SWITCH = 0x0585u;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        private volatile List<CloudTarget> _prefetchedCloudTargets;
        private volatile bool _petSpritesPrewarmed = false;
        private System.Windows.Forms.Timer _idlePrewarmTimer;
        private int _prewarmNextPage = 1;
        private long _lastPhrasesWriteTicks = -1;
        private long _lastCompanionStateWriteTicks = -1;

        [StructLayout(LayoutKind.Sequential)]
        private struct NATIVE_RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private bool _inShellLayout = false;
        private bool _inDpiChange = false;
        private float _auditFontScale = 1f;

        // Sidebar widgets
        private Panel _brandMarkPanel;
        private Label _lblBrandTitle;
        private Label _lblBrandSub;
        private Panel _navBottomDivider;
        private ModernCard _sidebarStatusCard;
        private Panel _dotEngine;
        private Label _lblEngineState;
        private Label _lblEnginePriority;
        private Label _lblEngineProfile;
        private Label _lblThemeCaption;
        private bool _engineRunning = true;
        private System.Windows.Forms.Timer _engineStatusTimer;
        private int _engineStatusChecking = 0;
        private ModernSegmented _segUiTheme;
        private bool _suppressUiThemeEvent = false;

        // Footer & log drawer widgets
        private Label _lblLogTitle;
        private ModernButton _btnClearLog;
        private ModernButton _btnHideLog;
        private ModernButton _btnToggleLog;
        private Label _lblFooterStatus;
        private ModernButton _btnFooterSecondary;
        private ModernButton _btnFooterPrimary;
        private ModernProgressBar _progressBar;
        private Label _lblProgressStatus;
        private TextBox _txtLog;

        // Overview page (0)
        private ModernCard _cardStatus;
        private ModernCard _cardUpdate;
        private ModernCard _cardOverviewOps;
        // Companion page (6)
        private ModernCompanionCard[] _companionCards;
        private ModernCard _cardCompanionList;
        private Label _lblCompPopTitle;
        private Label _lblCompPopSub;
        private ModernButton _btnOpenQuickPopover;
        private Panel _compDiv1;
        private Label _lblCompanionAutoStart;
        private Label _lblCompanionAutoSub;
        private ModernToggle _chkCompanionAutoStart;
        private Panel _compDiv2;
        private Label _lblPetEdgeDock;
        private Label _lblPetEdgeDockSub;
        private ModernButton _btnResetPetPos;
        private ModernToggle _chkPetEdgeDock;
        private Panel _compDiv3;
        private Label _lblPetSizeTitle;
        private Label _lblPetSizeSub;
        private ModernSlider _sldPetSize;
        private Panel _compDiv4;
        private Label _lblPetSyncColorTitle;
        private Label _lblPetSyncColorSub;
        private Panel _pnlPetSyncSwatch;
        private ModernToggle _chkPetSyncSkinColor;
        private Panel _compDiv5;
        private Label _lblPetCostumeTitle;
        private Label _lblPetCostumeSub;
        private ModernSelect _cmbPetCostume;
        private Panel _compDiv7;
        private Label _lblPetIdleFreqTitle;
        private Label _lblPetIdleFreqSub;
        private ModernSelect _cmbPetIdleFreq;
        private Panel _compDiv6;
        private Label _lblPetFestTitle;
        private Label _lblPetFestSub;
        private Panel _pnlPetFestPill;
        private ModernToggle _chkPetFestivalEgg;
        private Panel _pnlPetGestureStrip;
        private Panel _compDiv8;
        private Label _lblPetUpdateNotifyTitle;
        private Label _lblPetUpdateNotifySub;
        private ModernToggle _chkPetUpdateNotify;
        private Label _lblPetTypingSyncTitle;
        private Label _lblPetTypingSyncSub;
        private ModernSegmented _segPetTypingSync;
        private Label _lblPetTypingChars;
        private ModernToggle _chkPetTypingChars;
        private Panel _compDiv9;
        private bool _suppressCompanionEvents = false;
        private EventWaitHandle _showWindowEvent;
        private EventWaitHandle _checkUpdateEvent;
        private volatile bool _wakeupStopping = false;
        private Label _lblWeaselVer;
        private Label _lblIceVer;
        private Label _lblGramVer;
        private Label _lblLastUpdate;
        private Label _lblPaths;
        private ModernButton _btnCheckUpdate;
        private ModernButton _btnUpgradeWeasel;
        private ModernButton _btnUpgradeSuite;
        private Panel _pnlUpdateStatusPill;
        private string _updateStatusText = "已是最新";
        private int _updateStatusTone = 0;
        private Font _cachedUpdatePillFont;
        private float _cachedUpdatePillPt = -1f;
        private Label _lblWeeklyTitle;
        private Label _lblWeeklySub;
        private ModernToggle _chkWeeklyAutoUpdate;
        private ModernToggle _chkAutoUpdateDicts;
        private Label _lblAutoUpdateDicts;
        private ModernToggle _chkAutoUpdateSuite;
        private Label _lblAutoUpdateSuite;
        private Label _lblUpdateSchedCap;
        private ModernSelect _cmbUpdateFreq;
        private ModernSelect _cmbUpdateDay;
        private ModernTimePicker _dtpUpdateTime;
        private ModernButton _btnApplyUpdateSched;
        private bool _updateSchedDirty = false;
        private string _populatedUpdateDayKind = "";
        private static readonly string[] UpdateFreqKeys = new string[] { "daily", "weekly", "monthly" };
        private static readonly string[] WeekdayLabelsZh = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
        private Panel _updateDiv1;
        private Label _lblMirrorTitle;
        private Label _lblMirrorSub;
        private ModernSegmented _segMirrorMode;
        private Label _lblCustomMirror;
        private ModernInputBox _txtCustomMirror;
        private bool _suppressMirrorEvents = false;
        private ModernButton _btnOverviewSync;
        private ModernButton _btnPhrase;
        private ModernButton _btnOverviewRestart;
        private ModernButton _btnBackupConfig;

        private string _pendingWeaselUrl = "";
        private string _pendingWeaselVersion = "";
        private long _pendingWeaselSize = 0;
        private string _pendingWeaselSha256 = "";
        private SuiteReleaseInfo _pendingSuiteRelease;
        private bool _weaselReloadPillActive = false;
        private int _weaselReloadChecking = 0;
        private DateTime _lastWeaselReloadCheckUtc = DateTime.MinValue;
        private readonly string _upgradedFromVersion;
        private readonly bool _autoCheckOnShown;
        private volatile bool _allowCloseWhileBusy = false;
        private int _busyFlag = 0;
        private bool _suppressTaskEvents = false;
        private bool _suppressPresetEvents = false;
        private bool _suppressConfigEvents = false;
        private bool _hasUnsavedConfig = false;
        private bool _hasConfigDrift = false;
        private string _configDriftReason = "";

        // Performance page (1)
        private ModernCard _cardPerfPresets;
        private ModernCard _cardPerfGrammar;
        private ModernButton _btnGrammarInstall;
        private ModernButton _btnGrammarRemove;
        private Label _lblGramCardTitle;
        private Label _lblGramCardSub;
        private ModernToggle _chkGrammarEnabled;
        private ModernCard _cardPerfAdv;
        private ModernButton _btnTogglePerfAdv;
        private Label _lblPerfAdvCollapsed;
        private Panel _pnlPerfAdvBody;
        private Panel _perfDiv1;
        private Panel _perfDiv2;
        private Panel _perfDiv3;
        private bool _advPerfExpanded = false;
        private readonly ModernPresetCard[] _presetCards = new ModernPresetCard[4];
        private Label _lblPresetDesc;
        private Label _lblPipelineCaption;
        private ModernSegmented _segEnginePipeline;
        private Label _lblDictScaleCaption;
        private ModernSegmented _segDictScale;
        private ModernToggle _chkRadicalLookup;
        private Label _lblRadicalTitle;
        private Label _lblRadicalSub;
        private ModernToggle _chkTraditionalize;
        private Label _lblTradTitle;
        private Label _lblTradSub;
        private ModernToggle _chkSuperAbbrev;
        private Label _lblSuperAbbrevTitle;
        private Label _lblSuperAbbrevSub;
        private ModernToggle _chkWordCompletion;
        private Label _lblWordCompTitle;
        private Label _lblWordCompSub;
        private ModernToggle _chkTypoTolerance;
        private Label _lblTypoTolTitle;
        private Label _lblTypoTolSub;
        private Label _lblContextualTitle;
        private Label _lblContextualSub;
        private ModernToggle _chkContextual;
        private Label _lblCollocCaption;
        private ModernSlider _sldCollocMax;
        private Label _lblHomoPCaption;
        private ModernSlider _sldMaxHomophones;
        private Label _lblHomoGCaption;
        private ModernSlider _sldMaxHomographs;
        private Label _lblDiskHint;
        private ModernToggle _chkWarmupCache;
        private Label _lblWarmupTitle;
        private Label _lblWarmupSub;
        private ModernToggle _chkHighPriority;
        private Label _lblHighPrioTitle;
        private Label _lblHighPrioSub;
        private ModernToggle _chkSlimFontChain;
        private Label _lblSlimFontTitle;
        private Label _lblSlimFontSub;
        private ModernButton _btnWarmupNow;
        private Label _lblWarmupBtnHint;

        // Style & Visual page (2)
        private LiveCandidatePreview _candidatePreview;
        private ModernCard _cardStyleSkins;
        private ModernSkinChip[] _skinChips;
        private ModernCard _cardStyleVisual;
        private string _selectedSkinId;
        private Label _lblLabelFmt;
        private ModernSegmented _segLabelFmt;
        private Label _lblHoverType;
        private ModernSegmented _segHoverType;
        private Label _lblOrient;
        private ModernSegmented _segHorizontal;
        private Label _lblPageSz;
        private ModernSegmented _segPageSize;
        private Label _lblFontCaption;
        private ModernSlider _sldFontPoint;
        private Label _lblCornerCaption;
        private ModernSlider _sldCornerRadius;
        private Label _lblShadowCaption;
        private ModernSlider _sldShadowRadius;
        private Label _lblPaddingCaption;
        private ModernSegmented _segPaddingPreset;
        private Panel _styleMidDivider;
        private Panel _styleDivider;
        private Label _lblInlineTitle;
        private Label _lblInlineSub;
        private ModernToggle _chkInlinePreedit;
        private Label _lblEmojiTitle;
        private Label _lblEmojiSub;
        private ModernToggle _chkEmoji;

        // Keys & Per-App page (3)
        private ModernCard _cardKeysComposer;
        private ModernCard _cardKeysShortcuts;
        private ModernCard _cardKeysApps;
        private ModernButton _btnResetHotkeys;
        private readonly Label[] _lblShortcutCaptions = new Label[8];
        private ModernHotkeyBox _hkDeleteCand;
        private ModernHotkeyBox _hkCompanionPopover;
        private ModernSelect _cmbPagePreset;
        private ModernSelect _cmbSelectCharPreset;
        private ModernHotkeyBox _hkTraditionalize;
        private ModernHotkeyBox _hkAsciiPunct;
        private ModernHotkeyBox _hkFullShape;
        private ModernHotkeyBox _hkSwitcher;
        private Label _lblShortcutsFooter;
        private Label _lblShiftL;
        private Label _lblShiftR;
        private Label _lblCaps;
        private Label _lblTipStyle;
        private Label _lblTipDur;
        private ModernSelect _cmbShiftL;
        private ModernSelect _cmbShiftR;
        private ModernSelect _cmbCapsLock;
        private ModernSegmented _segAsciiTipStyle;
        private ModernSlider _sldAsciiTipDuration;
        private ShiftTipInlinePreview _shiftTipInlinePreview;
        private readonly ModernPresetCard[] _cardAppPresets = new ModernPresetCard[3];
        private Panel _appsDivider;
        private ModernInputBox _txtCustomApp;
        private ModernButton _btnAddCustomApp;
        private ModernButton _btnPickRunningApp;
        private Label _lblNoCustomApps;
        private readonly List<ModernAppChip> _appChips = new List<ModernAppChip>();
        private readonly List<string> _pendingCustomApps = new List<string>();

        // Quick Tools page (4)
        private sealed class ToolRowWidgets
        {
            public string KeyId;
            public string ToolName;
            public string BaseSubtitle;
            public string SanitizeKind; // "word", "prefix", "char"
            public string DefaultTrigger;
            public Label LblTitle;
            public Label LblSub;
            public Label LblTrigCaption;
            public ModernInputBox TxtTrigger;
            public ModernToggle Toggle;
            public Panel Divider;
        }
        private ModernSegmented _segToolsSubTab;
        private int _toolsSubTabIndex = 0;
        private ModernCard _cardPhraseQuickAdd;
        private Label _lblPhraseCode;
        private ModernInputBox _txtPhraseCode;
        private Label _lblPhraseText;
        private ModernInputBox _txtPhraseText;
        private Label _lblPhraseRank;
        private ModernSelect _cmbPhraseRank;
        private ModernButton _btnPhraseAdd;
        private Label _lblPhraseAddConflict;
        private PhraseCandidateStrip _phrasePreviewStrip;
        private ModernCard _cardPhraseList;
        private ModernInputBox _txtPhraseSearch;
        private ModernButton _btnPhraseOpenFile;
        private Panel _pnlPhraseConflictBanner;
        private Label _lblPhraseConflictBanner;
        private ModernButton _btnPhraseConflictJump;
        private CustomPhraseListControl _phraseListCtrl;
        private CustomPhraseDocument _customPhraseDoc;
        private bool _phrasesDirty = false;
        private ModernCard _cardToolsNotice;
        private Label _lblToolsNotice;
        private ModernButton _btnToolsSwitchEngine;
        private ModernCard _cardToolsList;
        private ModernButton _btnResetTools;
        private Label _lblToolsDupWarn;
        private readonly List<ToolRowWidgets> _toolRows = new List<ToolRowWidgets>();

        // Sync page (5)
        private ModernCard _cardSyncDevice;
        private ModernCard _cardSyncLocal;
        private ModernCard _cardSyncFolder;
        private ModernCard _cardSyncWebDav;
        private ModernCard _cardSyncSchedule;
        private Label _lblSyncId;
        private Label _lblSyncIdTip;
        private Label _lblSyncMode;
        private Label _lblSyncLocalDesc;
        private Label _lblSyncDir;
        private Label _lblSyncCloudsTitle;
        private Label _lblWebDavPreset;
        private Label _lblWebDavUrl;
        private Label _lblWebDavRemoteDir;
        private Label _lblWebDavUser;
        private Label _lblWebDavPass;
        private Label _lblWebDavShowPass;
        private Label _lblWebDavInsecure;
        private ModernInputBox _txtInstallId;
        private ModernSegmented _segSyncMode;
        private ModernInputBox _txtSyncDir;
        private ModernButton _btnBrowseSyncDir;
        private readonly List<ModernButton> _cloudBtns = new List<ModernButton>();
        private readonly List<Label> _cloudLabels = new List<Label>();
        private Label _lblFolderGuide;
        private ModernSelect _cmbWebDavPreset;
        private ModernButton _btnWebDavTest;
        private ModernInputBox _txtWebDavUrl;
        private ModernInputBox _txtWebDavRemoteDir;
        private Label _lblWebDavPreview;
        private ModernInputBox _txtWebDavUser;
        private ModernInputBox _txtWebDavPass;
        private ModernToggle _chkShowWebDavPass;
        private ModernToggle _chkWebDavInsecure;
        private Label _lblWebDavHint;
        private bool _webDavDecryptFailed = false;
        private System.Windows.Forms.Timer _petSizeDebounceTimer;
        private Font _cachedSwatchFont;
        private float _cachedSwatchFontPt = -1f;
        private ModernToggle _chkDailySync;
        private Label _lblDailySyncTitle;
        private Label _lblDailySyncSub;
        private Label _lblSyncSchedCap;
        private ModernSelect _cmbSyncFreq;
        private ModernSelect _cmbSyncInterval;
        private ModernSelect _cmbSyncWeekday;
        private ModernTimePicker _dtpSyncTime;
        private Label _lblSyncTimeTip;
        private Panel _syncSchedDiv1;
        private Label _lblSyncStatus;
        private Label _lblSyncSummary;
        private static readonly string[] SyncFreqKeys = new string[] { "hourly", "daily", "weekly" };
        private static readonly int[] SyncIntervalHourValues = new int[] { 1, 2, 4, 6, 12 };
        private bool _suppressSyncEvents = false;
        private List<CloudTarget> _cloudTargets;

        // Diagnostics page (7)
        private ModernCard _cardDiagOps;
        private ModernCard _cardDiagUninstall;
        private ModernButton _btnAboutLicense;
        private ModernButton _btnRestart;
        private ModernButton _btnFixAcl;
        private ModernButton _btnOpenLogs;
        private ModernButton _btnOpenUser;
        private ModernButton _btnOfficialSettings;
        private ModernButton _btnImportBackup;
        private Panel _diagDiv;
        private Label _lblDiagRootNote;
        private ModernButton _btnMigrateUserData;
        private Label _lblUninstDesc;
        private ModernButton _btnUninstall;

        private static readonly string[] PerfProfileKeys = new string[] { "smooth", "extreme", "accuracy", "lite", "custom" };
        private static readonly string[] PaddingPresets = new string[] { "balanced", "flush", "spacious" };
        private static readonly string[] ShiftActions = new string[] { "commit_code", "inline_ascii", "commit_text", "clear", "noop" };
        private static readonly string[] CapsActions = new string[] { "clear", "commit_code", "commit_text", "noop" };
        private static readonly string[] AsciiTipStyles = new string[] { "bilingual", "dot", "hidden" };
        private static readonly string[] WebDavPresetKeys = new string[] { "nutstore", "alist", "nextcloud", "custom" };
        private static readonly string[] SyncModeKeys = new string[] { "local", "folder", "webdav" };
        private static readonly string[] PetCostumeKeys = PetManifest.CostumeKeys;
        private static readonly string[] PetIdleFreqKeys = PetManifest.IdleFreqKeys;

        private static int IndexOfAction(string[] actions, string value, int fallbackIndex)
        {
            for (int i = 0; i < actions.Length; i++)
            {
                if (string.Equals(actions[i], value, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return fallbackIndex;
        }

        public MainForm(InstalledState state, string statePath)
            : this(state, statePath, "", false)
        {
        }

        public MainForm(InstalledState state, string statePath, string upgradedFromVersion, bool autoCheckOnShown)
        {
            _state = state;
            _statePath = statePath;
            _upgradedFromVersion = (upgradedFromVersion ?? "").Trim();
            _autoCheckOnShown = autoCheckOnShown;
            _palette = ThemePalette.Resolve(_state.UiThemeMode);

            SuspendLayout();
            Text = ProductIdentity.ManagerWindowTitleZh;
            ClientSize = new Size(920, 686);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = _palette.WindowBg;
            ForeColor = _palette.Ink;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AppIconHelper.Attach(this);

            HandleCreated += delegate
            {
                DwmHelper.ApplyDarkTitleBar(this, _palette.IsDark);
            };

            _suppressConfigEvents = true;
            BuildShellLayout();
            BuildAllPages();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            ApplyThemePalette(_palette);
            _suppressConfigEvents = false;
            ClearConfigDirty();
            _hasConfigDrift = ConfigGenerator.DetectManagedConfigDrift(_state, out _configDriftReason);
            RefreshFooterDirtyState();
            UpdateToolsKernelNotice();
            RefreshOverviewLabels();
            SelectPage(0);

            _userPrefHandler = delegate
            {
                if (InstalledState.SanitizeUiThemeMode(_state.UiThemeMode) == "auto")
                {
                    SafeUi(delegate
                    {
                        ApplyThemePalette(ThemePalette.Resolve("auto"));
                    });
                }
            };
            try { SystemEvents.UserPreferenceChanged += _userPrefHandler; } catch { }

            Load += delegate
            {
                UiDraw.ClampFormToWorkingArea(this, 820, 540);
                LayoutShell();
                LayoutActivePage();
            };

            Shown += delegate
            {
                SyncTaskCheckboxesAsync();
                UpdateSidebarEngineStatusAsync();
                if (_engineStatusTimer != null) _engineStatusTimer.Start();
                StartSingleInstanceWakeupListener();
                if (Left > -10000 && Top > -10000 &&
                    InstalledState.SanitizeCompanionMode(_state.CompanionMode) != "off")
                {
                    string selfExe = Assembly.GetExecutingAssembly().Location;
                    var compThread = new Thread(delegate()
                    {
                        try { SystemIntegration.EnsureCompanionRunningIfEnabled(_state, selfExe); } catch { }
                    });
                    compThread.IsBackground = true;
                    compThread.Start();
                }
                bool clearedStaleSuite = false;
                if (!string.IsNullOrEmpty(_state.PendingSuiteUpdateVersion) &&
                    SystemIntegration.CompareVersions(_state.PendingSuiteUpdateVersion, ProductIdentity.SuiteVersion) <= 0)
                {
                    ReloadCompanionRuntimeFromDisk();
                    _state.PendingSuiteUpdateVersion = "";
                    _state.DismissedSuiteUpdateVersion = "";
                    try { SaveStateSafe(true, false); } catch { }
                    SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                    clearedStaleSuite = true;
                }
                if (!string.IsNullOrEmpty(_upgradedFromVersion))
                {
                    if (!clearedStaleSuite)
                    {
                        ReloadCompanionRuntimeFromDisk();
                        _state.PendingSuiteUpdateVersion = "";
                        _state.DismissedSuiteUpdateVersion = "";
                        try { SaveStateSafe(true, false); } catch { }
                        SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                    }
                    SetUpdateStatusPill(
                        "已升级 v" + ProductIdentity.SuiteVersion,
                        "已从 v" + _upgradedFromVersion + " 原地升级至 v" + ProductIdentity.SuiteVersion + " 并自动重新部署",
                        0);
                    ShowToast("已成功升级至" + ProductIdentity.SuiteNameZh + " v" + ProductIdentity.SuiteVersion + "，新配置已生效", false);
                }
                else if (_autoCheckOnShown)
                {
                    BeginInvoke((MethodInvoker)delegate { OnCheckAndUpdateClick(this, EventArgs.Empty); });
                }
                else
                {
                    RefreshWeaselReloadStatusAsync(true, true);
                }
                if (Left > -10000 && Top > -10000)
                {
                    StartBackgroundPrewarm();
                }
            };

            Activated += delegate
            {
                UpdateSidebarEngineStatusAsync();
                if (_weaselReloadPillActive)
                {
                    RefreshWeaselReloadStatusAsync(false, true);
                }
            };

            Disposed += delegate
            {
                _wakeupStopping = true;
                if (_showWindowEvent != null)
                {
                    try { _showWindowEvent.Set(); _showWindowEvent.Dispose(); } catch { }
                    _showWindowEvent = null;
                }
                if (_checkUpdateEvent != null)
                {
                    try { _checkUpdateEvent.Set(); _checkUpdateEvent.Dispose(); } catch { }
                    _checkUpdateEvent = null;
                }
                if (_engineStatusTimer != null)
                {
                    try { _engineStatusTimer.Stop(); _engineStatusTimer.Dispose(); } catch { }
                    _engineStatusTimer = null;
                }
                if (_idlePrewarmTimer != null)
                {
                    try { _idlePrewarmTimer.Stop(); _idlePrewarmTimer.Dispose(); } catch { }
                    _idlePrewarmTimer = null;
                }
                if (_petSizeDebounceTimer != null)
                {
                    try { _petSizeDebounceTimer.Stop(); _petSizeDebounceTimer.Dispose(); } catch { }
                    _petSizeDebounceTimer = null;
                }
                if (_cachedSwatchFont != null)
                {
                    try { _cachedSwatchFont.Dispose(); } catch { }
                    _cachedSwatchFont = null;
                }
                if (_cachedUpdatePillFont != null)
                {
                    try { _cachedUpdatePillFont.Dispose(); } catch { }
                    _cachedUpdatePillFont = null;
                }
                if (_userPrefHandler != null)
                {
                    try { SystemEvents.UserPreferenceChanged -= _userPrefHandler; } catch { }
                    _userPrefHandler = null;
                }
                try { _toolTip.Dispose(); } catch { }
            };

            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!_allowCloseWhileBusy && Thread.VolatileRead(ref _busyFlag) != 0)
                {
                    DialogResult dr = ShowMsg(
                        "当前有更新、部署或同步任务正在后台执行，强行关闭可能导致本次操作未完成。\r\n确定仍要关闭" + ProductIdentity.ManagerTitleZh + "吗？",
                        ProductIdentity.ManagerTitleZh,
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2,
                        true);
                    if (dr != DialogResult.Yes)
                    {
                        e.Cancel = true;
                    }
                }
                if (!e.Cancel && _petSizeDebounceTimer != null && _petSizeDebounceTimer.Enabled)
                {
                    try
                    {
                        _petSizeDebounceTimer.Stop();
                        ApplyCompanionSettingsLive(false);
                    }
                    catch { }
                }
            };
        }

        private void BuildShellLayout()
        {
            _rightHost = new Panel
            {
                Size = new Size(724, 686),
                Dock = DockStyle.Fill,
                Tag = "window",
                BackColor = _palette.WindowBg
            };

            _pageViewport = new Panel
            {
                Size = new Size(724, 632),
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Tag = "window",
                BackColor = _palette.WindowBg
            };
            _pageViewport.SizeChanged += delegate
            {
                LayoutActivePage();
            };

            _logDrawer = new Panel
            {
                Size = new Size(724, 148),
                Dock = DockStyle.Bottom,
                Visible = false,
                Tag = "log",
                BackColor = _palette.LogBg
            };
            _logDrawer.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (var pen = new Pen(_palette.Hairline, 1f))
                {
                    pe.Graphics.DrawLine(pen, 0, 0, _logDrawer.Width, 0);
                }
            };

            _logDrawer.SizeChanged += delegate { if (!_inShellLayout) LayoutShell(); };

            _lblLogTitle = new Label
            {
                Text = "运行日志与进度",
                Font = new Font("Microsoft YaHei UI", 8.75f, FontStyle.Bold),
                Location = new Point(16, 7),
                Size = new Size(106, 20),
                BackColor = Color.Transparent
            };

            _progressBar = new ModernProgressBar
            {
                Location = new Point(128, 12),
                Size = new Size(280, 8)
            };

            _lblProgressStatus = new Label
            {
                Text = "就绪",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Location = new Point(418, 7),
                Size = new Size(176, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _btnClearLog = new ModernButton
            {
                Text = "清空",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(602, 4),
                Size = new Size(52, 24)
            };
            _btnClearLog.Click += delegate { _txtLog.Clear(); };

            _btnHideLog = new ModernButton
            {
                Text = "收起",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(658, 4),
                Size = new Size(52, 24)
            };
            _btnHideLog.Click += delegate { SetLogDrawerVisible(false); };

            _txtLog = new TextBox
            {
                Location = new Point(16, 34),
                Size = new Size(692, 102),
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical,
                Tag = "log",
                Font = UiDraw.CreateMonoFont(8.75f, FontStyle.Regular)
            };

            _logDrawer.Controls.AddRange(new Control[]
            {
                _lblLogTitle, _progressBar, _lblProgressStatus, _btnClearLog, _btnHideLog, _txtLog
            });

            _footerBar = new Panel
            {
                Size = new Size(724, 54),
                Dock = DockStyle.Bottom,
                Tag = "surface",
                BackColor = _palette.Surface
            };
            _footerBar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (var pen = new Pen(_palette.Hairline, 1f))
                {
                    pe.Graphics.DrawLine(pen, 0, 0, _footerBar.Width, 0);
                }
            };
            _footerBar.SizeChanged += delegate { LayoutFooterButtons(); };

            _btnToggleLog = new ModernButton
            {
                Text = "▴ 日志",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(16, 11),
                Size = new Size(76, 32)
            };
            _btnToggleLog.Click += delegate { SetLogDrawerVisible(!_logDrawer.Visible); };

            _lblFooterStatus = new Label
            {
                Text = "就绪",
                Tag = "muted",
                Location = new Point(100, 16),
                Size = new Size(260, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            _btnFooterSecondary = new ModernButton
            {
                Text = "立即重新部署",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(372, 10),
                Size = new Size(134, 34)
            };
            _btnFooterSecondary.Click += OnFooterSecondaryClick;

            _btnFooterPrimary = new ModernButton
            {
                Text = "一键检查并更新",
                Variant = ModernButtonVariant.Primary,
                Location = new Point(516, 10),
                Size = new Size(192, 34)
            };
            _btnFooterPrimary.Click += OnFooterPrimaryClick;

            _footerBar.Controls.AddRange(new Control[]
            {
                _btnToggleLog, _lblFooterStatus, _btnFooterSecondary, _btnFooterPrimary
            });

            _toast = new ModernToast();

            _rightHost.Controls.Add(_pageViewport);
            _rightHost.Controls.Add(_logDrawer);
            _rightHost.Controls.Add(_footerBar);
            _rightHost.Controls.Add(_toast);
            _toast.BringToFront();
            _rightHost.SizeChanged += delegate
            {
                if (_toast != null && _toast.Visible) _toast.Reposition();
            };

            // Left sidebar (196px)
            _sidebar = new Panel
            {
                Size = new Size(196, 628),
                Dock = DockStyle.Left,
                Tag = "sidebar",
                BackColor = _palette.SidebarBg
            };
            _sidebar.SizeChanged += delegate
            {
                if (!_inShellLayout) LayoutSidebar(UiDraw.GetControlScale(this));
            };
            _sidebar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (var pen = new Pen(_palette.Hairline, 1f))
                {
                    pe.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
                }
            };

            _brandMarkPanel = new Panel
            {
                Location = new Point(16, 16),
                Size = new Size(30, 30),
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _brandMarkPanel.Paint += delegate(object s, PaintEventArgs pe)
            {
                UiDraw.PaintAppMark(pe.Graphics, _brandMarkPanel.ClientRectangle, _palette, Font);
            };

            _lblBrandTitle = new Label
            {
                Text = ProductIdentity.ManagerTitleZh,
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                Location = new Point(54, 15),
                Size = new Size(130, 20),
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };

            _lblBrandSub = new Label
            {
                Text = ProductIdentity.BrandSubtitleZh,
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Regular),
                Location = new Point(54, 35),
                Size = new Size(130, 19),
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };

            string brandTip = ProductIdentity.SuiteNameZh + " v" + ProductIdentity.SuiteVersion + " · 点击查看关于与开源许可";
            _toolTip.SetToolTip(_brandMarkPanel, brandTip);
            _toolTip.SetToolTip(_lblBrandTitle, brandTip);
            _toolTip.SetToolTip(_lblBrandSub, brandTip);
            EventHandler openAboutHandler = delegate { ShowAboutLicenseDialog(); };
            _brandMarkPanel.Click += openAboutHandler;
            _lblBrandTitle.Click += openAboutHandler;
            _lblBrandSub.Click += openAboutHandler;

            _sidebar.Controls.Add(_brandMarkPanel);
            _sidebar.Controls.Add(_lblBrandTitle);
            _sidebar.Controls.Add(_lblBrandSub);

            string[] topNavNames = new string[] { "总览与更新", "性能方案", "外观样式", "按键与应用", "快捷工具", "多端同步", "桌面助手" };
            ModernNavIcon[] topNavIcons = new ModernNavIcon[]
            {
                ModernNavIcon.Overview, ModernNavIcon.Perf, ModernNavIcon.Style,
                ModernNavIcon.Keys, ModernNavIcon.Tools, ModernNavIcon.Sync, ModernNavIcon.Assistant
            };
            int navY = 70;
            for (int i = 0; i < topNavNames.Length; i++)
            {
                int pageIdx = i;
                var nb = new ModernNavButton
                {
                    Text = topNavNames[i],
                    IconKind = topNavIcons[i],
                    Selected = (i == 0),
                    Location = new Point(10, navY),
                    Size = new Size(176, 36)
                };
                nb.Click += delegate { SelectPage(pageIdx); };
                _navButtons.Add(nb);
                _sidebar.Controls.Add(nb);
                navY += 40;
            }

            _navBottomDivider = new Panel
            {
                Location = new Point(12, 412),
                Size = new Size(172, 1),
                Tag = "hairline",
                BackColor = _palette.Hairline
            };
            _sidebar.Controls.Add(_navBottomDivider);

            var nbDiag = new ModernNavButton
            {
                Text = "维护与卸载",
                IconKind = ModernNavIcon.Diag,
                Selected = false,
                Location = new Point(10, 422),
                Size = new Size(176, 38)
            };
            nbDiag.Click += delegate { SelectPage(7); };
            _navButtons.Add(nbDiag);
            _sidebar.Controls.Add(nbDiag);

            _sidebarStatusCard = new ModernCard
            {
                CornerRadius = 8,
                Location = new Point(12, 472),
                Size = new Size(172, 74)
            };

            _dotEngine = new Panel
            {
                Location = new Point(12, 13),
                Size = new Size(9, 9),
                BackColor = Color.Transparent
            };
            _dotEngine.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                pe.Graphics.Clear(_palette.Surface);
                Color dotColor = _engineRunning ? _palette.StatusGreen : _palette.Muted;
                using (var br = new SolidBrush(dotColor))
                {
                    pe.Graphics.FillEllipse(br, 0.5f, 0.5f, _dotEngine.Width - 1.5f, _dotEngine.Height - 1.5f);
                }
            };

            _lblEngineState = new Label
            {
                Text = "小狼毫服务",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                Location = new Point(26, 9),
                Size = new Size(134, 18),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _lblEnginePriority = new Label
            {
                Text = "优先级：检测中...",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.1f),
                Location = new Point(12, 30),
                Size = new Size(148, 17),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _lblEngineProfile = new Label
            {
                Text = "方案：" + InstalledState.GetPerfProfileDisplayName(_state.PerfProfile),
                Tag = "accent",
                Font = new Font("Microsoft YaHei UI", 8.1f),
                Location = new Point(12, 49),
                Size = new Size(148, 17),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };

            _sidebarStatusCard.Controls.AddRange(new Control[]
            {
                _dotEngine, _lblEngineState, _lblEnginePriority, _lblEngineProfile
            });
            _sidebarStatusCard.Click += OnSidebarEngineStatusClick;
            _dotEngine.Click += OnSidebarEngineStatusClick;
            _lblEngineState.Click += OnSidebarEngineStatusClick;
            _lblEnginePriority.Click += OnSidebarEngineStatusClick;

            _engineStatusTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            _engineStatusTimer.Tick += delegate
            {
                if (!IsDisposed && Visible && WindowState != FormWindowState.Minimized)
                {
                    UpdateSidebarEngineStatusAsync();
                }
            };

            _lblThemeCaption = new Label
            {
                Text = "界面主题",
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.2f),
                Location = new Point(12, 558),
                Size = new Size(172, 18),
                BackColor = Color.Transparent
            };

            _segUiTheme = new ModernSegmented
            {
                Items = new string[] { "浅色", "深色", "自动" },
                Location = new Point(12, 578),
                Size = new Size(172, 30)
            };
            _suppressUiThemeEvent = true;
            string savedTheme = InstalledState.SanitizeUiThemeMode(_state.UiThemeMode);
            _segUiTheme.SelectedIndex = savedTheme == "light" ? 0 : (savedTheme == "dark" ? 1 : 2);
            _suppressUiThemeEvent = false;
            _segUiTheme.SelectedIndexChanged += delegate
            {
                if (_suppressUiThemeEvent) return;
                string m = _segUiTheme.SelectedIndex == 0 ? "light" : (_segUiTheme.SelectedIndex == 1 ? "dark" : "auto");
                _state.UiThemeMode = m;
                try { SaveStateSafe(); } catch { }
                SystemIntegration.SignalNamedEvent(SystemIntegration.CompanionReloadEventName);
                ApplyThemePalette(ThemePalette.Resolve(m));
            };

            _sidebar.Controls.Add(_sidebarStatusCard);
            _sidebar.Controls.Add(_lblThemeCaption);
            _sidebar.Controls.Add(_segUiTheme);

            Controls.Add(_rightHost);
            Controls.Add(_sidebar);
        }

        private void ApplyThemePalette(ThemePalette pal)
        {
            _palette = pal ?? ThemePalette.Light;
            _toolTip.ApplyTheme(_palette);
            UiDraw.ApplyThemeTree(this, _palette);
            if (_sidebar != null) _sidebar.Invalidate();
            if (_brandMarkPanel != null) _brandMarkPanel.Invalidate();
            if (_dotEngine != null) _dotEngine.Invalidate();
            if (_footerBar != null) _footerBar.Invalidate();
            if (_logDrawer != null) _logDrawer.Invalidate();
            if (_candidatePreview != null)
            {
                _candidatePreview.PreviewDarkBackdrop = _palette.IsDark;
            }
            if (_appChips != null)
            {
                for (int i = 0; i < _appChips.Count; i++)
                {
                    if (_appChips[i] != null) _appChips[i].ApplyTheme(_palette);
                }
            }
            UpdateDiskHintTheme();
            UpdateCloudTargetRowColors();
            UpdateWebDavPreviewAndSummary();
            if (_pnlPhraseConflictBanner != null)
            {
                _pnlPhraseConflictBanner.BackColor = _palette.DangerSoft;
                _pnlPhraseConflictBanner.Invalidate();
            }
            if (_lblPhraseConflictBanner != null) _lblPhraseConflictBanner.ForeColor = _palette.Danger;
            if (_lblPhraseAddConflict != null) _lblPhraseAddConflict.ForeColor = _palette.Danger;
            if (_pnlPetSyncSwatch != null) _pnlPetSyncSwatch.Invalidate();
            if (_pnlPetGestureStrip != null) _pnlPetGestureStrip.Invalidate();
            RefreshFooterDirtyState();
        }

        public void SetUiThemeModeForPreview(string mode)
        {
            string safe = InstalledState.SanitizeUiThemeMode(mode);
            _suppressUiThemeEvent = true;
            try
            {
                if (_segUiTheme != null)
                {
                    _segUiTheme.SelectedIndex = safe == "light" ? 0 : (safe == "dark" ? 1 : 2);
                }
            }
            finally
            {
                _suppressUiThemeEvent = false;
            }
            ApplyThemePalette(ThemePalette.Resolve(safe));
        }

        public void SetSyncModeForPreview(string mode)
        {
            EnsurePageBuilt(5);
            if (_segSyncMode == null) return;
            int idx = mode == "folder" ? 1 : (mode == "webdav" ? 2 : 0);
            _segSyncMode.SelectedIndex = idx;
            UpdateSyncModeUi();
        }

        public void SetCompanionPreviewForAudit(string mode, string skin)
        {
            EnsurePageBuilt(6);
            if (_state == null) return;
            _state.CompanionMode = InstalledState.SanitizeCompanionMode(mode);
            _state.PetSkin = InstalledState.SanitizePetSkin(skin);
            SyncCompanionControlsFromState();
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null) _companionCards[i].SetStaticForAudit();
                }
            }
        }

        public void SetCompanionSyncForAudit(string themePreset, bool syncOn)
        {
            EnsurePageBuilt(6);
            if (_state == null) return;
            _state.ThemePreset = InstalledState.SanitizeThemePreset(themePreset);
            _state.PetSyncSkinColor = syncOn;
            SyncCompanionControlsFromState();
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null) _companionCards[i].SetStaticForAudit();
                }
            }
        }

        private void StartBackgroundPrewarm()
        {
            string snapPreset = _state != null ? _state.ThemePreset : "apple_sequoia";
            bool snapSync = _state == null || _state.PetSyncSkinColor;
            string snapSkin = _state != null ? _state.PetSkin : "3a";
            var bgThread = new Thread(delegate()
            {
                try
                {
                    _prefetchedCloudTargets = CloudSyncDetector.DetectCloudTargets();
                }
                catch { }
                try
                {
                    PetSpriteBank.GetFrames("3a", snapPreset, snapSync);
                    PetSpriteBank.GetFrames("3b", snapPreset, snapSync);
                    int fest = PetFestivalCalendar.ResolveTodayFestival();
                    if (fest >= 0)
                    {
                        PetSpriteBank.GetFestivalFrame(snapSkin, fest, snapPreset, snapSync);
                    }
                }
                catch { }
                _petSpritesPrewarmed = true;
            });
            bgThread.IsBackground = true;
            bgThread.Priority = ThreadPriority.BelowNormal;
            bgThread.Start();

            if (_idlePrewarmTimer != null) return;
            _prewarmNextPage = 1;
            _idlePrewarmTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _idlePrewarmTimer.Tick += delegate
            {
                if (IsDisposed || !IsHandleCreated)
                {
                    if (_idlePrewarmTimer != null) { _idlePrewarmTimer.Stop(); _idlePrewarmTimer.Dispose(); _idlePrewarmTimer = null; }
                    return;
                }
                if (!Visible || WindowState == FormWindowState.Minimized || Thread.VolatileRead(ref _busyFlag) != 0)
                {
                    return;
                }
                _idlePrewarmTimer.Interval = 35;

                int pick = -1;
                for (int i = _prewarmNextPage; i < _pages.Count; i++)
                {
                    if (!_pageBuilt[i])
                    {
                        if (i == 5 && _prefetchedCloudTargets == null) continue;
                        if (i == 6 && !_petSpritesPrewarmed) continue;
                        pick = i;
                        break;
                    }
                }
                if (pick < 0)
                {
                    for (int i = 1; i < _pages.Count; i++)
                    {
                        if (!_pageBuilt[i])
                        {
                            if (i == 5 && _prefetchedCloudTargets == null) continue;
                            if (i == 6 && !_petSpritesPrewarmed) continue;
                            pick = i;
                            break;
                        }
                    }
                }
                if (pick < 0)
                {
                    bool anyLeft = false;
                    for (int i = 1; i < _pages.Count; i++)
                    {
                        if (!_pageBuilt[i]) { anyLeft = true; break; }
                    }
                    if (!anyLeft)
                    {
                        _idlePrewarmTimer.Stop();
                        _idlePrewarmTimer.Dispose();
                        _idlePrewarmTimer = null;
                    }
                    return;
                }

                try
                {
                    EnsurePageBuilt(pick);
                }
                catch { }
                _prewarmNextPage = pick + 1;
            };
            _idlePrewarmTimer.Start();
        }

        public void SelectPage(int index)
        {
            if (index < 0 || index >= _pages.Count) return;
            bool freeze = (_pageViewport != null && _pageViewport.IsHandleCreated && Visible);
            if (freeze)
            {
                SendMessage(_pageViewport.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            }
            try
            {
                EnsurePageBuilt(index);
                if (index == 4 && _pageBuilt[4] && !_phrasesDirty)
                {
                    ReloadCustomPhrasesFromDiskIfChanged();
                }
                if (index == 6 && _pageBuilt[6])
                {
                    if (ReloadCompanionRuntimeFromDiskIfChanged())
                    {
                        SyncCompanionControlsFromState();
                    }
                }
                _activePageIndex = index;
                for (int i = 0; i < _navButtons.Count; i++)
                {
                    _navButtons[i].Selected = (i == index);
                }
                for (int i = 0; i < _pages.Count; i++)
                {
                    _pages[i].Visible = (i == index);
                }
                _pageViewport.AutoScrollPosition = new Point(0, 0);
                UpdateFooterForPage(index);
                LayoutActivePage();
            }
            finally
            {
                if (freeze && _pageViewport != null && _pageViewport.IsHandleCreated)
                {
                    SendMessage(_pageViewport.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                    RedrawWindow(_pageViewport.Handle, IntPtr.Zero, IntPtr.Zero, RDW_ALL_FOR_SWITCH);
                }
            }
        }

        public void SetAdvPerfExpandedForPreview(bool expanded)
        {
            EnsurePageBuilt(1);
            _advPerfExpanded = expanded;
            if (_btnTogglePerfAdv != null)
            {
                _btnTogglePerfAdv.Text = expanded ? "收起高级微调 ▴" : "展开高级微调 ▾";
            }
            if (_lblPerfAdvCollapsed != null) _lblPerfAdvCollapsed.Visible = !expanded;
            if (_pnlPerfAdvBody != null) _pnlPerfAdvBody.Visible = expanded;
            if (_activePageIndex == 1) LayoutActivePage();
        }

        public void SetSampleCustomAppsForPreview(string[] apps)
        {
            EnsurePageBuilt(3);
            _pendingCustomApps.Clear();
            if (apps != null)
            {
                for (int i = 0; i < apps.Length; i++)
                {
                    string exe = InstalledState.SanitizeExeName(apps[i]);
                    if (!string.IsNullOrEmpty(exe) && !_pendingCustomApps.Contains(exe))
                    {
                        _pendingCustomApps.Add(exe);
                    }
                }
            }
            RebuildCustomAppChips();
            if (_activePageIndex == 3) LayoutActivePage();
        }

        private void UpdateFooterForPage(int index)
        {
            if (_btnFooterPrimary == null || _btnFooterSecondary == null) return;
            bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
            if (index == 0)
            {
                _btnFooterPrimary.Text = "检查词库与模型更新";
                _btnFooterSecondary.Text = "立即重新部署";
                _btnFooterSecondary.Visible = true;
                _btnFooterSecondary.Enabled = notBusy;
            }
            else if (index >= 1 && index <= 4)
            {
                _btnFooterPrimary.Text = "应用更改并部署";
                _btnFooterSecondary.Text = "撤销更改";
                _btnFooterSecondary.Visible = true;
                _btnFooterSecondary.Enabled = notBusy && _hasUnsavedConfig;
            }
            else if (index == 5)
            {
                string mode = GetSelectedSyncMode();
                _btnFooterPrimary.Text = (mode == "local") ? "保存并切回纯本地模式" : "保存配置并立即同步";
                _btnFooterSecondary.Text = "仅保存配置";
                _btnFooterSecondary.Visible = true;
                _btnFooterSecondary.Enabled = notBusy;
            }
            else if (index == 6)
            {
                string hk = HotkeyHelper.FormatDisplay(_state != null ? _state.HotkeyCompanionPopover : "Control+Alt+r");
                _btnFooterPrimary.Text = (hk == "未设置") ? "打开快捷面板" : ("打开快捷面板 (" + hk + ")");
                _btnFooterSecondary.Visible = false;
                _btnFooterSecondary.Enabled = false;
            }
            else
            {
                _btnFooterPrimary.Text = "重启小狼毫服务";
                _btnFooterSecondary.Text = "修复输入法注册与权限";
                _btnFooterSecondary.Visible = true;
                _btnFooterSecondary.Enabled = notBusy;
            }
            RefreshFooterDirtyState();
            LayoutFooterButtons();
        }

        private void MarkConfigDirty()
        {
            if (_suppressConfigEvents) return;
            if (!_hasUnsavedConfig)
            {
                _hasUnsavedConfig = true;
            }
            RefreshFooterDirtyState();
        }

        private void ClearConfigDirty()
        {
            _hasUnsavedConfig = false;
            RefreshFooterDirtyState();
        }

        private void RefreshFooterDirtyState()
        {
            bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
            if (_activePageIndex >= 1 && _activePageIndex <= 4 && _btnFooterSecondary != null)
            {
                _btnFooterSecondary.Enabled = notBusy && _hasUnsavedConfig;
            }
            if (_lblFooterStatus == null) return;
            if (!notBusy) return;
            if (_hasUnsavedConfig)
            {
                if (_activePageIndex >= 1 && _activePageIndex <= 4)
                {
                    _lblFooterStatus.Tag = "accent";
                    _lblFooterStatus.ForeColor = _palette.AccentInk;
                    _lblFooterStatus.Text = "● 有未应用的更改（点击右侧应用部署）";
                }
                else
                {
                    _lblFooterStatus.Tag = "accent";
                    _lblFooterStatus.ForeColor = _palette.AccentInk;
                    _lblFooterStatus.Text = "提醒：配置页有未部署的更改";
                }
            }
            else if (_hasConfigDrift)
            {
                _lblFooterStatus.Tag = "accent";
                _lblFooterStatus.ForeColor = _palette.AccentInk;
                if (_activePageIndex == 0)
                {
                    _lblFooterStatus.Text = "● 检测到新版配置尚未同步到输入法（点右侧「立即重新部署」生效）";
                }
                else if (_activePageIndex >= 1 && _activePageIndex <= 4)
                {
                    _lblFooterStatus.Text = "● 检测到新版配置尚未同步到输入法（点右侧「应用更改并部署」生效）";
                }
                else
                {
                    _lblFooterStatus.Text = "● 检测到新版配置尚未同步，请到总览页点击「立即重新部署」";
                }
                _toolTip.SetToolTip(
                    _lblFooterStatus,
                    string.IsNullOrEmpty(_configDriftReason)
                        ? _lblFooterStatus.Text
                        : (_lblFooterStatus.Text + "\r\n原因：" + _configDriftReason));
                return;
            }
            else
            {
                _lblFooterStatus.Tag = "muted";
                _lblFooterStatus.ForeColor = _palette.Muted;
                if (_activePageIndex >= 1 && _activePageIndex <= 4) _lblFooterStatus.Text = "配置已生效 · 就绪";
                else if (_activePageIndex == 6) _lblFooterStatus.Text = "桌面助手配置即时生效，无需重新部署输入法";
                else _lblFooterStatus.Text = "就绪";
            }
            _toolTip.SetToolTip(_lblFooterStatus, _lblFooterStatus.Text);
        }

        private void RevertUnsavedChanges()
        {
            if (!_hasUnsavedConfig) return;
            _suppressConfigEvents = true;
            try
            {
                if (_pageBuilt[1]) LoadPerfControlsFromState();
                if (_pageBuilt[2]) { LoadStyleControlsFromState(); SyncCandidatePreviewFromControls(); }
                if (_pageBuilt[3]) { LoadKeysControlsFromState(); SyncShiftTipPreviewFromControls(); }
                if (_pageBuilt[4])
                {
                    _phrasesDirty = false;
                    ReloadCustomPhrasesFromDisk();
                    LoadToolsControlsFromState();
                    UpdateToolsKernelNotice();
                }
            }
            finally
            {
                _suppressConfigEvents = false;
            }
            ClearConfigDirty();
            LayoutActivePage();
            ShowToast("已撤销未保存的更改，恢复当前生效配置", false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DPICHANGED && !_inDpiChange && IsHandleCreated)
            {
                _inDpiChange = true;
                try
                {
                    NATIVE_RECT suggested = (NATIVE_RECT)Marshal.PtrToStructure(m.LParam, typeof(NATIVE_RECT));
                    Rectangle rawRect = Rectangle.FromLTRB(suggested.Left, suggested.Top, suggested.Right, suggested.Bottom);
                    Rectangle work = Screen.FromRectangle(rawRect).WorkingArea;
                    int nw = Math.Min(Math.Max(320, rawRect.Width), Math.Max(320, work.Width - 16));
                    int nh = Math.Min(Math.Max(260, rawRect.Height), Math.Max(260, work.Height - 16));
                    int nx = Math.Max(work.Left, Math.Min(rawRect.Left, work.Right - nw));
                    int ny = Math.Max(work.Top, Math.Min(rawRect.Top, work.Bottom - nh));
                    SetWindowPos(Handle, IntPtr.Zero, nx, ny, nw, nh, SWP_NOZORDER | SWP_NOACTIVATE);

                    if (_cachedSwatchFont != null) { try { _cachedSwatchFont.Dispose(); } catch { } _cachedSwatchFont = null; _cachedSwatchFontPt = -1f; }
                    if (_cachedUpdatePillFont != null) { try { _cachedUpdatePillFont.Dispose(); } catch { } _cachedUpdatePillFont = null; _cachedUpdatePillPt = -1f; }
                    UiDraw.ResetDpiScaleTree(this);
                    UiDraw.ClampFormToWorkingArea(this, 820, 540);
                    LayoutShell();
                    LayoutActivePage();
                    if (_toast != null && _toast.Visible) _toast.Reposition();
                    Invalidate(true);
                }
                catch { }
                finally
                {
                    _inDpiChange = false;
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        public void ApplyAuditDpiScaleForTest(float scale, int clientW, int clientH)
        {
            if (scale < 0.99f) scale = 1f;
            _auditFontScale = scale;
            var origFonts = new Dictionary<Control, Font>();
            CollectOriginalFonts(this, origFonts);

            var scaledFontMap = new Dictionary<Font, Font>();
            foreach (KeyValuePair<Control, Font> kv in origFonts)
            {
                Font f = kv.Value;
                if (f != null && !scaledFontMap.ContainsKey(f))
                {
                    scaledFontMap[f] = new Font(f.FontFamily, f.Size * scale, f.Style, f.Unit);
                }
            }

            SuspendLayout();
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
            foreach (KeyValuePair<Control, Font> kv in origFonts)
            {
                Font nf;
                if (scaledFontMap.TryGetValue(kv.Value, out nf))
                {
                    kv.Key.Font = nf;
                }
            }
            ClientSize = new Size(clientW, clientH);
            ResumeLayout(true);

            if (_cachedSwatchFont != null) { try { _cachedSwatchFont.Dispose(); } catch { } _cachedSwatchFont = null; _cachedSwatchFontPt = -1f; }
            if (_cachedUpdatePillFont != null) { try { _cachedUpdatePillFont.Dispose(); } catch { } _cachedUpdatePillFont = null; _cachedUpdatePillPt = -1f; }
            UiDraw.ResetDpiScaleTree(this);
            LayoutShell();
            LayoutActivePage();
            if (_toast != null && _toast.Visible) _toast.Reposition();
            Invalidate(true);
        }

        private static void CollectOriginalFonts(Control ctrl, Dictionary<Control, Font> map)
        {
            if (ctrl == null || ctrl.IsDisposed) return;
            if (ctrl.Parent == null || !object.ReferenceEquals(ctrl.Font, ctrl.Parent.Font))
            {
                map[ctrl] = ctrl.Font;
            }
            foreach (Control child in ctrl.Controls)
            {
                CollectOriginalFonts(child, map);
            }
        }

        private static void ScaleExplicitFontsInTree(Control root, float scale)
        {
            if (root == null || root.IsDisposed || scale <= 1.01f) return;
            var origFonts = new Dictionary<Control, Font>();
            foreach (Control child in root.Controls)
            {
                CollectOriginalFonts(child, origFonts);
            }
            var scaledFontMap = new Dictionary<Font, Font>();
            foreach (KeyValuePair<Control, Font> kv in origFonts)
            {
                Font f = kv.Value;
                if (f != null && !scaledFontMap.ContainsKey(f))
                {
                    scaledFontMap[f] = new Font(f.FontFamily, f.Size * scale, f.Style, f.Unit);
                }
            }
            foreach (KeyValuePair<Control, Font> kv in origFonts)
            {
                Font nf;
                if (scaledFontMap.TryGetValue(kv.Value, out nf))
                {
                    kv.Key.Font = nf;
                }
            }
        }

        private void LayoutShell()
        {
            if (_inShellLayout || _sidebar == null || _footerBar == null || _logDrawer == null) return;
            _inShellLayout = true;
            try
            {
                float s = UiDraw.GetControlScale(this);
                int sideW = (int)Math.Round(196f * s);
                int footH = (int)Math.Round(54f * s);
                int logH = (int)Math.Round(148f * s);

                if (_sidebar.Width != sideW) _sidebar.Width = sideW;
                if (_footerBar.Height != footH) _footerBar.Height = footH;
                if (_logDrawer.Height != logH) _logDrawer.Height = logH;

                int dw = _logDrawer.ClientSize.Width;
                int dh = _logDrawer.ClientSize.Height;
                int dPadX = (int)Math.Round(16f * s);
                int dBtnH = Math.Max((int)Math.Round(24f * s), UiDraw.MeasureLineHeight(_btnHideLog, _btnHideLog != null ? _btnHideLog.Font : Font, 22) + (int)Math.Round(6f * s));
                int dBarY = (int)Math.Round(5f * s);
                int dBarH = Math.Max(dBtnH, (int)Math.Round(26f * s));
                int dGap = (int)Math.Round(6f * s);

                if (_btnHideLog != null)
                {
                    int hw = Math.Max((int)Math.Round(52f * s), UiDraw.MeasureTextForControl(_btnHideLog, _btnHideLog.Text ?? "", _btnHideLog.Font, new Size(200, dBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(18f * s));
                    _btnHideLog.Bounds = new Rectangle(dw - dPadX - hw, dBarY + (dBarH - dBtnH) / 2, hw, dBtnH);
                }
                if (_btnClearLog != null)
                {
                    int cw = Math.Max((int)Math.Round(52f * s), UiDraw.MeasureTextForControl(_btnClearLog, _btnClearLog.Text ?? "", _btnClearLog.Font, new Size(200, dBtnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(18f * s));
                    int rx = (_btnHideLog != null ? _btnHideLog.Left : (dw - dPadX)) - dGap;
                    _btnClearLog.Bounds = new Rectangle(rx - cw, dBarY + (dBarH - dBtnH) / 2, cw, dBtnH);
                }
                int rightLim = (_btnClearLog != null ? _btnClearLog.Left : (dw - dPadX)) - dGap;
                if (_lblLogTitle != null)
                {
                    int tw = UiDraw.MeasureTextForControl(_lblLogTitle, _lblLogTitle.Text ?? "", _lblLogTitle.Font, new Size(300, dBarH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(6f * s);
                    int th = UiDraw.MeasureLineHeight(_lblLogTitle, _lblLogTitle.Font, (int)Math.Round(20f * s));
                    _lblLogTitle.Bounds = new Rectangle(dPadX, dBarY + (dBarH - th) / 2, tw, th);
                }
                if (_lblProgressStatus != null)
                {
                    int sw = Math.Min((int)Math.Round(176f * s), Math.Max(60, (rightLim - dPadX) / 3));
                    int sh = UiDraw.MeasureLineHeight(_lblProgressStatus, _lblProgressStatus.Font, (int)Math.Round(20f * s));
                    _lblProgressStatus.Bounds = new Rectangle(Math.Max(dPadX, rightLim - sw), dBarY + (dBarH - sh) / 2, sw, sh);
                }
                if (_progressBar != null)
                {
                    int pbL = (_lblLogTitle != null ? _lblLogTitle.Right : dPadX) + (int)Math.Round(10f * s);
                    int pbR = (_lblProgressStatus != null ? _lblProgressStatus.Left : rightLim) - (int)Math.Round(10f * s);
                    int pbH = Math.Max(6, (int)Math.Round(8f * s));
                    _progressBar.Bounds = new Rectangle(pbL, dBarY + (dBarH - pbH) / 2, Math.Max(40, pbR - pbL), pbH);
                }
                if (_txtLog != null)
                {
                    int txtY = dBarY + dBarH + (int)Math.Round(6f * s);
                    _txtLog.Bounds = new Rectangle(dPadX, txtY, Math.Max(80, dw - dPadX * 2), Math.Max(30, dh - txtY - (int)Math.Round(10f * s)));
                }

                LayoutSidebar(s);
                LayoutFooterButtons();
            }
            finally
            {
                _inShellLayout = false;
            }
        }

        private void LayoutSidebar(float s)
        {
            if (_sidebar == null || _navButtons.Count < 8) return;
            int sideW = _sidebar.ClientSize.Width;
            int sideH = _sidebar.ClientSize.Height;
            if (sideW <= 20 || sideH <= 40) return;

            int brandX = (int)Math.Round(16f * s);
            int brandY = (int)Math.Round(16f * s);
            int markSz = (int)Math.Round(30f * s);
            if (_brandMarkPanel != null)
            {
                _brandMarkPanel.Bounds = new Rectangle(brandX, brandY, markSz, markSz);
            }
            int txtX = brandX + markSz + (int)Math.Round(8f * s);
            int txtW = Math.Max(40, sideW - txtX - (int)Math.Round(8f * s));
            int brandBottom = brandY + markSz;
            if (_lblBrandTitle != null)
            {
                int btH = UiDraw.MeasureLineHeight(_lblBrandTitle, _lblBrandTitle.Font, (int)Math.Round(20f * s));
                _lblBrandTitle.Bounds = new Rectangle(txtX, brandY - (int)Math.Round(1f * s), txtW, btH);
                brandBottom = Math.Max(brandBottom, _lblBrandTitle.Bottom);
            }
            if (_lblBrandSub != null && _lblBrandTitle != null)
            {
                int bsH = UiDraw.MeasureLineHeight(_lblBrandSub, _lblBrandSub.Font, (int)Math.Round(17f * s));
                _lblBrandSub.Bounds = new Rectangle(txtX, _lblBrandTitle.Bottom, txtW, bsH);
                brandBottom = Math.Max(brandBottom, _lblBrandSub.Bottom);
            }

            int padSide = (int)Math.Round(12f * s);
            int navPadX = (int)Math.Round(10f * s);
            int innerSideW = Math.Max(60, sideW - padSide * 2);
            int navW = Math.Max(60, sideW - navPadX * 2);

            int bottomPad = (int)Math.Round(12f * s);
            int segH = Math.Max((int)Math.Round(30f * s), UiDraw.MeasureLineHeight(_segUiTheme, _segUiTheme != null ? _segUiTheme.Font : Font, 24) + (int)Math.Round(8f * s));
            int themeCapH = _lblThemeCaption != null ? UiDraw.MeasureLineHeight(_lblThemeCaption, _lblThemeCaption.Font, (int)Math.Round(18f * s)) : (int)Math.Round(18f * s);
            int segTop = sideH - bottomPad - segH;
            int themeCapTop = segTop - (int)Math.Round(2f * s) - themeCapH;
            if (_segUiTheme != null) _segUiTheme.Bounds = new Rectangle(padSide, segTop, innerSideW, segH);
            if (_lblThemeCaption != null) _lblThemeCaption.Bounds = new Rectangle(padSide, themeCapTop, innerSideW, themeCapH);

            int stPadX = (int)Math.Round(12f * s);
            int stPadY = (int)Math.Round(8f * s);
            int stDotSz = Math.Max(7, (int)Math.Round(9f * s));
            int stH1 = _lblEngineState != null ? UiDraw.MeasureLineHeight(_lblEngineState, _lblEngineState.Font, (int)Math.Round(18f * s)) : (int)Math.Round(18f * s);
            int stH2 = _lblEnginePriority != null ? UiDraw.MeasureLineHeight(_lblEnginePriority, _lblEnginePriority.Font, (int)Math.Round(17f * s)) : (int)Math.Round(17f * s);
            int stH3 = _lblEngineProfile != null ? UiDraw.MeasureLineHeight(_lblEngineProfile, _lblEngineProfile.Font, (int)Math.Round(17f * s)) : (int)Math.Round(17f * s);
            int stGap = (int)Math.Round(2f * s);
            int stCardH = stPadY + stH1 + stGap + stH2 + stGap + stH3 + stPadY;

            int topNavStart = Math.Max((int)Math.Round(68f * s), brandBottom + (int)Math.Round(12f * s));
            int navLineH = UiDraw.MeasureLineHeight(_navButtons[0], _navButtons[0].Font, 16);

            // Tier 1: Standard comfortable layout with status card
            int stdNavH = Math.Max((int)Math.Round(36f * s), navLineH + (int)Math.Round(12f * s));
            int stdNavGap = (int)Math.Round(4f * s);
            int stdDiagH = Math.Max((int)Math.Round(38f * s), navLineH + (int)Math.Round(12f * s));
            int stdCardTop = themeCapTop - (int)Math.Round(12f * s) - stCardH;
            int stdDiagTop = stdCardTop - (int)Math.Round(12f * s) - stdDiagH;
            int stdDivTop = stdDiagTop - (int)Math.Round(10f * s);
            int stdTopBottom = topNavStart + 7 * stdNavH + 6 * stdNavGap;

            // Tier 2: Compact layout keeping status card
            int cmpNavH = Math.Max((int)Math.Round(28f * s), navLineH + (int)Math.Round(7f * s));
            int cmpNavGap = Math.Max(2, (int)Math.Round(2f * s));
            int cmpDiagH = cmpNavH;
            int cmpCardTop = themeCapTop - (int)Math.Round(8f * s) - stCardH;
            int cmpDiagTop = cmpCardTop - (int)Math.Round(8f * s) - cmpDiagH;
            int cmpDivTop = cmpDiagTop - (int)Math.Round(6f * s);
            int cmpTopBottom = topNavStart + 7 * cmpNavH + 6 * cmpNavGap;

            bool showStatusCard;
            int navH, navGap, diagH, diagTop, divTop, cardTop = 0;

            if (stdTopBottom + (int)Math.Round(10f * s) <= stdDivTop)
            {
                showStatusCard = true;
                navH = stdNavH;
                navGap = stdNavGap;
                diagH = stdDiagH;
                cardTop = stdCardTop;
                diagTop = stdDiagTop;
                divTop = stdDivTop;
            }
            else if (cmpTopBottom + (int)Math.Round(6f * s) <= cmpDivTop)
            {
                showStatusCard = true;
                navH = cmpNavH;
                navGap = cmpNavGap;
                diagH = cmpDiagH;
                cardTop = cmpCardTop;
                diagTop = cmpDiagTop;
                divTop = cmpDivTop;
            }
            else
            {
                // Tier 3: Ultra-short viewport (e.g. 1080p @ 175%) - hide status card to preserve all 8 nav buttons & theme toggle cleanly
                showStatusCard = false;
                int avail = Math.Max(120, themeCapTop - (int)Math.Round(10f * s) - topNavStart);
                int minDivPad = Math.Max(6, (int)Math.Round(10f * s));
                navGap = Math.Max(2, (int)Math.Round(3f * s));
                int maxNavH = (avail - minDivPad - 6 * navGap) / 8;
                navH = Math.Min(stdNavH, Math.Max(Math.Max(22, navLineH + 4), maxNavH));
                if (topNavStart + 8 * navH + 6 * navGap + minDivPad > themeCapTop - (int)Math.Round(8f * s))
                {
                    navGap = 1;
                    int tightH = (avail - minDivPad - 6 * navGap) / 8;
                    navH = Math.Max(20, tightH);
                }
                diagH = navH;
                diagTop = themeCapTop - (int)Math.Round(8f * s) - diagH;
                divTop = diagTop - Math.Max(4, (int)Math.Round(6f * s));
            }

            int ny = topNavStart;
            for (int i = 0; i < 7; i++)
            {
                _navButtons[i].Bounds = new Rectangle(navPadX, ny, navW, navH);
                ny += navH + navGap;
            }
            if (_navBottomDivider != null)
            {
                _navBottomDivider.Bounds = new Rectangle(padSide, divTop, innerSideW, 1);
            }
            _navButtons[7].Bounds = new Rectangle(navPadX, diagTop, navW, diagH);

            if (_sidebarStatusCard != null)
            {
                _sidebarStatusCard.Visible = showStatusCard;
                if (showStatusCard)
                {
                    _sidebarStatusCard.Bounds = new Rectangle(padSide, cardTop, innerSideW, stCardH);
                    int stInnerW = Math.Max(40, innerSideW - stPadX * 2);
                    if (_dotEngine != null)
                    {
                        _dotEngine.Bounds = new Rectangle(stPadX, stPadY + Math.Max(0, (stH1 - stDotSz) / 2), stDotSz, stDotSz);
                    }
                    int stateX = stPadX + stDotSz + (int)Math.Round(6f * s);
                    if (_lblEngineState != null)
                    {
                        _lblEngineState.Bounds = new Rectangle(stateX, stPadY, Math.Max(20, innerSideW - stateX - stPadX), stH1);
                    }
                    if (_lblEnginePriority != null)
                    {
                        _lblEnginePriority.Bounds = new Rectangle(stPadX, stPadY + stH1 + stGap, stInnerW, stH2);
                    }
                    if (_lblEngineProfile != null)
                    {
                        _lblEngineProfile.Bounds = new Rectangle(stPadX, stPadY + stH1 + stGap + stH2 + stGap, stInnerW, stH3);
                    }
                }
            }
        }

        private void LayoutFooterButtons()
        {
            if (_footerBar == null || _btnFooterPrimary == null || _btnFooterSecondary == null || _btnToggleLog == null || _lblFooterStatus == null) return;
            float s = UiDraw.GetControlScale(this);
            int padX = (int)Math.Round(16f * s);
            int gap = (int)Math.Round(10f * s);
            int fH = _footerBar.ClientSize.Height;
            int fW = _footerBar.ClientSize.Width;

            int btnH = Math.Max((int)Math.Round(34f * s), UiDraw.MeasureLineHeight(_btnFooterPrimary, _btnFooterPrimary.Font, 28) + (int)Math.Round(10f * s));
            btnH = Math.Min(Math.Max(26, fH - (int)Math.Round(10f * s)), btnH);
            int logH = Math.Max((int)Math.Round(32f * s), Math.Min(btnH, (int)Math.Round(32f * s)));
            int stH = UiDraw.MeasureLineHeight(_lblFooterStatus, _lblFooterStatus.Font, (int)Math.Round(22f * s));
            int btnY = (fH - btnH) / 2;

            int logNeedW = UiDraw.MeasureTextForControl(_btnToggleLog, _btnToggleLog.Text ?? "", _btnToggleLog.Font, new Size(260, logH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(20f * s);
            int logW = Math.Max((int)Math.Round(76f * s), logNeedW);

            using (var pBold = new Font(_btnFooterPrimary.Font, FontStyle.Bold))
            {
                int pNeedW = UiDraw.MeasureTextForControl(_btnFooterPrimary, _btnFooterPrimary.Text ?? "", pBold, new Size(500, btnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(28f * s);
                int wPrimary = Math.Max((_activePageIndex == 6) ? (int)Math.Round(216f * s) : (int)Math.Round(190f * s), pNeedW);
                int wSecondary = 0;
                if (_btnFooterSecondary.Visible)
                {
                    int sNeedW = UiDraw.MeasureTextForControl(_btnFooterSecondary, _btnFooterSecondary.Text ?? "", _btnFooterSecondary.Font, new Size(500, btnH), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(24f * s);
                    wSecondary = Math.Max((int)Math.Round(160f * s), sNeedW);
                }

                int minStatusW = (int)Math.Round(72f * s);
                int availForBtns = fW - padX * 2 - logW - gap * (_btnFooterSecondary.Visible ? 3 : 2) - minStatusW;
                if (availForBtns > 120 && wPrimary + wSecondary > availForBtns)
                {
                    if (_btnFooterSecondary.Visible)
                    {
                        float ratio = (float)availForBtns / (wPrimary + wSecondary);
                        wPrimary = Math.Max(100, (int)Math.Floor(wPrimary * ratio));
                        wSecondary = Math.Max(80, availForBtns - wPrimary);
                    }
                    else
                    {
                        wPrimary = Math.Max(120, availForBtns);
                    }
                }

                _btnFooterPrimary.Bounds = new Rectangle(fW - padX - wPrimary, btnY, wPrimary, btnH);
                int rightEdge = _btnFooterPrimary.Left;
                if (_btnFooterSecondary.Visible)
                {
                    _btnFooterSecondary.Bounds = new Rectangle(_btnFooterPrimary.Left - gap - wSecondary, btnY, wSecondary, btnH);
                    rightEdge = _btnFooterSecondary.Left;
                }

                _btnToggleLog.Bounds = new Rectangle(padX, (fH - logH) / 2, logW, logH);
                int stLeft = _btnToggleLog.Right + gap;
                int stW = Math.Max(40, rightEdge - gap - stLeft);
                _lblFooterStatus.Bounds = new Rectangle(stLeft, (fH - stH) / 2, stW, stH);
            }
        }

        private void SetLogDrawerVisible(bool visible)
        {
            if (_logDrawer == null || _btnToggleLog == null) return;
            _logDrawer.Visible = visible;
            _btnToggleLog.Text = visible ? "▾ 收起日志" : "▴ 日志";
            if (_toast != null && _toast.Visible) _toast.Reposition();
            LayoutActivePage();
        }

        private void ShowToast(string message, bool isError)
        {
            if (_toast == null) return;
            _toast.ApplyTheme(_palette);
            _toast.ShowToast(message, isError, isError ? 3600 : 2600);
            _toast.BringToFront();
        }

        private void SetFooterStatus(string text)
        {
            if (_lblFooterStatus != null)
            {
                _lblFooterStatus.Text = text ?? "";
                _toolTip.SetToolTip(_lblFooterStatus, _lblFooterStatus.Text);
            }
        }

        private void OnFooterPrimaryClick(object sender, EventArgs e)
        {
            if (_activePageIndex == 0) OnCheckAndUpdateClick(sender, e);
            else if (_activePageIndex >= 1 && _activePageIndex <= 4) SaveAllConfigAndDeployAsync(_activePageIndex == 1);
            else if (_activePageIndex == 5) OnApplyAndSyncClick(sender, e);
            else if (_activePageIndex == 6) OnOpenQuickPopoverFromManagerClick(sender, e);
            else if (_activePageIndex == 7) ExecuteRestartWeaselAsync();
        }

        private void OnFooterSecondaryClick(object sender, EventArgs e)
        {
            if (_activePageIndex == 0) RunDeployAsync();
            else if (_activePageIndex >= 1 && _activePageIndex <= 4) RevertUnsavedChanges();
            else if (_activePageIndex == 5) OnSaveSyncOnlyClick(sender, e);
            else if (_activePageIndex == 7) ExecuteFixAclAsync();
        }

        private void BuildAllPages()
        {
            for (int i = 0; i < 8; i++)
            {
                var p = new Panel
                {
                    Location = new Point(0, 0),
                    Size = new Size(706, 632),
                    Visible = (i == 0),
                    Tag = "window",
                    BackColor = _palette.WindowBg
                };
                _pages.Add(p);
                _pageViewport.Controls.Add(p);
            }

            _pages[0].SuspendLayout();
            BuildOverviewPage(_pages[0]);
            _pageBuilt[0] = true;
            _pages[0].ResumeLayout(false);
        }

        private void EnsurePageBuilt(int index)
        {
            if (index < 0 || index >= _pages.Count || _pageBuilt[index]) return;
            _pageBuilt[index] = true;

            Panel page = _pages[index];
            bool prevCfg = _suppressConfigEvents;
            bool prevPreset = _suppressPresetEvents;
            bool prevComp = _suppressCompanionEvents;
            bool prevSync = _suppressSyncEvents;
            _suppressConfigEvents = true;
            _suppressPresetEvents = true;
            _suppressCompanionEvents = true;
            _suppressSyncEvents = true;
            page.SuspendLayout();
            try
            {
                if (index == 1) BuildPerfPage(page);
                else if (index == 2) BuildStylePage(page);
                else if (index == 3) BuildKeysPage(page);
                else if (index == 4) BuildToolsPage(page);
                else if (index == 5)
                {
                    BuildSyncPage(page);
                    if (_hasProbedTasks && _chkDailySync != null)
                    {
                        bool effDaily = _probedDailySync && _state.IsSyncConfigured();
                        _chkDailySync.Checked = effDaily;
                        _state.AutoSyncDaily = effDaily;
                    }
                    UpdateSyncModeUi();
                }
                else if (index == 6) BuildCompanionPage(page);
                else if (index == 7) BuildDiagPage(page);

                if (_auditFontScale > 1.01f)
                {
                    ScaleExplicitFontsInTree(page, _auditFontScale);
                    UiDraw.ResetDpiScaleTree(page);
                }
                UiDraw.ApplyThemeTree(page, _palette);
                if (index == 1) UpdateDiskHintTheme();
                else if (index == 2 && _candidatePreview != null) _candidatePreview.PreviewDarkBackdrop = _palette.IsDark;
                else if (index == 5) { UpdateCloudTargetRowColors(); UpdateWebDavPreviewAndSummary(); }
                if (Thread.VolatileRead(ref _busyFlag) != 0)
                {
                    SetActionButtonsEnabled(false);
                }
            }
            finally
            {
                page.ResumeLayout(false);
                _suppressConfigEvents = prevCfg;
                _suppressPresetEvents = prevPreset;
                _suppressCompanionEvents = prevComp;
                _suppressSyncEvents = prevSync;
            }
        }

        private int AddPageHeader(Panel page, string title, string subtitle)
        {
            var lblT = new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 13.2f, FontStyle.Bold),
                Location = new Point(20, 14),
                Size = new Size(666, 26),
                BackColor = Color.Transparent
            };
            var lblS = new Label
            {
                Text = subtitle,
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.75f),
                Location = new Point(20, 41),
                Size = new Size(666, 19),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            page.Controls.Add(lblT);
            page.Controls.Add(lblS);
            return 72;
        }

        private static Label MakeCaptionLabel(string text, int x, int y, int w, int h)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
        }

        private static Label MakeRightToggleRow(Control container, int y, string caption, ModernToggle toggle, int width)
        {
            var lbl = new Label
            {
                Text = caption,
                Location = new Point(16, y),
                Size = new Size(width - 84, 22),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            toggle.Size = new Size(40, 22);
            toggle.Location = new Point(width - 56, y);
            lbl.Click += delegate
            {
                if (toggle.Enabled) toggle.Checked = !toggle.Checked;
            };
            container.Controls.Add(lbl);
            container.Controls.Add(toggle);
            return lbl;
        }

        private Label MakeDualLineToggleRow(Control container, int leftPad, int y, string title, string subtitle, ModernToggle toggle, int containerWidth, out Label lblSubOut)
        {
            int textW = Math.Max(120, containerWidth - leftPad - 58);
            var lblTitle = new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular),
                Location = new Point(leftPad, y),
                Size = new Size(textW, 20),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            var lblSub = new Label
            {
                Text = subtitle,
                Tag = "muted",
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular),
                Location = new Point(leftPad, y + 21),
                Size = new Size(textW, 18),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            toggle.Size = new Size(40, 22);
            toggle.Location = new Point(containerWidth - (leftPad == 0 ? 42 : 56), y + 9);
            EventHandler toggleHandler = delegate
            {
                if (toggle.Enabled) toggle.Checked = !toggle.Checked;
            };
            lblTitle.Click += toggleHandler;
            lblSub.Click += toggleHandler;
            _toolTip.SetToolTip(lblTitle, subtitle);
            _toolTip.SetToolTip(lblSub, subtitle);
            container.Controls.Add(lblTitle);
            container.Controls.Add(lblSub);
            container.Controls.Add(toggle);
            lblSubOut = lblSub;
            return lblTitle;
        }

        private void StartSingleInstanceWakeupListener()
        {
            if (_showWindowEvent != null) return;
            try
            {
                _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SystemIntegration.ManagerShowEventName);
                _checkUpdateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SystemIntegration.ManagerCheckUpdateEventName);
                var handles = new WaitHandle[] { _showWindowEvent, _checkUpdateEvent };
                var t = new Thread(delegate()
                {
                    while (!_wakeupStopping && _showWindowEvent != null && _checkUpdateEvent != null)
                    {
                        try
                        {
                            int idx = WaitHandle.WaitAny(handles);
                            if (_wakeupStopping) break;
                            bool triggerUpdate = (idx == 1);
                            SafeUi(delegate
                            {
                                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                                Show();
                                Activate();
                                TopMost = true;
                                TopMost = false;
                                NativeCompanionInterop.BringWindowToFront(Handle);
                                if (triggerUpdate)
                                {
                                    SelectPage(0);
                                    OnCheckAndUpdateClick(this, EventArgs.Empty);
                                }
                            });
                        }
                        catch
                        {
                            break;
                        }
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
            catch { }
        }

        private void SyncCompanionControlsFromState()
        {
            if (_companionCards == null || _state == null) return;
            string mode = InstalledState.SanitizeCompanionMode(_state.CompanionMode);
            string skin = InstalledState.SanitizePetSkin(_state.PetSkin);
            string preset = InstalledState.SanitizeThemePreset(_state.ThemePreset);
            bool syncColor = _state.PetSyncSkinColor;
            string costume = InstalledState.SanitizePetCostume(_state.PetCostume);
            string idleFreq = InstalledState.SanitizePetIdleFreq(_state.PetIdleFreq);
            bool festEgg = _state.PetFestivalEggEnabled;
            int todayFest = PetFestivalCalendar.ResolveTodayFestival();
            string activeKey = (mode == "off") ? "off" : (mode == "pet" ? ("pet_" + skin) : "tray");
            _suppressCompanionEvents = true;
            try
            {
                string hkDisp = HotkeyHelper.FormatDisplay(_state.HotkeyCompanionPopover);
                bool hasHk = (hkDisp != "未设置");
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null)
                    {
                        _companionCards[i].Selected = string.Equals(_companionCards[i].ChoiceKey, activeKey, StringComparison.OrdinalIgnoreCase);
                        _companionCards[i].ThemePreset = preset;
                        _companionCards[i].SyncSkinColor = syncColor;
                        _companionCards[i].PetCostume = costume;
                        _companionCards[i].PetFestivalEggEnabled = festEgg;
                        if (string.Equals(_companionCards[i].ChoiceKey, "tray", StringComparison.OrdinalIgnoreCase))
                        {
                            _companionCards[i].TrayHotkeyText = hasHk ? hkDisp : "";
                            _companionCards[i].Subtitle = hasHk ? ("托盘图标与 " + hkDisp) : "系统托盘常驻入口";
                        }
                    }
                }
                if (_lblCompPopSub != null)
                {
                    _lblCompPopSub.Text = hasHk
                        ? ("点击托盘图标、单击桌面小狼或按 " + hkDisp + " 呼出，输入过程不抢窗口焦点")
                        : "点击托盘图标或单击桌面小狼呼出，输入过程不抢窗口焦点（热键已禁用）";
                }
                bool notBusy = Thread.VolatileRead(ref _busyFlag) == 0;
                if (_chkCompanionAutoStart != null)
                {
                    _chkCompanionAutoStart.Enabled = (mode != "off") && notBusy;
                    _chkCompanionAutoStart.Checked = _state.CompanionAutoStart && (mode != "off");
                }
                if (_chkPetEdgeDock != null)
                {
                    _chkPetEdgeDock.Enabled = (mode == "pet") && notBusy;
                    _chkPetEdgeDock.Checked = _state.PetEdgeDock;
                }
                if (_btnResetPetPos != null) _btnResetPetPos.Enabled = (mode == "pet") && notBusy;
                if (_sldPetSize != null)
                {
                    _sldPetSize.Value = InstalledState.SanitizePetSizePx(_state.PetSizePx);
                    _sldPetSize.Enabled = (mode == "pet") && notBusy;
                }
                if (_chkPetSyncSkinColor != null)
                {
                    _chkPetSyncSkinColor.Enabled = (mode == "pet") && notBusy;
                    _chkPetSyncSkinColor.Checked = syncColor;
                }
                if (_cmbPetCostume != null)
                {
                    int cIdx = IndexOfAction(PetCostumeKeys, costume, 0);
                    _cmbPetCostume.SelectedIndex = cIdx;
                    _cmbPetCostume.Enabled = (mode == "pet") && notBusy;
                }
                if (_lblPetCostumeSub != null)
                {
                    _lblPetCostumeSub.Text = (costume == "auto")
                        ? "移入桌宠轮换 15 款日常表情，绕身转两圈魔法变身，也可在此常驻"
                        : "已锁定常驻形象 · 触摸与手势仍可触发惊喜表情后柔和淡回";
                }
                if (_cmbPetIdleFreq != null)
                {
                    int fIdx = IndexOfAction(PetIdleFreqKeys, idleFreq, 2);
                    _cmbPetIdleFreq.SelectedIndex = fIdx;
                    _cmbPetIdleFreq.Enabled = (mode == "pet") && notBusy;
                }
                if (_lblPetIdleFreqSub != null)
                {
                    _lblPetIdleFreqSub.Text = (idleFreq == "off")
                        ? "已关闭自动待机与打字敲键盘 · 移入、摸头、挠痒、转两圈与拖拽仍正常回应"
                        : "空闲自动轮换 21 款互动；非关闭状态下打字均实时同步敲键盘";
                }
                if (_pnlPetGestureStrip != null)
                {
                    _pnlPetGestureStrip.Visible = (mode == "pet");
                    _pnlPetGestureStrip.Invalidate();
                }
                if (_chkPetFestivalEgg != null)
                {
                    _chkPetFestivalEgg.Enabled = (mode == "pet") && notBusy;
                    _chkPetFestivalEgg.Checked = festEgg;
                }
                if (_chkPetUpdateNotify != null)
                {
                    _chkPetUpdateNotify.Enabled = (mode != "off") && notBusy;
                    _chkPetUpdateNotify.Checked = _state.PetUpdateNotifyEnabled;
                }
                if (_segPetTypingSync != null)
                {
                    string syncMode = InstalledState.SanitizePetTypingSyncMode(_state.PetTypingSyncMode);
                    _segPetTypingSync.SelectedIndex = (syncMode == "candidate_only") ? 1 : 0;
                    _segPetTypingSync.Enabled = (mode == "pet") && notBusy;
                    if (_chkPetTypingChars != null)
                    {
                        _chkPetTypingChars.Checked = _state.PetTypingShowChars;
                        _chkPetTypingChars.Enabled = (mode == "pet") && notBusy && (syncMode == "raw_input");
                    }
                    if (_lblPetTypingChars != null)
                    {
                        _lblPetTypingChars.Enabled = (mode == "pet") && notBusy && (syncMode == "raw_input");
                    }
                }
                if (_pnlPetFestPill != null)
                {
                    _pnlPetFestPill.Visible = (todayFest >= 0);
                    _pnlPetFestPill.Invalidate();
                }
                if (_lblPetFestSub != null)
                {
                    if (todayFest >= 0)
                    {
                        _lblPetFestSub.Text = festEgg
                            ? ("当前正处于「" + PetFestivalCalendar.GetFestivalName(todayFest) + "」(" + PetFestivalCalendar.GetFestivalWindow(todayFest) + ") · 小狼已换上节日装扮")
                            : ("当前处于「" + PetFestivalCalendar.GetFestivalName(todayFest) + "」 · 已暂时关闭，开启后立即换上节日装扮");
                    }
                    else
                    {
                        _lblPetFestSub.Text = "涵盖春节、元宵、端午、七夕、中秋、国庆、圣诞、万圣等 12 大节庆";
                    }
                }
                if (_lblPetSyncColorSub != null)
                {
                    string skinLabel = PetSpriteBank.GetSkinDisplayName(preset);
                    _lblPetSyncColorSub.Text = syncColor
                        ? ("默认开启 · 已同步「" + skinLabel + "」配饰、粒子与快捷面板高亮色")
                        : "已关闭 · 保留「白霜」默认冰蓝与「拾光」经典松绿原色";
                }
                if (_pnlPetSyncSwatch != null) _pnlPetSyncSwatch.Invalidate();
            if (_pnlPetGestureStrip != null) _pnlPetGestureStrip.Invalidate();
                if (_lblPetEdgeDockSub != null)
                {
                    _lblPetEdgeDockSub.Text = (mode == "pet")
                        ? ("当前启用「" + (skin == "3b" ? "拾光" : "白霜") + "」 · 拖近左右边缘半隐藏；全屏/锁屏默认自动隐身")
                        : "拖近屏幕左右边缘时自动缩进露出半身；全屏与锁屏默认自动隐身休眠";
                }
                if (_pageBuilt[6] && _activePageIndex == 6 && !_inLayout)
                {
                    LayoutActivePage();
                }
            }
            finally
            {
                _suppressCompanionEvents = false;
            }
        }

        private void ApplyCompanionSettingsLive(bool bounceToast)
        {
            ApplyCompanionSettingsLive(bounceToast, false);
        }

        private void ApplyCompanionSettingsLive(bool bounceToast, bool explicitResetPetPos)
        {
            if (_petSizeDebounceTimer != null)
            {
                try { _petSizeDebounceTimer.Stop(); } catch { }
            }
            SyncCompanionControlsFromState();
            try { SaveStateSafe(!explicitResetPetPos, false); } catch { }
            string selfExe = Assembly.GetExecutingAssembly().Location;
            SystemIntegration.ApplyCompanionRuntimeState(_state, selfExe, false);
            if (bounceToast)
            {
                string mode = InstalledState.SanitizeCompanionMode(_state.CompanionMode);
                string hkDisp = HotkeyHelper.FormatDisplay(_state.HotkeyCompanionPopover);
                if (mode == "pet")
                {
                    string skinName = (InstalledState.SanitizePetSkin(_state.PetSkin) == "3b") ? "拾光" : "白霜";
                    ShowToast(hkDisp == "未设置"
                        ? ("已启用桌面小狼「" + skinName + "」")
                        : ("已启用桌面小狼「" + skinName + "」与快捷键 " + hkDisp), false);
                }
                else if (mode == "off")
                {
                    ShowToast("已暂不开启桌面助手，可随时从开始菜单进入配置中心", false);
                }
                else
                {
                    ShowToast(hkDisp == "未设置"
                        ? "已切换为「系统托盘」模式"
                        : ("已切换为「托盘与热键（" + hkDisp + "）」"), false);
                }
            }
        }

        private void OnOpenQuickPopoverFromManagerClick(object sender, EventArgs e)
        {
            if (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "off")
            {
                _state.CompanionMode = "tray";
                ApplyCompanionSettingsLive(false);
            }
            else
            {
                string selfExe = Assembly.GetExecutingAssembly().Location;
                SystemIntegration.ApplyCompanionRuntimeState(_state, selfExe, false);
            }
            var t = new Thread(delegate()
            {
                for (int i = 0; i < 16; i++)
                {
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(SystemIntegration.CompanionTogglePopoverEventName))
                        {
                            ev.Set();
                            return;
                        }
                    }
                    catch
                    {
                        Thread.Sleep(60);
                    }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnSidebarEngineStatusClick(object sender, EventArgs e)
        {
            if (_engineRunning)
            {
                UpdateSidebarEngineStatusAsync();
                return;
            }
            if (Thread.VolatileRead(ref _busyFlag) != 0) return;
            var t = new Thread(delegate()
            {
                bool started = false;
                try
                {
                    SystemIntegration.EnsureWeaselServerRunning(_state.WeaselDir);
                    Thread.Sleep(600);
                    if (_state.HighPriorityServer)
                    {
                        SystemIntegration.BoostWeaselServerPriority(null);
                    }
                    Process[] chk = Process.GetProcessesByName("WeaselServer");
                    started = chk != null && chk.Length > 0;
                    if (chk != null)
                    {
                        for (int i = 0; i < chk.Length; i++)
                        {
                            try { chk[i].Dispose(); } catch { }
                        }
                    }
                    UpdateSidebarEngineStatusAsync();
                    SafeUi(delegate
                    {
                        ShowToast(started ? "已启动小狼毫后台服务" : "未能拉起小狼毫服务，请检查安装目录", !started);
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void UpdateSidebarEngineStatusAsync()
        {
            if (IsDisposed) return;
            if (Interlocked.CompareExchange(ref _engineStatusChecking, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate(object stateObj)
            {
                try
                {
                    bool running = false;
                    string prioText = "点击此处立即启动服务";
                    try
                    {
                        Process[] procs = Process.GetProcessesByName("WeaselServer");
                        if (procs != null && procs.Length > 0)
                        {
                            running = true;
                            try
                            {
                                ProcessPriorityClass p = procs[0].PriorityClass;
                                if (p == ProcessPriorityClass.AboveNormal) prioText = "优先级：高于标准";
                                else if (p == ProcessPriorityClass.High) prioText = "优先级：高";
                                else prioText = "优先级：标准";
                            }
                            catch
                            {
                                prioText = "进程正在后台运行";
                            }
                            for (int i = 0; i < procs.Length; i++)
                            {
                                try { procs[i].Dispose(); } catch { }
                            }
                        }
                    }
                    catch { }

                    SafeUi(delegate
                    {
                        _engineRunning = running;
                        if (_lblEngineState != null) _lblEngineState.Text = running ? "小狼毫运行中" : "小狼毫未启动";
                        if (_lblEnginePriority != null) _lblEnginePriority.Text = prioText;
                        if (_lblEngineProfile != null) _lblEngineProfile.Text = "方案：" + InstalledState.GetPerfProfileDisplayName(_state.PerfProfile);
                        Cursor cur = running ? Cursors.Default : Cursors.Hand;
                        if (_sidebarStatusCard != null) _sidebarStatusCard.Cursor = cur;
                        if (_dotEngine != null) { _dotEngine.Cursor = cur; _dotEngine.Invalidate(); }
                        if (_lblEngineState != null) _lblEngineState.Cursor = cur;
                        if (_lblEnginePriority != null) _lblEnginePriority.Cursor = cur;
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _engineStatusChecking, 0);
                }
            });
        }

        private void ReloadCompanionRuntimeFromDisk()
        {
            lock (_stateLock)
            {
                InstalledState disk = JsonHelper.LoadState(_statePath);
                if (disk != null)
                {
                    JsonHelper.MergeCompanionRuntimeFromDisk(_state, disk, true, true);
                }
                try
                {
                    _lastCompanionStateWriteTicks = (!string.IsNullOrEmpty(_statePath) && File.Exists(_statePath))
                        ? File.GetLastWriteTimeUtc(_statePath).Ticks
                        : 0L;
                }
                catch { }
            }
        }

        private bool ReloadCompanionRuntimeFromDiskIfChanged()
        {
            long curTicks = 0L;
            try
            {
                if (!string.IsNullOrEmpty(_statePath) && File.Exists(_statePath))
                {
                    curTicks = File.GetLastWriteTimeUtc(_statePath).Ticks;
                }
            }
            catch { }
            if (_lastCompanionStateWriteTicks >= 0L && curTicks == _lastCompanionStateWriteTicks)
            {
                return false;
            }
            ReloadCompanionRuntimeFromDisk();
            return true;
        }

        private void SaveStateSafe()
        {
            SaveStateSafe(true, true);
        }

        private void SaveStateSafe(bool preservePetPosition, bool preserveCompanionSettings)
        {
            lock (_stateLock)
            {
                InstalledState disk = JsonHelper.LoadState(_statePath);
                JsonHelper.MergeCompanionRuntimeFromDisk(_state, disk, preservePetPosition, preserveCompanionSettings);
                JsonHelper.SaveState(_statePath, _state);
            }
        }

        private void SyncTaskCheckboxesAsync()
        {
            bool stateWantsAutoUpdate = _state != null && _state.AutoUpdateWeekly;
            string snapFreq = _state != null ? _state.AutoUpdateFreq : "weekly";
            int snapDow = _state != null ? _state.AutoUpdateDayOfWeek : 0;
            int snapDom = _state != null ? _state.AutoUpdateDayOfMonth : 1;
            string snapTime = _state != null ? _state.AutoUpdateTime : "12:30";
            string selfExe = Assembly.GetExecutingAssembly().Location;

            var t = new Thread(delegate()
            {
                try
                {
                    ScheduledTaskQueryState weeklyState = SystemIntegration.QueryScheduledTaskState(SystemIntegration.TaskAutoUpdateName);
                    if (weeklyState == ScheduledTaskQueryState.NotFound && stateWantsAutoUpdate)
                    {
                        bool healed = SystemIntegration.SetScheduledTask(
                            SystemIntegration.TaskAutoUpdateName,
                            selfExe,
                            "--auto-update",
                            true,
                            snapFreq,
                            snapDow,
                            snapDom,
                            4,
                            snapTime,
                            null);
                        if (healed)
                        {
                            weeklyState = SystemIntegration.QueryScheduledTaskState(SystemIntegration.TaskAutoUpdateName);
                        }
                    }
                    ScheduledTaskQueryState dailyState = SystemIntegration.QueryScheduledTaskState(SystemIntegration.TaskAutoSyncName);
                    SafeUi(delegate
                    {
                        _hasProbedTasks = true;
                        bool weeklyKnown = (weeklyState != ScheduledTaskQueryState.AccessDenied);
                        bool dailyKnown = (dailyState != ScheduledTaskQueryState.AccessDenied);
                        bool actualWeekly = weeklyKnown ? (weeklyState == ScheduledTaskQueryState.Enabled) : (_state != null && _state.AutoUpdateWeekly);
                        bool actualDaily = dailyKnown ? (dailyState == ScheduledTaskQueryState.Enabled) : (_state != null && _state.AutoSyncDaily);
                        _probedWeeklyUpdate = actualWeekly;
                        _probedDailySync = actualDaily;
                        if (Thread.VolatileRead(ref _busyFlag) != 0) return;
                        _suppressTaskEvents = true;
                        try
                        {
                            if (weeklyKnown && _chkWeeklyAutoUpdate != null && _chkWeeklyAutoUpdate.Checked != actualWeekly)
                            {
                                _chkWeeklyAutoUpdate.Checked = actualWeekly;
                                _state.AutoUpdateWeekly = actualWeekly;
                            }
                            if (_pageBuilt[0])
                            {
                                SyncOverviewUpdateControlsFromState();
                                if (_activePageIndex == 0 && !_inLayout) LayoutActivePage();
                            }
                            if (dailyKnown)
                            {
                                bool effectiveDaily = actualDaily && _state.IsSyncConfigured();
                                _state.AutoSyncDaily = effectiveDaily;
                                if (_pageBuilt[5] && _chkDailySync != null && _chkDailySync.Checked != effectiveDaily)
                                {
                                    _chkDailySync.Checked = effectiveDaily;
                                }
                            }
                            if (_pageBuilt[5]) UpdateSyncModeUi();
                        }
                        finally
                        {
                            _suppressTaskEvents = false;
                        }
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SafeUi(Action action)
        {
            if (action == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (!IsDisposed) action();
                    });
                }
                else
                {
                    action();
                }
            }
            catch { }
        }

        private DialogResult ShowMsg(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return ModernMessageBox.Show(this, _palette, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, false);
        }

        private DialogResult ShowMsg(
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool destructivePrimary)
        {
            return ModernMessageBox.Show(this, _palette, text, caption, buttons, icon, defaultButton, destructivePrimary);
        }

        private bool TryBeginBusy()
        {
            if (Interlocked.CompareExchange(ref _busyFlag, 1, 0) != 0)
            {
                ShowMsg(
                    "已有另一项操作正在执行中，请稍候完成后再试。",
                    ProductIdentity.ManagerTitleZh,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return false;
            }
            SetActionButtonsEnabled(false);
            return true;
        }

        private void EndBusy()
        {
            Interlocked.Exchange(ref _busyFlag, 0);
            SafeUi(delegate { SetActionButtonsEnabled(true); });
        }

        private void SetActionButtonsEnabled(bool enabled)
        {
            if (_btnFooterPrimary != null) _btnFooterPrimary.Enabled = enabled;
            if (_btnFooterSecondary != null)
            {
                bool onCfgPage = (_activePageIndex >= 1 && _activePageIndex <= 4);
                _btnFooterSecondary.Enabled = enabled && (!onCfgPage || _hasUnsavedConfig);
            }
            if (_btnCheckUpdate != null) _btnCheckUpdate.Enabled = enabled;
            if (_btnUpgradeWeasel != null) _btnUpgradeWeasel.Enabled = enabled;
            if (_btnUpgradeSuite != null) _btnUpgradeSuite.Enabled = enabled;
            if (_chkWeeklyAutoUpdate != null) _chkWeeklyAutoUpdate.Enabled = enabled;
            bool updSchedOn = enabled && _chkWeeklyAutoUpdate != null && _chkWeeklyAutoUpdate.Checked;
            if (_chkAutoUpdateDicts != null) _chkAutoUpdateDicts.Enabled = updSchedOn;
            if (_chkAutoUpdateSuite != null) _chkAutoUpdateSuite.Enabled = updSchedOn;
            if (_cmbUpdateFreq != null) _cmbUpdateFreq.Enabled = updSchedOn;
            if (_cmbUpdateDay != null) _cmbUpdateDay.Enabled = updSchedOn;
            if (_dtpUpdateTime != null) _dtpUpdateTime.Enabled = updSchedOn;
            if (_btnApplyUpdateSched != null) _btnApplyUpdateSched.Enabled = updSchedOn && _updateSchedDirty;
            if (_segMirrorMode != null) _segMirrorMode.Enabled = enabled;
            if (_txtCustomMirror != null) _txtCustomMirror.Enabled = enabled;
            if (_btnOverviewSync != null) _btnOverviewSync.Enabled = enabled;
            if (_btnOverviewRestart != null) _btnOverviewRestart.Enabled = enabled;
            if (_btnBackupConfig != null) _btnBackupConfig.Enabled = enabled;

            for (int i = 0; i < _presetCards.Length; i++)
            {
                if (_presetCards[i] != null) _presetCards[i].Enabled = enabled;
            }
            if (_segEnginePipeline != null) _segEnginePipeline.Enabled = enabled;
            if (_segDictScale != null) _segDictScale.Enabled = enabled;
            if (_chkRadicalLookup != null) _chkRadicalLookup.Enabled = enabled;
            if (_chkTraditionalize != null) _chkTraditionalize.Enabled = enabled;
            if (_chkSuperAbbrev != null) _chkSuperAbbrev.Enabled = enabled;
            if (_chkWordCompletion != null) _chkWordCompletion.Enabled = enabled;
            if (_chkTypoTolerance != null) _chkTypoTolerance.Enabled = enabled;
            if (_chkGrammarEnabled != null) _chkGrammarEnabled.Enabled = enabled;
            if (_btnGrammarInstall != null) _btnGrammarInstall.Enabled = enabled;
            if (_btnGrammarRemove != null) _btnGrammarRemove.Enabled = enabled;
            if (_chkWarmupCache != null) _chkWarmupCache.Enabled = enabled;
            if (_chkHighPriority != null) _chkHighPriority.Enabled = enabled;
            if (_chkSlimFontChain != null) _chkSlimFontChain.Enabled = enabled;
            if (_sldShadowRadius != null) _sldShadowRadius.Enabled = enabled;
            if (_skinChips != null)
            {
                for (int i = 0; i < _skinChips.Length; i++)
                {
                    if (_skinChips[i] != null) _skinChips[i].Enabled = enabled;
                }
            }
            if (_companionCards != null)
            {
                for (int i = 0; i < _companionCards.Length; i++)
                {
                    if (_companionCards[i] != null) _companionCards[i].Enabled = enabled;
                }
            }
            if (_btnOpenQuickPopover != null) _btnOpenQuickPopover.Enabled = enabled;
            if (_chkCompanionAutoStart != null) _chkCompanionAutoStart.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) != "off");
            if (_sldPetSize != null) _sldPetSize.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_btnResetPetPos != null) _btnResetPetPos.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_chkPetEdgeDock != null) _chkPetEdgeDock.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_chkPetSyncSkinColor != null) _chkPetSyncSkinColor.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_cmbPetCostume != null) _cmbPetCostume.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_cmbPetIdleFreq != null) _cmbPetIdleFreq.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_chkPetFestivalEgg != null) _chkPetFestivalEgg.Enabled = enabled && (InstalledState.SanitizeCompanionMode(_state.CompanionMode) == "pet");
            if (_segLabelFmt != null) _segLabelFmt.Enabled = enabled;
            if (_segHoverType != null) _segHoverType.Enabled = enabled;
            if (_segHorizontal != null) _segHorizontal.Enabled = enabled;
            if (_segPageSize != null) _segPageSize.Enabled = enabled;
            if (_sldFontPoint != null) _sldFontPoint.Enabled = enabled;
            if (_sldCornerRadius != null) _sldCornerRadius.Enabled = enabled;
            if (_segPaddingPreset != null) _segPaddingPreset.Enabled = enabled;
            if (_chkInlinePreedit != null) _chkInlinePreedit.Enabled = enabled;
            if (_chkEmoji != null) _chkEmoji.Enabled = enabled;
            if (_btnWarmupNow != null) _btnWarmupNow.Enabled = enabled;
            if (_segAsciiTipStyle != null) _segAsciiTipStyle.Enabled = enabled;
            if (_sldAsciiTipDuration != null) _sldAsciiTipDuration.Enabled = enabled && (_segAsciiTipStyle == null || _segAsciiTipStyle.SelectedIndex != 2);
            for (int i = 0; i < _cardAppPresets.Length; i++)
            {
                if (_cardAppPresets[i] != null) _cardAppPresets[i].Enabled = enabled;
            }
            if (_txtCustomApp != null) _txtCustomApp.Enabled = enabled;
            if (_btnAddCustomApp != null) _btnAddCustomApp.Enabled = enabled;
            if (_btnPickRunningApp != null) _btnPickRunningApp.Enabled = enabled;
            for (int i = 0; i < _appChips.Count; i++)
            {
                if (_appChips[i] != null) _appChips[i].Enabled = enabled;
            }
            if (_segToolsSubTab != null) _segToolsSubTab.Enabled = enabled;
            if (_txtPhraseCode != null) _txtPhraseCode.Enabled = enabled;
            if (_txtPhraseText != null) _txtPhraseText.Enabled = enabled;
            if (_cmbPhraseRank != null) _cmbPhraseRank.Enabled = enabled;
            if (_btnPhraseAdd != null) _btnPhraseAdd.Enabled = enabled;
            if (_txtPhraseSearch != null) _txtPhraseSearch.Enabled = enabled;
            if (_btnPhraseOpenFile != null) _btnPhraseOpenFile.Enabled = enabled;
            if (_btnPhraseConflictJump != null) _btnPhraseConflictJump.Enabled = enabled;
            if (_phraseListCtrl != null) _phraseListCtrl.SetEnabledState(enabled);
            if (_btnResetTools != null) _btnResetTools.Enabled = enabled;
            if (_btnToolsSwitchEngine != null) _btnToolsSwitchEngine.Enabled = enabled;
            for (int i = 0; i < _toolRows.Count; i++)
            {
                ToolRowWidgets tr = _toolRows[i];
                if (tr.Toggle != null) tr.Toggle.Enabled = enabled;
                if (tr.TxtTrigger != null) tr.TxtTrigger.Enabled = enabled && (tr.Toggle == null || tr.Toggle.Checked);
            }
            UpdateGrammarSubControlsEnabled();

            if (_btnWebDavTest != null) _btnWebDavTest.Enabled = enabled;
            if (_segSyncMode != null) _segSyncMode.Enabled = enabled;
            bool isLocal = GetSelectedSyncMode() == "local";
            bool syncSchedOn = enabled && !isLocal && _chkDailySync != null && _chkDailySync.Checked;
            if (_chkDailySync != null) _chkDailySync.Enabled = enabled && !isLocal;
            if (_cmbSyncFreq != null) _cmbSyncFreq.Enabled = syncSchedOn;
            if (_cmbSyncInterval != null) _cmbSyncInterval.Enabled = syncSchedOn;
            if (_cmbSyncWeekday != null) _cmbSyncWeekday.Enabled = syncSchedOn;
            if (_dtpSyncTime != null) _dtpSyncTime.Enabled = syncSchedOn;

            if (_btnRestart != null) _btnRestart.Enabled = enabled;
            if (_btnFixAcl != null) _btnFixAcl.Enabled = enabled;
            if (_btnOpenLogs != null) _btnOpenLogs.Enabled = enabled;
            if (_btnOpenUser != null) _btnOpenUser.Enabled = enabled;
            if (_btnOfficialSettings != null) _btnOfficialSettings.Enabled = enabled;
            if (_btnImportBackup != null) _btnImportBackup.Enabled = enabled;
            if (_btnMigrateUserData != null) _btnMigrateUserData.Enabled = enabled;
            if (_btnUninstall != null) _btnUninstall.Enabled = enabled;
        }

        private void RefreshAllBuiltPagesFromState()
        {
            _suppressConfigEvents = true;
            _suppressTaskEvents = true;
            try
            {
                RefreshOverviewLabels();
                SyncOverviewUpdateControlsFromState();
                if (_pageBuilt[1]) LoadPerfControlsFromState();
                if (_pageBuilt[2]) { LoadStyleControlsFromState(); SyncCandidatePreviewFromControls(); }
                if (_pageBuilt[3]) { LoadKeysControlsFromState(); SyncShiftTipPreviewFromControls(); }
                if (_pageBuilt[4])
                {
                    _phrasesDirty = false;
                    ReloadCustomPhrasesFromDisk();
                    LoadToolsControlsFromState();
                    UpdateToolsKernelNotice();
                }
                if (_pageBuilt[5])
                {
                    LoadSyncControlsFromState();
                    UpdateSyncModeUi();
                }
                if (_pageBuilt[6]) SyncCompanionControlsFromState();
                SetUiThemeModeForPreview(_state.UiThemeMode);
            }
            finally
            {
                _suppressTaskEvents = false;
                _suppressConfigEvents = false;
            }
            ClearConfigDirty();
            LayoutActivePage();
        }

        private void RefreshOverviewLabels()
        {
            string ver = string.IsNullOrEmpty(_state.WeaselVersion) ? "未知" : _state.WeaselVersion;
            _lblWeaselVer.Text = "小狼毫引擎：" + ver + "  |  方案：" + InstalledState.GetPerfProfileDisplayName(_state.PerfProfile);
            _lblIceVer.Text = "雾凇拼音词库：" + (string.IsNullOrEmpty(_state.RimeIceSha) ? "内置快照" : _state.RimeIceSha + " (" + ShortDate(_state.RimeIceDate) + ")");

            bool gramFileOk = SystemIntegration.IsGrammarModelInstalled(_state.UserDataDir);
            long gramBytes = gramFileOk ? (_state.GramSize > 0 ? _state.GramSize : SystemIntegration.GetGrammarModelFileSize(_state.UserDataDir)) : 0;
            if (!gramFileOk)
            {
                _lblGramVer.Text = "万象语义模型：未安装（纯雾凇词库）";
            }
            else if (_state.GrammarEnabled)
            {
                _lblGramVer.Text = "万象语义模型：" + (string.IsNullOrEmpty(_state.GramUpdatedAt) ? "LTS" : ShortDate(_state.GramUpdatedAt)) + string.Format(" ({0:F0} MB · 已启用)", gramBytes / 1048576.0);
            }
            else
            {
                _lblGramVer.Text = string.Format("万象语义模型：已安装 · 已停用 ({0:F0} MB)", gramBytes / 1048576.0);
            }

            _lblLastUpdate.Text = "最近检查时间：" + FormatLocalTime(_state.LastUpdateUtc);
            bool isSplitUser = SystemIntegration.IsCustomSplitUserData(_state.RootDir, _state.UserDataDir);
            _lblPaths.Text = string.Format("安装目录：{0}\r\n{1}{2}",
                _state.WeaselDir,
                isSplitUser ? "词库目录 (独立)：" : "词库目录：",
                _state.UserDataDir);
            if (_lblEngineProfile != null)
            {
                _lblEngineProfile.Text = "方案：" + InstalledState.GetPerfProfileDisplayName(_state.PerfProfile);
            }
            if (_pageBuilt[7])
            {
                RefreshDiagRootNoteText();
            }
            if (_activePageIndex == 0 && !_inLayout)
            {
                LayoutActivePage();
            }
        }

        private static string ShortDate(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            DateTime dt;
            if (DateTime.TryParse(iso, out dt)) return dt.ToLocalTime().ToString("yyyy-MM-dd");
            return iso.Length > 10 ? iso.Substring(0, 10) : iso;
        }

        private static string FormatLocalTime(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "无记录";
            DateTime dt;
            if (DateTime.TryParse(iso, out dt)) return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            return iso;
        }

        private void AppendLog(string msg)
        {
            SafeUi(delegate
            {
                _txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + "\r\n");
            });
        }

        private Font GetUpdatePillFont(Font baseFont)
        {
            float basePt = baseFont != null ? baseFont.Size : 9.5f;
            float pt = Math.Max(7.6f, basePt * 0.82f);
            if (_cachedUpdatePillFont == null || Math.Abs(_cachedUpdatePillPt - pt) > 0.05f)
            {
                if (_cachedUpdatePillFont != null) { try { _cachedUpdatePillFont.Dispose(); } catch { } }
                FontFamily fam = baseFont != null ? baseFont.FontFamily : FontFamily.GenericSansSerif;
                _cachedUpdatePillFont = new Font(fam, pt, FontStyle.Bold);
                _cachedUpdatePillPt = pt;
            }
            return _cachedUpdatePillFont;
        }

        private void SetUpdateStatusPill(string badgeText, string fullTooltip, int tone)
        {
            _updateStatusText = badgeText ?? "";
            _updateStatusTone = tone;
            if (_pnlUpdateStatusPill != null)
            {
                _toolTip.SetToolTip(_pnlUpdateStatusPill, string.IsNullOrEmpty(fullTooltip) ? _updateStatusText : fullTooltip);
                _pnlUpdateStatusPill.Invalidate();
            }
            if (_activePageIndex == 0 && _pageBuilt[0] && !_inLayout)
            {
                LayoutActivePage();
            }
        }

        private void ApplyWeaselReloadPillState(WeaselDllReloadReport report, bool allowOverrideIdleOnly)
        {
            bool needsAction = report != null && (report.HasForegroundApps || report.HasShellProcesses);
            if (needsAction)
            {
                _weaselReloadPillActive = true;
                if (_pnlUpdateStatusPill != null)
                {
                    _pnlUpdateStatusPill.Cursor = Cursors.Hand;
                }
                bool canOverride = !allowOverrideIdleOnly ||
                    (_updateStatusTone == 0 && _pendingSuiteRelease == null && string.IsNullOrEmpty(_pendingWeaselVersion));
                if (canOverride)
                {
                    string pillText = report.HasForegroundApps
                        ? ("待刷新 " + report.ForegroundApps.Count + " 个软件")
                        : "建议刷新桌面";
                    SetUpdateStatusPill(
                        pillText,
                        "点击打开实时占用面板：刷新桌面外壳或重开旧软件即可消除 IPC 报错，无需重启或注销。",
                        2);
                }
            }
            else if (_weaselReloadPillActive)
            {
                _weaselReloadPillActive = false;
                if (_pnlUpdateStatusPill != null)
                {
                    _pnlUpdateStatusPill.Cursor = Cursors.Default;
                }
                if (_pendingSuiteRelease == null && string.IsNullOrEmpty(_pendingWeaselVersion))
                {
                    SetUpdateStatusPill("已是最新", "全部软件已切换至新版输入法模块，无需重启或注销", 0);
                }
            }
        }

        private void RefreshWeaselReloadStatusAsync(bool forceCheck, bool allowOverrideIdleOnly)
        {
            if (!forceCheck && (DateTime.UtcNow - _lastWeaselReloadCheckUtc).TotalSeconds < 3.0)
            {
                return;
            }
            if (Interlocked.CompareExchange(ref _weaselReloadChecking, 1, 0) != 0)
            {
                return;
            }
            _lastWeaselReloadCheckUtc = DateTime.UtcNow;

            var t = new Thread(delegate()
            {
                try
                {
                    WeaselDllReloadReport report = SystemIntegration.QueryWeaselDllHolders(true);
                    SafeUi(delegate
                    {
                        ApplyWeaselReloadPillState(report, allowOverrideIdleOnly);
                    });
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _weaselReloadChecking, 0);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SetProgress(int pct, string text)
        {
            SafeUi(delegate
            {
                _progressBar.Value = Math.Max(0, Math.Min(100, pct));
                _lblProgressStatus.Text = text;
                bool isUpdateMsg = !string.IsNullOrEmpty(text) &&
                    (text.IndexOf("检查", StringComparison.Ordinal) >= 0 ||
                     text.IndexOf("词库", StringComparison.Ordinal) >= 0 ||
                     text.IndexOf("模型", StringComparison.Ordinal) >= 0 ||
                     text.IndexOf("小狼毫新", StringComparison.Ordinal) >= 0 ||
                     text.IndexOf("套件", StringComparison.Ordinal) >= 0 ||
                     text.IndexOf("升级包", StringComparison.Ordinal) >= 0 ||
                     text.IndexOf("下载", StringComparison.Ordinal) >= 0);
                if (isUpdateMsg)
                {
                    if (pct > 0 && pct < 100)
                    {
                        SetUpdateStatusPill("检查中...", text, 1);
                    }
                    else if (pct == 0 && (text.IndexOf("异常", StringComparison.Ordinal) >= 0 || text.IndexOf("失败", StringComparison.Ordinal) >= 0 || text.IndexOf("出错", StringComparison.Ordinal) >= 0))
                    {
                        SetUpdateStatusPill("检查异常", text, 3);
                    }
                }
                SetFooterStatus(text);
            });
        }
    }
}
