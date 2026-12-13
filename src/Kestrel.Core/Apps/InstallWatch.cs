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

    /// <summary>Keeps what an install added, under the name of each app it added, so uninstalling it later
    /// can remove exactly that (Revo's install logs). Plain JSON in Kestrel's data folder.</summary>
    public static void Save(List<(string Kind, string Item)> added, string? file = null)
    {
        var apps = added.Where(a => a.Kind == "app").Select(a => a.Item).ToList();
        if (apps.Count == 0) return;
        var folders = added.Where(a => a.Kind == "folder").Select(a => a.Item).ToList();
        var all = LoadAll(file);
        foreach (var name in apps) all[name] = folders;
        File.WriteAllText(file ?? LogFile, System.Text.Json.JsonSerializer.Serialize(all));
    }

    public static List<string> FoldersFor(string appName, string? file = null) =>
        LoadAll(file).TryGetValue(appName, out var f) ? f : [];

    static string LogFile => AppData.File("install-logs.json");

    static Dictionary<string, List<string>> LoadAll(string? file)
    {
        try
        {
            var p = file ?? LogFile;
            if (File.Exists(p) && System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(p)) is { } d)
                return new(d, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException) { }
        return new(StringComparer.OrdinalIgnoreCase);
    }
}
