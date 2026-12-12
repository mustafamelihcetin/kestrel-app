using System.Security;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>"Open as admin without asking" — the same idea as CCleaner's "skip UAC": a task that
/// runs Kestrel with the highest privileges, created once with one UAC prompt. Offered only when
/// Kestrel lives in Program Files: if the exe were in a folder the user can write to, any program
/// could swap it and get admin rights without a prompt.</summary>
public static class AdminTask
{
    public const string Name = "Kestrel (admin, no prompt)";

    public static bool IsOn => TaskSource.Exists("\\" + Name);

    public static bool IsSafeLocation(string? exe)
    {
        if (string.IsNullOrEmpty(exe)) return false;
        var full = Path.GetFullPath(exe);
        // A Store copy lives under Program Files\WindowsApps but is not ours to point a task at: the path changes with every update.
        if (full.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return false;
        return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
            .Select(Environment.GetFolderPath)
            .Any(pf => pf.Length > 3 && full.StartsWith(pf.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Needs admin. Registers the task for the current user.</summary>
    public static void Enable(string exe)
    {
        if (!Elevation.IsAdmin) throw new UnauthorizedAccessException("Needs admin");
        var user = SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Author>Kestrel</Author><Description>{SecurityElement.Escape(Loc.T("Opens Kestrel as administrator without a UAC prompt. Turn off in Kestrel › Care.", "Kestrel'i UAC sormadan yönetici olarak açar. Kestrel › Bakım'dan kapatılabilir."))}</Description></RegistrationInfo>
              <Triggers />
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings><AllowStartOnDemand>true</AllowStartOnDemand><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>$(Arg0)</Arguments></Exec></Actions>
            </Task>
            """;
        TaskSource.Register(Name, xml);
    }

    public static void Disable() => TaskSource.Delete("\\" + Name);

    /// <summary>Starts Kestrel elevated through the task. False if it isn't set up or the
    /// task points at a different exe (moved or replaced Kestrel: fall back to the UAC prompt).</summary>
    public static bool TryRun(string args)
    {
        try
        {
            var exe = TaskSource.ExecPath("\\" + Name);
            if (exe is null || !string.Equals(exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) || !IsSafeLocation(exe)) return false;
            return TaskSource.Run("\\" + Name, args);
        }
        catch (Exception ex) { ErrorLog.Write(ex, "AdminTask.Run"); return false; }
    }
}
