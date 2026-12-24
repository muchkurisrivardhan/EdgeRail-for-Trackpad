using System.Management;
using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Master volume of the default output, 0..1.</summary>
public sealed class Volume
{
    IAudioEndpointVolume? _endpoint;
    double _value;

    /// <summary>Picks up the current output device and level. Call at the start of each slide.</summary>
    public double Begin()
    {
        _endpoint = null;
        _endpoint = (IAudioEndpointVolume)Activate(typeof(IAudioEndpointVolume).GUID);
        _endpoint.GetMasterVolumeLevelScalar(out float v);
        return _value = v;
    }

    internal static object Activate(Guid iid)
    {
        var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        devices.GetDefaultAudioEndpoint(0, 1, out var device);
        device.Activate(ref iid, 23, 0, out var o);
        return o;
    }

    public double Add(double delta, double max = 1)
    {
        if (_endpoint is null) return _value;
        _value = Math.Clamp(_value + delta, 0, max);
        var context = Guid.Empty;
        _endpoint.SetMasterVolumeLevelScalar((float)_value, ref context);
        if (delta > 0)
        {
            _endpoint.GetMute(out bool muted);
            if (muted) _endpoint.SetMute(false, ref context);
        }
        return _value;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    // The order of these methods is the COM vtable: do not rearrange.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr n);
        void UnregisterControlChangeNotify(IntPtr n);
        void GetChannelCount(out uint n);
        void SetMasterVolumeLevel(float db, ref Guid context);
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float db, ref Guid context);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        void GetChannelVolumeLevel(uint channel, out float db);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}

/// <summary>Built-in screen brightness. WMI is slow, so it runs on its own thread and skips to the newest level.</summary>
public sealed class Brightness
{
    readonly object _lock = new();
    readonly AutoResetEvent _wake = new(false);
    bool _begin;
    double _delta, _min;

    /// <summary>Raised on the worker thread with the level, 0..1.</summary>
    public event Action<double>? Changed;

    public Brightness() => new Thread(Run) { IsBackground = true, Name = "Brightness" }.Start();

    public void Begin() { lock (_lock) { _begin = true; _delta = 0; } _wake.Set(); }
    public void Add(double delta, double min) { lock (_lock) { _delta += delta; _min = min; } _wake.Set(); }

    void Run()
    {
        double value = 0;
        int applied = -1;
        while (true)
        {
            _wake.WaitOne();
            bool begin; double delta, min;
            lock (_lock) { (begin, delta, min) = (_begin, _delta, _min); _begin = false; _delta = 0; }
            try
            {
                if (begin) { applied = Get(); value = applied / 100.0; }
                if (applied < 0) continue;
                if (delta != 0) value = Math.Clamp(value + delta, min, 1);
                int level = (int)Math.Round(value * 100);
                if (level != applied) { Set(level); applied = level; }
                Changed?.Invoke(value);
            }
            catch (Exception e) when (e is ManagementException or COMException or InvalidOperationException)
            {
                applied = -1; // e.g. lid closed on an external monitor; try again on the next slide
            }
        }
    }

    public static int Get()
    {
        using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
        foreach (var o in search.Get()) using (o) return (byte)o["CurrentBrightness"];
        throw new InvalidOperationException("No screen with adjustable brightness.");
    }

    public static void Set(int level)
    {
        using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
        foreach (ManagementObject o in search.Get()) using (o) o.InvokeMethod("WmiSetBrightness", [1u, (byte)level]);
    }
}
