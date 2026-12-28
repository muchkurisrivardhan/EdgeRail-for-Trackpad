using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace EdgeRail;

/// <summary>
/// A ring of open apps, one segment each. Sliding moves the highlight round, without end, and lifting switches. The
/// highlight takes its colour from the app's icon.
/// </summary>
/// <remarks>
/// The ring is painted once and kept. Moving the highlight repaints only the two segments involved and the hub, and
/// nothing at all is painted while the choice stays the same.
/// </remarks>
public sealed class AppWheel : FloatingForm
{
    const double Step = 0.10;                  // of the pad, to move on by one app
    const int MostSegments = 10, PageSize = 8; // with more apps than fit, they are shown a page at a time
    const double FadeMs = 110;
    const int Span = 500;
    const float Middle = Span / 2f, Outer = 238, Inner = 116, Hub = 108, Gap = 6;

    readonly System.Windows.Forms.Timer _fade = new() { Interval = 15 }, _limit = new(); // closes if the finger stops for the chosen time
    readonly Dictionary<IntPtr, OpenWindow> _known = [];
    readonly Dictionary<(Bitmap, int), Bitmap> _scaled = [];
    List<OpenWindow> _windows = [];
    readonly HashSet<int> _lit = []; // segments that still show some highlight on screen
    Bitmap? _ring, _blank;           // the finished ring, and the same without icons and names
    Surface? _surface;
    double _position;     // in apps; keeps counting past the end
    int _index, _previous;
    long _changedAt;
    bool _open;
    float _scale = 1;
    int _loads;

    public AppWheel()
    {
        _fade.Tick += (_, _) => Paint(false);
        _limit.Tick += (_, _) => Finish(false);
    }

    protected override bool PerPixel => true;

    /// <summary>How many times anything was painted, for the self-test.</summary>
    public int Paints { get; private set; }

    public OpenWindow? Selected => _windows.Count == 0 ? null : _windows[_index];

    static int Wrap(int i, int n) => ((i % n) + n) % n;

    int First => _windows.Count <= MostSegments ? 0 : _index / PageSize * PageSize;
    int Segments => _windows.Count <= MostSegments ? _windows.Count : Math.Min(PageSize, _windows.Count - First);

    /// <summary>Opens on the app in front. False if there is nothing to switch to.</summary>
    public bool Open(List<OpenWindow>? windows = null)
    {
        _windows = windows ?? OpenWindows.List();
        if (_windows.Count < 2) return false;
        (_position, _index, _previous, _changedAt, _open) = (0, 0, 0, 0, true);
        // Start with the icons from last time; they are looked up again below.
        foreach (var w in _windows)
            if (w.Icon is null && _known.TryGetValue(w.Handle, out var old)) (w.Colour, w.App, w.Icon) = (old.Colour, old.App, old.Icon);
        _known.Clear();
        foreach (var w in _windows) _known[w.Handle] = w;

        var area = UseCursorMonitor();
        _scale = ScaleToFit(area, Span, Span);
        int size = (int)(Span * _scale);
        Size = new Size(size, size);
        Location = new Point(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2);
        if (_surface?.Size != size) { _surface?.Dispose(); _surface = new Surface(size); }
        _ = Handle;
        BuildRing();
        Paint(true);
        Show();
        _limit.Stop();
        _limit.Interval = Settings.Current.WaitMs;
        _limit.Start();
        LoadIcons();
        return true;
    }

    void LoadIcons()
    {
        int load = ++_loads;
        var list = _windows;
        var before = list.Select(w => (w.Icon, w.App)).ToList();
        Task.Run(() =>
        {
            foreach (var w in list)
            {
                if (load != Volatile.Read(ref _loads)) return; // the wheel was opened again
                try { OpenWindows.Describe(w); } catch (Exception e) when (e is ExternalException or ArgumentException) { }
            }
            BeginInvoke(() =>
            {
                if (load != _loads || !_open || list.Select(w => (w.Icon, w.App)).SequenceEqual(before)) return;
                BuildRing();
                Paint(true);
            });
        });
    }

