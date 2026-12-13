namespace Kestrel.Core.Apps;

/// <summary>Before/after picture of the places installers write to: program folders, app data, uninstall
/// entries, startup entries and services. The difference is what an installer added.</summary>
public static class InstallWatch
{
    public static HashSet<string> Snapshot()
    {
        var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Dirs(Environment.SpecialFolder f)
        {
            var p = Environment.GetFolderPath(f);
            if (p.Length == 0 || !Directory.Exists(p)) return;
            try { foreach (var d in Directory.EnumerateDirectories(p)) s.Add("folder|" + d); } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
        }
        Dirs(Environment.SpecialFolder.ProgramFiles); Dirs(Environment.SpecialFolder.ProgramFilesX86);
        Dirs(Environment.SpecialFolder.LocalApplicationData); Dirs(Environment.SpecialFolder.ApplicationData); Dirs(Environment.SpecialFolder.CommonApplicationData);
        foreach (var a in InstalledApps.Read()) s.Add("app|" + a.Name);
        foreach (var e in Startup.Scanner.ScanRunKeys()) s.Add("startup|" + e.Name);
        foreach (var e in Startup.Scanner.ScanStartupFolders()) s.Add("startup|" + e.Name);
        try { foreach (var sc in System.ServiceProcess.ServiceController.GetServices()) s.Add("service|" + sc.DisplayName); } catch (InvalidOperationException) { }
        return s;
    }

    public static List<(string Kind, string Item)> Added(HashSet<string> before, HashSet<string> after) =>
        after.Except(before, StringComparer.OrdinalIgnoreCase).Select(x => x.Split('|', 2)).Select(p => (p[0], p[1]))
             .OrderBy(p => p.Item1).ThenBy(p => p.Item2).ToList();
}
