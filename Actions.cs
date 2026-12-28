using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>Carries out whatever each edge and corner is set to do.</summary>
public sealed class Actions
{
    readonly Overlay _overlay;
    readonly LetterPad _pad;
    readonly AppWheel _wheel = new();
    readonly Volume _volume = new();
    readonly AppVolume _appVolume = new();
    readonly Brightness _brightness = new();
    readonly Scrubber _scrubber = new();
    EdgeSettings _edge = new();
    Side _side, _brightnessSide;
    double _travel;
    byte[] _forward = [], _back = [];

    public Actions(Overlay overlay, LetterPad pad)
    {
        (_overlay, _pad) = (overlay, pad);
        _brightness.Changed += v => _overlay.BeginInvoke(() => _overlay.ShowLevel(EdgeAction.Brightness, _brightnessSide, v));
        _ = _scrubber.Connect();
    }

    public bool Start(Side side)
    {
        (_side, _edge, _travel) = (side, Settings.Active.Edge(side), 0);
        try
        {
            switch (_edge.Action)
            {
                case EdgeAction.None: return false;
                case EdgeAction.Media: return _scrubber.Begin();
                case EdgeAction.Apps: return _wheel.Open();
                case EdgeAction.Keys:
                    (_forward, _back) = (Combo.Parse(_edge.Forward), Combo.Parse(_edge.Back));
                    return _forward.Length + _back.Length > 0; // nothing chosen yet
                case EdgeAction.Brightness: _brightnessSide = side; _brightness.Begin(); break;
                case EdgeAction.Volume: _overlay.ShowLevel(EdgeAction.Volume, side, _volume.Begin()); break;
                case EdgeAction.AppVolume:
                    if (_appVolume.Begin(Native.ForegroundApp()) is not { } level) return false; // it is not making sound
                    _overlay.ShowLevel(EdgeAction.AppVolume, side, level);
                    break;
            }
            return true;
        }
        catch (COMException) { return false; } // no audio output connected
    }

    public void Move(Side side, double travel)
    {
        double delta = travel * _edge.Sensitivity * (_edge.Reverse ? -1 : 1);
        bool sideways = side is Side.Top or Side.Bottom;
        try
        {
            switch (_edge.Action)
            {
                case EdgeAction.Volume: _overlay.ShowLevel(EdgeAction.Volume, side, _volume.Add(delta, Settings.Current.MaxVolume)); break;
                case EdgeAction.AppVolume: _overlay.ShowLevel(EdgeAction.AppVolume, side, _appVolume.Add(delta)); break;
                case EdgeAction.Brightness: _brightness.Add(delta, Settings.Current.MinBrightness); break;
                case EdgeAction.Media:
                    var (level, text) = _scrubber.Add(delta);
                    _overlay.ShowLevel(EdgeAction.Media, side, level, text);
                    break;
                case EdgeAction.Scroll:
                    int amount = Steps(delta, 1.0 / 3000);
                    if (amount != 0) Native.Wheel(amount, sideways);
                    break;
                case EdgeAction.Zoom:
                    int notches = Steps(delta, 0.06);
                    if (notches != 0) Native.Zoom(notches);
                    break;
                case EdgeAction.Apps: _wheel.Turn(delta); break;
                case EdgeAction.Tabs: Repeat(Steps(delta, 0.10), [Native.Ctrl, Native.Tab], [Native.Ctrl, Native.Shift, Native.Tab]); break;
                case EdgeAction.Keys: Repeat(Steps(delta, 0.10), _forward, _back); break;
                case EdgeAction.Undo: Repeat(Steps(delta, 0.08), [Native.Ctrl, (byte)'Y'], [Native.Ctrl, (byte)'Z']); break;
            }
        }
        catch (COMException) { } // output unplugged mid-slide
    }

    public async void End(Side side, bool lifted)
    {
        _wheel.Finish(lifted); // a second finger closes it without switching
        if (_edge.Action == EdgeAction.Media && lifted) await _scrubber.Commit();
    }

    public void Hold(Corner corner)
    {
        switch (Settings.Active.CornerOf(corner))
        {
            case CornerAction.Draw: _pad.Open(); break;
            case CornerAction.Mute: Native.Press(Native.Mute); break;
            case CornerAction.PlayPause: Native.Press(Native.PlayPause); break;
            case CornerAction.NextTrack: Native.Press(Native.NextTrack); break;
            case CornerAction.PreviousTrack: Native.Press(Native.PreviousTrack); break;
            case CornerAction.Screenshot: Native.Press(Native.Win, Native.Shift, (byte)'S'); break;
            case CornerAction.TaskView: Native.Press(Native.Win, Native.Tab); break;
            case CornerAction.ShowDesktop: Native.Press(Native.Win, (byte)'D'); break;
            case CornerAction.Keys: Native.Press(Combo.Parse(Settings.Active.CornerKeys.GetValueOrDefault(corner))); break;
            case CornerAction.Lock: Native.LockWorkStation(); break;
        }
    }

    /// <summary>Whole steps of the given size completed since last time; the remainder carries over.</summary>
    int Steps(double delta, double size)
    {
        _travel += delta;
        int steps = (int)(_travel / size);
        _travel -= steps * size;
        return steps;
    }

    static void Repeat(int steps, byte[] forward, byte[] back)
    {
        for (int i = 0; i < Math.Abs(steps); i++) Native.Press(steps > 0 ? forward : back);
    }

    /// <summary>What to call each choice in the settings window.</summary>
    public static readonly Dictionary<EdgeAction, string> EdgeNames = new()
    {
        [EdgeAction.None] = "Nothing", [EdgeAction.Volume] = "Volume", [EdgeAction.AppVolume] = "Volume of the app in front",
        [EdgeAction.Brightness] = "Brightness", [EdgeAction.Media] = "Skip through video or music", [EdgeAction.Scroll] = "Scroll",
        [EdgeAction.Zoom] = "Zoom", [EdgeAction.Apps] = "Switch open apps", [EdgeAction.Tabs] = "Switch tabs inside an app", [EdgeAction.Undo] = "Undo and redo",
        [EdgeAction.Keys] = "Press my own keys",
    };

    public static readonly Dictionary<CornerAction, string> CornerNames = new()
    {
        [CornerAction.None] = "Nothing", [CornerAction.Draw] = "Draw a letter", [CornerAction.Mute] = "Mute",
        [CornerAction.PlayPause] = "Play or pause", [CornerAction.NextTrack] = "Next track", [CornerAction.PreviousTrack] = "Previous track",
        [CornerAction.Screenshot] = "Take a screenshot", [CornerAction.TaskView] = "Show all windows",
        [CornerAction.ShowDesktop] = "Show the desktop", [CornerAction.Lock] = "Lock the computer", [CornerAction.Keys] = "Press my own keys",
    };
}
