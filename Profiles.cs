using System.Text.RegularExpressions;

namespace EdgeRail;

/// <summary>What an edge does instead in one app. Width, sensitivity and direction stay as usual.</summary>
public sealed class EdgeChange
{
    public EdgeAction Action { get; set; }
    public string Forward { get; set; } = "";
    public string Back { get; set; } = "";
}

/// <summary>Different controls while one app or website is in front. Anything not listed stays as usual.</summary>
public sealed partial class Profile
{
    public string Name { get; set; } = "";
    /// <summary>Program name without ".exe". Empty for a website.</summary>
    public string App { get; set; } = "";
    /// <summary>The website's name as its tab shows it, such as "YouTube".</summary>
    public string Site { get; set; } = "";
    public Dictionary<Side, EdgeChange> Edges { get; set; } = [];
    public Dictionary<Corner, CornerAction> Corners { get; set; } = [];
    public Dictionary<Corner, string> CornerKeys { get; set; } = [];

    public bool IsSite => App == "";

    public static Profile PowerPoint() => new()
    {
        Name = "PowerPoint", App = "POWERPNT", Edges = { [Side.Top] = new() { Action = EdgeAction.Keys, Forward = "Page Down", Back = "Page Up" } }
    };

    public static Profile YouTube() => new()
    {
        Name = "YouTube", Site = "YouTube", Edges = { [Side.Top] = new() { Action = EdgeAction.Media } }, Corners = { [Corner.TopRight] = CornerAction.PlayPause }
    };

    static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen", "librewolf", "waterfox", "floorp", "chromium", "thorium", "duckduckgo", "comet"
    };

    /// <summary>Whether this is for the window in front. A website is known only by its browser window's title.</summary>
    public bool Matches(string app, string title)
    {
        if (!IsSite) return app.Equals(App, StringComparison.OrdinalIgnoreCase);
        if (Site == "" || !Browsers.Contains(app)) return false;
        // "(3) A video - YouTube - Brave": one whole part must match, so a page that only mentions YouTube does not count.
        return Separators().Split(title).Any(part => Extras().Replace(part, "").Trim().Equals(Site, StringComparison.OrdinalIgnoreCase));
    }

    public bool Sound() => Name is not null && App is not null && Site is not null;

    public void Repair()
    {
        Edges = (Edges ?? []).Where(e => e.Value is not null).ToDictionary();
        foreach (var e in Edges.Values) (e.Forward, e.Back) = (Combo.Tidy(e.Forward), Combo.Tidy(e.Back));
        Corners ??= [];
        CornerKeys = (CornerKeys ?? []).ToDictionary(k => k.Key, k => Combo.Tidy(k.Value));
    }

    [GeneratedRegex(@"\s+[-\u2013\u2014|\u2022\u00B7]\s+")] private static partial Regex Separators();
    // An unread count in front, and what Edge adds for its other tabs.
    [GeneratedRegex(@"^\(\d+\+?\)\s*|\s+and \d+ more pages?$")] private static partial Regex Extras();
}
