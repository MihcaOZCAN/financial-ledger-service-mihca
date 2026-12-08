using FinancialLedger.Api;

namespace FinancialLedger.Tests.Unit;

public sealed class LedgerRulesTests
{
    [Theory]
    [InlineData(1.0000, true)]
    [InlineData(0.0001, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1.12345, false)]
    public void IsValidAmountEnforcesPositiveFourDecimalPrecision(decimal amount, bool expected)
    {
        Assert.Equal(expected, LedgerRules.IsValidAmount(amount));
    }

    [Fact]
    public void WeeklyReportUsesMondayToMondayUtcWindow()
    {
        var result = LedgerRules.GetReportWindow(
            "weekly",
            new DateTimeOffset(2026, 12, 4, 17, 25, 0, TimeSpan.FromHours(3)));

        Assert.NotNull(result);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero), result.Value.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), result.Value.EndUtc);
    }

    [Theory]
    [InlineData("daily", 1)]
    [InlineData("weekly", 7)]
    [InlineData("monthly", 31)]
    public void ReportWindowHasExpectedCalendarLength(string period, int days)
    {
        var result = LedgerRules.GetReportWindow(
            period,
            new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.NotNull(result);
        Assert.Equal(days, (result.Value.EndUtc - result.Value.StartUtc).Days);
    }
}
