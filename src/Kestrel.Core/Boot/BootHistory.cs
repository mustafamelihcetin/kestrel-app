using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;

namespace Kestrel.Core.Boot;

public enum CulpritKind { App, Driver, Service, Other }

public sealed record Culprit(string Name, string FriendlyName, CulpritKind Kind, double TotalMs, double DegradationMs);

public sealed class BootRecord
{
    public DateTime Time { get; init; }
    /// <summary>Power-on to desktop ready, as Windows measured it.</summary>
    public double TotalMs { get; init; }
    public double MainPathMs { get; init; }
    public double PostBootMs { get; init; }
    public bool Degraded { get; init; }
    /// <summary>True when measured from the System log (kernel start to sign-in), not Diagnostics-Performance.</summary>
    public bool Approximate { get; init; }
    /// <summary>Measured only up to sign-in, and long enough that someone left the PC at the sign-in screen:
    /// the figure is waiting time, not boot time, so it isn't shown or scored as one.</summary>
    public bool WaitedAtSignIn => Approximate && TotalMs > BootHistory.SignInWaitMs;
    public List<Culprit> Culprits { get; } = [];
}

public sealed class BootReport
{
    public List<BootRecord> Boots { get; init; } = [];
    /// <summary>False when the Diagnostics-Performance log could not be read (it needs admin).</summary>
    public bool Detailed { get; init; }
    public int UnexpectedShutdowns30d { get; init; }
    public BootRecord? Last => Boots.FirstOrDefault();
    /// <summary>The newest boot whose time really is boot time (not time spent at the sign-in screen).</summary>
    public BootRecord? LastMeasured => Boots.FirstOrDefault(b => !b.WaitedAtSignIn);
    public IEnumerable<BootRecord> Measured => Boots.Where(b => !b.WaitedAtSignIn);

    /// <summary>Programs Windows blamed, summed over all boots, worst first.</summary>
    public List<(string Name, string Friendly, CulpritKind Kind, int Count, double AvgMs)> Ranking() =>
        Boots.SelectMany(b => b.Culprits)
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.First().FriendlyName, g.First().Kind, g.Count(), g.Average(c => c.DegradationMs > 0 ? c.DegradationMs : c.TotalMs)))
            .OrderByDescending(x => x.Item4 * x.Item5).ToList();
}

public static class BootStats
{
    /// <summary>The typical value: unlike the mean, one boot left waiting at the sign-in screen
    /// for ten minutes doesn't drag it up.</summary>
    public static double Median(IEnumerable<double> values)
    {
        var v = values.OrderBy(x => x).ToArray();
        if (v.Length == 0) return 0;
        return v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2;
    }
}

/// <summary>Reads boot performance from Windows' own event logs.</summary>
public static class BootHistory
{
    /// <summary>Kernel start to sign-in rarely passes three minutes unless someone wasn't at the keyboard.</summary>
    public const double SignInWaitMs = 180_000;

    const string PerfLog = "Microsoft-Windows-Diagnostics-Performance/Operational";

    public static BootReport Read(int max = 30)
    {
        var detailed = new List<BootRecord>();
        try { detailed = ReadDetailed(max); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or EventLogException) { }
        var boots = Merge(detailed, ReadApproximate(max), max);
        return new BootReport { Boots = boots, Detailed = boots.Any(b => !b.Approximate), UnexpectedShutdowns30d = CountUnexpected(30) };
    }

    /// <summary>Windows writes its detailed boot timing (event 100) only for some boots; on some PCs it
    /// stops for months. Every boot is still in the System log, so list those and use the detailed
    /// figure where Windows has one for the same boot.</summary>
    internal static List<BootRecord> Merge(List<BootRecord> detailed, List<BootRecord> approx, int max)
    {
        if (approx.Count == 0) return detailed.Take(max).ToList();
        var list = new List<BootRecord>();
        foreach (var a in approx)
        {
            // Event 100's time is the end of the boot; the kernel start is minutes before at most.
            var d = detailed.FirstOrDefault(x => x.Time >= a.Time && x.Time <= a.Time.AddMinutes(15));
            list.Add(d ?? a);
        }
        return list.OrderByDescending(b => b.Time).Take(max).ToList();
    }