    public void Turn(double travel)
    {
        if (!_open) return;
        _position += travel / Step;
        _limit.Stop();
        _limit.Start();
        int index = Wrap((int)Math.Round(_position), _windows.Count);
        if (index == _index) return;
        int page = First;
        (_previous, _index, _changedAt) = (_index, index, Environment.TickCount64);
        if (First != page) { _previous = index; BuildRing(); Paint(true); }
        else Paint(false);
        _fade.Start();
    }

    /// <summary>Closes the wheel, switching to the highlighted app if asked.</summary>
    public void Finish(bool switchApp)
    {
        if (!_open) return; // already timed out
        _open = false;
        _fade.Stop();
        _limit.Stop();
        Hide();
        if (switchApp && _index != 0) OpenWindows.Activate(_windows[_index].Handle);
    }

    // ---- painting ----

    float Sweep => 360f / Segments;
    float AngleOf(int segment) => -90 + segment * Sweep;

    static PointF At(float degrees, float radius) =>
        new(Middle + radius * MathF.Cos(degrees * MathF.PI / 180), Middle + radius * MathF.Sin(degrees * MathF.PI / 180));

    /// <summary>One segment. The gaps are the same width all the way in, so the inner arc is trimmed by more degrees.</summary>
    GraphicsPath Segment(int segment, float grow = 0)
    {
        float outer = Outer + grow, start = AngleOf(segment) - Sweep / 2;
        float trimOuter = Gap / 2 / outer * 180 / MathF.PI, trimInner = Gap / 2 / Inner * 180 / MathF.PI;
        var path = new GraphicsPath();
        path.AddArc(Middle - outer, Middle - outer, outer * 2, outer * 2, start + trimOuter, Sweep - trimOuter * 2);
        path.AddArc(Middle - Inner, Middle - Inner, Inner * 2, Inner * 2, start + Sweep - trimInner, -(Sweep - trimInner * 2));
        path.CloseFigure();
        return path;
    }

    static Color Plate => Look.Contrast ? Color.Black : Look.Dark ? Color.FromArgb(150, 8, 11, 16) : Color.FromArgb(150, 205, 210, 218);
    static Color Face => Look.Contrast ? Color.Black : Look.Dark ? Color.FromArgb(238, 27, 33, 43) : Color.FromArgb(242, 246, 248, 251);
    static Color HubFace => Look.Contrast ? Color.Black : Look.Dark ? Color.FromArgb(248, 15, 19, 27) : Color.FromArgb(250, 255, 255, 255);
    static Color Line => Look.Contrast ? Color.FromArgb(220, 220, 220) : Look.Dark ? Color.FromArgb(90, 110, 124, 146) : Color.FromArgb(110, 150, 160, 175);

    static void Quality(Graphics g, float scale)
    {
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
    }

    /// <summary>Everything that does not depend on the highlight. Done only when the apps, icons, page or size change.</summary>
    void BuildRing()
    {
        // Drop resized icons of apps that have gone.
        var live = _windows.Select(w => w.Icon).ToHashSet();
        foreach (var key in _scaled.Keys.Where(k => !live.Contains(k.Item1)).ToList()) { _scaled[key].Dispose(); _scaled.Remove(key); }

        int size = _surface!.Size;
        if (_ring?.Width != size || _blank is null)
        {
            _ring?.Dispose();
            _blank?.Dispose();
            _ring = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            _blank = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        }
        using var g = Graphics.FromImage(_blank);
        g.Clear(Color.Transparent);
        Quality(g, _scale);
        using (var plate = new SolidBrush(Plate)) g.FillEllipse(plate, Middle - Outer - 5, Middle - Outer - 5, Outer * 2 + 10, Outer * 2 + 10);
        using var face = new SolidBrush(Face);
        using var line = new Pen(Line, 1) { LineJoin = LineJoin.Round };
        for (int i = 0; i < Segments; i++)
        {
            using var path = Segment(i);
            g.FillPath(face, path);
            g.DrawPath(line, path);
        }
        using var hub = new SolidBrush(HubFace);
        g.FillEllipse(hub, Middle - Hub, Middle - Hub, Hub * 2, Hub * 2);

        using var full = Graphics.FromImage(_ring);
        full.CompositingMode = CompositingMode.SourceCopy;
        full.DrawImageUnscaled(_blank, 0, 0);
        full.CompositingMode = CompositingMode.SourceOver;
        Quality(full, _scale);
        for (int i = 0; i < Segments; i++) DrawApp(full, i, null, 0);
    }

