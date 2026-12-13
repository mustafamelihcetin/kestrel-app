using Kestrel.Core.Checks;
using Kestrel.Core.ContextMenu;
using Kestrel.Core.History;
using Microsoft.Win32;

namespace Kestrel.Tests;

public class ContextMenuTests : IDisposable
{
    const string Root = @"Software\KestrelTests\Menu";
    readonly string _journal = Path.Combine(Path.GetTempPath(), $"kestrel-menu-{Guid.NewGuid():N}.json");

    public void Dispose() { Registry.CurrentUser.DeleteSubKeyTree(Root, false); File.Delete(_journal); }

    [Fact]
    public void Hiding_a_command_sets_LegacyDisable_and_undo_removes_it()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Root + @"\shell\demo")) k.SetValue(null, "Demo");
        var key = @"HKCU\" + Root + @"\shell\demo";
        var e = new MenuEntry { Id = "verb:demo", Name = "Demo", IsHandler = false, Program = "demo.exe" };
        e.Keys.Add(key);
        var j = new Journal(_journal);

        ContextMenus.Set(e, false, j);
        using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\shell\demo")) Assert.NotNull(k!.GetValue("LegacyDisable"));

        Undo.Group(j.Records.Last().Group!, j);
        using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\shell\demo")) Assert.Null(k!.GetValue("LegacyDisable"));
    }

    [Fact]
    public void Scan_finds_only_programs_entries_and_never_throws()
    {
        var all = ContextMenus.Scan();
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.DoesNotContain(all, e => e.Program.StartsWith(win + "\\System32", StringComparison.OrdinalIgnoreCase));
    }
}

public class DiskVerdictTests
{
    static DiskInfo Disk(string health = "Healthy", int? wear = 5, int? temp = 40, long? errs = 0, string kind = "SSD") =>
        new("Test", kind, 1_000_000_000_000, health, wear, temp, 70, 1000, errs);

    [Fact] public void Healthy_disk_is_good() => Assert.Equal(HealthState.Good, Disk().Verdict().State);
    [Fact] public void Failing_disk_is_bad() => Assert.Equal(HealthState.Bad, Disk("Unhealthy").Verdict().State);
    [Fact] public void Read_errors_are_bad() => Assert.Equal(HealthState.Bad, Disk(errs: 3).Verdict().State);
    [Fact] public void Worn_out_disk_warns() => Assert.Equal(HealthState.Warn, Disk(wear: 95).Verdict().State);
    [Fact] public void Hot_hdd_warns() => Assert.Equal(HealthState.Warn, Disk(temp: 58, kind: "HDD").Verdict().State);
    [Fact] public void Reading_disks_never_throws() => Assert.NotNull(DiskHealth.Read());
}

public class SecurityCheckTests
{
    [Fact]
    public void Every_check_returns_a_line_even_without_admin()
    {
        var items = SecurityCheck.Run();
        Assert.Equal(6, items.Count);
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Detail)));
    }
}

public class MenuNameTests
{
    [Theory]
    [InlineData("DesktopContext Class", "DesktopContext")]
    [InlineData("PowerRename Shell Extension", "PowerRename")]
    [InlineData("NewPlus Shell Extension Win10", "NewPlus")]
    public void Developer_class_names_are_trimmed(string raw, string expected) =>
        Assert.Equal(expected, ContextMenus.Friendly(raw, @"C:\nope\missing.dll"));
}

public class BatteryTests
{
    [Fact] public void Healthy_battery_is_good() => Assert.Equal(HealthState.Good, Battery.Judge(50000, 46000, 120).State);
    [Fact] public void Worn_battery_warns() => Assert.Equal(HealthState.Warn, Battery.Judge(50000, 25000, 900).State);
    [Fact] public void Reading_never_throws() => Battery.Read();
}

public class DiskHistoryTests
{
    [Fact]
    public void Flags_new_errors_and_fast_wear()
    {
        var f = Path.GetTempFileName();
        try
        {
            var d0 = new Kestrel.Core.Checks.DiskInfo("D1", "SSD", 1L << 40, "Healthy", 20, 40, 70, 100, 0);
            Kestrel.Core.Checks.DiskHistory.Track([d0], new DateTime(2026, 1, 1), f);
            var r = Kestrel.Core.Checks.DiskHistory.Track([d0 with { Wear = 35, UncorrectedErrors = 3 }], new DateTime(2026, 2, 1), f)[0];
            Assert.Equal(31, r.Days); Assert.Equal(15, r.WearRise); Assert.Equal(3, r.NewErrors);
            Assert.Equal(Kestrel.Core.Checks.HealthState.Bad, r.Verdict().State);
            var ok = Kestrel.Core.Checks.DiskHistory.Track([d0 with { Wear = 35 }], new DateTime(2026, 2, 2), f)[0];
            Assert.Equal(Kestrel.Core.Checks.HealthState.Info, ok.Verdict().State);
        }
        finally { File.Delete(f); }
    }
}

public class BootMergeTests
{
    [Fact]
    public void Every_boot_listed_detailed_where_windows_measured_it()
    {
        var t = new DateTime(2026, 12, 13, 10, 0, 0);
        var approx = new List<Kestrel.Core.Boot.BootRecord>
        {
            new() { Time = t, TotalMs = 50000, Approximate = true },
            new() { Time = t.AddDays(-1), TotalMs = 40000, Approximate = true },
            new() { Time = t.AddDays(-200), TotalMs = 60000, Approximate = true },
        };
        var detailed = new List<Kestrel.Core.Boot.BootRecord> { new() { Time = t.AddDays(-200).AddMinutes(1), TotalMs = 36522 } };
        var m = Kestrel.Core.Boot.BootHistory.Merge(detailed, approx, 30);
        Assert.Equal(3, m.Count);
        Assert.Equal(t, m[0].Time);
        Assert.Equal(36522, m[2].TotalMs);
        Assert.False(m[2].Approximate);
    }
}
