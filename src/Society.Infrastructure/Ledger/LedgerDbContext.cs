using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Society.Infrastructure.Ledger;

internal sealed class TransactionRow
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string Type { get; set; } = "";
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public Guid SettlementAccountId { get; set; }
    public Guid? DestinationAccountId { get; set; }
    public string Status { get; set; } = "draft";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

internal sealed class AllocationRow
{
    public Guid TenantId { get; set; }
    public Guid TransactionId { get; set; }
    public Guid AccountId { get; set; }
    public decimal Amount { get; set; }
}

// Existing opening journal tables are mapped for subsequent posting work.
internal sealed class JournalRow
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid? TransactionId { get; set; }
    public string Kind { get; set; } = "";
    public DateOnly Date { get; set; }
    public bool ZeroBalances { get; set; }
    public DateTimeOffset PostedAt { get; set; }
}

internal sealed class JournalLineRow
{
    public Guid TenantId { get; set; }
    public Guid JournalId { get; set; }
    public int Number { get; set; }
    public Guid AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

internal sealed class LedgerDbContext(NpgsqlConnection connection, Guid tenantId) : DbContext
{
    public Guid TenantId { get; } = tenantId;
    public DbSet<TransactionRow> Transactions => Set<TransactionRow>();
    public DbSet<AllocationRow> Allocations => Set<AllocationRow>();
    protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql(connection);
    protected override void OnModelCreating(ModelBuilder model)
    {
        var t = model.Entity<TransactionRow>();
        t.ToTable("ledger_transactions");
        t.HasKey(x => new { x.TenantId, x.Id });
        t.Property(x => x.TenantId).HasColumnName("tenant_id");
        t.Property(x => x.Id).HasColumnName("transaction_id").ValueGeneratedNever();
        t.Property(x => x.Date).HasColumnName("transaction_date");
        t.Property(x => x.Type).HasColumnName("transaction_type");
        t.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4);
        t.Property(x => x.Description).HasColumnName("description");
        t.Property(x => x.SettlementAccountId).HasColumnName("settlement_account_id");
        t.Property(x => x.DestinationAccountId).HasColumnName("destination_account_id");
        t.Property(x => x.Status).HasColumnName("status");
        t.Property(x => x.CreatedAt).HasColumnName("created_at");
        t.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        t.Property(x => x.Version).IsRowVersion(); // PostgreSQL xmin
        t.HasQueryFilter(x => x.TenantId == TenantId);
        var a = model.Entity<AllocationRow>();
        a.ToTable("ledger_transaction_allocations");
        a.HasKey(x => new { x.TenantId, x.TransactionId, x.AccountId });
        a.Property(x => x.TenantId).HasColumnName("tenant_id");
        a.Property(x => x.TransactionId).HasColumnName("transaction_id");
        a.Property(x => x.AccountId).HasColumnName("account_id");
        a.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4);
        a.HasOne<TransactionRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.TransactionId });
        a.HasQueryFilter(x => x.TenantId == TenantId);
        var j = model.Entity<JournalRow>();
        j.ToTable("journal_entries");
        j.HasKey(x => new { x.TenantId, x.Id });
        j.Property(x => x.TenantId).HasColumnName("tenant_id");
        j.Property(x => x.Id).HasColumnName("journal_id");
        j.Property(x => x.TransactionId).HasColumnName("transaction_id");
        j.Property(x => x.Kind).HasColumnName("entry_kind");
        j.Property(x => x.Date).HasColumnName("entry_date");
        j.Property(x => x.ZeroBalances).HasColumnName("zero_balances");
        j.Property(x => x.PostedAt).HasColumnName("posted_at");
        j.HasQueryFilter(x => x.TenantId == TenantId);
        var l = model.Entity<JournalLineRow>();
        l.ToTable("journal_lines");
        l.HasKey(x => new { x.TenantId, x.JournalId, x.Number });
        l.Property(x => x.TenantId).HasColumnName("tenant_id");
        l.Property(x => x.JournalId).HasColumnName("journal_id");
        l.Property(x => x.Number).HasColumnName("line_number");
        l.Property(x => x.AccountId).HasColumnName("account_id");
        l.Property(x => x.Debit).HasColumnName("debit").HasPrecision(18, 4);
        l.Property(x => x.Credit).HasColumnName("credit").HasPrecision(18, 4);
        l.HasOne<JournalRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.JournalId });
        l.HasQueryFilter(x => x.TenantId == TenantId);
    }
}
