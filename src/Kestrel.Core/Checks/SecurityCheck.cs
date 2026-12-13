using System.Management;
using Microsoft.Win32;

namespace Kestrel.Core.Checks;

/// <summary>Reads, never changes, the basics of Windows security. Each check is independent: one that can't be read says so.</summary>
public static class SecurityCheck
{
    public static List<HealthItem> Run() => [Antivirus(), Firewall(), Updates(), Uac(), SecureBoot(), Encryption()];

    static HealthItem Safe(string name, Func<HealthItem> f)
    {
        try { return f(); }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException or System.Security.SecurityException)
        {
            ErrorLog.Write(ex, "Security:" + name);
            return new(name, HealthState.Unknown, Loc.T("Couldn't read this on this PC.", "Bu bilgisayarda okunamadı."));
        }
    }

    // Security Center knows every antivirus, not only Defender. productState: bits 12-15 on/off, bits 4-7 up to date.
    public static HealthItem Antivirus() => Safe(Loc.T("Virus protection", "Virüs koruması"), () =>
    {
        var name = Loc.T("Virus protection", "Virüs koruması");
        using var s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
        var products = s.Get().Cast<ManagementObject>()
            .Select(o => (Name: o["displayName"]?.ToString() ?? "", State: Convert.ToUInt32(o["productState"] ?? 0u))).ToList();
        var on = products.Where(p => ((p.State >> 12) & 0xF) == 1).ToList();
        if (on.Count == 0)
            return new(name, HealthState.Bad, Loc.T("No antivirus is switched on. Turn on Microsoft Defender in Windows Security.",
                                                     "Açık bir virüs koruması yok. Windows Güvenliği'nden Microsoft Defender'ı aç."),
                       Loc.T("Open Windows Security", "Windows Güvenliği'ni aç"), "windowsdefender:");
        var p = on[0];
        bool fresh = ((p.State >> 4) & 0xF) == 0;
        return fresh
            ? new(name, HealthState.Good, Loc.T($"{p.Name} is on and up to date.", $"{p.Name} açık ve güncel."))
            : new(name, HealthState.Warn, Loc.T($"{p.Name} is on, but its virus definitions are out of date.", $"{p.Name} açık ama virüs tanımları eski."),
                  Loc.T("Open Windows Security", "Windows Güvenliği'ni aç"), "windowsdefender:");
    });

    public static HealthItem Firewall() => Safe(Loc.T("Firewall", "Güvenlik duvarı"), () =>
    {
        var name = Loc.T("Firewall", "Güvenlik duvarı");
        const string root = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
        var off = new List<string>();
        foreach (var (key, label) in new[] { ("DomainProfile", Loc.T("domain", "etki alanı")), ("StandardProfile", Loc.T("private", "özel")), ("PublicProfile", Loc.T("public", "ortak")) })
        {
            using var k = Registry.LocalMachine.OpenSubKey(root + key);
            if (k?.GetValue("EnableFirewall") is int v && v == 0) off.Add(label);
        }
        // Another firewall product can stand in for Windows Firewall.
        using var s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct");
        var other = s.Get().Cast<ManagementObject>().FirstOrDefault(o => ((Convert.ToUInt32(o["productState"] ?? 0u) >> 12) & 0xF) == 1)?["displayName"]?.ToString();
        if (off.Count == 0) return new(name, HealthState.Good, Loc.T("Windows Firewall is on for every network.", "Windows Güvenlik Duvarı her ağ için açık."));
        if (other is not null) return new(name, HealthState.Good, Loc.T($"{other} is protecting your network.", $"Ağını {other} koruyor."));
        return new(name, off.Count == 3 ? HealthState.Bad : HealthState.Warn,
            Loc.T($"Windows Firewall is off for {string.Join(", ", off)} networks.", $"Windows Güvenlik Duvarı {string.Join(", ", off)} ağlarda kapalı."),
            Loc.T("Open firewall settings", "Güvenlik duvarı ayarlarını aç"), "windowsdefender://network");
    });

    public static HealthItem Updates() => Safe("Windows Update", () =>
    {
        const string name = "Windows Update";
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
            if (k is not null)
                return new(name, HealthState.Warn, Loc.T("Updates are waiting for a restart to finish.", "Güncellemeler tamamlanmak için yeniden başlatma bekliyor."),
                           Loc.T("Open Windows Update", "Windows Update'i aç"), "ms-settings:windowsupdate");
        var last = LastUpdate();
        if (last is null) return new(name, HealthState.Unknown, Loc.T("Couldn't read the update history.", "Güncelleme geçmişi okunamadı."),
                                     Loc.T("Open Windows Update", "Windows Update'i aç"), "ms-settings:windowsupdate");
        var days = (int)(DateTime.Now - last.Value).TotalDays;
        return days > 45
            ? new(name, HealthState.Warn, Loc.T($"The last update was installed {days} days ago. Updates may be stuck or paused.",
                                                $"Son güncelleme {days} gün önce kuruldu. Güncellemeler takılmış ya da duraklatılmış olabilir."),
                  Loc.T("Open Windows Update", "Windows Update'i aç"), "ms-settings:windowsupdate")
            : new(name, HealthState.Good, Loc.T($"Up to date. Last update installed {Ago(days)}.", $"Güncel. Son güncelleme {Ago(days)} kuruldu."));
    });

    static string Ago(int days) => days switch
    {
        0 => Loc.T("today", "bugün"),
        1 => Loc.T("yesterday", "dün"),
        _ => Loc.T($"{days} days ago", $"{days} gün önce"),
    };

    static DateTime? LastUpdate()
    {
        var t = Type.GetTypeFromProgID("Microsoft.Update.Session");
        if (t is null) return null;
        dynamic session = Activator.CreateInstance(t)!;
        dynamic searcher = session.CreateUpdateSearcher();
        int count = searcher.GetTotalHistoryCount();
        if (count == 0) return null;
        dynamic history = searcher.QueryHistory(0, Math.Min(count, 50));
        DateTime? best = null;
        foreach (dynamic h in history)
        {
            // ResultCode 2 = succeeded; Operation 1 = installation.
            if ((int)h.ResultCode == 2 && (int)h.Operation == 1)
            {
                DateTime d = h.Date;
                if (best is null || d > best) best = d;
            }
        }
        return best?.ToLocalTime();
    }

    public static HealthItem Uac() => Safe(Loc.T("Permission prompts (UAC)", "İzin soruları (UAC)"), () =>
    {
        var name = Loc.T("Permission prompts (UAC)", "İzin soruları (UAC)");
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
        if (k?.GetValue("EnableLUA") is int lua && lua == 0)
            return new(name, HealthState.Bad, Loc.T("Turned off. Any program can change your PC without asking.", "Kapalı. Her program sana sormadan bilgisayarını değiştirebilir."),
                       Loc.T("Open UAC settings", "UAC ayarlarını aç"), "UserAccountControlSettings.exe");
        if (k?.GetValue("ConsentPromptBehaviorAdmin") is int c && c == 0)
            return new(name, HealthState.Warn, Loc.T("Set to never notify. Programs get admin rights without asking.", "Hiç bildirme olarak ayarlı. Programlar sormadan yönetici yetkisi alır."),
                       Loc.T("Open UAC settings", "UAC ayarlarını aç"), "UserAccountControlSettings.exe");
        return new(name, HealthState.Good, Loc.T("On. Windows asks before a program changes your PC.", "Açık. Bir program bilgisayarını değiştirmeden önce Windows sorar."));
    });

    public static HealthItem SecureBoot() => Safe(Loc.T("Secure Boot", "Güvenli Önyükleme"), () =>
    {
        var name = Loc.T("Secure Boot", "Güvenli Önyükleme");
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
        if (k?.GetValue("UEFISecureBootEnabled") is int v)
            return v == 1
                ? new(name, HealthState.Good, Loc.T("On. Only trusted software can start before Windows.", "Açık. Windows'tan önce yalnız güvenilir yazılım başlayabilir."))
                : new(name, HealthState.Info, Loc.T("Off. It can only be turned on in the PC's firmware (BIOS/UEFI) settings; some games and Windows 11 expect it.",
                                                    "Kapalı. Yalnız bilgisayarın BIOS/UEFI ayarlarından açılabilir; bazı oyunlar ve Windows 11 bunu bekler."));
        return new(name, HealthState.Info, Loc.T("Not available: this PC starts in legacy (BIOS) mode.", "Kullanılamıyor: bu bilgisayar eski (BIOS) modda başlıyor."));
    });

    // BitLocker or device encryption on the system drive. Needs admin to read; without it we say so.
    public static HealthItem Encryption() => Safe(Loc.T("Drive encryption", "Sürücü şifreleme"), () =>
    {
        var name = Loc.T("Drive encryption", "Sürücü şifreleme");
        if (!Elevation.IsAdmin)
            return new(name, HealthState.Unknown, Loc.T("Kestrel needs to run as admin to check this.", "Bunu görmek için Kestrel'in yönetici olarak çalışması gerekir."));
        var sys = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        using var s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftVolumeEncryption",
            $"SELECT ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = '{sys}'");
        var v = s.Get().Cast<ManagementObject>().FirstOrDefault();
        if (v is null) return new(name, HealthState.Info, Loc.T("This edition of Windows doesn't offer drive encryption.", "Bu Windows sürümünde sürücü şifreleme yok."));
        return Convert.ToUInt32(v["ProtectionStatus"] ?? 0u) == 1
            ? new(name, HealthState.Good, Loc.T($"Drive {sys} is encrypted. If the PC is stolen, your files stay private.", $"{sys} sürücüsü şifreli. Bilgisayar çalınsa bile dosyaların gizli kalır."))
            : new(name, HealthState.Info, Loc.T($"Drive {sys} isn't encrypted. Worth turning on for laptops; keep the recovery key somewhere safe.",
                                                $"{sys} sürücüsü şifreli değil. Dizüstü bilgisayarlarda açmaya değer; kurtarma anahtarını güvenli bir yerde sakla."),
                  Loc.T("Open BitLocker", "BitLocker'ı aç"), "control /name Microsoft.BitLockerDriveEncryption");
    });
}
