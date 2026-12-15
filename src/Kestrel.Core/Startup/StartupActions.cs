using Kestrel.Core.History;
using Microsoft.Win32;

namespace Kestrel.Core.Startup;

/// <summary>Disable, enable and delay entries. Every change is journaled before it is made, so a
/// crash in the middle never leaves an un-undoable state.</summary>
public static class StartupActions
{
    public const int DefaultDelaySeconds = 60;

    public static void Disable(AutostartEntry e, Journal j)
    {
        var group = Guid.NewGuid().ToString("N");
        switch (e.Source)
        {
            case SourceKind.RunKey or SourceKind.StartupFolder:
                SetApproved(e, enabled: false, j, group, Loc.T($"Disabled {e.Name} at startup", $"{e.Name} başlangıçta kapatıldı"));
                break;
            case SourceKind.ScheduledTask:
                SetTask(e, false, j, group, Loc.T($"Disabled task {e.Name}", $"{e.Name} görevi kapatıldı"));
                break;
            case SourceKind.Service:
                SetValue(e, e.Location, "Start", 3, RegistryValueKind.DWord, j, group,
                    Loc.T($"Set service {e.Name} to manual start", $"{e.Name} hizmeti artık kendiliğinden başlamayacak"));
                break;
            case SourceKind.OfficeAddin:
                SetValue(e, e.Data["key"], "LoadBehavior", 2, RegistryValueKind.DWord, j, group,
                    Loc.T($"Office add-in {e.Name} won't load at start", $"{e.Name} Office eklentisi açılışta yüklenmeyecek"));
                break;
            case SourceKind.ImageHijack:
                Capture(e, e.Data["key"], "Debugger", j, group, Loc.T($"Removed the hijack of {e.Name}", $"{e.Name} üzerindeki yönlendirme kaldırıldı"));
                using (var k = RegistryUtil.Open(e.Data["key"], write: true)) k?.DeleteValue("Debugger", false);
                break;
            default:
                throw new InvalidOperationException(Loc.T("This entry is shown for information only.", "Bu öğe yalnızca bilgi için gösteriliyor, değiştirilemez."));
        }
        e.State = EntryState.Disabled;
    }

    public static void Enable(AutostartEntry e, Journal j)
    {
        var group = Guid.NewGuid().ToString("N");
        var title = Loc.T($"Enabled {e.Name} at startup", $"{e.Name} başlangıçta açıldı");
        switch (e.Source)
        {
            case SourceKind.RunKey or SourceKind.StartupFolder:
                // Delayed earlier: undo that delay (removes its task, puts the flag back) so it can't start twice.
                var delay = j.Records.LastOrDefault(r => !r.Undone && r.Kind == "task-created" && r.Data.GetValueOrDefault("target") == e.Id);
                if (delay?.Group is { } dg) { Undo.Group(dg, j); e.State = EntryState.Enabled; return; }
                SetApproved(e, enabled: true, j, group, title);
                break;
            case SourceKind.ScheduledTask when e.State == EntryState.Delayed:
                // A Kestrel delay task: undoing the delay brings the original entry back.
                var rec = j.Records.LastOrDefault(r => !r.Undone && r.Kind == "task-created" && r.Data.GetValueOrDefault("task") == e.Data["task"]);
                if (rec?.Group is { } g) { Undo.Group(g, j); e.State = EntryState.Enabled; return; }
                SetTask(e, true, j, group, title);
                break;
            case SourceKind.ScheduledTask:
                SetTask(e, true, j, group, title);
                break;
            case SourceKind.Service when e.State == EntryState.Delayed:
                SetValue(e, e.Location, "DelayedAutostart", 0, RegistryValueKind.DWord, j, group, title);
                break;
            case SourceKind.OfficeAddin:
                SetValue(e, e.Data["key"], "LoadBehavior", 3, RegistryValueKind.DWord, j, group, title);
                break;
            case SourceKind.Service:
                SetValue(e, e.Location, "Start", 2, RegistryValueKind.DWord, j, group, title);
                break;
            default:
                throw new InvalidOperationException(Loc.T("This entry is shown for information only.", "Bu öğe yalnızca bilgi için gösteriliyor, değiştirilemez."));
        }
        e.State = EntryState.Enabled;
    }

