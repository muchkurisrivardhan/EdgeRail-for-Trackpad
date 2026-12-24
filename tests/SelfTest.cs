namespace EdgeRail;

/// <summary>Debug builds only: EdgeRail.exe --selftest report.txt. Nudges volume and brightness, then puts both back.</summary>
static class SelfTest
{
    public static int Run(string path)
    {
        var lines = new List<string>();
        bool ok = true;
        void Check(string name, bool pass, string detail = "") { ok &= pass; lines.Add($"{(pass ? "PASS" : "FAIL")}  {name}  {detail}"); }

        var r = Slide(0.97, 0.9, 0.97, 0.3);
        Check("right edge up raises", r.Side == Side.Right && r.Up > 0.5 && r.Held, $"{r}");
        r = Slide(0.03, 0.2, 0.03, 0.8);
        Check("left edge down lowers", r.Side == Side.Left && r.Up < -0.5 && r.Held, $"{r}");
        r = Slide(0.5, 0.9, 0.5, 0.2);
        Check("middle ignored", r.Side is null && !r.Held);
        r = Slide(0.97, 0.5, 0.4, 0.45);
        Check("sideways from edge ignored", r.Side is null && !r.Held);
        r = Slide(0.5, 0.5, 0.98, 0.1);
        Check("drag into edge ignored", r.Side is null && !r.Held);
        Check("two fingers ignored", Slide(0.97, 0.9, 0.97, 0.3, 2).Side is null);
        Check("palm ignored", Slide(0.97, 0.9, 0.97, 0.3, 1, false).Side is null);
        r = Slide(0.3, 0.03, 0.8, 0.04);
        Check("top edge right skips forward", r.Side == Side.Top && r.Up > 0.4 && r.Held, $"{r}");
        Check("top edge down ignored", Slide(0.5, 0.03, 0.5, 0.7).Side is null);
        Check("corner hold", Hold(0.04, 0.06, 0.04, 0.06) == Corner.TopLeft && Hold(0.5, 0.5, 0.5, 0.5) is null && Hold(0.04, 0.06, 0.04, 0.5) is null);
        Check("corner set to nothing", Hold(0.96, 0.94, 0.96, 0.94) is null);
        Check("another corner", Hold(0.96, 0.94, 0.96, 0.94, new() { BottomRight = CornerAction.Mute }) == Corner.BottomRight);
        Check("bottom edge off at first", Slide(0.3, 0.97, 0.8, 0.97).Side is null);
        Check("bottom edge turned on", Slide(0.3, 0.97, 0.8, 0.97, settings: new() { Bottom = new() { Action = EdgeAction.Scroll } }).Side == Side.Bottom);
        Check("edge set to nothing", Slide(0.97, 0.9, 0.97, 0.3, settings: new() { Right = new() }).Side is null);
        Check("wider edge", Slide(0.86, 0.9, 0.86, 0.3).Side is null &&
            Slide(0.86, 0.9, 0.86, 0.3, settings: new() { Right = new() { Action = EdgeAction.Zoom, Width = 0.2 } }).Side == Side.Right);
        Check("blocked after typing", Slide(0.97, 0.9, 0.97, 0.3, blocked: true).Side is null);

        var custom = new Settings { TopRight = CornerAction.Lock, Theme = LookTheme.Light, PausedApps = ["game"], MaxVolume = 0.8 };
        custom.Left.Action = EdgeAction.Tabs;
        custom.Letters.Add(new() { Letter = "C", Name = "Calculator", Open = ["calc.exe"] });
        Check("settings survive saving", Settings.Parse(custom.ToJson()).ToJson() == custom.ToJson() && custom.ToJson().Contains("\"Lock\""));
        var odd = Settings.Parse("{\"Left\": null, \"Letters\": null, \"MaxVolume\": 9, \"Right\": {\"Action\": \"Zoom\", \"Width\": 5}}");
        Check("odd settings repaired", odd.Left.Action == EdgeAction.Brightness && odd.MaxVolume == 1 && odd.Right.Width == 0.2 && odd.Letters.Count == 5);
        bool refused = false;
        try { Settings.Parse("not json"); } catch (System.Text.Json.JsonException) { refused = true; }
        Check("wrong file refused", refused);
        Check("cursor released if reports stop", !HeldAfterReportsStop());

        try
        {
            var pads = Touchpad.Describe();
            Check("touchpad readable", pads.Count > 0 && pads.All(p => !p.Contains("unreadable")), string.Join("; ", pads));
        }
        catch (Exception e) { Check("touchpad readable", false, e.Message); }

        try
        {
            var v = new Volume();
            double before = v.Begin(), step = before > 0.5 ? -0.04 : 0.04;
            v.Add(step);
            double after = new Volume().Begin();
            v.Add(-step);
            double restored = new Volume().Begin();
            var limited = new Volume();
            double level = limited.Begin();
            Check("loudest volume limit", Math.Abs(limited.Add(1, level) - level) < 0.01, $"stayed at {level:0.00}");
            Check("volume", Math.Abs(after - before - step) < 0.01 && Math.Abs(restored - before) < 0.01, $"{before:0.00} -> {after:0.00} -> {restored:0.00}");
        }
        catch (Exception e) { Check("volume", false, e.Message); }

        try
        {
            int before = Brightness.Get(), target = before > 50 ? before - 10 : before + 10;
            Brightness.Set(target); Thread.Sleep(400);
            int after = Brightness.Get();
            Brightness.Set(before); Thread.Sleep(400);
            int restored = Brightness.Get();
            Check("brightness", after == target && restored == before, $"{before} -> {after} -> {restored}");
        }
        catch (Exception e) { Check("brightness", false, e.Message); }

        using (var o = new Overlay())
        {
            var sizes = new HashSet<Size>();
            foreach (var (kind, side) in new[] { (EdgeAction.Volume, Side.Right), (EdgeAction.Brightness, Side.Left), (EdgeAction.Media, Side.Top) })
            {
                o.Hide();
                o.ShowLevel(kind, side, 0.5);
                Application.DoEvents();
                sizes.Add(o.Size);
            }
            Check("level display keeps its size", sizes.Count == 2, string.Join(", ", sizes));
        }

        try { SettingsPages(Check); }
        catch (Exception e) { Check("settings window", false, e.ToString()); }
        Settings.Current = new();

        try { SwitchApps(Check); }
        catch (Exception e) { Check("switch apps", false, e.ToString()); }

        // Rough letters, drawn the way a finger might; Y in one and two strokes.
        var drawings = new (string Letter, double[][] Strokes)[]
        {
            ("Y", [[.3, .1, .5, .5], [.72, .1, .38, .95]]),
            ("Y", [[.3, .12, .33, .35, .42, .48, .55, .45, .66, .3, .7, .1, .68, .5, .6, .85, .45, .95, .33, .85]]),
            ("W", [[.15, .15, .32, .85, .5, .3, .68, .85, .86, .12]]),
            ("W", [[.12, .2, .2, .7, .3, .82, .42, .7, .48, .3, .54, .7, .66, .82, .78, .7, .87, .18]]),
            ("N", [[.25, .9, .27, .12, .7, .88, .72, .1]]),
            ("S", [[.7, .2, .55, .1, .38, .15, .32, .3, .42, .45, .6, .55, .68, .72, .58, .88, .42, .9, .28, .8]]),
            ("G", [[.7, .22, .55, .1, .38, .15, .27, .35, .26, .62, .36, .85, .53, .9, .68, .8, .7, .56, .52, .56]]),
        };
        foreach (var (letter, strokes) in drawings)
        {
            string? got = LetterReader.Read(strokes.Select(Ink).ToList(), Known);
            Check($"reads {letter}", got == letter, got ?? "nothing");
        }
        // The same letters again, badly distorted. Asking again is fine now and then; opening the wrong app is not.
        foreach (var (letter, strokes) in drawings)
        {
            var results = ReadSloppy(strokes);
            int right = results.Count(r => r == letter), wrong = results.Count(r => r is not null && r != letter);
            Check($"reads sloppy {letter}", right >= 225 && wrong <= 15, $"{right}/300 right, {wrong} wrong, {300 - right - wrong} asked again");
        }
        // Things that must not open anything.
        var others = new (string Name, double[][] Strokes)[]
        {
            ("line", [[.2, .5, .8, .5]]), ("L", [[.3, .1, .3, .9, .7, .9]]), ("T", [[.2, .1, .8, .1], [.5, .1, .5, .9]]),
            ("O", [[.5, .1, .3, .2, .22, .5, .3, .8, .5, .9, .7, .8, .78, .5, .7, .2, .5, .1]]),
            ("M", [[.2, .9, .22, .1, .5, .7, .78, .1, .8, .9]]), ("H", [[.3, .1, .3, .9], [.7, .1, .7, .9], [.3, .5, .7, .5]]),
            ("A", [[.2, .9, .5, .1, .8, .9], [.32, .6, .68, .6]]), ("Z", [[.2, .1, .8, .1, .2, .9, .8, .9]]),
            ("scribble", [[.2, .5, .8, .3, .1, .4, .9, .6, .3, .2, .6, .9, .2, .7, .8, .8, .5, .1]]),
        };
        foreach (var (name, strokes) in others)
        {
            int opened = ReadSloppy(strokes).Count(r => r is not null);
            Check($"refuses {name}", opened <= 15, $"{opened}/300 opened something");
        }
        Check("every letter opens something", Shortcut.Defaults().All(s => s.Resolve() is not null));

        try
        {
            var (from, to, wanted, appVolume) = Task.Run(Seek).GetAwaiter().GetResult();
            Check("skips through media", Math.Abs(to - wanted) < 3 && to - from > 10, $"{from:0.0}s -> {to:0.0}s, wanted {wanted:0.0}s");
            Check("app volume", appVolume, "changed this app only, then put back");
        }
        catch (Exception e) { Check("skips through media", false, e.Message); }

        File.WriteAllLines(path, lines);
        return ok ? 0 : 1;
    }

