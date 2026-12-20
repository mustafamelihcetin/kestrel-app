using System.Text.Json;
using System.Text.RegularExpressions;
using Kestrel.Core;

namespace Kestrel.Tests;

[Collection("AppDataRoot")] // changes the language for a moment: never beside tests that read texts
public class LanguageTests
{
    static void In(string code, Dictionary<string, string>? map, Action a)
    {
        var old = Loc.Code;
        try { if (map is null) Loc.Use(code); else Loc.Use(code, map); a(); } finally { Loc.Use(old); }
    }

    [Fact]
    public void English_and_turkish_come_from_the_code()
    {
        int n = 3;
        In("en", null, () => { Assert.Equal("Close", Loc.T("Close", "Kapat")); Assert.Equal("3 files", Loc.T($"{n} files", $"{n} dosya")); });
        In("tr", null, () => { Assert.Equal("Kapat", Loc.T("Close", "Kapat")); Assert.Equal("3 dosya", Loc.T($"{n} files", $"{n} dosya")); });
    }

    [Fact]
    public void A_translation_is_used_and_may_reorder_values_and_a_missing_one_is_english()
    {
        int a = 2, b = 5;
        In("de", new() { ["Close"] = "Schließen", ["{0} of {1} removed."] = "Von {1} wurden {0} entfernt." }, () =>
        {
            Assert.Equal("Schließen", Loc.T("Close", "Kapat"));
            Assert.Equal("Von 5 wurden 2 entfernt.", Loc.T($"{a} of {b} removed.", $"{b} uygulamanın {a} tanesi kaldırıldı."));
            Assert.Equal("Open", Loc.T("Open", "Aç"));
        });
    }

    [Fact]
    public void A_broken_placeholder_falls_back_to_english()
    {
        int n = 3;
        In("de", new() { ["{0} files"] = "{7} Dateien" }, () => Assert.Equal("3 files", Loc.T($"{n} files", $"{n} dosya")));
    }

    [Fact]
    public void Numbers_follow_the_shown_language()
    {
        double v = 35.7;
        In("en", null, () => Assert.Equal("35.7 s", Loc.T($"{v:0.#} s", $"{v:0.#} sn")));
        In("tr", null, () => Assert.Equal("35,7 sn", Loc.T($"{v:0.#} s", $"{v:0.#} sn")));
    }

    [Fact]
    public void Braces_in_a_text_survive()
    {
        int n = 1;
        In("en", null, () => Assert.Equal("{x} 1", Loc.T($"{{x}} {n}", $"{{x}} {n}")));
    }

    static string LangFolder()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Kestrel.slnx"))) d = d.Parent;
        return Path.Combine(d!.FullName, "lang");
    }

    [Fact]
    public void Language_files_know_their_texts_and_keep_the_values()
    {
        static Dictionary<string, string> Read(string f) => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!;
        static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order());
        var template = Read(Path.Combine(LangFolder(), "_template.json"));
        Assert.NotEmpty(template);
        foreach (var f in Directory.GetFiles(LangFolder(), "??.json"))
            foreach (var (en, t) in Read(f))
            {
                Assert.True(template.ContainsKey(en), $"{Path.GetFileName(f)}: unknown text \"{en}\"");
                if (t.Length > 0) Assert.True(Holes(en) == Holes(t), $"{Path.GetFileName(f)}: \"{t}\" must keep {Holes(en)}");
            }
    }
}
