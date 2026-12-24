using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Reads finger positions from the precision touchpad through Raw Input.</summary>
public sealed unsafe partial class Touchpad : NativeWindow, IDisposable
{
    const int WM_INPUT = 0x00FF;
    const uint RIDEV_REMOVE = 0x1, RIDEV_INPUTSINK = 0x100, RID_INPUT = 0x10000003, RIDI_PREPARSEDDATA = 0x20000005;
    const int HIDP_OK = 0x00110000;
    const ushort Generic = 0x01, Digitizer = 0x0D;

    sealed record Finger(ushort Link, int MinX, int MaxX, int MinY, int MaxY);
    sealed record Device(IntPtr Preparsed, List<Finger> Fingers, double Aspect);

    readonly Dictionary<IntPtr, Device?> _devices = [];
    readonly List<Contact> _frame = [];
    int _remaining;
    byte[] _buffer = new byte[1024];

    public event Action<IReadOnlyList<Contact>, double>? Frame;

    public Touchpad()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // message-only window
        Register(RIDEV_INPUTSINK, Handle, Digitizer, 0x05);
    }

    /// <summary>When a key was last pressed. Only the time is noted, never which key.</summary>
    public long LastKey { get; private set; } = -100000;

    public void WatchTyping(bool on) => Register(on ? RIDEV_INPUTSINK : RIDEV_REMOVE, on ? Handle : IntPtr.Zero, Generic, 0x06);

    static void Register(uint flags, IntPtr hwnd, ushort page, ushort usage)
    {
        var rid = new RAWINPUTDEVICE { UsagePage = page, Usage = usage, Flags = flags, Hwnd = hwnd };
        if (!RegisterRawInputDevices(&rid, 1, (uint)sizeof(RAWINPUTDEVICE)) && flags != RIDEV_REMOVE)
            throw new System.ComponentModel.Win32Exception();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT) Read(m.LParam);
        base.WndProc(ref m);
    }

    void Read(IntPtr raw)
    {
        const uint header = 24; // RAWINPUTHEADER on 64-bit
        uint size = 0;
        GetRawInputData(raw, RID_INPUT, null, ref size, header);
        if (size < header + 8) return;
        if (_buffer.Length < size) _buffer = new byte[size];
        fixed (byte* p = _buffer)
        {
            if (GetRawInputData(raw, RID_INPUT, p, ref size, header) != size) return;
            var handle = *(IntPtr*)(p + 8);
            if (*(uint*)p == 1)
            {
                // Key down, from a real keyboard: injected keys have no device.
                if (handle != 0 && (*(ushort*)(p + header + 2) & 1) == 0) LastKey = Environment.TickCount64;
                return;
            }
            if (*(uint*)p != 2) return;
            if (!_devices.TryGetValue(handle, out var device)) _devices[handle] = device = Open(handle);
            if (device is null) return;
            uint length = *(uint*)(p + header), count = *(uint*)(p + header + 4);
            if (header + 8 + (ulong)length * count > size) return;
            for (uint i = 0; i < count; i++) Parse(device, p + header + 8 + i * length, length);
        }
    }

    void Parse(Device d, byte* report, uint length)
    {
        if (HidP_GetUsageValue(0, Digitizer, 0, 0x54, out uint total, d.Preparsed, report, length) != HIDP_OK) return;

        // Pads may split one frame over several reports: only the first carries the contact count.
        if (total > 0) { _frame.Clear(); _remaining = (int)total; }
        else if (_remaining == 0) { _frame.Clear(); Frame?.Invoke(_frame, d.Aspect); return; }

        ushort* usages = stackalloc ushort[16];
        foreach (var f in d.Fingers)
        {
            if (_remaining == 0) break;
            _remaining--;
            uint n = 16;
            bool tip = false, confident = false;
            if (HidP_GetUsages(0, Digitizer, f.Link, usages, ref n, d.Preparsed, report, length) == HIDP_OK)
                for (int i = 0; i < n; i++) { tip |= usages[i] == 0x42; confident |= usages[i] == 0x47; }
            if (!tip) continue;
            if (HidP_GetUsageValue(0, Digitizer, f.Link, 0x51, out uint id, d.Preparsed, report, length) != HIDP_OK ||
                HidP_GetUsageValue(0, Generic, f.Link, 0x30, out uint x, d.Preparsed, report, length) != HIDP_OK ||
                HidP_GetUsageValue(0, Generic, f.Link, 0x31, out uint y, d.Preparsed, report, length) != HIDP_OK) continue;
            _frame.Add(new Contact((int)id,
                (x - (double)f.MinX) / (f.MaxX - f.MinX), (y - (double)f.MinY) / (f.MaxY - f.MinY), confident));
        }
        if (_remaining == 0) Frame?.Invoke(_frame, d.Aspect);
    }

    static Device? Open(IntPtr handle)
    {
        uint size = 0;
        GetRawInputDeviceInfoW(handle, RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
        if (size == 0) return null;
        var data = Marshal.AllocHGlobal((int)size); // kept for the life of the app
        if ((int)GetRawInputDeviceInfoW(handle, RIDI_PREPARSEDDATA, data, ref size) <= 0) return null;

        ushort* caps = stackalloc ushort[32];
        if (HidP_GetCaps(data, caps) != HIDP_OK) return null;
        ushort n = caps[24]; // NumberInputValueCaps
        if (n == 0) return null;
        var values = new VALUE_CAPS[n];
        fixed (VALUE_CAPS* v = values)
            if (HidP_GetValueCaps(0, v, ref n, data) != HIDP_OK) return null;

        var fingers = new List<Finger>();
        double aspect = 1.5;
        foreach (var x in values.Where(v => v is { UsagePage: Generic, Usage: 0x30 }).OrderBy(v => v.Link))
        {
            var y = values.FirstOrDefault(v => v is { UsagePage: Generic, Usage: 0x31 } && v.Link == x.Link);
            if (x.LogicalMax <= x.LogicalMin || y.LogicalMax <= y.LogicalMin) continue;
            fingers.Add(new Finger(x.Link, x.LogicalMin, x.LogicalMax, y.LogicalMin, y.LogicalMax));
            if (x.PhysicalMax > x.PhysicalMin && y.PhysicalMax > y.PhysicalMin)
                aspect = (double)(x.PhysicalMax - x.PhysicalMin) / (y.PhysicalMax - y.PhysicalMin);
        }
        return fingers.Count == 0 ? null : new Device(data, fingers, aspect);
    }

    public void Dispose()
    {
        Register(RIDEV_REMOVE, IntPtr.Zero, Digitizer, 0x05);
        WatchTyping(false);
        DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Hwnd; }
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct VALUE_CAPS
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(6)] public ushort Link;
        [FieldOffset(40)] public int LogicalMin;
        [FieldOffset(44)] public int LogicalMax;
        [FieldOffset(48)] public int PhysicalMin;
        [FieldOffset(52)] public int PhysicalMax;
        [FieldOffset(56)] public ushort Usage;
    }

    [DllImport("user32", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE* d, uint n, uint size);
    [DllImport("user32")] static extern uint GetRawInputData(IntPtr raw, uint cmd, byte* data, ref uint size, uint header);
    [DllImport("user32")] static extern uint GetRawInputDeviceInfoW(IntPtr device, uint cmd, IntPtr data, ref uint size);
    [DllImport("hid")] static extern int HidP_GetCaps(IntPtr preparsed, ushort* caps);
    [DllImport("hid")] static extern int HidP_GetValueCaps(int type, VALUE_CAPS* caps, ref ushort n, IntPtr preparsed);
    [DllImport("hid")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr preparsed, byte* report, uint length);
    [DllImport("hid")] static extern int HidP_GetUsages(int type, ushort page, ushort link, ushort* usages, ref uint n, IntPtr preparsed, byte* report, uint length);
}
