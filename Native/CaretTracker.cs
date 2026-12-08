using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Media;
using Accessibility;

namespace GhostCodeOverlay.Native;

public readonly record struct CodeLineLocation(
    double CaretX,
    double LineLeftX,
    double LineTopY,
    double LineHeight,
    IntPtr TargetWindowHwnd,
    string SourceMethod,
    bool HasExactLineStart,
    string? TypedTextBeforeCaret);

/// <summary>
/// Thread-safe multi-engine active code-line & live caret detector for Windows 10/11:
/// 1) UI Automation TextPattern (VS Code, Antigravity, Cursor, Win11 Notepad, Visual Studio, Chrome, Edge)
///    including exact caret X, empty-line Y fallback, AND live TypedTextBeforeCaret!
/// 2) Win32 GetGUIThreadInfo rcCaret (Notepad++, Visual Studio classic, Win32 Edit/RichEdit)
/// 3) Official Accessibility.IAccessible OBJID_CARET (Chromium, Electron, JetBrains, Firefox, Win32)
/// Always ignores our own GhostCodeOverlay process windows (unless allowSelfWindowForTesting=true).
/// </summary>
public static class CaretTracker
{
    private const uint OBJID_CARET = 0xFFFFFFF8;
    private static readonly Guid IID_IAccessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");
    private static readonly int SelfProcessId = Environment.ProcessId;

    private static readonly HashSet<string> KnownEditorProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Code", "Code - Insiders", "Cursor", "Antigravity", "Windsurf",
        "devenv", "notepad", "notepad++", "sublime_text",
        "idea64", "pycharm64", "webstorm64", "rider64", "clion64", "goland64", "studio64",
        "chrome", "msedge", "brave", "firefox", "WindowsTerminal"
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsHungAppWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(
        IntPtr hwnd,
        uint dwObjectID,
        ref Guid riid,
        [MarshalAs(UnmanagedType.IUnknown)] out object? ppvObject);

    public static (double ScaleX, double ScaleY) GetDpiScale(Visual visual)
    {
        var source = PresentationSource.FromVisual(visual);
        if (source?.CompositionTarget != null)
        {
            var m = source.CompositionTarget.TransformToDevice;
            if (m.M11 > 0.1 && m.M22 > 0.1)
                return (m.M11, m.M22);
        }
        return (1.0, 1.0);
    }

