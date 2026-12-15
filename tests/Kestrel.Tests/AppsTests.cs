using Kestrel.Core;
using Kestrel.Core.Apps;
using Kestrel.Core.History;
using Microsoft.Win32;

namespace Kestrel.Tests;

public class LeftoverMatchTests
{
    [Theory]
    [InlineData("Foo Bar 2024 (x64) v3.1.2", "foobar")]
    [InlineData("7-Zip 24.08 (x64)", "7zip")]
    [InlineData("Notepad++ (64-bit x64)", "notepad")]
    public void Normalize_strips_versions_and_arch(string input, string expected) => Assert.Equal(expected, Leftovers.Normalize(input));

    [Theory]
    [InlineData("Zoom", "Zoom Workplace", "Zoom Communications", Confidence.Low)] // also the publisher: shown, not pre-selected
    [InlineData("Obsidian", "Obsidian Notes", "Dynalist Inc.", Confidence.Medium)]
    [InlineData("7-Zip", "7-Zip 24.08 (x64)", "Igor Pavlov", Confidence.High)]
    [InlineData("Igor Pavlov", "7-Zip 24.08 (x64)", "Igor Pavlov", Confidence.Low)]
    public void Matches_with_confidence(string folder, string app, string pub, Confidence c) => Assert.Equal(c, Leftovers.Match(folder, app, pub));

    [Theory]
    [InlineData("Temp", "Zoom", "Zoom")]
    [InlineData("ab", "ab", "")]
    [InlineData("Google", "Google Chrome", "Google LLC")] // a publisher folder alone is never Medium/High
    public void Does_not_overmatch(string folder, string app, string pub)
    {
        var m = Leftovers.Match(folder, app, pub);
        Assert.True(m is null or Confidence.Low);
    }

