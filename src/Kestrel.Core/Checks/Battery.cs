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
            long? design = First(@"SELECT DesignedCapacity FROM BatteryStaticData", "DesignedCapacity");
            long? full = First(@"SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "FullChargedCapacity");
            long? cycles = First(@"SELECT CycleCount FROM BatteryCycleCount", "CycleCount");
            if (design is not > 0 || full is not > 0) return null;
            return Judge(design.Value, full.Value, cycles);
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
