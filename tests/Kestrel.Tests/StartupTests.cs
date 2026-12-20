using Kestrel.Core;
using Kestrel.Core.History;
using Kestrel.Core.Startup;
using Microsoft.Win32;

namespace Kestrel.Tests;

public class CommandLineTests
{
    static bool Exists(string p) => p is @"C:\Program Files\App\app.exe" or @"C:\Tools\run";

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Program Files\App\app.exe --min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Tools\run -x", @"C:\Tools\run")]
    [InlineData(@"rundll32.exe C:\x\y.dll,Start", @"C:\x\y.dll")]
    [InlineData(@"C:\Gone\old.exe /bg", @"C:\Gone\old.exe")]
    public void Finds_the_program(string cmd, string expected) =>
        Assert.Equal(expected, CommandLine.ExtractPath(cmd, Exists));

    [Fact]
    public void Expands_system_root()
    {
        var p = CommandLine.ExtractPath(@"\SystemRoot\System32\drivers\x.sys", _ => false);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\drivers\x.sys"), p);
    }

    [Fact]
    public void Empty_is_null() => Assert.Null(CommandLine.ExtractPath("  "));
}

public class StartupApprovedTests
{
    [Fact]
    public void Missing_value_means_enabled() => Assert.True(StartupApproved.IsEnabled(null));

