using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GhostCodeOverlay.Native;
using GhostCodeOverlay.Services;
using Microsoft.Win32;

namespace GhostCodeOverlay;

/// <summary>
/// Frameless transparent ghost code overlay with stationary, never-backwards-sliding,
/// overlap-proof positioning, persistent user settings, IDE-safe hotkey mode,
/// and fail-closed WDA_EXCLUDEFROMCAPTURE (0x11) OBS &amp; live screen-share protection.
/// </summary>
public partial class MainWindow : Window
{
    private const double CaretGapPx = 2.0;
    private const long MaxCodeFileBytes = 512 * 1024;
    private static readonly SolidColorBrush AlignGuideBrush = CreateFrozenBrush("#220EA5E9");

    private readonly HumanTypingEngine _engine = new();
    private readonly DispatcherTimer _caretTimer;
    private readonly DispatcherTimer _shieldWatchdog;
    private readonly DispatcherTimer _lineScannerTimer;
    private readonly DispatcherTimer _keystrokeSnapTimer;
    private readonly DispatcherTimer _settingsSaveTimer;

    private ControlDockWindow? _dock;
    private GlobalHotkeyManager? _hotkeys;
    private PassiveKeyboardMonitor? _keyMonitor;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Drawing.Icon? _trayIconHandle;
    private Typeface? _cachedTypeface;

    private string _latestFullText = string.Empty;
    private string _latestLineText = string.Empty;
    private string _lastRenderedSuffix = string.Empty;

    private bool _caretVisible = true;
    private bool _eraseTypedPrefix = true;
    private bool _singleLineMode = true;
    private bool _autoCaretTrack = true;
    private bool _singleKeyFHotkeys = true;
    private bool _focusLockAutoHide = true;
    private bool _autoHiddenByFocusLoss;
    private bool _isMoveAlignMode;
    private bool _isHiddenByHotkey;
    private bool _isClosed;
    private bool _isModalOpen;
    private bool _settingsDirty;
    private bool _manualFontOverride;
    private bool _manualLineStepOverride;
    private bool _hasLockedLineOnce;
    private bool _isLiveCaretAttached;
    private bool _editorCaretIsIndented;
    private bool _isTestMode;
    private int _scanInFlight;
    private int _scanTickCounter;

    private IntPtr _lastExternalHwnd = IntPtr.Zero;
    private IntPtr _trackedEditorHwnd = IntPtr.Zero;
    private uint _trackedEditorPid;
    private double _editorColumnZeroX = double.NaN;
    private double _currentLineOriginX = double.NaN;
    private double _lastLiveCaretX = double.NaN;

    private double _anchorX = 320;
    private double _anchorY = 260;
    private double _lineStepPx = 20.0;
    private double _backdropOpacity = 0.66;
    private GhostTheme _currentTheme = GhostTheme.CyberCyan;

    private double _guardedMinTopY = double.NegativeInfinity;
    private DateTime _guardUntilUtc = DateTime.MinValue;

    public AppSettings Settings { get; }
    public string LastRenderedSuffix => _lastRenderedSuffix;
    public bool IsLiveCaretAttached => _isLiveCaretAttached;
    public IntPtr LastExternalWindowHwnd => _lastExternalHwnd;
    public bool IsKeyboardHookActive => _keyMonitor?.IsHookActive ?? false;
    public int RegisteredHotkeyCount => _hotkeys?.RegisteredCount ?? 0;
    public int FailedHotkeyCount => _hotkeys?.FailedCount ?? 0;
    internal HumanTypingEngine Engine => _engine;

    public MainWindow(bool testMode = false)
    {
        _isTestMode = testMode;
        Settings = testMode ? new AppSettings() : AppSettings.Load();

        var parsedLang = UiStrings.ParseCode(Settings.LanguageOverride);
        if (parsedLang.HasValue)
            UiStrings.Current = parsedLang.Value;

        InitializeComponent();

        _caretTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        _caretTimer.Tick += (_, _) =>
        {
            _caretVisible = !_caretVisible;
            RenderCurrentCode();
        };

        _shieldWatchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _shieldWatchdog.Tick += OnShieldWatchdogTick;

        _lineScannerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _lineScannerTimer.Tick += OnLineScannerTick;

        // Single debounced timer (replaces overlapping async-void keystroke delays!)
        _keystrokeSnapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(22) };
        _keystrokeSnapTimer.Tick += (_, _) =>
        {
            _keystrokeSnapTimer.Stop();
            if (_isClosed || _isModalOpen || !_isLiveCaretAttached || !_autoCaretTrack || _isMoveAlignMode || _isHiddenByHotkey || _isTestMode)
                return;
            _ = RunCodeLineSearchAsync(deepTreeScan: false, forceSnap: false, reanchorOrigin: false, allowMouseFallback: false, showResultToast: false);
        };

        // Debounced settings persistence so slider drags never thrash disk I/O
        _settingsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _settingsSaveTimer.Tick += (_, _) =>
        {
            _settingsSaveTimer.Stop();
            FlushPendingSettingsSave();
        };

        _engine.TextChanged += OnEngineTextChanged;
        _engine.RunningStateChanged += OnRunningStateChanged;
        _engine.WaitingStateChanged += OnWaitingStateChanged;
        _engine.LineAdvanced += OnLineAdvanced;
        _engine.BlankEnterMovedDown += OnBlankEnterMovedDown;
        _engine.CodeCompleted += () => _dock?.ShowToast(UiStrings.ToastCompleted);

        Loaded += OnLoaded;
        Closed += OnClosed;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        Win32Helper.HideFromAltTab(this);
        var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
        if (!ok) Hide();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Win32Helper.HideFromAltTab(this);
        var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
        if (!ok)
        {
            Hide();
            if (!_isTestMode)
            {
                MessageBox.Show(UiStrings.ShieldFailMessage, UiStrings.ShieldFailTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                CloseApplication();
            }
            return;
        }

        Win32Helper.SetClickThrough(this, true);
        _shieldWatchdog.Start();

        // Restore persisted user preferences
        ApplyPersistedSettings();
        UpdateWindowGeometryForMode();

        if (_isTestMode)
            return;

        _dock = new ControlDockWindow(this);
        _dock.Show();

        RebuildGlobalHotkeys(_singleKeyFHotkeys);

        _keyMonitor = new PassiveKeyboardMonitor(Dispatcher);
        _keyMonitor.EnterPressed += OnUserEnterPressed;
        _keyMonitor.TypingKeyPressed += OnUserTypingKeyPressed;
        _keyMonitor.BackspacePressed += OnUserBackspacePressed;

        LoadInitialCode();
        InitializeTrayIcon();
        _caretTimer.Start();
        _lineScannerTimer.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _ = RunCodeLineSearchAsync(deepTreeScan: true, forceSnap: true, reanchorOrigin: true, allowMouseFallback: false, showResultToast: false);
        _dock.ShowToast(UiStrings.ToastSearchingStartup);
    }

