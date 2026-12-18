using Society.Infrastructure.Persistence;
using Npgsql;
using Society.Application.ChartOfAccounts;

namespace Society.Infrastructure.ChartOfAccounts;

public sealed class PostgresChartStore(NpgsqlDataSource dataSource, PostgresUnitOfWork? unitOfWork = null) : IChartStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    private static async Task Execute(NpgsqlConnection c, NpgsqlTransaction tx, string sql, Guid tenant, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        cmd.Parameters.AddWithValue("tenant", tenant);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<T> Run<T>(Guid tenant, Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> action, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var c = lease.Connection;
        var tx = lease.Transaction;
        await using (var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant_text, true), pg_advisory_xact_lock(hashtextextended(@tenant_text, 37))", c, tx))
        {
            cmd.Parameters.AddWithValue("tenant_text", tenant.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await Execute(c, tx, """
            WITH seed AS (
              INSERT INTO tenant_chart_state(tenant_id)
              SELECT tenant_id FROM accounting_tenants WHERE tenant_id=@tenant
              ON CONFLICT DO NOTHING RETURNING tenant_id
            )
            INSERT INTO ledger_accounts(tenant_id,account_id,code,name,account_type,classification,report_group,is_postable,is_active,is_system_controlled)
            SELECT seed.tenant_id,gen_random_uuid(),s.code,s.name,c.account_type,s.classification,s.classification,
                   s.is_postable,true,s.is_system_controlled
            FROM seed CROSS JOIN chart_seed_accounts s JOIN account_classifications c ON c.code=s.classification
            """, tenant, ct);
        // Seed defaults only for newly created charts. A cleared default stays cleared.
        var result = await action(c, tx);
        await lease.CommitAsync(ct);
        return result;
    }

    private static AccountView Read(NpgsqlDataReader r) => new(r.GetGuid(0),r.GetString(1),r.GetString(2),
        r.GetString(3),r.GetString(4),r.GetString(5),r.GetBoolean(6),r.GetBoolean(7),r.GetBoolean(8),r.GetBoolean(9),r.GetInt64(10),r.GetString(11));
    private const string Columns = "account_id,code,name,account_type,classification,report_group,is_postable,is_active,is_deleted,is_system_controlled,version,(SELECT normal_side FROM account_classifications WHERE code=ledger_accounts.classification)";

    public Task<ChartView> GetAsync(Guid tenant, CancellationToken ct) => Run(tenant, async (c, tx) =>
    {
        var accounts = new List<AccountView>();
        await using (var cmd = new NpgsqlCommand($"SELECT {Columns} FROM ledger_accounts WHERE tenant_id=@tenant ORDER BY code", c, tx))
        {
            cmd.Parameters.AddWithValue("tenant", tenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) accounts.Add(Read(r));
        }
        async Task<List<ChartOption>> Options(string table)
        {
            var list = new List<ChartOption>();
            await using var cmd = new NpgsqlCommand($"SELECT code,name,account_type FROM {table} ORDER BY account_type,name", c, tx);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) list.Add(new(r.GetString(0),r.GetString(1),r.GetString(2)));
            return list;
        }
        var classifications = await Options("account_classifications");
        var groups = await Options("account_report_groups");
        var types = new List<string>();
        await using (var cmd = new NpgsqlCommand("SELECT code FROM transaction_type_master ORDER BY code", c, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) types.Add(r.GetString(0));
        var defaults = new List<TransactionDefault>();
        await using (var cmd = new NpgsqlCommand("SELECT transaction_type,role,account_id FROM tenant_transaction_account_defaults WHERE tenant_id=@tenant", c, tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) defaults.Add(new(r.GetString(0),r.GetString(1),r.GetGuid(2)));
        }
        return new ChartView(accounts, classifications, groups, types, defaults);
    }, ct);

    private static async Task<AccountView?> Find(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, Guid id, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {Columns} FROM ledger_accounts WHERE tenant_id=@tenant AND account_id=@id", c, tx);
        cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    public Task<(ChartResult Result, AccountView? Account)> SaveAsync(Guid tenant, Guid? id, AccountInput input, CancellationToken ct) =>
        Run<(ChartResult, AccountView?)>(tenant, async (c, tx) =>
    {
        var existing = id.HasValue ? await Find(c,tx,tenant,id.Value,ct) : null;
        if (id.HasValue && existing is null) return (ChartResult.NotFound, null);
        if (existing is not null && (existing.IsDeleted || existing.IsSystemControlled || existing.Version != input.Version))
            return (ChartResult.Conflict, null);
        if (input.Classification is "accumulated-results" or "life-membership") return (ChartResult.Invalid, null);
        string? type;
        await using (var cmd = new NpgsqlCommand("""
            SELECT c.account_type FROM account_classifications c JOIN account_report_groups g ON g.account_type=c.account_type
            WHERE c.code=@classification AND g.code=@group
            """,c,tx))
        {
            cmd.Parameters.AddWithValue("classification",input.Classification!); cmd.Parameters.AddWithValue("group",input.ReportGroup!);
            type = await cmd.ExecuteScalarAsync(ct) as string;
        }
        if (type is null || (existing is not null && existing.AccountType != type)) return (ChartResult.Invalid,null);
        await using (var cmd = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM ledger_accounts WHERE tenant_id=@tenant AND code=@code AND account_id<>@id)",c,tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("code",input.Code!); cmd.Parameters.AddWithValue("id",id ?? Guid.Empty);
            if ((bool)(await cmd.ExecuteScalarAsync(ct) ?? false)) return (ChartResult.Conflict,null);
        }
        if (existing is not null && (!input.IsActive || !input.IsPostable || existing.Classification != input.Classification))
        {
            await using var cmd = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM tenant_transaction_account_defaults WHERE tenant_id=@tenant AND account_id=@id)",c,tx);
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id!.Value);
            if ((bool)(await cmd.ExecuteScalarAsync(ct) ?? false)) return (ChartResult.Conflict,null);
        }
        if (existing is not null && (existing.Classification != input.Classification || existing.Code != input.Code))
        {
            await using var history = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM journal_lines WHERE tenant_id=@tenant AND account_id=@id)",c,tx);
            history.Parameters.AddWithValue("tenant",tenant); history.Parameters.AddWithValue("id",id!.Value);
            if ((bool)(await history.ExecuteScalarAsync(ct) ?? false)) return (ChartResult.Conflict,null);
        }
        var key = id ?? Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand(id.HasValue ? """
            UPDATE ledger_accounts SET code=@code,name=@name,classification=@classification,report_group=@group,
              is_postable=@postable,is_active=@active,version=version+1 WHERE tenant_id=@tenant AND account_id=@id
            """ : """
            INSERT INTO ledger_accounts(tenant_id,account_id,code,name,account_type,classification,report_group,is_postable,is_active)
            VALUES(@tenant,@id,@code,@name,@type,@classification,@group,@postable,@active)
            """,c,tx))
        {
            cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",key);
            cmd.Parameters.AddWithValue("code",input.Code!); cmd.Parameters.AddWithValue("name",input.Name!);
            cmd.Parameters.AddWithValue("classification",input.Classification!); cmd.Parameters.AddWithValue("group",input.ReportGroup!);
            if (!id.HasValue) cmd.Parameters.AddWithValue("type",type);
            cmd.Parameters.AddWithValue("postable",input.IsPostable); cmd.Parameters.AddWithValue("active",input.IsActive);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return (ChartResult.Success,await Find(c,tx,tenant,key,ct));
    }, ct);

    public Task<ChartResult> DeleteAsync(Guid tenant, Guid id, long version, CancellationToken ct) => Run(tenant, async (c,tx) =>
    {
        var account = await Find(c,tx,tenant,id,ct);
        if (account is null) return ChartResult.NotFound;
        if (account.IsSystemControlled || account.IsDeleted || account.Version != version) return ChartResult.Conflict;
        await using (var check = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM tenant_transaction_account_defaults WHERE tenant_id=@tenant AND account_id=@id)",c,tx))
        {
            check.Parameters.AddWithValue("tenant",tenant); check.Parameters.AddWithValue("id",id);
            if ((bool)(await check.ExecuteScalarAsync(ct) ?? false)) return ChartResult.Conflict;
        }
        await using (var history = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM journal_lines WHERE tenant_id=@tenant AND account_id=@id)",c,tx))
        {
            history.Parameters.AddWithValue("tenant",tenant); history.Parameters.AddWithValue("id",id);
            if ((bool)(await history.ExecuteScalarAsync(ct) ?? false)) return ChartResult.Conflict;
        }
        await using var cmd = new NpgsqlCommand("UPDATE ledger_accounts SET is_deleted=true,is_active=false,is_postable=false,version=version+1 WHERE tenant_id=@tenant AND account_id=@id",c,tx);
        cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id);
        await cmd.ExecuteNonQueryAsync(ct);
        return ChartResult.Success;
    }, ct);

    public Task<ChartResult> SaveDefaultAsync(Guid tenant, string type, string role, Guid? id, CancellationToken ct) => Run(tenant, async (c,tx) =>
    {
        if (id.HasValue)
        {
            var account = await Find(c,tx,tenant,id.Value,ct);
            if (account is null || !account.IsActive || account.IsDeleted || !account.IsPostable) return ChartResult.Invalid;
            bool valid = role is "settlement" or "destination" ? account.Classification is "cash" or "bank" :
                account.AccountType == (type == "INCOME" ? "income" : "expense");
            if (!valid) return ChartResult.Invalid;
        }
        await using var cmd = new NpgsqlCommand(id.HasValue ? """
            INSERT INTO tenant_transaction_account_defaults(tenant_id,transaction_type,role,account_id) VALUES(@tenant,@type,@role,@id)
            ON CONFLICT(tenant_id,transaction_type,role) DO UPDATE SET account_id=EXCLUDED.account_id
            """ : "DELETE FROM tenant_transaction_account_defaults WHERE tenant_id=@tenant AND transaction_type=@type AND role=@role",c,tx);
        cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("type",type); cmd.Parameters.AddWithValue("role",role);
        if (id.HasValue) cmd.Parameters.AddWithValue("id",id.Value);
        await cmd.ExecuteNonQueryAsync(ct);
        return ChartResult.Success;
    }, ct);
}
