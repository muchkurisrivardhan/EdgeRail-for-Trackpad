using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace EdgeRail;

/// <summary>
/// Skips through whatever is playing. Uses the Windows media controls, which reach YouTube and Spotify even in the
/// background. Netflix breaks when it is seeked that way, so it gets its own arrow-key shortcut (10 s a press).
/// </summary>
public sealed class Scrubber
{
    const double KeyStep = 10;

    GlobalSystemMediaTransportControlsSessionManager? _manager;
    GlobalSystemMediaTransportControlsSession? _session;
    double _start, _end, _target, _span, _keysSent;
    bool _keys;

    public async Task Connect()
    {
        try { _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (COMException) { } // media service unavailable: only Netflix keys will work
    }

    public GlobalSystemMediaTransportControlsSession? Find(string appId) =>
        _manager?.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId.Contains(appId, StringComparison.OrdinalIgnoreCase));

    /// <summary>False when there is nothing to scrub, so the finger just moves the cursor.</summary>
    public bool Begin(GlobalSystemMediaTransportControlsSession? session = null)
    {
        string title = Native.ForegroundTitle();
        _keys = session is null && title.Contains("Netflix");
        if (_keys) { (_target, _keysSent, _span) = (0, 0, 120); return true; }
        try
        {
            _session = session ?? _manager?.GetCurrentSession();
            if (_session is null) return false;
            var info = _session.GetPlaybackInfo();
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (!playing && !title.Contains("YouTube") && !title.Contains("Spotify")) return false;
            var t = _session.GetTimelineProperties();
            (_start, _end, _target) = (t.StartTime.TotalSeconds, t.EndTime.TotalSeconds, t.Position.TotalSeconds);
            if (!info.Controls.IsPlaybackPositionEnabled || _end - _start < 1) return false;
            // The position is only as fresh as its timestamp.
            if (playing) _target += Math.Max(0, (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds) * (info.PlaybackRate ?? 1);
            _target = Math.Clamp(_target, _start, _end);
            _span = Math.Clamp((_end - _start) * 0.25, 30, 300);
            return true;
        }
        catch (COMException) { return false; } // the player closed
    }

    /// <summary>Moves the target; returns the bar level and label to show.</summary>
    public (double Level, string Text) Add(double right)
    {
        _target += right * _span;
        if (_keys)
        {
            _target = Math.Clamp(_target, -_span, _span);
            while (Math.Abs(_target - _keysSent) >= KeyStep && Native.ForegroundTitle().Contains("Netflix"))
            {
                bool forward = _target > _keysSent;
                Native.Press(forward ? Native.Right : Native.Left);
                _keysSent += forward ? KeyStep : -KeyStep;
            }
            return (0.5 + _keysSent / _span / 2, $"{_keysSent:+0;-0;0}s");
        }
        _target = Math.Clamp(_target, _start, _end);
        return ((_target - _start) / (_end - _start), Clock(_target - _start));
    }

    /// <summary>Jumps to the target. Done once, on lift, so the video does not rebuffer all the way along.</summary>
    public async Task Commit()
    {
        if (_keys || _session is null) return;
        try { await _session.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(_target).Ticks); }
        catch (COMException) { } // the player closed
    }

    static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t.Minutes}:{t:ss}";
    }
}
