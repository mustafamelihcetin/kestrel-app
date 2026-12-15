using System.Diagnostics;
using Kestrel.Core.Startup;

namespace Kestrel.Core.History;

/// <summary>Puts a journaled change back. Groups are undone newest first.</summary>
public static class Undo
{
    public static void Record(ChangeRecord r, Journal j)
    {
        if (r.Undone || !r.CanUndo) return;
        // Admin-rights undo of a record anyone could have written: only what the user could do anyway.
        if (r.Untrusted && Elevation.IsAdmin && !(r.Kind == "regvalue" && (r.Data.GetValueOrDefault("key") ?? "").StartsWith("HKCU", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Loc.T("This change was recorded without admin rights; undo it with Kestrel not running as admin.",
                "Bu değişiklik yönetici izni olmadan kaydedilmiş; geri almak için Kestrel'i yönetici olmadan aç."));
        switch (r.Kind)
        {
            case "regvalue":
                RegistryUtil.Restore(r.Data);
                break;
            case "task-enabled":
                TaskSource.SetEnabled(r.Data["task"]!, bool.Parse(r.Data["old"]!));
                break;
            case "task-created":
                TaskSource.Delete(r.Data["task"]!);
                break;
            case "reg-import":
                // A .reg backup taken before keys were removed.
                using (var p = Process.Start(new ProcessStartInfo("reg.exe", $"import \"{r.Data["file"]}\"") { CreateNoWindow = true, UseShellExecute = false })!)
                {
                    p.WaitForExit();
                    if (p.ExitCode != 0) throw new InvalidOperationException(Loc.T("The registry backup could not be imported.", "Kayıt defteri yedeği geri yüklenemedi."));
                }
                break;
            default:
                throw new InvalidOperationException("Unknown change kind: " + r.Kind);
        }
        j.MarkUndone(r);
    }

    public static void Group(string group, Journal j)
    {
        foreach (var r in j.Records.Where(r => r.Group == group && !r.Undone && r.CanUndo).Reverse().ToList())
            Record(r, j);
    }
}
