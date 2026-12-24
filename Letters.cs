using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace EdgeRail;

/// <summary>What a letter opens. Each entry in Open is tried in turn: an app link, a web address or a program path.</summary>
public sealed class Shortcut
{
    public string Letter { get; set; } = "";
    public string Name { get; set; } = "";
    public string[] Open { get; set; } = [];

    public static List<Shortcut> Defaults() =>
    [
        new() { Letter = "Y", Name = "YouTube", Open = ["https://www.youtube.com"] },
        new() { Letter = "W", Name = "WhatsApp", Open = ["whatsapp:", "https://web.whatsapp.com"] },
        new() { Letter = "N", Name = "Netflix", Open = ["https://www.netflix.com"] },
        new() { Letter = "S", Name = "Spotify", Open = ["spotify:", "https://open.spotify.com"] },
        new() { Letter = "G", Name = "Google", Open = ["https://www.google.com"] },
    ];

    /// <summary>Finished entries by letter; the later of two with the same letter wins.</summary>
    public static Dictionary<string, Shortcut> ByLetter(IEnumerable<Shortcut> all) => all
        .Where(s => s.Letter.Length == 1 && s.Open.Any(o => o.Trim() != ""))
        .GroupBy(s => s.Letter.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.Last());

    /// <summary>The first entry this computer can open: an app link counts only if its app is installed.</summary>
    public string? Resolve() => Open.Select(o => o.Trim()).Where(o => o != "").FirstOrDefault(target =>
    {
        int colon = target.IndexOf(':');
        if (colon <= 1) return true; // a path or a program name
        string scheme = target[..colon];
        if (scheme is "http" or "https") return true;
        using var key = Registry.ClassesRoot.OpenSubKey(scheme);
        return key?.GetValue("URL Protocol") is not null;
    });

    public bool Launch()
    {
        if (Resolve() is not { } target) return false;
        Native.AllowForeground();
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); return true; }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException) { return false; }
    }
}
