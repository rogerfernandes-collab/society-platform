using Npgsql;

namespace Society.Infrastructure.Persistence;

public static class LedgerMigrationRunner
{
    private static readonly string[] Migrations = ["001_ledger_transactions.sql", "002_ledger_posting.sql", "003_reporting_index.sql", "004_import_batches.sql", "005_receipts.sql"];

    public static async Task ApplyAsync(NpgsqlDataSource source, string directory, CancellationToken ct = default)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using (var initialize = new NpgsqlCommand("""
            SELECT pg_advisory_xact_lock(748231019);
            CREATE TABLE IF NOT EXISTS accounting_ledger_migrations (
                version text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now()
            );
            """, connection, transaction))
            await initialize.ExecuteNonQueryAsync(ct);
        foreach (var name in Migrations)
        {
            await using var exists = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM accounting_ledger_migrations WHERE version=@version)", connection, transaction);
            exists.Parameters.AddWithValue("version", name);
            if ((bool)(await exists.ExecuteScalarAsync(ct))!) continue;
            await using var script = new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(directory, name), ct), connection, transaction);
            await script.ExecuteNonQueryAsync(ct);
            await using var record = new NpgsqlCommand("INSERT INTO accounting_ledger_migrations(version) VALUES (@version)", connection, transaction);
            record.Parameters.AddWithValue("version", name);
            await record.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public static async Task VerifyAsync(NpgsqlDataSource source, CancellationToken ct = default)
    {
        await using var command = source.CreateCommand("SELECT count(*) FROM accounting_ledger_migrations WHERE version=ANY(@versions)");
        command.Parameters.AddWithValue("versions", Migrations);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) != Migrations.Length)
            throw new InvalidOperationException("Apply the Accounting ledger migrations before starting the API.");
    }
}
