using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Kestrel.Core.Apps;

public enum Confidence { Low, Medium, High }

public sealed record Leftover(string Path, bool IsRegistry, Confidence Confidence, string Reason, long Bytes);

/// <summary>Finds what an uninstalled program left behind, by name, in the usual places. Like Bulk
/// Crap Uninstaller, every hit carries a confidence and a reason; only High is pre-selected.</summary>
public static partial class Leftovers
{
    /// <summary>"Foo Bar 2024 (x64) v3.1" -> "foobar"</summary>
    public static string Normalize(string s)
    {
        s = s.ToLowerInvariant();
        s = Noise().Replace(s, " ");
        s = Version().Replace(s, " ");
        return new string(s.Where(char.IsLetterOrDigit).ToArray());
    }

    /// <summary>How sure Kestrel is that a folder named <paramref name="folder"/> belongs to the app.</summary>
    public static Confidence? Match(string folder, string appName, string publisher)
    {
        var f = Normalize(folder);
        var n = Normalize(appName);
        if (f.Length < 3 || n.Length < 3) return null;
        if (f == n) return Confidence.High;
        // First word of the product ("Zoom Workplace" -> "zoom") is common for folders.
        var p = Normalize(publisher);
        var pubFirst = publisher.Length > 0 ? Normalize(publisher.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]) : "";
        // A folder named after the publisher ("Google" for Google Chrome) may hold its other products.
        bool isPublisher = f == p || f == pubFirst;
        var first = Normalize(appName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);
        if (!isPublisher && first.Length >= 4 && f == first) return Confidence.Medium;
        if (!isPublisher && n.StartsWith(f) && f.Length >= 5) return Confidence.Medium;
        if (isPublisher && f.Length >= 4) return Confidence.Low; // the publisher's folder may hold other products
        return null;
    }

    /// <summary>Leftovers of <paramref name="app"/>. A folder that also fits an app that is still installed
    /// ("Chrome" while Chrome Remote Desktop stays) is never offered: it is probably still in use.</summary>
    public static List<Leftover> Find(InstalledApp app, IEnumerable<InstalledApp>? stillInstalled = null)
    {
        var others = (stillInstalled ?? []).Where(o => !o.Name.Equals(app.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        bool Owned(string folder) => others.Any(o =>
            Match(Path.GetFileName(folder), o.Name, o.Publisher) is Confidence.High or Confidence.Medium
            || (o.InstallLocation.Length > 3 && Path.GetFullPath(folder).TrimEnd('\\').Equals(Path.GetFullPath(o.InstallLocation).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)));
        var hits = new List<Leftover>();
        if (app.InstallLocation.Length > 3 && Directory.Exists(app.InstallLocation) && !IsProtected(app.InstallLocation))
            hits.Add(new(app.InstallLocation, false, Confidence.High, Loc.T("Its install folder is still there", "Kurulum klasörü hâlâ duruyor"), Size(app.InstallLocation)));

        foreach (var root in Roots())
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> dirs;
            try { dirs = Directory.EnumerateDirectories(root).ToList(); } catch (UnauthorizedAccessException) { continue; }
            foreach (var d in dirs)
            {
                var name = Path.GetFileName(d);
                var c = Match(name, app.Name, app.Publisher);
                if (c is { } conf)
                {
                    if (!hits.Any(h => h.Path.Equals(d, StringComparison.OrdinalIgnoreCase)) && !IsProtected(d) && !Owned(d))
                        hits.Add(new(d, false, conf, Loc.T($"Named like the app, in {root}", $"Uygulamayla aynı adda, {root} içinde"), Size(d)));
                }
                else if (Match(name, app.Publisher, "") == Confidence.High)
                {
                    // Publisher folder: look one level down for the product.
                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(d))
                            if (Match(Path.GetFileName(sub), app.Name, "") is { } c2 && !IsProtected(sub) && !Owned(sub))
                                hits.Add(new(sub, false, c2, Loc.T("In the publisher's folder", "Yayıncının klasöründe"), Size(sub)));
                    }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
        foreach (var hive in new[] { "HKCU", "HKLM" })
        {
            var baseKey = $@"{hive}\Software";
            foreach (var cand in new[] { $@"{baseKey}\{app.Publisher}\{app.Name}", $@"{baseKey}\{app.Name}" })
                if (app.Name.Length >= 3 && !cand.Contains(@"\\") && RegistryUtil.KeyExists(cand) && !hits.Any(h => h.Path.Equals(cand, StringComparison.OrdinalIgnoreCase)))
                    hits.Add(new(cand, true, Confidence.Medium, Loc.T("Settings key named like the app", "Uygulamayla aynı adda ayar anahtarı"), 0));
        }
        return hits.OrderByDescending(h => h.Confidence).ToList();
    }

    static IEnumerable<string> Roots() =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow"),
    ];

    /// <summary>Folders Kestrel will never offer, whatever their name.</summary>
    internal static bool IsProtected(string path)
    {
        var p = Path.GetFullPath(path).TrimEnd('\\');
        string[] never =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Common Files"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"),
            AppData.Root,
        ];
        if (p.Length <= 3) return true;
        return never.Any(n => n.Length > 0 && p.Equals(n.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            || p.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase);
    }

    static long Size(string d) => Cleanup.DiskMap.Size(d).bytes;

    /// <summary>Folders go to the Recycle Bin (restorable); registry keys are exported to a .reg file first.</summary>
    public static (int removed, List<string> failed) Remove(IEnumerable<Leftover> items, string appName, History.Journal j)
    {
        var failed = new List<string>();
        int removed = 0;
        var group = Guid.NewGuid().ToString("N");
        foreach (var l in items)
        {
            try
            {
                if (l.IsRegistry)
                {
                    var file = RegistryBackup.Export(l.Path);
                    RegistryBackup.DeleteKey(l.Path);
                    j.Add(new History.ChangeRecord
                    {
                        Title = Loc.T($"Removed {appName} leftover key", $"{appName} artık anahtarı silindi"), Kind = "reg-import", Group = group,
                        Data = { ["file"] = file, ["key"] = l.Path },
                    });
                }
                else
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(l.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    j.Add(new History.ChangeRecord
                    {
                        Title = Loc.T($"Moved {appName} leftover folder to the Recycle Bin", $"{appName} artık klasörü Geri Dönüşüm Kutusu'na taşındı"),
                        Kind = "recycled", Group = group, CanUndo = false, Data = { ["path"] = l.Path },
                    });
                }
                removed++;
            }
            catch (Exception ex) { failed.Add($"{l.Path}: {ex.Message}"); }
        }
        return (removed, failed);
    }

    [GeneratedRegex(@"\((x64|x86|64-bit|32-bit|64 bit|32 bit|amd64|arm64)\)|\b(x64|x86|64-bit|32-bit)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    [GeneratedRegex(@"\bv?\d+(\.\d+)+\b|\b(19|20)\d\d\b")]
    private static partial Regex Version();
}
