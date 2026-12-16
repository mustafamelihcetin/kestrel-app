using System.Diagnostics;
using Kestrel.Core;
using Kestrel.Core.Apps;
using Kestrel.Core.Boot;
using Kestrel.Core.Cleanup;
using Kestrel.Core.History;
using Kestrel.Core.Startup;
using Kestrel.Core.Tweaks;
using Microsoft.Win32;

namespace Kestrel.Tests;

/// <summary>Machine-wide paths. They need admin, so they run in CI (GitHub's Windows runners are
/// elevated) and return early on a normal desktop session.</summary>
public class AdminTests : IDisposable
{
    readonly string _journal = Path.Combine(Path.GetTempPath(), $"kestrel-j-{Guid.NewGuid():N}.json");
    const string Svc = "KestrelProbeSvc";
    const string HklmKey = @"HKLM\Software\KestrelTests";
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly string _runName = "KestrelAdminProbe" + Guid.NewGuid().ToString("N")[..6];

    static bool Admin => Elevation.IsAdmin;

    [Fact]
    public void Admin_machine_tweak_applies_and_reverts()
    {
        if (!Admin) return;
        var t = new Tweak
        {
            Id = "admin-probe", Category = TweakCategory.Updates, Name = "p", Description = "d", NeedsAdmin = true,
            Values = [new(HklmKey + @"\Tweak", "V", RegistryValueKind.DWord, 1)],
        };
        var j = new Journal(_journal);
        t.Apply(j);
        Assert.True(t.IsApplied());
        Undo.Group(t.AppliedGroup(j)!, j);
        Assert.False(RegistryUtil.KeyExists(HklmKey + @"\Tweak"));
    }

    [Fact]
    public void Admin_machine_run_entry_disable_and_undo()
    {
        if (!Admin) return;
        using (var k = Registry.LocalMachine.CreateSubKey(Run)) k.SetValue(_runName, @"""C:\Windows\System32\notepad.exe""");
        var j = new Journal(_journal);
        var e = Scanner.ScanRunKeys().Single(x => x.Name == _runName && x.MachineWide);
        StartupActions.Disable(e, j);
        Assert.Equal(EntryState.Disabled, Scanner.ScanRunKeys().Single(x => x.Name == _runName && x.MachineWide).State);
        Undo.Group(j.Records.Last().Group!, j);
        Assert.Equal(EntryState.Enabled, Scanner.ScanRunKeys().Single(x => x.Name == _runName && x.MachineWide).State);
    }

    [Fact]
    public void Admin_service_disable_delay_and_back()
    {
        if (!Admin) return;
        Sc($"create {Svc} binPath= \"C:\\Windows\\System32\\notepad.exe\" start= auto DisplayName= \"Kestrel probe\"");
        var j = new Journal(_journal);
        AutostartEntry Find(HashSet<string>? keep = null) => Scanner.ScanServices(false, keep).Single(x => x.Id == "service|" + Svc);

        var e = Find();
        StartupActions.Disable(e, j);
        var keep = new HashSet<string> { "service|" + Svc };
        Assert.Equal(EntryState.Disabled, Find(keep).State); // still listed, so it can be turned back on
        StartupActions.Enable(Find(keep), j);
        Assert.Equal(EntryState.Enabled, Find().State);

        StartupActions.Delay(Find(), j);
        Assert.Equal(EntryState.Delayed, Find().State);
        StartupActions.Enable(Find(), j); // "Start normally"
        Assert.Equal(EntryState.Enabled, Find().State);

        foreach (var g in j.Records.Select(r => r.Group).Distinct().Reverse().ToList()) Undo.Group(g!, j);
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Svc)!;
        Assert.Equal(2, k.GetValue("Start"));
    }

    [Fact]
    public void Admin_registry_fix_on_machine_key_and_undo()
    {
        if (!Admin) return;
        RegistryUtil.Set(HklmKey + @"\Orphan", "", @"C:\Gone\x.exe", RegistryValueKind.String);
        var j = new Journal(_journal);
        var (n, failed) = RegistryCare.Fix([new RegistryFinding("t", HklmKey + @"\Orphan", null, "t", "e", true)], j);
        Assert.Equal(1, n);
        Assert.Empty(failed);
        Assert.False(RegistryUtil.KeyExists(HklmKey + @"\Orphan"));
        Undo.Record(j.Records.Single(), j);
        Assert.True(RegistryUtil.KeyExists(HklmKey + @"\Orphan"));
    }

    [Fact]
    public void Admin_reads_detailed_boot_log_and_windows_temp()
    {
        if (!Admin) return;
        _ = BootHistory.Read(3); // must not throw with access to the admin-only log
        var s = CleanupScanner.Scan(Rules.All().Single(r => r.Id == "windows-temp"));
        Assert.False(s.Denied);
    }

    [Fact]
    public void Admin_no_prompt_task_registers_and_removes()
    {
        // The task has one fixed name: if the user has turned it on, the test must not replace or delete it.
        if (!Admin || Kestrel.Core.Care.AdminTask.IsOn) return;
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KestrelProbe", "Kestrel.exe");
        Kestrel.Core.Care.AdminTask.Enable(exe);
        try
        {
            Assert.True(Kestrel.Core.Care.AdminTask.IsOn);
            Assert.Equal(exe, TaskSource.ExecPath("\\" + Kestrel.Core.Care.AdminTask.Name));
            // The running test host is not that exe, so it must refuse to hand over.
            Assert.False(Kestrel.Core.Care.AdminTask.TryRun("--page care"));
        }
        finally { Kestrel.Core.Care.AdminTask.Disable(); }
        Assert.False(Kestrel.Core.Care.AdminTask.IsOn);
    }

    static void Sc(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("sc.exe", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        p.WaitForExit();
    }

    public void Dispose()
    {
        if (!Admin) { File.Delete(_journal); return; }
        Sc($"delete {Svc}");
        using (var k = Registry.LocalMachine.OpenSubKey(Run, true)) k?.DeleteValue(_runName, false);
        using (var a = Registry.LocalMachine.OpenSubKey(StartupApproved.UserKey + @"\Run", true)) a?.DeleteValue(_runName, false);
        Registry.LocalMachine.DeleteSubKeyTree(@"Software\KestrelTests", false);
        File.Delete(_journal);
    }
}

