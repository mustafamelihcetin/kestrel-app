namespace Kestrel.Core.Startup;

public enum Advice { Unknown, SafeToDisable, Optional, Keep }

/// <summary>A small, hand-written knowledge base of common autostart programs: what they are and
/// whether turning them off at startup costs anything. Matched by program file name.</summary>
public static class KnownEntries
{
    sealed record Note(string En, string Tr, Advice Advice);

    static readonly Dictionary<string, Note> ByFile = new(StringComparer.OrdinalIgnoreCase)
    {
        ["steam.exe"] = new("Steam client. Games still work if you open Steam yourself.", "Steam istemcisi. Steam'i kendin açınca oyunlar yine çalışır.", Advice.SafeToDisable),
        ["steamwebhelper.exe"] = new("Part of Steam.", "Steam'in parçası.", Advice.SafeToDisable),
        ["epicgameslauncher.exe"] = new("Epic Games launcher.", "Epic Games başlatıcısı.", Advice.SafeToDisable),
        ["eadesktop.exe"] = new("EA app.", "EA uygulaması.", Advice.SafeToDisable),
        ["battle.net.exe"] = new("Battle.net launcher.", "Battle.net başlatıcısı.", Advice.SafeToDisable),
        ["discord.exe"] = new("Discord. Starts minimised so messages arrive; open it yourself if you prefer.", "Discord. Mesajlar gelsin diye küçültülmüş açılır; istersen kendin aç.", Advice.SafeToDisable),
        ["update.exe"] = new("Squirrel updater, usually Discord, Teams or Slack starting.", "Squirrel güncelleyicisi; genelde Discord, Teams ya da Slack'i başlatır.", Advice.Optional),
        ["spotify.exe"] = new("Spotify.", "Spotify.", Advice.SafeToDisable),
        ["ms-teams.exe"] = new("Microsoft Teams.", "Microsoft Teams.", Advice.Optional),
        ["teams.exe"] = new("Microsoft Teams (classic).", "Microsoft Teams (klasik).", Advice.Optional),
        ["onedrive.exe"] = new("OneDrive sync. Turning it off stops file syncing until you open it.", "OneDrive eşitleme. Kapatırsan sen açana kadar dosyalar eşitlenmez.", Advice.Optional),
        ["msedge.exe"] = new("Microsoft Edge startup boost: preloads Edge in the background.", "Microsoft Edge başlangıç hızlandırması: Edge'i arka planda önceden yükler.", Advice.SafeToDisable),
        ["chrome.exe"] = new("Google Chrome background apps.", "Google Chrome arka plan uygulamaları.", Advice.SafeToDisable),
        ["googledrivefs.exe"] = new("Google Drive for desktop.", "Masaüstü için Google Drive.", Advice.Optional),
        ["dropbox.exe"] = new("Dropbox sync.", "Dropbox eşitleme.", Advice.Optional),
        ["adobe desktop service.exe"] = new("Adobe Creative Cloud background service.", "Adobe Creative Cloud arka plan servisi.", Advice.SafeToDisable),
        ["creative cloud.exe"] = new("Adobe Creative Cloud.", "Adobe Creative Cloud.", Advice.SafeToDisable),
        ["acrotray.exe"] = new("Adobe Acrobat tray helper.", "Adobe Acrobat tepsi yardımcısı.", Advice.SafeToDisable),
        ["jusched.exe"] = new("Java update checker.", "Java güncelleme denetleyicisi.", Advice.SafeToDisable),
        ["itunehelper.exe"] = new("iTunes device helper.", "iTunes cihaz yardımcısı.", Advice.SafeToDisable),
        ["securityhealthsystray.exe"] = new("Windows Security tray icon. Protection keeps running without it.", "Windows Güvenliği tepsi simgesi. Koruma onsuz da çalışır.", Advice.Keep),
        ["rtkauduservice64.exe"] = new("Realtek audio service. Keep it if audio jacks or effects matter.", "Realtek ses servisi. Ses girişleri ya da efektler önemliyse açık kalsın.", Advice.Keep),
        ["nvcontainer.exe"] = new("NVIDIA container (driver features, overlay).", "NVIDIA konteyneri (sürücü özellikleri, katman).", Advice.Keep),
        ["nvidia app.exe"] = new("NVIDIA app. Driver keeps working without it.", "NVIDIA uygulaması. Sürücü onsuz da çalışır.", Advice.SafeToDisable),
        ["amdrsserv.exe"] = new("AMD Software.", "AMD Software.", Advice.Optional),
        ["igfxem.exe"] = new("Intel graphics helper.", "Intel grafik yardımcısı.", Advice.Optional),
        ["logioptionsplus_agent.exe"] = new("Logitech Options+. Needed for custom mouse buttons.", "Logitech Options+. Özel fare tuşları için gerekli.", Advice.Keep),
        ["lghub.exe"] = new("Logitech G HUB.", "Logitech G HUB.", Advice.Optional),
        ["icue.exe"] = new("Corsair iCUE (lighting, fans).", "Corsair iCUE (aydınlatma, fanlar).", Advice.Optional),
        ["razer synapse service.exe"] = new("Razer Synapse.", "Razer Synapse.", Advice.Optional),
        ["armourycrate.service.exe"] = new("ASUS Armoury Crate.", "ASUS Armoury Crate.", Advice.Optional),
        ["ccleaner64.exe"] = new("CCleaner monitoring.", "CCleaner izleme.", Advice.SafeToDisable),
        ["zoom.exe"] = new("Zoom.", "Zoom.", Advice.SafeToDisable),
        ["skype.exe"] = new("Skype.", "Skype.", Advice.SafeToDisable),
        ["whatsapp.exe"] = new("WhatsApp.", "WhatsApp.", Advice.SafeToDisable),
        ["telegram.exe"] = new("Telegram.", "Telegram.", Advice.SafeToDisable),
        ["obs64.exe"] = new("OBS Studio.", "OBS Studio.", Advice.SafeToDisable),
        ["ctfmon.exe"] = new("Windows text input (keyboard layouts, IME).", "Windows metin girişi (klavye düzenleri, IME).", Advice.Keep),
        ["explorer.exe"] = new("Windows shell.", "Windows kabuğu.", Advice.Keep),
        ["msmpeng.exe"] = new("Microsoft Defender antivirus.", "Microsoft Defender antivirüs.", Advice.Keep),
        ["docker desktop.exe"] = new("Docker Desktop. Starts the Docker engine; heavy at boot.", "Docker Desktop. Docker motorunu başlatır; açılışta ağırdır.", Advice.SafeToDisable),
        ["code.exe"] = new("Visual Studio Code.", "Visual Studio Code.", Advice.SafeToDisable),
        ["everything.exe"] = new("Everything file search index.", "Everything dosya arama dizini.", Advice.Optional),
        ["powertoys.exe"] = new("Microsoft PowerToys.", "Microsoft PowerToys.", Advice.Optional),
        ["msiafterburner.exe"] = new("MSI Afterburner (GPU tuning). Needed if you rely on a custom fan curve.", "MSI Afterburner (GPU ayarı). Özel fan eğrisi kullanıyorsan gerekli.", Advice.Optional),
    };

    public static Advice AdviceFor(AutostartEntry e) => Lookup(e)?.Advice ?? DefaultAdvice(e);

    public static void Annotate(AutostartEntry e)
    {
        var n = Lookup(e);
        if (n is not null) e.Note = Loc.IsTurkish ? n.Tr : n.En;
        e.Advice = n?.Advice ?? DefaultAdvice(e);
    }

    static Note? Lookup(AutostartEntry e)
    {
        var f = e.ImagePath is null ? null : Path.GetFileName(e.ImagePath);
        return f is not null && ByFile.TryGetValue(f, out var n) ? n : null;
    }

    /// <summary>Without a note: Windows' own entries are kept, missing files are safe to turn off.</summary>
    internal static Advice DefaultAdvice(AutostartEntry e) => e.Trust switch
    {
        TrustClass.Windows => Advice.Keep,
        TrustClass.Missing => Advice.SafeToDisable,
        _ => e.Source is SourceKind.Driver or SourceKind.Winlogon ? Advice.Keep : Advice.Unknown,
    };
}
