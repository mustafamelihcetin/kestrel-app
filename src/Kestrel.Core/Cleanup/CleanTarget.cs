namespace Kestrel.Core.Cleanup;

public enum CleanCategory { Windows, Browsers, Apps, Developer }

/// <summary>A declarative cleaner (in the spirit of BleachBit's CleanerML): where to look, what to
/// match, how old a file must be. Kestrel only ever deletes files inside these folders.</summary>
public sealed class CleanTarget
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public CleanCategory Category { get; init; }
    /// <summary>Folders to clean. Patterns with * in a folder segment are expanded (browser profiles).</summary>
    public required Func<IEnumerable<string>> Roots { get; init; }
    public string FilePattern { get; init; } = "*";
    public bool Recursive { get; init; } = true;
    /// <summary>Skip files changed more recently than this; in-use temp files are usually new.</summary>
    public int MinAgeHours { get; init; }
    public bool NeedsAdmin { get; init; }
    public bool DefaultOn { get; init; }
    public bool IsRecycleBin { get; init; }
    /// <summary>From the Winapp2 community database: shown in its own group, never preselected.</summary>
    public bool Community { get; init; }
    /// <summary>A caution shown before cleaning, e.g. "close your browser first".</summary>
    public string? Caution { get; init; }
}

public sealed class TargetScan
{
    public required CleanTarget Target { get; init; }
    public long Bytes { get; set; }
    public int Files { get; set; }
    public bool Denied { get; set; }
}

public sealed record CleanResult(long FreedBytes, int Deleted, int Skipped);