    /// <summary>Slides one finger in a straight line; returns the side that started and the total upward travel.</summary>
    static (Side? Side, double Up, bool Held) Slide(double x0, double y0, double x1, double y1, int fingers = 1, bool confident = true,
        Settings? settings = null, bool blocked = false)
    {
        var e = new GestureEngine { Blocked = () => blocked };
        e.Configure(settings ?? new());
        Side? side = null; double up = 0; bool held = false;
        e.Starting = s => { side = s; return true; };
        e.Moved += (_, d) => up += d;
        for (int i = 0; i <= 50; i++)
        {
            double t = i / 50.0;
            var c = new List<Contact> { new(1, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, confident) };
            if (fingers == 2) c.Add(new(2, 0.5, 0.5, true));
            e.Frame(c, 1000 + i * 8);
            held = e.HoldCursor(1000 + i * 8);
        }
        return (side, up, held);
    }

    static readonly string[] Known = [.. Shortcut.ByLetter(Shortcut.Defaults()).Keys];

    /// <summary>Works the settings window as a person would.</summary>
    static void SettingsPages(Action<string, bool, string> check)
    {
        int changes = 0;
        Settings.Current = new() { PausedApps = ["game"], TopRight = CornerAction.Mute };
        var window = new SettingsWindow(() => changes++) { WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -6000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        void Settle() => window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        T Find<T>(string name) where T : System.Windows.DependencyObject => Walk(window).OfType<T>().First(c => System.Windows.Automation.AutomationProperties.GetName(c) == name);

        for (int i = 0; i < SettingsWindow.Pages.Length; i++)
        {
            window.OpenPage(i);
            window.ShowTouch([new(1, 0.95, 0.4, true)]);
            Settle();
        }

        window.OpenPage(0); Settle();
        Find<System.Windows.Controls.ComboBox>("Left edge").SelectedItem = "Zoom";
        Find<System.Windows.Controls.Slider>("Right edge sensitivity").Value = 2;
        window.OpenPage(1); Settle();
        Find<System.Windows.Controls.ComboBox>("Bottom-left corner").SelectedItem = "Lock the computer";
        window.OpenPage(2); Settle();
        // W takes Y's letter, so Y's row must take W.
        Find<System.Windows.Controls.ComboBox>("Letter").SelectedItem = "W";
        Settle();
        var s = Settings.Current;
        check("settings window changes settings", s.Left.Action == EdgeAction.Zoom && s.Right.Sensitivity == 2 && s.BottomLeft == CornerAction.Lock && changes >= 4, $"{changes} changes");
        check("letters never clash", s.Letters[0].Letter == "W" && s.Letters[1].Letter == "Y", "");
        window.Close();
    }

    /// <summary>Opens four windows, turns the wheel and checks which one Windows really puts in front.</summary>
    static void SwitchApps(Action<string, bool, string> check)
    {
        static void Wait(int ms) { for (long end = Environment.TickCount64 + ms; Environment.TickCount64 < end; Thread.Sleep(10)) Application.DoEvents(); }

        // The real list, to see that names and icons can be found.
        var real = OpenWindows.List();
        foreach (var w in real) OpenWindows.Describe(w);
        check("finds open apps", real.Count > 0 && real.All(w => w.Icon is not null), $"{real.Count} windows, {real.Count(w => w.Icon is not null)} icons");

        var forms = Enumerable.Range(1, 4).Select(i => new Form { Text = $"EdgeRail test {i}", Size = new(260, 120), StartPosition = FormStartPosition.Manual, Location = new(60 * i, 60 * i) }).ToList();
        using var wheel = new AppWheel();
        try
        {
            foreach (var f in forms) f.Show();
            Wait(150);
            List<OpenWindow> Mine() => OpenWindows.List().Where(w => w.Title.StartsWith("EdgeRail test ")).ToList();
            check("lists every window", Mine().Count == 4, "");

            // Turns by so many apps, lifts, and says whether the right window came to the front.
            (bool Ok, string Detail) Try(double apps, bool lift = true)
            {
                var list = Mine();
                OpenWindows.Activate(list[0].Handle);
                Wait(150);
                list = Mine();
                wheel.Open(list);
                for (int i = 0; i < 20; i++) { wheel.Turn(apps * 0.10 / 20); Wait(10); }
                var expected = lift ? list[((int)Math.Round(apps) % 4 + 4) % 4] : list[0];
                wheel.Finish(lift);
                Wait(300);
                string front = Native.ForegroundTitle();
                return (front == expected.Title && !wheel.Visible, $"wanted {expected.Title}, got {front}");
            }
            foreach (var (name, apps) in new[] { ("next app", 1.0), ("two apps on", 2.0), ("backwards", -1.0), ("right round and past the end", 5.0), ("back to the start stays put", 4.0) })
            {
                var (ok, detail) = Try(apps);
                check($"wheel: {name}", ok, detail);
            }
            var cancelled = Try(2, lift: false);
            check("wheel: second finger cancels", cancelled.Ok, cancelled.Detail);

            foreach (var f in forms.Where(f => f.Handle != Mine()[0].Handle)) f.WindowState = FormWindowState.Minimized;
            Wait(300);
            var small = Mine();
            wheel.Open(small);
            wheel.Turn(0.10);
            wheel.Finish(true);
            Wait(500);
            var restored = forms.First(f => f.Handle == small[1].Handle);
            check("wheel: brings back a minimised app", Native.ForegroundTitle() == small[1].Title && restored.WindowState == FormWindowState.Normal, Native.ForegroundTitle());
        }
        finally { foreach (var f in forms) f.Dispose(); }

        if (real.Count < 2) return;
        // Colours come from the icons.
        static Bitmap Paint(Color back, Color mark)
        {
            var b = new Bitmap(64, 64);
            using var g = Graphics.FromImage(b);
            using var brush = new SolidBrush(back);
            using var dot = new SolidBrush(mark);
            g.FillEllipse(brush, 2, 2, 60, 60);
            g.FillEllipse(dot, 20, 20, 24, 24);
            return b;
        }
        using (var orange = Paint(Color.FromArgb(217, 119, 87), Color.White))
        using (var grey = Paint(Color.FromArgb(60, 60, 60), Color.White))
        using (var mostly = Paint(Color.White, Color.FromArgb(0, 120, 212)))
        {
            Color o = IconColour.Of(orange), b = IconColour.Of(mostly);
            check("icon colour: tile", Math.Abs(o.R - 217) < 12 && Math.Abs(o.G - 119) < 12 && Math.Abs(o.B - 87) < 12, $"{o}");
            check("icon colour: small mark on white", Math.Abs(b.GetHue() - Color.FromArgb(0, 120, 212).GetHue()) < 8, $"{b}");
            check("icon colour: grey stays neutral", IconColour.Of(grey) == IconColour.Neutral, "");
        }

        // Nothing is painted unless the choice changes, and nothing at all once it is closed.
        wheel.Open(real);
        Wait(400);
        int before = wheel.Paints;
        for (int i = 0; i < 40; i++) wheel.Turn(i % 2 == 0 ? 0.01 : -0.01);
        Wait(100);
        check("wheel: idle finger paints nothing", wheel.Paints == before, $"{wheel.Paints - before} paints");
        wheel.Turn(0.10);
        Wait(300);
        int settled = wheel.Paints;
        Wait(200);
        check("wheel: one change is a short fade", settled > before && settled - before <= 12 && wheel.Paints == settled, $"{settled - before} paints");
        wheel.Turn(0.10);
        wheel.Finish(false);
        settled = wheel.Paints;
        Wait(200);
        check("wheel: closing stops the fade", wheel.Paints == settled, "");

        // Partial repaints must leave exactly what a full repaint would.
        wheel.Open(real);
        Wait(400);
        // Slowly, then three changes at once, then back through some of them mid-fade.
        for (int i = 0; i < 2; i++) { wheel.Turn(0.10); Wait(250); }
        for (int i = 0; i < 3; i++) wheel.Turn(0.10);
        Wait(40);
        for (int i = 0; i < 2; i++) wheel.Turn(-0.10);
        Wait(300);
        using (var partial = wheel.Snapshot())
        {
            wheel.Finish(false);
            wheel.Open(real);
            wheel.Turn(0.30);
            Wait(400);
            using var direct = wheel.Snapshot();
            int different = 0;
            for (int y = 0; y < direct.Height; y += 3)
                for (int x = 0; x < direct.Width; x += 3)
                {
                    Color p = partial.GetPixel(x, y), q = direct.GetPixel(x, y);
                    if (Math.Abs(p.A - q.A) + Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 12) different++;
                }
            wheel.Finish(false);
            check("wheel: leaves no traces", different == 0, $"{different} pixels differ");
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        wheel.Open(real);
        double open = watch.Elapsed.TotalMilliseconds;
        Wait(200);
        watch.Restart();
        for (int i = 0; i < 20; i++) wheel.Turn(0.10);
        double turn = watch.Elapsed.TotalMilliseconds / 20;
        wheel.Finish(false);
        check("wheel: fast enough", open < 100 && turn < 12, $"opens in {open:0} ms, {turn:0.0} ms a change");
    }

    static IEnumerable<System.Windows.DependencyObject> Walk(System.Windows.DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Walk(child)) yield return below;
        }
    }

