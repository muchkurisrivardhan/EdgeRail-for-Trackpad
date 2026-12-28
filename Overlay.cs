using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace EdgeRail;

/// <summary>Colours chosen in the settings.</summary>
public static class Look
{
    public static bool Dark => Settings.Current.Theme switch
    {
        LookTheme.Dark or LookTheme.Contrast => true,
        LookTheme.Light => false,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is not 1
    };

    /// <summary>High contrast: white on solid black, with strong outlines.</summary>
    public static bool Contrast => Settings.Current.Theme == LookTheme.Contrast;

    public static Color Back => Contrast ? Color.Black : Dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(249, 249, 249);
    public static Color Fore => Dark ? Color.White : Color.FromArgb(28, 28, 28);
    public static Color Dim => Contrast ? Color.FromArgb(230, 230, 230) : Dark ? Color.FromArgb(165, 165, 165) : Color.FromArgb(95, 95, 95);
    public static Color Track => Contrast ? Color.FromArgb(130, 130, 130) : Dark ? Color.FromArgb(85, 85, 85) : Color.FromArgb(205, 205, 205);

    public static Color For(EdgeAction action)
    {
        if (Settings.Current.AccentColour && !Contrast)
        {
            var kind = Dark ? Windows.UI.ViewManagement.UIColorType.AccentLight2 : Windows.UI.ViewManagement.UIColorType.Accent;
            var c = new Windows.UI.ViewManagement.UISettings().GetColorValue(kind);
            return Color.FromArgb(c.R, c.G, c.B);
        }
        return (action, Dark) switch
        {
            (EdgeAction.Brightness, true) => Color.FromArgb(255, 200, 80),
            (EdgeAction.Brightness, false) => Color.FromArgb(214, 138, 0),
            (EdgeAction.Media, true) => Color.FromArgb(255, 110, 130),
            (EdgeAction.Media, false) => Color.FromArgb(214, 48, 80),
            (EdgeAction.Volume, true) => Color.FromArgb(96, 205, 255),
            (EdgeAction.Volume, false) => Color.FromArgb(0, 103, 192),
            (EdgeAction.AppVolume, true) => Color.FromArgb(120, 225, 170),
            (EdgeAction.AppVolume, false) => Color.FromArgb(15, 123, 80),
            (_, true) => Color.FromArgb(190, 160, 255),
            _ => Color.FromArgb(110, 70, 200)
        };
    }
}

/// <summary>A rounded panel above everything that never takes focus or clicks.</summary>
public abstract class FloatingForm : Form
{
    protected FloatingForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
    }

    /// <summary>Scale of the monitor in use. The form's own DeviceDpi can be out of date while it is hidden.</summary>
    protected float DpiScale { get; private set; } = 1;

    /// <summary>Picks the monitor with the cursor and returns its free area.</summary>
    protected Rectangle UseCursorMonitor()
    {
        var at = Cursor.Position;
        if (GetDpiForMonitor(MonitorFromPoint(at, 2), 0, out uint dpi, out _) == 0) DpiScale = dpi / 96f;
        return Screen.FromPoint(at).WorkingArea;
    }

    /// <summary>The monitor's scale with the chosen size on top, kept small enough to fit. A size below 100% shrinks only the level display.</summary>
    protected float ScaleToFit(Rectangle area, float width, float height) =>
        Math.Min(DpiScale * Math.Max(1, (float)Settings.Current.OverlaySize), Math.Min(area.Width / width, area.Height / height) * 0.96f);

    /// <summary>True for a form that draws its own shape and transparency.</summary>
    protected virtual bool PerPixel => false;

    // Sizes are already right for the monitor, so Windows Forms must not scale them again.
    protected override void OnDpiChanged(DpiChangedEventArgs e) => e.Cancel = true;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x80000 | 0x8; // no-activate, tool, click-through, layered, topmost
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (PerPixel) return;
        SetLayeredWindowAttributes(Handle, 0, 245, 2);
        int round = 2;
        DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }

    /// <summary>Centred text, cut short with dots if it does not fit.</summary>
    protected static void Write(Graphics g, string text, string font, float size, Color colour, RectangleF box, bool wrap = false, bool middle = true)
    {
        using var face = new Font(font, size, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(colour);
        using var format = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        if (middle) format.LineAlignment = StringAlignment.Center;
        if (!wrap) format.FormatFlags = StringFormatFlags.NoWrap;
        g.DrawString(text, face, brush, box, format);
    }

    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(Point at, uint flags);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
}

