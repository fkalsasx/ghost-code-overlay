using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GhostCodeOverlay.Native;
using GhostCodeOverlay.Services;

namespace GhostCodeOverlay;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            // Keep transient UIA/COM/clipboard hiccups from crashing an active livestream
            args.Handled = true;
        };

        if (e.Args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RunCaptureSelfTest();
            return;
        }

        if (e.Args.Any(a => a.Equals("--test-overlap", StringComparison.OrdinalIgnoreCase)
                         || a.Equals("--test-all", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RunComprehensiveVerificationSuite();
            return;
        }

        CloseOlderInstances();

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    private static void CloseOlderInstances()
    {
        int myPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcessesByName("GhostCodeOverlay"))
        {
            try
            {
                if (proc.Id != myPid)
                {
                    proc.Kill();
                    proc.WaitForExit(500);
                }
            }
            catch { }
        }
    }

    private void RunCaptureSelfTest()
    {
        string resultFile = Path.Combine(AppContext.BaseDirectory, "selftest_result.txt");

        var testWindow = new Window
        {
            Width = 220,
            Height = 220,
            Left = 140,
            Top = 140,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = new SolidColorBrush(Color.FromRgb(255, 0, 255)),
            Topmost = true,
            ShowInTaskbar = false
        };

        testWindow.Loaded += async (_, _) =>
        {
            try
            {
                await Task.Delay(180);
                var (ok, affinity, err) = Win32Helper.ApplyCaptureExclusion(testWindow);
                await Task.Delay(120);
                var (stillOk, verifyAffinity, _) = Win32Helper.EnsureCaptureExclusionActive(testWindow);

                File.WriteAllText(resultFile,
                    $"API_OK={ok}\nVERIFY_OK={stillOk}\nACTIVE_AFFINITY=0x{verifyAffinity:X2}\nLAST_ERROR={err}\n");
                testWindow.Close();
                Shutdown(ok && stillOk ? 0 : 2);
            }
            catch (Exception ex)
            {
                File.WriteAllText(resultFile, $"EXCEPTION={ex}");
                Shutdown(3);
            }
        };

        testWindow.Show();
    }

    /// <summary>
    /// Full 40-step QA verification suite covering:
    /// 1) Live pixel-geometry zero-overlap across Line 1, Backspace, Line 2, &amp; auto-indented Line 3
    /// 2) Stale-Y rejection after Enter &amp; clean completion clear
    /// 3) Static-CaretX (VS Code UIA) zero-backwards-sliding test
    /// 4) International AltGr (Turkish-Q { } [ ] \) vs Ctrl+C / Alt+P classification
    /// 5) UIA prefix-match safety (unrelated line never erases ghost text; autocomplete syncs cleanly)
    /// 6) Trailing whitespace normalization, AppSettings JSON round-trip &amp; EN/TR localization integrity
    /// </summary>
    private void RunComprehensiveVerificationSuite()
    {
        string resultFile = Path.Combine(AppContext.BaseDirectory, "overlap_test_result.txt");
        var log = new StringBuilder();
        int passCount = 0;
        int failCount = 0;

        void AssertStep(string name, bool cond, string detail)
        {
            log.AppendLine($"{(cond ? "PASS" : "FAIL")} [{name}] {detail}");
            if (cond) passCount++;
            else failCount++;
        }

        // --- UNIT SUITE A: AltGr / Turkish-Q & Modifier Classification ---
        AssertStep("ALTGR_BRACE_ALLOWED",
            PassiveKeyboardMonitor.ShouldTreatAsTypingEvent(0x37, lCtrl: true, rCtrl: false, lAlt: false, rAlt: true),
            "AltGr+7 ('{') on Turkish-Q allowed");
        AssertStep("ALTGR_AT_ALLOWED",
            PassiveKeyboardMonitor.ShouldTreatAsTypingEvent(0x51, lCtrl: true, rCtrl: false, lAlt: false, rAlt: true),
            "AltGr+Q ('@') on Turkish-Q allowed");
        AssertStep("CTRL_C_BLOCKED",
            !PassiveKeyboardMonitor.ShouldTreatAsTypingEvent(0x43, lCtrl: true, rCtrl: false, lAlt: false, rAlt: false),
            "Ctrl+C shortcut ignored as typing");
        AssertStep("LEFT_ALT_P_BLOCKED",
            !PassiveKeyboardMonitor.ShouldTreatAsTypingEvent(0x50, lCtrl: false, rCtrl: false, lAlt: true, rAlt: false),
            "LeftAlt+P hotkey ignored as typing");

        // --- UNIT SUITE B: AppSettings Persistence Round-Trip + Clamping ---
        string tmpSettingsPath = Path.Combine(Path.GetTempPath(), $"ghost_settings_test_{Guid.NewGuid():N}.json");
        try
        {
            var s = new AppSettings
            {
                SpeedMultiplier = 1.45,
                CodeOpacity = 0.88,
                BackdropOpacity = 0.42,
                ThemeId = (int)GhostTheme.MatrixNeon,
                FontSize = 16,
                LineStepPx = 22,
                SingleKeyFHotkeys = false,
                LanguageOverride = "en",
                DockLeft = 1100,
                DockTop = 24
            };
            s.Save(tmpSettingsPath);
            var reloaded = AppSettings.Load(tmpSettingsPath);
            AssertStep("SETTINGS_ROUNDTRIP",
                Math.Abs(reloaded.SpeedMultiplier - 1.45) < 0.001
                && Math.Abs(reloaded.CodeOpacity - 0.88) < 0.001
                && Math.Abs(reloaded.BackdropOpacity - 0.42) < 0.001
                && reloaded.ThemeId == (int)GhostTheme.MatrixNeon
                && !reloaded.SingleKeyFHotkeys
                && reloaded.LanguageOverride == "en"
                && reloaded.DockLeft == 1100,
                $"Speed={reloaded.SpeedMultiplier} Theme={reloaded.ThemeId} Backdrop={reloaded.BackdropOpacity} FKeys={reloaded.SingleKeyFHotkeys}");
        }
        finally
        {
            if (File.Exists(tmpSettingsPath)) File.Delete(tmpSettingsPath);
        }

        // --- UNIT SUITE C: Localization, OS Support, Presets, Themes & Rust/Go Highlighting ---
        AssertStep("OS_SUPPORTS_WDA", Win32Helper.IsCaptureExclusionSupported(), $"OS={Environment.OSVersion.Version}");
        AssertStep("PRESETS_6_LANGUAGES", CodePresets.All.Count >= 6, $"Presets={CodePresets.All.Count}");

        var tbHighlight = new TextBlock();
        foreach (var (themeId, themeName) in SyntaxHighlighter.AllThemes)
        {
            string res = SyntaxHighlighter.Render(tbHighlight.Inlines, "#[derive(Debug)]\nfunc main() { }", false, true, false, theme: themeId);
            AssertStep($"THEME_RENDER_{themeId}", tbHighlight.Inlines.Count > 2 && res == "func main() { }", $"Theme={themeName} Inlines={tbHighlight.Inlines.Count}");
        }

        // Verify NextUpcomingLinePreview skips blank lines cleanly
        var previewEngine = new HumanTypingEngine();
        previewEngine.LoadCode("line_one()\n\n    line_two()", startImmediately: false);
        AssertStep("NEXT_LINE_PREVIEW", previewEngine.NextUpcomingLinePreview == "line_two()", $"Preview='{previewEngine.NextUpcomingLinePreview}'");

        AppLanguage origLang = UiStrings.Current;
        foreach (var (lang, code, displayName) in UiStrings.AllLanguages)
        {
            UiStrings.Current = lang;
            bool okLang = !string.IsNullOrWhiteSpace(UiStrings.ShieldActive)
                && !string.IsNullOrWhiteSpace(UiStrings.VerifyWindowTitle)
                && !string.IsNullOrWhiteSpace(UiStrings.EditorTitle)
                && !string.IsNullOrWhiteSpace(UiStrings.ThemeLabel)
                && !string.IsNullOrWhiteSpace(UiStrings.ToastCompleted);
            AssertStep($"I18N_{code}_COMPLETE", okLang, $"{displayName} Shield='{UiStrings.ShieldActive}' Verify='{UiStrings.VerifyButton}'");
        }
        UiStrings.Current = origLang;

        // --- LIVE PIXEL-GEOMETRY SUITE ---
        var editorTb = new TextBox
        {
            AcceptsReturn = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 14,
            Text = ""
        };

        var editorWin = new Window
        {
            Title = "MockEditor",
            Width = 520,
            Height = 260,
            Left = 180,
            Top = 180,
            Content = editorTb,
            Topmost = false
        };

        var overlay = new MainWindow(testMode: true);

        editorWin.Loaded += async (_, _) =>
        {
            try
            {
                overlay.Show();
                editorWin.Activate();
                editorTb.Focus();
                await Task.Delay(200);

                var (sx, sy) = CaretTracker.GetDpiScale(editorWin);
                IntPtr editorHwnd = new WindowInteropHelper(editorWin).Handle;

                // Include trailing spaces to verify normalization!
                string code = "import asyncio   \nfrom typing import List  \n    return 42   ";
                overlay.Engine.LoadCode(code, startImmediately: true);
                overlay.Engine.AdvanceNextLineManual();

                AssertStep("TRAILING_SPACES_TRIMMED",
                    overlay.Engine.CurrentLineText == "import asyncio",
                    $"Line1='{overlay.Engine.CurrentLineText}'");

                // UIA Prefix-Match Safety: unrelated comment MUST NOT erase ghost text; autocomplete MUST sync!
                overlay.Engine.SyncFromActualEditorTextBeforeCaret("# unrelated existing comment line");
                AssertStep("UIA_UNRELATED_IGNORED",
                    overlay.Engine.UserTypedCharsOnCurrentLine == 0 && overlay.LastRenderedSuffix == "import asyncio",
                    $"typed={overlay.Engine.UserTypedCharsOnCurrentLine} Suffix='{overlay.LastRenderedSuffix}'");

                overlay.Engine.SyncFromActualEditorTextBeforeCaret("import");
                AssertStep("UIA_AUTOCOMPLETE_SYNCED",
                    overlay.Engine.UserTypedCharsOnCurrentLine == 6 && overlay.LastRenderedSuffix == " asyncio",
                    $"typed={overlay.Engine.UserTypedCharsOnCurrentLine} Suffix='{overlay.LastRenderedSuffix}'");

                overlay.Engine.SyncFromActualEditorTextBeforeCaret("");
                AssertStep("UIA_CLEAR_RESTORED",
                    overlay.Engine.UserTypedCharsOnCurrentLine == 0 && overlay.LastRenderedSuffix == "import asyncio",
                    $"typed={overlay.Engine.UserTypedCharsOnCurrentLine} Suffix='{overlay.LastRenderedSuffix}'");

                async Task<CodeLineLocation> ProbeAndApply(bool force = false, bool reanchor = false)
                {
                    await Task.Delay(35);
                    var (found, loc) = await Task.Run(() =>
                    {
                        bool f = CaretTracker.TryFindActiveCodeLine(sx, sy, editorHwnd, out var l, deepTreeScan: false, allowSelfWindowForTesting: true);
                        return (f, l);
                    });
                    if (found) overlay.ApplyDetectedCodeLine(loc, forceSnap: force, reanchorOrigin: reanchor);
                    return loc;
                }

                // --- LINE 1: type "import asyncio" char by char ---
                var loc1Start = await ProbeAndApply(force: true, reanchor: true);
                double line1Y = loc1Start.LineTopY;
                AssertStep("L1_START",
                    overlay.Left >= loc1Start.CaretX && overlay.LastRenderedSuffix == "import asyncio",
                    $"Left={overlay.Left:0.0} CaretX={loc1Start.CaretX:0.0} Top={overlay.Top:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                string line1 = "import asyncio";
                for (int i = 0; i < line1.Length; i++)
                {
                    char c = line1[i];
                    editorTb.Text += c;
                    editorTb.CaretIndex = editorTb.Text.Length;
                    overlay.Engine.NotifyUserTypingKey(c == ' ');
                    var loc = await ProbeAndApply();

                    string expectedSuffix = line1[(i + 1)..];
                    AssertStep($"L1_CHAR_{i + 1}",
                        overlay.Left >= loc.CaretX && overlay.LastRenderedSuffix == expectedSuffix && Math.Abs(overlay.Top - line1Y) <= 2.0,
                        $"typed='{line1[..(i + 1)]}' Left={overlay.Left:0.0} >= CaretX={loc.CaretX:0.0} Top={overlay.Top:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                    if (i == 5)
                    {
                        editorTb.Text = editorTb.Text[..^1];
                        editorTb.CaretIndex = editorTb.Text.Length;
                        overlay.Engine.NotifyUserBackspace();
                        var locBs = await ProbeAndApply();
                        AssertStep("L1_BACKSPACE",
                            overlay.Left >= locBs.CaretX && overlay.LastRenderedSuffix == "t asyncio" && Math.Abs(overlay.Top - line1Y) <= 2.0,
                            $"after BS='impor' Left={overlay.Left:0.0} >= CaretX={locBs.CaretX:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                        editorTb.Text += 't';
                        editorTb.CaretIndex = editorTb.Text.Length;
                        overlay.Engine.NotifyUserTypingKey(false);
                        await ProbeAndApply();
                    }
                }

                AssertStep("L1_WAIT_BEFORE_ENTER",
                    overlay.Engine.CurrentLineIndex == 0 && overlay.LastRenderedSuffix == "",
                    $"LineIdx={overlay.Engine.CurrentLineIndex} Suffix='{overlay.LastRenderedSuffix}'");

                // --- PRESS ENTER -> LINE 2 ---
                editorTb.Text += "\n";
                editorTb.CaretIndex = editorTb.Text.Length;
                overlay.Engine.NotifyUserEnter();
                overlay.Engine.AdvanceNextLineManual();

                overlay.ApplyDetectedCodeLine(loc1Start, forceSnap: false, reanchorOrigin: false);
                AssertStep("STALE_Y_REJECTED",
                    overlay.Top >= line1Y + 10.0,
                    $"After stale Line1 Y={line1Y:0.0}, Overlay.Top stayed at {overlay.Top:0.0}");

                var loc2Start = await ProbeAndApply();
                double line2Y = loc2Start.LineTopY;
                AssertStep("L2_BELOW_L1",
                    overlay.Top >= line1Y + 12.0 && overlay.Left >= loc2Start.CaretX && overlay.LastRenderedSuffix == "from typing import List",
                    $"L1Y={line1Y:0.0} -> L2Top={overlay.Top:0.0} Left={overlay.Left:0.0} >= CaretX={loc2Start.CaretX:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                foreach (char c in "from ")
                {
                    editorTb.Text += c;
                    editorTb.CaretIndex = editorTb.Text.Length;
                    overlay.Engine.NotifyUserTypingKey(c == ' ');
                }
                var loc2Mid = await ProbeAndApply();
                AssertStep("L2_MID",
                    overlay.Left >= loc2Mid.CaretX && overlay.LastRenderedSuffix == "typing import List" && Math.Abs(overlay.Top - line2Y) <= 2.0,
                    $"Left={overlay.Left:0.0} >= CaretX={loc2Mid.CaretX:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                // --- PRESS ENTER -> LINE 3 (AUTO-INDENTED "    return 42") ---
                editorTb.Text += "typing import List\n    ";
                editorTb.CaretIndex = editorTb.Text.Length;
                overlay.Engine.NotifyUserEnter();
                overlay.Engine.AdvanceNextLineManual();

                var loc3Indent = await ProbeAndApply();
                double line3Y = loc3Indent.LineTopY;
                AssertStep("L3_AUTOINDENT_NO_DOUBLE_SPACES",
                    overlay.Top >= line2Y + 12.0 && overlay.Left >= loc3Indent.CaretX && overlay.LastRenderedSuffix == "return 42",
                    $"L2Y={line2Y:0.0} -> L3Top={overlay.Top:0.0} Left={overlay.Left:0.0} >= CaretX={loc3Indent.CaretX:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                foreach (char c in "ret")
                {
                    editorTb.Text += c;
                    editorTb.CaretIndex = editorTb.Text.Length;
                    overlay.Engine.NotifyUserTypingKey(false);
                }
                var loc3Mid = await ProbeAndApply();
                AssertStep("L3_MID_NO_OVERLAP",
                    overlay.Left >= loc3Mid.CaretX && overlay.LastRenderedSuffix == "urn 42" && Math.Abs(overlay.Top - line3Y) <= 2.0,
                    $"Left={overlay.Left:0.0} >= CaretX={loc3Mid.CaretX:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                foreach (char c in "urn 42")
                {
                    editorTb.Text += c;
                    editorTb.CaretIndex = editorTb.Text.Length;
                    overlay.Engine.NotifyUserTypingKey(c == ' ');
                }
                editorTb.Text += "\n";
                editorTb.CaretIndex = editorTb.Text.Length;
                overlay.Engine.NotifyUserEnter();
                await Task.Delay(50);
                AssertStep("CODE_COMPLETE_CLEAN_CLEAR",
                    !overlay.Engine.IsRunning && overlay.LastRenderedSuffix == "",
                    $"IsRunning={overlay.Engine.IsRunning} Suffix='{overlay.LastRenderedSuffix}'");

                // --- STATIC CaretX (VS Code UIA edge case) NO BACKWARDS SLIDE ---
                overlay.Engine.LoadCode("def run():", startImmediately: true);
                overlay.Engine.AdvanceNextLineManual();
                var staticLoc = new CodeLineLocation(
                    CaretX: 190.0, LineLeftX: 190.0, LineTopY: 300.0, LineHeight: 19.0,
                    TargetWindowHwnd: new IntPtr(0x12345), SourceMethod: "UIA", HasExactLineStart: true, TypedTextBeforeCaret: null);
                overlay.ApplyDetectedCodeLine(staticLoc, forceSnap: true, reanchorOrigin: true);
                double prevLeft = overlay.Left;

                foreach (char c in "def run")
                {
                    overlay.Engine.NotifyUserTypingKey(c == ' ');
                    overlay.ApplyDetectedCodeLine(staticLoc, forceSnap: false, reanchorOrigin: false);
                    AssertStep($"STATIC_CARET_NO_SLIDE_{c}",
                        overlay.Left > prevLeft + 3.0,
                        $"prevLeft={prevLeft:0.0} -> newLeft={overlay.Left:0.0} (staticCaretX=190.0) Suffix='{overlay.LastRenderedSuffix}'");
                    prevLeft = overlay.Left;
                }

                // --- LONG-LINE WRAPPING CHECK (never crams or clips off right edge!) ---
                string longLine = "public async Task<Dictionary<string, TelemetryFrame>> ProcessBatchWithValidationAsync(IReadOnlyList<byte[]> packets, CancellationToken cancellationToken)";
                overlay.Engine.LoadCode(longLine, startImmediately: true);
                overlay.Engine.AdvanceNextLineManual();
                var nearRightLoc = new CodeLineLocation(
                    CaretX: SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 340,
                    LineLeftX: SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 340,
                    LineTopY: 320.0, LineHeight: 20.0,
                    TargetWindowHwnd: new IntPtr(0x12345), SourceMethod: "UIA", HasExactLineStart: true, TypedTextBeforeCaret: null);
                overlay.ApplyDetectedCodeLine(nearRightLoc, forceSnap: true, reanchorOrigin: true);
                overlay.UpdateLayout();
                await Task.Delay(40);
                AssertStep("LONG_LINE_WRAPS_CLEANLY",
                    overlay.ActualHeight > 36.0 && overlay.Width <= 360.0,
                    $"Width={overlay.Width:0.0} ActualHeight={overlay.ActualHeight:0.0} (wrapped cleanly across multiple rows)");

                // --- ALT+TAB STEALTH & LIVE VERIFICATION DASHBOARD CHECK ---
                AssertStep("ALT_TAB_STEALTH_ACTIVE",
                    Win32Helper.IsHiddenFromAltTab(overlay),
                    "WS_EX_TOOLWINDOW active & WS_EX_APPWINDOW cleared");

                var verifyWin = new VerificationWindow(overlay, null);
                verifyWin.Show();
                await Task.Delay(320);
                var (verifyProtected, verifyAff, _) = Win32Helper.EnsureCaptureExclusionActive(verifyWin);
                AssertStep("VERIFICATION_DASHBOARD_SHIELDED",
                    verifyProtected && verifyAff == Win32Helper.WDA_EXCLUDEFROMCAPTURE,
                    $"VerificationWindow protected={verifyProtected} affinity=0x{verifyAff:X2}");
                verifyWin.Close();

                bool allPassed = failCount == 0;
                log.AppendLine($"SUMMARY: PASS={passCount} FAIL={failCount} ALL_PASS={allPassed}");
                File.WriteAllText(resultFile, log.ToString());
                overlay.Close();
                editorWin.Close();
                Shutdown(allPassed ? 0 : 2);
            }
            catch (Exception ex)
            {
                log.AppendLine($"EXCEPTION={ex}");
                File.WriteAllText(resultFile, log.ToString());
                Shutdown(3);
            }
        };

        editorWin.Show();
    }
}