    static Corner? Hold(double x0, double y0, double x1, double y1, Settings? settings = null)
    {
        var e = new GestureEngine();
        e.Configure(settings ?? new());
        Corner? held = null;
        e.CornerHeld += c => held = c;
        for (int i = 0; i <= 70; i++) e.Frame([new(1, x0 + (x1 - x0) * i / 70, y0 + (y1 - y0) * i / 70, true)], 1000 + i * 8);
        return held;
    }

    /// <summary>Fills in the points between corners, as the trackpad would report them.</summary>
    static List<PointF> Ink(double[] xy)
    {
        var points = new List<PointF>();
        for (int i = 0; i + 3 < xy.Length; i += 2)
            for (int k = 0; k < 12; k++)
                points.Add(new((float)(xy[i] + (xy[i + 2] - xy[i]) * k / 12), (float)(xy[i + 1] + (xy[i + 3] - xy[i + 1]) * k / 12)));
        points.Add(new((float)xy[^2], (float)xy[^1]));
        return points;
    }

    /// <summary>Reads 300 distorted copies, on half the processors.</summary>
    static List<string?> ReadSloppy(double[][] strokes) => Enumerable.Range(0, 300).AsParallel()
        .WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount / 2))
        .Select(i => LetterReader.Read(Sloppy(strokes, new Random(i)), Known)).ToList();

    static List<List<PointF>> Sloppy(double[][] strokes, Random r)
    {
        double Spread(double by) => (r.NextDouble() * 2 - 1) * by;
        double angle = Spread(0.2), sx = 0.7 + Spread(0.3), sy = 0.8 + Spread(0.2), slant = Spread(0.2);
        return strokes.Select(s =>
        {
            // Move the corners as well as shaking the line between them.
            var bent = s.Select(v => v + Spread(0.05)).ToArray();
            return Ink(bent).Select(p =>
            {
                double x = (p.X - 0.5) * sx + (p.Y - 0.5) * slant, y = (p.Y - 0.5) * sy;
                return new PointF((float)(0.5 + x * Math.Cos(angle) - y * Math.Sin(angle) + Spread(0.008)),
                    (float)(0.5 + x * Math.Sin(angle) + y * Math.Cos(angle) + Spread(0.008)));
            }).ToList();
        }).ToList();
    }

    /// <summary>Plays two minutes of silence and scrubs it, leaving any real media alone.</summary>
    static async Task<(double From, double To, double Wanted, bool AppVolume)> Seek()
    {
        string wav = Path.Combine(Path.GetTempPath(), $"edgerail-{Environment.ProcessId}.wav");
        const int rate = 8000, bytes = rate * 120;
        using (var w = new BinaryWriter(File.Create(wav)))
        {
            w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate); w.Write((short)1); w.Write((short)8);
            w.Write("data"u8); w.Write(bytes); w.Write(Enumerable.Repeat((byte)128, bytes).ToArray());
        }
        try
        {
            using var player = new Windows.Media.Playback.MediaPlayer { Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(wav)) };
            player.Play();
            var scrubber = new Scrubber();
            await scrubber.Connect();
            for (int i = 0; i < 50; i++)
            {
                await Task.Delay(100);
                if (scrubber.Find("EdgeRail") is not { } session || !scrubber.Begin(session)) continue;
                double from = player.PlaybackSession.Position.TotalSeconds;
                scrubber.Add(0.5); // half the pad: 15 s of a two-minute track
                await scrubber.Commit();
                await Task.Delay(500);
                var app = new AppVolume();
                double master = new Volume().Begin();
                double? first = app.Begin("EdgeRail");
                app.Add(-0.3);
                bool ok = first is not null && Math.Abs((new AppVolume().Begin("edgerail") ?? -1) - (first.Value - 0.3)) < 0.01
                    && Math.Abs(new Volume().Begin() - master) < 0.01 && new AppVolume().Begin("no such app") is null;
                app.Add(0.3);
                return (from, player.PlaybackSession.Position.TotalSeconds, from + 15.5, ok);
            }
            throw new TimeoutException("test player never appeared in the media controls");
        }
        finally { try { File.Delete(wav); } catch (IOException) { } }
    }

    static bool HeldAfterReportsStop()
    {
        var e = new GestureEngine();
        for (int i = 0; i < 20; i++) e.Frame([new(1, 0.97, 0.9 - i * 0.02, true)], i * 8);
        return e.HoldCursor(20 * 8 + 1000);
    }
}

