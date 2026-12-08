using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GhostCodeOverlay.Native;
using GhostCodeOverlay.Services;

namespace GhostCodeOverlay;

public partial class VerificationWindow : Window
{
    private static readonly SolidColorBrush PassBgBrush = Freeze("#2822C55E");
    private static readonly SolidColorBrush PassBorderBrush = Freeze("#774ADE80");
    private static readonly SolidColorBrush PassFgBrush = Freeze("#86EFAC");

    private static readonly SolidColorBrush WarnBgBrush = Freeze("#28F59E0B");
    private static readonly SolidColorBrush WarnBorderBrush = Freeze("#77F59E0B");
    private static readonly SolidColorBrush WarnFgBrush = Freeze("#FDE68A");

    private static readonly SolidColorBrush FailBgBrush = Freeze("#33EF4444");
    private static readonly SolidColorBrush FailFgBrush = Freeze("#FCA5A5");

    private static readonly SolidColorBrush TitleBrush = Freeze("#F1F5F9");
    private static readonly SolidColorBrush DetailBrush = Freeze("#94A3B8");
    private static readonly SolidColorBrush CardBgBrush = Freeze("#14FFFFFF");

    private static readonly FontFamily MonoFont = new("Consolas, Segoe UI");
    private static readonly FontFamily UiFont = new("Segoe UI");

    private readonly MainWindow _overlay;
    private readonly ControlDockWindow? _dock;
    private readonly DispatcherTimer _shieldWatchdog;
    private bool _isChecking;

