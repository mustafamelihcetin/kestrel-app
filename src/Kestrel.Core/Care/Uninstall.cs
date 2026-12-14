using System.Threading;
using Kestrel.Core.History;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>Run by the uninstaller: Kestrel leaves the PC as it would be without it. Programs it
/// delayed go back to starting normally (their logon tasks would otherwise point at nothing
/// Kestrel manages), and its own scheduled tasks are removed. Other changes stay — the user chose them.</summary>
public static class Uninstall
{
    public static void Run()
    {
        var j = Journal.Shared;
        foreach (var r in j.Records.Where(r => r.Kind == "task-created" && !r.Undone && r.Group is not null).ToList())
        {
            try { Undo.Group(r.Group!, j); } catch (Exception ex) { ErrorLog.Write(ex, "Uninstall undo"); }
        }
        foreach (var t in new[] { Automation.WeeklyTask, Automation.WatchTask, AdminTask.Name })
            TaskSource.Delete("\\" + t);
        try { DesktopCardSetting.Set(false, ""); } catch (Exception ex) { ErrorLog.Write(ex, "Uninstall card"); }
        try { if (EventWaitHandle.TryOpenExisting(DesktopCardSetting.CloseEventName, out var ev)) { ev.Set(); ev.Dispose(); } } catch (UnauthorizedAccessException) { }
    }
}