public sealed unsafe partial class Touchpad
{
    /// <summary>Describes the touchpads that can be read.</summary>
    public static List<string> Describe()
    {
        uint n = 0;
        GetRawInputDeviceList(null, ref n, 16);
        var list = new RAWINPUTDEVICELIST[n];
        fixed (RAWINPUTDEVICELIST* p = list) GetRawInputDeviceList(p, ref n, 16);
        var found = new List<string>();
        uint* info = stackalloc uint[8];
        foreach (var item in list)
        {
            uint size = 32;
            info[0] = 32;
            GetRawInputDeviceInfoW(item.Handle, 0x2000000b, (IntPtr)info, ref size);
            if (item.Type != 2 || info[5] != (Digitizer | 0x05u << 16)) continue;
            var d = Open(item.Handle);
            found.Add(d is null ? "touchpad found but unreadable"
                : $"{d.Fingers.Count} fingers per report, aspect {d.Aspect:0.00}, x {d.Fingers[0].MinX}..{d.Fingers[0].MaxX}, y {d.Fingers[0].MinY}..{d.Fingers[0].MaxY}");
        }
        return found;
    }

    struct RAWINPUTDEVICELIST { public IntPtr Handle; public uint Type; }
    [System.Runtime.InteropServices.DllImport("user32")] static extern uint GetRawInputDeviceList(RAWINPUTDEVICELIST* list, ref uint n, uint size);
}
