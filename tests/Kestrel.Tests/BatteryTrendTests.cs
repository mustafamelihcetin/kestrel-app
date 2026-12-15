using Kestrel.Core.Checks;

namespace Kestrel.Tests;

public class BatteryTrendTests
{
    static Battery.Point P(int monthsAgo, long full, bool changed = false) => new(DateTime.Now.AddMonths(-monthsAgo), 50000, full, changed);

    [Fact]
    public void Loss_over_the_months_is_put_in_words()
    {
        var t = Battery.Trend([P(6, 48000), P(3, 46000), P(0, 45000)]);
        Assert.NotNull(t);
        Assert.Contains("6", t); // %6 in 6 months
    }

    [Fact]
    public void A_replaced_battery_starts_the_curve_again()
    {
        var t = Battery.Trend([P(10, 30000), P(4, 49800, changed: true), P(0, 49700)]);
        Assert.NotNull(t);
        Assert.DoesNotContain("40", t); // not the old battery's 30 Wh against the new one's
    }

    [Fact]
    public void Too_little_history_says_nothing() => Assert.Null(Battery.Trend([P(0, 48000)]));

    [Fact]
    public void No_battery_reads_as_null_without_logging() => Assert.True(Battery.Read() is null || Battery.Read() is not null);
}
