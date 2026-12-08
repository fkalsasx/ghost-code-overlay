using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

        // Shield every WPF ToolTip HWND across the entire app with WDA_EXCLUDEFROMCAPTURE (0x11)
        EventManager.RegisterClassHandler(
            typeof(ToolTip),
            ToolTip.OpenedEvent,
            new RoutedEventHandler((sender, _) =>
            {
                if (sender is ToolTip tt)
                    Win32Helper.ProtectPopupVisual(tt);
            }));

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
                    if (!proc.CloseMainWindow() || !proc.WaitForExit(250))
                    {
                        proc.Kill();
                        proc.WaitForExit(500);
                    }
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
            log.AppendLine(CultureInfo.InvariantCulture, $"{(cond ? "PASS" : "FAIL")} [{name}] {detail}");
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
        AssertStep("WIN_KEY_D_BLOCKED",
            !PassiveKeyboardMonitor.ShouldTreatAsTypingEvent(0x44, lCtrl: false, rCtrl: false, lAlt: false, rAlt: false, win: true),
            "Win+D system shortcut ignored as typing");
        AssertStep("SHIFT_TAB_BLOCKED",
            !PassiveKeyboardMonitor.ShouldTreatAsTypingEvent(0x09, lCtrl: false, rCtrl: false, lAlt: false, rAlt: false, win: false, shift: true),
            "Shift+Tab unindent ignored as typing");

        // --- UNIT SUITE B: AppSettings Atomic Persistence Round-Trip + Clamping ---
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
                FocusLockAutoHide = false,
                InstantLineReveal = true,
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
                && !reloaded.FocusLockAutoHide
                && reloaded.InstantLineReveal
                && reloaded.LanguageOverride == "en"
                && reloaded.DockLeft == 1100
                && !File.Exists(tmpSettingsPath + ".tmp"),
                $"Speed={reloaded.SpeedMultiplier} Theme={reloaded.ThemeId} FocusLock={reloaded.FocusLockAutoHide} Instant={reloaded.InstantLineReveal} AtomicClean={!File.Exists(tmpSettingsPath + ".tmp")}");
        }
        finally
        {
            if (File.Exists(tmpSettingsPath)) File.Delete(tmpSettingsPath);
            if (File.Exists(tmpSettingsPath + ".tmp")) File.Delete(tmpSettingsPath + ".tmp");
        }

        // --- UNIT SUITE B1b: Last Script Atomic Persistence ---
        string tmpScriptPath = Path.Combine(Path.GetTempPath(), $"ghost_lastscript_{Guid.NewGuid():N}.txt");
        try
        {
            AppSettings.SaveLastScript("fn main() {\n\tprintln!(\"hi\");\n}", tmpScriptPath);
            string? loadedScript = AppSettings.LoadLastScript(tmpScriptPath);
            AssertStep("LAST_SCRIPT_ROUNDTRIP",
                loadedScript != null && loadedScript.Contains("println!", StringComparison.Ordinal) && !File.Exists(tmpScriptPath + ".tmp"),
                $"LoadedLen={loadedScript?.Length ?? 0}");
        }
        finally
        {
            if (File.Exists(tmpScriptPath)) File.Delete(tmpScriptPath);
            if (File.Exists(tmpScriptPath + ".tmp")) File.Delete(tmpScriptPath + ".tmp");
        }

        // --- UNIT SUITE B2: Unified Safe File Reader (UTF-16 BOM + Binary Rejection) ---
        string tmpUtf16 = Path.Combine(Path.GetTempPath(), $"ghost_utf16_{Guid.NewGuid():N}.cs");
        string tmpBin = Path.Combine(Path.GetTempPath(), $"ghost_bin_{Guid.NewGuid():N}.dat");
        try
        {
            File.WriteAllText(tmpUtf16, "int answer = 42;", Encoding.Unicode);
            bool utf16Ok = GhostCodeOverlay.MainWindow.TryReadSafeTextFile(tmpUtf16, out string utf16Text, out _)
                && utf16Text.Contains("int answer = 42;", StringComparison.Ordinal);
            AssertStep("FILE_READER_UTF16_BOM_OK", utf16Ok, $"Text='{utf16Text}'");

            File.WriteAllBytes(tmpBin, new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 });
            bool binRejected = !GhostCodeOverlay.MainWindow.TryReadSafeTextFile(tmpBin, out _, out _);
            AssertStep("FILE_READER_BINARY_REJECTED", binRejected, "Binary null-byte file rejected cleanly");
        }
        finally
        {
            if (File.Exists(tmpUtf16)) File.Delete(tmpUtf16);
            if (File.Exists(tmpBin)) File.Delete(tmpBin);
        }

        // --- UNIT SUITE B3: Engine Blank-Line Trimming & Pause Guard ---
        var trimEngine = new HumanTypingEngine();
        trimEngine.LoadCode("\n\n    def foo():  \n\n    return 1  \n\n\n", startImmediately: true);
        AssertStep("LEADING_TRAILING_BLANKS_STRIPPED",
            trimEngine.SourceCode == "    def foo():\n\n    return 1" && trimEngine.TotalLines == 3,
            $"Source='{trimEngine.SourceCode.Replace("\n", "\\n")}' TotalLines={trimEngine.TotalLines}");

        trimEngine.AdvanceNextLineManual();
        trimEngine.Pause();
        trimEngine.NotifyUserTypingKey(false);
        trimEngine.NotifyUserTypingKey(false);
        trimEngine.SyncFromActualEditorTextBeforeCaret("def");
        AssertStep("PAUSE_BLOCKS_TYPING_AND_SYNC",
            trimEngine.UserTypedCharsOnCurrentLine == 0 && !trimEngine.IsRunning,
            $"TypedWhilePaused={trimEngine.UserTypedCharsOnCurrentLine}");

        int observedLineIdxOnWaitClear = -1;
        trimEngine.WaitingStateChanged += (waiting, _, _) =>
        {
            if (!waiting && trimEngine.CurrentLineIndex > 0)
                observedLineIdxOnWaitClear = trimEngine.CurrentLineIndex;
        };

        trimEngine.Resume();
        trimEngine.NotifyUserTypingKey(false);
        trimEngine.NotifyUserEnter(); // Line 1 -> Line 2 ("    return 1")
        AssertStep("LINE_INDEX_UPDATED_BEFORE_WAIT_CLEAR",
            observedLineIdxOnWaitClear >= 1,
            $"ObservedLineIdxOnWaitClear={observedLineIdxOnWaitClear}");

        trimEngine.AdvanceNextLineManual();
        trimEngine.NotifyUserTypingKey(false);
        trimEngine.NotifyUserEnter(); // Line 2 -> Clean Complete!
        AssertStep("TRAILING_BLANKS_CLEAN_COMPLETE",
            !trimEngine.IsRunning && trimEngine.FullText == "",
            $"IsRunning={trimEngine.IsRunning} FullTextLen={trimEngine.FullText.Length}");

        // --- UNIT SUITE B4: Tab Normalization, Previous Line Step-Back & Instant Line Reveal ---
        var comfortEngine = new HumanTypingEngine { InstantLineReveal = true };
        comfortEngine.LoadCode("func main() {\n\tfmt.Println(\"a\")\n\n\treturn\n}", startImmediately: true);
        AssertStep("TAB_NORMALIZED_TO_4_SPACES",
            !comfortEngine.SourceCode.Contains('\t') && comfortEngine.SourceCode.Contains("    fmt.Println", StringComparison.Ordinal),
            $"HasTabs={comfortEngine.SourceCode.Contains('\t')}");
        AssertStep("INSTANT_LINE_REVEAL_L1",
            comfortEngine.IsWaitingForNextLine && comfortEngine.CurrentLineText == "func main() {",
            $"Waiting={comfortEngine.IsWaitingForNextLine} L1='{comfortEngine.CurrentLineText}'");

        comfortEngine.NotifyUserTypingKey(false);
        comfortEngine.NotifyUserEnter(); // -> Line 2 ("    fmt.Println(\"a\")")
        AssertStep("INSTANT_LINE_REVEAL_L2",
            comfortEngine.IsWaitingForNextLine && comfortEngine.CurrentLineText == "    fmt.Println(\"a\")",
            $"L2='{comfortEngine.CurrentLineText}'");

        comfortEngine.NotifyUserTypingKey(false);
        comfortEngine.NotifyUserEnter(); // -> skips blank line -> Line 4 ("    return")
        bool steppedBack1 = comfortEngine.StepPreviousLineManual();
        AssertStep("PREVIOUS_LINE_STEP_BACK_SKIPS_BLANK",
            steppedBack1 && comfortEngine.CurrentLineText == "    fmt.Println(\"a\")" && comfortEngine.IsWaitingForNextLine,
            $"SteppedBack={steppedBack1} Line='{comfortEngine.CurrentLineText}'");

        bool steppedBack2 = comfortEngine.StepPreviousLineManual();
        AssertStep("PREVIOUS_LINE_BACK_TO_L1",
            steppedBack2 && comfortEngine.CurrentLineIndex == 0 && comfortEngine.CurrentLineText == "func main() {",
            $"SteppedBack={steppedBack2} Idx={comfortEngine.CurrentLineIndex} Line='{comfortEngine.CurrentLineText}'");

        // --- UNIT SUITE C: Localization, OS Support, Presets, Themes & Rust/Go Highlighting ---
        AssertStep("OS_SUPPORTS_WDA", Win32Helper.IsCaptureExclusionSupported(), $"OS={Environment.OSVersion.Version}");
        AssertStep("PRESETS_6_LANGUAGES", CodePresets.All.Count >= 6, $"Presets={CodePresets.All.Count}");
        Rect monWork = Win32Helper.GetMonitorWorkAreaDip(200, 200, 1.0, 1.0);
        AssertStep("MONITOR_WORKAREA_DIP_VALID", monWork.Width >= 320 && monWork.Height >= 240, $"WorkArea={monWork.Width:0}x{monWork.Height:0}");
        AssertStep("MONITOR_HITTEST_VALID_AND_OFFSCREEN",
            Win32Helper.IsPointOnAnyMonitorDip(200, 200, 1.0, 1.0) && !Win32Helper.IsPointOnAnyMonitorDip(999999, 999999, 1.0, 1.0),
            "Active monitor hit-test true & disconnected/void off-screen coordinate rejected");

        var tbHighlight = new TextBlock();
        foreach (var (themeId, themeName) in SyntaxHighlighter.AllThemes)
        {
            string res = SyntaxHighlighter.Render(tbHighlight.Inlines, "#[derive(Debug)]\nfunc main() { }", false, true, false, theme: themeId);
            AssertStep($"THEME_RENDER_{themeId}", tbHighlight.Inlines.Count > 2 && res == "func main() { }", $"Theme={themeName} Inlines={tbHighlight.Inlines.Count}");
        }

        // Verify string containing "/*" on an earlier completed line does NOT poison subsequent lines into block comment
        SyntaxHighlighter.Render(tbHighlight.Inlines, "var s = \"/*\";\nint x = 1;", false, false, false, erasePreviousCompletedLines: true, theme: GhostTheme.CyberCyan);
        bool notItalicComment = tbHighlight.Inlines.OfType<System.Windows.Documents.Run>().Where(r => r.Text == "int").All(r => r.FontStyle != FontStyles.Italic);
        AssertStep("SYNTAX_STRING_COMMENT_NO_POISON", notItalicComment, "Completed line containing \"/*\" did not poison next line");

        // Verify Rust lifetimes (&'a str) do NOT get swallowed as an unclosed string literal
        SyntaxHighlighter.Render(tbHighlight.Inlines, "fn slice<'a>(s: &'a str) -> usize", false, false, false, theme: GhostTheme.CyberCyan);
        var rustPal = SyntaxHighlighter.GetPalette(GhostTheme.CyberCyan);
        bool lifetimeSafe = tbHighlight.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.Text == "'a" && ReferenceEquals(r.Foreground, rustPal.Type))
                         && tbHighlight.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.Text == "usize" && !ReferenceEquals(r.Foreground, rustPal.String));
        AssertStep("SYNTAX_RUST_LIFETIME_SAFE", lifetimeSafe, "Rust &'a lifetime highlighted cleanly without string bleed");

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
                && !string.IsNullOrWhiteSpace(UiStrings.FocusLockOpt)
                && !string.IsNullOrWhiteSpace(UiStrings.InstantLineOpt)
                && !string.IsNullOrWhiteSpace(UiStrings.TrayShowHide)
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

                // --- FAST TYPER AHEAD OF ANIMATION + ERASE TOGGLE ORIGIN RESTORE ---
                overlay.Engine.LoadCode("import asyncio", startImmediately: true);
                var fastOriginLoc = new CodeLineLocation(
                    CaretX: 190.0, LineLeftX: 190.0, LineTopY: 300.0, LineHeight: 19.0,
                    TargetWindowHwnd: new IntPtr(0x12345), SourceMethod: "UIA", HasExactLineStart: true, TypedTextBeforeCaret: "");
                overlay.ApplyDetectedCodeLine(fastOriginLoc, forceSnap: true, reanchorOrigin: true);
                double fastOriginLeft = overlay.Left;
                foreach (char c in "import ")
                    overlay.Engine.NotifyUserTypingKey(c == ' ');
                overlay.Engine.AdvanceNextLineManual(); // Ghost line finishes animating AFTER user already typed 7 chars
                AssertStep("FAST_TYPER_AHEAD_NO_OVERLAP",
                    overlay.Left > fastOriginLeft + 40.0 && overlay.LastRenderedSuffix == "asyncio",
                    $"originLeft={fastOriginLeft:0.0} -> shiftedLeft={overlay.Left:0.0} Suffix='{overlay.LastRenderedSuffix}'");

                // Toggling EraseTypedPrefix OFF mid-line must restore Left cleanly back to line origin
                overlay.ApplyOptions(
                    eraseTypedPrefix: false, singleLineMode: true, autoCaretTrack: true,
                    lineWaitMode: true, autoAdvanceTyped: false, typos: true, loop: false, singleKeyFHotkeys: true);
                AssertStep("TOGGLE_ERASE_OFF_RESTORES_ORIGIN",
                    Math.Abs(overlay.Left - 190.0) <= 3.0 && overlay.LastRenderedSuffix == "import asyncio",
                    $"restoredLeft={overlay.Left:0.0} Suffix='{overlay.LastRenderedSuffix}'");
                overlay.ApplyOptions(
                    eraseTypedPrefix: true, singleLineMode: true, autoCaretTrack: true,
                    lineWaitMode: true, autoAdvanceTyped: false, typos: true, loop: false, singleKeyFHotkeys: true);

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

                // --- LIVE WPF POPUP / DROPDOWN SHIELD (0x11) CHECK ---
                var popupChild = new Border { Width = 80, Height = 30, Background = Brushes.Black };
                var testPopup = new Popup
                {
                    PlacementTarget = overlay,
                    Placement = PlacementMode.Bottom,
                    AllowsTransparency = true,
                    Child = popupChild
                };
                Win32Helper.SetExcludePopupFromCapture(testPopup, true);
                testPopup.IsOpen = true;
                await Task.Delay(80);
                var popupSource = PresentationSource.FromVisual(popupChild) as HwndSource;
                bool popupShielded = popupSource != null && Win32Helper.IsHwndCaptureExcluded(popupSource.Handle);
                testPopup.IsOpen = false;
                AssertStep("POPUP_DROPDOWN_SHIELD_0X11",
                    popupShielded,
                    $"WPF Popup HWND=0x{(popupSource?.Handle.ToInt64() ?? 0):X} WDA_EXCLUDEFROMCAPTURE={popupShielded}");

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
                log.AppendLine(CultureInfo.InvariantCulture, $"SUMMARY: PASS={passCount} FAIL={failCount} ALL_PASS={allPassed}");
                File.WriteAllText(resultFile, log.ToString());
                overlay.Close();
                editorWin.Close();
                Shutdown(allPassed ? 0 : 2);
            }
            catch (Exception ex)
            {
                log.AppendLine(CultureInfo.InvariantCulture, $"EXCEPTION={ex}");
                File.WriteAllText(resultFile, log.ToString());
                Shutdown(3);
            }
        };

        editorWin.Show();
    }
}
