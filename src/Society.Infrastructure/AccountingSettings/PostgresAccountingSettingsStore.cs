using Society.Infrastructure.Persistence;
using Npgsql;
using Society.Application.AccountingSettings;
using Society.Domain.AccountingSettings;

namespace Society.Infrastructure.AccountingSettings;

public sealed class PostgresAccountingSettingsStore(NpgsqlDataSource dataSource, PostgresUnitOfWork? unitOfWork = null) : IAccountingSettingsStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    public async Task<TenantAccountingSettings?> GetAsync(Guid tenantId, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await SetTenantAsync(connection, transaction, tenantId, ct);
        // Existing tenants receive defaults on first access. The root must already exist.
        await using (var initialize = new NpgsqlCommand("""
            INSERT INTO tenant_accounting_settings(tenant_id)
            SELECT tenant_id FROM accounting_tenants WHERE tenant_id=@tenant
            ON CONFLICT(tenant_id) DO NOTHING
            """, connection, transaction))
        {
            initialize.Parameters.AddWithValue("tenant", tenantId);
            await initialize.ExecuteNonQueryAsync(ct);
        }
        TenantAccountingSettings? settings = null;
        await using (var query = new NpgsqlCommand("""
            SELECT financial_year_start_month, financial_year_start_day, amount_decimal_places,
                   commenced_financial_year_start, financial_year_locked, version
            FROM tenant_accounting_settings WHERE tenant_id=@tenant
            """, connection, transaction))
        {
            query.Parameters.AddWithValue("tenant", tenantId);
            await using var reader = await query.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                settings = TenantAccountingSettings.Restore(tenantId, reader.GetInt16(0), reader.GetInt16(1), reader.GetInt16(2),
                    reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3), reader.GetBoolean(4), reader.GetInt64(5));
        }
        await lease.CommitAsync(ct);
        return settings;
    }

    public async Task<bool> TrySaveAsync(TenantAccountingSettings settings, long expectedVersion, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await SetTenantAsync(connection, transaction, settings.TenantId, ct);
        await using var update = new NpgsqlCommand("""
            UPDATE tenant_accounting_settings SET financial_year_start_month=@month,
              financial_year_start_day=@day, amount_decimal_places=@precision,
              commenced_financial_year_start=@commenced, financial_year_locked=@locked,
              version=version+1, updated_at=now()
            WHERE tenant_id=@tenant AND version=@version
              AND (NOT financial_year_locked OR
                (@locked AND financial_year_start_month=@month AND financial_year_start_day=@day))
            """, connection, transaction);
        update.Parameters.AddWithValue("tenant", settings.TenantId);
        update.Parameters.AddWithValue("month", settings.FinancialYearStartMonth);
        update.Parameters.AddWithValue("day", settings.FinancialYearStartDay);
        update.Parameters.AddWithValue("precision", settings.AmountDecimalPlaces);
        update.Parameters.Add("commenced", NpgsqlTypes.NpgsqlDbType.Date).Value =
            (object?)settings.CommencedFinancialYearStart ?? DBNull.Value;
        update.Parameters.AddWithValue("locked", settings.FinancialYearLocked);
        update.Parameters.AddWithValue("version", expectedVersion);
        var changed = await update.ExecuteNonQueryAsync(ct);
        await lease.CommitAsync(ct);
        return changed == 1;
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteNonQueryAsync(ct);
    }
}
