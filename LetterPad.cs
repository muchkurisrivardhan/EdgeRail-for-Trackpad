using System.Drawing.Drawing2D;

namespace EdgeRail;

/// <summary>The drawing canvas: the whole trackpad maps onto it, and a finished letter opens its app.</summary>
public sealed class LetterPad : FloatingForm
{
    // The cursor is held while it is open, so it closes by itself: 4 s with nothing drawn, 12 s in all, longer if the wheel waits longer.
    static double IdleMs => Settings.Current.WaitMs * 0.4;
    static double LimitMs => Settings.Current.WaitMs * 1.2;
    const long ResultMs = 700;

    enum State { Closed, WaitLift, Ready, Result }

    readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    readonly List<List<PointF>> _strokes = [];
    Dictionary<string, Shortcut> _letters = [];
    State _state = State.Closed;
    bool _down;
    long _opened, _lastTouch;
    string _message = "";
    float _scale = 1;

    public LetterPad() => _timer.Tick += (_, _) => Tick();

    /// <summary>True while finger frames belong to the canvas and the cursor should stay put.</summary>
    public bool Capturing => _state is State.WaitLift or State.Ready;

    static long Now => Environment.TickCount64;

    public void Open()
    {
        _letters = Shortcut.ByLetter(Settings.Current.Letters);
        BackColor = Look.Back;
        _strokes.Clear();
        (_down, _message, _opened, _lastTouch, _state) = (false, "Draw a letter", Now, Now, State.WaitLift);
        var area = UseCursorMonitor();
        float s = _scale = ScaleToFit(area, 480, 360);
        Size = new Size((int)(480 * s), (int)(360 * s));
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        Show();
        Invalidate();
        _timer.Start();
    }

    public void CloseCanvas()
    {
        _state = State.Closed;
        _timer.Stop();
        Hide();
    }

    public void Frame(IReadOnlyList<Contact> contacts)
    {
        _lastTouch = Now;
        if (_state == State.WaitLift) { if (contacts.Count == 0) _state = State.Ready; return; }
        if (_state != State.Ready) return;
        if (contacts.Count > 1) { CloseCanvas(); return; } // two fingers: never mind
        if (contacts.Count == 0) { _down = false; return; }
        var p = new PointF((float)contacts[0].X, (float)contacts[0].Y);
        if (!_down) { _strokes.Add([]); _down = true; }
        var stroke = _strokes[^1];
        if (stroke.Count > 0 && stroke[^1] == p) return;
        stroke.Add(p);
        Invalidate();
    }

    void Tick()
    {
        long quiet = Now - _lastTouch;
        if (_state == State.Result) { if (quiet > ResultMs) CloseCanvas(); return; }
        if (Now - _opened > LimitMs || quiet > IdleMs) { CloseCanvas(); return; }
        if (_state != State.Ready || _down || _strokes.Count == 0 || quiet < Settings.Current.LetterPauseMs) return;

        // A stray tap is not a letter.
        var drawn = _strokes.Where(s => s.Count > 3).ToList();
        string? letter = drawn.Count == 0 ? null : LetterReader.Read(drawn, _letters.Keys);
        _lastTouch = Now;
        if (letter is null)
        {
            _strokes.Clear();
            (_message, _state) = ("Not sure what that was. Try again", State.Ready);
        }
        else
        {
            var target = _letters[letter];
            _state = State.Result;
            _message = target.Launch() ? $"{letter}  \u2192  {target.Name}" : $"Couldn't open {target.Name}";
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float s = _scale;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        Write(g, _message, "Segoe UI Semibold", 18 * s, Look.Fore, new(0, 8 * s, Width, 36 * s));
        Write(g, string.Join("     ", _letters.Select(l => $"{l.Key}  {l.Value.Name}")), "Segoe UI", 13 * s, Look.Dim,
            new(12 * s, Height - 42 * s, Width - 24 * s, 34 * s), wrap: true);

        var ink = new RectangleF(45 * s, 52 * s, Width - 90 * s, Height - 104 * s);
        Color from = Look.For(EdgeAction.Brightness), to = Look.For(EdgeAction.Volume);
        using var colours = new LinearGradientBrush(ink, from, to, 0f);
        using var glowColours = new LinearGradientBrush(ink, Color.FromArgb(50, from), Color.FromArgb(50, to), 0f);
        colours.WrapMode = glowColours.WrapMode = WrapMode.TileFlipXY;
        using var glow = new Pen(glowColours, 20 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var pen = new Pen(colours, 7 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        foreach (var stroke in _strokes)
        {
            if (stroke.Count < 2) continue;
            var points = stroke.Select(p => new PointF(ink.X + p.X * ink.Width, ink.Y + p.Y * ink.Height)).ToArray();
            g.DrawLines(glow, points);
            g.DrawLines(pen, points);
        }
    }
}
