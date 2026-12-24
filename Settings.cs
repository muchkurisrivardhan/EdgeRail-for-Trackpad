using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace EdgeRail;

public enum EdgeAction { None, Volume, AppVolume, Brightness, Media, Scroll, Zoom, Apps, Tabs, Undo }
public enum CornerAction { None, Draw, Mute, PlayPause, NextTrack, PreviousTrack, Screenshot, TaskView, ShowDesktop, Lock }
public enum OverlayStyle { Rail, Bar }
public enum OverlayPlace { Bottom, Top }
public enum LookTheme { System, Light, Dark }

public sealed class EdgeSettings
{
    public EdgeAction Action { get; set; }
    /// <summary>Share of the trackpad's width (left, right) or height (top, bottom).</summary>
    public double Width { get; set; } = 0.08;
    public double Sensitivity { get; set; } = 1;
    public bool Reverse { get; set; }
}

public sealed class Settings
{
    static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() }
    };

    public static Settings Current { get; set; } = new();
    public static bool FirstRun => !File.Exists(FilePath);

    public EdgeSettings Left { get; set; } = new() { Action = EdgeAction.Brightness };
    public EdgeSettings Right { get; set; } = new() { Action = EdgeAction.Volume };
    public EdgeSettings Top { get; set; } = new() { Action = EdgeAction.Media, Width = 0.07 };
    public EdgeSettings Bottom { get; set; } = new() { Width = 0.07 };

    public CornerAction TopLeft { get; set; } = CornerAction.Draw;
    public CornerAction TopRight { get; set; }
    public CornerAction BottomLeft { get; set; }
    public CornerAction BottomRight { get; set; }
    public int CornerHoldMs { get; set; } = 400;

    public bool HoldCursor { get; set; } = true;
    public int TypingPauseMs { get; set; } = 400;
    public List<string> PausedApps { get; set; } = [];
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

    /// <summary>Reads a settings file; throws JsonException if it is not one.</summary>
    public static Settings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json, Json) ?? throw new JsonException("The file is empty.");
        // The file can be edited by hand, so bring everything back into range.
        var d = new Settings();
        s.Left ??= d.Left; s.Right ??= d.Right; s.Top ??= d.Top; s.Bottom ??= d.Bottom;
        foreach (var e in new[] { s.Left, s.Right, s.Top, s.Bottom })
        {
            e.Width = Math.Clamp(e.Width, 0.03, 0.2);
            e.Sensitivity = Math.Clamp(e.Sensitivity, 0.2, 3);
        }
        s.CornerHoldMs = Math.Clamp(s.CornerHoldMs, 200, 1500);
        s.TypingPauseMs = Math.Clamp(s.TypingPauseMs, 0, 2000);
        s.MaxVolume = Math.Clamp(s.MaxVolume, 0.1, 1);
        s.MinBrightness = Math.Clamp(s.MinBrightness, 0, 0.5);
        s.OverlaySize = Math.Clamp(s.OverlaySize, 0.7, 1.8);
        s.OverlayMs = Math.Clamp(s.OverlayMs, 300, 5000);
        s.LetterPauseMs = Math.Clamp(s.LetterPauseMs, 300, 2000);
        s.PausedApps = (s.PausedApps ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        s.Letters = (s.Letters ?? d.Letters).Where(l => l is { Letter: not null, Name: not null, Open: not null }).ToList();
        return s;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Settings Load()
    {
        try { return Parse(File.ReadAllText(FilePath)); }
        catch (JsonException)
        {
            // Keep the damaged file so hand edits are not lost.
            try { File.Copy(FilePath, FilePath + ".damaged", true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, ToJson()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The "Start with Windows" switch.</summary>
public static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "EdgeRail";

    public static bool Enabled
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(Name) is not null; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(Name, false);
        }
    }
}
