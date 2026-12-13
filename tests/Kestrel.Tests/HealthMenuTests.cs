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
