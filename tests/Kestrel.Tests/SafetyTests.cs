using System.Diagnostics;
using Kestrel.Core;
using Kestrel.Core.Apps;
using Kestrel.Core.Care;
using Kestrel.Core.Cleanup;
using Kestrel.Core.History;
using Microsoft.Win32;

namespace Kestrel.Tests;

/// <summary>Failure paths of the changes that touch the system: backups, History, the admin task, clean-up.</summary>
public class SafetyTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kestrel-safety-" + Guid.NewGuid().ToString("N"));
    const string Key = @"HKCU\Software\KestrelTests\Safety";

    public SafetyTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\KestrelTests\Safety", false);
    }

    [Fact]
    public void Backup_is_a_real_export_of_that_key()
    {
        RegistryUtil.Set(Key, "v", 1, RegistryValueKind.DWord);
        var file = RegistryBackup.Export(Key);
        try
        {
            Assert.True(RegistryBackup.IsValid(file, Key));
            Assert.False(RegistryBackup.IsValid(file, @"HKCU\Software\SomethingElse"));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Backup_of_a_missing_key_fails_and_leaves_nothing()
    {
        Assert.Throws<IOException>(() => RegistryBackup.Export(@"HKCU\Software\KestrelTests\NoSuchKey-" + Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public void Empty_or_foreign_files_are_not_backups()
    {
        var empty = Path.Combine(_dir, "empty.reg");
        File.WriteAllText(empty, "");
        Assert.False(RegistryBackup.IsValid(empty, Key));
        var other = Path.Combine(_dir, "other.reg");
        File.WriteAllText(other, "hello, this is not a registry export at all\r\n[HKEY_CURRENT_USER\\Software\\KestrelTests\\Safety]");
        Assert.False(RegistryBackup.IsValid(other, Key));
    }

    [Fact]
    public void Undo_refuses_a_backup_changed_after_it_was_made()
    {
        RegistryUtil.Set(Key, "v", 1, RegistryValueKind.DWord);
        var j = new Journal(Path.Combine(_dir, "j.json"));
        var (n, _) = RegistryCare.Fix([new RegistryFinding("test", Key, null, "t", "e", false)], j);
        Assert.Equal(1, n);
        var rec = j.Records.Single();
        Assert.Equal(64, rec.Data["sha256"]!.Length);
        File.AppendAllText(rec.Data["file"]!, "\r\n[HKEY_CURRENT_USER\\Software\\Planted]\r\n");
        try
        {
            Assert.Throws<InvalidOperationException>(() => Undo.Record(rec, j));
            Assert.False(rec.Undone);
        }
        finally { File.Delete(rec.Data["file"]!); }
    }

    [Fact]
    public void A_backup_with_any_other_key_in_it_is_refused()
    {
        RegistryUtil.Set(Key, "v", 1, RegistryValueKind.DWord);
        var j = new Journal(Path.Combine(_dir, "j2.json"));
        RegistryCare.Fix([new RegistryFinding("test", Key, null, "t", "e", false)], j);
        var rec = j.Records.Single();
        try
        {
            Assert.True(RegistryBackup.OnlyUnder(rec.Data["file"]!, Key));
            // Planted after the fact, with the checksum recomputed so only the content check can catch it.
            File.AppendAllText(rec.Data["file"]!, "\r\n[HKEY_LOCAL_MACHINE\\Software\\Planted]\r\n\"x\"=dword:00000001\r\n", System.Text.Encoding.Unicode);
            Assert.False(RegistryBackup.OnlyUnder(rec.Data["file"]!, Key));
            rec.Data["sha256"] = RegistryBackup.Hash(rec.Data["file"]!);
            Assert.Throws<InvalidOperationException>(() => Undo.Record(rec, j));
            Assert.False(rec.Undone);
        }
        finally { File.Delete(rec.Data["file"]!); }
    }

    [Fact]
    public void Two_processes_writing_one_journal_keep_both_records()
    {
        var path = Path.Combine(_dir, "shared.json");
        var gui = new Journal(path);
        var weekly = new Journal(path); // the weekly clean-up, opened before the window wrote anything
        gui.Add(new ChangeRecord { Title = "from the window", Kind = "regvalue" });
        weekly.Add(new ChangeRecord { Title = "from the weekly run", Kind = "cleanup", CanUndo = false });
        gui.Add(new ChangeRecord { Title = "window again", Kind = "regvalue" });
        var titles = new Journal(path).Records.Select(r => r.Title).ToList();
        Assert.Contains("from the window", titles);
        Assert.Contains("from the weekly run", titles);
        Assert.Contains("window again", titles);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void A_removed_record_does_not_come_back()
    {
        var path = Path.Combine(_dir, "removed.json");
        var j = new Journal(path);
        var r = j.Add(new ChangeRecord { Title = "failed", Kind = "regvalue" });
        j.Remove(r);
        j.Add(new ChangeRecord { Title = "next", Kind = "regvalue" });
        Assert.DoesNotContain(new Journal(path).Records, x => x.Title == "failed");
    }

    [Theory]
    [InlineData(new[] { "--via-admin-task", "--page", "startup" }, new[] { "--page", "startup" })]
    [InlineData(new[] { "--via-admin-task", "--maintain" }, new string[0])]
    [InlineData(new[] { "--via-admin-task", "--uninstall", "--page", "care" }, new[] { "--page", "care" })]
    [InlineData(new[] { "--via-admin-task", "--page", "..\\x" }, new string[0])]
    [InlineData(new[] { "--via-admin-task", "--enable-admin-task" }, new string[0])]
    [InlineData(new[] { "--maintain" }, new[] { "--maintain" })] // not from the task: the normal switches
    public void Admin_task_runs_may_only_open_a_page(string[] given, string[] kept) =>
        Assert.Equal(kept, AdminTask.FromTask(given));

    [Fact]
    public void A_folder_swapped_for_a_junction_after_the_scan_is_not_followed()
    {
        var root = Path.Combine(_dir, "root");
        var outside = Path.Combine(_dir, "outside");
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(root, "sub", "a.tmp"), "x");
        File.WriteAllText(Path.Combine(outside, "a.tmp"), "precious");
        var scanned = new FileInfo(Path.Combine(root, "sub", "a.tmp"));
        Assert.True(CleanupScanner.StillUnder(root, scanned));

        Directory.Delete(Path.Combine(root, "sub"), true);
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(root, "sub")}\" \"{outside}\"") { CreateNoWindow = true, UseShellExecute = false })!) p.WaitForExit();
        if (!Directory.Exists(Path.Combine(root, "sub"))) return; // junctions not available here
        Assert.False(CleanupScanner.StillUnder(root, scanned));
        Directory.Delete(Path.Combine(root, "sub")); // removes the link only
        Assert.True(File.Exists(Path.Combine(outside, "a.tmp")));
    }

    [Fact]
    public void Offline_site_data_needs_a_look_first()
    {
        var f = Path.Combine(_dir, "Service Worker", "CacheStorage", "x.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, "data");
        var g = FileGroups.Judge(new FileGroup("Chrome · offline", _dir, [new FileInfo(f)]), DateTime.Now);
        Assert.False(g.Safe);
    }
}
