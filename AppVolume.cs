using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Volume of one app, as in the Windows volume mixer.</summary>
public sealed class AppVolume
{
    readonly List<ISimpleAudioVolume> _sessions = [];
    double _value;

    /// <summary>Finds the app by program name, since browsers play sound from a helper process. Null if it has no sound.</summary>
    public double? Begin(string app)
    {
        _sessions.Clear();
        if (app == "") return null;
        var manager = (IAudioSessionManager2)Volume.Activate(typeof(IAudioSessionManager2).GUID);
        manager.GetSessionEnumerator(out var all);
        all.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            all.GetSession(i, out var session);
            if (session is not IAudioSessionControl2 control || session is not ISimpleAudioVolume volume) continue;
            control.GetProcessId(out uint id);
            if (Native.ProcessName(id).Equals(app, StringComparison.OrdinalIgnoreCase)) _sessions.Add(volume);
        }
        if (_sessions.Count == 0) return null;
        _sessions[0].GetMasterVolume(out float v);
        return _value = v;
    }

    public double Add(double delta)
    {
        _value = Math.Clamp(_value + delta, 0, 1);
        var context = Guid.Empty;
        foreach (var s in _sessions)
        {
            s.SetMasterVolume((float)_value, ref context);
            if (delta > 0) s.SetMute(false, ref context);
        }
        return _value;
    }

    // The order of methods in these is the COM vtable: do not rearrange.
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr id, uint flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr id, uint flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName(out IntPtr name);
        void SetDisplayName(IntPtr name, IntPtr context);
        void GetIconPath(out IntPtr path);
        void SetIconPath(IntPtr path, IntPtr context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(IntPtr group, IntPtr context);
        void RegisterAudioSessionNotification(IntPtr events);
        void UnregisterAudioSessionNotification(IntPtr events);
        void GetSessionIdentifier(out IntPtr id);
        void GetSessionInstanceIdentifier(out IntPtr id);
        void GetProcessId(out uint id);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
