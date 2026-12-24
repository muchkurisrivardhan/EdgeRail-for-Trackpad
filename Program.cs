namespace EdgeRail;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
#if DEBUG
        if (args is ["--selftest", var report]) return SelfTest.Run(report);
#endif

        // Starting it again just opens the settings of the copy already running.
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "EdgeRail.ShowSettings", out bool first);
        if (!first) { show.Set(); return 0; }

        bool welcome = Settings.FirstRun;
        Settings.Current = Settings.Load();
        var app = new TrayApp(show);
        if (welcome) app.OpenSettings();
        Application.Run(app);
        return 0;
    }
}

sealed class TrayApp : ApplicationContext
{
    readonly GestureEngine _engine = new();
    readonly Overlay _overlay = new();
    readonly LetterPad _letters = new();
    readonly Actions _actions;
    readonly Touchpad _touchpad;
    readonly CursorHold _hold;
    readonly NotifyIcon _tray;
    readonly System.Windows.Forms.Timer _save = new() { Interval = 500 };
    SettingsWindow? _window;
    bool _enabled = true;

    public TrayApp(EventWaitHandle show)
    {
        _ = _overlay.Handle; // created here so other threads can post to it
        _actions = new Actions(_overlay, _letters);
        _engine.Blocked = Blocked;
        _engine.Starting = _actions.Start;
        _engine.Moved += _actions.Move;
        _engine.Ended += _actions.End;
        _engine.CornerHeld += _actions.Hold;

        _touchpad = new Touchpad();
        _touchpad.Frame += OnFrame;
        _hold = new CursorHold(
            () => _letters.Capturing || (_enabled && Settings.Current.HoldCursor && _engine.HoldCursor(Environment.TickCount64)),
            () => _letters.Capturing);
        _save.Tick += (_, _) => { _save.Stop(); Settings.Current.Save(); };

        var menu = new ContextMenuStrip();
        var enabled = new ToolStripMenuItem("Enabled", null, (_, _) => SetEnabled(!_enabled));
        menu.Opening += (_, _) => enabled.Checked = _enabled;
        menu.Items.Add(new ToolStripMenuItem("Settings", null, (_, _) => OpenSettings()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(enabled);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        _tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = "EdgeRail for Trackpad", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => OpenSettings();

        new Thread(() => { while (show.WaitOne()) _overlay.BeginInvoke(OpenSettings); }) { IsBackground = true }.Start();
        Apply();
    }

    void OnFrame(IReadOnlyList<Contact> contacts, double aspect)
    {
        _window?.ShowTouch(contacts);
        if (_letters.Capturing) { _engine.Reset(); _letters.Frame(contacts); return; }
        if (!_enabled) return;
        _engine.Aspect = aspect;
        _engine.Frame(contacts, Environment.TickCount64);
    }

    bool Blocked()
    {
        var s = Settings.Current;
        if (s.TypingPauseMs > 0 && Environment.TickCount64 - _touchpad.LastKey < s.TypingPauseMs) return true;
        return s.PausedApps.Count > 0 && s.PausedApps.Contains(Native.ForegroundApp(), StringComparer.OrdinalIgnoreCase);
    }

    void SetEnabled(bool on)
    {
        _enabled = on;
        _engine.Reset();
        _letters.CloseCanvas();
        _tray.Text = on ? "EdgeRail for Trackpad" : "EdgeRail for Trackpad (off)";
    }

    /// <summary>Puts changed settings to work straight away and saves them shortly after the last change.</summary>
    void Apply()
    {
        _engine.Configure(Settings.Current);
        _touchpad.WatchTyping(Settings.Current.TypingPauseMs > 0);
    }

    public void OpenSettings()
    {
        if (_window is null)
        {
            _window = new SettingsWindow(() => { Apply(); _save.Stop(); _save.Start(); });
            _window.Closed += (_, _) => _window = null;
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_window);
            _window.Show();
        }
        if (_window.WindowState == System.Windows.WindowState.Minimized) _window.WindowState = System.Windows.WindowState.Normal;
        Native.AllowForeground();
        _window.Activate();
    }

    protected override void ExitThreadCore()
    {
        if (_save.Enabled) Settings.Current.Save();
        _tray.Dispose();
        _hold.Dispose();
        _touchpad.Dispose();
        base.ExitThreadCore();
    }
}
