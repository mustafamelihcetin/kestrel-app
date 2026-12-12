using System.Text.Json;

namespace Kestrel.Core.Startup;

/// <summary>Remembers what started with Windows last time, so Kestrel can say what is new.</summary>
public static class Watch
{
    public sealed record Seen(string Id, string Name, DateTime FirstSeen);

    public static string SnapshotPath { get; set; } = AppData.File("snapshot.json");

    /// <summary>Entries that appeared since the previous scan. Empty on the very first scan.</summary>
    public static List<Seen> LastNew { get; private set; } = [];

    public static List<Seen> Record(IEnumerable<AutostartEntry> entries)
    {
        var old = Load();
        var now = DateTime.Now;
        var next = new List<Seen>();
        var fresh = new List<Seen>();
        foreach (var e in entries)
        {
            if (old.TryGetValue(e.Id, out var s)) next.Add(s);
            else
            {
                var seen = new Seen(e.Id, e.Name, now);
                next.Add(seen);
                if (old.Count > 0) fresh.Add(seen);
            }
        }
        File.WriteAllText(SnapshotPath, JsonSerializer.Serialize(next));
        LastNew = fresh;
        return fresh;
    }

    /// <summary>Everything first seen in the last <paramref name="days"/> days (after the first scan).</summary>
    public static List<Seen> RecentlyAdded(int days)
    {
        var all = Load().Values.ToList();
        if (all.Count == 0) return [];
        var first = all.Min(s => s.FirstSeen);
        return all.Where(s => s.FirstSeen > first.AddMinutes(1) && s.FirstSeen > DateTime.Now.AddDays(-days))
                  .OrderByDescending(s => s.FirstSeen).ToList();
    }

    static Dictionary<string, Seen> Load()
    {
        try
        {
            if (!File.Exists(SnapshotPath)) return [];
            return (JsonSerializer.Deserialize<List<Seen>>(File.ReadAllText(SnapshotPath)) ?? [])
                .GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        }
        catch (JsonException) { return []; }
    }
}
