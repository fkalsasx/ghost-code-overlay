using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GhostCodeOverlay.Native;
using GhostCodeOverlay.Services;

namespace GhostCodeOverlay;

public partial class ControlDockWindow : Window
{
    private readonly MainWindow _overlay;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _shieldWatchdog;
    private bool _ready;
    private bool _isHiddenByUser;
    private bool _lastFinderLocked;
    private string _lastFinderMethod = string.Empty;

    public ControlDockWindow(MainWindow overlay)
    {
        InitializeComponent();
        _overlay = overlay;

        foreach (var (_, name) in SyntaxHighlighter.AllThemes)
            ThemeCombo.Items.Add(name);

        foreach (var (_, _, displayName) in UiStrings.AllLanguages)
            LanguageCombo.Items.Add(displayName);

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));
        };

        _shieldWatchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _shieldWatchdog.Tick += (_, _) =>
        {
            if (_isHiddenByUser) return;
            var (ok, _, _) = Win32Helper.EnsureCaptureExclusionActive(this);
            if (!ok) Hide();
        };

        Loaded += OnLoaded;
        Closed += (_, _) =>
        {
            _shieldWatchdog.Stop();
            _toastTimer.Stop();
        };
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                _overlay.LoadFromFile(files[0]);
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32Helper.HideFromAltTab(this);
        Win32Helper.SetNoActivate(this, true);
        var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
        if (!ok) Hide();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Win32Helper.HideFromAltTab(this);
        Win32Helper.SetNoActivate(this, true);
        var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
        UpdateShieldUi(ok);
        if (!ok)
        {
            Hide();
            return;
        }

        _shieldWatchdog.Start();
        LoadInitialSettingsIntoControls(_overlay.Settings);
        ApplyLanguage();
        RestoreOrPositionTopRight(_overlay.Settings);
        _ready = true;
    }

    private void LoadInitialSettingsIntoControls(AppSettings s)
    {
        SpeedSlider.Value = Math.Clamp(s.SpeedMultiplier, SpeedSlider.Minimum, SpeedSlider.Maximum);
        SpeedBadge.Text = $"{SpeedSlider.Value:0.00}x";
        SpeedValText.Text = $"{SpeedSlider.Value:0.00}x";

        OpacitySlider.Value = Math.Clamp(s.CodeOpacity, OpacitySlider.Minimum, OpacitySlider.Maximum);
        OpacityValText.Text = $"{(int)Math.Round(OpacitySlider.Value * 100)}%";

        BackdropSlider.Value = Math.Clamp(s.BackdropOpacity, BackdropSlider.Minimum, BackdropSlider.Maximum);
        BackdropValText.Text = $"{(int)Math.Round(BackdropSlider.Value * 100)}%";

        FontSlider.Value = Math.Clamp(s.FontSize, FontSlider.Minimum, FontSlider.Maximum);
        FontValText.Text = $"{Math.Round(FontSlider.Value):0}px";

        LineStepSlider.Value = Math.Clamp(s.LineStepPx, LineStepSlider.Minimum, LineStepSlider.Maximum);
        LineStepValText.Text = $"{Math.Round(LineStepSlider.Value):0}px";

        ThemeCombo.SelectedIndex = Math.Clamp(s.ThemeId, 0, Math.Max(0, ThemeCombo.Items.Count - 1));
        LanguageCombo.SelectedIndex = Math.Clamp((int)UiStrings.Current, 0, Math.Max(0, LanguageCombo.Items.Count - 1));

        EraseTypedCheck.IsChecked = s.EraseTypedPrefix;
        SingleLineCheck.IsChecked = s.SingleLineMode;
        AutoCaretCheck.IsChecked = s.AutoCaretTrack;
        LineWaitCheck.IsChecked = s.LineWaitMode;
        AutoAdvanceCheck.IsChecked = s.AutoAdvanceWhenTyped;
        AutoAdvanceCheck.IsEnabled = s.LineWaitMode;
        TypoCheck.IsChecked = s.RealisticTypos;
        LoopCheck.IsChecked = s.LoopEnabled;
        SingleKeyFCheck.IsChecked = s.SingleKeyFHotkeys;
    }

    private void RestoreOrPositionTopRight(AppSettings s)
    {
        double vsLeft = SystemParameters.VirtualScreenLeft;
        double vsTop = SystemParameters.VirtualScreenTop;
        double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
        double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;

        if (s.DockLeft.HasValue && s.DockTop.HasValue
            && s.DockLeft.Value >= vsLeft - 40 && s.DockLeft.Value <= vsRight - 80
            && s.DockTop.Value >= vsTop && s.DockTop.Value <= vsBottom - 40)
        {
            Left = s.DockLeft.Value;
            Top = s.DockTop.Value;
            return;
        }

        var wa = SystemParameters.WorkArea;
        Left = Math.Max(12, wa.Right - ActualWidth - 16);
        Top = wa.Top + 12;
    }

    private void ClampInsideWorkArea()
    {
        UpdateLayout();
        var wa = SystemParameters.WorkArea;
        if (Top + ActualHeight > wa.Bottom - 8)
            Top = Math.Max(wa.Top + 8, wa.Bottom - ActualHeight - 8);
        if (Left + ActualWidth > wa.Right - 8)
            Left = Math.Max(wa.Left + 8, wa.Right - ActualWidth - 8);
    }

    public void ApplyLanguage()
    {
        bool fKeys = SingleKeyFCheck.IsChecked == true;
        ShieldText.Text = UiStrings.ShieldActive;
        ShieldBadge.ToolTip = UiStrings.ShieldTooltip;
        UpdateFinderUi(_lastFinderLocked, _lastFinderMethod);
        SnapBtn.Content = fKeys ? UiStrings.SnapButton : UiStrings.SnapButtonAlt;
        MoveToggle.Content = fKeys ? UiStrings.MoveButton : UiStrings.MoveButtonAlt;
        VerifyBtn.Content = UiStrings.VerifyButton;
        EditCodeBtn.Content = UiStrings.CodeButton;
        CloseBtn.Content = UiStrings.CloseButton;

        SpeedTitleText.Text = UiStrings.SpeedLabel;
        OpacityTitleText.Text = UiStrings.OpacityLabel;
        BackdropTitleText.Text = UiStrings.BackdropLabel;
        FontTitleText.Text = UiStrings.FontLabel;
        LineStepTitleText.Text = UiStrings.LineStepLabel;
        ThemeTitleText.Text = UiStrings.ThemeLabel;
        LanguageTitleText.Text = UiStrings.LanguageLabel;
        NextLinePrefixText.Text = UiStrings.NextLinePrefix;

        EraseTypedCheck.Content = UiStrings.EraseTypedOpt;
        SingleLineCheck.Content = UiStrings.SingleLineOpt;
        AutoCaretCheck.Content = UiStrings.AutoCaretOpt;
        LineWaitCheck.Content = UiStrings.LineWaitOpt;
        AutoAdvanceCheck.Content = UiStrings.AutoAdvanceOpt;
        TypoCheck.Content = UiStrings.TypoOpt;
        LoopCheck.Content = UiStrings.LoopOpt;
        SingleKeyFCheck.Content = UiStrings.SingleKeyFOpt;

        HotkeysSummaryText.Text = fKeys ? UiStrings.HotkeysSummaryF : UiStrings.HotkeysSummaryAlt;
        TopLangBtn.Content = UiStrings.LangPillLabel;

        bool prevReady = _ready;
        _ready = false;
        LanguageCombo.SelectedIndex = (int)UiStrings.Current;
        _ready = prevReady;

        _overlay.RefreshLocalizedText();
    }

    private void LangCycle_Click(object sender, RoutedEventArgs e)
    {
        UiStrings.CycleLanguage();
        _overlay.Settings.LanguageOverride = UiStrings.CurrentCode.ToLowerInvariant();
        _overlay.Settings.Save();
        ApplyLanguage();
        ShowToast(UiStrings.CurrentDisplayName);
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || LanguageCombo.SelectedIndex < 0) return;
        UiStrings.Current = (AppLanguage)LanguageCombo.SelectedIndex;
        _overlay.Settings.LanguageOverride = UiStrings.CurrentCode.ToLowerInvariant();
        _overlay.Settings.Save();
        ApplyLanguage();
        ShowToast(UiStrings.CurrentDisplayName);
    }

    public void UpdateShieldUi(bool ok)
    {
        ShieldDot.Fill = (Brush)new BrushConverter().ConvertFromString(ok ? "#4ADE80" : "#F87171")!;
        ShieldText.Text = ok ? UiStrings.ShieldActive : UiStrings.ShieldOff;
        ShieldText.Foreground = (Brush)new BrushConverter().ConvertFromString(ok ? "#86EFAC" : "#FCA5A5")!;
    }

    public void UpdateFinderUi(bool locked, string sourceMethod)
    {
        _lastFinderLocked = locked;
        _lastFinderMethod = sourceMethod;

        if (locked)
        {
            FinderBadge.Background = (Brush)new BrushConverter().ConvertFromString("#2A10B981")!;
            FinderBadge.BorderBrush = (Brush)new BrushConverter().ConvertFromString("#7734D399")!;
            FinderText.Text = $"🎯 {sourceMethod}";
            FinderText.Foreground = (Brush)new BrushConverter().ConvertFromString("#6EE7B7")!;
        }
        else
        {
            FinderBadge.Background = (Brush)new BrushConverter().ConvertFromString("#26F59E0B")!;
            FinderBadge.BorderBrush = (Brush)new BrushConverter().ConvertFromString("#77F59E0B")!;
            FinderText.Text = UiStrings.Searching;
            FinderText.Foreground = (Brush)new BrushConverter().ConvertFromString("#FDE68A")!;
        }
    }

    public void UpdateProgressAndPreview(double progress, string nextLinePreview)
    {
        double clamped = Math.Clamp(progress, 0.0, 1.0);
        if (DockPillBorder.ActualWidth > 20)
            ProgressFill.Width = DockPillBorder.ActualWidth * clamped;

        if (!string.IsNullOrWhiteSpace(nextLinePreview) && SettingsDrawer.Visibility != Visibility.Visible)
        {
            NextLineContentText.Text = nextLinePreview;
            NextLinePreviewBorder.Visibility = Visibility.Visible;
        }
        else
        {
            NextLinePreviewBorder.Visibility = Visibility.Collapsed;
        }
    }

    public void UpdateStatus(int lineNum, int totalLines, bool isWaiting, int typedChars, int targetChars, bool autoAdvance)
    {
        if (isWaiting)
        {
            StatusText.Text = autoAdvance
                ? $"{UiStrings.LineWord} {lineNum}/{totalLines} • ↵ {Math.Min(typedChars, targetChars)}/{targetChars}"
                : $"{UiStrings.LineWord} {lineNum}/{totalLines} • ↵ Enter";
            StatusBadge.Background = (Brush)new BrushConverter().ConvertFromString("#3838BDF8")!;
        }
        else
        {
            StatusText.Text = $"{UiStrings.LineWord} {lineNum}/{totalLines}";
            StatusBadge.Background = (Brush)new BrushConverter().ConvertFromString("#2438BDF8")!;
        }
    }

    public void UpdatePlayPause(bool running) => PlayPauseBtn.Content = running ? "⏸" : "▶";
    public void UpdateMoveState(bool moving) => MoveToggle.IsChecked = moving;

    public void SyncSpeed(double speed)
    {
        _ready = false;
        SpeedSlider.Value = Math.Clamp(speed, SpeedSlider.Minimum, SpeedSlider.Maximum);
        SpeedBadge.Text = $"{SpeedSlider.Value:0.00}x";
        SpeedValText.Text = $"{SpeedSlider.Value:0.00}x";
        _ready = true;
    }

    public void SyncAutoFontAndStep(double fontSize, double lineStep)
    {
        _ready = false;
        FontSlider.Value = Math.Clamp(fontSize, FontSlider.Minimum, FontSlider.Maximum);
        FontValText.Text = $"{Math.Round(FontSlider.Value):0}px";
        LineStepSlider.Value = Math.Clamp(lineStep, LineStepSlider.Minimum, LineStepSlider.Maximum);
        LineStepValText.Text = $"{Math.Round(LineStepSlider.Value):0}px";
        _ready = true;
    }

    public void ToggleDockVisibility()
    {
        if (_isHiddenByUser)
        {
            _isHiddenByUser = false;
            var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
            if (!ok) return;
            Show();
            Win32Helper.SetNoActivate(this, true);
            Win32Helper.ApplyCaptureExclusion(this);
        }
        else
        {
            _isHiddenByUser = true;
            Hide();
        }
    }

    public void SetMasterVisibility(bool visible)
    {
        if (visible && !_isHiddenByUser)
        {
            var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
            if (!ok) return;
            Show();
            Win32Helper.SetNoActivate(this, true);
            Win32Helper.ApplyCaptureExclusion(this);
        }
        else
        {
            Hide();
        }
    }

    public void ShowToast(string message)
    {
        if (!IsVisible) return;
        ToastText.Text = message;
        ToastBorder.BeginAnimation(OpacityProperty, null);
        ToastBorder.Opacity = 1.0;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
            _overlay.Settings.DockLeft = Left;
            _overlay.Settings.DockTop = Top;
            _overlay.Settings.Save();
        }
    }

    private void Snap_Click(object sender, RoutedEventArgs e) => _overlay.SnapToActiveLineNow(allowMouseFallback: false);
    private void Verify_Click(object sender, RoutedEventArgs e) => _overlay.OpenVerificationAction();
    private void MoveToggle_Click(object sender, RoutedEventArgs e) => _overlay.SetMoveAlignMode(MoveToggle.IsChecked == true);
    private void PlayPause_Click(object sender, RoutedEventArgs e) => _overlay.TogglePauseAction();
    private void NextLine_Click(object sender, RoutedEventArgs e) => _overlay.NextLineManual();
    private void Restart_Click(object sender, RoutedEventArgs e) => _overlay.RestartAction();
    private void SpeedDown_Click(object sender, RoutedEventArgs e) => _overlay.AdjustSpeed(-0.15);
    private void SpeedUp_Click(object sender, RoutedEventArgs e) => _overlay.AdjustSpeed(+0.15);
    private void EditCode_Click(object sender, RoutedEventArgs e) => _overlay.OpenEditorAction();
    private void Paste_Click(object sender, RoutedEventArgs e) => _overlay.LoadFromClipboard();
    private void Close_Click(object sender, RoutedEventArgs e) => _overlay.CloseApplication();

    private void SettingsToggle_Changed(object sender, RoutedEventArgs e)
    {
        bool open = SettingsToggle.IsChecked == true;
        SettingsDrawer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open)
        {
            NextLinePreviewBorder.Visibility = Visibility.Collapsed;
            Dispatcher.BeginInvoke(ClampInsideWorkArea, DispatcherPriority.Loaded);
        }
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        SpeedBadge.Text = $"{e.NewValue:0.00}x";
        SpeedValText.Text = $"{e.NewValue:0.00}x";
        _overlay.SetSpeed(e.NewValue);
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        OpacityValText.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
        _overlay.SetCodeOpacity(e.NewValue);
    }

    private void BackdropSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        BackdropValText.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
        _overlay.SetBackdropOpacity(e.NewValue);
    }

    private void FontSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        double sz = Math.Round(e.NewValue);
        FontValText.Text = $"{sz:0}px";
        _overlay.SetFontSizeManual(sz);
    }

    private void LineStepSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        double step = Math.Round(e.NewValue);
        LineStepValText.Text = $"{step:0}px";
        _overlay.SetLineStepManual(step);
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || ThemeCombo.SelectedIndex < 0) return;
        _overlay.SetTheme((GhostTheme)ThemeCombo.SelectedIndex);
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool lineWait = LineWaitCheck.IsChecked == true;
        bool fKeys = SingleKeyFCheck.IsChecked == true;
        AutoAdvanceCheck.IsEnabled = lineWait;

        _overlay.ApplyOptions(
            eraseTypedPrefix: EraseTypedCheck.IsChecked == true,
            singleLineMode: SingleLineCheck.IsChecked == true,
            autoCaretTrack: AutoCaretCheck.IsChecked == true,
            lineWaitMode: lineWait,
            autoAdvanceTyped: AutoAdvanceCheck.IsChecked == true,
            typos: TypoCheck.IsChecked == true,
            loop: LoopCheck.IsChecked == true,
            singleKeyFHotkeys: fKeys);

        ApplyLanguage();
    }
}