/// <summary>The level display: a rail beside the edge in use, or a bar across the middle.</summary>
public sealed class Overlay : FloatingForm
{
    readonly System.Windows.Forms.Timer _hide = new();
    EdgeAction _kind;
    Side _side;
    double _value;
    string _text = "";
    object? _layout;

    public Overlay() => _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };

    bool Upright => Settings.Current.Style == OverlayStyle.Rail && _side is Side.Left or Side.Right;
    float Scaled => DpiScale * (float)Settings.Current.OverlaySize;

    public void ShowLevel(EdgeAction kind, Side side, double value, string? text = null)
    {
        var settings = Settings.Current;
        if (!settings.ShowOverlay) return;
        (_kind, _side, _value, _text) = (kind, side, value, text ?? $"{Math.Round(value * 100)}");
        var layout = (Upright, side, settings.OverlaySize, settings.Place, settings.Style);
        if (!Visible || !layout.Equals(_layout))
        {
            _layout = layout;
            BackColor = Look.Back;
            var area = UseCursorMonitor();
            float s = Scaled;
            int gap = (int)(16 * DpiScale);
            Size = Upright ? new Size((int)(52 * s), (int)(236 * s)) : new Size((int)(262 * s), (int)(48 * s));
            // In rail style the top edge's bar goes along the top of the screen, like the side rails do at the sides.
            bool top = settings.Style == OverlayStyle.Rail ? side == Side.Top : settings.Place == OverlayPlace.Top;
            Location = Upright
                ? new Point(side == Side.Left ? area.X + gap : area.Right - Width - gap, area.Y + (area.Height - Height) / 2)
                : new Point(area.X + (area.Width - Width) / 2, top ? area.Y + gap : area.Bottom - Height - gap);
            Show();
        }
        Invalidate();
        _hide.Stop();
        _hide.Interval = settings.OverlayMs;
        _hide.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float s = Scaled;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        string icon = _kind switch
        {
            EdgeAction.Brightness => "\uE706",
            EdgeAction.Media => "\uE768",
            EdgeAction.AppVolume => "\uE8D6",
            _ => _value < 0.005 ? "\uE74F" : _value < 0.34 ? "\uE993" : _value < 0.67 ? "\uE994" : "\uE995"
        };
        float thick = (Upright ? 8 : 4) * s;
        using var track = new Pen(Look.Track, thick) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var fill = new Pen(Look.For(_kind), thick) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float level = (float)Math.Clamp(_value, 0, 1);

        Write(g, _text, "Segoe UI", 14 * s, Look.Fore, Upright ? new(0, 8 * s, Width, 24 * s) : new(192 * s, 0, 68 * s, Height));
        Write(g, icon, "Segoe Fluent Icons", 17 * s, Look.Fore, Upright ? new(0, Height - 40 * s, Width, 32 * s) : new(6 * s, 0, 36 * s, Height));
        PointF from = Upright ? new(Width / 2f, Height - 52 * s) : new(50 * s, Height / 2f);
        PointF to = Upright ? new(Width / 2f, 44 * s) : new(188 * s, Height / 2f);
        g.DrawLine(track, from, to);
        if (level > 0.005) g.DrawLine(fill, from, new PointF(from.X + (to.X - from.X) * level, from.Y + (to.Y - from.Y) * level));
    }
}
