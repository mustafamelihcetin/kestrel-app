using System.Diagnostics;
using System.Text.Json;

namespace Kestrel.Core.Apps;

/// <summary>An app that came with Windows (or the PC maker) that many people never use.</summary>
public sealed record BuiltInApp(string Package, string Name, string Why, bool Recommended)
{
    public string FullName { get; init; } = "";
}

/// <summary>
/// The "debloat" list, kept short and honest: only apps that are safe to remove for the current user and can be
/// put back from the Microsoft Store. Nothing Windows itself needs (Store, Settings, Photos, Calculator, Edge…) is here.
/// </summary>
public static class BuiltInApps
{
    static IEnumerable<BuiltInApp> Known() =>
    [
        new("Microsoft.BingNews", Loc.T("News", "Haberler"), Loc.T("A news feed app", "Haber akışı uygulaması"), true),
        new("Microsoft.BingWeather", Loc.T("Weather", "Hava Durumu"), Loc.T("Weather app", "Hava durumu uygulaması"), false),
        new("Microsoft.GetHelp", Loc.T("Get Help", "Yardım Al"), Loc.T("Support chat app", "Destek sohbet uygulaması"), true),
        new("Microsoft.Getstarted", Loc.T("Tips", "İpuçları"), Loc.T("Windows tips", "Windows ipuçları"), true),
        new("Microsoft.MicrosoftSolitaireCollection", "Solitaire", Loc.T("Card games with ads", "Reklamlı kart oyunları"), true),
        new("Microsoft.People", Loc.T("People", "Kişiler"), Loc.T("Old contacts app", "Eski kişiler uygulaması"), true),
        new("Microsoft.WindowsFeedbackHub", Loc.T("Feedback Hub", "Geri Bildirim Merkezi"), Loc.T("Send feedback to Microsoft", "Microsoft'a geri bildirim gönderme"), true),
        new("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office)", Loc.T("A launcher that advertises Office; your Office apps stay", "Office'i tanıtan başlatıcı; Office uygulamaların kalır"), true),
        new("Microsoft.ZuneVideo", Loc.T("Movies & TV", "Filmler ve TV"), Loc.T("Old video store app", "Eski video mağazası uygulaması"), true),
        new("Microsoft.PowerAutomateDesktop", "Power Automate", Loc.T("Automation tool for power users", "İleri kullanıcılar için otomasyon aracı"), true),
        new("Microsoft.WindowsMaps", Loc.T("Maps", "Haritalar"), Loc.T("Offline maps app", "Çevrimdışı harita uygulaması"), true),
        new("Microsoft.549981C3F5F10", "Cortana", Loc.T("Retired assistant", "Emekliye ayrılmış asistan"), true),
        new("Microsoft.BingSearch", "Bing Search", Loc.T("Bing search app", "Bing arama uygulaması"), true),
        new("king.com.CandyCrushSaga", "Candy Crush Saga", Loc.T("Preinstalled game", "Önceden yüklü oyun"), true),
        new("king.com.CandyCrushSodaSaga", "Candy Crush Soda Saga", Loc.T("Preinstalled game", "Önceden yüklü oyun"), true),
        new("Clipchamp.Clipchamp", "Clipchamp", Loc.T("Video editor", "Video düzenleyici"), false),
        new("Microsoft.Todos", "Microsoft To Do", Loc.T("To-do lists", "Yapılacaklar listesi"), false),
        new("Microsoft.MicrosoftStickyNotes", Loc.T("Sticky Notes", "Yapışkan Notlar"), Loc.T("Notes on the desktop", "Masaüstü notları"), false),
        new("Microsoft.YourPhone", Loc.T("Phone Link", "Telefon Bağlantısı"), Loc.T("Connects your phone", "Telefonunu bağlar"), false),
        new("MicrosoftCorporationII.QuickAssist", Loc.T("Quick Assist", "Hızlı Yardım"), Loc.T("Remote help", "Uzaktan yardım"), false),
        new("Microsoft.GamingApp", "Xbox", Loc.T("Xbox app; keep it if you play PC Game Pass", "Xbox uygulaması; PC Game Pass oynuyorsan kalsın"), false),
        new("Microsoft.XboxGamingOverlay", "Xbox Game Bar", Loc.T("Win+G overlay; keep it if you record games", "Win+G katmanı; oyun kaydediyorsan kalsın"), false),
        new("Microsoft.OutlookForWindows", Loc.T("Outlook (new)", "Outlook (yeni)"), Loc.T("New Mail app", "Yeni posta uygulaması"), false),
        new("Microsoft.Copilot", "Copilot", Loc.T("AI assistant app", "Yapay zekâ asistanı"), false),
        new("SpotifyAB.SpotifyMusic", "Spotify", Loc.T("Preinstalled by the PC maker", "Bilgisayar üreticisi yüklemiş"), false),
    ];

    /// <summary>The known apps that are installed for this user.</summary>
    public static List<BuiltInApp> Installed()
    {
        var json = PowerShell("Get-AppxPackage | Select-Object Name, PackageFullName | ConvertTo-Json -Compress");
        if (string.IsNullOrWhiteSpace(json)) return [];
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
            foreach (var e in arr)
                if (e.TryGetProperty("Name", out var n) && e.TryGetProperty("PackageFullName", out var f))
                    map[n.GetString() ?? ""] = f.GetString() ?? "";
        }
        catch (JsonException ex) { ErrorLog.Write(ex, "BuiltInApps"); return []; }
        return Known().Where(k => map.ContainsKey(k.Package)).Select(k => k with { FullName = map[k.Package] }).ToList();
    }

    /// <summary>Removes for the current user. Returns the apps that couldn't be removed.</summary>
    public static List<BuiltInApp> Remove(IEnumerable<BuiltInApp> apps)
    {
        var failed = new List<BuiltInApp>();
        foreach (var a in apps)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(a.FullName, @"^[\w.\-~]+$")) { failed.Add(a); continue; }
            PowerShell($"Remove-AppxPackage -Package '{a.FullName}' -ErrorAction Stop");
            if (!string.IsNullOrEmpty(PowerShell($"(Get-AppxPackage -Name '{a.Package}').PackageFullName"))) failed.Add(a);
        }
        return failed;
    }

    static string PowerShell(string command)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"{command}\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(120000);
            return output.Trim();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { ErrorLog.Write(ex, "PowerShell"); return ""; }
    }
}