    [Fact]
    public void Never_offers_system_or_profile_folders()
    {
        Assert.True(Leftovers.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
        Assert.True(Leftovers.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
        Assert.True(Leftovers.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
        Assert.True(Leftovers.IsProtected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")));
        Assert.True(Leftovers.IsProtected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")));
        Assert.True(Leftovers.IsProtected(Path.GetTempPath()));
        Assert.True(Leftovers.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
        Assert.True(Leftovers.IsProtected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32")));
        Assert.True(Leftovers.IsProtected(@"C:\"));
        Assert.False(Leftovers.IsProtected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SomeApp")));
    }

    [Fact]
    public void Reads_installed_apps() => Assert.NotEmpty(InstalledApps.Read());

    [Fact]
    public void Parses_install_date()
    {
        Assert.Equal(new DateTime(2026, 3, 9), InstalledApps.ParseDate("20260309"));
        Assert.Null(InstalledApps.ParseDate("bogus"));
    }
}

public class RegistryCareTests : IDisposable
{
    const string Key = @"HKCU\Software\KestrelTests\Orphan";
    readonly string _journal = Path.Combine(Path.GetTempPath(), $"kestrel-j-{Guid.NewGuid():N}.json");

    [Fact]
    public void Fix_backs_up_and_undo_restores()
    {
        RegistryUtil.Set(Key, "", @"C:\Gone\gone.exe", RegistryValueKind.String);
        RegistryUtil.Set(Key + @"\Sub", "x", 5, RegistryValueKind.DWord);
        var j = new Journal(_journal);
        var (n, failed) = RegistryCare.Fix([new RegistryFinding("test", Key, null, "t", "e", false)], j);
        Assert.Equal(1, n);
        Assert.Empty(failed);
        Assert.False(RegistryUtil.KeyExists(Key));
        var rec = j.Records.Single();
        Assert.True(File.Exists(rec.Data["file"]));

        Undo.Record(rec, j);
        using var k = RegistryUtil.Open(Key + @"\Sub")!;
        Assert.Equal(5, k.GetValue("x"));
        File.Delete(rec.Data["file"]!);
    }

    [Fact]
    public void Scan_runs_and_only_reports_missing_targets()
    {
        foreach (var f in RegistryCare.Scan())
            Assert.False(File.Exists(f.Evidence), f.Key);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\KestrelTests\Orphan", false);
        File.Delete(_journal);
    }
}

public class UntouchableTests
{
    [Theory]
    [InlineData(@"C:\Windows\SystemApps\X\y.exe", true)]
    [InlineData(@"C:\Program Files\WindowsApps\Pkg\a.exe", true)]
    [InlineData(@"C:\Program Files\Foo\a.exe", false)]
    public void Windows_folders_are_never_judged(string p, bool expected) => Assert.Equal(expected, RegistryCare.Untouchable(p));
}

public class LeftoverGuardTests
{
    [Fact]
    public void A_folder_that_fits_a_still_installed_app_is_never_offered()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(root, "KestrelGuardTest");
        Directory.CreateDirectory(dir);
        try
        {
            var gone = new Kestrel.Core.Apps.InstalledApp { Name = "KestrelGuardTest", Publisher = "Nobody", RegistryKey = "" };
            var still = new Kestrel.Core.Apps.InstalledApp { Name = "KestrelGuardTest Remote", Publisher = "Nobody", RegistryKey = "" };
            Assert.Contains(Kestrel.Core.Apps.Leftovers.Find(gone), l => l.Path == dir);
            Assert.DoesNotContain(Kestrel.Core.Apps.Leftovers.Find(gone, [still]), l => l.Path == dir);
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class BuiltInAppsTests
{
    [Fact]
    public void Reading_installed_builtins_never_throws_and_lists_only_known_apps()
    {
        var list = Kestrel.Core.Apps.BuiltInApps.Installed();
        Assert.All(list, a => Assert.False(string.IsNullOrEmpty(a.FullName)));
        Assert.DoesNotContain(list, a => a.Package.Contains("WindowsStore", StringComparison.OrdinalIgnoreCase));
    }
}

public class InstallWatchTests
{
    [Fact]
    public void Snapshot_sees_this_pc_and_diff_shows_only_new()
    {
        var a = Kestrel.Core.Apps.InstallWatch.Snapshot();
        Assert.Contains(a, x => x.StartsWith("folder|")); Assert.Contains(a, x => x.StartsWith("service|"));
        var b = new HashSet<string>(a, StringComparer.OrdinalIgnoreCase) { "folder|C:\\New", "app|New App" };
        var d = Kestrel.Core.Apps.InstallWatch.Added(a, b);
        Assert.Equal(2, d.Count); Assert.Contains(("app", "New App"), d);
    }
}

public class UninstallerDepthTests
{
    [Theory]
    [InlineData(@"""C:\Nope\x9\unins000.exe"" /S", true)]
    [InlineData(@"MsiExec.exe /X{11111111-1111-1111-1111-111111111111}", false)]
    [InlineData(@"""C:\Windows\System32\cmd.exe"" /c", false)]
    [InlineData(@"some odd text", false)]
    public void Broken_only_when_file_provably_missing(string cmd, bool broken) =>
        Assert.Equal(broken, Kestrel.Core.Apps.InstalledApps.UninstallerMissing(cmd));

    [Theory]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64)", true)]
    [InlineData("AMD Application Compatibility Database File", true)]
    [InlineData("Microsoft .NET Runtime - 8.0.1 (x64)", true)]
    [InlineData("Blender", false)]
    [InlineData("Android Studio", false)]
    public void Components_are_told_apart(string name, bool comp) =>
        Assert.Equal(comp, Kestrel.Core.Apps.InstalledApps.IsComponentName(name, ""));

    [Fact]
    public void Install_log_round_trips()
    {
        var f = Path.GetTempFileName();
        try
        {
            Kestrel.Core.Apps.InstallWatch.Save([("app", "Foo"), ("folder", @"C:\Foo"), ("service", "X")], f);
            Assert.Equal([@"C:\Foo"], Kestrel.Core.Apps.InstallWatch.FoldersFor("foo", f));
            Assert.Empty(Kestrel.Core.Apps.InstallWatch.FoldersFor("Bar", f));
        }
        finally { File.Delete(f); }
    }
}
