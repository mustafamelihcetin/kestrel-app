using System.Security;

namespace Kestrel.Core.Startup;

/// <summary>Scheduled tasks that start at boot or logon, through the Task Scheduler COM API.</summary>
public static class TaskSource
{
    const int TriggerBoot = 8, TriggerLogon = 9, ActionExec = 0, ActionCom = 5;
    public const string DelayPrefix = AppId.Name + " delayed - ";

    static dynamic Connect()
    {
        var t = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Task Scheduler unavailable");
        dynamic svc = Activator.CreateInstance(t)!;
        svc.Connect();
        return svc;
    }

    public static IEnumerable<AutostartEntry> Scan()
    {
        var list = new List<AutostartEntry>();
        dynamic svc = Connect();
        Walk(svc.GetFolder("\\"), list);
        return list;
    }

    static void Walk(dynamic folder, List<AutostartEntry> list)
    {
        dynamic tasks;
        int count;
        try { tasks = folder.GetTasks(1); count = tasks.Count; } catch { return; } // 1 = include hidden
        // Index access, one task at a time: a task deleted while we read must not end the scan.
        for (int i = 1; i <= count; i++)
        {
            try
            {
                dynamic task = tasks[i];
                dynamic def = task.Definition;
                string? when = null;
                foreach (dynamic trig in def.Triggers)
                {
                    int type = trig.Type;
                    if (type == TriggerLogon) { when = "logon"; break; }
                    if (type == TriggerBoot) when = "boot";
                }
                if (when is null) continue;
                string cmd = "", exe = "";
                string? comDll = null;
                foreach (dynamic act in def.Actions)
                {
                    int at = act.Type;
                    if (at == ActionCom) { string clsid = act.ClassId; comDll = ComServer(clsid); cmd = $"COM {clsid}"; break; }
                    if (at != ActionExec) continue;
                    exe = act.Path ?? "";
                    cmd = (exe + " " + (act.Arguments ?? "")).Trim();
                    break;
                }
                string path = task.Path, name = task.Name;
                bool isDelay = name.StartsWith(DelayPrefix, StringComparison.Ordinal);
                list.Add(new AutostartEntry
                {
                    Id = $"task|{path}",
                    Name = isDelay ? name[DelayPrefix.Length..] : name,
                    Source = SourceKind.ScheduledTask,
                    Location = Path.GetDirectoryName(path)?.Replace('/', '\\') ?? "\\",
                    Command = cmd,
                    ImagePath = comDll ?? (string.IsNullOrEmpty(exe) ? null : CommandLine.ExtractPath(exe.Contains(' ') && !exe.StartsWith('"') ? $"\"{exe}\"" : exe)),
                    MachineWide = when == "boot",
                    State = !(bool)task.Enabled ? EntryState.Disabled : isDelay ? EntryState.Delayed : EntryState.Enabled,
                    NeedsAdmin = !path.StartsWith("\\" + DelayPrefix, StringComparison.Ordinal),
                    Description = (string?)def.RegistrationInfo.Description is { } d ? Indirect.Load(d) ?? "" : "",
                    Data = { ["task"] = path, ["trigger"] = when },
                });
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException
                                       or FileNotFoundException or DirectoryNotFoundException or IndexOutOfRangeException or ArgumentException) { }
        }
        dynamic folders;
        try { folders = folder.GetFolders(0); } catch { return; }
        foreach (dynamic sub in folders)
        {
            try { Walk(sub, list); } catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or FileNotFoundException) { }
        }
    }

    /// <summary>The DLL behind a COM handler task, from HKCR\CLSID\{id}\InprocServer32.</summary>
    internal static string? ComServer(string clsid)
    {
        using var k = RegistryUtil.Open($@"HKCR\CLSID\{clsid}\InprocServer32");
        var v = k?.GetValue("")?.ToString();
        return string.IsNullOrEmpty(v) ? null : CommandLine.ExtractPath(v);
    }

    public static bool GetEnabled(string taskPath)
    {
        dynamic svc = Connect();
        return (bool)svc.GetFolder("\\").GetTask(taskPath).Enabled;
    }

    public static void SetEnabled(string taskPath, bool enabled)
    {
        dynamic svc = Connect();
        try { svc.GetFolder("\\").GetTask(taskPath).Enabled = enabled; }
        catch (UnauthorizedAccessException) { throw; }
        catch (System.Runtime.InteropServices.COMException ex) when ((uint)ex.HResult == 0x80070005) { throw new UnauthorizedAccessException(ex.Message, ex); }
    }

    /// <summary>Creates a per-user logon task that runs the command after a delay. Returns its path.</summary>
    public static string CreateDelayed(string name, string exe, string args, int seconds)
    {
        var taskName = DelayPrefix + Sanitize(name);
        var user = SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Author>Kestrel</Author><Description>{SecurityElement.Escape(Loc.T($"Starts {name} {seconds} s after you sign in. Created by Kestrel.", $"{name} programını oturum açtıktan {seconds} sn sonra başlatır. Kestrel oluşturdu."))}</Description></RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT{seconds}S</Delay></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(args)}</Arguments></Exec></Actions>
            </Task>
            """;
        dynamic svc = Connect();
        svc.GetFolder("\\").RegisterTask(taskName, xml, 6, null, null, 3); // create or update, interactive token
        return "\\" + taskName;
    }

    /// <summary>Registers (or replaces) a per-user task in the root folder from its XML.</summary>
    public static void Register(string name, string xml)
    {
        dynamic svc = Connect();
        svc.GetFolder("\\").RegisterTask(name, xml, 6, null, null, 3);
    }

    /// <summary>Runs a task on demand with one argument (its $(Arg0)).</summary>
    public static bool Run(string taskPath, string arg)
    {
        dynamic svc = Connect();
        dynamic task = svc.GetFolder("\\").GetTask(taskPath);
        task.Run(arg);
        return true;
    }

    public static void Delete(string taskPath)
    {
        dynamic svc = Connect();
        try { svc.GetFolder("\\").DeleteTask(taskPath.TrimStart('\\'), 0); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or FileNotFoundException or DirectoryNotFoundException) { /* already gone */ }
    }

    public static string? ExecPath(string taskPath)
    {
        try
        {
            dynamic svc = Connect();
            foreach (dynamic a in svc.GetFolder("\\").GetTask(taskPath).Definition.Actions)
                if ((int)a.Type == ActionExec) return (string)a.Path;
        }
        catch { }
        return null;
    }

    /// <summary>The arguments of a task's program action, or null.</summary>
    public static string? ExecArgs(string taskPath)
    {
        try
        {
            dynamic svc = Connect();
            foreach (dynamic a in svc.GetFolder("\\").GetTask(taskPath).Definition.Actions)
                if ((int)a.Type == ActionExec) return (string?)a.Arguments ?? "";
        }
        catch { }
        return null;
    }

    public static bool Exists(string taskPath)
    {
        try { dynamic svc = Connect(); svc.GetFolder("\\").GetTask(taskPath); return true; }
        catch { return false; }
    }

    internal static string Sanitize(string s) =>
        new(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '\\' ? '_' : c).ToArray());
}
