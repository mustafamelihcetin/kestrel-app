using System.Management;

namespace Kestrel.Core.Care;

/// <summary>
/// A Windows restore point before Kestrel changes something, as a second safety net under Kestrel's own undo.
/// At most once a day (Windows itself refuses more often), only as admin, and never in the way: if Windows
/// can't make one, the change goes ahead and the reason is logged.
/// </summary>
public static class RestorePoint
{
    static string PrefFile => AppData.File("restorepoint.txt");

    /// <summary>On by default; switch in Care.</summary>
    public static bool Enabled
    {
        get { try { return !File.Exists(PrefFile) || !File.ReadAllText(PrefFile).StartsWith("off"); } catch (IOException) { return true; } }
        set { try { File.WriteAllText(PrefFile, (value ? "on" : "off") + "|" + LastMade.ToString("O")); } catch (IOException) { } }
    }

    static DateTime LastMade
    {
        get
        {
            try
            {
                var p = File.Exists(PrefFile) ? File.ReadAllText(PrefFile).Split('|') : [];
                return p.Length > 1 && DateTime.TryParse(p[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue;
            }
            catch (IOException) { return DateTime.MinValue; }
        }
    }

    /// <summary>True when one would be made now (so the UI can say "taking a safety snapshot").</summary>
    public static bool Due => Enabled && Elevation.IsAdmin && DateTime.UtcNow - LastMade > TimeSpan.FromHours(24);

    /// <summary>Makes one if due. Takes a few seconds to a minute; never throws.</summary>
    public static Task<bool> EnsureAsync(string what) => Task.Run(() =>
    {
        if (!Due) return false;
        try
        {
            using var cls = new ManagementClass(@"\\.\root\default", "SystemRestore", null);
            using var args = cls.GetMethodParameters("CreateRestorePoint");
            args["Description"] = "Kestrel: " + what;
            args["RestorePointType"] = 12;   // MODIFY_SETTINGS
            args["EventType"] = 100;         // BEGIN_SYSTEM_CHANGE
            using var r = cls.InvokeMethod("CreateRestorePoint", args, null);
            var code = Convert.ToUInt32(r?["ReturnValue"] ?? 1u);
            File.WriteAllText(PrefFile, "on|" + DateTime.UtcNow.ToString("O"));
            if (code != 0) ErrorLog.Write(new InvalidOperationException($"CreateRestorePoint returned {code} (System Protection may be off)"), "RestorePoint");
            return code == 0;
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or IOException or System.Runtime.InteropServices.COMException)
        {
            ErrorLog.Write(ex, "RestorePoint");
            return false;
        }
    });
}
