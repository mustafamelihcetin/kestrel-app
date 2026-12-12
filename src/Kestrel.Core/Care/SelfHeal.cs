using System.Security;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>If Kestrel was moved or reinstalled, its own scheduled tasks would point to the old exe.
/// On start, re-register them with the current path.</summary>
public static class SelfHeal
{
    public static void Run()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null || exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase)) return;
            foreach (var (task, set) in new (string, Action<bool, string>)[] { (Automation.WeeklyTask, Automation.SetWeekly), (Automation.WatchTask, Automation.SetWatch) })
            {
                var current = Automation.ExePath(task);
                if (current is not null && !string.Equals(current, exe, StringComparison.OrdinalIgnoreCase)) set(true, exe);
            }
        }
        catch (Exception ex) { ErrorLog.Write(ex, "SelfHeal"); }
    }
}
