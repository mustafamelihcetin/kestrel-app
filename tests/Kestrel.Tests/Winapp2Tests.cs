using Kestrel.Core.Cleanup;
using Xunit;

namespace Kestrel.Tests;

public class Winapp2Tests
{
    static List<CleanTarget> P(string ini) => Winapp2.Parse(ini.Split('\n'), installedOnly: false);

    [Fact]
    public void Takes_cache_rule_in_app_data()
    {
        var r = P("[Foo Cache *]\nDetectFile=%AppData%\\Foo\nFileKey1=%LocalAppData%\\Foo\\Cache|*.*|RECURSE");
        var t = Assert.Single(r);
        Assert.False(t.DefaultOn); Assert.True(t.Community); Assert.True(t.Recursive);
        Assert.Equal("Foo Cache", t.Name);
    }

    [Theory]
    [InlineData("[Foo Downloads]\nFileKey1=%LocalAppData%\\Foo\\Cache|*.*")]            // personal name
    [InlineData("[Foo]\nFileKey1=%Documents%\\Foo\\Cache|*.*")]                          // outside app data
    [InlineData("[Foo]\nFileKey1=%WinDir%\\Temp|*.*")]
    [InlineData("[Foo]\nFileKey1=%AppData%\\Foo\\Data|*.*")]                             // not cache-like
    [InlineData("[Foo]\nFileKey1=%AppData%\\Foo\\..\\Cache|*.*")]
    [InlineData("[Foo]\nWarning=careful\nFileKey1=%AppData%\\Foo\\Cache|*.*")]
    public void Rejects_unsafe(string ini) => Assert.Empty(P(ini));

    [Fact]
    public void Undetected_app_is_hidden() =>
        Assert.Empty(Winapp2.Parse("[Nope Cache]\nDetectFile=%AppData%\\NoSuchApp_x9\nFileKey1=%AppData%\\NoSuchApp_x9\\Cache|*.*".Split('\n'), installedOnly: true));
}

public class ExpertSourceTests
{
    [Fact]
    public void Finds_windows_hooks_and_scanner_hides_them()
    {
        var raw = Kestrel.Core.Startup.MoreSources.ScanExpert().ToList();
        Assert.Contains(raw, e => e.Name.Contains("localspl", StringComparison.OrdinalIgnoreCase) || e.Command.Contains("localspl", StringComparison.OrdinalIgnoreCase));
        Assert.All(raw, e => Assert.False(e.CanToggle));
        var shown = Kestrel.Core.Startup.Scanner.ScanAll().Where(e => e.Source == Kestrel.Core.Startup.SourceKind.Expert).ToList();
        Assert.All(shown, e => Assert.NotEqual(Kestrel.Core.Startup.TrustClass.Windows, e.Trust));
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "kestrel-expert.txt"), $"raw={raw.Count} shown={shown.Count}: " + string.Join(", ", shown.Select(e => e.Name + " " + e.ImagePath)));
    }
}

public class CommunityAdviceTests
{
    [Fact]
    public void Community_rule_is_never_called_safe()
    {
        var t = Winapp2.Parse("[Foo]\nFileKey1=%AppData%\\Foo\\Cache|*.*".Split('\n'), false)[0];
        var a = CleanupAdvice.For(t, 5L << 30);
        Assert.Equal(AdviceLevel.Mild, a.Level); Assert.False(a.Preselect);
    }
}

public class ExpandTests
{
    [Fact]
    public void Partial_wildcard_matches_only_its_name()
    {
        var root = Directory.CreateTempSubdirectory("kx").FullName;
        try
        {
            foreach (var d in new[] { @"Foo Studio 3\cache", @"Other\cache", @"Foo Studio 4\data" }) Directory.CreateDirectory(Path.Combine(root, d));
            var hits = Rules.Expand(Path.Combine(root, @"Foo Studio *\cache")).ToList();
            Assert.Equal([Path.Combine(root, @"Foo Studio 3\cache")], hits);
            Assert.Equal(3, Rules.Expand(Path.Combine(root, "*")).Count());
        }
        finally { Directory.Delete(root, true); }
    }
}
