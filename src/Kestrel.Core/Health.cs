namespace Kestrel.Core;

public enum Severity { Good, Note, Warn, Bad }

public sealed record HealthFactor(string Key, string Title, string Detail, Severity Severity, int Penalty, string? Page = null);

public sealed class HealthInput
{
    public double? LastBootMs { get; init; }
    public long SystemDriveFree { get; init; }
    public long SystemDriveSize { get; init; }
    public int StartupAppsOn { get; init; }
    public int Leftovers { get; init; }
    public int Suspicious { get; init; }
    public int UnexpectedShutdowns30d { get; init; }
    public long Reclaimable { get; init; }
    public Memory.MemoryPressure MemoryPressure { get; init; }
}

/// <summary>A 0–100 score from facts Kestrel can measure. Each deduction is shown with its reason,
/// so the number is never a mystery.</summary>
public static class Health
{
    public static (int score, List<HealthFactor> factors) Score(HealthInput i)
    {
        var f = new List<HealthFactor>();

        if (i.LastBootMs is { } boot)
        {
            var s = boot / 1000;
            var (sev, pen) = s switch { < 30 => (Severity.Good, 0), < 60 => (Severity.Note, 5), < 120 => (Severity.Warn, 12), _ => (Severity.Bad, 20) };
            f.Add(new("boot", Loc.T($"Boot takes {Format.Seconds(boot)}", $"Açılış {Format.Seconds(boot)} sürüyor"),
                sev == Severity.Good ? Loc.T("Quick.", "Hızlı.") : Loc.T("Turning off startup apps you don't need helps most.", "Gereksiz başlangıç uygulamalarını kapatmak en çok fayda eder."),
                sev, pen, "boot"));
        }

        if (i.SystemDriveSize > 0)
        {
            double free = (double)i.SystemDriveFree / i.SystemDriveSize;
            var (sev, pen) = free switch { > 0.2 => (Severity.Good, 0), > 0.1 => (Severity.Note, 6), > 0.05 => (Severity.Warn, 15), _ => (Severity.Bad, 25) };
            f.Add(new("disk", Loc.T($"{Format.Bytes(i.SystemDriveFree)} free on the system drive ({free:P0})", $"Sistem sürücüsünde {Format.Bytes(i.SystemDriveFree)} boş (%{free * 100:0})"),
                sev == Severity.Good ? Loc.T("Plenty of room.", "Yer bol.") : Loc.T("Windows slows down and updates fail when the drive is nearly full.", "Sürücü dolmaya yakınken Windows yavaşlar ve güncellemeler başarısız olur."),
                sev, pen, "cleanup"));
        }

        {
            var (sev, pen) = i.StartupAppsOn switch { <= 8 => (Severity.Good, 0), <= 15 => (Severity.Note, 4), <= 25 => (Severity.Warn, 8), _ => (Severity.Bad, 12) };
            f.Add(new("startup", Loc.T($"{i.StartupAppsOn} apps start with Windows", $"{i.StartupAppsOn} uygulama Windows ile başlıyor"),
                sev == Severity.Good ? Loc.T("A lean start.", "Sade bir başlangıç.") : Loc.T("Each one costs boot time and memory.", "Her biri açılış süresi ve bellek harcar."),
                sev, pen, "startup"));
        }

        if (i.Leftovers > 0)
            f.Add(new("leftovers", Loc.T($"{i.Leftovers} startup entries point to missing files", $"{i.Leftovers} başlangıç kaydı olmayan dosyaları gösteriyor"),
                Loc.T("Leftovers from removed programs. Harmless, but clutter.", "Silinmiş programlardan kalanlar. Zararsız ama kalabalık."), Severity.Note, Math.Min(6, i.Leftovers * 2), "startup"));

        if (i.Suspicious > 0)
            f.Add(new("suspicious", Loc.T($"{i.Suspicious} system hooks changed from the default", $"{i.Suspicious} sistem kancası varsayılandan farklı"),
                Loc.T("Winlogon or image-hijack entries. Worth a look.", "Windows'un oturum açılışına ya da başka programlara karışan kayıtlar. Göz atmaya değer."), Severity.Warn, 10, "startup"));

        if (i.UnexpectedShutdowns30d > 0)
        {
            var (sev, pen) = i.UnexpectedShutdowns30d switch { <= 2 => (Severity.Note, 5), <= 6 => (Severity.Warn, 12), _ => (Severity.Bad, 20) };
            f.Add(new("crashes", Loc.T($"{i.UnexpectedShutdowns30d} unexpected shutdowns in 30 days", $"30 günde {i.UnexpectedShutdowns30d} beklenmedik kapanma"),
                Loc.T("Crashes, freezes or power loss. Lupa, our free crash reader, can tell you why.", "Çökme, donma ya da elektrik kesintisi. Nedenini ücretsiz kardeş uygulamamız Lupa söyleyebilir."), sev, pen));
        }

        if (i.Reclaimable > 1L << 30)
            f.Add(new("reclaim", Loc.T($"{Format.Bytes(i.Reclaimable)} can be cleaned up", $"{Format.Bytes(i.Reclaimable)} temizlenebilir"),
                Loc.T("Temporary files and caches.", "Geçici dosyalar ve önbellekler."), Severity.Note, i.Reclaimable > 10L << 30 ? 6 : 3, "cleanup"));

        if (i.MemoryPressure != Memory.MemoryPressure.Relaxed)
        {
            bool tight = i.MemoryPressure == Memory.MemoryPressure.Tight;
            f.Add(new("memory", tight ? Loc.T("Memory is tight", "Bellek sıkışık") : Loc.T("Memory is busy", "Bellek yoğun"),
                Loc.T("See which programs use the most and close one you don't need.", "En çok kullanan programları gör, gerekmeyeni kapat."),
                tight ? Severity.Warn : Severity.Note, tight ? 10 : 3, "memory"));
        }

        int score = Math.Clamp(100 - f.Sum(x => x.Penalty), 0, 100);
        return (score, f.OrderByDescending(x => x.Penalty).ToList());
    }

    public static string Verdict(int score) => score switch
    {
        >= 90 => Loc.T("In great shape", "Çok iyi durumda"),
        >= 75 => Loc.T("In good shape", "İyi durumda"),
        >= 55 => Loc.T("Could use some care", "Biraz bakım iyi gelir"),
        _ => Loc.T("Needs attention", "İlgi istiyor"),
    };
}