    public static IntPtr GetForegroundExternalWindow()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return IntPtr.Zero;
        if (GetWindowThreadProcessId(fg, out uint pid) == 0) return IntPtr.Zero;
        return pid == (uint)SelfProcessId ? IntPtr.Zero : fg;
    }

    public static uint GetProcessIdForWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return 0;
        return GetWindowThreadProcessId(hwnd, out uint pid) == 0 ? 0 : pid;
    }

    /// <summary>
    /// Returns true if the currently focused foreground window belongs to either GhostCodeOverlay itself
    /// or the locked target editor process (so switching to Discord/OBS/Browser triggers Focus Lock Auto-Hide).
    /// </summary>
    public static bool IsForegroundSelfOrTargetProcess(uint trackedEditorPid)
    {
        if (trackedEditorPid == 0) return true;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        if (GetWindowThreadProcessId(fg, out uint fgPid) == 0) return false;
        return fgPid == (uint)SelfProcessId || fgPid == trackedEditorPid;
    }

    public static bool TryFindActiveCodeLine(
        double dpiScaleX,
        double dpiScaleY,
        IntPtr preferredExternalHwnd,
        out CodeLineLocation location,
        bool deepTreeScan = false,
        bool allowSelfWindowForTesting = false)
    {
        location = default;
        if (dpiScaleX <= 0.1) dpiScaleX = 1.0;
        if (dpiScaleY <= 0.1) dpiScaleY = 1.0;

        IntPtr fg = GetForegroundWindow();
        uint fgPid = 0;
        if (fg != IntPtr.Zero)
            _ = GetWindowThreadProcessId(fg, out fgPid);

        bool fgIsSelf = !allowSelfWindowForTesting && fgPid == (uint)SelfProcessId;

        IntPtr targetHwnd = (!fgIsSelf && fg != IntPtr.Zero)
            ? fg
            : (preferredExternalHwnd != IntPtr.Zero && IsWindowVisible(preferredExternalHwnd) && !IsIconic(preferredExternalHwnd)
                ? preferredExternalHwnd
                : FindTopmostCodeEditorWindow());

        if (targetHwnd == IntPtr.Zero || IsHungAppWindow(targetHwnd))
            return false;

        if (TryGetViaUiAutomation(dpiScaleX, dpiScaleY, targetHwnd, fgIsSelf, deepTreeScan, allowSelfWindowForTesting, out location))
            return true;

        if (TryGetViaWin32Caret(dpiScaleX, dpiScaleY, targetHwnd, out location))
            return true;

        if (TryGetViaMsaaCaret(dpiScaleX, dpiScaleY, targetHwnd, out location))
            return true;

        return false;
    }

    private static bool TryGetViaUiAutomation(
        double scaleX,
        double scaleY,
        IntPtr targetHwnd,
        bool fgIsSelf,
        bool deepTreeScan,
        bool allowSelfWindowForTesting,
        out CodeLineLocation location)
    {
        location = default;

        try
        {
            if (!fgIsSelf)
            {
                AutomationElement? focused = AutomationElement.FocusedElement;
                if (focused != null && (allowSelfWindowForTesting || focused.Current.ProcessId != SelfProcessId))
                {
                    if (TryExtractTextPatternLine(scaleX, scaleY, focused, targetHwnd, out location))
                        return true;
                }
            }

            if (!deepTreeScan)
                return false;

            var root = AutomationElement.FromHandle(targetHwnd);
            if (root == null) return false;

            var textCond = new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true);
            var candidates = root.FindAll(TreeScope.Descendants, textCond);
            AutomationElement? bestCandidate = null;
            double bestArea = 0;

            foreach (AutomationElement candidate in candidates)
            {
                try
                {
                    if (candidate.Current.HasKeyboardFocus)
                    {
                        bestCandidate = candidate;
                        break;
                    }
                    Rect br = candidate.Current.BoundingRectangle;
                    double area = br.IsEmpty ? 0 : br.Width * br.Height;
                    if (area > bestArea)
                    {
                        bestArea = area;
                        bestCandidate = candidate;
                    }
                }
                catch { }
            }

            if (bestCandidate != null && TryExtractTextPatternLine(scaleX, scaleY, bestCandidate, targetHwnd, out location))
                return true;

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryExtractTextPatternLine(
        double scaleX,
        double scaleY,
        AutomationElement element,
        IntPtr targetHwnd,
        out CodeLineLocation location)
    {
        location = default;

        if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object? patternObj) || patternObj is not TextPattern tp)
            return false;

        TextPatternRange[] selection;
        try
        {
            selection = tp.GetSelection();
        }
        catch
        {
            return false;
        }

        if (selection == null || selection.Length == 0)
            return false;

        TextPatternRange caretRange = selection[0];
        Rect elemBounds = element.Current.BoundingRectangle;

        // 1. Direct caret / selection rect
        Rect caretPx = FirstSaneRect(caretRange.GetBoundingRectangles());

        // 2. Enclosing line rect + actual typed text before the caret on this line
        Rect linePx = Rect.Empty;
        string? typedBeforeCaret = null;
        try
        {
            var lineRange = caretRange.Clone();
            lineRange.ExpandToEnclosingUnit(TextUnit.Line);
            linePx = FirstSaneRect(lineRange.GetBoundingRectangles());

            var prefixRange = caretRange.Clone();
            prefixRange.MoveEndpointByRange(TextPatternRangeEndpoint.Start, lineRange, TextPatternRangeEndpoint.Start);
            typedBeforeCaret = (prefixRange.GetText(300) ?? string.Empty).Replace("\r", "").Replace("\n", "");
        }
        catch { }

        // 3. Probe 1 char right (when caret sits at col 0 of a non-empty line)
        if (caretPx.IsEmpty)
        {
            try
            {
                var rightChar = caretRange.Clone();
                int moved = rightChar.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1);
                if (moved > 0)
                {
                    string ch = rightChar.GetText(1);
                    if (!string.IsNullOrEmpty(ch) && ch != "\r" && ch != "\n")
                    {
                        Rect rc = FirstSaneRect(rightChar.GetBoundingRectangles());
                        if (!rc.IsEmpty)
                        {
                            caretPx = new Rect(rc.Left, rc.Top, 2, rc.Height);
                            if (linePx.IsEmpty) linePx = rc;
                        }
                    }
                }
            }
            catch { }
        }

        // 4. Probe 1 char left (when caret is at end of a non-empty line)
        if (caretPx.IsEmpty)
        {
            try
            {
                var leftChar = caretRange.Clone();
                int moved = leftChar.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
                if (moved < 0)
                {
                    string ch = leftChar.GetText(1);
                    Rect rc = FirstSaneRect(leftChar.GetBoundingRectangles());
                    if (!rc.IsEmpty && ch != "\r" && ch != "\n")
                    {
                        caretPx = new Rect(rc.Right, rc.Top, 2, rc.Height);
                        if (linePx.IsEmpty) linePx = rc;
                    }
                }
            }
            catch { }
        }

        // 5. EMPTY-LINE FALLBACK (brand-new empty line right after pressing Enter!)
        if (caretPx.IsEmpty && linePx.IsEmpty)
        {
            try
            {
                var probe = caretRange.Clone();
                int emptyLinesBack = 0;
                for (int step = 1; step <= 10; step++)
                {
                    int moved = probe.Move(TextUnit.Line, -1);
                    if (moved == 0) break;
                    emptyLinesBack++;

                    var expanded = probe.Clone();
                    expanded.ExpandToEnclosingUnit(TextUnit.Line);
                    Rect prevRect = FirstSaneRect(expanded.GetBoundingRectangles());
                    if (!prevRect.IsEmpty)
                    {
                        double newY = prevRect.Top + (prevRect.Height * emptyLinesBack);
                        double lineLeft = prevRect.Left;
                        caretPx = new Rect(lineLeft, newY, 2, prevRect.Height);
                        linePx = new Rect(lineLeft, newY, prevRect.Width, prevRect.Height);
                        typedBeforeCaret ??= string.Empty;
                        break;
                    }
                }

                if (caretPx.IsEmpty && !elemBounds.IsEmpty && elemBounds.Width > 40 && elemBounds.Height > 20)
                {
                    double estH = 19.0 * scaleY;
                    caretPx = new Rect(elemBounds.Left + (4 * scaleX), elemBounds.Top + (4 * scaleY), 2, estH);
                    linePx = caretPx;
                    typedBeforeCaret ??= string.Empty;
                }
            }
            catch { }
        }

        if (caretPx.IsEmpty && linePx.IsEmpty)
            return false;

        Rect bestPx = !caretPx.IsEmpty ? caretPx : linePx;
        double topPx = !linePx.IsEmpty ? linePx.Top : bestPx.Top;
        double heightPx = (!linePx.IsEmpty && linePx.Height >= 8) ? linePx.Height : bestPx.Height;

        // Right edge of caret rect ensures ghost suffix ALWAYS starts strictly after the cursor!
        double caretRightPx = bestPx.Width <= 8 ? bestPx.Right : bestPx.Left;
        double lineLeftPx = !linePx.IsEmpty ? linePx.Left : bestPx.Left;
        bool hasExactLineStart = !linePx.IsEmpty;

        if (!elemBounds.IsEmpty && (topPx < elemBounds.Top - 50 || topPx > elemBounds.Bottom + 50))
            return false;

        // If UIA reports empty prefix text even though the caret is clearly to the right of line start,
        // this editor's virtualized UIA TextPattern is not exposing line text -> return null so we don't
        // falsely wipe keyboard-tracked progress every 120ms and flash ghost text over typed characters!
        if (string.IsNullOrEmpty(typedBeforeCaret) && !caretPx.IsEmpty && !linePx.IsEmpty && caretPx.Left > linePx.Left + 4.0)
            typedBeforeCaret = null;

        location = new CodeLineLocation(
            CaretX: caretRightPx / scaleX,
            LineLeftX: lineLeftPx / scaleX,
            LineTopY: topPx / scaleY,
            LineHeight: Math.Clamp(heightPx / scaleY, 12.0, 60.0),
            TargetWindowHwnd: targetHwnd,
            SourceMethod: "UIA",
            HasExactLineStart: hasExactLineStart,
            TypedTextBeforeCaret: typedBeforeCaret);
        return true;
    }

    private static bool TryGetViaWin32Caret(double scaleX, double scaleY, IntPtr targetHwnd, out CodeLineLocation location)
    {
        location = default;

        uint threadId = GetWindowThreadProcessId(targetHwnd, out _);
        if (threadId == 0) return false;

        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(threadId, ref gti))
            return false;

        if (gti.hwndCaret == IntPtr.Zero || gti.rcCaret.Bottom <= gti.rcCaret.Top)
            return false;

        // Use Right edge of rcCaret so ghost suffix starts strictly after the blinking caret bar
        var pt = new POINT { X = Math.Max(gti.rcCaret.Left, gti.rcCaret.Right), Y = gti.rcCaret.Top };
        if (!ClientToScreen(gti.hwndCaret, ref pt))
            return false;

        int hPx = Math.Max(10, gti.rcCaret.Bottom - gti.rcCaret.Top);
        if (hPx > 140) return false;

        location = new CodeLineLocation(
            CaretX: pt.X / scaleX,
            LineLeftX: pt.X / scaleX,
            LineTopY: pt.Y / scaleY,
            LineHeight: Math.Clamp(hPx / scaleY, 12.0, 60.0),
            TargetWindowHwnd: targetHwnd,
            SourceMethod: "Win32",
            HasExactLineStart: false,
            TypedTextBeforeCaret: null);
        return true;
    }

    private static bool TryGetViaMsaaCaret(double scaleX, double scaleY, IntPtr targetHwnd, out CodeLineLocation location)
    {
        location = default;

        uint threadId = GetWindowThreadProcessId(targetHwnd, out _);
        IntPtr focusHwnd = targetHwnd;
        if (threadId != 0)
        {
            var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            if (GetGUIThreadInfo(threadId, ref gti) && gti.hwndFocus != IntPtr.Zero)
                focusHwnd = gti.hwndFocus;
        }

        Guid iid = IID_IAccessible;
        int hr = AccessibleObjectFromWindow(focusHwnd, OBJID_CARET, ref iid, out object? obj);
        if (hr != 0 || obj is not IAccessible acc)
            return false;

        try
        {
            acc.accLocation(out int left, out int top, out int width, out int height, 0);
            if (height < 8 || height > 140 || (left == 0 && top == 0))
                return false;

            int rightX = left + Math.Clamp(width, 0, 6);

            location = new CodeLineLocation(
                CaretX: rightX / scaleX,
                LineLeftX: left / scaleX,
                LineTopY: top / scaleY,
                LineHeight: Math.Clamp(height / scaleY, 12.0, 60.0),
                TargetWindowHwnd: targetHwnd,
                SourceMethod: "MSAA",
                HasExactLineStart: false,
                TypedTextBeforeCaret: null);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (Marshal.IsComObject(acc))
                Marshal.ReleaseComObject(acc);
        }
    }

    private static IntPtr FindTopmostCodeEditorWindow()
    {
        IntPtr found = IntPtr.Zero;
        var pidIsEditor = new Dictionary<uint, bool>();

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || IsHungAppWindow(hwnd))
                return true;

            // Skip tiny floating tooltips, IME popups, and zero-size helper windows
            if (!GetWindowRect(hwnd, out RECT rc)
                || (rc.Right - rc.Left) < 200
                || (rc.Bottom - rc.Top) < 120)
                return true;

            if (GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == 0 || pid == (uint)SelfProcessId)
                return true;

            if (!pidIsEditor.TryGetValue(pid, out bool isEditor))
            {
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    isEditor = KnownEditorProcesses.Contains(proc.ProcessName);
                }
                catch
                {
                    isEditor = false;
                }
                pidIsEditor[pid] = isEditor;
            }

            if (isEditor)
            {
                found = hwnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    public static Point GetMouseDipPoint(double scaleX, double scaleY)
    {
        if (scaleX <= 0.1) scaleX = 1.0;
        if (scaleY <= 0.1) scaleY = 1.0;

        if (!GetCursorPos(out POINT pt))
            return new Point(300, 240);

        return new Point(pt.X / scaleX, pt.Y / scaleY);
    }

    private static Rect FirstSaneRect(Rect[]? rects)
    {
        if (rects == null || rects.Length == 0)
            return Rect.Empty;

        foreach (var r in rects)
        {
            if (!r.IsEmpty && r.Height >= 6 && r.Height <= 160 && (r.Left != 0 || r.Top != 0))
                return r;
        }
        return Rect.Empty;
    }
}
