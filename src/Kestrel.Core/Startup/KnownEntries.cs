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
        ["riotclientservices.exe"] = new("Riot Client. Games still launch if you open it yourself.", "Riot Client. Kendin açtığında oyunlar yine çalışır.", Advice.SafeToDisable),
        ["vgtray.exe"] = new("Riot Vanguard tray icon. Turning it off requires a restart before playing Vanguard games.", "Riot Vanguard tepsi simgesi. Kapatırsan Vanguard oyunlarından önce yeniden başlatman gerekir.", Advice.Optional),
        ["goggalaxy.exe"] = new("GOG Galaxy game launcher.", "GOG Galaxy oyun başlatıcısı.", Advice.SafeToDisable),
        ["ubisoftconnect.exe"] = new("Ubisoft Connect launcher.", "Ubisoft Connect başlatıcısı.", Advice.SafeToDisable),
        ["steelseriesgg.exe"] = new("SteelSeries GG (headset audio, mouse settings, clips).", "SteelSeries GG (kulaklık sesi, fare ayarları, klipler).", Advice.Optional),
        ["slack.exe"] = new("Slack. Starts in the background so messages arrive; open it yourself if you prefer.", "Slack. Mesajlar gelsin diye arka planda başlar; istersen kendin aç.", Advice.SafeToDisable),
        ["notion.exe"] = new("Notion desktop app.", "Notion masaüstü uygulaması.", Advice.SafeToDisable),
        ["1password.exe"] = new("1Password password manager. Needed at startup for browser extension unlock and autofill.", "1Password parola yöneticisi. Tarayıcı eklentisi kilidini açmak ve otomatik doldurma için açılışta gerekir.", Advice.Optional),
        ["bitwarden.exe"] = new("Bitwarden password manager.", "Bitwarden parola yöneticisi.", Advice.Optional),
        ["keepassxc.exe"] = new("KeePassXC password manager.", "KeePassXC parola yöneticisi.", Advice.Optional),
        ["tailscale-ipn.exe"] = new("Tailscale VPN tray app. Turning it off keeps this PC off your tailnet until you open it.", "Tailscale VPN tepsi uygulaması. Kapatırsan sen açana kadar bu bilgisayar tailnet'e bağlanmaz.", Advice.Optional),
        ["mullvad-vpn.exe"] = new("Mullvad VPN app. Turning it off stops auto-connect on login.", "Mullvad VPN uygulaması. Kapatırsan oturum açıldığında otomatik bağlanmaz.", Advice.Optional),
        ["sharex.exe"] = new("ShareX screenshot tool. Needed at startup if you rely on its hotkeys.", "ShareX ekran görüntüsü aracı. Kısayollarını kullanıyorsan açılışta gerekir.", Advice.Optional),
        ["flameshot.exe"] = new("Flameshot screenshot tool. Needed at startup for its screenshot hotkey.", "Flameshot ekran görüntüsü aracı. Ekran görüntüsü kısayolu için açılışta gerekir.", Advice.Optional),
        ["syncthing.exe"] = new("Syncthing file sync. Turning it off stops background folder syncing until you start it.", "Syncthing dosya eşitleme. Kapatırsan sen başlatana kadar klasör eşitleme durur.", Advice.Optional),
        ["jetbrains-toolbox.exe"] = new("JetBrains Toolbox updater and IDE launcher.", "JetBrains Toolbox güncelleyici ve IDE başlatıcısı.", Advice.SafeToDisable),
        ["wallpaper32.exe"] = new("Wallpaper Engine animated desktop background.", "Wallpaper Engine hareketli masaüstü arka planı.", Advice.Optional),
        ["wallpaper64.exe"] = new("Wallpaper Engine animated desktop background (64-bit).", "Wallpaper Engine hareketli masaüstü arka planı (64-bit).", Advice.Optional),
        ["eartrumpet.exe"] = new("EarTrumpet per-app volume control in the system tray.", "EarTrumpet sistem tepsisinde uygulama başına ses kontrolü.", Advice.Optional),
        ["translucenttb.exe"] = new("TranslucentTB taskbar appearance tweak.", "TranslucentTB görev çubuğu görünüm aracı.", Advice.Optional),
    };

    /// <summary>Kestrel and its sibling apps (same maker, not code-signed yet). Recognised by file name and the maker
    /// written in the file, so they read as family rather than as an unknown unsigned program.</summary>
    static readonly Dictionary<string, Note> Family = new(StringComparer.OrdinalIgnoreCase)
    {
        ["kestrel.exe"] = new("Kestrel itself: watches what starts with Windows and shows the desktop card. Fine to turn off; nothing breaks.",
                              "Kestrel'in kendisi: Windows ile başlayanları izler ve masaüstü kartını gösterir. Kapatılabilir; bir şey bozulmaz.", Advice.Optional),
        ["lupa.exe"] = new("Kestrel's sibling Lupa: catches why the PC crashed or froze. It has to start with Windows to see that, so keep it on.",
                                "Kestrel'in kardeşi Lupa: bilgisayar çöktüğünde ya da donduğunda nedenini yakalar. Bunu görebilmesi için açılışta başlamalı; açık kalsın.", Advice.Keep),
        ["dusk.exe"] = new("Kestrel's sibling Dusk: shuts down, sleeps or restarts on a timer. Turn it off if you don't use timers.",
                           "Kestrel'in kardeşi Dusk: zamanlayıcıyla kapatır, uyutur ya da yeniden başlatır. Zamanlayıcı kullanmıyorsan kapatabilirsin.", Advice.Optional),
        ["hangar.exe"] = new("Kestrel's sibling Hangar: your projects at a glance. Starting with Windows is optional.",
                             "Kestrel'in kardeşi Hangar: projelerin tek bakışta. Açılışta başlaması isteğe bağlı.", Advice.Optional),
        ["rota.exe"] = new("Kestrel's sibling Rota: keeps track of job applications and reminds you to follow up. Keep it on for reminders.",
                           "Kestrel'in kardeşi Rota: iş başvurularını takip eder, dönüş zamanını hatırlatır. Hatırlatmalar için açık kalsın.", Advice.Optional),
    };

    public static bool IsFamily(AutostartEntry e) =>
        e.ImagePath is { } p && Family.ContainsKey(Path.GetFileName(p)) && e.Publisher.Equals("Malthen", StringComparison.OrdinalIgnoreCase);

    public static Advice AdviceFor(AutostartEntry e) => Lookup(e)?.Advice ?? DefaultAdvice(e);

    public static void Annotate(AutostartEntry e)
    {
        var n = Lookup(e);
        if (n is not null) e.Note = Loc.T(n.En, n.Tr);
        e.Advice = n?.Advice ?? DefaultAdvice(e);
    }

    static Note? Lookup(AutostartEntry e)
    {
        if (IsFamily(e)) return Family[Path.GetFileName(e.ImagePath!)];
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
