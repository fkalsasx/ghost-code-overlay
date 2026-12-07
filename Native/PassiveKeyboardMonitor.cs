using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace GhostCodeOverlay.Native;

/// <summary>
/// Non-blocking passive keyboard observer (WH_KEYBOARD_LL) used ONLY to detect when the user
/// types characters, backspaces, or presses Enter in their underlying editor so ghost text
/// erases already-typed characters in real time and advances smoothly to the next line.
/// Properly supports AltGr (Right Alt + Ctrl) on Turkish-Q / European keyboards for { } [ ] \ @ | ~!
/// Never modifies, blocks, or logs keystrokes.
/// </summary>
public sealed class PassiveKeyboardMonitor : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;

    private const uint VK_BACK = 0x08;
    private const uint VK_TAB = 0x09;
    private const uint VK_RETURN = 0x0D;
    private const uint VK_SHIFT = 0x10;
    private const uint VK_SPACE = 0x20;
    private const uint VK_LWIN = 0x5B;
    private const uint VK_RWIN = 0x5C;
    private const uint VK_LCONTROL = 0xA2;
    private const uint VK_RCONTROL = 0xA3;
    private const uint VK_LMENU = 0xA4; // Left Alt
    private const uint VK_RMENU = 0xA5; // Right Alt / AltGr

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly Dispatcher _dispatcher;
    private readonly LowLevelKeyboardProc _proc;
    private IntPtr _hookId = IntPtr.Zero;
    private volatile bool _disposed;
    private volatile bool _isSuspended;

    /// <summary>
    /// Temporarily suspends key observation (e.g. while our own CodeEditorWindow modal is open).
    /// </summary>
    public bool IsSuspended
    {
        get => _isSuspended;
        set => _isSuspended = value;
    }

    public bool IsHookActive => _hookId != IntPtr.Zero && !_disposed;

    public event Action? EnterPressed;
    public event Action<bool>? TypingKeyPressed; // bool isWhitespaceKey (Space/Tab)
    public event Action? BackspacePressed;

    public PassiveKeyboardMonitor(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _proc = HookCallback;

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = GetModuleHandle(curModule?.ModuleName);
        _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, hMod, 0);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_disposed && !_isSuspended && !_dispatcher.HasShutdownStarted
            && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            uint vk = info.vkCode;

            bool lCtrl = (GetAsyncKeyState((int)VK_LCONTROL) & 0x8000) != 0;
            bool rCtrl = (GetAsyncKeyState((int)VK_RCONTROL) & 0x8000) != 0;
            bool lAlt = (GetAsyncKeyState((int)VK_LMENU) & 0x8000) != 0;
            bool rAlt = (GetAsyncKeyState((int)VK_RMENU) & 0x8000) != 0;
            bool win = ((GetAsyncKeyState((int)VK_LWIN) & 0x8000) != 0)
                    || ((GetAsyncKeyState((int)VK_RWIN) & 0x8000) != 0);
            bool shift = (GetAsyncKeyState((int)VK_SHIFT) & 0x8000) != 0;

            if (ShouldTreatAsTypingEvent(vk, lCtrl, rCtrl, lAlt, rAlt, win, shift))
            {
                if (vk == VK_RETURN)
                {
                    _dispatcher.BeginInvoke(() => EnterPressed?.Invoke());
                }
                else if (vk == VK_BACK)
                {
                    _dispatcher.BeginInvoke(() => BackspacePressed?.Invoke());
                }
                else if (IsPrintableTypingKey(vk))
                {
                    bool isWs = (vk == VK_SPACE || vk == VK_TAB) && !rAlt;
                    _dispatcher.BeginInvoke(() => TypingKeyPressed?.Invoke(isWs));
                }
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    /// <summary>
    /// Determines whether a key event represents real typing (including AltGr symbols like { } [ ] \ @
    /// on Turkish-Q &amp; European layouts where Windows sets LControl + RMenu simultaneously!)
    /// while ignoring genuine Ctrl+key / LeftAlt+key / Win+key shortcuts and Shift+Tab unindent.
    /// </summary>
    public static bool ShouldTreatAsTypingEvent(
        uint vk,
        bool lCtrl,
        bool rCtrl,
        bool lAlt,
        bool rAlt,
        bool win = false,
        bool shift = false)
    {
        // Ignore Windows-key shortcuts (Win+D, Win+E, Win+V, Win+R, etc.)
        if (win)
            return false;

        // Ignore Shift+Tab (unindent) so it doesn't count as typing a forward character
        if (shift && vk == VK_TAB)
            return false;

        // AltGr (Right Alt) produces printable characters ({ } [ ] \ @ | ~ # $) even though Windows also sets LControl
        bool isAltGr = rAlt && !lAlt && !rCtrl;
        if (isAltGr)
            return IsPrintableTypingKey(vk);

        bool anyCtrl = lCtrl || rCtrl;
        bool anyAlt = lAlt || rAlt;
        return !anyCtrl && !anyAlt;
    }

    public static bool IsPrintableTypingKey(uint vk)
    {
        return vk == VK_SPACE
            || vk == VK_TAB
            || (vk >= 0x30 && vk <= 0x39) // 0-9 (and AltGr symbols { [ ] } \)
            || (vk >= 0x41 && vk <= 0x5A) // A-Z (and AltGr @, €)
            || (vk >= 0x60 && vk <= 0x6F) // Numpad digits & operators
            || (vk >= 0xBA && vk <= 0xE2); // OEM punctuation & international keys (ğ, ü, ş, ı, ö, ç, <, >)
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }
}
