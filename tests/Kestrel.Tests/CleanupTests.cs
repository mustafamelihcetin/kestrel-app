using Kestrel.Core.Cleanup;

namespace Kestrel.Tests;

public class CleanupTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "kestrel-clean-" + Guid.NewGuid().ToString("N"));

    public CleanupTests() => Directory.CreateDirectory(_root);

    string Make(string rel, int bytes, DateTime? written = null)
    {
        var p = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, new byte[bytes]);
        if (written is { } w) File.SetLastWriteTime(p, w);
        return p;
    }

    CleanTarget Target(int minAge = 0, string pattern = "*", bool recursive = true) =>
        new() { Id = "t", Name = "t", Roots = () => [_root], MinAgeHours = minAge, FilePattern = pattern, Recursive = recursive };

    [Fact]
    public void Scan_counts_bytes_and_respects_age()
    {
        Make("old.tmp", 100, DateTime.Now.AddDays(-3));
        Make(@"sub\old2.tmp", 50, DateTime.Now.AddDays(-3));
        Make("new.tmp", 1000);
        var s = CleanupScanner.Scan(Target(minAge: 24));
        Assert.Equal(150, s.Bytes);
        Assert.Equal(2, s.Files);
    }

    [Fact]
    public void Pattern_and_depth_are_honoured()
    {
        Make("thumbcache_1.db", 10);
        Make("iconcache_1.db", 10);
        Make(@"deep\thumbcache_2.db", 10);
        Assert.Equal(1, CleanupScanner.Scan(Target(pattern: "thumbcache_*.db", recursive: false)).Files);
    }

    [Fact]
    public void Clean_removes_files_and_empty_folders_but_keeps_the_root()
    {
        Make(@"a\b\c.tmp", 10);
        Make("d.tmp", 20);
        var r = CleanupScanner.Clean(Target());
        Assert.Equal(30, r.FreedBytes);
        Assert.Equal(2, r.Deleted);
        Assert.True(Directory.Exists(_root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void Files_the_user_keeps_are_not_cleaned()
    {
        var keep = Make(@"sub\keep.tmp", 10);
        Make("gone.tmp", 20);
        var listed = CleanupScanner.ListFiles(Target());
        Assert.Equal("gone.tmp", listed[0].Name); // largest first
        var r = CleanupScanner.Clean(Target(), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { keep });
        Assert.Equal(20, r.FreedBytes);
        Assert.True(File.Exists(keep));
        Assert.True(Directory.Exists(Path.GetDirectoryName(keep)));
    }

    [Fact]
    public void Files_in_use_are_skipped_not_fatal()
    {
        var p = Make("locked.tmp", 10);
        Make("free.tmp", 10);
        using (File.Open(p, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = CleanupScanner.Clean(Target());
            Assert.Equal(1, r.Deleted);
            Assert.Equal(1, r.Skipped);
        }
        Assert.True(File.Exists(p));
    }

    [Fact]
    public void Junctions_are_not_followed()
    {
        var outside = Path.Combine(Path.GetTempPath(), "kestrel-outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        var precious = Path.Combine(outside, "precious.txt");
        File.WriteAllText(precious, "keep me");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_root, "link"), outside);
        }
        catch (IOException) { Directory.Delete(outside, true); return; } // symlinks need developer mode
        catch (UnauthorizedAccessException) { Directory.Delete(outside, true); return; }
        CleanupScanner.Clean(Target());
        Assert.True(File.Exists(precious));
        Directory.Delete(outside, true);
    }

    [Fact]
    public void Expand_finds_every_profile()
    {
        Directory.CreateDirectory(Path.Combine(_root, @"Default\Cache"));
        Directory.CreateDirectory(Path.Combine(_root, @"Profile 1\Cache"));
        Directory.CreateDirectory(Path.Combine(_root, @"System Profile"));
        Assert.Equal(2, Rules.Expand(Path.Combine(_root, @"*\Cache")).Count());
    }

    [Fact]
    public void Every_rule_has_text_and_stays_out_of_user_documents()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        foreach (var r in Rules.All())
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Name));
            foreach (var root in r.Roots())
            {
                Assert.False(root.StartsWith(docs, StringComparison.OrdinalIgnoreCase), r.Id);
                Assert.False(root.StartsWith(desktop, StringComparison.OrdinalIgnoreCase), r.Id);
                Assert.NotEqual(Path.GetPathRoot(root)?.TrimEnd('\\'), root.TrimEnd('\\')); // never a whole drive
            }
        }
    }

    [Fact]
    public void Never_touches_downloads_pictures_videos_or_music()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] personal =
        [
            Path.Combine(home, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Path.Combine(home, "OneDrive"),
        ];
        foreach (var r in Rules.All())
            foreach (var root in r.Roots())
                foreach (var p in personal.Where(p => p.Length > 3))
                {
                    Assert.False(root.StartsWith(p, StringComparison.OrdinalIgnoreCase), $"{r.Id} -> {root}");
                    Assert.False(p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase), $"{r.Id} contains {p}");
                }
    }

    [Fact]
    public void Advice_depends_on_what_was_found()
    {
        CleanTarget T(string id) => Rules.All().Single(r => r.Id == id);
        var small = CleanupAdvice.For(T("minidumps"), 7L << 20);
        Assert.Equal(AdviceLevel.Skip, small.Level);
        Assert.False(small.Preselect);
        Assert.Equal(AdviceLevel.Mild, CleanupAdvice.For(T("minidumps"), 4L << 30).Level);
        Assert.Equal(AdviceLevel.Skip, CleanupAdvice.For(T("shaders"), 300L << 20).Level);
        Assert.Equal(AdviceLevel.Mild, CleanupAdvice.For(T("shaders"), 30L << 30).Level);
        Assert.False(CleanupAdvice.For(T("shaders"), 30L << 30).Preselect);
        Assert.Equal(AdviceLevel.Permanent, CleanupAdvice.For(T("recycle"), 1L << 30).Level);
        Assert.False(CleanupAdvice.For(T("recycle"), 1L << 30).Preselect);
        Assert.True(CleanupAdvice.For(T("user-temp"), 5L << 30).Preselect);
        Assert.False(CleanupAdvice.For(T("user-temp"), 1L << 20).Preselect); // too small to matter
        Assert.Equal(AdviceLevel.Skip, CleanupAdvice.For(T("user-temp"), 0).Level);
    }

    [Fact]
    public void Disk_map_sums_children()
    {
        Make(@"big\a.bin", 1000);
        Make(@"big\b\c.bin", 500);
        Make("small.bin", 10);
        var items = DiskMap.Children(_root);
        Assert.Equal("big", items[0].Name);
        Assert.Equal(1500, items[0].Bytes);
        Assert.Equal(2, items[0].Files);
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }
}

public class RemoteRulesTests
{
    [Theory]
    [InlineData(@"%LOCALAPPDATA%\Spotify\Data", true)]
    [InlineData(@"%USERPROFILE%\Documents", false)]
    [InlineData(@"C:\Windows\System32", false)]
    [InlineData(@"%APPDATA%\..\..\Desktop", false)]
    [InlineData(@"%LOCALAPPDATA%\", false)]
    public void Remote_rules_may_only_point_at_app_data(string root, bool ok) =>
        Assert.Equal(ok, Kestrel.Core.Cleanup.RemoteRules.Allowed(root));

    [Fact]
    public void The_shipped_rules_file_parses_and_every_rule_starts_unticked()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "rules", "cleanup.json");
        var rules = Kestrel.Core.Cleanup.RemoteRules.Parse(File.ReadAllText(path));
        Assert.NotEmpty(rules);
        Assert.All(rules, r => Assert.False(r.DefaultOn));
    }

    [Fact] public void A_broken_file_is_ignored() => Assert.Empty(Kestrel.Core.Cleanup.RemoteRules.Parse("{ not json"));
}
