using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.History;
using Kestrel.Core.Tweaks;
using Microsoft.Win32;

namespace Kestrel.Tests;

public class TweakTests : IDisposable
{
    const string Key = @"HKCU\Software\KestrelTests\Tweak";
    readonly string _journal = Path.Combine(Path.GetTempPath(), $"kestrel-j-{Guid.NewGuid():N}.json");

    Tweak Probe() => new()
    {
        Id = "probe", Category = TweakCategory.Privacy, Name = "Probe", Description = "d",
        Values = [new(Key, "A", RegistryValueKind.DWord, 0), new(Key, "B", RegistryValueKind.String, "x")],
    };

    [Fact]
    public void Apply_then_undo_puts_back_exact_previous_state()
    {
        RegistryUtil.Set(Key, "A", 1, RegistryValueKind.DWord); // B does not exist
        var j = new Journal(_journal);
        var t = Probe();
        Assert.False(t.IsApplied());
        t.Apply(j);
        Assert.True(t.IsApplied());
        Undo.Group(t.AppliedGroup(j)!, j);
        using var k = RegistryUtil.Open(Key)!;
        Assert.Equal(1, k.GetValue("A"));
        Assert.Null(k.GetValue("B"));
        Assert.Null(t.AppliedGroup(j));
    }

    [Fact]
    public void A_setting_Windows_put_back_is_noticed_but_not_one_the_user_reset()
    {
        var j = new Journal(_journal);
        var t = Probe();
        t.Apply(j);
        Assert.False(t.WasTurnedBack(j));
        RegistryUtil.Set(Key, "A", 1, RegistryValueKind.DWord);      // "Windows update" changes it back
        Assert.True(t.WasTurnedBack(j));
        t.ResetToDefault(j);                                         // the user turns it off in Kestrel
        Assert.False(t.WasTurnedBack(j));
    }

    [Fact]
    public void Undo_removes_keys_the_tweak_created()
    {
        var t = new Tweak
        {
            Id = "probe-new", Category = TweakCategory.Privacy, Name = "P", Description = "d",
            Values = [new(Key + @"\New\Deep", "V", RegistryValueKind.DWord, 1)],
        };
        var j = new Journal(_journal);
        t.Apply(j);
        Undo.Group(t.AppliedGroup(j)!, j);
        Assert.False(RegistryUtil.KeyExists(Key + @"\New\Deep"));
    }

    [Fact]
    public void A_tweak_set_outside_Kestrel_can_be_reset_and_undone()
    {
        RegistryUtil.Set(Key, "A", 0, RegistryValueKind.DWord);
        RegistryUtil.Set(Key, "B", "x", RegistryValueKind.String);
        var j = new Journal(_journal);
        var t = Probe();
        Assert.True(t.IsApplied());
        Assert.Null(t.AppliedGroup(j));
        t.ResetToDefault(j);
        Assert.False(t.IsApplied());
        Undo.Group(j.Records[0].Group!, j);
        Assert.True(t.IsApplied());
    }

    [Fact]
    public void Catalog_is_well_formed()
    {
        var all = Catalog.All();
        Assert.Equal(all.Count, all.Select(t => t.Id).Distinct().Count());
        foreach (var t in all)
        {
            Assert.NotEmpty(t.Values);
            Assert.False(string.IsNullOrWhiteSpace(t.Description));
            Assert.Equal(t.NeedsAdmin, t.Values.Any(v => v.Key.StartsWith("HKLM")));
        }
    }

    [Fact]
    public void Catalog_reads_without_throwing() { foreach (var t in Catalog.All()) _ = t.IsApplied(); }

    [Theory]
    [InlineData(@"C:\Program Files\Kestrel\Kestrel.exe", true)]
    [InlineData(@"C:\Program Files (x86)\Kestrel\Kestrel.exe", true)]
    [InlineData(@"C:\Users\x\AppData\Local\Programs\Kestrel\Kestrel.exe", false)]
    [InlineData(@"C:\Program Files Evil\Kestrel.exe", false)]
    [InlineData(null, false)]
    public void No_prompt_admin_only_from_protected_folders(string? exe, bool safe) =>
        Assert.Equal(safe, AdminTask.IsSafeLocation(exe));

    [Fact]
    public void Scheduled_tasks_round_trip()
    {
        // Its own task name: the user's real "Kestrel startup watch" is never created, changed or deleted by a test.
        const string name = "Kestrel test task (safe to delete)";
        var exe = @"C:\Windows\System32\notepad.exe";
        Automation.SetWatch(true, exe, name);
        try { Assert.True(Automation.IsOn(name)); }
        finally { Automation.SetWatch(false, exe, name); }
        Assert.False(Automation.IsOn(name));
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\KestrelTests\Tweak", false);
        File.Delete(_journal);
    }
}
