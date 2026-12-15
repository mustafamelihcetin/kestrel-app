using Kestrel.Core.History;
using Microsoft.Win32;

namespace Kestrel.Core.Tweaks;

public enum TweakCategory { Privacy, AI, Edge, Explorer, Performance, Gaming, Updates }

/// <summary>Recommended: safe for nearly everyone. Optional: taste. Advanced: know why you want it.</summary>
public enum Risk { Recommended, Optional, Advanced }

public sealed record RegValue(string Key, string Name, RegistryValueKind Kind, object Value);

/// <summary>A setting as a set of registry values. Like privacy.sexy's apply/revert pairs, but the
/// revert is exact: Kestrel restores whatever was there before, including "nothing".</summary>
public sealed class Tweak
{
    public required string Id { get; init; }
    public required TweakCategory Category { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public Risk Risk { get; init; } = Risk.Optional;
    public bool NeedsAdmin { get; init; }
    public bool RestartExplorer { get; init; }
    public bool SignOut { get; init; }
    /// <summary>A machine-wide boot setting: only a restart applies it (signing out is not enough).</summary>
    public bool Restart { get; init; }
    public required RegValue[] Values { get; init; }

    public bool IsApplied()
    {
        foreach (var v in Values)
        {
            using var k = RegistryUtil.Open(v.Key);
            var cur = k?.GetValue(v.Name);
            if (cur is null || !Same(cur, v.Value)) return false;
        }
        return true;
    }

    static bool Same(object a, object b) =>
        a is int ai && b is int bi ? ai == bi : string.Equals(Convert.ToString(a), Convert.ToString(b), StringComparison.OrdinalIgnoreCase);

    public string Target => "tweak|" + Id;

    public void Apply(Journal j)
    {
        var group = Guid.NewGuid().ToString("N");
        // Snapshot first: the access check below may create missing keys, and undo must remove them.
        var before = Values.Select(v => RegistryUtil.Capture(v.Key, v.Name)).ToList();
        // Check write access to every key before changing any, so a refusal leaves nothing half-done.
        try { foreach (var v in Values) using (RegistryUtil.Open(v.Key, write: true)) { } }
        catch { foreach (var d in before.Where(d => d["keyExisted"] == "False")) RegistryUtil.DeleteKeyIfEmpty(d["key"]!); throw; }
        for (int i = 0; i < Values.Length; i++)
        {
            var v = Values[i];
            var d = before[i];
            d["target"] = Target;
            j.Add(new ChangeRecord { Title = Loc.T($"Turned on: {Name}", $"Açıldı: {Name}"), Kind = "regvalue", Group = group, Data = d });
            RegistryUtil.Set(v.Key, v.Name, v.Value, v.Kind);
        }
    }

    /// <summary>Turns it off when Kestrel didn't turn it on: removes the values so Windows uses its
    /// own default. Journaled, so it can be undone like anything else.</summary>
    public void ResetToDefault(Journal j)
    {
        var group = Guid.NewGuid().ToString("N");
        foreach (var v in Values) using (RegistryUtil.Open(v.Key, write: true)) { }
        foreach (var v in Values)
        {
            var d = RegistryUtil.Capture(v.Key, v.Name);
            d["target"] = Target + "|reset";
            j.Add(new ChangeRecord { Title = Loc.T($"Back to Windows default: {Name}", $"Windows varsayılanına döndü: {Name}"), Kind = "regvalue", Group = group, Data = d });
            using var k = RegistryUtil.Open(v.Key, write: true);
            k?.DeleteValue(v.Name, false);
        }
    }

    /// <summary>The group of the change that applied this tweak, if Kestrel made it.</summary>
    public string? AppliedGroup(Journal j) => j.LatestFor(Target)?.Group;

    /// <summary>Kestrel turned it on, nobody turned it off in Kestrel, yet it is off: Windows put it back (usually an update).</summary>
    public bool WasTurnedBack(Journal j)
    {
        var on = j.LatestFor(Target);
        if (on is null || IsApplied()) return false;
        var reset = j.LatestFor(Target + "|reset");
        return reset is null || reset.Time < on.Time;
    }
}
