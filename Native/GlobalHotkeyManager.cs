using System.Windows;
using System.Windows.Interop;

namespace GhostCodeOverlay.Native;

public sealed class GlobalHotkeyManager : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 0x5100;
    private int _failedCount;
    private bool _disposed;

    public int RegisteredCount => _handlers.Count;
    public int FailedCount => _failedCount;

    public GlobalHotkeyManager(Window window)
    {
        _hwnd = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_hwnd)
            ?? throw new InvalidOperationException("Window HWND is not initialized yet.");
        _source.AddHook(WndProc);
    }

    public bool Register(uint modifiers, uint virtualKey, Action callback)
    {
        int id = _nextId++;
        if (!Win32Helper.RegisterHotKey(_hwnd, id, modifiers | Win32Helper.MOD_NOREPEAT, virtualKey))
        {
            _failedCount++;
            return false;
        }

        _handlers[id] = callback;
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Helper.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_handlers.TryGetValue(id, out var action))
            {
                action();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            foreach (int id in _handlers.Keys)
            {
                Win32Helper.UnregisterHotKey(_hwnd, id);
            }
            _handlers.Clear();
            _source.RemoveHook(WndProc);
        }
        catch { }
    }
}
