using Npgsql;

namespace Society.TenantManagement.Infrastructure.Persistence;

// Session locks serialize external calls without holding a database transaction open.
public sealed class MessageExecutionLock : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    private readonly Guid id;
    private readonly int scope;

    private MessageExecutionLock(NpgsqlConnection connection, Guid id, int scope)
        => (this.connection, this.id, this.scope) = (connection, id, scope);

    public static async Task<MessageExecutionLock?> TryAcquireAsync(NpgsqlDataSource source, Guid id, int scope, CancellationToken ct)
    {
        var connection = await source.OpenConnectionAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand(
                "SELECT pg_try_advisory_lock(hashtextextended(@id, @scope))", connection);
            command.Parameters.AddWithValue("id", id.ToString());
            command.Parameters.AddWithValue("scope", scope);
            if ((bool)(await command.ExecuteScalarAsync(ct) ?? false))
                return new MessageExecutionLock(connection, id, scope);
        }
        catch { await connection.DisposeAsync(); throw; }
        await connection.DisposeAsync();
        throw new TimeoutException("Message is already being processed.");
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await using var command = new NpgsqlCommand(
                "SELECT pg_advisory_unlock(hashtextextended(@id, @scope))", connection);
            command.Parameters.AddWithValue("id", id.ToString());
            command.Parameters.AddWithValue("scope", scope);
            await command.ExecuteScalarAsync();
        }
        finally { await connection.DisposeAsync(); }
    }
}
