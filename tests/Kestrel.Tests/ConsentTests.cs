using Kestrel.Core;
using Kestrel.Core.Care;

namespace Kestrel.Tests;

/// <summary>What the Microsoft Store requires of Kestrel and must not slip back: consent first, honest figures.</summary>
[Collection("AppDataRoot")]
public class ConsentTests
{
    static void WithFreshData(Action a)
    {
        var old = AppData.Root;
        AppData.Root = Path.Combine(Path.GetTempPath(), "kestrel-test-" + Guid.NewGuid().ToString("N"));
        try { a(); } finally { try { Directory.Delete(AppData.Root, true); } catch (IOException) { } AppData.Root = old; }
    }

    [Fact]
    public void Error_reports_are_off_until_the_user_says_yes() => WithFreshData(() =>
    {
        Assert.False(Prefs.CrashReports);
        Prefs.CrashReports = true;
        Assert.True(Prefs.CrashReports);
        Prefs.CrashReports = false;
        Assert.False(Prefs.CrashReports);
    });

    [Theory]
    [InlineData("memory", "memory")]
    [InlineData("--shot", null)]
    [InlineData(@"..\evil", null)]
    public void Page_request_carries_only_a_page_name_and_is_read_once(string given, string? taken) => WithFreshData(() =>
    {
        PageRequest.Write(given);
        Assert.Equal(taken, PageRequest.Take());
        Assert.Null(PageRequest.Take());
    });

    [Fact]
    public void Gpu_reading_is_plausible_or_absent()
    {
        if (Kestrel.Core.Checks.Gpu.Read() is not { } g) return;
        Assert.InRange(g.Busy, 0, 1);
        Assert.True(g.MemoryUsed >= 0);
    }
}