    /// <summary>The icon tile and name inside a segment, tinted by the highlight as it fades in.</summary>
    void DrawApp(Graphics g, int segment, Color? tint, float strength)
    {
        var w = _windows[First + segment];
        var at = At(AngleOf(segment), (Outer + Inner) / 2);
        const float tile = 54;
        float top = at.Y - 38;
        var box = new RectangleF(at.X - tile / 2, top, tile, tile);
        using (var path = Rounded(box, 13))
        {
            using var fill = new SolidBrush(Look.Dark ? Color.FromArgb(255, 38, 45, 57) : Color.FromArgb(255, 232, 236, 242));
            using var rim = new Pen(tint is { } t ? Mix(Color.FromArgb(255, 58, 66, 80), t, strength) : Look.Dark ? Color.FromArgb(255, 58, 66, 80) : Color.FromArgb(255, 212, 218, 227), 1);
            g.FillPath(fill, path);
            g.DrawPath(rim, path);
        }
        DrawIcon(g, w, new PointF(at.X, top + tile / 2), 38);

        float width = LabelWidth;
        var fore = strength > 0 ? Mix(Look.Dim, Look.Fore, strength) : Look.Contrast ? Look.Fore : Look.Dark ? Color.FromArgb(200, 206, 216) : Color.FromArgb(70, 76, 86);
        // Two windows of the same app are told apart by their titles.
        string name = NameOf(w);
        if (_windows.Any(o => o != w && NameOf(o) == name)) name = w.Title;
        Write(g, name, strength > 0.5f ? "Segoe UI Semibold" : "Segoe UI", 12.5f, fore, new(at.X - width / 2, top + tile + 4, width, 20), middle: false);
    }

    /// <summary>Fits a segment at the top, where it is as wide as its slice, and at the side, where it is as wide as the ring.</summary>
    float LabelWidth => Segments <= 4 ? 104 : Math.Min(104, (Outer + Inner) * MathF.Sin(Sweep / 2 * MathF.PI / 180) - 18);

    /// <summary>Takes the plain icon and name out of a segment before the lit ones go in.</summary>
    void ClearApp(Graphics g, int segment)
    {
        var at = At(AngleOf(segment), (Outer + Inner) / 2);
        var r = Pixels(new RectangleF(at.X - LabelWidth / 2, at.Y - 40, LabelWidth, 82));
        var state = g.Save();
        g.ResetTransform();
        g.CompositingMode = CompositingMode.SourceCopy;
        g.SetClip(r, CombineMode.Intersect);
        g.DrawImageUnscaled(_blank!, 0, 0);
        g.Restore(state);
    }

    /// <summary>Repaints what the highlight touches, or the whole wheel.</summary>
    new void Paint(bool all)
    {
        if (!_open || _surface is null || _ring is null) { _fade.Stop(); return; }
        Paints++;
        double age = Environment.TickCount64 - _changedAt;
        float t = (float)Math.Min(1, age / FadeMs);
        t = 1 - (1 - t) * (1 - t); // quick at first, then settling
        if (t >= 1) _fade.Stop();

        int now = _index - First, before = _previous - First;
        bool leaving = before != now && before >= 0 && before < Segments;
        var g = _surface.Graphics;
        g.ResetTransform();
        g.ResetClip();

        var whole = new Rectangle(0, 0, _surface.Size, _surface.Size);
        var hub = Pixels(new RectangleF(Middle - Hub - 3, Middle - Hub - 3, Hub * 2 + 6, Hub * 2 + 6));
        Rectangle dirty = whole;
        if (!all)
        {
            // A fast slide can leave several segments behind mid-fade; every one still lit needs clearing.
            var parts = new List<Rectangle> { hub, Area(now) };
            parts.AddRange(_lit.Where(i => i != now && i < Segments).Select(Area));
            using var region = new Region(Rectangle.Empty);
            foreach (var r in parts) region.Union(r);
            g.SetClip(region, CombineMode.Replace);
            dirty = Rectangle.Intersect(whole, parts.Aggregate(Rectangle.Union));
        }
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImageUnscaled(_ring, 0, 0);
        g.CompositingMode = CompositingMode.SourceOver;
        Quality(g, _scale);
        _lit.Clear();
        _lit.Add(now);
        if (leaving && t < 1) { Highlight(g, before, 1 - t); _lit.Add(before); }
        Highlight(g, now, before == now ? 1 : t);
        DrawHub(g, before == now ? 1 : t);
        g.Flush(FlushIntention.Sync);
        _surface.Show(Handle, Location, dirty);
    }

