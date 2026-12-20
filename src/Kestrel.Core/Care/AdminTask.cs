using System.Security;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>"Open as admin without asking" — the same idea as CCleaner's "skip UAC": a task that
/// runs Kestrel with the highest privileges, created once with one UAC prompt. Offered only when
/// Kestrel lives in Program Files: if the exe were in a folder the user can write to, any program
/// could swap it and get admin rights without a prompt.</summary>
public static class AdminTask
{
    public const string Name = AppId.Name + " (admin, no prompt)";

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
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{Marker} $(Arg0)</Arguments></Exec></Actions>
            </Task>
            """;
        TaskSource.Register(Name, xml);
    }

    public static void Disable() => TaskSource.Delete("\\" + Name);

    /// <summary>Put in front of whatever the caller passes. Any program on the PC can start this task with its own
    /// arguments, so a run that carries this marker may only open a page: see <see cref="FromTask"/>.</summary>
    public const string Marker = "--via-admin-task";

    /// <summary>Registered before the marker existed: re-register (needs admin).</summary>
    public static bool IsOutdated => IsOn && TaskSource.ExecArgs("\\" + Name) is { } a && !a.StartsWith(Marker, StringComparison.Ordinal);

    static readonly System.Text.RegularExpressions.Regex PageKey = new("^[a-z][a-z-]{0,23}$");

    public static bool IsPageKey(string key) => PageKey.IsMatch(key);

    /// <summary>What a run started through the task may do: open Kestrel on a page. Everything else is dropped.</summary>
    public static string[] FromTask(string[] args)
    {
        if (args.Length == 0 || args[0] != Marker) return args;
        int i = Array.IndexOf(args, "--page");
        return i > 0 && i + 1 < args.Length && PageKey.IsMatch(args[i + 1]) ? ["--page", args[i + 1]] : [];
    }

    static string OffFile => AppData.File("admintask-off.txt");

    /// <summary>The user switched it off in Care: installs and updates must not switch it back on.</summary>
    public static bool UserTurnedOff
    {
        get => File.Exists(OffFile);
        set { try { if (value) File.WriteAllText(OffFile, DateTime.Now.ToString("O")); else File.Delete(OffFile); } catch (IOException) { } }
    }

    /// <summary>Run by the all-users installer (already elevated): refreshes the no-prompt task if the user has it on.
    /// Never switches it on by itself: skipping Windows' question is the user's own choice, made in Settings.</summary>
    public static bool EnableFromInstaller(string? exe)
    {
        if (exe is null || !IsOn || UserTurnedOff || !IsSafeLocation(exe) || !Elevation.IsAdmin) return false;
        Enable(exe);
        return true;
    }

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
