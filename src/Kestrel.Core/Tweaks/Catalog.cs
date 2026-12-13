using Microsoft.Win32;

namespace Kestrel.Core.Tweaks;

public static class Catalog
{
    const string CDM = @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    const string Adv = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    static RegValue D(string key, string name, int v) => new(key, name, RegistryValueKind.DWord, v);
    static RegValue S(string key, string name, string v) => new(key, name, RegistryValueKind.String, v);

    public static List<Tweak> All() =>
    [
        // Privacy
        new() { Id = "ad-id", Category = TweakCategory.Privacy, Risk = Risk.Recommended,
            Name = Loc.T("No advertising ID", "Reklam kimliği yok"),
            Description = Loc.T("Apps can't use a shared ID to show you personalised ads.", "Uygulamalar sana kişisel reklam göstermek için ortak bir kimlik kullanamaz."),
            Values = [D(@"HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0)] },
        new() { Id = "tailored", Category = TweakCategory.Privacy, Risk = Risk.Recommended,
            Name = Loc.T("No tailored experiences", "Kişiye özel deneyimler yok"),
            Description = Loc.T("Microsoft doesn't use diagnostic data to pick tips and offers for you.", "Microsoft, ipucu ve teklif seçmek için tanılama verilerini kullanmaz."),
            Values = [D(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0)] },
        new() { Id = "start-ads", Category = TweakCategory.Privacy, Risk = Risk.Recommended,
            Name = Loc.T("No suggested apps in Start", "Başlat'ta önerilen uygulama yok"),
            Description = Loc.T("Stops promoted apps appearing and installing themselves.", "Tanıtılan uygulamaların görünmesini ve kendiliğinden kurulmasını durdurur."),
            Values = [D(CDM, "SystemPaneSuggestionsEnabled", 0), D(CDM, "SubscribedContent-338388Enabled", 0), D(CDM, "SilentInstalledAppsEnabled", 0)] },
        new() { Id = "tips", Category = TweakCategory.Privacy, Risk = Risk.Recommended,
            Name = Loc.T("No tips and tricks pop-ups", "İpucu açılır pencereleri yok"),
            Description = Loc.T("Windows stops nudging you with tips and suggestions.", "Windows ipucu ve önerilerle seni dürtmeyi bırakır."),
            Values = [D(CDM, "SubscribedContent-338389Enabled", 0), D(CDM, "SoftLandingEnabled", 0)] },
        new() { Id = "settings-ads", Category = TweakCategory.Privacy, Risk = Risk.Recommended,
            Name = Loc.T("No suggestions in Settings", "Ayarlar'da öneri yok"),
            Description = Loc.T("Removes suggested content from the Settings app.", "Ayarlar uygulamasındaki önerilen içeriği kaldırır."),
            Values = [D(CDM, "SubscribedContent-338393Enabled", 0), D(CDM, "SubscribedContent-353694Enabled", 0), D(CDM, "SubscribedContent-353696Enabled", 0)] },
        new() { Id = "lock-ads", Category = TweakCategory.Privacy, Risk = Risk.Optional,
            Name = Loc.T("No fun facts on the lock screen", "Kilit ekranında ilginç bilgiler yok"),
            Description = Loc.T("Lock screen shows just your picture, without tips and ads.", "Kilit ekranı ipucu ve reklam olmadan yalnız resmini gösterir."),
            Values = [D(CDM, "RotatingLockScreenOverlayEnabled", 0), D(CDM, "SubscribedContent-338387Enabled", 0)] },
        new() { Id = "web-search", Category = TweakCategory.Privacy, Risk = Risk.Optional, RestartExplorer = true,
            Name = Loc.T("Search only this PC", "Yalnız bu bilgisayarda ara"),
            Description = Loc.T("Start menu search stops sending what you type to Bing.", "Başlat menüsü araması yazdıklarını Bing'e göndermez."),
            Values = [D(@"HKCU\Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1)] },
        new() { Id = "activity", Category = TweakCategory.Privacy, Risk = Risk.Optional, NeedsAdmin = true,
            Name = Loc.T("No activity history", "Etkinlik geçmişi yok"),
            Description = Loc.T("Windows doesn't keep a timeline of the apps and files you used.", "Windows kullandığın uygulama ve dosyaların zaman çizelgesini tutmaz."),
            Values = [D(@"HKLM\Software\Policies\Microsoft\Windows\System", "PublishUserActivities", 0), D(@"HKLM\Software\Policies\Microsoft\Windows\System", "UploadUserActivities", 0)] },
        new() { Id = "telemetry", Category = TweakCategory.Privacy, Risk = Risk.Advanced, NeedsAdmin = true,
            Name = Loc.T("Send only required diagnostic data", "Yalnız gerekli tanılama verisini gönder"),
            Description = Loc.T("Locks diagnostic data to the minimum Windows needs for updates. Some Insider and feedback features stop.", "Tanılama verisini Windows'un güncelleme için gereken en aza kilitler. Bazı Insider ve geri bildirim özellikleri durur."),
            Values = [D(@"HKLM\Software\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1)] },

        // Explorer
        new() { Id = "extensions", Category = TweakCategory.Explorer, Risk = Risk.Recommended, RestartExplorer = true,
            Name = Loc.T("Show file extensions", "Dosya uzantılarını göster"),
            Description = Loc.T("See “invoice.pdf.exe” for what it is.", "“fatura.pdf.exe” dosyasını olduğu gibi gör."),
            Values = [D(Adv, "HideFileExt", 0)] },
        new() { Id = "hidden", Category = TweakCategory.Explorer, Risk = Risk.Optional, RestartExplorer = true,
            Name = Loc.T("Show hidden files", "Gizli dosyaları göster"),
            Description = Loc.T("Hidden folders such as AppData appear in Explorer.", "AppData gibi gizli klasörler Explorer'da görünür."),
            Values = [D(Adv, "Hidden", 1)] },
        new() { Id = "this-pc", Category = TweakCategory.Explorer, Risk = Risk.Optional,
            Name = Loc.T("Open Explorer to This PC", "Explorer'ı Bu Bilgisayar'da aç"),
            Description = Loc.T("Starts on your drives instead of Home.", "Giriş yerine sürücülerinle başlar."),
            Values = [D(Adv, "LaunchTo", 1)] },
        new() { Id = "classic-menu", Category = TweakCategory.Explorer, Risk = Risk.Optional, RestartExplorer = true,
            Name = Loc.T("Full right-click menu (Windows 11)", "Tam sağ tık menüsü (Windows 11)"),
            Description = Loc.T("Right-click shows every option at once, without “Show more options”.", "Sağ tık, “Daha fazla seçenek göster” olmadan tüm seçenekleri gösterir."),
            Values = [S(@"HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "")] },

        // Performance
        new() { Id = "startup-delay", Category = TweakCategory.Performance, Risk = Risk.Optional,
            Name = Loc.T("No startup app delay", "Başlangıç uygulaması gecikmesi yok"),
            Description = Loc.T("Windows waits a few seconds before starting startup apps; this removes the wait. Best with few startup apps.", "Windows başlangıç uygulamalarını başlatmadan önce birkaç saniye bekler; bu beklemeyi kaldırır. Az başlangıç uygulamasıyla en iyisi."),
            Values = [D(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0)] },
        new() { Id = "menu-delay", Category = TweakCategory.Performance, Risk = Risk.Optional, SignOut = true,
            Name = Loc.T("Snappier menus", "Daha çevik menüler"),
            Description = Loc.T("Submenus open after 100 ms instead of 400 ms.", "Alt menüler 400 ms yerine 100 ms sonra açılır."),
            Values = [S(@"HKCU\Control Panel\Desktop", "MenuShowDelay", "100")] },
        new() { Id = "bg-apps", Category = TweakCategory.Performance, Risk = Risk.Advanced,
            Name = Loc.T("Stop Store apps running in the background", "Mağaza uygulamalarını arka planda durdur"),
            Description = Loc.T("Saves battery and memory. Store apps like Mail stop notifying you while closed.", "Pil ve bellek tasarrufu. Posta gibi Mağaza uygulamaları kapalıyken bildirim göndermez."),
            Values = [D(@"HKCU\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1)] },

        new() { Id = "hibernate-off", Category = TweakCategory.Performance, Risk = Risk.Optional, SignOut = true, NeedsAdmin = true,
            Name = Loc.T("No hibernation", "Hazırda bekletme yok"),
            Description = Loc.T($"Frees the hibernation file{HiberSize()}. The PC can still sleep; it just can't hibernate, and Fast Startup goes too.",
                                $"Hazırda bekletme dosyasını siler{HiberSize()}. Bilgisayar yine uyku moduna geçer; yalnız hazırda bekletme ve Hızlı Başlangıç kalkar."),
            Values = [D(@"HKLM\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 0)] },
        new() { Id = "fast-startup-off", Category = TweakCategory.Performance, Risk = Risk.Optional, SignOut = true, NeedsAdmin = true,
            Name = Loc.T("No Fast Startup", "Hızlı Başlangıç yok"),
            Description = Loc.T("Shut down really shuts down. Helps with updates that won't finish, dual boot and some drivers; starting up takes a few seconds longer.",
                                "Kapat gerçekten kapatır. Bitmeyen güncellemelere, çift işletim sistemine ve bazı sürücülere iyi gelir; açılış birkaç saniye uzar."),
            Values = [D(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0)] },

        // Gaming
        new() { Id = "game-dvr", Category = TweakCategory.Gaming, Risk = Risk.Recommended,
            Name = Loc.T("No background game recording", "Arka planda oyun kaydı yok"),
            Description = Loc.T("Turns off Xbox Game Bar's always-on capture, which costs frames.", "Kare hızına mal olan Xbox Game Bar sürekli kaydını kapatır."),
            Values = [D(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 0), D(@"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0)] },
        new() { Id = "mouse-accel", Category = TweakCategory.Gaming, Risk = Risk.Optional, SignOut = true,
            Name = Loc.T("Turn off mouse acceleration", "Fare ivmesini kapat"),
            Description = Loc.T("The pointer moves the same distance however fast you move the mouse.", "İmleç, fareyi ne kadar hızlı oynatırsan oynat aynı mesafeyi gider."),
            Values = [S(@"HKCU\Control Panel\Mouse", "MouseSpeed", "0"), S(@"HKCU\Control Panel\Mouse", "MouseThreshold1", "0"), S(@"HKCU\Control Panel\Mouse", "MouseThreshold2", "0")] },
        new() { Id = "hags", Category = TweakCategory.Gaming, Risk = Risk.Advanced, NeedsAdmin = true, SignOut = true,
            Name = Loc.T("Hardware-accelerated GPU scheduling", "Donanım hızlandırmalı GPU zamanlaması"),
            Description = Loc.T("Lets the graphics card manage its own memory. Can lower latency; needs a restart and a recent GPU.", "Ekran kartının kendi belleğini yönetmesini sağlar. Gecikmeyi azaltabilir; yeniden başlatma ve yeni bir GPU gerekir."),
            Values = [D(@"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2)] },

        // Updates
        new() { Id = "no-auto-reboot", Category = TweakCategory.Updates, Risk = Risk.Recommended, NeedsAdmin = true,
            Name = Loc.T("No restarts while you're signed in", "Oturum açıkken yeniden başlatma yok"),
            Description = Loc.T("Windows Update won't restart the PC on its own while you're using it.", "Windows Update, sen kullanırken bilgisayarı kendiliğinden yeniden başlatmaz."),
            Values = [D(@"HKLM\Software\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1)] },
        new() { Id = "do-p2p", Category = TweakCategory.Updates, Risk = Risk.Optional, NeedsAdmin = true,
            Name = Loc.T("Don't share updates over the internet", "Güncellemeleri internette paylaşma"),
            Description = Loc.T("Your PC stops uploading update pieces to strangers.", "Bilgisayarın güncelleme parçalarını yabancılara yüklemeyi bırakır."),
            Values = [D(@"HKLM\Software\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0)] },
    ];

    // " (12 GB)" when the hibernation file is there, so the switch says what it gains.
    static string HiberSize()
    {
        try
        {
            var f = new FileInfo(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "hiberfil.sys"));
            return f.Exists && f.Length > 0 ? $" ({Format.Bytes(f.Length)})" : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }
}