    static List<BootRecord> ReadDetailed(int max)
    {
        var q = new EventLogQuery(PerfLog, PathType.LogName, "*[System[(EventID>=100 and EventID<=110)]]") { ReverseDirection = true };
        using var reader = new EventLogReader(q);
        var boots = new List<BootRecord>();
        var pending = new List<Culprit>(); // degradation events come right after their boot summary
        for (var ev = reader.ReadEvent(); ev is not null && boots.Count < max; ev = reader.ReadEvent())
        {
            using (ev)
            {
                var xml = ev.ToXml();
                if (ev.Id == 100)
                {
                    var b = ParseBoot(xml, ev.TimeCreated ?? DateTime.MinValue);
                    if (b is null) continue;
                    // Reading newest first: the culprits seen before this summary belong to this boot.
                    b.Culprits.AddRange(pending);
                    pending.Clear();
                    boots.Add(b);
                }
                else if (ParseCulprit(ev.Id, xml) is { } c) pending.Add(c);
            }
        }
        return boots;
    }

    internal static BootRecord? ParseBoot(string xml, DateTime time)
    {
        var d = Data(xml);
        if (!double.TryParse(d.GetValueOrDefault("BootTime"), out var total) || total <= 0) return null;
        double.TryParse(d.GetValueOrDefault("MainPathBootTime"), out var main);
        double.TryParse(d.GetValueOrDefault("BootPostBootTime"), out var post);
        var degraded = d.GetValueOrDefault("IsDegradation") is "true" or "True" or "1";
        if (DateTime.TryParse(d.GetValueOrDefault("BootEndTime"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var end)) time = end.ToLocalTime();
        return new BootRecord { Time = time, TotalMs = total, MainPathMs = main, PostBootMs = post, Degraded = degraded };
    }

    internal static Culprit? ParseCulprit(int id, string xml)
    {
        var d = Data(xml);
        var name = d.GetValueOrDefault("Name") ?? d.GetValueOrDefault("FileName");
        if (string.IsNullOrEmpty(name)) return null;
        double.TryParse(d.GetValueOrDefault("TotalTime"), out var total);
        double.TryParse(d.GetValueOrDefault("DegradationTime"), out var deg);
        var kind = id switch { 101 => CulpritKind.App, 102 => CulpritKind.Driver, 103 => CulpritKind.Service, _ => CulpritKind.Other };
        var friendly = d.GetValueOrDefault("FriendlyName");
        return new Culprit(name, string.IsNullOrWhiteSpace(friendly) ? name : friendly, kind, total, deg);
    }

    static Dictionary<string, string> Data(string xml)
    {
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        return doc.Descendants(ns + "Data")
            .Where(e => e.Attribute("Name") is not null)
            .GroupBy(e => e.Attribute("Name")!.Value)
            .ToDictionary(g => g.Key, g => g.First().Value);
    }

    /// <summary>Without admin: kernel start (Kernel-General 12) to the first sign-in (Winlogon 7001).</summary>
    static List<BootRecord> ReadApproximate(int max)
    {
        var starts = Times("*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12]]", max);
        var logons = Times("*[System[Provider[@Name='Microsoft-Windows-Winlogon'] and EventID=7001]]", max * 4);
        var list = new List<BootRecord>();
        foreach (var s in starts)
        {
            var logon = logons.Where(l => l > s && l < s.AddMinutes(30)).DefaultIfEmpty().Min();
            if (logon == default) continue;
            list.Add(new BootRecord { Time = s, TotalMs = (logon - s).TotalMilliseconds, Approximate = true });
        }
        return list;
    }

    static List<DateTime> Times(string xpath, int max)
    {
        var list = new List<DateTime>();
        try
        {
            using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true });
            for (var ev = r.ReadEvent(); ev is not null && list.Count < max; ev = r.ReadEvent())
                using (ev) if (ev.TimeCreated is { } t) list.Add(t);
        }
        catch (EventLogException) { }
        return list;
    }

    /// <summary>Kernel-Power 41: the PC restarted without shutting down cleanly.</summary>
    static int CountUnexpected(int days)
    {
        var since = DateTime.UtcNow.AddDays(-days).ToString("o");
        return Times($"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41 and TimeCreated[@SystemTime>='{since}']]]", 500).Count;
    }
}
