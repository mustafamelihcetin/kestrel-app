using System.Management;

namespace Kestrel.Core.Checks;

/// <summary>Laptop battery wear: full-charge capacity against what it was designed for. Null on a desktop.</summary>
public static class Battery
{
    public const string ReportAction = "kestrel:battery-report";

    public static HealthItem? Read()
    {
        try
        {
            // No battery (a desktop): stop here quietly. The WMI battery classes don't even exist then, which used to fill the error log.
            using (var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Battery"))
                if (s.Get().Count == 0) return null;
            long? design = First(@"SELECT DesignedCapacity FROM BatteryStaticData", "DesignedCapacity");
            long? full = First(@"SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "FullChargedCapacity");
            long? cycles = First(@"SELECT CycleCount FROM BatteryCycleCount", "CycleCount");
            if (design is not > 0 || full is not > 0) return null;
            var item = Judge(design.Value, full.Value, cycles);
            return Trend(History()) is { } t ? item with { Detail = item.Detail + " " + t } : item;
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            ErrorLog.Write(ex, "Battery");
            return null;
        }
    }

    internal static HealthItem Judge(long design, long full, long? cycles)
    {
        var name = Loc.T("Battery", "Pil");
        int left = (int)Math.Clamp(full * 100 / design, 0, 100);
        var tail = cycles is > 0 ? Loc.T($" · {cycles} charge cycles", $" · {cycles} şarj döngüsü") : "";
        var action = Loc.T("Open battery report", "Pil raporunu aç");
        if (left < 60)
            return new(name, HealthState.Warn, Loc.T($"Holds {left}% of its original charge. Worth replacing if it runs out too soon.",
                                                     $"Orijinal şarjının %{left}'ini tutuyor. Çabuk bitiyorsa değiştirmeye değer.") + tail, action, ReportAction);
        if (left < 80)
            return new(name, HealthState.Info, Loc.T($"Holds {left}% of its original charge — normal wear for a used battery.",
                                                     $"Orijinal şarjının %{left}'ini tutuyor — kullanılmış bir pil için normal yıpranma.") + tail, action, ReportAction);
        return new(name, HealthState.Good, Loc.T($"Holds {left}% of its original charge.", $"Orijinal şarjının %{left}'ini tutuyor.") + tail, action, ReportAction);
    }

    public sealed record Point(DateTime Date, long Design, long Full, bool Changed);

    /// <summary>Weekly capacity readings Windows keeps (powercfg battery report), oldest first. Empty without a battery.</summary>
    public static List<Point> History()
    {
        var file = Path.Combine(Path.GetTempPath(), $"kestrel-battery-{Guid.NewGuid():N}.xml");
        try
        {
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powercfg", $"/batteryreport /xml /output \"{file}\"") { CreateNoWindow = true, UseShellExecute = false }))
                p?.WaitForExit(20000);
            if (!File.Exists(file)) return [];
            var x = System.Xml.Linq.XDocument.Load(file);
            return x.Descendants().Where(e => e.Name.LocalName == "HistoryEntry")
                .Select(e => new Point(
                    DateTime.TryParse((string?)e.Attribute("LocalEndDate"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : DateTime.MinValue,
                    (long?)e.Attribute("DesignCapacity") ?? 0, (long?)e.Attribute("FullChargeCapacity") ?? 0, (string?)e.Attribute("BatteryChanged") == "1"))
                .Where(pt => pt.Date > DateTime.MinValue).OrderBy(pt => pt.Date).ToList();
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { return []; }
        finally { try { File.Delete(file); } catch (IOException) { } }
    }

    /// <summary>How the battery's full charge moved over the last year, since it was last replaced: "lost 6% in 5 months".
    /// Null with fewer than two readings a month apart.</summary>
    public static string? Trend(IReadOnlyList<Point> history)
    {
        int start = history.Count - 1;
        while (start > 0 && !history[start].Changed) start--; // a new battery starts the curve again
        var pts = history.Skip(start).Where(p => p.Design > 0 && p.Full > 0 && p.Date >= DateTime.Now.AddYears(-1)).ToList();
        if (pts.Count < 2) return null;
        var (a, b) = (pts[0], pts[^1]);
        var months = (int)Math.Round((b.Date - a.Date).TotalDays / 30.4);
        if (months < 1) return null;
        double lost = (a.Full - b.Full) * 100.0 / a.Design;
        if (Math.Abs(lost) < 1) return Loc.T($"Steady over the last {months} months.", $"Son {months} ayda değişmedi.");
        return lost > 0 ? Loc.T($"Lost {lost:0}% of its charge in the last {months} months.", $"Son {months} ayda şarjının %{lost:0}'ini kaybetti.")
                        : Loc.T($"Holds a little more than {months} months ago (readings vary).", $"{months} ay öncesinden biraz fazla tutuyor (ölçümler oynayabilir).");
    }

    static long? First(string query, string prop)
    {
        using var s = new ManagementObjectSearcher(@"root\WMI", query);
        foreach (ManagementObject o in s.Get()) if (o[prop] is { } v) return Convert.ToInt64(v);
        return null;
    }

    /// <summary>Windows' own detailed report (powercfg), written to temp and opened in the browser.</summary>
    public static string? MakeReport()
    {
        var file = Path.Combine(Path.GetTempPath(), "kestrel-battery-report.html");
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powercfg", $"/batteryreport /output \"{file}\"")
            { CreateNoWindow = true, UseShellExecute = false });
        p?.WaitForExit(20000);
        return File.Exists(file) ? file : null;
    }
}
