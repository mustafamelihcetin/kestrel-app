using System.Management;

namespace Kestrel.Core.Checks;

/// <summary>A physical disk as Windows' own storage service sees it, with its wear and temperature when readable.</summary>
public sealed record DiskInfo(string Name, string Kind, long Size, string Health, int? Wear, int? Temperature, int? TemperatureMax,
                              long? PowerOnHours, long? UncorrectedErrors)
{
    /// <summary>The plain verdict: worst signal wins.</summary>
    /// <summary>Change since the oldest reading kept (up to ~90 days), set by DiskHistory.</summary>
    public int? WearRise { get; init; }
    public long? NewErrors { get; init; }
    public int? Days { get; init; }

    public HealthItem Verdict()
    {
        var title = $"{Name} · {Kind} · {Format.Bytes(Size)}";
        var facts = new List<string>();
        if (Wear is int w) facts.Add(Loc.T($"{w}% worn", $"%{w} yıpranmış"));
        if (Temperature is int t and > 0) facts.Add($"{t} °C");
        if (PowerOnHours is long h and > 0) facts.Add(Loc.T($"{h / 24:N0} days powered on", $"{h / 24:N0} gün çalışmış"));
        var tail = facts.Count > 0 ? " · " + string.Join(" · ", facts) : "";

        if (Health == "Unhealthy")
            return new(title, HealthState.Bad, Loc.T("Windows reports this disk as failing. Back up your files now and plan to replace it.",
                                                     "Windows bu diskin bozulmakta olduğunu bildiriyor. Dosyalarını hemen yedekle ve diski değiştirmeyi planla.") + tail);
        if (UncorrectedErrors is > 0)
            return new(title, HealthState.Bad, Loc.T($"The disk couldn't read some data ({UncorrectedErrors} errors). Back up your files soon.",
                                                     $"Disk bazı verileri okuyamadı ({UncorrectedErrors} hata). Dosyalarını yakında yedekle.") + tail);
        if (NewErrors is > 0 && Days is int nd)
            return new(title, HealthState.Warn, Loc.T($"{NewErrors} new read errors in the last {nd} days. Back up your files.",
                                                      $"Son {nd} günde {NewErrors} yeni okuma hatası. Dosyalarını yedekle.") + tail);
        if (Health == "Warning" || Wear is >= 90)
            return new(title, HealthState.Warn, Loc.T("Getting near the end of its life. Keep a backup of anything important.",
                                                      "Ömrünün sonuna yaklaşıyor. Önemli dosyalarının yedeğini tut.") + tail);
        int hot = Kind == "HDD" ? 55 : 70;
        if (Temperature is int temp && temp >= hot)
            return new(title, HealthState.Warn, Loc.T("Running hot. Check the PC's airflow and fans.", "Fazla ısınıyor. Bilgisayarın hava akışını ve fanlarını kontrol et.") + tail);
        if (WearRise is >= 10 && Days is int wd and <= 90)
            return new(title, HealthState.Info, Loc.T($"Wearing fast: {WearRise}% in {wd} days.", $"Hızlı yıpranıyor: {wd} günde %{WearRise}.") + tail);
        if (Wear is >= 70)
            return new(title, HealthState.Info, Loc.T("Healthy, but well used. A backup is a good idea.", "Sağlıklı ama epey kullanılmış. Yedek almak iyi olur.") + tail);
        if (Health == "Unknown")
            return new(title, HealthState.Unknown, Loc.T("Windows doesn't report health for this disk.", "Windows bu diskin sağlığını bildirmiyor.") + tail);
        return new(title, HealthState.Good, Loc.T("Healthy.", "Sağlıklı.") + tail);
    }
}

public static class DiskHealth
{
    const string Ns = @"root\Microsoft\Windows\Storage";

    public static List<DiskInfo> Read()
    {
        var list = new List<DiskInfo>();
        try
        {
            using var s = new ManagementObjectSearcher(Ns, "SELECT * FROM MSFT_PhysicalDisk");
            foreach (ManagementObject d in s.Get())
            {
                string kind = Convert.ToUInt16(d["MediaType"] ?? 0) switch { 3 => "HDD", 4 => "SSD", _ => Loc.T("Disk", "Disk") };
                if (Convert.ToUInt16(d["BusType"] ?? 0) == 17) kind = "NVMe SSD";
                if (Convert.ToUInt16(d["BusType"] ?? 0) == 7) kind = "USB";
                string health = Convert.ToUInt16(d["HealthStatus"] ?? 5) switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" };
                int? wear = null, temp = null, tmax = null; long? hours = null, errs = null;
                // Reliability counters need admin; without them the verdict rests on Windows' own health flag.
                try
                {
                    foreach (ManagementObject r in d.GetRelated("MSFT_StorageReliabilityCounter"))
                    {
                        wear = Num(r["Wear"]); temp = Num(r["Temperature"]); tmax = Num(r["TemperatureMax"]);
                        hours = Long(r["PowerOnHours"]); errs = Long(r["ReadErrorsUncorrected"]);
                    }
                }
                catch (ManagementException) { }
                list.Add(new DiskInfo(d["FriendlyName"]?.ToString()?.Trim() ?? "Disk", kind, Convert.ToInt64(d["Size"] ?? 0L), health, wear, temp, tmax, hours, errs));
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            ErrorLog.Write(ex, "DiskHealth");
        }
        return list;
    }

    static int? Num(object? o) => o is null ? null : Convert.ToInt32(o);
    static long? Long(object? o) => o is null ? null : Convert.ToInt64(o);
}

/// <summary>One line per disk per day in disk-history.csv, so a slow change becomes visible. Kept to 90 days.</summary>
public static class DiskHistory
{
    static string FilePath => AppData.File("disk-history.csv");

    public static List<DiskInfo> Track(List<DiskInfo> now, DateTime? today = null, string? file = null)
    {
        var day = (today ?? DateTime.Today).Date;
        var path = file ?? FilePath;
        var rows = new List<string[]>();
        try { if (File.Exists(path)) rows = File.ReadAllLines(path).Select(l => l.Split('\t')).Where(r => r.Length == 4).ToList(); } catch (IOException) { }
        rows = rows.Where(r => DateTime.TryParse(r[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) && (day - d).TotalDays <= 90).ToList();
        var stamp = day.ToString("yyyy-MM-dd");
        var result = new List<DiskInfo>();
        foreach (var d in now)
        {
            var first = rows.FirstOrDefault(r => r[1] == d.Name);
            if (!rows.Any(r => r[0] == stamp && r[1] == d.Name)) rows.Add([stamp, d.Name, d.Wear?.ToString() ?? "", d.UncorrectedErrors?.ToString() ?? ""]);
            if (first is null) { result.Add(d); continue; }
            int days = (int)(day - DateTime.Parse(first[0], System.Globalization.CultureInfo.InvariantCulture)).TotalDays;
            result.Add(d with
            {
                Days = days,
                WearRise = d.Wear is int w && int.TryParse(first[2], out var w0) ? w - w0 : null,
                NewErrors = d.UncorrectedErrors is long e && long.TryParse(first[3], out var e0) ? e - e0 : null,
            });
        }
        try { File.WriteAllLines(path, rows.Select(r => string.Join('\t', r))); } catch (IOException) { }
        return result;
    }
}
