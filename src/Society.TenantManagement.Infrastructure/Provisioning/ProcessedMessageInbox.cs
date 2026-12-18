using Npgsql;

namespace Society.TenantManagement.Infrastructure.Provisioning;

public static class ProcessedMessageInbox
{
    public static async Task<bool> TryClaimAsync(NpgsqlConnection connection, NpgsqlTransaction tx, Guid id, string consumer, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO processed_messages(message_id,consumer_name) VALUES (@id,@consumer)
            ON CONFLICT (message_id) DO NOTHING
            """, connection, tx);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("consumer", consumer);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public static async Task ReleaseAsync(NpgsqlConnection connection, NpgsqlTransaction tx, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("DELETE FROM processed_messages WHERE message_id=@id", connection, tx);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(ct);
    }
}