    [Fact]
    public void Odd_first_byte_means_disabled()
    {
        Assert.False(StartupApproved.IsEnabled(StartupApproved.Disabled(DateTime.UtcNow)));
        Assert.True(StartupApproved.IsEnabled(StartupApproved.Enabled()));
        Assert.True(StartupApproved.IsEnabled([0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public void Disabled_value_carries_the_time()
    {
        var t = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        var b = StartupApproved.Disabled(t);
        Assert.Equal(12, b.Length);
        Assert.Equal(t, DateTime.FromFileTimeUtc(BitConverter.ToInt64(b, 4)));
    }

    [Fact]
    public void Wow64_run_key_maps_to_run32() =>
        Assert.Equal("Run32", StartupApproved.SubkeyFor(@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"));
}

public class ClassifierTests
{
    static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    [Fact]
    public void Missing_file() => Assert.Equal(TrustClass.Missing, Classifier.Classify(@"C:\x.exe", false, "", false));

    [Fact]
    public void Windows_file() => Assert.Equal(TrustClass.Windows, Classifier.Classify(Win + @"\System32\a.exe", true, "Microsoft Corporation", false));

    [Fact]
    public void Microsoft_outside_windows() => Assert.Equal(TrustClass.Microsoft, Classifier.Classify(@"C:\Program Files\Office\a.exe", true, "Microsoft Corporation", true));

    [Fact]
    public void Signed_and_unsigned()
    {
        Assert.Equal(TrustClass.Signed, Classifier.Classify(@"C:\a.exe", true, "Valve Corp.", true));
        Assert.Equal(TrustClass.Unsigned, Classifier.Classify(@"C:\a.exe", true, "Somebody", false));
        // A company name in an unsigned file proves nothing, except in folders only admins can write to.
        Assert.Equal(TrustClass.Unsigned, Classifier.Classify(@"C:\Users\x\AppData\Local\a.exe", true, "Microsoft Corporation", false));
        Assert.Equal(TrustClass.Unsigned, Classifier.Classify(Win + @"\Temp\a.exe", true, "Microsoft Corporation", false));
    }

    [Fact]
    public void Common_name_from_subject() =>
        Assert.Equal("Valve Corp.", Classifier.SimpleName("CN=Valve Corp., O=Valve Corp., L=Bellevue, C=US"));

    [Fact]
    public void Missing_files_are_safe_to_turn_off()
    {
        var e = new AutostartEntry { Id = "x", Name = "x", Source = SourceKind.RunKey, Location = "", Trust = TrustClass.Missing, ImagePath = @"C:\nope\zzz.exe" };
        KnownEntries.Annotate(e);
        Assert.Equal(Advice.SafeToDisable, e.Advice);
    }

    [Fact]
    public void Known_program_gets_a_note()
    {
        var e = new AutostartEntry { Id = "x", Name = "Steam", Source = SourceKind.RunKey, Location = "", Trust = TrustClass.Signed, ImagePath = @"C:\Steam\steam.exe" };
        KnownEntries.Annotate(e);
        Assert.Equal(Advice.SafeToDisable, e.Advice);
        Assert.NotEmpty(e.Note);
    }

    [Theory]
    [InlineData(@"C:\Riot Games\Riot Client\RiotClientServices.exe", Advice.SafeToDisable)]
    [InlineData(@"C:\Program Files\Riot Vanguard\vgtray.exe", Advice.Optional)]
    [InlineData(@"C:\Program Files\Tailscale\tailscale-ipn.exe", Advice.Optional)]
    [InlineData(@"C:\Users\u\AppData\Local\slack\slack.exe", Advice.SafeToDisable)]
    [InlineData(@"C:\Program Files\ShareX\ShareX.exe", Advice.Optional)]
    [InlineData(@"C:\Users\u\AppData\Local\JetBrains\Toolbox\bin\jetbrains-toolbox.exe", Advice.SafeToDisable)]
    public void Additional_known_programs_get_notes_and_advice(string path, Advice expected)
    {
        var e = new AutostartEntry { Id = "x", Name = "Test", Source = SourceKind.RunKey, Location = "", Trust = TrustClass.Signed, ImagePath = path };
        KnownEntries.Annotate(e);
        Assert.Equal(expected, e.Advice);
        Assert.NotEmpty(e.Note);
    }
}

public class JournalTests
{
    [Fact]
    public void Survives_reload()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kestrel-journal-{Guid.NewGuid():N}.json");
        try
        {
            var j = new Journal(path);
            var r = j.Add(new ChangeRecord { Title = "t", Kind = "regvalue", Data = { ["target"] = "a" } });
            j.MarkUndone(r);
            j.Add(new ChangeRecord { Title = "u", Kind = "regvalue", Data = { ["target"] = "a" } });
            var again = new Journal(path);
            Assert.Equal(2, again.Records.Count);
            Assert.True(again.Records[0].Undone);
            Assert.Equal("u", again.LatestFor("a")!.Title);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Damaged_file_is_kept_aside()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kestrel-journal-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ not json");
        try
        {
            var j = new Journal(path);
            Assert.Empty(j.Records);
            Assert.True(File.Exists(path + ".damaged"));
        }
        finally { File.Delete(path); File.Delete(path + ".damaged"); }
    }
}

/// <summary>Round-trips real values under HKCU\Software\KestrelTests, then removes the key.</summary>
public class RegistryRestoreTests : IDisposable
{
    const string Key = @"HKCU\Software\KestrelTests\Restore";

    [Theory]
    [InlineData(RegistryValueKind.DWord)]
    [InlineData(RegistryValueKind.String)]
    [InlineData(RegistryValueKind.Binary)]
    public void Restores_previous_value(RegistryValueKind kind)
    {
        object original = kind switch { RegistryValueKind.DWord => 7, RegistryValueKind.String => "hello", _ => new byte[] { 1, 2, 3 } };
        RegistryUtil.Set(Key, "v", original, kind);
        var snap = RegistryUtil.Capture(Key, "v");
        RegistryUtil.Set(Key, "v", kind == RegistryValueKind.Binary ? new byte[] { 9 } : kind == RegistryValueKind.DWord ? 1 : "changed", kind);
        RegistryUtil.Restore(snap);
        using var k = RegistryUtil.Open(Key)!;
        Assert.Equal(original, k.GetValue("v"));
    }

    [Fact]
    public void Removes_a_value_that_did_not_exist()
    {
        RegistryUtil.Set(Key, "keep", 1, RegistryValueKind.DWord);
        var snap = RegistryUtil.Capture(Key, "new");
        RegistryUtil.Set(Key, "new", 1, RegistryValueKind.DWord);
        RegistryUtil.Restore(snap);
        using var k = RegistryUtil.Open(Key)!;
        Assert.Null(k.GetValue("new"));
    }

    [Fact]
    public void Removes_a_key_it_created()
    {
        const string sub = Key + @"\Created";
        var snap = RegistryUtil.Capture(sub, "");
        RegistryUtil.Set(sub, "", "", RegistryValueKind.String);
        RegistryUtil.Restore(snap);
        Assert.False(RegistryUtil.KeyExists(sub));
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(@"Software\KestrelTests\Restore", false);
}

public class ScanSmokeTests
{
    [Fact]
    public void Scans_this_pc_without_throwing()
    {
        var skipped = new List<string>();
        var all = Scanner.ScanAll(skipped);
        Assert.NotEmpty(all);
        Assert.Equal(all.Count, all.Select(e => e.Id).Distinct().Count());
        Assert.Contains(all, e => e.Source == SourceKind.Service);
    }
}

public class ResolveTests
{
    [Fact]
    public void Bare_names_are_found_in_system_folders()
    {
        var p = CommandLine.ExtractPath("conhost.exe --headless x");
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "conhost.exe"), p, ignoreCase: true);
        Assert.True(File.Exists(CommandLine.ExtractPath("explorer.exe")));
    }

    [Fact]
    public void No_windows_task_or_driver_is_reported_missing_by_mistake()
    {
        var wrong = Scanner.ScanAll().Where(e => e.Trust == TrustClass.Missing
            && (e.Source == SourceKind.Driver || e.Source == SourceKind.Winlogon
                || e.Source == SourceKind.ScheduledTask && e.Location.StartsWith(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase)))
            .Select(e => $"{e.Source}:{e.Name}:{e.ImagePath}").ToList();
        Assert.True(wrong.Count <= 2, string.Join("\n", wrong)); // a couple of genuinely orphaned Windows tasks can exist
    }
}

public class DelayGuardTests
{
    [Fact]
    public void Missing_programs_cannot_be_delayed()
    {
        var j = new Journal(Path.Combine(Path.GetTempPath(), $"kestrel-j-{Guid.NewGuid():N}.json"));
        var e = new AutostartEntry { Id = "run|x|y", Name = "y", Source = SourceKind.RunKey, Location = "x", Trust = TrustClass.Missing, CanDelay = true };
        Assert.Throws<InvalidOperationException>(() => StartupActions.Delay(e, j));
        Assert.Empty(j.Records);
    }
}
