using System.Net.Http.Headers;
using System.Text.Json;

namespace Kestrel.Core.Cleanup;

/// <summary>
/// Extra cleaners kept as data in the project's repository (the idea behind BleachBit's CleanerML), so a new app's
/// cache can be added without a new Kestrel release. Safety first: a rule may only point inside app-data or temp
/// folders, never at personal folders or the user profile itself; every rule starts unticked; and a bad file is ignored.
/// </summary>
public static class RemoteRules
{
    public const string Url = "https://raw.githubusercontent.com/mustafamelihcetin/kestrel-app/main/rules/cleanup.json";
    static string CacheFile => AppData.File("rules.json");

    sealed record Rule(string Id, string En, string Tr, string DescEn, string DescTr, string[] Roots, string? Pattern, int MinAgeHours);

    public static List<CleanTarget> Load()
    {
        try { return File.Exists(CacheFile) ? Parse(File.ReadAllText(CacheFile)) : []; }
        catch (IOException) { return []; }
    }

    internal static List<CleanTarget> Parse(string json)
    {
        List<Rule>? rules;
        try { rules = JsonSerializer.Deserialize<List<Rule>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
        catch (JsonException) { return []; }
        var list = new List<CleanTarget>();
        foreach (var r in rules ?? [])
        {
            if (string.IsNullOrWhiteSpace(r.Id) || r.Roots is not { Length: > 0 } || !r.Roots.All(Allowed)) continue;
            var roots = r.Roots;
            list.Add(new CleanTarget
            {
                Id = "remote-" + r.Id, Category = CleanCategory.Apps, DefaultOn = false, MinAgeHours = Math.Max(0, r.MinAgeHours),
                Name = Loc.T(r.En, r.Tr), Description = Loc.T(r.DescEn, r.DescTr),
                FilePattern = string.IsNullOrWhiteSpace(r.Pattern) ? "*" : r.Pattern!,
                Roots = () => roots.SelectMany(x => Rules.Expand(Environment.ExpandEnvironmentVariables(x))),
            });
        }
        return list;
    }

    /// <summary>Only %LOCALAPPDATA%, %APPDATA%, %PROGRAMDATA% or %TEMP%, at least one folder deep, no "..".</summary>
    internal static bool Allowed(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Contains("..")) return false;
        string[] bases = ["%LOCALAPPDATA%\\", "%APPDATA%\\", "%PROGRAMDATA%\\", "%TEMP%\\"];
        var b = bases.FirstOrDefault(x => root.StartsWith(x, StringComparison.OrdinalIgnoreCase));
        return b is not null && root.Length > b.Length + 1;
    }

    /// <summary>At most once a day; quietly does nothing offline.</summary>
    public static async Task RefreshAsync()
    {
        try
        {
            if (File.Exists(CacheFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(CacheFile) < TimeSpan.FromHours(20)) return;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Kestrel", Updates.Current.ToString(3)));
            var json = await http.GetStringAsync(Url);
            if (Parse(json).Count > 0 || json.Trim() == "[]") File.WriteAllText(CacheFile, json);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { }
    }
}
