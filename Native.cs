using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Key presses, wheel turns and facts about the window in front.</summary>
public static unsafe class Native
{
    /// <summary>Marks our own wheel turns so the cursor hold lets them through.</summary>
    public const nuint Tag = 0x45524C;

    public const byte Ctrl = 0x11, Shift = 0x10, Alt = 0x12, Win = 0x5B, Tab = 0x09, Left = 0x25, Right = 0x27,
        Mute = 0xAD, NextTrack = 0xB0, PreviousTrack = 0xB1, PlayPause = 0xB3;

    /// <summary>Presses the keys in order and releases them in reverse, e.g. Press(Ctrl, Tab).</summary>
    public static void Press(params ReadOnlySpan<byte> keys)
    {
        foreach (byte k in keys) keybd_event(k, Scan(k), Extended(k), Tag);
        for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], Scan(keys[i]), Extended(keys[i]) | 2, Tag);
    }

    // Page up to down, insert, delete, both Windows keys, menu, keypad divide, num lock, browser and media keys.
    static uint Extended(byte key) => key is >= 0x21 and <= 0x28 or 0x2D or 0x2E or >= Win and <= 0x5D or 0x6F or 0x90 or >= 0xA6 and <= 0xB7 ? 1u : 0;

    static byte Scan(byte key) => (byte)MapVirtualKeyW(key, 0);

    /// <summary>What a punctuation key types on this keyboard layout, or 0.</summary>
    public static char Typed(byte key) => (char)(MapVirtualKeyW(key, 2) & 0x7FFF);

    public static bool IsDown(int key) => GetAsyncKeyState(key) < 0;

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
        const int most = 1024; // a website's name comes after the page's, which can be long
        char* text = stackalloc char[most];
        return new string(text, 0, GetWindowTextW(GetForegroundWindow(), text, most));
    }

    /// <summary>Program name without ".exe", or an empty string.</summary>
    public static string ForegroundApp() => AppOf(GetForegroundWindow());

    static (uint Id, string Name) _last;

    public static string AppOf(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint id);
        string name = _last.Id == id ? _last.Name : ProcessName(id); // asked at every touch, and looking it up is slow
        _last = (id, name);
        if (name != "ApplicationFrameHost") return name;
        // Windows' own frame around a store app; the app is the window inside.
        var inside = FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null);
        if (inside == 0) return name;
        GetWindowThreadProcessId(inside, out id);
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
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string type, string? title);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr window, char* text, int max);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32")] static extern void mouse_event(uint flags, int dx, int dy, int data, nuint extra);
    [DllImport("user32")] static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
}
