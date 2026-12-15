using Kestrel.Core.Checks;
using Xunit;

namespace Kestrel.Tests;

public class TimelineTests
{
    [Theory]
    [InlineData("9NBLGGH4NNS1-Microsoft.WindowsCalculator", "Microsoft.WindowsCalculator")]
    [InlineData("2026-12 Cumulative Update (KB5050000)", "2026-12 Cumulative Update (KB5050000)")]
    [InlineData(null, "")]
    public void Short_strips_store_ids(string? input, string expected) => Assert.Equal(expected, Timeline.Short(input));

    [Fact]
    public void Read_runs_and_stays_bounded()
    {
        var list = Timeline.Read(7);
        Assert.True(list.Count <= 400);
        Assert.DoesNotContain(list, m => m.Text.Contains("KB2267602"));
    }
}
