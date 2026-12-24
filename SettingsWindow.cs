namespace EdgeRail;

// Inside the namespace so these win over the Windows Forms names used by the rest of the app.
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using ListBox = System.Windows.Controls.ListBox;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using TextBox = System.Windows.Controls.TextBox;

/// <summary>The settings. Every change applies at once; there is no OK button.</summary>
public sealed class SettingsWindow : Window
{
    public static readonly string[] Pages = ["Edges", "Corners", "Letters", "Appearance", "General"];

    readonly Action _changed;
    readonly ListBox _nav = new() { BorderThickness = new(0), Background = Brushes.Transparent, Margin = new(8, 4, 8, 8) };
    readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(12, 0, 24, 24), Focusable = false };
    TrackpadView? _pad;

    static Settings S => Settings.Current;

    public SettingsWindow(Action changed)
    {
        _changed = changed;
        // The Windows 11 control styles need an Application object, though Windows Forms runs the message loop.
        _ = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        ThemeMode = ThemeMode.System;
        Title = "EdgeRail for Trackpad";
        (Width, Height, MinWidth, MinHeight) = (940, 720, 720, 480);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!))
            if (icon is not null) Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());

        string[] glyphs = ["\uE7C2", "\uE744", "\uE8D2", "\uE790", "\uE713"];
        for (int i = 0; i < Pages.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(4, 6, 4, 6) };
            row.Children.Add(new TextBlock { Text = glyphs[i], FontFamily = new("Segoe Fluent Icons"), FontSize = 16, Width = 30, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = Pages[i], FontSize = 14 });
            var item = new ListBoxItem { Content = row };
            AutomationProperties.SetName(item, Pages[i]);
            _nav.Items.Add(item);
        }
        _nav.SelectionChanged += (_, _) => Render();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new() { Width = new(190) });
        grid.ColumnDefinitions.Add(new());
        grid.Children.Add(_nav);
        grid.Children.Add(_page);
        Grid.SetColumn(_page, 1);
        Content = grid;
        _nav.SelectedIndex = 0;
    }

    public void OpenPage(int index) => _nav.SelectedIndex = index;

    /// <summary>Shows where the fingers are on the trackpad picture.</summary>
    public void ShowTouch(IReadOnlyList<Contact> contacts) => _pad?.Touch(contacts);

    void Changed()
    {
        _pad?.InvalidateVisual();
        _changed();
    }

    void Render()
    {
        _pad = null;
        var page = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
        page.Children.Add(new TextBlock { Text = Pages[_nav.SelectedIndex], FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new(0, 16, 0, 12) });
        switch (_nav.SelectedIndex)
        {
            case 0: Edges(page); break;
            case 1: Corners(page); break;
            case 2: LettersPage(page); break;
            case 3: Appearance(page); break;
            default: General(page); break;
        }
        _page.Content = page;
        _page.ScrollToTop();
    }

    // ---- pages ----

    void Edges(StackPanel page)
    {
        AddPad(page, "Slide along an edge to try it. Your finger shows up here.");
        foreach (var (side, name) in new[] { (Side.Right, "Right edge"), (Side.Left, "Left edge"), (Side.Top, "Top edge"), (Side.Bottom, "Bottom edge") })
        {
            var e = S.Edge(side);
            var more = new WrapPanel { Margin = new(0, 12, 0, 0) };
            more.Children.Add(Labelled("Sensitivity", Slide($"{name} sensitivity", 0.2, 3, 0.1, () => e.Sensitivity, v => e.Sensitivity = v, v => $"{v:0.0}\u00D7")));
            more.Children.Add(Labelled("Width", Slide($"{name} width", 0.03, 0.2, 0.01, () => e.Width, v => e.Width = v, Percent)));
            more.Children.Add(Labelled("Direction", Check("Reverse", $"{name} reverse", () => e.Reverse, v => e.Reverse = v)));
            more.Visibility = e.Action == EdgeAction.None ? Visibility.Collapsed : Visibility.Visible;
            var pick = Choose(name, Actions.EdgeNames, () => e.Action, v =>
            {
                e.Action = v;
                more.Visibility = v == EdgeAction.None ? Visibility.Collapsed : Visibility.Visible;
            });
            page.Children.Add(Card(name, null, pick, more));
        }
    }

    void Corners(StackPanel page)
    {
        AddPad(page, "Rest one finger still in a corner to use it.");
        foreach (var (corner, name) in new[] { (Corner.TopLeft, "Top-left corner"), (Corner.TopRight, "Top-right corner"), (Corner.BottomLeft, "Bottom-left corner"), (Corner.BottomRight, "Bottom-right corner") })
            page.Children.Add(Card(name, null, Choose(name, Actions.CornerNames, () => S.CornerOf(corner), v => S.SetCorner(corner, v))));
        AddSlide(page, "Hold time", "How long to rest your finger before the corner responds", 200, 1500, 50, () => S.CornerHoldMs, v => S.CornerHoldMs = (int)v, v => $"{v / 1000:0.00} s");
    }

    void LettersPage(StackPanel page)
    {
        page.Children.Add(Note("Hold the corner set to \u201CDraw a letter\u201D, lift, then draw a capital letter on the trackpad. Open can be a web address, " +
            "a program or an app link such as whatsapp: . Separate choices with | and the first one available is used."));
        var rows = new StackPanel();
        page.Children.Add(rows);
        foreach (var s in S.Letters) rows.Children.Add(LetterRow(rows, s));
        var add = new Button { Content = "Add a letter", Margin = new(0, 8, 0, 16) };
        add.Click += (_, _) =>
        {
            string free = Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).FirstOrDefault(c => S.Letters.All(l => l.Letter != c)) ?? "";
            if (free == "") return; // the whole alphabet is taken
            var s = new Shortcut { Letter = free };
            S.Letters.Add(s);
            rows.Children.Add(LetterRow(rows, s));
            Changed();
        };
        page.Children.Add(add);
        AddSlide(page, "Drawing pause", "How long to wait after you lift, in case the letter has another stroke", 300, 2000, 50, () => S.LetterPauseMs, v => S.LetterPauseMs = (int)v, v => $"{v / 1000:0.00} s");
    }

    UIElement LetterRow(StackPanel rows, Shortcut s)
    {
        var grid = new Grid();
        foreach (var width in new GridLength[] { new(72), new(130), new(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new() { Width = width });
        var card = Frame(grid);

        var letter = new ComboBox { Margin = new(0, 0, 8, 0) };
        AutomationProperties.SetName(letter, "Letter");
        for (char c = 'A'; c <= 'Z'; c++) letter.Items.Add(c.ToString());
        letter.SelectedItem = s.Letter.ToUpperInvariant();
        letter.SelectionChanged += (_, _) =>
        {
            if (letter.SelectedItem is not string pick || pick == s.Letter) return;
            // Two rows cannot share a letter, so the other one takes this row's old letter.
            if (S.Letters.FirstOrDefault(l => l != s && l.Letter == pick) is { } other)
            {
                (other.Letter, s.Letter) = (s.Letter, pick);
                Changed();
                Dispatcher.BeginInvoke(Render);
                return;
            }
            s.Letter = pick;
            Changed();
        };
        var name = Text("Name", s.Name, v => s.Name = v);
        var open = Text("Open", string.Join(" | ", s.Open), v => s.Open = v.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        var browse = new Button { Content = "Browse", Margin = new(0, 0, 8, 0) };
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = "Choose what to open", Filter = "Programs and shortcuts|*.exe;*.lnk;*.url;*.bat|All files|*.*" };
            if (dialog.ShowDialog(this) != true) return;
            open.Text = dialog.FileName;
            if (name.Text == "") name.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
        };
        var test = new Button { Content = "Test", Margin = new(0, 0, 8, 0) };
        test.Click += (_, _) =>
        {
            if (!s.Launch()) MessageBox.Show(this, "That couldn't be opened. Check the address or path.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
        };
        var remove = new Button { Content = "Remove" };
        remove.Click += (_, _) => { S.Letters.Remove(s); rows.Children.Remove(card); Changed(); };

        UIElement[] cells = [letter, name, open, browse, test, remove];
        for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); grid.Children.Add(cells[i]); }
        return card;
    }

    void Appearance(StackPanel page)
    {
        AddCheck(page, "Show the level on screen", null, () => S.ShowOverlay, v => S.ShowOverlay = v);
        AddChoice(page, "Style", "Rail stands beside the edge you are using; bar is always in the middle", new() { [OverlayStyle.Rail] = "Rail", [OverlayStyle.Bar] = "Bar" }, () => S.Style, v => S.Style = v);
        AddChoice(page, "Bar position", null, new() { [OverlayPlace.Bottom] = "Bottom of the screen", [OverlayPlace.Top] = "Top of the screen" }, () => S.Place, v => S.Place = v);
        AddSlide(page, "Size", null, 0.7, 1.8, 0.1, () => S.OverlaySize, v => S.OverlaySize = v, Percent);
        AddSlide(page, "Stay on screen for", null, 300, 5000, 100, () => S.OverlayMs, v => S.OverlayMs = (int)v, v => $"{v / 1000:0.0} s");
        AddChoice(page, "Theme", null, new() { [LookTheme.Dark] = "Dark", [LookTheme.Light] = "Light", [LookTheme.System] = "Same as Windows" }, () => S.Theme, v => S.Theme = v);
        AddCheck(page, "Use my Windows accent colour", "Otherwise each control has its own colour", () => S.AccentColour, v => S.AccentColour = v);
    }

    void General(StackPanel page)
    {
        AddCheck(page, "Start with Windows", null, () => Startup.Enabled, v => Startup.Enabled = v);
        AddCheck(page, "Hold the cursor still while sliding", null, () => S.HoldCursor, v => S.HoldCursor = v);
        AddSlide(page, "Pause after typing", "Ignores edges just after a key press, so a resting palm does nothing. Only the time is noted, never which key.",
            0, 2000, 100, () => S.TypingPauseMs, v => S.TypingPauseMs = (int)v, v => v == 0 ? "Off" : $"{v / 1000:0.0} s");
        AddSlide(page, "Loudest volume", "Sliding never goes above this", 0.1, 1, 0.05, () => S.MaxVolume, v => S.MaxVolume = v, Percent);
        AddSlide(page, "Lowest brightness", "Sliding never goes below this", 0, 0.5, 0.05, () => S.MinBrightness, v => S.MinBrightness = v, Percent);
        page.Children.Add(PausedApps());

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 12, 0, 0) };
        buttons.Children.Add(Push("Save a copy", () =>
        {
            var dialog = new SaveFileDialog { FileName = "EdgeRail settings.json", Filter = "EdgeRail settings|*.json" };
            if (dialog.ShowDialog(this) != true) return;
            try { File.WriteAllText(dialog.FileName, S.ToJson()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"The copy couldn't be saved. {e.Message}"); }
        }));
        buttons.Children.Add(Push("Load a copy", () =>
        {
            var dialog = new OpenFileDialog { Filter = "EdgeRail settings|*.json" };
            if (dialog.ShowDialog(this) != true) return;
            try { Settings.Current = Settings.Parse(File.ReadAllText(dialog.FileName)); }
            catch (JsonException) { Tell("That isn't an EdgeRail settings file. Nothing was changed."); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"The file couldn't be read. {e.Message}"); return; }
            Changed();
            Render();
        }));
        buttons.Children.Add(Push("Reset everything", () =>
        {
            if (MessageBox.Show(this, "Put every setting back to how it started, including your letters?", Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            Settings.Current = new();
            Changed();
            Render();
        }));
        page.Children.Add(buttons);
        page.Children.Add(Note($"EdgeRail for Trackpad {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}"));
    }

    UIElement PausedApps()
    {
        var list = new WrapPanel { Margin = new(0, 8, 0, 0) };
        void Fill()
        {
            list.Children.Clear();
            foreach (string app in S.PausedApps)
            {
                var chip = Push($"{app}  \u2715", () => { S.PausedApps.Remove(app); Fill(); Changed(); });
                chip.Margin = new(0, 0, 8, 8);
                AutomationProperties.SetName(chip, $"Remove {app}");
                list.Children.Add(chip);
            }
            list.Visibility = S.PausedApps.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        Fill();
        var add = new ComboBox { MinWidth = 220 };
        AutomationProperties.SetName(add, "Add an open app");
        add.Items.Add("Add an open app");
        add.SelectedIndex = 0;
        add.DropDownOpened += (_, _) =>
        {
            while (add.Items.Count > 1) add.Items.RemoveAt(1);
            var open = Process.GetProcesses();
            foreach (string name in open.Where(p => p.MainWindowHandle != 0).Select(p => p.ProcessName).Distinct()
                .Where(n => n != "EdgeRail" && !S.PausedApps.Contains(n)).Order()) add.Items.Add(name);
            foreach (var p in open) p.Dispose();
        };
        add.SelectionChanged += (_, _) =>
        {
            if (add.SelectedIndex <= 0) return;
            S.PausedApps.Add((string)add.SelectedItem);
            add.SelectedIndex = 0;
            Fill();
            Changed();
        };
        return Card("Pause in these apps", "Edges and corners do nothing while one of them is in front, such as a game", add, list);
    }

    // ---- building blocks ----

    static string Percent(double v) => $"{v * 100:0}%";

    void AddSlide(StackPanel page, string title, string? note, double min, double max, double step, Func<double> get, Action<double> set, Func<double, string> show) =>
        page.Children.Add(Card(title, note, Slide(title, min, max, step, get, set, show)));

    void AddCheck(StackPanel page, string title, string? note, Func<bool> get, Action<bool> set) => page.Children.Add(Card(title, note, Check("", title, get, set)));

    void AddChoice<T>(StackPanel page, string title, string? note, Dictionary<T, string> options, Func<T> get, Action<T> set) where T : struct, Enum =>
        page.Children.Add(Card(title, note, Choose(title, options, get, set)));

    void AddPad(StackPanel page, string note)
    {
        _pad = new TrackpadView { Height = 230, Margin = new(0, 0, 0, 4) };
        page.Children.Add(_pad);
        var text = Note(note);
        text.TextAlignment = TextAlignment.Center;
        page.Children.Add(text);
    }

    static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new(0, 4, 0, 12) };

    static Border Frame(UIElement content)
    {
        var border = new Border { Child = content, CornerRadius = new(6), BorderThickness = new(1), Padding = new(16, 12, 16, 12), Margin = new(0, 0, 0, 6) };
        border.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return border;
    }

    static Border Card(string title, string? note, UIElement control, UIElement? more = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 16, 0) };
        words.Children.Add(new TextBlock { Text = title, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (note is not null) words.Children.Add(new TextBlock { Text = note, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.Children.Add(words);
        grid.Children.Add(control);
        Grid.SetColumn(control, 1);
        if (more is null) return Frame(grid);
        var stack = new StackPanel();
        stack.Children.Add(grid);
        stack.Children.Add(more);
        return Frame(stack);
    }

    static StackPanel Labelled(string label, UIElement control)
    {
        var stack = new StackPanel { Margin = new(0, 0, 28, 0) };
        stack.Children.Add(new TextBlock { Text = label, FontSize = 12, Opacity = 0.7 });
        stack.Children.Add(control);
        return stack;
    }

    ComboBox Choose<T>(string name, Dictionary<T, string> options, Func<T> get, Action<T> set) where T : struct, Enum
    {
        var box = new ComboBox { MinWidth = 220, ItemsSource = options.Values.ToList(), SelectedItem = options[get()], VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) => { set(options.First(o => o.Value == (string)box.SelectedItem).Key); Changed(); };
        return box;
    }

    StackPanel Slide(string name, double min, double max, double step, Func<double> get, Action<double> set, Func<double, string> show)
    {
        var value = new TextBlock { Text = show(get()), Width = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = get(), TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2,
            Width = 170, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, e) => { set(Math.Round(e.NewValue, 3)); value.Text = show(e.NewValue); Changed(); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(slider);
        row.Children.Add(value);
        return row;
    }

    CheckBox Check(string label, string name, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { Content = label, IsChecked = get(), VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        AutomationProperties.SetName(box, name);
        box.Click += (_, _) => { set(box.IsChecked == true); Changed(); };
        return box;
    }

    TextBox Text(string name, string value, Action<string> set)
    {
        var box = new TextBox { Text = value, Margin = new(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name);
        box.TextChanged += (_, _) => { set(box.Text.Trim()); Changed(); };
        return box;
    }

    static Button Push(string text, Action click)
    {
        var button = new Button { Content = text, Margin = new(0, 0, 8, 0) };
        button.Click += (_, _) => click();
        return button;
    }

    void Tell(string text) => MessageBox.Show(this, text, Title, MessageBoxButton.OK, MessageBoxImage.Information);
}

/// <summary>A picture of the trackpad with its live zones and any fingers on it.</summary>
public sealed class TrackpadView : FrameworkElement
{
    IReadOnlyList<Contact> _contacts = [];

    public void Touch(IReadOnlyList<Contact> contacts)
    {
        _contacts = contacts.ToArray();
        InvalidateVisual();
    }

    static Color Convert(System.Drawing.Color c, byte alpha = 255) => Color.FromArgb(alpha, c.R, c.G, c.B);

    protected override void OnRender(DrawingContext g)
    {
        double height = ActualHeight - 2, width = Math.Min(ActualWidth - 2, height * 1.5);
        if (width <= 0 || height <= 0) return;
        var pad = new Rect((ActualWidth - width) / 2, 1, width, height);
        // Mid-greys that read on both the light and the dark window.
        var fill = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128));
        var line = new Pen(new SolidColorBrush(Color.FromArgb(150, 128, 128, 128)), 1.5);
        var shape = new RectangleGeometry(pad, 14, 14);
        g.DrawGeometry(fill, null, shape);
        g.PushClip(shape);

        var s = Settings.Current;
        var text = (Brush?)TryFindResource("TextFillColorPrimaryBrush") ?? SystemColors.WindowTextBrush;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Words(string words, double max) => new(words, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, text, dpi)
            { MaxTextWidth = max, MaxLineCount = 3, TextAlignment = TextAlignment.Center };

        foreach (var side in Enum.GetValues<Side>())
        {
            var e = s.Edge(side);
            if (e.Action == EdgeAction.None) continue;
            double w = pad.Width * e.Width, h = pad.Height * e.Width;
            var zone = side switch
            {
                Side.Left => new Rect(pad.X, pad.Y, w, pad.Height),
                Side.Right => new Rect(pad.Right - w, pad.Y, w, pad.Height),
                Side.Top => new Rect(pad.X, pad.Y, pad.Width, h),
                _ => new Rect(pad.X, pad.Bottom - h, pad.Width, h)
            };
            g.DrawRectangle(new SolidColorBrush(Convert(Look.For(e.Action), 150)), null, zone);
            var label = Words(Actions.EdgeNames[e.Action], side is Side.Left or Side.Right ? 84 : 220);
            double x = side switch { Side.Left => zone.Right + 6, Side.Right => zone.Left - 90, _ => pad.X + pad.Width / 2 - 110 };
            double y = side switch { Side.Top => zone.Bottom + 4, Side.Bottom => zone.Top - label.Height - 4, _ => pad.Y + (pad.Height - label.Height) / 2 };
            g.DrawText(label, new Point(x, y));
        }
        foreach (var corner in Enum.GetValues<Corner>())
        {
            if (s.CornerOf(corner) == CornerAction.None) continue;
            double w = pad.Width * GestureEngine.CornerWidth, h = pad.Height * GestureEngine.CornerHeight;
            var at = new Point(corner is Corner.TopLeft or Corner.BottomLeft ? pad.X : pad.Right - w, corner is Corner.TopLeft or Corner.TopRight ? pad.Y : pad.Bottom - h);
            g.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(210, 150, 110, 240)), null, new Rect(at, new Size(w, h)), 6, 6);
        }
        foreach (var c in _contacts)
            g.DrawEllipse(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)), new Pen(new SolidColorBrush(Color.FromRgb(0, 120, 212)), 3), new Point(pad.X + c.X * pad.Width, pad.Y + c.Y * pad.Height), 11, 11);
        g.Pop();
        g.DrawGeometry(null, line, shape);
    }
}
