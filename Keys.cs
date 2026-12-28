using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Shortcuts written as text, such as "Ctrl+Shift+Z".</summary>
public static class Combo
{
    static readonly Dictionary<byte, string> Names = Build();
    static readonly Dictionary<string, byte> Codes = Names.ToDictionary(n => n.Value, n => n.Key, StringComparer.OrdinalIgnoreCase);

    static Dictionary<byte, string> Build()
    {
        var names = new Dictionary<byte, string>
        {
            [Native.Ctrl] = "Ctrl", [Native.Alt] = "Alt", [Native.Shift] = "Shift", [Native.Win] = "Win",
            [0x08] = "Backspace", [Native.Tab] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x14] = "Caps Lock", [0x1B] = "Esc", [0x20] = "Space",
            [0x21] = "Page Up", [0x22] = "Page Down", [0x23] = "End", [0x24] = "Home", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
            [0x2C] = "Print Screen", [0x2D] = "Insert", [0x2E] = "Delete", [0x5D] = "Menu",
            [0x6A] = "Num *", [0x6B] = "Num Plus", [0x6D] = "Num -", [0x6E] = "Num .", [0x6F] = "Num /", [0x90] = "Num Lock", [0x91] = "Scroll Lock",
            [0xA6] = "Browser Back", [0xA7] = "Browser Forward", [0xA8] = "Browser Refresh",
            [Native.Mute] = "Mute", [0xAE] = "Volume Down", [0xAF] = "Volume Up",
            [Native.NextTrack] = "Next Track", [Native.PreviousTrack] = "Previous Track", [0xB2] = "Stop", [Native.PlayPause] = "Play",
            // Punctuation is saved by its place on a US keyboard, but shown as this keyboard has it.
            [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
        };
        for (char c = '0'; c <= '9'; c++) { names[(byte)c] = c.ToString(); names[(byte)(c + 0x30)] = $"Num {c}"; }
        for (char c = 'A'; c <= 'Z'; c++) names[(byte)c] = c.ToString();
        for (int i = 1; i <= 24; i++) names[(byte)(0x6F + i)] = $"F{i}";
        return names;
    }

    public static bool Modifier(byte key) => key is Native.Ctrl or Native.Alt or Native.Shift or Native.Win;

    /// <summary>The keys in the order to press them; empty if it is not a shortcut.</summary>
    public static byte[] Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var keys = new List<byte>();
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (Codes.TryGetValue(part, out byte key)) keys.Add(key);
            else if (part.StartsWith("Key ") && byte.TryParse(part[4..], out key) && key is > 7 and < 255) keys.Add(key);
            else return [];
        }
        // Modifiers first, then one ordinary key. The Windows key also works by itself.
        bool sound = keys.SkipLast(1).All(Modifier) && keys.Distinct().Count() == keys.Count && (!Modifier(keys[^1]) || keys is [Native.Win]);
        return sound ? [.. keys] : [];
    }

    public static string Name(IEnumerable<byte> keys) => string.Join("+", keys.Select(k => Names.GetValueOrDefault(k, $"Key {k}")));

    public static string Tidy(string? text) => Name(Parse(text));

    /// <summary>For reading: "Ctrl + Z", with punctuation as this keyboard has it.</summary>
    public static string Show(string? text) => string.Join(" + ", Parse(text).Select(k =>
        k is >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2 && Native.Typed(k) is > ' ' and var c ? char.ToUpper(c).ToString() : Name([k])));
}

/// <summary>Works out which shortcut was pressed from keys going down and up.</summary>
public sealed class KeyRecorder(IEnumerable<byte> alreadyDown)
{
    readonly HashSet<byte> _ignore = [.. alreadyDown.Select(Plain)], _held = [];

    public byte[]? Result { get; private set; }
    /// <summary>The shortcut is known and every key is up again.</summary>
    public bool Finished => Result is not null && _held.Count == 0;

    /// <summary>Left and right modifiers count as the same key.</summary>
    static byte Plain(byte key) => key switch
    {
        0xA0 or 0xA1 => Native.Shift, 0xA2 or 0xA3 => Native.Ctrl, 0xA4 or 0xA5 => Native.Alt, 0x5C => Native.Win, _ => key
    };

    /// <summary>Returns true if the key should go no further.</summary>
    public bool Key(byte key, bool down)
    {
        key = Plain(key);
        if (key is < 8 or 0xE7 or 0xFF) return false; // mouse buttons and typed characters without a key
        if (_ignore.Contains(key)) // such as the Enter that pressed the button
        {
            if (!down) _ignore.Remove(key);
            return down;
        }
        if (down)
        {
            _held.Add(key);
            if (!Combo.Modifier(key)) Result ??= [.. new[] { Native.Ctrl, Native.Alt, Native.Shift, Native.Win }.Where(_held.Contains), key];
        }
        else if (!_held.Remove(key)) return false;
        else if (key == Native.Win && _held.Count == 0) Result ??= [Native.Win];
        return true;
    }
}

/// <summary>Listens to the keyboard only while a shortcut is being recorded, and keeps those keys from other apps.</summary>
public sealed class KeyListener : IDisposable
{
    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    static KeyListener? _current; // one at a time
    readonly HookProc _proc;      // referenced so the collector leaves it alone
    readonly IntPtr _hook;
    readonly KeyRecorder _recorder = new(Enumerable.Range(8, 247).Where(Native.IsDown).Select(k => (byte)k));
    readonly System.Windows.Forms.Timer _limit = new() { Interval = 10000 };
    Action<string?>? _done;

    /// <summary>Calls back once, with the shortcut, or null if it was cancelled or nothing was pressed for 10 seconds.</summary>
    public KeyListener(Action<string?> done)
    {
        _current?.Dispose();
        _current = this;
        _done = done;
        _proc = (code, w, l) => code >= 0 && Marshal.ReadIntPtr(l, 16) != (nint)Native.Tag && Heard((byte)Marshal.ReadInt32(l), (int)w is 0x100 or 0x104) // KBDLLHOOKSTRUCT
            ? 1 : CallNextHookEx(0, code, w, l);
        _hook = SetWindowsHookExW(13, _proc, GetModuleHandleW(null), 0);
        _limit.Tick += (_, _) => Dispose();
        _limit.Start();
    }

    bool Heard(byte key, bool down)
    {
        bool take = _recorder.Key(key, down);
        if (_recorder.Result is { } keys && _done is not null)
        {
            // Keep listening until the keys are up, or a held Enter would press the button again.
            Tell(Combo.Name(keys));
            _limit.Stop();
            _limit.Interval = 2000;
            _limit.Start();
        }
        if (_recorder.Finished) Dispose();
        return take;
    }

    void Tell(string? keys)
    {
        var done = _done;
        _done = null;
        if (done is not null) System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => done(keys)); // a hook must return quickly
    }

    public void Dispose()
    {
        if (_current == this) _current = null;
        _limit.Dispose();
        UnhookWindowsHookEx(_hook);
        Tell(null);
    }

    [DllImport("user32")] static extern IntPtr SetWindowsHookExW(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string? name);
}
