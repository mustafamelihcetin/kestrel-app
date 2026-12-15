using System.Diagnostics;
using Kestrel.Core.Startup;

namespace Kestrel.Core.History;

/// <summary>Puts a journaled change back. Groups are undone newest first.</summary>
public static class Undo
{
    public static void Record(ChangeRecord r, Journal j)
    {
        if (r.Undone || !r.CanUndo) return;
        if (!Allowed(r)) throw Refused();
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
            case "powercfg":
                Care.UsbPower.Set(int.Parse(r.Data["ac"]!), int.Parse(r.Data["dc"]!));
                break;
            case "reg-import":
                // A .reg backup taken before keys were removed.
                CheckBackup(r);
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

    /// <summary>Before importing a backup with admin rights: it must sit in the protected folder and be unchanged.</summary>
    internal static void CheckBackup(ChangeRecord r)
    {
        var file = r.Data.GetValueOrDefault("file") ?? "";
        if (!File.Exists(file))
            throw new InvalidOperationException(Loc.T("The backup of this change is gone, so it can't be undone.", "Bu değişikliğin yedeği silinmiş, geri alınamıyor."));
        if (r.Data.GetValueOrDefault("sha256") is { Length: 64 } want && !want.Equals(Apps.RegistryBackup.Hash(file), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Loc.T("The backup of this change was modified after Kestrel made it, so Kestrel won't import it.",
                "Bu değişikliğin yedeği Kestrel aldıktan sonra değiştirilmiş; güvenlik için geri yüklenmiyor."));
        // A backup only ever restores the key it was taken from: a file with any other key in it is refused.
        if (r.Data.GetValueOrDefault("key") is not { Length: > 0 } key || !Apps.RegistryBackup.OnlyUnder(file, key))
            throw new InvalidOperationException(Loc.T("The backup of this change holds more than the key it was made for, so Kestrel won't import it.",
                "Bu değişikliğin yedeğinde alındığı anahtardan başka kayıtlar da var; güvenlik için geri yüklenmiyor."));
        if (Elevation.IsAdmin && (AppData.SecureRoot is not { } sec || !Journal.IsUnder(file, sec)))
            throw new InvalidOperationException(Loc.T("This backup is in a folder other programs can change; undo it with Kestrel not running as admin.",
                "Bu yedek başka programların değiştirebileceği bir klasörde; geri almak için Kestrel'i yönetici olmadan aç."));
    }

    /// <summary>Admin-rights undo of a record anyone could have written: only what the user could do anyway (a value under
    /// HKCU), plus removing one of Kestrel's own delayed-start tasks (it only starts a program the user already had).</summary>
    public static bool Allowed(ChangeRecord r) =>
        !(r.Untrusted && Elevation.IsAdmin)
        || (r.Kind == "regvalue" && (r.Data.GetValueOrDefault("key") ?? "").StartsWith("HKCU", StringComparison.OrdinalIgnoreCase))
        || (r.Kind == "task-created" && (r.Data.GetValueOrDefault("task") ?? "").StartsWith("\\" + TaskSource.DelayPrefix, StringComparison.Ordinal));

    static InvalidOperationException Refused() => new(Loc.T("This change was recorded without admin rights; undo it with Kestrel not running as admin.",
        "Bu değişiklik yönetici izni olmadan kaydedilmiş; geri almak için Kestrel'i yönetici olmadan aç."));

    /// <summary>All of a group or none of it: a half-undone group (the startup flag put back but its delayed task left)
    /// would start a program twice, so every record is checked before the first one is touched.</summary>
    public static void Group(string group, Journal j)
    {
        var rs = j.Records.ToList().Where(r => r.Group == group && !r.Undone && r.CanUndo).Reverse().ToList();
        if (rs.Any(r => !Allowed(r))) throw Refused();
        foreach (var r in rs.Where(r => r.Kind == "reg-import")) CheckBackup(r);
        foreach (var r in rs) Record(r, j);
    }
}