    private static SolidColorBrush Freeze(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    public VerificationWindow(MainWindow overlay, ControlDockWindow? dock)
    {
        InitializeComponent();
        _overlay = overlay;
        _dock = dock;

        TitleText.Text = UiStrings.VerifyWindowTitle;
        SubtitleText.Text = UiStrings.VerifyWindowSubtitle;
        LeftPreviewLabel.Text = UiStrings.VerifyLeftPreviewLabel;
        RightPreviewLabel.Text = UiStrings.VerifyRightPreviewLabel;
        SwatchCaption.Text = UiStrings.VerifySwatchCaption;
        RerunBtn.Content = UiStrings.VerifyRerunBtn;
        RerunBtn.IsEnabled = false;
        CloseBtn.Content = UiStrings.VerifyCloseBtn;

        _shieldWatchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _shieldWatchdog.Tick += (_, _) =>
        {
            var (ok, _, _) = Win32Helper.EnsureCaptureExclusionActive(this);
            if (!ok) Hide();
        };

        Loaded += async (_, _) =>
        {
            Win32Helper.HideFromAltTab(this);
            Win32Helper.ApplyCaptureExclusion(this);
            _shieldWatchdog.Start();
            await Task.Delay(180); // Wait for DWM composition of the magenta sentinel swatch
            await RunAllChecksAsync();
        };

        Closed += (_, _) => _shieldWatchdog.Stop();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32Helper.HideFromAltTab(this);
        var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
        if (!ok) Hide();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            try { DragMove(); } catch { }
    }

    private async void Rerun_Click(object sender, RoutedEventArgs e)
    {
        await RunAllChecksAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    public async Task RunAllChecksAsync()
    {
        if (_isChecking) return;
        _isChecking = true;
        RerunBtn.IsEnabled = false;

        try
        {
            ChecksPanel.Children.Clear();
            int passed = 0;
            int total = 0;

            void AddRow(string title, string detail, bool ok, bool warnOnly = false)
            {
                total++;
                if (ok) passed++;

                string badgeText = ok ? "PASS" : (warnOnly ? "INFO" : "FAIL");
                Brush badgeBg = ok ? PassBgBrush : (warnOnly ? WarnBgBrush : FailBgBrush);
                Brush badgeFg = ok ? PassFgBrush : (warnOnly ? WarnFgBrush : FailFgBrush);

                var grid = new Grid { Margin = new Thickness(4, 3, 4, 3) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var badge = new Border
                {
                    Background = badgeBg,
                    BorderBrush = badgeFg,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 1.5, 5, 1.5),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = badgeText,
                        Foreground = badgeFg,
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        FontFamily = MonoFont
                    }
                };
                Grid.SetColumn(badge, 0);

                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                stack.Children.Add(new TextBlock
                {
                    Text = title,
                    Foreground = TitleBrush,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = UiFont
                });
                stack.Children.Add(new TextBlock
                {
                    Text = detail,
                    Foreground = DetailBrush,
                    FontSize = 10,
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = MonoFont
                });
                Grid.SetColumn(stack, 1);

                grid.Children.Add(badge);
                grid.Children.Add(stack);

                var rowCard = new Border
                {
                    Background = CardBgBrush,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 0, 0, 5),
                    Child = grid
                };
                ChecksPanel.Children.Add(rowCard);
            }

            // 1. Windows OS & DWM support
            bool osSupported = Win32Helper.IsCaptureExclusionSupported();
            AddRow(
                UiStrings.VerifyRowOs,
                $"Windows {Environment.OSVersion.Version} (min: 10.0.19041)",
                osSupported);

            // 2. Main Ghost Overlay Shield (0x11)
            var (ovOk, ovAff, _) = Win32Helper.EnsureCaptureExclusionActive(_overlay);
            AddRow(
                UiStrings.VerifyRowMainShield,
                $"WDA_EXCLUDEFROMCAPTURE = 0x{ovAff:X2} (Watchdog 1s)",
                ovOk);

            // 3. Corner Control Dock Shield (0x11)
            bool dockOk = _dock != null && Win32Helper.EnsureCaptureExclusionActive(_dock).IsProtected;
            AddRow(
                UiStrings.VerifyRowDockShield,
                dockOk ? UiStrings.VerifyRowDockDetailOk : UiStrings.VerifyRowDockDetailFail,
                dockOk);

            // 4. Diagnostics / Modal Window Shield (0x11)
            var (selfOk, selfAff, _) = Win32Helper.EnsureCaptureExclusionActive(this);
            AddRow(
                UiStrings.VerifyRowModalShield,
                $"WDA_EXCLUDEFROMCAPTURE = 0x{selfAff:X2} (+ Popups & ToolTips)",
                selfOk);

            // 5. Alt+Tab & Taskbar Thumbnail Stealth
            bool stealthOk = Win32Helper.IsHiddenFromAltTab(_overlay)
                             && (_dock == null || Win32Helper.IsHiddenFromAltTab(_dock));
            AddRow(
                UiStrings.VerifyRowStealth,
                stealthOk ? UiStrings.VerifyRowStealthOk : UiStrings.VerifyRowStealthFail,
                stealthOk);

            // 6. Live BitBlt Visual Screen-Capture Sentinel Proof!
            bool captureProofOk = false;
            try
            {
                Point tl = SentinelSwatch.PointToScreen(new Point(0, 0));
                Point br = SentinelSwatch.PointToScreen(new Point(SentinelSwatch.ActualWidth, SentinelSwatch.ActualHeight));
                int w = Math.Max(4, (int)Math.Round(br.X - tl.X));
                int h = Math.Max(4, (int)Math.Round(br.Y - tl.Y));

                var (preview, leaked) = Win32Helper.CaptureDesktopRegionProof((int)Math.Round(tl.X), (int)Math.Round(tl.Y), w, h);
                CapturedPreviewImage.Source = preview;
                captureProofOk = selfOk && preview != null && !leaked;
                ProofCaptionText.Text = captureProofOk ? UiStrings.VerifyProofCaptionPass : UiStrings.VerifyProofCaptionFail;
                ProofCaptionText.Foreground = captureProofOk ? PassFgBrush : FailFgBrush;
            }
            catch
            {
                captureProofOk = false;
                ProofCaptionText.Text = UiStrings.VerifyProofCaptionFail;
                ProofCaptionText.Foreground = FailFgBrush;
            }

            AddRow(
                UiStrings.VerifyRowBitBlt,
                captureProofOk ? UiStrings.VerifyRowBitBltOk : UiStrings.VerifyRowBitBltFail,
                captureProofOk);

            // 7. Live Caret & Editor Detection Check
            var (scaleX, scaleY) = CaretTracker.GetDpiScale(this);
            IntPtr lastExt = _overlay.LastExternalWindowHwnd;
            var (caretFound, loc) = await Task.Run(() =>
            {
                bool f = CaretTracker.TryFindActiveCodeLine(scaleX, scaleY, lastExt, out var l, deepTreeScan: true);
                return (f, l);
            });
            AddRow(
                UiStrings.VerifyRowCaret,
                caretFound
                    ? $"{loc.SourceMethod} • X={loc.CaretX:0}, Y={loc.LineTopY:0}, H={loc.LineHeight:0}px"
                    : UiStrings.VerifyRowCaretWait,
                caretFound,
                warnOnly: true);

            // 8. Passive Keyboard Observer (AltGr) & Global Hotkeys
            bool hookOk = _overlay.IsKeyboardHookActive;
            int hotkeyCount = _overlay.RegisteredHotkeyCount;
            int failedHotkeys = _overlay.FailedHotkeyCount;
            AddRow(
                UiStrings.VerifyRowInput,
                UiStrings.VerifyRowInputDetail(hookOk, hotkeyCount, failedHotkeys),
                hookOk && hotkeyCount > 0);

            // Overall Verdict
            bool criticalPass = osSupported && ovOk && dockOk && selfOk && stealthOk && captureProofOk && hookOk;
            VerdictText.Text = criticalPass
                ? UiStrings.VerifyAllPassBanner(passed, total)
                : UiStrings.VerifyWarnBanner(passed, total);
            VerdictBanner.Background = criticalPass ? PassBgBrush : WarnBgBrush;
            VerdictBanner.BorderBrush = criticalPass ? PassBorderBrush : WarnBorderBrush;
            VerdictText.Foreground = criticalPass ? PassFgBrush : WarnFgBrush;

            TimestampText.Text = $"{UiStrings.VerifyLastVerified}: {DateTime.Now:HH:mm:ss}";
        }
        finally
        {
            _isChecking = false;
            RerunBtn.IsEnabled = true;
        }
    }
}
