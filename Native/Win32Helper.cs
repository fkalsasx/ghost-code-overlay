using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace GhostCodeOverlay.Native;

public static class Win32Helper
{
    public const uint WDA_NONE = 0x00000000;
    public const uint WDA_MONITOR = 0x00000001;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_NONE = 0x0000;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowDisplayAffinity(IntPtr hWnd, out uint pdwAffinity);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(IntPtr hdc, int nXPos, int nYPos);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(
        IntPtr hdcDest, int xDest, int yDest, int width, int height,
        IntPtr hdcSrc, int xSrc, int ySrc, uint rop);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    private const uint MONITOR_DEFAULTTONULL = 0x00000000;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private const uint SRCCOPY = 0x00CC0020;
    private const uint CAPTUREBLT = 0x40000000;

    private static long GetWindowLongPtr(IntPtr hWnd, int nIndex)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex).ToInt64()
            : GetWindowLong32(hWnd, nIndex);
    }

    private static void SetWindowLongPtr(IntPtr hWnd, int nIndex, long value)
    {
        if (IntPtr.Size == 8)
            _ = SetWindowLongPtr64(hWnd, nIndex, new IntPtr(value));
        else
            _ = SetWindowLong32(hWnd, nIndex, unchecked((int)value));
    }

    /// <summary>
    /// Returns true on Windows 10 version 2004 (Build 19041+) and Windows 11, where
    /// WDA_EXCLUDEFROMCAPTURE (0x11) is natively supported by DWM.
    /// </summary>
    public static bool IsCaptureExclusionSupported()
    {
        var v = Environment.OSVersion.Version;
        return v.Major > 10 || (v.Major == 10 && v.Build >= 19041);
    }

    /// <summary>
    /// Excludes a WPF window from OBS, Discord, Zoom, Teams, Google Meet, Chrome/Edge share,
    /// BitBlt, DXGI Desktop Duplication, and Windows Graphics Capture (WGC).
    /// Call in OnSourceInitialized (before first paint) AND verify continuously via watchdog.
    /// </summary>
    public static (bool Success, uint ActiveAffinity, int LastError) ApplyCaptureExclusion(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        return ApplyCaptureExclusion(hwnd);
    }

    public static (bool Success, uint ActiveAffinity, int LastError) ApplyCaptureExclusion(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return (false, 0, -1);

        bool ok = SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
        int err = ok ? 0 : Marshal.GetLastWin32Error();
        GetWindowDisplayAffinity(hwnd, out uint activeAffinity);
        return (ok && activeAffinity == WDA_EXCLUDEFROMCAPTURE, activeAffinity, err);
    }

    public static readonly DependencyProperty ExcludePopupFromCaptureProperty =
        DependencyProperty.RegisterAttached(
            "ExcludePopupFromCapture",
            typeof(bool),
            typeof(Win32Helper),
            new PropertyMetadata(false, OnExcludePopupFromCaptureChanged));

    public static void SetExcludePopupFromCapture(DependencyObject d, bool value) =>
        d.SetValue(ExcludePopupFromCaptureProperty, value);

    public static bool GetExcludePopupFromCapture(DependencyObject d) =>
        (bool)d.GetValue(ExcludePopupFromCaptureProperty);

    private static void OnExcludePopupFromCaptureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Popup popup)
        {
            popup.Opened -= OnShieldedPopupOpened;
            if ((bool)e.NewValue)
                popup.Opened += OnShieldedPopupOpened;
        }
    }

    private static void OnShieldedPopupOpened(object? sender, EventArgs e)
    {
        if (sender is Popup popup)
            ProtectPopupVisual(popup.Child);
    }

    /// <summary>
    /// Shields a WPF Popup or ToolTip HWND with WDA_EXCLUDEFROMCAPTURE (0x11) + WS_EX_TOOLWINDOW
    /// so ComboBox dropdowns and tooltips can NEVER leak into OBS or live screen sharing.
    /// </summary>
    public static bool ProtectPopupVisual(System.Windows.Media.Visual? visual)
    {
        if (visual == null) return false;
        if (PresentationSource.FromVisual(visual) is not HwndSource source || source.Handle == IntPtr.Zero)
            return false;

        HideFromAltTab(source.Handle);
        var (ok, _, _) = ApplyCaptureExclusion(source.Handle);
        return ok;
    }

    public static bool IsHwndCaptureExcluded(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        return GetWindowDisplayAffinity(hwnd, out uint affinity) && affinity == WDA_EXCLUDEFROMCAPTURE;
    }

    /// <summary>
    /// Returns true ONLY if the specified DIP coordinate actually lies inside an active monitor.
    /// Prevents restoring saved windows into empty dead zones of L-shaped or disconnected multi-monitor layouts!
    /// </summary>
    public static bool IsPointOnAnyMonitorDip(double dipX, double dipY, double scaleX, double scaleY)
    {
        if (double.IsNaN(dipX) || double.IsNaN(dipY) || double.IsInfinity(dipX) || double.IsInfinity(dipY))
            return false;

        if (scaleX <= 0.1) scaleX = 1.0;
        if (scaleY <= 0.1) scaleY = 1.0;

        try
        {
            var pt = new POINT
            {
                X = (int)Math.Round(dipX * scaleX),
                Y = (int)Math.Round(dipY * scaleY)
            };
            return MonitorFromPoint(pt, MONITOR_DEFAULTTONULL) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Returns the work area (in WPF DIPs) of the monitor containing the specified DIP point.
    /// Prevents multi-monitor setups from clamping windows back to the primary monitor or bleeding across seams.
    /// </summary>
    public static Rect GetMonitorWorkAreaDip(double dipX, double dipY, double scaleX, double scaleY)
    {
        if (scaleX <= 0.1) scaleX = 1.0;
        if (scaleY <= 0.1) scaleY = 1.0;

        try
        {
            var pt = new POINT
            {
                X = (int)Math.Round(dipX * scaleX),
                Y = (int)Math.Round(dipY * scaleY)
            };
            IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
            if (hMon != IntPtr.Zero)
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(hMon, ref info))
                {
                    double left = info.rcWork.Left / scaleX;
                    double top = info.rcWork.Top / scaleY;
                    double width = Math.Max(100, (info.rcWork.Right - info.rcWork.Left) / scaleX);
                    double height = Math.Max(100, (info.rcWork.Bottom - info.rcWork.Top) / scaleY);
                    return new Rect(left, top, width, height);
                }
            }
        }
        catch { }

        return SystemParameters.WorkArea;
    }

    /// <summary>
    /// Watchdog verification: confirms WDA_EXCLUDEFROMCAPTURE (0x11) is still active in DWM.
    /// If Windows/GPU/DPI reset dropped it, immediately reapplies it.
    /// </summary>
    public static (bool IsProtected, uint ActiveAffinity, bool WasReapplied) EnsureCaptureExclusionActive(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return (false, 0, false);

        if (GetWindowDisplayAffinity(hwnd, out uint affinity) && affinity == WDA_EXCLUDEFROMCAPTURE)
            return (true, affinity, false);

        bool ok = SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
        GetWindowDisplayAffinity(hwnd, out affinity);
        return (ok && affinity == WDA_EXCLUDEFROMCAPTURE, affinity, true);
    }

    /// <summary>
    /// Hides the window from Alt+Tab, Win+Tab Task View, and Windows Taskbar live thumbnails.
    /// </summary>
    public static void HideFromAltTab(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        HideFromAltTab(hwnd);
    }

    public static void HideFromAltTab(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        exStyle |= WS_EX_TOOLWINDOW;
        exStyle &= ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, exStyle);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
    }

    /// <summary>
    /// Marks a window with WS_EX_NOACTIVATE so clicking its buttons NEVER steals focus
    /// or hides the active blinking caret inside VS Code / Notepad / browser editors.
    /// </summary>
    public static void SetNoActivate(Window window, bool enable)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        if (enable)
            exStyle |= WS_EX_NOACTIVATE;
        else
            exStyle &= ~WS_EX_NOACTIVATE;

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, exStyle);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
    }

    /// <summary>
    /// Enables or disables click-through so mouse clicks pass cleanly to the editor underneath.
    /// </summary>
    public static void SetClickThrough(Window window, bool enable)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        if (enable)
        {
            exStyle |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE;
        }
        else
        {
            exStyle &= ~WS_EX_TRANSPARENT;
            exStyle &= ~WS_EX_NOACTIVATE;
        }

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, exStyle);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        // Immediately re-assert capture exclusion after any exStyle mutation.
        SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
    }

    public static bool IsHiddenFromAltTab(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        return (exStyle & WS_EX_TOOLWINDOW) != 0 && (exStyle & WS_EX_APPWINDOW) == 0;
    }

    /// <summary>
    /// Captures a live desktop rectangle via BitBlt (simulating screen capture) and checks
    /// whether a bright magenta (#FF00FF) sentinel swatch leaked into the captured pixels.
    /// Returns a frozen WPF BitmapSource so the Verification Dashboard can display live proof!
    /// </summary>
    public static (BitmapSource? Preview, bool SentinelDetected) CaptureDesktopRegionProof(int screenX, int screenY, int width, int height)
    {
        if (width <= 0 || height <= 0) return (null, false);

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return (null, false);

        IntPtr memDc = IntPtr.Zero;
        IntPtr hBmp = IntPtr.Zero;
        IntPtr old = IntPtr.Zero;

        try
        {
            memDc = CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero) return (null, false);

            hBmp = CreateCompatibleBitmap(screenDc, width, height);
            if (hBmp == IntPtr.Zero) return (null, false);

            old = SelectObject(memDc, hBmp);
            BitBlt(memDc, 0, 0, width, height, screenDc, screenX, screenY, SRCCOPY | CAPTUREBLT);

            // Sample a 3x3 grid inside the captured region to confirm no magenta sentinel (#FF00FF) leaked
            bool leaked = false;
            for (int gy = 1; gy <= 3 && !leaked; gy++)
            {
                for (int gx = 1; gx <= 3 && !leaked; gx++)
                {
                    int sx = (width * gx) / 4;
                    int sy = (height * gy) / 4;
                    uint colorRef = GetPixel(memDc, sx, sy);
                    byte r = (byte)(colorRef & 0xFF);
                    byte g = (byte)((colorRef >> 8) & 0xFF);
                    byte b = (byte)((colorRef >> 16) & 0xFF);
                    if (r > 235 && g < 20 && b > 235)
                        leaked = true;
                }
            }

            var bmpSource = Imaging.CreateBitmapSourceFromHBitmap(
                hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bmpSource.Freeze();
            return (bmpSource, leaked);
        }
        catch
        {
            return (null, false);
        }
        finally
        {
            if (old != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, old);
            if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            _ = ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>
    /// Captures a single pixel from the desktop via BitBlt for self-testing.
    /// </summary>
    public static (byte R, byte G, byte B) SampleCapturedDesktopPixel(int screenX, int screenY)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return (0, 0, 0);

        IntPtr memDc = IntPtr.Zero;
        IntPtr bmp = IntPtr.Zero;
        IntPtr old = IntPtr.Zero;

        try
        {
            memDc = CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero) return (0, 0, 0);

            bmp = CreateCompatibleBitmap(screenDc, 1, 1);
            if (bmp == IntPtr.Zero) return (0, 0, 0);

            old = SelectObject(memDc, bmp);
            BitBlt(memDc, 0, 0, 1, 1, screenDc, screenX, screenY, SRCCOPY | CAPTUREBLT);
            uint colorRef = GetPixel(memDc, 0, 0);
            byte r = (byte)(colorRef & 0xFF);
            byte g = (byte)((colorRef >> 8) & 0xFF);
            byte b = (byte)((colorRef >> 16) & 0xFF);
            return (r, g, b);
        }
        finally
        {
            if (old != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, old);
            if (bmp != IntPtr.Zero) DeleteObject(bmp);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            _ = ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}
