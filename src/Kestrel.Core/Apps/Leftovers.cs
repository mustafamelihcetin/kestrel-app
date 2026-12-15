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
        // Another installed app with a similar name makes a name-only match less certain (BCU: UsedBySimilarNamedApp).
        bool SimilarToOther(string folder) => others.Any(o => Match(folder, o.Name, o.Publisher) is Confidence.Low);
        // Strongest evidence first: what Kestrel saw this app's installer add.
        foreach (var f in InstallWatch.FoldersFor(app.Name))
            if (Directory.Exists(f) && !IsProtected(f) && !Owned(f))
                hits.Add(new(f, false, Confidence.High, Loc.T("Its installer created this (Kestrel watched the install)", "Kurulumu bunu oluşturdu (Kestrel kurulumu izlemişti)"), Size(f)));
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
                    if (!hits.Any(h => h.Path.Equals(d, StringComparison.OrdinalIgnoreCase)) && !IsProtected(d) && !Owned(d)
                        && Weigh(d, conf, SimilarToOther(name)) is { } w)
                        hits.Add(new(d, false, w.Level, Loc.T($"Named like the app, in {root}", $"Uygulamayla aynı adda, {root} içinde") + w.Why, Size(d)));
                }
                else if (Match(name, app.Publisher, "") == Confidence.High)
                {
                    // Publisher folder: look one level down for the product.
                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(d))
                            if (Match(Path.GetFileName(sub), app.Name, "") is { } c2 && !IsProtected(sub) && !Owned(sub)
                                && Weigh(sub, c2, SimilarToOther(Path.GetFileName(sub)), publisherParent: true) is { } w2)
                                hits.Add(new(sub, false, w2.Level, Loc.T("In the publisher's folder", "Yayıncının klasöründe") + w2.Why, Size(sub)));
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
                    hits.Add(new(cand, true, Confidence.Medium, Loc.T("Settings key named like the app", "Uygulamayla aynı adı taşıyan ayar kaydı"), 0));
        }
        // Settings keys that still point into its install folder: an explicit link, whatever the key is called.
        // Not when another installed app shares that folder (or one inside it): its keys would point there too.
        bool shared = app.InstallLocation.Length > 3 && others.Any(o => o.InstallLocation.Length > 3
            && (o.InstallLocation.StartsWith(app.InstallLocation.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || app.InstallLocation.StartsWith(o.InstallLocation.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)));
        foreach (var (key, target) in shared ? [] : KeysAndTargets(app.InstallLocation))
        {
            // A program installed inside this one's folder (a game in Steam's) owns what points to it.
            if (others.Any(o => o.InstallLocation.Length > 3 && target.StartsWith(o.InstallLocation.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) continue;
            if (hits.Any(h => h.Path.Equals(key, StringComparison.OrdinalIgnoreCase))) continue;
            // Path and name agree: certain. Path only: offered, not ticked.
            var parts = key.Split('\\');
            bool named = parts.Skip(2).Any(s => Match(s, app.Name, app.Publisher) is Confidence.High or Confidence.Medium);
            hits.Add(new(key, true, named ? Confidence.High : Confidence.Medium, Loc.T("Settings key that still points to its install folder", "Hâlâ kurulum klasörünü gösteren ayar kaydı"), 0));
        }
        // Shortcuts that point into its folder or at a program that no longer exists.
        foreach (var lnk in Shortcuts())
        {
            var target = ShortcutTarget(lnk);
            if (string.IsNullOrEmpty(target)) continue;
            bool inside = app.InstallLocation.Length > 3 && target.StartsWith(app.InstallLocation.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            bool deadNamed = !File.Exists(target) && Match(Path.GetFileNameWithoutExtension(lnk), app.Name, app.Publisher) is Confidence.High;
            if ((inside && !File.Exists(target)) || deadNamed)
                hits.Add(new(lnk, false, Confidence.High, Loc.T("Shortcut to a program that's gone", "Artık olmayan bir programın kısayolu"), 0));
        }
        // Forced uninstall: its own uninstaller is gone, so its entry in Settings › Apps is a leftover too.
        if (app.Broken && RegistryUtil.KeyExists(app.RegistryKey))
            hits.Add(new(app.RegistryKey, true, Confidence.High, Loc.T("Its entry in the apps list (the uninstaller is gone)", "Uygulama listesindeki kaydı (kaldırıcısı yok)"), 0));
        return hits.DistinctBy(h => h.Path, StringComparer.OrdinalIgnoreCase).OrderByDescending(h => h.Confidence).ToList();
    }

    public sealed record Weight(Confidence Level, string Why);

    /// <summary>Evidence score for a folder found by name, after Bulk Crap Uninstaller's confidence model: points for and
    /// against, summed. Name match: exact +3, partial +1, publisher-only -1. In the publisher's folder +2. Empty +3,
    /// no programs inside +1, programs inside -3, over 100 files -2, an installed app with a similar name -2.
    /// 4 or more: pre-selected; 1–3: shown; -1–0: shown as unsure; below: not offered.</summary>
    public static Weight? Weigh(string dir, Confidence nameMatch, bool similarAppInstalled, bool publisherParent = false)
    {
        int pts = nameMatch switch { Confidence.High => 3, Confidence.Medium => 1, _ => -1 };
        var why = new List<string>();
        if (publisherParent) pts += 2;
        var (files, exes) = Contents(dir);
        if (files == 0) { pts += 3; why.Add(Loc.T("empty", "boş")); }
        else if (exes == 0) pts += 1;
        else { pts -= 3; why.Add(Loc.T("has programs inside", "içinde program var")); }
        if (files > 100) { pts -= 2; why.Add(Loc.T("many files", "çok dosya var")); }
        if (similarAppInstalled) { pts -= 2; why.Add(Loc.T("an app with a similar name is installed", "benzer adlı bir uygulama kurulu")); }
        var level = pts >= 4 ? Confidence.High : pts >= 1 ? Confidence.Medium : pts >= -1 ? Confidence.Low : (Confidence?)null;
        return level is { } l ? new(l, why.Count > 0 ? " · " + string.Join(", ", why) : "") : null;
    }

    static readonly HashSet<string> ProgramExt = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".sys", ".msi", ".com", ".scr" };

    /// <summary>Files (stops counting at 101) and programs in a folder tree.</summary>
    static (int files, int exes) Contents(string dir)
    {
        int files = 0, exes = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                files++;
                if (ProgramExt.Contains(Path.GetExtension(f))) exes++;
                if (files > 100) break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (files, exes);
    }

    static readonly HashSet<string> KeyBlacklist = new(StringComparer.OrdinalIgnoreCase) { "Microsoft", "Wow6432Node", "Windows", "Classes", "Clients", "RegisteredApplications", "Policies" };

    /// <summary>Keys under HKCU/HKLM\Software (two levels, 32- and 64-bit) with a value that is a path inside
    /// <paramref name="installDir"/> (BCU's SoftwareRegKeyScanner). Only that key, never its parent.</summary>
    public static List<string> KeysPointingInto(string installDir) => KeysAndTargets(installDir).Select(k => k.Key).ToList();

    /// <summary>Each key with the path inside the install folder that it points to.</summary>
    public static List<(string Key, string Target)> KeysAndTargets(string installDir)
    {
        var found = new List<(string Key, string Target)>();
        if (installDir.Length <= 3 || IsProtected(installDir)) return found;
        var dir = Path.GetFullPath(installDir).TrimEnd('\\') + "\\";
        string? Points(Microsoft.Win32.RegistryKey k)
        {
            foreach (var n in k.GetValueNames())
                if (k.GetValue(n, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) is string s && s.Length > dir.Length)
                {
                    var v = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
                    if (v.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return v;
                }
            return null;
        }
        foreach (var (hive, root) in new[] { ("HKCU", @"Software"), ("HKLM", @"Software"), ("HKLM", @"Software\WOW6432Node") })
        {
            using var r = RegistryUtil.Open($@"{hive}\{root}");
            if (r is null) continue;
            foreach (var a in r.GetSubKeyNames().Where(n => !KeyBlacklist.Contains(n)))
            {
                try
                {
                    using var ka = r.OpenSubKey(a);
                    if (ka is null) continue;
                    if (Points(ka) is { } ta) { found.Add(($@"{hive}\{root}\{a}", ta)); continue; }
                    foreach (var b in ka.GetSubKeyNames())
                    {
                        using var kb = ka.OpenSubKey(b);
                        if (kb is not null && Points(kb) is { } tb) found.Add(($@"{hive}\{root}\{a}\{b}", tb));
                    }
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            }
        }
        return found;
    }

    static IEnumerable<string> Shortcuts()
    {
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        ];
        foreach (var r in roots.Where(Directory.Exists))
        {
            List<string> files;
            try { files = Directory.EnumerateFiles(r, "*.lnk", SearchOption.AllDirectories).ToList(); } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { continue; }
            foreach (var f in files) yield return f;
        }
    }

    static string? ShortcutTarget(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t is null) return null;
            dynamic sh = Activator.CreateInstance(t)!;
            try { return (string)sh.CreateShortcut(lnk).TargetPath; }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh); }
        }
        catch { return null; }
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
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Path.GetTempPath(),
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
                    var rec = j.Add(new History.ChangeRecord
                    {
                        Title = Loc.T($"Removed {appName} leftover key", $"{appName} programından kalan ayarlar silindi"), Kind = "reg-import", Group = group,
                        Data = RegistryBackup.RecordData(file, l.Path),
                    });
                    try { RegistryBackup.DeleteKey(l.Path); }
                    catch { j.Remove(rec); throw; }
                }
                else if (File.Exists(l.Path))
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(l.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    j.Add(new History.ChangeRecord
                    {
                        Title = Loc.T($"Moved {appName} leftover shortcut to the Recycle Bin", $"{appName} programından kalan kısayol Geri Dönüşüm Kutusu'na taşındı"),
                        Kind = "recycled", Group = group, CanUndo = false, Data = { ["path"] = l.Path },
                    });
                }
                else
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(l.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    j.Add(new History.ChangeRecord
                    {
                        Title = Loc.T($"Moved {appName} leftover folder to the Recycle Bin", $"{appName} programından kalan klasör Geri Dönüşüm Kutusu'na taşındı"),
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