    private void InitializeTrayIcon()
    {
        if (_isTestMode || _trayIcon != null) return;
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                _trayIconHandle = System.Drawing.Icon.ExtractAssociatedIcon(exePath);

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = _trayIconHandle ?? System.Drawing.SystemIcons.Application,
                Text = "GhostCodeOverlay — OBS Shield (0x11)",
                Visible = true
            };
            _trayIcon.MouseClick += (_, args) =>
            {
                if (args.Button == System.Windows.Forms.MouseButtons.Left)
                    Dispatcher.BeginInvoke(RestoreFromTray);
            };
            RebuildTrayMenu();
        }
        catch { }
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon == null) return;
        try
        {
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add(UiStrings.TrayShowHide, null, (_, _) => Dispatcher.BeginInvoke(ToggleMasterVisibility));
            menu.Items.Add(UiStrings.TrayDockToggle, null, (_, _) => Dispatcher.BeginInvoke(() => _dock?.ToggleDockVisibility()));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(UiStrings.TrayVerify, null, (_, _) => Dispatcher.BeginInvoke(OpenVerificationAction));
            menu.Items.Add(UiStrings.TrayEdit, null, (_, _) => Dispatcher.BeginInvoke(OpenEditorAction));
            menu.Items.Add(UiStrings.TrayRestart, null, (_, _) => Dispatcher.BeginInvoke(RestartAction));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(UiStrings.CloseButton, null, (_, _) => Dispatcher.BeginInvoke(CloseApplication));

            var oldMenu = _trayIcon.ContextMenuStrip;
            _trayIcon.ContextMenuStrip = menu;
            oldMenu?.Dispose();
        }
        catch { }
    }

    private void RestoreFromTray()
    {
        if (_isClosed) return;
        if (_isHiddenByHotkey)
            ToggleMasterVisibility();
        if (_dock != null && !_dock.IsVisible)
            _dock.ToggleDockVisibility();
        _dock?.EnsureVisibleOnMonitor();
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon == null) return;
        try
        {
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip?.Dispose();
            _trayIcon.Dispose();
        }
        catch { }
        finally
        {
            _trayIcon = null;
            try { _trayIconHandle?.Dispose(); } catch { }
            _trayIconHandle = null;
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_isClosed) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_isClosed) return;
            Win32Helper.EnsureCaptureExclusionActive(this);
            UpdateDynamicWrapBounds();
            _dock?.EnsureVisibleOnMonitor();
        });
    }

    private void ApplyPersistedSettings()
    {
        _eraseTypedPrefix = Settings.EraseTypedPrefix;
        _singleLineMode = Settings.SingleLineMode;
        _autoCaretTrack = Settings.AutoCaretTrack;
        _singleKeyFHotkeys = Settings.SingleKeyFHotkeys;
        _focusLockAutoHide = Settings.FocusLockAutoHide;
        _manualFontOverride = Settings.ManualFontOverride;
        _manualLineStepOverride = Settings.ManualLineStepOverride;
        _lineStepPx = Settings.LineStepPx;
        _backdropOpacity = Settings.BackdropOpacity;
        _currentTheme = (GhostTheme)Math.Clamp(Settings.ThemeId, 0, 3);

        _engine.SpeedMultiplier = Settings.SpeedMultiplier;
        _engine.FlowMode = Settings.LineWaitMode ? TypingFlowMode.LineByLineWait : TypingFlowMode.Continuous;
        _engine.AutoAdvanceWhenLineTyped = Settings.AutoAdvanceWhenTyped;
        _engine.RealisticTyposEnabled = Settings.RealisticTypos;
        _engine.LoopEnabled = Settings.LoopEnabled;
        _engine.InstantLineReveal = Settings.InstantLineReveal;

        CodeTextBlock.FontSize = Settings.FontSize;
        CodeTextBlock.LineHeight = Settings.LineStepPx;
        ApplyCodeOpacityVisual(Settings.CodeOpacity);
        ApplyBackdropVisual();
        RefreshLocalizedText();
    }

    private bool IsBlockedByFocusLock()
    {
        if (_isTestMode || !_focusLockAutoHide || !_hasLockedLineOnce || _trackedEditorPid == 0)
            return false;

        return _autoHiddenByFocusLoss || !CaretTracker.IsForegroundSelfOrTargetProcess(_trackedEditorPid);
    }

    private void OnUserEnterPressed()
    {
        if (_isClosed || _isHiddenByHotkey || _isMoveAlignMode || IsBlockedByFocusLock()) return;
        _engine.NotifyUserEnter();
    }

    private void OnUserTypingKeyPressed(bool isWhitespaceKey)
    {
        if (_isClosed || _isHiddenByHotkey || _isMoveAlignMode || IsBlockedByFocusLock()) return;

        _engine.NotifyUserTypingKey(isWhitespaceKey);
        UpdateStationarySuffixLeft();

        if (_isLiveCaretAttached && _autoCaretTrack && !_isTestMode)
        {
            _keystrokeSnapTimer.Stop();
            _keystrokeSnapTimer.Start();
        }
    }

    private void OnUserBackspacePressed()
    {
        if (_isClosed || _isHiddenByHotkey || _isMoveAlignMode || IsBlockedByFocusLock()) return;

        _engine.NotifyUserBackspace();
        _lastLiveCaretX = double.NaN;
        UpdateStationarySuffixLeft();

        if (_isLiveCaretAttached && _autoCaretTrack && !_isTestMode)
        {
            _keystrokeSnapTimer.Stop();
            _keystrokeSnapTimer.Start();
        }
    }

    private void UpdateStationarySuffixLeft()
    {
        if (!_singleLineMode || !_eraseTypedPrefix) return;

        double baseOrigin = !double.IsNaN(_currentLineOriginX)
            ? _currentLineOriginX
            : (!double.IsNaN(_editorColumnZeroX) ? _editorColumnZeroX : _anchorX);

        string strippedPrefix = ComputeStrippedPrefixString();
        double measuredPrefixWidth = MeasureTextWidth(strippedPrefix);
        double stationaryLeft = baseOrigin + measuredPrefixWidth;

        Left = !double.IsNaN(_lastLiveCaretX)
            ? Math.Max(stationaryLeft, _lastLiveCaretX + CaretGapPx)
            : stationaryLeft;

        UpdateDynamicWrapBounds();
    }

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    public void ScheduleSettingsSave()
    {
        if (_isTestMode || _isClosed) return;
        _settingsDirty = true;
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    public void FlushPendingSettingsSave()
    {
        _settingsSaveTimer.Stop();
        if (_isTestMode || !_settingsDirty) return;
        _settingsDirty = false;
        Settings.Save();
    }

    /// <summary>
    /// Keeps long ghost code lines constrained cleanly to the remaining width of the CURRENT monitor
    /// to the right of Left so long lines wrap cleanly instead of clipping or bleeding onto a second display!
    /// </summary>
    private void UpdateDynamicWrapBounds()
    {
        if (_isClosed) return;
        var (scaleX, scaleY) = CaretTracker.GetDpiScale(this);
        Rect monitorWork = Win32Helper.GetMonitorWorkAreaDip(Left + 40.0, Top + 10.0, scaleX, scaleY);
        double available = Math.Clamp(monitorWork.Right - Left - 20.0, 220.0, 1100.0);
        Width = available;
        GhostPillBorder.MaxWidth = available;
    }

    private void ResetOverlayToAnchor()
    {
        _guardUntilUtc = DateTime.MinValue;
        _guardedMinTopY = double.NegativeInfinity;
        _editorCaretIsIndented = false;
        _lastLiveCaretX = double.NaN;
        _currentLineOriginX = _anchorX;
        Left = _anchorX;
        Top = _anchorY;
        UpdateDynamicWrapBounds();
    }

    private string ComputeStrippedPrefixString()
    {
        string line = _latestLineText;
        if (string.IsNullOrEmpty(line)) return string.Empty;

        int indentEnd = 0;
        while (indentEnd < line.Length && (line[indentEnd] == ' ' || line[indentEnd] == '\t'))
            indentEnd++;

        int typed = _engine.UserTypedCharsOnCurrentLine;
        if (typed > 0)
        {
            if (_editorCaretIsIndented)
            {
                int take = Math.Min(typed, Math.Max(0, line.Length - indentEnd));
                return line.Substring(indentEnd, take);
            }

            int eraseEnd = Math.Min(line.Length, indentEnd + typed);
            return line[..eraseEnd];
        }

        return string.Empty;
    }

    private double MeasureTextWidth(string text)
    {
        if (string.IsNullOrEmpty(text) || _isClosed) return 0.0;

        _cachedTypeface ??= new Typeface(
            CodeTextBlock.FontFamily,
            CodeTextBlock.FontStyle,
            CodeTextBlock.FontWeight,
            CodeTextBlock.FontStretch);

        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text.Replace("\t", "    "),
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            _cachedTypeface,
            CodeTextBlock.FontSize,
            Brushes.White,
            pixelsPerDip);

        return formatted.WidthIncludingTrailingWhitespace;
    }

    private void LoadInitialCode()
    {
        string[] candidatePaths =
        {
            Path.Combine(AppContext.BaseDirectory, "code.txt"),
            Path.Combine(Environment.CurrentDirectory, "code.txt")
        };

        foreach (string path in candidatePaths)
        {
            if (!File.Exists(path)) continue;
            if (TryReadSafeTextFile(path, out string text, out _) && !string.IsNullOrWhiteSpace(text))
            {
                _engine.LoadCode(text, startImmediately: true);
                return;
            }
        }

        string? lastScript = AppSettings.LoadLastScript();
        if (!string.IsNullOrWhiteSpace(lastScript))
        {
            _engine.LoadCode(lastScript, startImmediately: true);
            return;
        }

        _engine.LoadCode(CodePresets.All[0].Content, startImmediately: true);
    }

    internal static bool TryReadSafeTextFile(string path, out string content, out string errorToast)
    {
        content = string.Empty;
        errorToast = UiStrings.ToastFileFailed;

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                return false;

            if (info.Length > MaxCodeFileBytes)
            {
                errorToast = UiStrings.ToastFileTooLarge;
                return false;
            }

            byte[] raw = File.ReadAllBytes(path);
            bool hasUtf16LeBom = raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE;
            bool hasUtf16BeBom = raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF;

            // Only apply the null-byte binary check to non-UTF-16 files so valid UTF-16 source files load cleanly!
            if (!hasUtf16LeBom && !hasUtf16BeBom)
            {
                int probeLen = Math.Min(raw.Length, 4096);
                for (int i = 0; i < probeLen; i++)
                {
                    if (raw[i] == 0)
                    {
                        errorToast = UiStrings.ToastFileBinary;
                        return false;
                    }
                }
            }

            using var ms = new MemoryStream(raw, writable: false);
            using var reader = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            content = reader.ReadToEnd();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OnShieldWatchdogTick(object? sender, EventArgs e)
    {
        if (_isClosed || _isHiddenByHotkey) return;

        var (isProtected, _, _) = Win32Helper.EnsureCaptureExclusionActive(this);
        _dock?.UpdateShieldUi(isProtected);

        if (!isProtected)
        {
            Hide();
            _dock?.SetMasterVisibility(false);
        }
    }

    private void OnLineScannerTick(object? sender, EventArgs e)
    {
        if (_isClosed || _isModalOpen || _isHiddenByHotkey || _isMoveAlignMode) return;

        // Smart Editor Focus Lock: automatically hide ghost overlay and ignore typing whenever
        // the user switches away from their locked code editor to Discord / OBS / Browser / Slack!
        if (_focusLockAutoHide && _hasLockedLineOnce && _trackedEditorPid != 0 && !_isTestMode)
        {
            bool inTargetOrSelf = CaretTracker.IsForegroundSelfOrTargetProcess(_trackedEditorPid);
            if (!inTargetOrSelf)
            {
                if (!_autoHiddenByFocusLoss)
                {
                    _autoHiddenByFocusLoss = true;
                    RenderCurrentCode();
                    _dock?.UpdateFocusPauseUi(true);
                }
                return;
            }

            if (_autoHiddenByFocusLoss)
            {
                _autoHiddenByFocusLoss = false;
                _dock?.UpdateFocusPauseUi(false);
                RenderCurrentCode();
            }
        }

        if (!_autoCaretTrack) return;

        IntPtr ext = CaretTracker.GetForegroundExternalWindow();
        if (ext != IntPtr.Zero)
            _lastExternalHwnd = ext;

        _scanTickCounter++;
        bool deep = !_hasLockedLineOnce && (_scanTickCounter % 10 == 0);
        _ = RunCodeLineSearchAsync(deepTreeScan: deep, forceSnap: false, reanchorOrigin: false, allowMouseFallback: false, showResultToast: false);
    }

    private async Task<bool> RunCodeLineSearchAsync(
        bool deepTreeScan,
        bool forceSnap,
        bool reanchorOrigin,
        bool allowMouseFallback,
        bool showResultToast)
    {
        if (_isClosed || Interlocked.CompareExchange(ref _scanInFlight, 1, 0) != 0)
            return false;

        try
        {
            var (scaleX, scaleY) = CaretTracker.GetDpiScale(this);
            IntPtr preferred = _lastExternalHwnd;

            var result = await Task.Run(() =>
            {
                bool found = CaretTracker.TryFindActiveCodeLine(
                    scaleX, scaleY, preferred, out CodeLineLocation loc, deepTreeScan: deepTreeScan);
                return (found, loc);
            });

            if (_isClosed) return false;

            if (result.found)
            {
                ApplyDetectedCodeLine(result.loc, forceSnap, reanchorOrigin);
                _dock?.UpdateFinderUi(true, result.loc.SourceMethod);
                if (showResultToast)
                    _dock?.ShowToast(UiStrings.ToastLineFound(result.loc.SourceMethod));
                return true;
            }

            if (forceSnap && allowMouseFallback)
            {
                Point mouse = CaretTracker.GetMouseDipPoint(scaleX, scaleY);
                _isLiveCaretAttached = false;
                _editorCaretIsIndented = false;
                _lastLiveCaretX = double.NaN;
                _anchorX = mouse.X;
                _anchorY = Math.Max(0, mouse.Y - (_lineStepPx * 0.45));
                _editorColumnZeroX = _anchorX;
                _currentLineOriginX = _anchorX;
                Left = _anchorX;
                Top = _anchorY;
                _hasLockedLineOnce = true;
                RenderCurrentCode();
                _dock?.UpdateFinderUi(true, UiStrings.CursorSourceWord);
                if (showResultToast)
                    _dock?.ShowToast(UiStrings.ToastMouseSnapped);
                return true;
            }

            if (!_hasLockedLineOnce)
                _dock?.UpdateFinderUi(false, string.Empty);

            if (showResultToast)
                _dock?.ShowToast(UiStrings.ToastClickEditorHint);

            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _scanInFlight, 0);
        }
    }

    public void ApplyDetectedCodeLine(CodeLineLocation loc, bool forceSnap, bool reanchorOrigin)
    {
        if (_isClosed) return;

        if (loc.TargetWindowHwnd != _trackedEditorHwnd)
        {
            _trackedEditorHwnd = loc.TargetWindowHwnd;
            _trackedEditorPid = CaretTracker.GetProcessIdForWindow(loc.TargetWindowHwnd);
            _editorColumnZeroX = loc.LineLeftX;
            _currentLineOriginX = loc.CaretX + CaretGapPx;
            forceSnap = true;
            reanchorOrigin = true;
        }
        else if (reanchorOrigin)
        {
            _editorColumnZeroX = loc.HasExactLineStart ? loc.LineLeftX : loc.CaretX;
            _currentLineOriginX = loc.CaretX + CaretGapPx;
        }
        else if (double.IsNaN(_editorColumnZeroX) || loc.LineLeftX < _editorColumnZeroX)
        {
            if (double.IsNaN(_editorColumnZeroX) || (_editorColumnZeroX - loc.LineLeftX) < 350)
                _editorColumnZeroX = loc.LineLeftX;
        }

        double detectedH = Math.Round(loc.LineHeight);
        if (detectedH >= 13 && detectedH <= 36)
        {
            bool changed = false;
            if (!_manualLineStepOverride && Math.Abs(_lineStepPx - detectedH) >= 1)
            {
                _lineStepPx = detectedH;
                CodeTextBlock.LineHeight = _lineStepPx;
                UpdateWindowGeometryForMode();
                changed = true;
            }
            if (!_manualFontOverride)
            {
                double matchedFont = Math.Clamp(Math.Round(detectedH * 0.86), 12, 24);
                if (Math.Abs(CodeTextBlock.FontSize - matchedFont) >= 1)
                {
                    CodeTextBlock.FontSize = matchedFont;
                    changed = true;
                }
            }
            if (changed)
                _dock?.SyncAutoFontAndStep(CodeTextBlock.FontSize, _lineStepPx);
        }

        if (!reanchorOrigin && DateTime.UtcNow < _guardUntilUtc && loc.LineTopY < _guardedMinTopY)
            return;

        if (loc.LineTopY >= _guardedMinTopY)
        {
            _guardUntilUtc = DateTime.MinValue;
            _guardedMinTopY = double.NegativeInfinity;
        }

        bool switchedToDifferentLine = !_hasLockedLineOnce || reanchorOrigin || Math.Abs(loc.LineTopY - Top) > 5.0;

        if (loc.TypedTextBeforeCaret != null && _eraseTypedPrefix)
        {
            _engine.SyncFromActualEditorTextBeforeCaret(loc.TypedTextBeforeCaret);
        }

        _isLiveCaretAttached = true;

        if (switchedToDifferentLine || double.IsNaN(_currentLineOriginX) || _engine.UserTypedCharsOnCurrentLine == 0)
        {
            bool indentedByCaret = !double.IsNaN(_editorColumnZeroX) && (loc.CaretX > _editorColumnZeroX + 4.0);
            bool indentedByText = !string.IsNullOrEmpty(loc.TypedTextBeforeCaret) &&
                                  (loc.TypedTextBeforeCaret[0] == ' ' || loc.TypedTextBeforeCaret[0] == '\t');
            _editorCaretIsIndented = indentedByCaret || indentedByText;
            _currentLineOriginX = loc.CaretX + CaretGapPx;
        }

        bool caretActuallyMovedRight = loc.CaretX > (_currentLineOriginX - CaretGapPx) + 2.0;
        _lastLiveCaretX = (_engine.UserTypedCharsOnCurrentLine == 0 || caretActuallyMovedRight)
            ? loc.CaretX
            : double.NaN;

        Top = loc.LineTopY;

        if (_singleLineMode && _eraseTypedPrefix)
        {
            UpdateStationarySuffixLeft();
        }
        else
        {
            Left = !double.IsNaN(_editorColumnZeroX) ? _editorColumnZeroX : loc.LineLeftX;
            UpdateDynamicWrapBounds();
        }

        if (!_hasLockedLineOnce || reanchorOrigin || _engine.CurrentLineIndex == 0)
        {
            _anchorX = !double.IsNaN(_editorColumnZeroX) ? _editorColumnZeroX : loc.LineLeftX;
            _anchorY = loc.LineTopY;
        }

        _hasLockedLineOnce = true;
        RenderCurrentCode();
    }

    public void SnapToActiveLineNow(bool allowMouseFallback = true)
    {
        if (_isModalOpen) return;
        _autoHiddenByFocusLoss = false;
        _trackedEditorPid = 0;
        _dock?.UpdateFocusPauseUi(false);
        _guardUntilUtc = DateTime.MinValue;
        _guardedMinTopY = double.NegativeInfinity;
        _ = RunCodeLineSearchAsync(deepTreeScan: true, forceSnap: true, reanchorOrigin: true, allowMouseFallback: allowMouseFallback, showResultToast: true);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _settingsSaveTimer.Stop();
        FlushPendingSettingsSave();
        _keystrokeSnapTimer.Stop();
        _lineScannerTimer.Stop();
        _shieldWatchdog.Stop();
        _caretTimer.Stop();
        _engine.Pause();
        _keyMonitor?.Dispose();
        _hotkeys?.Dispose();
        DisposeTrayIcon();
        try { _dock?.Close(); } catch { }
    }

    public void CloseApplication()
    {
        _settingsSaveTimer.Stop();
        if (!_isTestMode)
        {
            _settingsDirty = false;
            Settings.Save();
        }
        _keyMonitor?.Dispose();
        _hotkeys?.Dispose();
        DisposeTrayIcon();
        Application.Current.Shutdown();
    }

    public void RefreshLocalizedText()
    {
        AlignHintText.Text = UiStrings.AlignHint;
        RebuildTrayMenu();
    }

    private void RebuildGlobalHotkeys(bool includeSingleKeyFKeys)
    {
        _hotkeys?.Dispose();
        _hotkeys = new GlobalHotkeyManager(this);

        uint none = Win32Helper.MOD_NONE;
        uint alt = Win32Helper.MOD_ALT;

        if (includeSingleKeyFKeys)
        {
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F1), ToggleMasterVisibility);
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F2), NextLineManual);
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F3), () => _dock?.ToggleDockVisibility());
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F4), () => SetMoveAlignMode(!_isMoveAlignMode));
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F5), () => SnapToActiveLineNow(allowMouseFallback: true));
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F6), TogglePauseAction);
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F7), () => AdjustSpeed(-0.15));
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F8), () => AdjustSpeed(+0.15));
            _hotkeys.Register(none, (uint)KeyInterop.VirtualKeyFromKey(Key.F10), CloseApplication);
        }

        // IDE-safe Alt + letter shortcuts (ALWAYS registered even when bare F1–F10 are disabled!)
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.H), ToggleMasterVisibility);
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.F), () => SnapToActiveLineNow(allowMouseFallback: true));
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.P), TogglePauseAction);
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.B), PreviousLineManual);
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.N), NextLineManual);
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.G), () => SetMoveAlignMode(!_isMoveAlignMode));
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.D), () => _dock?.ToggleDockVisibility());
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.R), RestartAction);
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.V), LoadFromClipboard);
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.Q), CloseApplication);

        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.Up), () => NudgePosition(0, -1));
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.Down), () => NudgePosition(0, +1));
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.Left), () => NudgePosition(-1, 0));
        _hotkeys.Register(alt, (uint)KeyInterop.VirtualKeyFromKey(Key.Right), () => NudgePosition(+1, 0));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isMoveAlignMode) return;

        switch (e.Key)
        {
            case Key.Up: NudgePosition(0, -1); e.Handled = true; break;
            case Key.Down: NudgePosition(0, +1); e.Handled = true; break;
            case Key.Left: NudgePosition(-1, 0); e.Handled = true; break;
            case Key.Right: NudgePosition(+1, 0); e.Handled = true; break;
            case Key.Enter:
            case Key.Escape:
                SetMoveAlignMode(false);
                e.Handled = true;
                break;
        }
    }

    public void SetMoveAlignMode(bool enable)
    {
        if (_isModalOpen && enable) return;
        _isMoveAlignMode = enable;
        _dock?.UpdateMoveState(enable);

        if (enable)
        {
            _isLiveCaretAttached = false;
            _lastLiveCaretX = double.NaN;
            Win32Helper.SetClickThrough(this, false);
            AlignGuideBorder.Background = AlignGuideBrush;
            AlignGuideBorder.BorderThickness = new Thickness(1);
            AlignHintBadge.Visibility = Visibility.Visible;
            Activate();
            _dock?.ShowToast(UiStrings.ToastMoveOn);
        }
        else
        {
            _guardUntilUtc = DateTime.MinValue;
            _guardedMinTopY = double.NegativeInfinity;
            _anchorX = Left;
            _anchorY = Top;
            _editorColumnZeroX = Left;
            _currentLineOriginX = Left;
            _hasLockedLineOnce = true;
            AlignGuideBorder.Background = Brushes.Transparent;
            AlignGuideBorder.BorderThickness = new Thickness(0);
            AlignHintBadge.Visibility = Visibility.Collapsed;
            Win32Helper.SetClickThrough(this, true);
            UpdateDynamicWrapBounds();
            RenderCurrentCode();
            _dock?.ShowToast(UiStrings.ToastMoveLocked);
        }
    }

    private void NudgePosition(double dx, double dy)
    {
        if (_isModalOpen) return;
        Left += dx;
        Top += dy;
        _anchorX = Left;
        _anchorY = Top;
        if (!double.IsNaN(_editorColumnZeroX)) _editorColumnZeroX += dx;
        if (!double.IsNaN(_currentLineOriginX)) _currentLineOriginX += dx;
        UpdateDynamicWrapBounds();
    }

    private void AlignSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isMoveAlignMode) return;
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
            _anchorX = Left;
            _anchorY = Top;
            _editorColumnZeroX = Left;
            _currentLineOriginX = Left;
            UpdateDynamicWrapBounds();
        }
    }

    private async void OnBlankEnterMovedDown()
    {
        try
        {
            if (!_singleLineMode || _isClosed) return;
            await StepDownGuardedAsync(1);
        }
        catch { }
    }

    private async void OnLineAdvanced(int newLineIndex, int linesStepped)
    {
        try
        {
            if (_isClosed) return;

            _dock?.UpdateStatus(
                newLineIndex + 1,
                _engine.TotalLines,
                _engine.IsWaitingForNextLine,
                _engine.UserTypedCharsOnCurrentLine,
                _engine.CurrentLineRequiredChars,
                _engine.AutoAdvanceWhenLineTyped);

            if (!_singleLineMode) return;

            if (newLineIndex == 0 && linesStepped == 0)
            {
                _guardUntilUtc = DateTime.MinValue;
                _guardedMinTopY = double.NegativeInfinity;
                _editorCaretIsIndented = false;
                _lastLiveCaretX = double.NaN;
                _currentLineOriginX = _anchorX + (_isLiveCaretAttached ? CaretGapPx : 0);
                Left = _currentLineOriginX;
                Top = _anchorY;
                UpdateDynamicWrapBounds();
                return;
            }

            if (linesStepped < 0)
            {
                _guardUntilUtc = DateTime.MinValue;
                _guardedMinTopY = double.NegativeInfinity;
                _editorCaretIsIndented = false;
                _lastLiveCaretX = double.NaN;
                Top = Math.Max(0, Top - (_lineStepPx * Math.Abs(linesStepped)));
                if (!double.IsNaN(_editorColumnZeroX))
                {
                    _currentLineOriginX = _editorColumnZeroX + (_isLiveCaretAttached ? CaretGapPx : 0);
                    Left = _currentLineOriginX;
                }
                UpdateDynamicWrapBounds();
                return;
            }

            await StepDownGuardedAsync(Math.Max(1, linesStepped));
        }
        catch { }
    }

    private async Task StepDownGuardedAsync(int linesStepped)
    {
        double previousTop = Top;
        double expectedTop = previousTop + (_lineStepPx * linesStepped);

        _guardedMinTopY = previousTop + (_lineStepPx * 0.55);
        _guardUntilUtc = DateTime.UtcNow.AddMilliseconds(2500);
        _editorCaretIsIndented = false;
        _lastLiveCaretX = double.NaN;
        Top = expectedTop;

        if (!double.IsNaN(_editorColumnZeroX))
        {
            _currentLineOriginX = _editorColumnZeroX + (_isLiveCaretAttached ? CaretGapPx : 0);
            Left = _currentLineOriginX;
        }

        if (_isTestMode) return;

        await Task.Delay(80);
        if (!_isClosed && _autoCaretTrack)
        {
            await RunCodeLineSearchAsync(deepTreeScan: false, forceSnap: true, reanchorOrigin: false, allowMouseFallback: false, showResultToast: false);
        }
    }

    private void OnEngineTextChanged(string fullText, string currentLineText, double progress)
    {
        _latestFullText = fullText;
        _latestLineText = currentLineText;
        _caretVisible = true;

        // Keep stationary Left synced even when a fast typist types ahead of the ghost animation!
        if (_singleLineMode && _eraseTypedPrefix && _engine.UserTypedCharsOnCurrentLine > 0)
            UpdateStationarySuffixLeft();

        RenderCurrentCode();
        _dock?.UpdateProgressAndPreview(progress, _engine.NextUpcomingLinePreview);
        if (!_singleLineMode)
            CodeScrollViewer.ScrollToEnd();
    }

    private void OnRunningStateChanged(bool running) => _dock?.UpdatePlayPause(running);

    private void OnWaitingStateChanged(bool isWaiting, int typedChars, int targetChars)
    {
        _dock?.UpdateStatus(
            _engine.CurrentLineIndex + 1,
            _engine.TotalLines,
            isWaiting,
            typedChars,
            targetChars,
            _engine.AutoAdvanceWhenLineTyped);

        RenderCurrentCode();
    }

    private void RenderCurrentCode()
    {
        if (_isClosed) return;

        string textToDraw = _singleLineMode ? _latestLineText : _latestFullText;
        if (!_engine.IsRunning && string.IsNullOrEmpty(textToDraw))
        {
            CodeTextBlock.Inlines.Clear();
            GhostPillBorder.Visibility = Visibility.Collapsed;
            _lastRenderedSuffix = string.Empty;
            return;
        }

        int eraseCount = _eraseTypedPrefix ? _engine.UserTypedCharsOnCurrentLine : 0;
        bool stripPrefix = _singleLineMode && _eraseTypedPrefix;

        _lastRenderedSuffix = SyntaxHighlighter.Render(
            CodeTextBlock.Inlines,
            textToDraw,
            showLineNumbers: false,
            caretVisible: _caretVisible,
            isWaitingForNextLine: _engine.IsWaitingForNextLine,
            eraseTypedCharsOnActiveLine: eraseCount,
            erasePreviousCompletedLines: _eraseTypedPrefix && !_singleLineMode,
            stripErasedPrefix: stripPrefix,
            stripLeadingIndentOnActiveLine: stripPrefix && _editorCaretIsIndented,
            theme: _currentTheme);

        bool hasVisibleContent = !_autoHiddenByFocusLoss && (!string.IsNullOrEmpty(_lastRenderedSuffix) || _engine.IsWaitingForNextLine);
        GhostPillBorder.Visibility = hasVisibleContent ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateWindowGeometryForMode()
    {
        if (_singleLineMode)
        {
            SizeToContent = SizeToContent.Height;
            CodeScrollViewer.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Hidden;
            MaxHeight = Math.Max(140, _lineStepPx * 5);
            UpdateDynamicWrapBounds();
        }
        else
        {
            SizeToContent = SizeToContent.Manual;
            Height = 460;
            MaxHeight = 900;
            CodeScrollViewer.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto;
            UpdateDynamicWrapBounds();
        }
    }

    public void TogglePauseAction()
    {
        if (_isModalOpen) return;
        _engine.TogglePause();
        _dock?.ShowToast(_engine.IsRunning ? UiStrings.ToastResumed : UiStrings.ToastPaused);
    }

    public void PreviousLineManual()
    {
        if (_isModalOpen) return;
        if (_engine.StepPreviousLineManual())
            _dock?.ShowToast(UiStrings.ToastPrevLine);
    }

    public void NextLineManual()
    {
        if (_isModalOpen) return;
        _engine.AdvanceNextLineManual();
    }

    public void RestartAction()
    {
        if (_isModalOpen) return;
        ResetOverlayToAnchor();
        _engine.Restart(startImmediately: true);
        _dock?.ShowToast(UiStrings.ToastRestarted);
    }

    public void ToggleMasterVisibility()
    {
        if (_isModalOpen) return;
        if (_isHiddenByHotkey)
        {
            _isHiddenByHotkey = false;
            var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
            if (!ok) return;
            Show();
            Win32Helper.ApplyCaptureExclusion(this);
            Win32Helper.SetClickThrough(this, !_isMoveAlignMode);
            _dock?.SetMasterVisibility(true);
            _dock?.ShowToast(UiStrings.ToastVisibleShielded);
        }
        else
        {
            _isHiddenByHotkey = true;
            Hide();
            _dock?.SetMasterVisibility(false);
        }
    }

    public void AdjustSpeed(double delta)
    {
        double next = Math.Clamp(Math.Round(_engine.SpeedMultiplier + delta, 2), 0.20, 3.0);
        SetSpeed(next);
        _dock?.SyncSpeed(next);
        _dock?.ShowToast(UiStrings.ToastSpeed(next));
    }

    public void SetSpeed(double speed)
    {
        double clamped = Math.Clamp(speed, 0.20, 3.0);
        _engine.SpeedMultiplier = clamped;
        Settings.SpeedMultiplier = clamped;
        ScheduleSettingsSave();
    }

    private void ApplyCodeOpacityVisual(double opacity)
    {
        double clamped = Math.Clamp(opacity, 0.20, 1.0);
        CodeTextBlock.Opacity = clamped;
    }

    private void ApplyBackdropVisual()
    {
        var baseColor = SyntaxHighlighter.GetPalette(_currentTheme).PillBaseColor;
        byte alpha = (byte)Math.Round(Math.Clamp(_backdropOpacity, 0.0, 0.92) * 255);
        if (alpha == 0)
        {
            GhostPillBorder.Background = Brushes.Transparent;
        }
        else
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            brush.Freeze();
            GhostPillBorder.Background = brush;
        }
    }

    public void SetCodeOpacity(double opacity)
    {
        double clamped = Math.Clamp(opacity, 0.20, 1.0);
        ApplyCodeOpacityVisual(clamped);
        Settings.CodeOpacity = clamped;
        ScheduleSettingsSave();
    }

    public void SetBackdropOpacity(double opacity)
    {
        _backdropOpacity = Math.Clamp(opacity, 0.0, 0.92);
        ApplyBackdropVisual();
        Settings.BackdropOpacity = _backdropOpacity;
        ScheduleSettingsSave();
    }

    public void SetTheme(GhostTheme theme)
    {
        _currentTheme = theme;
        ApplyBackdropVisual();
        RenderCurrentCode();
        Settings.ThemeId = (int)theme;
        ScheduleSettingsSave();
    }

    public void SetFontSizeManual(double fontSize)
    {
        _manualFontOverride = true;
        double clamped = Math.Clamp(fontSize, 10, 28);
        CodeTextBlock.FontSize = clamped;
        UpdateStationarySuffixLeft();
        Settings.FontSize = clamped;
        Settings.ManualFontOverride = true;
        ScheduleSettingsSave();
    }

    public void SetLineStepManual(double stepPx)
    {
        _manualLineStepOverride = true;
        _lineStepPx = Math.Clamp(stepPx, 12, 42);
        CodeTextBlock.LineHeight = _lineStepPx;
        UpdateWindowGeometryForMode();
        Settings.LineStepPx = _lineStepPx;
        Settings.ManualLineStepOverride = true;
        ScheduleSettingsSave();
    }

    public void ResetAutoFontAndLineStep()
    {
        _manualFontOverride = false;
        _manualLineStepOverride = false;
        Settings.ManualFontOverride = false;
        Settings.ManualLineStepOverride = false;
        ScheduleSettingsSave();
        _dock?.ShowToast(UiStrings.ToastAutoFontRestored);
        if (!_isTestMode)
            _ = RunCodeLineSearchAsync(deepTreeScan: false, forceSnap: false, reanchorOrigin: false, allowMouseFallback: false, showResultToast: false);
    }

    public void ResetDefaultsToFactory()
    {
        var defaults = new AppSettings { LanguageOverride = Settings.LanguageOverride };
        Settings.SpeedMultiplier = defaults.SpeedMultiplier;
        Settings.CodeOpacity = defaults.CodeOpacity;
        Settings.BackdropOpacity = defaults.BackdropOpacity;
        Settings.FontSize = defaults.FontSize;
        Settings.LineStepPx = defaults.LineStepPx;
        Settings.ThemeId = defaults.ThemeId;
        Settings.ManualFontOverride = false;
        Settings.ManualLineStepOverride = false;
        Settings.EraseTypedPrefix = defaults.EraseTypedPrefix;
        Settings.SingleLineMode = defaults.SingleLineMode;
        Settings.AutoCaretTrack = defaults.AutoCaretTrack;
        Settings.LineWaitMode = defaults.LineWaitMode;
        Settings.AutoAdvanceWhenTyped = defaults.AutoAdvanceWhenTyped;
        Settings.RealisticTypos = defaults.RealisticTypos;
        Settings.LoopEnabled = defaults.LoopEnabled;
        Settings.SingleKeyFHotkeys = defaults.SingleKeyFHotkeys;
        Settings.FocusLockAutoHide = defaults.FocusLockAutoHide;
        Settings.InstantLineReveal = defaults.InstantLineReveal;

        ApplyPersistedSettings();
        UpdateWindowGeometryForMode();
        if (!_isTestMode)
            RebuildGlobalHotkeys(_singleKeyFHotkeys);
        _dock?.ReloadSettingsIntoControls(Settings);
        ScheduleSettingsSave();
        RenderCurrentCode();
        _dock?.ShowToast(UiStrings.ToastDefaultsRestored);
    }

    public void ApplyOptions(
        bool eraseTypedPrefix,
        bool singleLineMode,
        bool autoCaretTrack,
        bool lineWaitMode,
        bool autoAdvanceTyped,
        bool typos,
        bool loop,
        bool singleKeyFHotkeys,
        bool focusLockAutoHide = true,
        bool instantLineReveal = false)
    {
        bool modeChanged = _singleLineMode != singleLineMode;
        bool eraseChanged = _eraseTypedPrefix != eraseTypedPrefix;
        bool fKeysChanged = _singleKeyFHotkeys != singleKeyFHotkeys;

        _eraseTypedPrefix = eraseTypedPrefix;
        _singleLineMode = singleLineMode;
        _autoCaretTrack = autoCaretTrack;
        _singleKeyFHotkeys = singleKeyFHotkeys;
        _focusLockAutoHide = focusLockAutoHide;

        if (!focusLockAutoHide && _autoHiddenByFocusLoss)
        {
            _autoHiddenByFocusLoss = false;
            _dock?.UpdateFocusPauseUi(false);
        }

        if (!autoCaretTrack)
        {
            _isLiveCaretAttached = false;
            _lastLiveCaretX = double.NaN;
        }

        _engine.AutoAdvanceWhenLineTyped = autoAdvanceTyped;
        _engine.RealisticTyposEnabled = typos;
        _engine.LoopEnabled = loop;
        _engine.InstantLineReveal = instantLineReveal;
        _engine.SetFlowMode(lineWaitMode ? TypingFlowMode.LineByLineWait : TypingFlowMode.Continuous);

        if (fKeysChanged && !_isTestMode)
            RebuildGlobalHotkeys(singleKeyFHotkeys);

        if (modeChanged)
        {
            UpdateWindowGeometryForMode();
            ResetOverlayToAnchor();
        }
        else if (eraseChanged)
        {
            if (_singleLineMode && _eraseTypedPrefix)
            {
                UpdateStationarySuffixLeft();
            }
            else
            {
                Left = !double.IsNaN(_editorColumnZeroX) ? _editorColumnZeroX : _anchorX;
                UpdateDynamicWrapBounds();
            }
        }

        Settings.EraseTypedPrefix = eraseTypedPrefix;
        Settings.SingleLineMode = singleLineMode;
        Settings.AutoCaretTrack = autoCaretTrack;
        Settings.LineWaitMode = lineWaitMode;
        Settings.AutoAdvanceWhenTyped = autoAdvanceTyped;
        Settings.RealisticTypos = typos;
        Settings.LoopEnabled = loop;
        Settings.SingleKeyFHotkeys = singleKeyFHotkeys;
        Settings.FocusLockAutoHide = focusLockAutoHide;
        Settings.InstantLineReveal = instantLineReveal;
        ScheduleSettingsSave();

        RenderCurrentCode();
    }

    public void LoadFromClipboard()
    {
        if (_isModalOpen) return;
        try
        {
            if (!Clipboard.ContainsText())
            {
                _dock?.ShowToast(UiStrings.ToastClipboardEmpty);
                return;
            }
            string text = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text))
            {
                _dock?.ShowToast(UiStrings.ToastClipboardEmpty);
                return;
            }

            ResetOverlayToAnchor();
            if (!_isTestMode) AppSettings.SaveLastScript(text);
            _engine.LoadCode(text, startImmediately: true);
            _dock?.ShowToast(UiStrings.ToastClipboardLoaded);
        }
        catch
        {
            _dock?.ShowToast(UiStrings.ToastClipboardFailed);
        }
    }

    public void LoadFromFile(string path)
    {
        if (_isModalOpen) return;
        if (!TryReadSafeTextFile(path, out string text, out string errorToast))
        {
            _dock?.ShowToast(errorToast);
            return;
        }

        ResetOverlayToAnchor();
        if (!_isTestMode) AppSettings.SaveLastScript(text);
        _engine.LoadCode(text, startImmediately: true);
        _dock?.ShowToast(UiStrings.ToastFileLoaded(Path.GetFileName(path)));
    }

    public void OpenVerificationAction()
    {
        if (_isModalOpen) return;
        _isModalOpen = true;
        bool wasRunning = _engine.IsRunning;
        _engine.Pause();

        if (_keyMonitor != null) _keyMonitor.IsSuspended = true;
        try
        {
            var verifyWin = new VerificationWindow(this, _dock);
            verifyWin.ShowDialog();
        }
        finally
        {
            if (_keyMonitor != null) _keyMonitor.IsSuspended = false;
            _isModalOpen = false;
            if (wasRunning && !_isClosed) _engine.Resume();
        }
    }

    public void OpenEditorAction()
    {
        if (_isModalOpen) return;
        _isModalOpen = true;
        bool wasRunning = _engine.IsRunning;
        _engine.Pause();

        // Suspend global passive keyboard hook while typing inside our own CodeEditorWindow modal!
        if (_keyMonitor != null) _keyMonitor.IsSuspended = true;
        try
        {
            var editor = new CodeEditorWindow(_engine.SourceCode);
            if (editor.ShowDialog() == true && !string.IsNullOrEmpty(editor.ResultingCode))
            {
                ResetOverlayToAnchor();
                if (!_isTestMode) AppSettings.SaveLastScript(editor.ResultingCode);
                _engine.LoadCode(editor.ResultingCode, startImmediately: true);
                _dock?.ShowToast(UiStrings.ToastNewCode);
            }
            else if (wasRunning && !_isClosed)
            {
                _engine.Resume();
            }
        }
        finally
        {
            if (_keyMonitor != null) _keyMonitor.IsSuspended = false;
            _isModalOpen = false;
        }
    }
}
