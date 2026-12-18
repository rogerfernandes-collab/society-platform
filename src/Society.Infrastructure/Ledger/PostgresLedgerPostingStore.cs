using Npgsql;
using NpgsqlTypes;
using Society.Application.Ledger;
using Society.Domain.AccountingSettings;
using Society.Domain.Ledger;
using Society.Infrastructure.Persistence;

namespace Society.Infrastructure.Ledger;

public sealed class PostgresLedgerPostingStore(PostgresUnitOfWork work) : ILedgerPostingStore
{
    private async Task<PostgresUnitOfWork.Lease> OpenAsync(Guid tenant, CancellationToken ct)
    {
        if (tenant == Guid.Empty) throw new LedgerAccessException();
        var lease = await work.OpenAsync(ct);
        try
        {
            await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,true)", lease.Connection, lease.Transaction);
            cmd.Parameters.AddWithValue("tenant", tenant.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
            return lease;
        }
        catch { await lease.DisposeAsync(); throw; }
    }

    public async Task LockTenantAsync(Guid tenant, CancellationToken ct)
    {
        await using var lease = await OpenAsync(tenant, ct);
        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@tenant,37))", lease.Connection, lease.Transaction);
        cmd.Parameters.AddWithValue("tenant", tenant.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
        await lease.CommitAsync(ct);
    }

    public async Task<FiscalYearSnapshot?> GetFiscalYearAsync(Guid tenant, DateOnly date, CancellationToken ct)
    {
        await using var lease = await OpenAsync(tenant, ct);
        int month, day, precision;
        await using (var settings = new NpgsqlCommand("""
            SELECT financial_year_start_month,financial_year_start_day,amount_decimal_places
            FROM tenant_accounting_settings WHERE tenant_id=@tenant FOR SHARE
            """, lease.Connection, lease.Transaction))
        {
            settings.Parameters.AddWithValue("tenant", tenant);
            await using var r = await settings.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            month = r.GetInt16(0); day = r.GetInt16(1); precision = r.GetInt16(2);
        }
        var start = FinancialYear.StartContaining(date, month, day);
        bool closed = false, opening;
        uint version = 0;
        await using (var state = new NpgsqlCommand("SELECT is_closed,xmin FROM fiscal_year_states WHERE tenant_id=@tenant AND start_date=@start", lease.Connection, lease.Transaction))
        {
            state.Parameters.AddWithValue("tenant", tenant); state.Parameters.AddWithValue("start", start);
            await using var r = await state.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { closed = r.GetBoolean(0); version = r.GetFieldValue<uint>(1); }
        }
        await using (var journal = new NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM journal_entries WHERE tenant_id=@tenant AND entry_date=@start AND entry_kind='opening')
            """, lease.Connection, lease.Transaction))
        {
            journal.Parameters.AddWithValue("tenant", tenant); journal.Parameters.AddWithValue("start", start);
            opening = (bool)(await journal.ExecuteScalarAsync(ct))!;
        }
        await lease.CommitAsync(ct);
        return new(FiscalYear.Restore(tenant, start, closed, opening), precision, version);
    }

    public async Task<JournalEntry?> GetOriginalJournalAsync(Guid tenant, Guid transaction, int precision, CancellationToken ct)
    {
        await using var lease = await OpenAsync(tenant, ct);
        Guid id; DateOnly date;
        await using (var cmd = new NpgsqlCommand("""
            SELECT journal_id,entry_date FROM journal_entries
            WHERE tenant_id=@tenant AND transaction_id=@transaction AND entry_kind='transaction'
            """, lease.Connection, lease.Transaction))
        {
            cmd.Parameters.AddWithValue("tenant", tenant); cmd.Parameters.AddWithValue("transaction", transaction);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetGuid(0); date = r.GetFieldValue<DateOnly>(1);
        }
        var lines = new List<JournalLine>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT account_id,debit,credit FROM journal_lines WHERE tenant_id=@tenant AND journal_id=@id ORDER BY line_number
            """, lease.Connection, lease.Transaction))
        {
            cmd.Parameters.AddWithValue("tenant", tenant); cmd.Parameters.AddWithValue("id", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var debit = r.GetDecimal(1); var credit = r.GetDecimal(2);
                lines.Add(JournalLine.Create(r.GetGuid(0), debit > 0 ? JournalSide.Debit : JournalSide.Credit,
                    Money.Create(debit > 0 ? debit : credit, precision)));
            }
        }
        await lease.CommitAsync(ct);
        return JournalEntry.RestorePosted(id, tenant, transaction, date, lines, precision);
    }

    public async Task<bool> SaveJournalAsync(JournalEntry journal, uint transactionVersion, bool reversal, CancellationToken ct)
    {
        if (journal.State != JournalState.Posted || reversal != journal.ReversesJournalId.HasValue)
            throw new LedgerRuleException("A posted journal of the requested kind is required.");
        await using var lease = await OpenAsync(journal.TenantId, ct);
        await using (var update = new NpgsqlCommand("""
            UPDATE ledger_transactions SET status=@next,updated_at=now()
            WHERE tenant_id=@tenant AND transaction_id=@id AND status=@previous AND xmin::text::bigint=@version
            """, lease.Connection, lease.Transaction))
        {
            update.Parameters.AddWithValue("next", reversal ? "reversed" : "posted");
            update.Parameters.AddWithValue("previous", reversal ? "posted" : "draft");
            update.Parameters.AddWithValue("tenant", journal.TenantId); update.Parameters.AddWithValue("id", journal.TransactionId);
            update.Parameters.AddWithValue("version", (long)transactionVersion);
            if (await update.ExecuteNonQueryAsync(ct) != 1) return false;
        }
        try
        {
            await using (var insert = new NpgsqlCommand("""
                INSERT INTO journal_entries(tenant_id,journal_id,entry_kind,entry_date,transaction_id,reverses_journal_id)
                VALUES (@tenant,@id,@kind,@date,@transaction,@reverses)
                """, lease.Connection, lease.Transaction))
            {
                insert.Parameters.AddWithValue("tenant", journal.TenantId); insert.Parameters.AddWithValue("id", journal.Id);
                insert.Parameters.AddWithValue("kind", reversal ? "reversal" : "transaction"); insert.Parameters.AddWithValue("date", journal.Date);
                insert.Parameters.AddWithValue("transaction", journal.TransactionId);
                insert.Parameters.Add("reverses", NpgsqlDbType.Uuid).Value = (object?)journal.ReversesJournalId ?? DBNull.Value;
                await insert.ExecuteNonQueryAsync(ct);
            }
            var number = 0;
            foreach (var line in journal.Lines)
            {
                await using var insert = new NpgsqlCommand("""
                    INSERT INTO journal_lines(tenant_id,journal_id,line_number,account_id,debit,credit)
                    VALUES (@tenant,@id,@number,@account,@debit,@credit)
                    """, lease.Connection, lease.Transaction);
                insert.Parameters.AddWithValue("tenant", journal.TenantId); insert.Parameters.AddWithValue("id", journal.Id);
                insert.Parameters.AddWithValue("number", ++number); insert.Parameters.AddWithValue("account", line.AccountId);
                insert.Parameters.AddWithValue("debit", line.Side == JournalSide.Debit ? line.Amount.Amount : 0m);
                insert.Parameters.AddWithValue("credit", line.Side == JournalSide.Credit ? line.Amount.Amount : 0m);
                await insert.ExecuteNonQueryAsync(ct);
            }
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        { throw new LedgerConflictException(); }
        await lease.CommitAsync(ct);
        return true;
    }

    public async Task<bool> SaveFiscalYearAsync(FiscalYear year, uint version, CancellationToken ct)
    {
        await using var lease = await OpenAsync(year.TenantId, ct);
        await using var cmd = new NpgsqlCommand(version == 0 ? """
            INSERT INTO fiscal_year_states(tenant_id,start_date,is_closed) VALUES (@tenant,@start,@closed)
            ON CONFLICT DO NOTHING
            """ : """
            UPDATE fiscal_year_states SET is_closed=@closed
            WHERE tenant_id=@tenant AND start_date=@start AND xmin::text::bigint=@version
            """, lease.Connection, lease.Transaction);
        cmd.Parameters.AddWithValue("tenant", year.TenantId); cmd.Parameters.AddWithValue("start", year.Start);
        cmd.Parameters.AddWithValue("closed", year.IsClosed);
        if (version != 0) cmd.Parameters.AddWithValue("version", (long)version);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return false;
        if (year.IsClosed)
        {
            await using var settings = new NpgsqlCommand("""
                UPDATE tenant_accounting_settings SET financial_year_locked=true,version=version+1,updated_at=now()
                WHERE tenant_id=@tenant AND NOT financial_year_locked
                """, lease.Connection, lease.Transaction);
            settings.Parameters.AddWithValue("tenant", year.TenantId); await settings.ExecuteNonQueryAsync(ct);
        }
        await lease.CommitAsync(ct);
        return true;
    }
}
