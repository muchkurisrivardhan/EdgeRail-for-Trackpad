namespace EdgeRail;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using ProgressBar = System.Windows.Controls.ProgressBar;

/// <summary>A ready-made set of controls. Choosing one leaves letters, paused apps and limits as they are.</summary>
public sealed record Preset(string Name, string About, EdgeAction Top, EdgeAction Bottom, CornerAction TopLeft, CornerAction TopRight, bool Reach = false)
{
    public static readonly Preset[] All =
    [
        new("Simple", "Volume on the right, brightness on the left and nothing else.", EdgeAction.None, EdgeAction.None, CornerAction.None, CornerAction.None),
        new("Media", "Adds skipping through video along the top, play or pause in the top-right corner and letters in the top-left.", EdgeAction.Media, EdgeAction.None, CornerAction.Draw, CornerAction.PlayPause),
        new("Work", "Adds switching tabs along the top, switching apps along the bottom, letters in the top-left corner and screenshots in the top-right.", EdgeAction.Tabs, EdgeAction.Apps, CornerAction.Draw, CornerAction.Screenshot),
        new("Easy Reach", "Volume, brightness and switching apps, with wider edges, slower movement, larger high-contrast displays and more time.", EdgeAction.None, EdgeAction.Apps, CornerAction.None, CornerAction.None, true),
    ];

    public void Apply(Settings s)
    {
        s.SetReach(Reach);
        (s.Left.Action, s.Right.Action, s.Top.Action, s.Bottom.Action) = (EdgeAction.Brightness, EdgeAction.Volume, Top, Bottom);
        (s.TopLeft, s.TopRight, s.BottomLeft, s.BottomRight) = (TopLeft, TopRight, CornerAction.None, CornerAction.None);
    }
}

/// <summary>The guided start: practise each edge, then pick a set of controls. Nothing real happens until one is picked.</summary>
public sealed class GuideWindow : Window
{
    const double Enough = 0.2; // of the pad, for a slide to count
    const int Misses = 3;      // before the edges are made wider

    static readonly (Side? Side, string Title, string How)[] Steps =
    [
        (Side.Right, "Try the right edge", "Put one finger on the right edge of your trackpad and slide up or down."),
        (Side.Left, "Now the left edge", "Slide one finger up or down the left edge."),
        (Side.Top, "Along the top", "Slide one finger left or right along the top edge."),
        (Side.Bottom, "Along the bottom", "Slide one finger left or right along the bottom edge."),
        (null, "Hold a corner", "Rest one finger in the top-left corner and keep it still."),
    ];

    readonly Action _changed;
    readonly GestureEngine _engine = new();
    readonly System.Windows.Threading.DispatcherTimer _next = new() { Interval = TimeSpan.FromMilliseconds(900) }, _silent = new() { Interval = TimeSpan.FromSeconds(12) };
    readonly StackPanel _page = new() { Margin = new(32, 20, 32, 24), MaxWidth = 640 };
    readonly Settings _practice = new();
    readonly TextBlock _status = new() { FontSize = 15, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MinHeight = 44, Margin = new(0, 12, 0, 8) };
    readonly ProgressBar _level = new() { Maximum = 1, Width = 260, Height = 8, Margin = new(0, 14, 0, 0) };
    TrackpadView? _pad;
    int _misses;
    double _slid;
    Side? _used;
    bool _touching, _near;

    public int Step { get; private set; }
    /// <summary>Practice has become easier because the edges were being missed.</summary>
    public bool Widened { get; private set; }
    /// <summary>True while fingers belong to the practice rather than the real controls.</summary>
    public bool Practising => Step < Steps.Length && IsActive;

    /// <summary>The callback runs when the settings have been changed.</summary>
    public GuideWindow(Action changed)
    {
        _changed = changed;
        SettingsWindow.Prepare(this, "Get started with EdgeRail");
        (Width, Height, MinWidth, MinHeight) = (720, 680, 560, 480);
        Content = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(_level, "Practice level");

        foreach (var side in Enum.GetValues<Side>()) _practice.Edge(side).Action = EdgeAction.Scroll; // any action: it makes the edge live
        _engine.Configure(_practice);
        _engine.Starting = side => { (_used, _slid) = (side, 0); return true; };
        _engine.Moved += Moved;
        _engine.Ended += Ended;
        _engine.CornerHeld += corner => { if (Steps[Step].Side is null && corner == Corner.TopLeft) Done(); };
        _next.Tick += (_, _) => { _next.Stop(); Go(Step + 1); };
        _silent.Tick += (_, _) => { _silent.Stop(); Say("Nothing has come from your trackpad yet. EdgeRail needs a precision trackpad; if you have one, touch it now."); };
        Closed += (_, _) => { _next.Stop(); _silent.Stop(); };
        _silent.Start();
        Go(0);
    }

    public bool HoldCursor(long now) => Practising && _engine.HoldCursor(now);

    public void Frame(IReadOnlyList<Contact> contacts, double aspect, long now)
    {
        _silent.Stop();
        _pad?.Touch(contacts);
        if (Step >= Steps.Length || _next.IsEnabled) return;
        if (contacts.Count > 0 && !_touching) (_touching, _near, _used) = (true, Near(contacts[0]), null);
        _engine.Aspect = aspect;
        _engine.Frame(contacts, now);
        if (contacts.Count > 0 || !_touching) return;
        _touching = false;
        if (_near && _used is null && !_next.IsEnabled) Missed();
    }

