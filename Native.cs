using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Key presses, wheel turns and facts about the window in front.</summary>
public static unsafe class Native
{
    /// <summary>Marks our own wheel turns so the cursor hold lets them through.</summary>
    public const nuint Tag = 0x45524C;

    public const byte Ctrl = 0x11, Shift = 0x10, Win = 0x5B, Tab = 0x09, Left = 0x25, Right = 0x27,
        Mute = 0xAD, NextTrack = 0xB0, PreviousTrack = 0xB1, PlayPause = 0xB3;

    /// <summary>Presses the keys in order and releases them in reverse, e.g. Press(Ctrl, Tab).</summary>
    public static void Press(params ReadOnlySpan<byte> keys)
    {
        foreach (byte k in keys) keybd_event(k, 0, Extended(k), Tag);
        for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, Extended(keys[i]) | 2, Tag);
    }

    static uint Extended(byte key) => key is Left or Right or Win or >= 0xA6 and <= 0xB7 ? 1u : 0;

    /// <summary>120 is one notch. Positive is up, or right when sideways.</summary>
    public static void Wheel(int amount, bool sideways = false) => mouse_event(sideways ? 0x1000u : 0x800u, 0, 0, amount, Tag);

    public static void Zoom(int notches)
    {
        keybd_event(Ctrl, 0, 0, Tag);
        Wheel(120 * notches);
        keybd_event(Ctrl, 0, 2, Tag);
    }

    /// <summary>Windows lets only the app with the latest input bring a window to the front; an empty mouse event makes that us.</summary>
    public static void AllowForeground()
    {
        mouse_event(0, 0, 0, 0, Tag);
        AllowSetForegroundWindow(-1);
    }

    public static string ForegroundTitle()
    {
        char* text = stackalloc char[256];
        return new string(text, 0, GetWindowTextW(GetForegroundWindow(), text, 256));
    }

    /// <summary>Program name without ".exe", or an empty string.</summary>
    public static string ForegroundApp()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint id);
        return ProcessName(id);
    }

    public static string ProcessName(uint id)
    {
        if (id == 0) return "";
        try { using var p = Process.GetProcessById((int)id); return p.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; } // it just closed
    }

    [DllImport("user32")] public static extern bool LockWorkStation();
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr window, char* text, int max);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32")] static extern void mouse_event(uint flags, int dx, int dy, int data, nuint extra);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
}
