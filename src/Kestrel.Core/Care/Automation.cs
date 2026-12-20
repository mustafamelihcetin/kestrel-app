using System.Security;
using Kestrel.Core.Cleanup;
using Kestrel.Core.History;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>Kestrel's own scheduled tasks. Visible in Task Scheduler and in Kestrel's Startup list,
/// per-user, no admin, no resident service.</summary>
public static class Automation
{
    public const string WeeklyTask = AppId.Name + " weekly care";
    public const string WatchTask = AppId.Name + " startup watch";

    public static bool IsOn(string task) => TaskSource.Exists("\\" + task);

    /// <summary>The program a Kestrel task runs, or null when the task doesn't exist.</summary>
    public static string? ExePath(string task) => TaskSource.ExecPath("\\" + task);

    public static void SetWeekly(bool on, string exe)
    {
        if (!on) { TaskSource.Delete("\\" + WeeklyTask); return; }
        var trigger = $"""
            <CalendarTrigger><StartBoundary>{DateTime.Today.AddDays(1):yyyy-MM-dd}T12:00:00</StartBoundary><Enabled>true</Enabled>
            <ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>
            """;
        Register(WeeklyTask, trigger, exe, "--maintain",
            Loc.T("Kestrel cleans temporary files once a week.", "Kestrel haftada bir geçici dosyaları temizler."), startWhenAvailable: true);
    }

    public static void SetWatch(bool on, string exe) => SetWatch(on, exe, WatchTask);

    /// <summary>The task name is a parameter only so tests can use their own and never touch the user's real task.</summary>
    internal static void SetWatch(bool on, string exe, string name)
    {
        if (!on) { TaskSource.Delete("\\" + name); return; }
        var user = SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName);
        Register(name, $"<LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT2M</Delay></LogonTrigger>", exe, "--check",
            Loc.T("Kestrel tells you when something new starts with Windows.", "Kestrel, Windows ile yeni bir şey başladığında sana söyler."), startWhenAvailable: false);
    }

    static void Register(string name, string trigger, string exe, string args, string description, bool startWhenAvailable)
    {
        var user = SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Author>Kestrel</Author><Description>{SecurityElement.Escape(description)}</Description></RegistrationInfo>
              <Triggers>{trigger}</Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings><StartWhenAvailable>{startWhenAvailable.ToString().ToLowerInvariant()}</StartWhenAvailable><DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>true</StopIfGoingOnBatteries><ExecutionTimeLimit>PT30M</ExecutionTimeLimit><Priority>7</Priority>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings></Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{args}</Arguments></Exec></Actions>
            </Task>
            """;
        TaskSource.Register(name, xml);
    }
}

/// <summary>The safe default clean-up: what the scheduled task and the one-click button run.</summary>
public static class Maintenance
{
    public static IEnumerable<CleanTarget> SafeTargets() =>
        Rules.All().Where(r => r.DefaultOn && !r.IsRecycleBin && (!r.NeedsAdmin || Elevation.IsAdmin));

    public static CleanResult Run(Journal j, string reason)
    {
        long freed = 0; int deleted = 0, skipped = 0;
        foreach (var t in SafeTargets())
        {
            try
            {
                var keep = FileGroups.List(t, int.MaxValue).Where(g => !g.Safe).SelectMany(g => g.Files).Select(f => f.FullName)
                                     .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var r = CleanupScanner.Clean(t, keep);
                freed += r.FreedBytes; deleted += r.Deleted; skipped += r.Skipped;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        j.Add(new ChangeRecord
        {
            Title = Loc.T($"{reason}: cleaned {Format.Bytes(freed)}", $"{reason}: {Format.Bytes(freed)} temizlendi"),
            Kind = "cleanup", CanUndo = false, Data = { ["bytes"] = freed.ToString() },
        });
        return new(freed, deleted, skipped);
    }
}
