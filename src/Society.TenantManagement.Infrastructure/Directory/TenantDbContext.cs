using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Society.TenantManagement.Infrastructure.Directory;

internal sealed class TenantRow
{
    public Guid TenantId { get; set; }
    public short TenantStatusId { get; set; }
    public short AccountingProvisioningState { get; set; }
    public uint Version { get; set; }
}

internal sealed class TenantDbContext(NpgsqlConnection connection) : DbContext
{
    public DbSet<TenantRow> Tenants => Set<TenantRow>();
    protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql(connection);
    protected override void OnModelCreating(ModelBuilder model)
    {
        var row = model.Entity<TenantRow>();
        row.ToTable("tenants");
        row.HasKey(x => x.TenantId);
        row.Property(x => x.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        row.Property(x => x.TenantStatusId).HasColumnName("tenant_status_id");
        row.Property(x => x.AccountingProvisioningState).HasColumnName("accounting_provisioning_state");
        row.Property(x => x.Version).IsRowVersion();
    }
}
