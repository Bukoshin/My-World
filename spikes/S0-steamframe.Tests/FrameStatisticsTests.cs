using S0SteamFrame;
using Xunit;

public class FrameStatisticsTests
{
    [Fact]
    public void BudgetAt90FpsIs11_11Ms()
    {
        Assert.Equal(11.111, new FrameStatistics(90).BudgetMs, 3);
    }

    [Fact]
    public void PercentilesUseNearestRank()
    {
        var stats = new FrameStatistics(90);
        for (var i = 1; i <= 100; i++) stats.AddFrame(i);

        Assert.Equal(50, stats.Percentile(50));
        Assert.Equal(95, stats.Percentile(95));
        Assert.Equal(99, stats.Percentile(99));
        Assert.Equal(100, stats.Percentile(100));
        Assert.Equal(100, stats.Max);
    }

    [Fact]
    public void CountsFramesOverBudget()
    {
        var stats = new FrameStatistics(90);
        stats.AddFrame(11.0);
        stats.AddFrame(11.111);
        stats.AddFrame(11.2);
        stats.AddFrame(25.0);

        Assert.Equal(2, stats.FramesOverBudget);
    }

    [Fact]
    public void EmptyStatisticsReturnNaN()
    {
        var stats = new FrameStatistics(90);
        Assert.True(double.IsNaN(stats.Percentile(99)));
        Assert.True(double.IsNaN(stats.Max));
    }

    [Fact]
    public void CsvUsesInvariantCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var stats = new FrameStatistics(90);
            stats.AddFrame(11.5);
            Assert.Equal("frame,ms\n0,11.500\n", stats.ToCsv());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