    /// <summary>A touch that looks meant for this step, rather than just moving the cursor.</summary>
    static bool Near(Contact c, Side? side) => side switch
    {
        Side.Left => c.X < 0.2, Side.Right => c.X > 0.8, Side.Top => c.Y < 0.25, Side.Bottom => c.Y > 0.75, _ => c.X < 0.25 && c.Y < 0.35
    };
    bool Near(Contact c) => Near(c, Steps[Step].Side);

    void Moved(Side side, double travel)
    {
        if (side != Steps[Step].Side) return;
        _slid += Math.Abs(travel);
        _level.Value = Math.Clamp(_level.Value + travel, 0, 1);
    }

    void Ended(Side side, bool lifted)
    {
        if (_next.IsEnabled || !lifted) return;
        if (side != Steps[Step].Side) { if (Steps[Step].Side is not null) Say($"That was the {side.ToString().ToLowerInvariant()} edge. Try the marked one."); }
        else if (_slid >= Enough) Done();
        else Say("Good start. Slide a little further.");
    }

    void Missed()
    {
        if (++_misses < Misses || Widened) { Say(Steps[Step].Side is null ? "Almost. Rest your finger in the corner and don't move it." : "Almost. Start right at the edge and slide along it."); return; }
        Widened = true;
        _practice.SetReach(true);
        _engine.Configure(_practice);
        _pad?.InvalidateVisual();
        Say("The edges and corners are bigger now. Easy Reach keeps them this way.");
    }

    void Done()
    {
        Say("That's it.");
        _next.Start();
    }

    void Say(string text)
    {
        _status.Text = text;
        System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_status)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    public void Go(int step)
    {
        _next.Stop();
        _engine.Reset();
        (Step, _misses, _touching, _pad) = (step, 0, false, null);
        _page.Children.Clear();
        if (step >= Steps.Length) { Choose(); return; }

        var (side, title, how) = Steps[step];
        foreach (var corner in Enum.GetValues<Corner>()) _practice.SetCorner(corner, side is null && corner == Corner.TopLeft ? CornerAction.Draw : CornerAction.None);
        _engine.Configure(_practice);
        Small($"Step {step + 1} of {Steps.Length + 1}. This is practice, so nothing on your computer changes.");
        Heading(title);
        _page.Children.Add(new TextBlock { Text = how, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 16) });
        _pad = new TrackpadView { Height = 280, Shown = () => _practice, Target = side, Practice = true };
        _page.Children.Add(_pad);
        _level.Value = 0.5;
        _level.Visibility = side is null ? Visibility.Hidden : Visibility.Visible;
        _page.Children.Add(_level);
        _status.Text = "";
        _page.Children.Add(_status);
        Buttons(("Skip this step", () => Go(Step + 1)), ("Go to the choices", () => Go(Steps.Length)));
    }

    void Choose()
    {
        Small("Last step");
        Heading("Pick your controls");
        _page.Children.Add(new TextBlock { Text = "You can change any part of it later in the settings.", FontSize = 15, Margin = new(0, 0, 0, 16) });
        foreach (var preset in Preset.All)
        {
            var words = new StackPanel();
            words.Children.Add(new TextBlock { Text = preset.Reach && Widened ? $"{preset.Name} (suggested, as bigger edges helped)" : preset.Name, FontSize = 17, FontWeight = FontWeights.SemiBold });
            words.Children.Add(new TextBlock { Text = preset.About, FontSize = 13, TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Margin = new(0, 2, 0, 0) });
            var pick = new Button { Content = words, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(18, 14, 18, 14), Margin = new(0, 0, 0, 8) };
            AutomationProperties.SetName(pick, preset.Name);
            AutomationProperties.SetHelpText(pick, preset.About);
            pick.Click += (_, _) => Pick(preset);
            _page.Children.Add(pick);
        }
        Buttons(("Leave my controls as they are", Close), ("Practise again", () => Go(0)));
    }

    void Pick(Preset preset)
    {
        string before = Settings.Current.ToJson();
        preset.Apply(Settings.Current);
        _changed();

        _page.Children.Clear();
        Small("All done");
        Heading($"{preset.Name} is on");
        _page.Children.Add(new TextBlock { Text = "Your trackpad now works like this. Go ahead and use it. To change it, double-click the EdgeRail icon near the clock.", FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 16) });
        _pad = new TrackpadView { Height = 300, Margin = new(0, 0, 0, 20) };
        _page.Children.Add(_pad);
        Buttons(("Finish", Close), ("Pick a different one", () =>
        {
            Settings.Current = Settings.Parse(before);
            _changed();
            Go(Steps.Length);
        }));
    }

    void Small(string text) => _page.Children.Add(new TextBlock { Text = text, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });

    void Heading(string text)
    {
        var heading = new TextBlock { Text = text, FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new(0, 4, 0, 6) };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        _page.Children.Add(heading);
    }

    void Buttons(params (string Text, Action Click)[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 8, 0, 0) };
        foreach (var (text, click) in buttons) row.Children.Add(SettingsWindow.Push(text, click));
        _page.Children.Add(row);
    }
}
