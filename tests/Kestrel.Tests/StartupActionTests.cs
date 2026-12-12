using Kestrel.Core;
using Kestrel.Core.History;
using Kestrel.Core.Startup;
using Microsoft.Win32;

namespace Kestrel.Tests;

/// <summary>End to end on the real HKCU Run key and Task Scheduler with a harmless probe entry,
/// removed afterwards.</summary>
public class StartupActionTests : IDisposable
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly string _name = "KestrelProbe" + Guid.NewGuid().ToString("N")[..6];
    readonly string _journalPath = Path.Combine(Path.GetTempPath(), $"kestrel-j-{Guid.NewGuid():N}.json");

    public StartupActionTests()
    {
        using var k = Registry.CurrentUser.CreateSubKey(Run);
        k.SetValue(_name, @"""C:\Windows\System32\notepad.exe"" /probe");
    }

    AutostartEntry Probe() => Scanner.ScanRunKeys().Single(e => e.Name == _name);

    [Fact]
    public void Disable_then_undo_restores_the_flag()
    {
        var j = new Journal(_journalPath);
        var e = Probe();
        Assert.Equal(EntryState.Enabled, e.State);

        StartupActions.Disable(e, j);
        Assert.Equal(EntryState.Disabled, Probe().State);
        using (var k = Registry.CurrentUser.OpenSubKey(Run)!) Assert.NotNull(k.GetValue(_name)); // Run value untouched

        Undo.Group(j.Records.Last().Group!, j);
        Assert.Equal(EntryState.Enabled, Probe().State);
        using var a = Registry.CurrentUser.OpenSubKey(StartupApproved.UserKey + @"\Run")!;
        Assert.Null(a?.GetValue(_name)); // flag did not exist before, so it is gone again
    }

    [Fact]
    public void Delay_creates_a_logon_task_and_undo_removes_it()
    {
        var j = new Journal(_journalPath);
        var e = Probe();
        StartupActions.Delay(e, j, 45);
        var task = j.Records.Single(r => r.Kind == "task-created").Data["task"]!;
        Assert.True(TaskSource.Exists(task));
        Assert.Equal(EntryState.Disabled, Probe().State);
        var delayed = TaskSource.Scan().Single(t => t.Data["task"] == task);
        Assert.Equal(EntryState.Delayed, delayed.State);
        Assert.Equal(_name, delayed.Name);

        // Turning the delayed task "on" puts the original entry back.
        StartupActions.Enable(delayed, j);
        Assert.False(TaskSource.Exists(task));
        Assert.Equal(EntryState.Enabled, Probe().State);
    }

    public void Dispose()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Run, true)) k?.DeleteValue(_name, false);
        using (var a = Registry.CurrentUser.OpenSubKey(StartupApproved.UserKey + @"\Run", true)) a?.DeleteValue(_name, false);
        TaskSource.Delete("\\" + TaskSource.DelayPrefix + _name);
        File.Delete(_journalPath);
    }
}

public class LeftoverRemovalTests : IDisposable
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly string _name = "KestrelGone" + Guid.NewGuid().ToString("N")[..6];
    readonly string _journal = Path.Combine(Path.GetTempPath(), $"kestrel-j-{Guid.NewGuid():N}.json");

    [Fact]
    public void Removes_a_dead_run_entry_and_undo_brings_it_back()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Run)) k.SetValue(_name, @"""C:\Nowhere\gone.exe"" /x");
        var e = Scanner.ScanRunKeys().Single(x => x.Name == _name);
        Classifier.Fill(e);
        Assert.Equal(TrustClass.Missing, e.Trust);
        var j = new Journal(_journal);
        StartupActions.RemoveLeftover(e, j);
        Assert.DoesNotContain(Scanner.ScanRunKeys(), x => x.Name == _name);
        Undo.Group(j.Records[0].Group!, j);
        Assert.Contains(Scanner.ScanRunKeys(), x => x.Name == _name);
    }

    public void Dispose()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Run, true)) k?.DeleteValue(_name, false);
        File.Delete(_journal);
    }
}
