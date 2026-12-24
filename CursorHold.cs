using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Keeps the cursor still, and stops scrolling, during a gesture. While drawing it also stops clicks.</summary>
public sealed class CursorHold : IDisposable
{
    const int WH_MOUSE_LL = 14;
    const int Move = 0x200, LeftDown = 0x201, LeftUp = 0x202, RightDown = 0x204, RightUp = 0x205, Wheel = 0x20A, HWheel = 0x20E;
    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    readonly HookProc _proc; // referenced so the collector leaves it alone
    readonly IntPtr _hook;
    readonly Func<bool> _hold, _holdClicks;
    bool _leftSwallowed, _rightSwallowed;

    public CursorHold(Func<bool> hold, Func<bool> holdClicks)
    {
        (_hold, _holdClicks) = (hold, holdClicks);
        // MSLLHOOKSTRUCT keeps dwExtraInfo at 24; our own scrolling must get through.
        _proc = (code, w, l) => code >= 0 && (nuint)Marshal.ReadIntPtr(l, 24) != Native.Tag && Swallow((int)w) ? 1 : CallNextHookEx(0, code, w, l);
        _hook = SetWindowsHookExW(WH_MOUSE_LL, _proc, GetModuleHandleW(null), 0);
        if (_hook == 0) throw new System.ComponentModel.Win32Exception();
    }

    // A release is swallowed only with its press, so no app is left with a stuck button.
    bool Swallow(int message) => message switch
    {
        Move or Wheel or HWheel => _hold(),
        LeftDown => _leftSwallowed = _holdClicks(),
        RightDown => _rightSwallowed = _holdClicks(),
        LeftUp => Take(ref _leftSwallowed),
        RightUp => Take(ref _rightSwallowed),
        _ => false
    };

    static bool Take(ref bool flag) { bool was = flag; flag = false; return was; }

    public void Dispose() => UnhookWindowsHookEx(_hook);

    [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookExW(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string? name);
}
