using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace EdgeRail;

public enum EdgeAction { None, Volume, AppVolume, Brightness, Media, Scroll, Zoom, Apps, Tabs, Undo, Keys }
public enum CornerAction { None, Draw, Mute, PlayPause, NextTrack, PreviousTrack, Screenshot, TaskView, ShowDesktop, Lock, Keys }
public enum OverlayStyle { Rail, Bar }
public enum OverlayPlace { Bottom, Top }
public enum LookTheme { System, Light, Dark, Contrast }

public sealed class EdgeSettings
{
    public EdgeAction Action { get; set; }
    /// <summary>Share of the trackpad's width (left, right) or height (top, bottom).</summary>
    public double Width { get; set; } = 0.08;
    public double Sensitivity { get; set; } = 1;
    public bool Reverse { get; set; }
    /// <summary>For EdgeAction.Keys: what to press going up or right, and going down or left.</summary>
    public string Forward { get; set; } = "";
    public string Back { get; set; } = "";
}

/// <summary>Everything Easy Reach changes, so it can all be put back.</summary>
public sealed record Reach(double[] Widths, double[] Speeds, bool Forgiving, double Size, int OverlayMs, LookTheme Theme, int WaitMs, int CornerHoldMs, int LetterPauseMs)
{
    public static readonly Reach Easy = new([0.15, 0.15, 0.15, 0.15], [0.6, 0.6, 0.6, 0.6], true, 1.6, 3000, LookTheme.Contrast, 30000, 600, 1200);
}

