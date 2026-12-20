using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace Kestrel.Core;

/// <summary>Asks GitHub Releases (free, no server of our own) for the latest version. Nothing
/// about the user is sent; the request carries only "Kestrel/version" as user agent.</summary>
public static class Updates
{
    public const string Repo = "mustafamelihcetin/kestrel-app";
    public static string ReleasesUrl => $"https://github.com/{Repo}/releases/latest";

    public static Version Current => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0);

    public sealed record Release(Version Version, string PageUrl, string? SetupUrl, string? Sha256 = null);

    public static async Task<(Version? latest, string? url)> Latest(CancellationToken ct = default)
    {
        var r = await LatestRelease(ct);
        return (r?.Version, r?.PageUrl);
    }

    public static async Task<Release?> LatestRelease(CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Kestrel", Current.ToString(3)));
        using var r = await http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        if (!r.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        var v = Parse(doc.RootElement.GetProperty("tag_name").GetString());
        if (v is null) return null;
        string? setup = null, sha = null;
        if (doc.RootElement.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (name.StartsWith("Kestrel-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    setup = a.GetProperty("browser_download_url").GetString();
                    // GitHub publishes each asset's SHA-256 ("sha256:…"); the download is checked against it.
                    sha = a.TryGetProperty("digest", out var dg) && dg.GetString() is { } d && d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? d[7..] : null;
                }
            }
        return new Release(v, doc.RootElement.GetProperty("html_url").GetString() ?? ReleasesUrl, setup, sha);
    }

    /// <summary>Downloads the installer to %TEMP% and starts it silently; it closes Kestrel, updates
    /// it in place for the current user and starts it again.</summary>
    public static async Task<bool> InstallAsync(Release rel, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (AppId.IsDev) return false; // a release would install the other copy
        if (rel.SetupUrl is null || !rel.SetupUrl.StartsWith("https://github.com/" + Repo + "/", StringComparison.OrdinalIgnoreCase)) return false;
        if (rel.Sha256 is not { Length: 64 }) return false; // nothing to check the download against: never run it
        // A fresh folder of its own: no other file (a planted DLL) sits next to the installer.
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Kestrel-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = System.IO.Path.Combine(dir, $"Kestrel-Setup-{rel.Version}.exe");
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
        {
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Kestrel", Current.ToString(3)));
            using var resp = await http.GetAsync(rel.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0, read = 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(file);
            var buf = new byte[81920];
            for (int n; (n = await src.ReadAsync(buf, ct)) > 0;)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                read += n;
                if (total > 0) progress?.Report((double)read / total);
            }
        }
        // Kestrel runs as admin and the installer will too: run only the exact bytes GitHub published.
        string got;
        await using (var fs = File.OpenRead(file)) got = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(fs, ct));
        if (!got.Equals(rel.Sha256, StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(dir, true); } catch (IOException) { } return false; }
        // Update where it is installed: Program Files (all users) or the user's own folder.
        // Always all users: a just-for-me copy moves to Program Files on its next update (one UAC prompt),
        // after which Kestrel opens as admin without asking. The installer removes the old copy.
        var scope = "/ALLUSERS";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,
            $"/SILENT /SUPPRESSMSGBOXES {scope} /NORESTART") { UseShellExecute = true });
        return true;
    }

    // Automatic check: on by default, at most once a day, can be turned off in Care › About.
    static string PrefFile => AppData.File("updates.txt");

    public static bool AutoCheck
    {
        get { try { return !File.Exists(PrefFile) || !File.ReadAllText(PrefFile).StartsWith("off"); } catch (IOException) { return true; } }
        set { try { File.WriteAllText(PrefFile, (value ? "on" : "off") + "|" + LastCheck.ToString("O")); } catch (IOException) { } }
    }

    static DateTime LastCheck
    {
        get
        {
            try
            {
                var parts = File.Exists(PrefFile) ? File.ReadAllText(PrefFile).Split('|') : [];
                return parts.Length > 1 && DateTime.TryParse(parts[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue;
            }
            catch (IOException) { return DateTime.MinValue; }
        }
    }

    /// <summary>The automatic daily check. Returns a newer release, or null. Never throws.</summary>
    public static async Task<Release?> DailyCheck()
    {
        if (AppData.IsStore || AppId.IsDev || !AutoCheck || DateTime.UtcNow - LastCheck < TimeSpan.FromHours(20)) return null;
        try
        {
            var r = await LatestRelease();
            File.WriteAllText(PrefFile, "on|" + DateTime.UtcNow.ToString("O"));
            return r is not null && IsNewer(r.Version, Current) ? r : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException) { return null; }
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
