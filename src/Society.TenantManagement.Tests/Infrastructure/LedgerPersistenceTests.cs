using Npgsql;
using Society.Application.Ledger;
using Society.Application.Profiles;
using Society.Domain.Ledger;
using Society.Infrastructure.Ledger;
using Society.Infrastructure.Persistence;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class LedgerPersistenceTests
{
    [PostgresFact]
    public async Task Migration_drafts_concurrency_isolation_and_rollback()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        await LedgerMigrationRunner.ApplyAsync(db.Data, Path.Combine(AppContext.BaseDirectory, "Migrations"));
        await LedgerMigrationRunner.VerifyAsync(db.Data);
        var tenant = Guid.NewGuid();
        var other = Guid.NewGuid();
        var cash = Guid.NewGuid();
        var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income);
        await db.SeedAsync(other, Guid.NewGuid(), Guid.NewGuid());
        await db.AssertRlsAsync(tenant, other);
        var access = new WriteAccess();
        var work = new PostgresUnitOfWork(db.Data);
        var store = new PostgresTransactionStore(work);
        var command = new CreateTransactionDraft(tenant, new(2026, 5, 1), TransactionKind.Income, 25,
            "Donation", cash, null, [new(income, 25)]);
        var id = await new CreateTransactionDraftHandler(access, store, work).HandleAsync(command, "", default);
        var detail = await store.GetAsync(tenant, id, default);
        Assert.NotNull(detail);
        Assert.Single(detail.Allocations);
        Assert.Null(await store.GetAsync(other, id, default));
        Assert.Empty((await store.ListAsync(new(other), default)).Items);
        Assert.Single((await store.ListAsync(new(tenant), default)).Items);

        async Task<bool> Revise(string description)
        {
            var localWork = new PostgresUnitOfWork(db.Data);
            var handler = new ReviseTransactionDraftHandler(access, new PostgresTransactionStore(localWork), localWork);
            try
            {
                await handler.HandleAsync(new(id, detail.Summary.Version, command with { Description = description }), "", default);
                return true;
            }
            catch (LedgerConflictException) { return false; }
        }
        var outcomes = await Task.WhenAll(Revise("First"), Revise("Second"));
        Assert.Single(outcomes.Where(x => x));
        Assert.Single(outcomes.Where(x => !x));
        var updated = await store.GetAsync(tenant, id, default);
        Assert.NotEqual(detail.Summary.Version, updated!.Summary.Version);

        await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteAsync<bool>(async ct =>
        {
            var setup = (await store.GetDraftSetupAsync(tenant, [cash, income], ct))!;
            var draft = TransactionDraft.Create(tenant, command.Date, command.Kind, Money.Create(25, 2),
                "Rollback", cash, null, [new(income, Money.Create(25, 2))], setup.Precision, setup.Accounts);
            await store.AddDraftAsync(draft, ct);
            throw new InvalidOperationException("Simulated failure");
        }, x => x, default));
        Assert.Single((await store.ListAsync(new(tenant), default)).Items);
    }

    private sealed class WriteAccess : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) =>
            Task.FromResult<TenantPermission?>(new(false, "write"));
    }

    private sealed class LedgerSandbox(NpgsqlDataSource admin, NpgsqlDataSource data, string schema) : IAsyncDisposable
    {
        public NpgsqlDataSource Data => data;
        public static async Task<LedgerSandbox> CreateAsync()
        {
            var cs = Environment.GetEnvironmentVariable("SOCIETY_TEST_POSTGRES")!;
            var admin = NpgsqlDataSource.Create(cs);
            var schema = "ledger_test_" + Guid.NewGuid().ToString("N");
            await using (var create = admin.CreateCommand($"CREATE SCHEMA {schema}")) await create.ExecuteNonQueryAsync();
            var data = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(cs) { SearchPath = schema }.ConnectionString);
            var sandbox = new LedgerSandbox(admin, data, schema);
            try
            {
                await using var baseSchema = data.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "accounting-schema.sql")));
                await baseSchema.ExecuteNonQueryAsync();
                await LedgerMigrationRunner.ApplyAsync(data, Path.Combine(AppContext.BaseDirectory, "Migrations"));
                return sandbox;
            }
            catch { await sandbox.DisposeAsync(); throw; }
        }

        public async Task SeedAsync(Guid tenant, Guid cash, Guid income)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id',@text,true);
                INSERT INTO accounting_tenants(tenant_id) VALUES (@tenant);
                INSERT INTO tenant_accounting_settings(tenant_id) VALUES (@tenant);
                INSERT INTO ledger_accounts(tenant_id,account_id,code,name,account_type,classification,report_group,is_postable,is_active)
                VALUES (@tenant,@cash,'1110','Cash','asset','cash','cash',true,true),
                       (@tenant,@income,'4110','Donations','income','donations','donations',true,true);
                """, connection, transaction);
            cmd.Parameters.AddWithValue("text", tenant.ToString()); cmd.Parameters.AddWithValue("tenant", tenant);
            cmd.Parameters.AddWithValue("cash", cash); cmd.Parameters.AddWithValue("income", income);
            await cmd.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }

        public async Task AssertRlsAsync(Guid tenant, Guid other)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using (var role = new NpgsqlCommand("SELECT rolsuper FROM pg_roles WHERE rolname=current_user", connection, transaction))
            {
                // Superusers bypass FORCE RLS. Use PostgreSQL's read-all-data role for the check.
                if ((bool)(await role.ExecuteScalarAsync())!)
                {
                    await using var restrict = new NpgsqlCommand("SET LOCAL ROLE pg_read_all_data", connection, transaction);
                    await restrict.ExecuteNonQueryAsync();
                }
            }
            await using (var tenantContext = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,true)", connection, transaction))
            { tenantContext.Parameters.AddWithValue("tenant", tenant.ToString()); await tenantContext.ExecuteNonQueryAsync(); }
            await using var counts = new NpgsqlCommand("SELECT count(*) FROM ledger_accounts WHERE tenant_id=@tenant", connection, transaction);
            counts.Parameters.AddWithValue("tenant", tenant);
            Assert.Equal(2L, await counts.ExecuteScalarAsync());
            counts.Parameters["tenant"].Value = other;
            Assert.Equal(0L, await counts.ExecuteScalarAsync());
            await transaction.RollbackAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await data.DisposeAsync();
            try { await using var drop = admin.CreateCommand($"DROP SCHEMA {schema} CASCADE"); await drop.ExecuteNonQueryAsync(); }
            finally { await admin.DisposeAsync(); }
        }
    }
}