    /// <summary>Starts it later instead of at once: services become "Automatic (delayed)", Run and
    /// startup-folder entries move to a Kestrel logon task with a delay.</summary>
    public static void Delay(AutostartEntry e, Journal j, int seconds = DefaultDelaySeconds)
    {
        var group = Guid.NewGuid().ToString("N");
        var title = Loc.T($"Delayed {e.Name} by {seconds} s", $"{e.Name} {seconds} sn ertelendi");
        switch (e.Source)
        {
            case SourceKind.Service:
                SetValue(e, e.Location, "DelayedAutostart", 1, RegistryValueKind.DWord, j, group, title);
                break;
            case SourceKind.RunKey or SourceKind.StartupFolder when e.Trust == TrustClass.Missing:
                throw new InvalidOperationException(Loc.T("Its program file is gone; turn it off instead.", "Program dosyası silinmiş; ertelemek yerine kapat."));
            case SourceKind.RunKey or SourceKind.StartupFolder:
                // Check the flag can be written before creating the task: otherwise the program would start twice.
                using (var test = RegistryUtil.Open(e.Data["approvedKey"], write: true)) { }
                var (exe, args) = SplitCommand(e);
                var taskPath = TaskSource.CreateDelayed(e.Name, exe, args, seconds);
                ChangeRecord created;
                // If History can't record the new task, take the task away again: never a delayed copy nobody can undo.
                try { created = j.Add(new ChangeRecord { Title = title, Kind = "task-created", Group = group, Data = { ["target"] = e.Id, ["task"] = taskPath } }); }
                catch { try { TaskSource.Delete(taskPath); } catch { } throw; }
                try { SetApproved(e, enabled: false, j, group, title); }
                catch { try { TaskSource.Delete(taskPath); } catch { } j.Remove(created); throw; } // else it would start twice
                break;
            default:
                throw new InvalidOperationException(Loc.T("This entry cannot be delayed.", "Bu kayıt ertelenemez."));
        }
        e.State = EntryState.Delayed;
    }

    /// <summary>Deletes a Run entry whose program is gone (and its StartupApproved flag). Undoable.</summary>
    public static void RemoveLeftover(AutostartEntry e, Journal j)
    {
        if (e.Source != SourceKind.RunKey || e.Trust != TrustClass.Missing)
            throw new InvalidOperationException(Loc.T("Only leftovers can be removed.", "Yalnızca silinmiş programların kayıtları kaldırılabilir."));
        var group = Guid.NewGuid().ToString("N");
        var title = Loc.T($"Removed leftover {e.Name}", $"{e.Name} kaydı temizlendi");
        Capture(e, e.Data["key"], e.Data["value"], j, group, title);
        Capture(e, e.Data["approvedKey"], e.Data["value"], j, group, title);
        using (var k = RegistryUtil.Open(e.Data["key"], write: true)) k?.DeleteValue(e.Data["value"], false);
        using (var a = RegistryUtil.Open(e.Data["approvedKey"], write: true)) a?.DeleteValue(e.Data["value"], false);
    }

    static (string exe, string args) SplitCommand(AutostartEntry e)
    {
        var exe = e.ImagePath ?? e.Command;
        var cmd = Environment.ExpandEnvironmentVariables(e.Command).Trim();
        string args = "";
        if (cmd.StartsWith('"')) { int end = cmd.IndexOf('"', 1); args = end > 0 ? cmd[(end + 1)..].Trim() : ""; }
        else if (cmd.StartsWith(exe, StringComparison.OrdinalIgnoreCase)) args = cmd[exe.Length..].Trim();
        else
        {
            // "rundll32.exe foo.dll,Run" or "app -min" where the resolved path differs from what was typed:
            // keep everything after the program name, or the delayed copy would start without its arguments.
            int x = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            int sp = x >= 0 ? x + 4 : cmd.IndexOf(' ');
            if (sp > 0 && sp < cmd.Length) args = cmd[sp..].Trim();
        }
        return (exe, args);
    }

    static void SetApproved(AutostartEntry e, bool enabled, Journal j, string group, string title)
    {
        var key = e.Data["approvedKey"]; var name = e.Data["value"];
        Capture(e, key, name, j, group, title);
        RegistryUtil.Set(key, name, enabled ? StartupApproved.Enabled() : StartupApproved.Disabled(DateTime.UtcNow), RegistryValueKind.Binary);
    }

    static void SetValue(AutostartEntry e, string key, string name, int value, RegistryValueKind kind, Journal j, string group, string title)
    {
        Capture(e, key, name, j, group, title);
        RegistryUtil.Set(key, name, value, kind);
    }

    static void Capture(AutostartEntry e, string key, string name, Journal j, string group, string title)
    {
        var d = RegistryUtil.Capture(key, name);
        d["target"] = e.Id;
        // Write access is checked before journaling, so a refused change leaves no phantom record.
        using (var test = RegistryUtil.Open(key, write: true)) { }
        j.Add(new ChangeRecord { Title = title, Kind = "regvalue", Group = group, Data = d });
    }

    static void SetTask(AutostartEntry e, bool enabled, Journal j, string group, string title)
    {
        var path = e.Data["task"];
        bool old = TaskSource.GetEnabled(path);
        var rec = j.Add(new ChangeRecord { Title = title, Kind = "task-enabled", Group = group, Data = { ["target"] = e.Id, ["task"] = path, ["old"] = old.ToString() } });
        try { TaskSource.SetEnabled(path, enabled); }
        catch { j.Remove(rec); throw; } // refused: no History line for a change that didn't happen
    }
}
