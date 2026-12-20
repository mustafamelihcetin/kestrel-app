namespace Kestrel.Core.Care;

/// <summary>Look-and-feel choices from Settings › Appearance: "system" follows Windows.</summary>
public static class Prefs
{
    static string FilePath => AppData.File("prefs.txt");

    static Dictionary<string, string> Read()
    {
        try
        {
            return File.ReadAllLines(FilePath).Select(l => l.Split('=', 2)).Where(p => p.Length == 2)
                       .ToDictionary(p => p[0].Trim(), p => p[1].Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    static void Write(string key, string value)
    {
        var d = Read();
        d[key] = value;
        try { File.WriteAllLines(FilePath, d.Select(kv => $"{kv.Key}={kv.Value}")); } catch (IOException) { }
    }

    /// <summary>system | light | dark</summary>
    public static string Theme
    {
        get => Read().GetValueOrDefault("theme") is "light" or "dark" ? Read()["theme"] : "system";
        set => Write("theme", value);
    }

    /// <summary>Send unexpected errors to the developer on their own. Off until the user says yes (Store policy 10.5.2: opt-in).</summary>
    public static bool CrashReports
    {
        get => Read().GetValueOrDefault("crashreports") == "on";
        set => Write("crashreports", value ? "on" : "off");
    }

    /// <summary>system, or one of Loc.Available</summary>
    public static string Language
    {
        get => Read().GetValueOrDefault("language") is { } l && Loc.Available.Contains(l) ? l : "system";
        set => Write("language", value);
    }
}
