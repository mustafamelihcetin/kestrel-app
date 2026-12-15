using Kestrel.Core.Boot;
using Kestrel.Core.Startup;

namespace Kestrel.Core;

/// <summary>Scans shared by pages, so Overview and Startup don't each scan the PC.</summary>
public static class SystemState
{
    static Task<List<AutostartEntry>>? _startup;
    static Task<BootReport>? _boot;
    public static List<string> SkippedLocations { get; } = [];

    public static Task<List<AutostartEntry>> Startup(bool refresh = false)
    {
        if (refresh || _startup is null || _startup.IsFaulted)
            _startup = Task.Run(() =>
            {
                lock (SkippedLocations)
                {
                    SkippedLocations.Clear();
                    var list = Scanner.ScanAll(SkippedLocations);
                    Watch.Record(list);
                    return list;
                }
            });
        return _startup;
    }

    public static Task<BootReport> BootReport(bool refresh = false)
    {
        if (refresh || _boot is null || _boot.IsFaulted) _boot = Task.Run(() => BootHistory.Read());
        return _boot;
    }

    static Task<long>? _reclaim;

    /// <summary>What the default cleaners would free, shared so the splash can warm it up.</summary>
    public static Task<long> Reclaimable(bool refresh = false)
    {
        if (refresh || _reclaim is null || _reclaim.IsFaulted) _reclaim = Task.Run(Cleanup.CleanupScanner.QuickEstimate);
        return _reclaim;
    }

    static Task<List<Apps.InstalledApp>>? _apps;

    /// <summary>The installed programs, shared by the rail and the Apps page.</summary>
    public static Task<List<Apps.InstalledApp>> InstalledApps(bool refresh = false)
    {
        if (refresh || _apps is null || _apps.IsFaulted) _apps = Task.Run(Apps.InstalledApps.Read);
        return _apps;
    }

    /// <summary>Starts the scans at once, while the splash shows, and completes when they are done: the window then
    /// opens with its figures in place instead of making the user wait a second time.</summary>
    public static Task Warm() => Task.WhenAll(Startup(), BootReport(), Reclaimable(), InstalledApps());

    public static (long free, long size) SystemDrive()
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!);
            return (d.AvailableFreeSpace, d.TotalSize);
        }
        catch (IOException) { return (0, 0); }
    }

    /// <summary>Startup apps a user would count: on, not part of Windows, Run keys / folder / non-Microsoft tasks.</summary>
    /// <summary>A startup entry of a deleted program that the user can clean up: one rule for the overview, the rail and Startup.</summary>
    public static bool IsBroken(AutostartEntry e) =>
        e.Trust == TrustClass.Missing && e.State == EntryState.Enabled && e.Source is SourceKind.RunKey or SourceKind.StartupFolder or SourceKind.ScheduledTask;

    public static int AppsOn(IEnumerable<AutostartEntry> all) => all.Count(e =>
        e.State == EntryState.Enabled && e.Trust is not (TrustClass.Windows or TrustClass.Missing)
        && e.Source is SourceKind.RunKey or SourceKind.StartupFolder);
}
