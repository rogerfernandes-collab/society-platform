using Npgsql;
using Society.Application.Reporting;

namespace Society.Infrastructure.Reporting;

public sealed class PostgresFinancialReportReader(NpgsqlDataSource source) : IFinancialReportReader
{
    public async Task<FinancialReportData> ReadAsync(FinancialReportQuery query, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            scope.Parameters.AddWithValue("tenant", query.TenantId.ToString());
            await scope.ExecuteNonQueryAsync(ct);
        }
        await using (var settings = new NpgsqlCommand("""
            SELECT financial_year_start_month, financial_year_start_day
            FROM tenant_accounting_settings WHERE tenant_id=@tenant
            """, connection, tx))
        {
            settings.Parameters.AddWithValue("tenant", query.TenantId);
            await using var r = await settings.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct) || query.FiscalYearStart.Month != r.GetInt16(0)
                || query.FiscalYearStart.Day != r.GetInt16(1))
                throw new ArgumentException("Select a financial year aligned with the tenant's configured year.");
        }
        var previousStart = query.FiscalYearStart.AddYears(-1);
        var previousEnd = query.AsOf.AddYears(-1);
        await using var cmd = new NpgsqlCommand("""
            WITH totals AS (
              SELECT l.account_id,
                sum(CASE WHEN e.entry_date <= @asof AND (@balance OR e.entry_date >= @start) THEN l.debit ELSE 0 END) cd,
                sum(CASE WHEN e.entry_date <= @asof AND (@balance OR e.entry_date >= @start) THEN l.credit ELSE 0 END) cc,
                sum(CASE WHEN e.entry_date <= @pend AND (@balance OR e.entry_date >= @pstart) THEN l.debit ELSE 0 END) pd,
                sum(CASE WHEN e.entry_date <= @pend AND (@balance OR e.entry_date >= @pstart) THEN l.credit ELSE 0 END) pc
              FROM journal_entries e JOIN journal_lines l ON l.tenant_id=e.tenant_id AND l.journal_id=e.journal_id
              WHERE e.tenant_id=@tenant AND e.entry_date<=@asof AND e.entry_kind IN ('opening','transaction','reversal')
              GROUP BY l.account_id
            )
            SELECT a.account_id,a.code,a.name,a.account_type,
              coalesce(t.cd,0),coalesce(t.cc,0),coalesce(t.pd,0),coalesce(t.pc,0),
              s.commenced_financial_year_start,
              EXISTS(SELECT 1 FROM journal_entries e WHERE e.tenant_id=@tenant AND e.entry_date<=@pend)
            FROM ledger_accounts a LEFT JOIN totals t ON t.account_id=a.account_id
            LEFT JOIN tenant_accounting_settings s ON s.tenant_id=a.tenant_id
            WHERE a.tenant_id=@tenant ORDER BY a.code
            """, connection, tx);
        cmd.Parameters.AddWithValue("tenant", query.TenantId);
        cmd.Parameters.AddWithValue("start", query.FiscalYearStart);
        cmd.Parameters.AddWithValue("asof", query.AsOf);
        cmd.Parameters.AddWithValue("pstart", previousStart);
        cmd.Parameters.AddWithValue("pend", previousEnd);
        cmd.Parameters.AddWithValue("balance", query.Kind == FinancialReportKind.BalanceSheet);
        var accounts = new List<ReportAccountTotals>();
        var availability = ComparisonAvailability.Unavailable;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var commenced = reader.IsDBNull(8) ? (DateOnly?)null : reader.GetFieldValue<DateOnly>(8);
                availability = !query.ComparePreviousYear ? ComparisonAvailability.Unavailable
                    : commenced >= query.FiscalYearStart ? ComparisonAvailability.NotApplicable
                    : reader.GetBoolean(9) ? ComparisonAvailability.Available : ComparisonAvailability.Unavailable;
                var kind = reader.GetString(3) switch
                {
                    "asset" => ReportAccountClass.Asset, "liability" => ReportAccountClass.Liability,
                    "fund" => ReportAccountClass.Equity, "income" => ReportAccountClass.Income,
                    "expense" => ReportAccountClass.Expense, _ => throw new InvalidOperationException("Unknown account type.")
                };
                accounts.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), kind,
                    reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7)));
            }
        }
        await tx.CommitAsync(ct);
        return new(availability, accounts);
    }
}
