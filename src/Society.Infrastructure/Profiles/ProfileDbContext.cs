using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Society.Infrastructure.Profiles;

internal sealed class ProfileRow
{
    public Guid TenantId { get; set; }
    public string DisplayName { get; set; } = "";
    public string EntityType { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

internal sealed class ProfileDbContext(NpgsqlConnection connection) : DbContext
{
    public DbSet<ProfileRow> Profiles => Set<ProfileRow>();
    protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql(connection);
    protected override void OnModelCreating(ModelBuilder model)
    {
        var row = model.Entity<ProfileRow>();
        row.ToTable("tenant_profiles");
        row.HasKey(x => x.TenantId);
        row.Property(x => x.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        row.Property(x => x.DisplayName).HasColumnName("display_name");
        row.Property(x => x.EntityType).HasColumnName("entity_type");
        row.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        row.Property(x => x.Version).IsRowVersion(); // Npgsql maps uint row versions to xmin.
    }
}
