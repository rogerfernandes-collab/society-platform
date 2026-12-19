using Society.Domain.AccountingSettings;

namespace Society.Application.Reporting;

public enum ReportAccountClass { Asset, Liability, Equity, Income, Expense }
public enum FinancialReportKind { IncomeExpense, BalanceSheet }
public enum ComparisonAvailability { Available, Unavailable, NotApplicable }

public sealed record FinancialReportQuery(Guid TenantId, FinancialReportKind Kind, DateOnly FiscalYearStart,
    DateOnly AsOf, bool ComparePreviousYear = true);

// Each total is a positive debit/credit sum. Balance sheet totals are cumulative through
// the respective cutoff. Income/expense totals cover only the respective FY interval.
// Reader must enforce tenant scope and include posted journals only, including reversals.
public sealed record ReportAccountTotals(Guid AccountId, string Code, string Name, ReportAccountClass Class,
    decimal CurrentDebits, decimal CurrentCredits, decimal PreviousDebits, decimal PreviousCredits);
public sealed record FinancialReportData(ComparisonAvailability PreviousYear,
    IReadOnlyList<ReportAccountTotals> Accounts);
public interface IFinancialReportReader
{
    Task<FinancialReportData> ReadAsync(FinancialReportQuery query, CancellationToken ct);
}

public sealed record FinancialReportRow(Guid? AccountId, string Code, string Name, ReportAccountClass Class,
    decimal Current, decimal? Previous, decimal? Variance);
public sealed record FinancialReport(FinancialReportKind Kind, DateOnly FiscalYearStart, DateOnly AsOf,
    ComparisonAvailability PreviousYear, IReadOnlyList<FinancialReportRow> Rows,
    decimal CurrentIncome, decimal CurrentExpense, decimal CurrentSurplus,
    decimal? PreviousIncome, decimal? PreviousExpense, decimal? PreviousSurplus,
    decimal CurrentAssets, decimal CurrentLiabilities, decimal CurrentEquity,
    decimal? PreviousAssets, decimal? PreviousLiabilities, decimal? PreviousEquity);

public sealed class GetFinancialReportHandler(IFinancialReportReader reader)
{
    public async Task<FinancialReport> HandleAsync(FinancialReportQuery query, CancellationToken ct)
    {
        if (query.TenantId == Guid.Empty || !Enum.IsDefined(query.Kind) || query.FiscalYearStart == default
            || query.FiscalYearStart.Year <= 1 || query.FiscalYearStart.Year >= 9999
            || query.AsOf < query.FiscalYearStart || query.AsOf > FinancialYear.EndFrom(query.FiscalYearStart))
            throw new ArgumentException("Select a valid financial year and reporting date.");
        var data = await reader.ReadAsync(query, ct);
        return FinancialReportCalculator.Calculate(query, data);
    }
}

public static class FinancialReportCalculator
{
    public static FinancialReport Calculate(FinancialReportQuery query, FinancialReportData data)
    {
        bool compare = query.ComparePreviousYear && data.PreviousYear == ComparisonAvailability.Available;
        decimal Sum(ReportAccountClass kind, bool previous)
        {
            return data.Accounts.Where(a => a.Class == kind).Sum(a => Balance(a, previous));
        }
        decimal income = Sum(ReportAccountClass.Income, false), expense = Sum(ReportAccountClass.Expense, false);
        decimal pi = Sum(ReportAccountClass.Income, true), pe = Sum(ReportAccountClass.Expense, true);
        decimal assets = Sum(ReportAccountClass.Asset, false), liabilities = Sum(ReportAccountClass.Liability, false);
        decimal equity = Sum(ReportAccountClass.Equity, false);
        decimal pa = Sum(ReportAccountClass.Asset, true), pl = Sum(ReportAccountClass.Liability, true);
        decimal pq = Sum(ReportAccountClass.Equity, true);
        var rows = data.Accounts.Where(a => query.Kind == FinancialReportKind.IncomeExpense
                ? a.Class is ReportAccountClass.Income or ReportAccountClass.Expense
                : a.Class is ReportAccountClass.Asset or ReportAccountClass.Liability or ReportAccountClass.Equity)
            .OrderBy(a => a.Class).ThenBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => Row(a.AccountId, a.Code, a.Name, a.Class, Balance(a, false), compare ? Balance(a, true) : null))
            .ToList();
        if (query.Kind == FinancialReportKind.BalanceSheet)
        {
            // Cumulative income and expense balances not already closed to equity
            // remain part of equity, including unclosed earlier years.
            equity += income - expense;
            pq += pi - pe;
            rows.Add(Row(null, "", "Unclosed surplus / deficit", ReportAccountClass.Equity,
                income - expense, compare ? pi - pe : null));
        }
        return new(query.Kind, query.FiscalYearStart, query.AsOf, data.PreviousYear, rows.AsReadOnly(),
            income, expense, income - expense, compare ? pi : null, compare ? pe : null, compare ? pi - pe : null,
            assets, liabilities, equity, compare ? pa : null, compare ? pl : null, compare ? pq : null);
    }

    private static decimal Balance(ReportAccountTotals a, bool previous)
    {
        var debit = previous ? a.PreviousDebits : a.CurrentDebits;
        var credit = previous ? a.PreviousCredits : a.CurrentCredits;
        return a.Class is ReportAccountClass.Asset or ReportAccountClass.Expense ? debit - credit : credit - debit;
    }

    private static FinancialReportRow Row(Guid? id, string code, string name, ReportAccountClass kind,
        decimal current, decimal? previous) => new(id, code, name, kind, current, previous,
            previous.HasValue ? current - previous.Value : null);
}
