namespace Kestrel.Core.Startup;

public enum SourceKind { RunKey, StartupFolder, ScheduledTask, Service, Driver, Winlogon, ImageHijack, AppInit, OfficeAddin, Wmi, ActiveSetup, PolicyRun, Expert }

/// <summary>Who made the program, as far as Kestrel can tell from the file alone.</summary>
public enum TrustClass { Windows, Microsoft, Signed, Unsigned, Missing }

public enum EntryState { Enabled, Disabled, Delayed }

public sealed class AutostartEntry
{
    /// <summary>Stable across scans: source + location + name. Used by the journal and the watch.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required SourceKind Source { get; init; }
    /// <summary>Human-readable place it lives, e.g. HKCU\...\Run or \Microsoft\Office\.</summary>
    public required string Location { get; init; }
    public string Command { get; init; } = "";
    public string? ImagePath { get; init; }
    public bool MachineWide { get; init; }
    public EntryState State { get; set; }
    public string Publisher { get; set; } = "";
    public TrustClass Trust { get; set; }
    public string Description { get; set; } = "";
    /// <summary>Plain-language note from the knowledge base, if Kestrel knows this program.</summary>
    public string Note { get; set; } = "";
    public Advice Advice { get; set; }
    /// <summary>Boot cost Windows attributed to this program, if any (ms).</summary>
    public double? ImpactMs { get; set; }
    /// <summary>What Kestrel can do with it. Drivers and Winlogon are shown, not changed.</summary>
    public bool CanToggle { get; init; } = true;
    public bool CanDelay { get; init; }
    public bool NeedsAdmin { get; init; }
    /// <summary>Source-specific data the actions need (key paths, value names, task path).</summary>
    public Dictionary<string, string> Data { get; init; } = [];
}