    Rectangle Pixels(RectangleF r) => Rectangle.Round(new RectangleF(r.X * _scale, r.Y * _scale, r.Width * _scale, r.Height * _scale));

    Rectangle Area(int segment)
    {
        using var path = Segment(segment, 4);
        var r = path.GetBounds();
        r.Inflate(5, 5);
        return Pixels(r);
    }

    static Color ColourOf(OpenWindow w) => IconColour.Readable(w.Icon is null ? IconColour.Neutral : w.Colour, Look.Dark);

    void Highlight(Graphics g, int segment, float strength)
    {
        ClearApp(g, segment);
        var colour = ColourOf(_windows[First + segment]);
        using var path = Segment(segment, 4 * strength);
        // Brightest near the rim, as if lit from outside.
        using (var light = new GraphicsPath())
        {
            light.AddEllipse(Middle - Outer - 12, Middle - Outer - 12, Outer * 2 + 24, Outer * 2 + 24);
            using var glow = new PathGradientBrush(light)
            {
                CenterPoint = new(Middle, Middle),
                InterpolationColors = new ColorBlend
                {
                    // 0 is the outside edge and 1 the centre.
                    Colors = [Fade(colour, 0.55f * strength), Fade(colour, 0.30f * strength), Fade(colour, 0.12f * strength), Fade(colour, 0.12f * strength)],
                    Positions = [0, 0.28f, 0.56f, 1]
                }
            };
            g.FillPath(glow, path);
        }
        using (var soft = new Pen(Fade(colour, 0.28f * strength), 5) { LineJoin = LineJoin.Round }) g.DrawPath(soft, path);
        using (var edge = new Pen(Fade(colour, strength), 1.8f) { LineJoin = LineJoin.Round }) g.DrawPath(edge, path);
        DrawApp(g, segment, colour, strength);
    }

    void DrawHub(Graphics g, float strength)
    {
        var w = _windows[_index];
        var colour = ColourOf(w);
        using (var rim = new Pen(Fade(colour, 0.35f + 0.35f * strength), 1.6f)) g.DrawEllipse(rim, Middle - Hub, Middle - Hub, Hub * 2, Hub * 2);
        DrawIcon(g, w, new PointF(Middle, Middle - 50), 54);

        string name = NameOf(w);
        Write(g, name, "Segoe UI Semibold", 18, Look.Fore, new(Middle - 92, Middle - 18, 184, 26), middle: false);
        if (name != w.Title) Write(g, w.Title, "Segoe UI", 12.5f, Look.Dim, new(Middle - 88, Middle + 10, 176, 36), wrap: true, middle: false);
        string hint = _windows.Count > MostSegments ? $"{_index + 1} of {_windows.Count} \u2022 Lift to switch" : "Slide to choose \u2022 Lift to switch";
        Write(g, hint, "Segoe UI", 11, Look.Dim, new(Middle - 85, Middle + 56, 170, 18), middle: false);
    }

    static string NameOf(OpenWindow w) => string.IsNullOrEmpty(w.App) ? w.Title : w.App;

