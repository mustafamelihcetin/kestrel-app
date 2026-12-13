using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace Kestrel.Core.Cleanup;

/// <summary>
/// Community cleaning rules from Winapp2 (github.com/MoscaDotTo/Winapp2, CC BY-SA 4.0), the database that gives
/// CCleaner and BleachBit their breadth. Kestrel downloads it at run time (it is not shipped with Kestrel) and keeps
/// only rules it can stand behind: installed apps, cache/temp/log folders inside app data, nothing personal.
/// </summary>
public static partial class Winapp2
{
    public const string Url = "https://raw.githubusercontent.com/MoscaDotTo/Winapp2/master/Winapp2.ini";
    public const string Credit = "Winapp2 · CC BY-SA 4.0";
    static string CacheFile => AppData.File("winapp2.ini");

    // Every cleaned folder must look like a cache: one of these words somewhere in its path.
    [GeneratedRegex(@"cache|temp|\btmp\b|\\tmp|logs?\b|\\log|crash|dump|minidump|thumbnail|shadercache|gpucache", RegexOptions.IgnoreCase)]
    private static partial Regex CacheLike();
    // Rules whose name suggests people's data are never offered, whatever their paths say.
    [GeneratedRegex(@"download|save|backup|cookie|history|session|password|bookmark|favorite|recent|mru|login|profile|document|setting|config", RegexOptions.IgnoreCase)]
    private static partial Regex Personal();

    [GeneratedRegex(@"^\*\.(log|tmp|temp|dmp|old|etl)$", RegexOptions.IgnoreCase)]
    private static partial Regex JunkExt();

    static readonly Dictionary<string, string> Vars = new(StringComparer.OrdinalIgnoreCase)
    {
        ["%LocalAppData%"] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ["%AppData%"] = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ["%ProgramData%"] = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ["%CommonAppData%"] = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ["%Temp%"] = Path.GetTempPath().TrimEnd('\\'),
        ["%LocalLowAppData%"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow"),
    };

    // Detection may look anywhere; cleaning only in app data.
    static readonly Dictionary<string, string> DetectVars = new(Vars, StringComparer.OrdinalIgnoreCase)
    {
        ["%ProgramFiles%"] = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        ["%UserProfile%"] = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ["%WinDir%"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        ["%SystemDrive%"] = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\'),
    };

    public static List<CleanTarget> Load()
    {
        try { return File.Exists(CacheFile) ? Parse(File.ReadAllLines(CacheFile), installedOnly: true) : []; }
        catch (IOException) { return []; }
    }

    internal static List<CleanTarget> Parse(IEnumerable<string> lines, bool installedOnly)
    {
        var list = new List<CleanTarget>();
        string? name = null;
        var keys = new List<(string k, string v)>();
        void Flush()
        {
            if (name is not null && Build(name, keys, installedOnly) is { } t) list.Add(t);
            keys.Clear();
        }
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';')) continue;
            if (line.StartsWith('[') && line.EndsWith(']')) { Flush(); name = line[1..^1].TrimEnd(' ', '*').Trim(); continue; }
            var eq = line.IndexOf('=');
            if (eq > 0) keys.Add((line[..eq], line[(eq + 1)..]));
        }
        Flush();
        return list;
    }

    static CleanTarget? Build(string name, List<(string k, string v)> keys, bool installedOnly)
    {
        if (Personal().IsMatch(name) || keys.Any(k => k.k.StartsWith("Warning", StringComparison.OrdinalIgnoreCase))) return null;
        var files = keys.Where(k => k.k.StartsWith("FileKey", StringComparison.OrdinalIgnoreCase)).Select(k => k.v.Split('|')).ToList();
        if (files.Count == 0) return null;
        var patterns = files.Select(f => f.Length > 1 && f[1].Length > 0 ? f[1] : "*").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (patterns.Count != 1) return null;   // one pattern set per rule keeps it predictable
        var parts = patterns[0].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // A list of only log/temp/dump extensions is safe even outside a cache-named folder, but never recursively.
        bool junkOnly = parts.All(x => JunkExt().IsMatch(x));
        var roots = new List<string>();
        foreach (var f in files)
        {
            var root = Expand(f[0], Vars);
            if (root is null || f[0].Contains("..")) return null;
            if (!CacheLike().IsMatch(f[0]) && !junkOnly) return null;
            if (!CacheLike().IsMatch(f[0]) && f.Length > 2 && f[2].Length > 0) return null;
            roots.Add(root);
        }
        if (installedOnly && !Detected(keys)) return null;
        bool recurse = files.Any(f => f.Length > 2 && (f[2].Contains("RECURSE", StringComparison.OrdinalIgnoreCase) || f[2].Contains("REMOVESELF", StringComparison.OrdinalIgnoreCase)));
        var id = "winapp2-" + Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return new CleanTarget
        {
            Id = id, Category = CleanCategory.Apps, DefaultOn = false, Community = true, MinAgeHours = 24,
            Name = name, Description = Loc.T("Community rule", "Topluluk kuralı") + " · " + Credit,
            FilePattern = string.Join(';', parts), Recursive = recurse,
            Roots = () => roots.SelectMany(Rules.Expand),
        };
    }

    /// <summary>Only %LocalAppData%, %AppData%, %ProgramData%, %Temp% and LocalLow, at least one folder deep.</summary>
    internal static string? Expand(string path, Dictionary<string, string> vars)
    {
        var m = Regex.Match(path, @"^(%[A-Za-z]+%)\\(.+)$");
        if (!m.Success || !vars.TryGetValue(m.Groups[1].Value, out var b)) return null;
        return Path.Combine(b, m.Groups[2].Value.TrimEnd('\\'));
    }

    static bool Detected(List<(string k, string v)> keys)
    {
        var det = keys.Where(k => k.k.StartsWith("Detect", StringComparison.OrdinalIgnoreCase)).ToList();
        if (det.Count == 0) return false;   // no way to tell it's installed: don't offer it
        foreach (var (k, v) in det)
        {
            if (k.StartsWith("DetectFile", StringComparison.OrdinalIgnoreCase))
            {
                var p = Expand(v, DetectVars);
                if (p is null) continue;
                if (p.Contains('*') ? Rules.Expand(p).Any() : Directory.Exists(p) || File.Exists(p)) return true;
            }
            else if (RegistryUtil.KeyExists(v)) return true;
        }
        return false;
    }

    /// <summary>Weekly; quietly does nothing offline.</summary>
    public static async Task RefreshAsync()
    {
        try
        {
            if (File.Exists(CacheFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(CacheFile) < TimeSpan.FromDays(7)) return;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Kestrel", Updates.Current.ToString(3)));
            var text = await http.GetStringAsync(Url);
            if (text.Contains("[") && text.Contains("FileKey1")) File.WriteAllText(CacheFile, text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { }
    }
}
