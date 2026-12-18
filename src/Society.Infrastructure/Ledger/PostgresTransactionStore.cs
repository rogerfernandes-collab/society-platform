using Microsoft.EntityFrameworkCore;
using Npgsql;
using Society.Application.Ledger;
using Society.Domain.Ledger;
using Society.Infrastructure.Persistence;

namespace Society.Infrastructure.Ledger;

public sealed class PostgresTransactionStore(PostgresUnitOfWork work) : ITransactionStore
{
    private async Task<PostgresUnitOfWork.Lease> OpenTenantAsync(Guid tenant, CancellationToken ct)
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

    public async Task<DraftSetup?> GetDraftSetupAsync(Guid tenantId, IReadOnlyCollection<Guid> accountIds, CancellationToken ct)
    {
        await using var lease = await OpenTenantAsync(tenantId, ct);
        // Serialize against chart and settings changes while the enclosing unit of work saves.
        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@tenant,37))", lease.Connection, lease.Transaction))
        { cmd.Parameters.AddWithValue("tenant", tenantId.ToString()); await cmd.ExecuteNonQueryAsync(ct); }
        int precision;
        await using (var cmd = new NpgsqlCommand("SELECT amount_decimal_places FROM tenant_accounting_settings WHERE tenant_id=@tenant FOR SHARE", lease.Connection, lease.Transaction))
        {
            cmd.Parameters.AddWithValue("tenant", tenantId);
            var value = await cmd.ExecuteScalarAsync(ct);
            if (value is null) return null;
            precision = Convert.ToInt32(value);
        }
        var accounts = new Dictionary<Guid, LedgerAccountReference>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT account_id,classification,account_type,is_active,is_postable,is_deleted
            FROM ledger_accounts WHERE tenant_id=@tenant AND account_id=ANY(@ids)
            """, lease.Connection, lease.Transaction))
        {
            cmd.Parameters.AddWithValue("tenant", tenantId);
            cmd.Parameters.AddWithValue("ids", accountIds.ToArray());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var id = reader.GetGuid(0);
                var kind = reader.GetString(1) switch
                {
                    "cash" => LedgerAccountKind.Cash, "bank" => LedgerAccountKind.Bank,
                    _ => reader.GetString(2) switch
                    {
                        "income" => LedgerAccountKind.Income, "expense" => LedgerAccountKind.Expense, _ => LedgerAccountKind.Other
                    }
                };
                accounts.Add(id, new(tenantId, id, kind, reader.GetBoolean(3) && !reader.GetBoolean(5), reader.GetBoolean(4)));
            }
        }
        await lease.CommitAsync(ct);
        return new(precision, accounts);
    }

    public async Task AddDraftAsync(TransactionDraft draft, CancellationToken ct)
    {
        await using var lease = await OpenTenantAsync(draft.TenantId, ct);
        await using var db = new LedgerDbContext(lease.Connection, draft.TenantId);
        await db.Database.UseTransactionAsync(lease.Transaction, ct);
        var now = DateTimeOffset.UtcNow;
        db.Transactions.Add(new TransactionRow
        {
            TenantId = draft.TenantId, Id = draft.Id, Date = draft.Date, Type = draft.Kind.ToString().ToUpperInvariant(),
            Amount = draft.Amount.Amount, Description = draft.Description, SettlementAccountId = draft.SettlementAccountId,
            DestinationAccountId = draft.DestinationAccountId, Status = "draft", CreatedAt = now, UpdatedAt = now
        });
        AddAllocations(db, draft);
        await db.SaveChangesAsync(ct);
        await lease.CommitAsync(ct);
    }

    public async Task<bool> ReviseDraftAsync(TransactionDraft draft, uint version, CancellationToken ct)
    {
        await using var lease = await OpenTenantAsync(draft.TenantId, ct);
        await using var db = new LedgerDbContext(lease.Connection, draft.TenantId);
        await db.Database.UseTransactionAsync(lease.Transaction, ct);
        var row = await db.Transactions.SingleOrDefaultAsync(x => x.TenantId == draft.TenantId && x.Id == draft.Id, ct);
        if (row is null || row.Status != "draft" || row.Version != version) return false;
        db.Entry(row).Property(x => x.Version).OriginalValue = version;
        row.Date = draft.Date; row.Type = draft.Kind.ToString().ToUpperInvariant(); row.Amount = draft.Amount.Amount;
        row.Description = draft.Description; row.SettlementAccountId = draft.SettlementAccountId;
        row.DestinationAccountId = draft.DestinationAccountId; row.UpdatedAt = DateTimeOffset.UtcNow;
        // Force a root update even when only allocations changed.
        db.Entry(row).Property(x => x.UpdatedAt).IsModified = true;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return false; }
        await db.Allocations.Where(x => x.TenantId == draft.TenantId && x.TransactionId == draft.Id).ExecuteDeleteAsync(ct);
        AddAllocations(db, draft);
        await db.SaveChangesAsync(ct);
        await lease.CommitAsync(ct);
        return true;
    }

    private static void AddAllocations(LedgerDbContext db, TransactionDraft draft) =>
        db.Allocations.AddRange(draft.Allocations.Select(a => new AllocationRow
        { TenantId = draft.TenantId, TransactionId = draft.Id, AccountId = a.AccountId, Amount = a.Amount.Amount }));

    private static TransactionSummary Summary(TransactionRow row) => new(row.Id, row.Date,
        Enum.Parse<TransactionKind>(row.Type, true), row.Amount, row.Description,
        Enum.Parse<TransactionStatus>(row.Status, true), row.Version);

    public async Task<TransactionDetail?> GetAsync(Guid tenantId, Guid id, CancellationToken ct)
    {
        await using var lease = await OpenTenantAsync(tenantId, ct);
        await using var db = new LedgerDbContext(lease.Connection, tenantId);
        await db.Database.UseTransactionAsync(lease.Transaction, ct);
        var row = await db.Transactions.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct);
        var allocations = row is null ? [] : await db.Allocations.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.TransactionId == id).OrderBy(x => x.AccountId)
            .Select(x => new AllocationInput(x.AccountId, x.Amount)).ToListAsync(ct);
        await lease.CommitAsync(ct);
        return row is null ? null : new(Summary(row), row.SettlementAccountId, row.DestinationAccountId, allocations);
    }

    public async Task<TransactionPage> ListAsync(ListTransactions query, CancellationToken ct)
    {
        await using var lease = await OpenTenantAsync(query.TenantId, ct);
        await using var db = new LedgerDbContext(lease.Connection, query.TenantId);
        await db.Database.UseTransactionAsync(lease.Transaction, ct);
        var rows = db.Transactions.AsNoTracking().Where(x => x.TenantId == query.TenantId);
        if (query.From is DateOnly from) rows = rows.Where(x => x.Date >= from);
        if (query.To is DateOnly to) rows = rows.Where(x => x.Date <= to);
        if (query.Kind is TransactionKind kind) { var type = kind.ToString().ToUpperInvariant(); rows = rows.Where(x => x.Type == type); }
        if (query.Status is TransactionStatus status) { var code = status.ToString().ToLowerInvariant(); rows = rows.Where(x => x.Status == code); }
        var total = await rows.LongCountAsync(ct);
        var items = await rows.OrderByDescending(x => x.Date).ThenBy(x => x.Id).Skip(query.Offset).Take(query.Limit).ToListAsync(ct);
        await lease.CommitAsync(ct);
        return new(items.Select(Summary).ToArray(), total);
    }
}
