using Kestrel.Core;
using Kestrel.Core.Boot;

namespace Kestrel.Tests;

public class BootParserTests
{
    static string Event(string data) => $"""
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><EventID>100</EventID></System>
        <EventData>{data}</EventData></Event>
        """;

    [Fact]
    public void Reads_boot_summary()
    {
        var b = BootHistory.ParseBoot(Event("""
            <Data Name="BootTime">67404</Data><Data Name="MainPathBootTime">21000</Data>
            <Data Name="BootPostBootTime">46404</Data><Data Name="IsDegradation">false</Data>
            """), DateTime.Now)!;
        Assert.Equal(67404, b.TotalMs);
        Assert.Equal(21000, b.MainPathMs);
        Assert.False(b.Degraded);
    }

    [Fact]
    public void Ignores_empty_summary() => Assert.Null(BootHistory.ParseBoot(Event("<Data Name=\"BootTime\">0</Data>"), DateTime.Now));

    [Fact]
    public void Reads_culprit()
    {
        var c = BootHistory.ParseCulprit(101, Event("""
            <Data Name="Name">steam.exe</Data><Data Name="FriendlyName">Steam</Data>
            <Data Name="TotalTime">4200</Data><Data Name="DegradationTime">3100</Data>
            """))!;
        Assert.Equal(("steam.exe", "Steam", CulpritKind.App, 4200d, 3100d), (c.Name, c.FriendlyName, c.Kind, c.TotalMs, c.DegradationMs));
    }

    [Fact]
    public void Ranking_weights_frequency_and_cost()
    {
        var a = new BootRecord(); a.Culprits.Add(new("a.exe", "A", CulpritKind.App, 1000, 1000));
        var b = new BootRecord(); b.Culprits.Add(new("a.exe", "A", CulpritKind.App, 1000, 1000)); b.Culprits.Add(new("b.exe", "B", CulpritKind.App, 1500, 1500));
        var r = new BootReport { Boots = [a, b] }.Ranking();
        Assert.Equal("a.exe", r[0].Name);
        Assert.Equal(2, r[0].Count);
    }

    [Fact]
    public void Median_ignores_outliers()
    {
        Assert.Equal(36_000, BootStats.Median([30_000, 35_000, 40_000, 600_000, 34_000, 36_000, 900_000]) , 0);
        Assert.Equal(0, BootStats.Median([]));
    }

    [Fact]
    public void Sign_in_wait_is_not_boot_time()
    {
        var waited = new BootRecord { Time = DateTime.Now, TotalMs = 1_600_000, Approximate = true }; // 26.7 min at the lock screen
        var fine = new BootRecord { Time = DateTime.Now.AddDays(-1), TotalMs = 45_000, Approximate = true };
        var detailed = new BootRecord { Time = DateTime.Now.AddDays(-2), TotalMs = 400_000 };
        var r = new BootReport { Boots = [waited, fine, detailed] };
        Assert.True(waited.WaitedAtSignIn);
        Assert.False(detailed.WaitedAtSignIn); // Windows' own measurement is trusted even when slow
        Assert.Same(fine, r.LastMeasured);
        Assert.Equal(2, r.Measured.Count());
    }

    [Fact]
    public void Reads_this_pc_without_throwing() => _ = BootHistory.Read(5);
}

public class HealthTests
{
    [Fact]
    public void Healthy_pc_scores_100()
    {
        var (score, f) = Health.Score(new HealthInput { LastBootMs = 20_000, SystemDriveFree = 500L << 30, SystemDriveSize = 1000L << 30, StartupAppsOn = 5 });
        Assert.Equal(100, score);
        Assert.All(f, x => Assert.Equal(Severity.Good, x.Severity));
    }

    [Fact]
    public void Every_deduction_has_a_reason()
    {
        var (score, f) = Health.Score(new HealthInput
        {
            LastBootMs = 150_000, SystemDriveFree = 20L << 30, SystemDriveSize = 1000L << 30,
            StartupAppsOn = 40, Leftovers = 5, Suspicious = 1, UnexpectedShutdowns30d = 9, Reclaimable = 20L << 30,
        });
        Assert.Equal(100 - f.Sum(x => x.Penalty), Math.Max(score, 100 - f.Sum(x => x.Penalty)));
        Assert.True(score < 55);
        Assert.All(f, x => Assert.False(string.IsNullOrWhiteSpace(x.Title)));
        Assert.Equal(f.OrderByDescending(x => x.Penalty).Select(x => x.Key), f.Select(x => x.Key));
    }

    [Fact]
    public void Score_never_goes_below_zero()
    {
        var (score, _) = Health.Score(new HealthInput { LastBootMs = 1e7, SystemDriveFree = 1, SystemDriveSize = 1000, StartupAppsOn = 99, Leftovers = 99, Suspicious = 9, UnexpectedShutdowns30d = 99, Reclaimable = long.MaxValue / 2 });
        Assert.InRange(score, 0, 100);
    }
}

public class UpdateTests
{
    [Theory]
    [InlineData("v1.0", "1.0.0")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v2", "2.0.0")]
    public void Parses_tags(string tag, string expected) => Assert.Equal(Version.Parse(expected), Updates.Parse(tag));

    [Fact]
    public async Task Daily_check_respects_the_off_switch()
    {
        var before = Updates.AutoCheck;
        try
        {
            Updates.AutoCheck = false;
            Assert.False(Updates.AutoCheck);
            Assert.Null(await Updates.DailyCheck()); // no network call when off
        }
        finally { Updates.AutoCheck = before; }
    }

    [Fact]
    public async Task Only_installs_from_this_repository()
    {
        var fake = new Updates.Release(new Version(9, 9, 9), "https://example.com", "https://example.com/Kestrel-Setup-9.9.9.exe");
        Assert.False(await Updates.InstallAsync(fake));
    }

    [Fact]
    public void Compares_ignoring_revision()
    {
        Assert.True(Updates.IsNewer(new Version(1, 1, 0), new Version(1, 0, 0, 0)));
        Assert.False(Updates.IsNewer(new Version(1, 0, 0), new Version(1, 0, 0, 0)));
    }
}

public class MemoryTests
{
    const ulong G = 1UL << 30;

    [Theory]
    [InlineData(16, 8, 10, 30, Kestrel.Core.Memory.MemoryPressure.Relaxed)]
    [InlineData(16, 2.5, 10, 30, Kestrel.Core.Memory.MemoryPressure.Busy)]
    [InlineData(16, 1, 10, 30, Kestrel.Core.Memory.MemoryPressure.Tight)]
    [InlineData(16, 8, 28, 30, Kestrel.Core.Memory.MemoryPressure.Tight)] // page file nearly full
    public void Judges_pressure_from_available_not_free(double total, double avail, double commit, double limit, Kestrel.Core.Memory.MemoryPressure expected) =>
        Assert.Equal(expected, Kestrel.Core.Memory.MemoryInfo.Judge((ulong)(total * G), (ulong)(avail * G), (ulong)(commit * G), (ulong)(limit * G)));

    [Fact]
    public void Reads_this_pc()
    {
        var m = Kestrel.Core.Memory.MemoryInfo.Read();
        Assert.True(m.Total > 0 && m.Available <= m.Total);
        Assert.DoesNotContain(Kestrel.Core.Memory.MemoryInfo.TopPrograms(), p => p.Name.Equals("explorer", StringComparison.OrdinalIgnoreCase));
    }
}
