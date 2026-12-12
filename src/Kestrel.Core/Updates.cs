using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace Kestrel.Core;

/// <summary>Asks GitHub for the latest release, only when the user presses the button. Nothing
/// about the user is sent; the request carries a generic user agent.</summary>
public static class Updates
{
    public const string Repo = "mustafamelihcetin/kestrel-app";
    public static string ReleasesUrl => $"https://github.com/{Repo}/releases/latest";

    public static Version Current => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0);

    public static async Task<(Version? latest, string? url)> Latest(CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Kestrel", Current.ToString(3)));
        using var r = await http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        if (!r.IsSuccessStatusCode) return (null, null);
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        var tag = doc.RootElement.GetProperty("tag_name").GetString();
        var url = doc.RootElement.GetProperty("html_url").GetString();
        return (Parse(tag), url);
    }

    /// <summary>"v1.2" or "1.2.0" -> 1.2.0</summary>
    public static Version? Parse(string? tag)
    {
        if (tag is null) return null;
        var t = tag.TrimStart('v', 'V');
        if (!Version.TryParse(t.Contains('.') ? t : t + ".0", out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static bool IsNewer(Version latest, Version current) =>
        latest > new Version(current.Major, current.Minor, Math.Max(0, current.Build));
}
