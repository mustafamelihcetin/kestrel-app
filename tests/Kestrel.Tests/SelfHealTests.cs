using Kestrel.Core.Care;
using Xunit;

namespace Kestrel.Tests;

public class SelfHealTests
{
    const string Alias = @"C:\Users\x\AppData\Local\Microsoft\WindowsApps\kestrel.exe";

    [Fact]
    public void Old_store_version_folder_is_repointed() =>
        Assert.True(SelfHeal.Stale(@"C:\Program Files\WindowsApps\Malthen.KestrelPCCare_1.13.0.0_x64__abc\Kestrel.exe", Alias));

    [Fact]
    public void Missing_copy_is_repointed() =>
        Assert.True(SelfHeal.Stale(@"C:\Nowhere\Kestrel\Kestrel.exe", Alias));

    [Fact]
    public void Another_copy_that_exists_is_left_alone()
    {
        // The setup copy next to a Store copy: both must keep their own entries.
        var other = Environment.ProcessPath!;
        Assert.False(SelfHeal.Stale(other, Alias));
    }

    [Fact]
    public void Same_target_or_none_is_left_alone()
    {
        Assert.False(SelfHeal.Stale(Alias, Alias));
        Assert.False(SelfHeal.Stale(null, Alias));
    }
}
