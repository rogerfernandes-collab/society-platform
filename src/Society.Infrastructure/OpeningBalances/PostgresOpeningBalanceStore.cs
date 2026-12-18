using Society.Infrastructure.Persistence;
using Npgsql;
using Society.Application.OpeningBalances;
using Society.Domain.AccountingSettings;
using Society.Domain.OpeningBalances;

namespace Society.Infrastructure.OpeningBalances;

public sealed class PostgresOpeningBalanceStore(NpgsqlDataSource dataSource, PostgresUnitOfWork? unitOfWork = null) : IOpeningBalanceStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    private static async Task SetTenant(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,true)",c,tx);
        cmd.Parameters.AddWithValue("tenant",tenant.ToString()); await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<OpeningJournal?> Read(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, DateOnly start, CancellationToken ct)
    {
        Guid id; DateTimeOffset posted; bool zero;
        await using (var cmd = new NpgsqlCommand("""
            SELECT journal_id,posted_at,zero_balances FROM journal_entries
            WHERE tenant_id=@tenant AND entry_date=@start AND entry_kind='opening'
            """,c,tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("start",start);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            id=r.GetGuid(0); posted=r.GetFieldValue<DateTimeOffset>(1); zero=r.GetBoolean(2);
        }
        var lines = new List<OpeningLine>();
        await using (var cmd = new NpgsqlCommand("SELECT account_id,debit,credit FROM journal_lines WHERE tenant_id=@tenant AND journal_id=@id ORDER BY line_number",c,tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lines.Add(new(r.GetGuid(0),r.GetDecimal(1),r.GetDecimal(2)));
        }
        return new(id,start,posted,lines,zero);
    }

    public async Task<OpeningJournal?> GetAsync(Guid tenant, DateOnly start, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var c = lease.Connection;
        var tx = lease.Transaction;
        await SetTenant(c,tx,tenant,ct);
        var result = await Read(c,tx,tenant,start,ct);
        await lease.CommitAsync(ct); return result;
    }

    public async Task<(OpeningResult Result, OpeningJournal? Journal)> PostAsync(Guid tenant, OpeningRequest input,
        DateOnly expectedStart, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var c = lease.Connection;
        var tx = lease.Transaction;
        await SetTenant(c,tx,tenant,ct);
        // Same lock as chart changes. Settings updates serialize on the settings row.
        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@tenant,37))",c,tx))
        { cmd.Parameters.AddWithValue("tenant",tenant.ToString()); await cmd.ExecuteNonQueryAsync(ct); }
        int month, day, precision;
        await using (var cmd = new NpgsqlCommand("""
            SELECT financial_year_start_month,financial_year_start_day,amount_decimal_places
            FROM tenant_accounting_settings WHERE tenant_id=@tenant FOR UPDATE
            """,c,tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return (OpeningResult.NotFound,null);
            month=r.GetInt16(0); day=r.GetInt16(1); precision=r.GetInt16(2);
        }
        if (FinancialYear.StartContaining(expectedStart,month,day) != expectedStart ||
            input.FinancialYearStart != expectedStart) return (OpeningResult.Conflict,null);
        await using (var closed = new NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM fiscal_year_states WHERE tenant_id=@tenant AND start_date=@start AND is_closed)
            """, c, tx))
        {
            closed.Parameters.AddWithValue("tenant", tenant); closed.Parameters.AddWithValue("start", expectedStart);
            if ((bool)(await closed.ExecuteScalarAsync(ct))!) return (OpeningResult.Conflict, null);
        }
        if (input.Lines is null || !OpeningBalancePolicy.IsBalanced(input.Lines,precision,input.ConfirmZeroBalances))
            return (OpeningResult.Invalid,null);
        if (await Read(c,tx,tenant,expectedStart,ct) is not null) return (OpeningResult.Conflict,null);

        if (input.Lines.Count > 0)
        {
            await using var cmd = new NpgsqlCommand("""
                SELECT count(*) FROM ledger_accounts WHERE tenant_id=@tenant AND account_id=ANY(@ids)
                  AND is_active AND NOT is_deleted AND account_type IN ('asset','liability','fund')
                  AND (is_postable OR (is_system_controlled AND classification='accumulated-results'))
                """,c,tx);
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("ids",input.Lines.Select(l=>l.AccountId).ToArray());
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) != input.Lines.Count) return (OpeningResult.Invalid,null);
        }
        var id = Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO journal_entries(tenant_id,journal_id,entry_kind,entry_date,zero_balances)
            VALUES(@tenant,@id,'opening',@date,@zero)
            """,c,tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id);
            cmd.Parameters.AddWithValue("date",expectedStart); cmd.Parameters.AddWithValue("zero",input.ConfirmZeroBalances);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        int number=0;
        foreach (var line in input.Lines)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO journal_lines(tenant_id,journal_id,line_number,account_id,debit,credit)
                VALUES(@tenant,@id,@number,@account,@debit,@credit)
                """,c,tx);
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id);
            cmd.Parameters.AddWithValue("number",++number); cmd.Parameters.AddWithValue("account",line.AccountId);
            cmd.Parameters.AddWithValue("debit",line.Debit); cmd.Parameters.AddWithValue("credit",line.Credit);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await using (var cmd = new NpgsqlCommand("""
            UPDATE tenant_accounting_settings SET financial_year_locked=true,version=version+1,updated_at=now()
            WHERE tenant_id=@tenant
            """,c,tx))
        { cmd.Parameters.AddWithValue("tenant",tenant); await cmd.ExecuteNonQueryAsync(ct); }
        var journal = await Read(c,tx,tenant,expectedStart,ct);
        await lease.CommitAsync(ct);
        return (OpeningResult.Success,journal);
    }
}
