using Society.Application.Reporting;
using Xunit;

namespace Society.Tests.Reporting;

public sealed class FinancialReportTests
{
    private static FinancialReportQuery Query(FinancialReportKind kind) =>
        new(Guid.NewGuid(), kind, new DateOnly(2025, 4, 1), new DateOnly(2026, 3, 31));

    private static ReportAccountTotals Account(ReportAccountClass kind, decimal cd, decimal cc, decimal pd, decimal pc) =>
        new(Guid.NewGuid(), kind.ToString(), kind.ToString(), kind, cd, cc, pd, pc);

    [Fact]
    public void Calculate_BalanceSheet_IncludesUnclosedResultInEquity()
    {
        var data = new FinancialReportData(ComparisonAvailability.Available, [
            Account(ReportAccountClass.Asset, 150, 0, 110, 0),
            Account(ReportAccountClass.Liability, 0, 20, 0, 10),
            Account(ReportAccountClass.Equity, 0, 100, 0, 80),
            Account(ReportAccountClass.Income, 0, 50, 0, 30),
            Account(ReportAccountClass.Expense, 20, 0, 10, 0)]);
        var report = FinancialReportCalculator.Calculate(Query(FinancialReportKind.BalanceSheet), data);
        Assert.Equal(report.CurrentAssets, report.CurrentLiabilities + report.CurrentEquity);
        Assert.Equal(report.PreviousAssets, report.PreviousLiabilities + report.PreviousEquity);
        Assert.Equal(130m, report.CurrentEquity);
    }

    [Fact]
    public void Calculate_IncomeExpense_ComparesNetBalancesAndVariance()
    {
        var data = new FinancialReportData(ComparisonAvailability.Available, [
            Account(ReportAccountClass.Income, 5, 105, 0, 80),
            Account(ReportAccountClass.Expense, 40, 5, 20, 0),
            Account(ReportAccountClass.Asset, 65, 0, 60, 0)]);
        var report = FinancialReportCalculator.Calculate(Query(FinancialReportKind.IncomeExpense), data);
        Assert.Equal(65m, report.CurrentSurplus);
        Assert.Equal(60m, report.PreviousSurplus);
        Assert.Equal(20m, Assert.Single(report.Rows, r => r.Class == ReportAccountClass.Income).Variance);
        Assert.DoesNotContain(report.Rows, r => r.Class == ReportAccountClass.Asset);
    }

    [Theory]
    [InlineData(ComparisonAvailability.Unavailable)]
    [InlineData(ComparisonAvailability.NotApplicable)]
    public void Calculate_MissingComparison_DoesNotDisplayZeroAsPrevious(ComparisonAvailability availability)
    {
        var data = new FinancialReportData(availability, [Account(ReportAccountClass.Income, 0, 10, 0, 0)]);
        var report = FinancialReportCalculator.Calculate(Query(FinancialReportKind.IncomeExpense), data);
        Assert.Null(report.PreviousSurplus);
        Assert.Null(Assert.Single(report.Rows).Variance);
    }
}
