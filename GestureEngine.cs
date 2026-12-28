namespace EdgeRail;

/// <summary>One finger. X and Y run 0..1 from the top-left of the trackpad.</summary>
public readonly record struct Contact(int Id, double X, double Y, bool Confident);

public enum Side { Left, Right, Top, Bottom }
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>Turns finger frames into edge slides and corner holds. No Windows calls, so it can be tested with made-up frames.</summary>
public sealed class GestureEngine
{
    enum State { Idle, Pending, Active, Ignored }

    /// <summary>Corner size as a share of the pad.</summary>
    public static (double Width, double Height) CornerSize(bool forgiving) => forgiving ? (0.16, 0.24) : (0.10, 0.15);

    const long PendingHoldMs = 250;    // how long the cursor is held while deciding
    const long StaleMs = 200;          // never hold the cursor without fresh reports

    State _state = State.Idle;
    int _id;
    double _startX, _startY, _last;
    long _startTime, _lastFrame;
    Corner? _corner;
    double _left, _right, _top, _bottom; // edge widths, 0 when off
    HashSet<Corner> _corners = [];
    long _cornerHold;
    double _cornerWidth, _cornerHeight;
    double _startTravel;  // of pad height, before a slide counts
    double _wobble;       // movement a corner hold allows

    /// <summary>Pad width divided by height.</summary>
    public double Aspect { get; set; } = 1.5;

    /// <summary>A touch landed on a live zone. Return true to leave it alone, e.g. just after typing.</summary>
    public Func<bool>? Blocked;
    /// <summary>A slide is starting. Return false to leave it as normal cursor movement.</summary>
    public Func<Side, bool>? Starting;
    /// <summary>Travel since the last frame as a fraction of the pad: up for the sides, right for top and bottom.</summary>
    public event Action<Side, double>? Moved;
    /// <summary>The slide is over; true if the finger lifted, false if another touch interrupted it.</summary>
    public event Action<Side, bool>? Ended;
    public event Action<Corner>? CornerHeld;

    public Side Side { get; private set; }

    public GestureEngine() => Configure(new Settings());

    public void Configure(Settings s)
    {
        static double Width(EdgeSettings e) => e.Action == EdgeAction.None ? 0 : e.Width;
        (_left, _right, _top, _bottom) = (Width(s.Left), Width(s.Right), Width(s.Top), Width(s.Bottom));
        _corners = Enum.GetValues<Corner>().Where(c => s.CornerOf(c) != CornerAction.None).ToHashSet();
        _cornerHold = s.CornerHoldMs;
        (_cornerWidth, _cornerHeight) = CornerSize(s.Forgiving);
        (_startTravel, _wobble) = s.Forgiving ? (0.06, 0.05) : (0.03, 0.02);
    }

    public bool HoldCursor(long now) => now - _lastFrame < StaleMs &&
        (_state == State.Active || (_state == State.Pending && now - _startTime < PendingHoldMs));

    public void Reset() => Leave(State.Idle, false);

    void Leave(State next, bool lifted)
    {
        bool wasActive = _state == State.Active;
        _state = next;
        if (wasActive) Ended?.Invoke(Side, lifted);
    }

    public void Frame(IReadOnlyList<Contact> contacts, long now)
    {
        _lastFrame = now;
        if (contacts.Count == 0) { Leave(State.Idle, true); return; }
        // A second finger or a palm means scrolling, zooming or typing: stay out until all lift.
        if (contacts.Count > 1 || !contacts[0].Confident) { Leave(State.Ignored, false); return; }

        var c = contacts[0];
        if (_state is State.Pending or State.Active && c.Id != _id) Leave(State.Idle, true);

        switch (_state)
        {
            case State.Idle:
                (_id, _startX, _startY, _startTime) = (c.Id, c.X, c.Y, now);
                _corner = CornerAt(c.X, c.Y);
                bool live = _corner is not null || SideAt() is not null || EndAt() is not null;
                _state = live && !(Blocked?.Invoke() ?? false) ? State.Pending : State.Ignored;
                break;

            case State.Pending:
                double dx = Math.Abs(c.X - _startX) * Aspect, dy = Math.Abs(c.Y - _startY), far = Math.Max(dx, dy);
                if (far > _wobble) _corner = null;
                if (_corner is { } corner && now - _startTime >= _cornerHold)
                {
                    _state = State.Ignored;
                    CornerHeld?.Invoke(corner);
                }
                else if (dy > _startTravel && dy > dx * 1.5) Begin(SideAt(), c.Y);
                else if (dx > _startTravel && dx > dy * 1.5) Begin(EndAt(), c.X);
                else if (far > _startTravel * 2.5) _state = State.Ignored; // a diagonal: just the cursor
                break;

            case State.Active:
                bool across = Side is Side.Top or Side.Bottom;
                double at = across ? c.X : c.Y;
                double delta = across ? at - _last : _last - at;
                _last = at;
                if (delta != 0) Moved?.Invoke(Side, delta);
                break;
        }
    }

    Corner? CornerAt(double x, double y)
    {
        bool left = x <= _cornerWidth, right = x >= 1 - _cornerWidth, top = y <= _cornerHeight, bottom = y >= 1 - _cornerHeight;
        if (!(left || right) || !(top || bottom)) return null;
        var corner = top ? (left ? Corner.TopLeft : Corner.TopRight) : left ? Corner.BottomLeft : Corner.BottomRight;
        return _corners.Contains(corner) ? corner : null;
    }

    // Where the touch began decides which edges it may use; its direction picks between them.
    Side? SideAt() => _left > 0 && _startX <= _left ? Side.Left : _right > 0 && _startX >= 1 - _right ? Side.Right : null;
    Side? EndAt() => _top > 0 && _startY <= _top ? Side.Top : _bottom > 0 && _startY >= 1 - _bottom ? Side.Bottom : null;

    void Begin(Side? side, double at)
    {
        _state = State.Ignored;
        if (side is not { } s) return;
        (Side, _last) = (s, at);
        if (Starting?.Invoke(s) ?? true) _state = State.Active;
    }
}