public class StoreTests
{
    [Fact]
    public void A_Store_copy_is_never_a_safe_place_for_the_admin_task() =>
        Assert.False(Kestrel.Core.Care.AdminTask.IsSafeLocation(@"C:\Program Files\WindowsApps\Malthen.KestrelPCCare_1.5.4.0_x64__astj6bzm6q528\Kestrel.exe"));
}

public class MenuAdminTests
{
    [Fact]
    public void Hiding_a_shell_extension_blocks_it_and_undo_unblocks()
    {
        if (!Kestrel.Core.Elevation.IsAdmin) return;
        var journal = Path.Combine(Path.GetTempPath(), $"kestrel-menuadmin-{Guid.NewGuid():N}.json");
        var clsid = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
        var e = new Kestrel.Core.ContextMenu.MenuEntry { Id = "clsid:" + clsid, Name = "Test", IsHandler = true, Program = "x.dll", NeedsAdmin = true };
        e.Keys.Add(clsid);
        var j = new Kestrel.Core.History.Journal(journal);
        try
        {
            Kestrel.Core.ContextMenu.ContextMenus.Set(e, false, j);
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked"))
                Assert.NotNull(k!.GetValue(clsid));
            Kestrel.Core.History.Undo.Group(j.Records.Last().Group!, j);
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked"))
                Assert.Null(k?.GetValue(clsid));
        }
        finally { File.Delete(journal); }
    }
}

public class OldCopyTests
{
    const string PfExe = @"C:\Program Files\Kestrel\Kestrel.exe";
    const string NoKey = @"HKCU\Software\KestrelTestNoSuchKey_9x";

    [Fact]
    public void Removes_orphaned_kestrel_folder_only()
    {
        var d = Directory.CreateTempSubdirectory("kold").FullName;
        File.WriteAllText(Path.Combine(d, "Kestrel.exe"), "");
        Kestrel.Core.Care.SelfHeal.RemoveOldUserCopy(PfExe, d, NoKey);
        Assert.False(Directory.Exists(d));
    }

    [Fact]
    public void Keeps_unrelated_folder_and_non_program_files_runs()
    {
        var d = Directory.CreateTempSubdirectory("kold").FullName;
        try
        {
            File.WriteAllText(Path.Combine(d, "other.txt"), "");
            Kestrel.Core.Care.SelfHeal.RemoveOldUserCopy(PfExe, d, NoKey);
            Assert.True(Directory.Exists(d));
            File.WriteAllText(Path.Combine(d, "Kestrel.exe"), "");
            Kestrel.Core.Care.SelfHeal.RemoveOldUserCopy(@"C:\Users\x\AppData\Local\Programs\Kestrel\Kestrel.exe", d, NoKey);
            Assert.True(Directory.Exists(d));
        }
        finally { Directory.Delete(d, true); }
    }
}