public sealed class Settings
{
    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgeRail", "settings.json");
    /// <summary>Where version 1.0 kept them. Read once if there is nothing in the new place, and left alone.</summary>
    static readonly string OldPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() }
    };

    static Settings? _active;

    public static Settings Current { get; set { field = value; _active = null; } } = new();
    /// <summary>The settings with any changes for the app in front.</summary>
    public static Settings Active => _active ?? Current;
    public static void Use(string app, string title) => _active = Current.For(app, title);
    public static bool FirstRun => !File.Exists(FilePath) && !File.Exists(OldPath);

    public EdgeSettings Left { get; set; } = new() { Action = EdgeAction.Brightness };
    public EdgeSettings Right { get; set; } = new() { Action = EdgeAction.Volume };
    public EdgeSettings Top { get; set; } = new() { Action = EdgeAction.Media, Width = 0.07 };
    public EdgeSettings Bottom { get; set; } = new() { Width = 0.07 };

    public CornerAction TopLeft { get; set; } = CornerAction.Draw;
    public CornerAction TopRight { get; set; }
    public CornerAction BottomLeft { get; set; }
    public CornerAction BottomRight { get; set; }
    public Dictionary<Corner, string> CornerKeys { get; set; } = [];
    public int CornerHoldMs { get; set; } = 400;
    /// <summary>Bigger corners, and a finger that shakes a little still counts as still.</summary>
    public bool Forgiving { get; set; }
    /// <summary>How long the app wheel waits for a finger that has stopped. The drawing canvas follows it.</summary>
    public int WaitMs { get; set; } = 10000;
    /// <summary>What Easy Reach replaced; null while it is off.</summary>
    public Reach? BeforeReach { get; set; }

    public bool HoldCursor { get; set; } = true;
    public int TypingPauseMs { get; set; } = 400;
    public List<string> PausedApps { get; set; } = [];
    /// <summary>Different controls for some apps and websites.</summary>
    public List<Profile> Profiles { get; set; } = [Profile.PowerPoint()];
    public double MaxVolume { get; set; } = 1;
    public double MinBrightness { get; set; }

    public bool ShowOverlay { get; set; } = true;
    public OverlayStyle Style { get; set; } = OverlayStyle.Rail;
    public OverlayPlace Place { get; set; } = OverlayPlace.Bottom;
    public double OverlaySize { get; set; } = 1;
    public int OverlayMs { get; set; } = 1100;
    public LookTheme Theme { get; set; } = LookTheme.Dark;
    public bool AccentColour { get; set; }

    public int LetterPauseMs { get; set; } = 650;
    public List<Shortcut> Letters { get; set; } = Shortcut.Defaults();

    EdgeSettings[] Edges => [Left, Right, Top, Bottom];

    public EdgeSettings Edge(Side side) => side switch { Side.Left => Left, Side.Right => Right, Side.Top => Top, _ => Bottom };

    public CornerAction CornerOf(Corner corner) => corner switch
    {
        Corner.TopLeft => TopLeft, Corner.TopRight => TopRight, Corner.BottomLeft => BottomLeft, _ => BottomRight
    };

    public void SetCorner(Corner corner, CornerAction action)
    {
        switch (corner)
        {
            case Corner.TopLeft: TopLeft = action; break;
            case Corner.TopRight: TopRight = action; break;
            case Corner.BottomLeft: BottomLeft = action; break;
            default: BottomRight = action; break;
        }
    }

    /// <summary>These settings as they apply in an app. A website comes before the browser it is in.</summary>
    public Settings For(string app, string title) =>
        (Profiles.FirstOrDefault(p => p.IsSite && p.Matches(app, title)) ?? Profiles.FirstOrDefault(p => !p.IsSite && p.Matches(app, title))) is { } p ? With(p) : this;

    /// <summary>A copy with a profile's changes made. Everything else is shared with these settings.</summary>
    public Settings With(Profile p)
    {
        var s = (Settings)MemberwiseClone();
        EdgeSettings Changed(Side side)
        {
            var usual = Edge(side);
            return !p.Edges.TryGetValue(side, out var e) ? usual : new()
            {
                Action = e.Action, Forward = e.Forward, Back = e.Back, Width = usual.Width, Sensitivity = usual.Sensitivity,
                Reverse = usual.Reverse && e.Action != EdgeAction.Keys // its two shortcuts already say which way is which
            };
        }
        (s.Left, s.Right, s.Top, s.Bottom) = (Changed(Side.Left), Changed(Side.Right), Changed(Side.Top), Changed(Side.Bottom));
        s.CornerKeys = new(CornerKeys);
        foreach (var (corner, action) in p.Corners)
        {
            s.SetCorner(corner, action);
            s.CornerKeys[corner] = p.CornerKeys.GetValueOrDefault(corner, "");
        }
        return s;
    }

    public void SetReach(bool on)
    {
        if (on == BeforeReach is not null) return;
        var now = new Reach([.. Edges.Select(e => e.Width)], [.. Edges.Select(e => e.Sensitivity)], Forgiving, OverlaySize, OverlayMs, Theme, WaitMs, CornerHoldMs, LetterPauseMs);
        var next = BeforeReach ?? Reach.Easy;
        BeforeReach = on ? now : null;
        for (int i = 0; i < 4; i++) (Edges[i].Width, Edges[i].Sensitivity) = (next.Widths[i], next.Speeds[i]);
        (Forgiving, OverlaySize, OverlayMs, Theme, WaitMs, CornerHoldMs, LetterPauseMs) =
            (next.Forgiving, next.Size, next.OverlayMs, next.Theme, next.WaitMs, next.CornerHoldMs, next.LetterPauseMs);
        Repair();
    }

    /// <summary>Reads a settings file; throws JsonException if it is not one.</summary>
    public static Settings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json, Json) ?? throw new JsonException("The file is empty.");
        s.Repair();
        return s;
    }

    /// <summary>The file can be edited by hand, so bring everything back into range.</summary>
    void Repair()
    {
        var d = new Settings();
        Left ??= d.Left; Right ??= d.Right; Top ??= d.Top; Bottom ??= d.Bottom;
        foreach (var e in Edges)
        {
            e.Width = Math.Clamp(e.Width, 0.03, 0.2);
            e.Sensitivity = Math.Clamp(e.Sensitivity, 0.2, 3);
            (e.Forward, e.Back) = (Combo.Tidy(e.Forward), Combo.Tidy(e.Back));
        }
        CornerKeys = (CornerKeys ?? []).ToDictionary(k => k.Key, k => Combo.Tidy(k.Value));
        CornerHoldMs = Math.Clamp(CornerHoldMs, 200, 1500);
        WaitMs = Math.Clamp(WaitMs, 5000, 60000);
        if (BeforeReach is { } b && (b.Widths?.Length != 4 || b.Speeds?.Length != 4)) BeforeReach = null;
        TypingPauseMs = Math.Clamp(TypingPauseMs, 0, 2000);
        MaxVolume = Math.Clamp(MaxVolume, 0.1, 1);
        MinBrightness = Math.Clamp(MinBrightness, 0, 0.5);
        OverlaySize = Math.Clamp(OverlaySize, 0.7, 1.8);
        OverlayMs = Math.Clamp(OverlayMs, 300, 5000);
        LetterPauseMs = Math.Clamp(LetterPauseMs, 300, 2000);
        PausedApps = (PausedApps ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        Profiles = (Profiles ?? []).Where(p => p is not null && p.Sound()).ToList();
        foreach (var p in Profiles) p.Repair();
        Letters = (Letters ?? d.Letters).Where(l => l is { Letter: not null, Name: not null, Open: not null }).ToList();
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Settings Load() => Load(FilePath, OldPath);

    public static Settings Load(string path, string old)
    {
        bool moving = !File.Exists(path) && File.Exists(old);
        try
        {
            var s = Parse(File.ReadAllText(moving ? old : path));
            if (moving) s.Save(path);
            return s;
        }
        catch (JsonException)
        {
            // Keep the damaged file so hand edits are not lost. One in the old place is never written to anyway.
            try { if (!moving) File.Copy(path, path + ".damaged", true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new();
    }

    public void Save() => Save(FilePath);

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Written beside it and swapped in, so a crash halfway cannot damage the file.
            File.WriteAllText(path + ".new", ToJson());
            File.Move(path + ".new", path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The "Start with Windows" switch. The Microsoft Store version has to ask Windows; otherwise it is a registry entry.</summary>
public static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "EdgeRail";

    static readonly bool Store = InStorePackage();

    static bool InStorePackage()
    {
        // Started from another packaged app, this can report that app's package, so check that it is really ours.
        try { return AppContext.BaseDirectory.StartsWith(Windows.ApplicationModel.Package.Current.InstalledLocation.Path, StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is InvalidOperationException or COMException or IOException) { return false; }
    }

    /// <summary>Turns it on or off. False if Windows refuses, which it does once it has been turned off in Task Manager.</summary>
    public static bool Set(bool on)
    {
        if (!Store) { Enabled = on; return true; }
        return Task.Run(async () =>
        {
            var task = await StartupTask.GetAsync("EdgeRail");
            if (!on) { task.Disable(); return true; }
            return await task.RequestEnableAsync() is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }).GetAwaiter().GetResult();
    }

    public static bool Enabled
    {
        get
        {
            if (Store) return Task.Run(async () => (await StartupTask.GetAsync("EdgeRail")).State).GetAwaiter().GetResult() is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(Name) is not null;
        }
        private set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(Name, false);
        }
    }
}
