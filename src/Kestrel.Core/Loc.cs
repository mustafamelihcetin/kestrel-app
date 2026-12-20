using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Kestrel.Core;

/// <summary>The language of Kestrel's screens. English and Turkish are written in the code, side by side; every other
/// language is a file in the repository's lang folder that maps the English text to its translation. A text that has
/// no translation yet is shown in English, so a half-finished language still works.</summary>
public static class Loc
{
    static readonly Dictionary<string, string> None = [];
    static Dictionary<string, string> _map = None;

    /// <summary>Two-letter code of the language in use.</summary>
    public static string Code { get; private set; } = "en";

    static Loc() => Use(null);

    /// <summary>Codes Kestrel can show, English and Turkish first.</summary>
    public static IReadOnlyList<string> Available { get; } =
        ["en", "tr", .. typeof(Loc).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("lang.", StringComparison.Ordinal))
            .Select(n => n.Split('.')[1]).Where(c => c.Length == 2).Order(StringComparer.Ordinal)];

    /// <summary>Null or an unknown code: the language Windows is shown in, or English.</summary>
    public static string Resolve(string? code)
    {
        if (code is not null && Available.Contains(code)) return code;
        var windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Available.Contains(windows) ? windows : "en";
    }

    public static void Use(string? code)
    {
        Code = Resolve(code);
        _map = Code is "en" or "tr" ? None : Load(Code);
        Culture = CultureInfo.GetCultureInfo(Code switch { "tr" => "tr-TR", "en" => "en-US", var c => c });
    }

    /// <summary>For tests: a language from a dictionary instead of a file.</summary>
    internal static void Use(string code, Dictionary<string, string> map) { Use("en"); Code = code; _map = map; }

    static Dictionary<string, string> Load(string code)
    {
        using var s = typeof(Loc).Assembly.GetManifestResourceStream($"lang.{code}.json");
        return s is null ? None : JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? None;
    }

    public static bool IsTurkish
    {
        get => Code == "tr";
        set => Use(value ? "tr" : "en");
    }

    /// <summary>Dates and numbers in the language the UI is shown in (Windows' format language can differ).</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    public static string T(string en, string tr) =>
        Code == "tr" ? tr : _map.TryGetValue(en, out var t) && t.Length > 0 ? t : en;

    /// <summary>The same for texts with values in them ($"{n} files"): the file holds "{0} files".</summary>
    public static string T(LocText en, LocText tr) => Code == "tr" ? tr.Fill(null) : en.Fill(_map.GetValueOrDefault(en.Template));
}

/// <summary>An interpolated text kept as a template and its values, so it can be translated before the values go in.</summary>
[InterpolatedStringHandler]
public sealed class LocText(int literalLength, int formattedCount)
{
    readonly StringBuilder _template = new(literalLength + formattedCount * 3);
    readonly List<string> _values = new(formattedCount);

    public string Template => _template.ToString();

    public void AppendLiteral(string s) => _template.Append(s.Replace("{", "{{").Replace("}", "}}"));

    public void AppendFormatted<T>(T value, string? format = null)
    {
        _template.Append('{').Append(_values.Count).Append('}');
        _values.Add(value is IFormattable f ? f.ToString(format, Loc.Culture) : value?.ToString() ?? "");
    }

    /// <summary>The finished text. A translation with a broken placeholder must not take the app down: the original is used.</summary>
    internal string Fill(string? translation)
    {
        var values = _values.ToArray<object>();
        if (!string.IsNullOrEmpty(translation))
            try { return string.Format(CultureInfo.InvariantCulture, translation, values); } catch (FormatException) { }
        return string.Format(CultureInfo.InvariantCulture, Template, values);
    }
}
