using Kestrel.Core;
using Kestrel.Core.Apps;
using Microsoft.Win32;

namespace Kestrel.Tests;

/// <summary>The evidence score for leftovers (after Bulk Crap Uninstaller's confidence model) and the key scanner.</summary>
public class LeftoverEvidenceTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kestrel-ev-" + Guid.NewGuid().ToString("N"));
    public LeftoverEvidenceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } Registry.CurrentUser.DeleteSubKeyTree(@"Software\KestrelEvidenceTest", false); }

    [Fact]
    public void An_empty_folder_with_the_exact_name_is_preselected() =>
        Assert.Equal(Confidence.High, Leftovers.Weigh(_dir, Confidence.High, false)!.Level);

    [Fact]
    public void Programs_inside_lower_the_score()
    {
        File.WriteAllText(Path.Combine(_dir, "tool.exe"), "x");
        var w = Leftovers.Weigh(_dir, Confidence.High, false)!;
        Assert.Equal(Confidence.Low, w.Level); // shown, not ticked
        Assert.Contains("program", w.Why);
    }

    [Fact]
    public void A_weak_name_with_programs_and_a_similar_app_is_not_offered()
    {
        File.WriteAllText(Path.Combine(_dir, "tool.exe"), "x");
        Assert.Null(Leftovers.Weigh(_dir, Confidence.Low, similarAppInstalled: true));
    }

    [Fact]
    public void Keys_pointing_into_the_install_folder_are_found()
    {
        var install = Path.Combine(_dir, "App");
        RegistryUtil.Set(@"HKCU\Software\KestrelEvidenceTest\Settings", "Path", Path.Combine(install, "app.exe"), RegistryValueKind.String);
        RegistryUtil.Set(@"HKCU\Software\KestrelEvidenceTest\Other", "Path", @"C:\Elsewhere\x.exe", RegistryValueKind.String);
        var keys = Leftovers.KeysPointingInto(install);
        Assert.Contains(@"HKCU\Software\KestrelEvidenceTest\Settings", keys);
        Assert.DoesNotContain(@"HKCU\Software\KestrelEvidenceTest\Other", keys);
        Assert.DoesNotContain(@"HKCU\Software\KestrelEvidenceTest", keys); // never the parent
    }

    [Fact]
    public void Protected_folders_never_yield_keys() =>
        Assert.Empty(Leftovers.KeysPointingInto(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
}