    void DrawIcon(Graphics g, OpenWindow w, PointF middle, float size)
    {
        int pixels = (int)Math.Round(size * _scale);
        if (w.Icon is not { } icon)
        {
            // Until the icon arrives: the first letter.
            Write(g, w.Title[..1].ToUpperInvariant(), "Segoe UI Semibold", size * 0.6f, Look.Dim, new(middle.X - size / 2, middle.Y - size / 2, size, size));
            return;
        }
        if (!_scaled.TryGetValue((icon, pixels), out var ready))
        {
            ready = new Bitmap(pixels, pixels, PixelFormat.Format32bppPArgb);
            using var s = Graphics.FromImage(ready);
            s.InterpolationMode = InterpolationMode.HighQualityBicubic;
            s.PixelOffsetMode = PixelOffsetMode.HighQuality;
            s.DrawImage(icon, new Rectangle(0, 0, pixels, pixels));
            _scaled[(icon, pixels)] = ready;
        }
        // Copied pixel for pixel, so it stays sharp and cheap.
        var state = g.Save();
        g.ResetTransform();
        g.DrawImageUnscaled(ready, (int)Math.Round(middle.X * _scale - pixels / 2f), (int)Math.Round(middle.Y * _scale - pixels / 2f));
        g.Restore(state);
    }

    static Color Fade(Color c, float alpha) => Color.FromArgb((int)(255 * Math.Clamp(alpha, 0, 1)), c);

    static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>A copy of what is on screen, for the self-test.</summary>
    public Bitmap Snapshot() => _surface!.Copy();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _open = false;
            _loads++;
            _fade.Dispose();
            _limit.Dispose();
            _ring?.Dispose();
            _blank?.Dispose();
            _surface?.Dispose();
            foreach (var b in _scaled.Values) b.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Memory that both GDI+ can draw on and Windows can show directly, so nothing is copied per frame.</summary>
    sealed unsafe class Surface : IDisposable
    {
        readonly IntPtr _dc, _section, _old;
        readonly Bitmap _bitmap;
        public Graphics Graphics { get; }
        public int Size { get; }

        public Surface(int size)
        {
            Size = size;
            int* header = stackalloc int[10]; // BITMAPINFOHEADER; a negative height means top row first
            new Span<int>(header, 10).Clear();
            (header[0], header[1], header[2], header[3]) = (40, size, -size, 1 | 32 << 16);
            _dc = CreateCompatibleDC(0);
            _section = CreateDIBSection(_dc, header, 0, out var bits, 0, 0);
            if (_section == 0) { DeleteDC(_dc); throw new OutOfMemoryException("The wheel's picture could not be created."); }
            _old = SelectObject(_dc, _section);
            _bitmap = new Bitmap(size, size, size * 4, PixelFormat.Format32bppPArgb, bits);
            Graphics = Graphics.FromImage(_bitmap);
        }

        public void Show(IntPtr window, Point at, Rectangle dirty)
        {
            var size = new Size(Size, Size);
            var from = Point.Empty;
            uint blend = 0x01FF0000; // source over, full strength, per-pixel transparency
            int* rect = stackalloc int[4] { dirty.Left, dirty.Top, dirty.Right, dirty.Bottom };
            var info = new LayerInfo { Bytes = (uint)sizeof(LayerInfo), At = &at, Size = &size, Source = _dc, From = &from, Blend = &blend, Flags = 2, Dirty = rect };
            UpdateLayeredWindowIndirect(window, &info);
        }

        public Bitmap Copy() => new(_bitmap);

        public void Dispose()
        {
            Graphics.Dispose();
            _bitmap.Dispose();
            SelectObject(_dc, _old);
            DeleteObject(_section);
            DeleteDC(_dc);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LayerInfo
        {
            public uint Bytes;
            public IntPtr Screen;
            public Point* At;
            public Size* Size;
            public IntPtr Source;
            public Point* From;
            public uint Key;
            public uint* Blend;
            public uint Flags;
            public int* Dirty;
        }

        [DllImport("user32")] static extern bool UpdateLayeredWindowIndirect(IntPtr w, LayerInfo* info);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, int* info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    }
}
