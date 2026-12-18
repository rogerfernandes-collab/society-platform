using Npgsql;
using RabbitMQ.Client;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Society.Domain.Profiles;
using Society.Infrastructure.Profiles;
using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Infrastructure.Provisioning;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

// Set SOCIETY_TEST_POSTGRES to a disposable PostgreSQL database with CREATE SCHEMA permission.
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SOCIETY_TEST_POSTGRES")))
            Skip = "Set SOCIETY_TEST_POSTGRES to a disposable PostgreSQL test database.";
    }
}

public sealed class BrokerFactAttribute : FactAttribute
{
    public BrokerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SOCIETY_TEST_POSTGRES")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SOCIETY_TEST_RABBITMQ")))
            Skip = "Set SOCIETY_TEST_POSTGRES and SOCIETY_TEST_RABBITMQ to local test services.";
    }
}

public sealed class PostgresBaselineTests
{
    [PostgresFact]
    public async Task Message_execution_lock_excludes_concurrent_workers_and_releases()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        var first = await Society.TenantManagement.Infrastructure.Persistence.MessageExecutionLock.TryAcquireAsync(db.Data, id, 201, default);
        Assert.NotNull(first);
        try
        {
            await Assert.ThrowsAsync<TimeoutException>(() =>
                Society.TenantManagement.Infrastructure.Persistence.MessageExecutionLock.TryAcquireAsync(db.Data, id, 201, default));
        }
        finally { await first.DisposeAsync(); }
        await using var second = await Society.TenantManagement.Infrastructure.Persistence.MessageExecutionLock.TryAcquireAsync(db.Data, id, 201, default);
        Assert.NotNull(second);
    }

    [PostgresFact]
    public async Task Unit_of_work_rolls_back_writes_on_exception_and_nested_failure()
    {
        await using var db = await Sandbox.CreateAsync();
        var work = new Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork(db.Data);

        async Task Write(CancellationToken ct)
        {
            await using var lease = await work.OpenAsync(ct);
            await using var command = new NpgsqlCommand("INSERT INTO effects VALUES (@id)", lease.Connection, lease.Transaction);
            command.Parameters.AddWithValue("id", Guid.NewGuid());
            await command.ExecuteNonQueryAsync(ct);
            await lease.CommitAsync(ct);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteAsync<bool>(async ct =>
        {
            await Write(ct);
            throw new InvalidOperationException("Simulated failure");
        }, result => result, default));

        await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteAsync(async ct =>
        {
            await Write(ct);
            await work.ExecuteAsync(_ => Task.FromResult(false), result => result, ct);
            return true;
        }, result => result, default));

        await using var count = db.Data.CreateCommand("SELECT count(*) FROM effects");
        Assert.Equal(0L, await count.ExecuteScalarAsync());
    }

    internal sealed class Sandbox(NpgsqlDataSource admin, NpgsqlDataSource data, string schema) : IAsyncDisposable
    {
        public NpgsqlDataSource Data => data;
        public static async Task<Sandbox> CreateAsync()
        {
            var cs = Environment.GetEnvironmentVariable("SOCIETY_TEST_POSTGRES")!;
            var admin = NpgsqlDataSource.Create(cs);
            var schema = "test_" + Guid.NewGuid().ToString("N");
            await using (var create = admin.CreateCommand($"CREATE SCHEMA {schema}")) await create.ExecuteNonQueryAsync();
            var builder = new NpgsqlConnectionStringBuilder(cs) { SearchPath = schema };
            var data = NpgsqlDataSource.Create(builder.ConnectionString);
            var sandbox = new Sandbox(admin, data, schema);
            try
            {
                await using var setup = data.CreateCommand("""
                    CREATE TABLE processed_messages(message_id uuid PRIMARY KEY, consumer_name text NOT NULL);
                    CREATE TABLE effects(message_id uuid PRIMARY KEY);
                    CREATE TABLE tenants(tenant_id uuid PRIMARY KEY, tenant_status_id smallint NOT NULL,
                        accounting_provisioning_state smallint NOT NULL);
                    CREATE TABLE tenant_profiles(tenant_id uuid PRIMARY KEY, display_name text NOT NULL,
                        entity_type text NOT NULL, updated_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE tenant_addresses(tenant_id uuid, address_id uuid, address_kind text, address_line_1 text,
                        address_line_2 text, city text, state text, postal_code text, country text);
                    CREATE TABLE tenant_contacts(tenant_id uuid, contact_id uuid, contact_kind text, name text, email text, phone text);
                    CREATE TABLE registration_types(registration_type_id smallint, code text, display_name text);
                    INSERT INTO registration_types VALUES (1,'maharashtra-public-trust','Public trust');
                    CREATE TABLE tenant_registrations(tenant_id uuid, registration_id uuid, registration_type_id smallint,
                        registration_number text, registering_authority text, registration_date date);
                    """);
                await setup.ExecuteNonQueryAsync();
                return sandbox;
            }
            catch { await sandbox.DisposeAsync(); throw; }
        }

        public async ValueTask DisposeAsync()
        {
            await data.DisposeAsync();
            await using var drop = admin.CreateCommand($"DROP SCHEMA {schema} CASCADE");
            await drop.ExecuteNonQueryAsync();
            await admin.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Inbox_duplicate_and_rollback_preserve_single_effect()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        await using (var c = await db.Data.OpenConnectionAsync())
        await using (var tx = await c.BeginTransactionAsync())
        {
            Assert.True(await ProcessedMessageInbox.TryClaimAsync(c, tx, id, "test", default));
            await using var effect = new NpgsqlCommand("INSERT INTO effects VALUES (@id)", c, tx);
            effect.Parameters.AddWithValue("id", id);
            await effect.ExecuteNonQueryAsync();
            await tx.RollbackAsync();
        }
        await using (var c = await db.Data.OpenConnectionAsync())
        await using (var tx = await c.BeginTransactionAsync())
        {
            Assert.True(await ProcessedMessageInbox.TryClaimAsync(c, tx, id, "test", default));
            await using var effect = new NpgsqlCommand("INSERT INTO effects VALUES (@id)", c, tx);
            effect.Parameters.AddWithValue("id", id);
            await effect.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }
        await using (var c = await db.Data.OpenConnectionAsync())
        await using (var tx = await c.BeginTransactionAsync())
        {
            Assert.False(await ProcessedMessageInbox.TryClaimAsync(c, tx, id, "test", default));
            await tx.CommitAsync();
        }
    }

    [PostgresFact]
    public async Task Profile_concurrent_updates_reject_stale_version()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        await using (var seed = db.Data.CreateCommand("INSERT INTO tenant_profiles(tenant_id,display_name,entity_type) VALUES (@id,'Initial','trust')"))
        { seed.Parameters.AddWithValue("id", id); await seed.ExecuteNonQueryAsync(); }
        await using var token = db.Data.CreateCommand("SELECT xmin FROM tenant_profiles WHERE tenant_id=@id");
        token.Parameters.AddWithValue("id", id);
        var version = (uint)(await token.ExecuteScalarAsync())!;
        var store = new PostgresTenantProfileStore(db.Data);
        var profile = TenantProfile.Restore(id, "Initial", "trust", [], [], [], version);
        var results = await Task.WhenAll(
            store.SaveAsync(TenantProfile.Restore(id, "First", "trust", [], [], [], version), default),
            store.SaveAsync(TenantProfile.Restore(id, "Second", "trust", [], [], [], version), default));
        Assert.Single(results.Where(x => x));
        Assert.False(await store.SaveAsync(TenantProfile.Restore(id, "Stale", "trust", [], [], [], version), default));
    }

    [PostgresFact]
    public async Task Tenant_concurrent_updates_reject_stale_version()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        await using (var seed = db.Data.CreateCommand("INSERT INTO tenants VALUES (@id,2,2)"))
        { seed.Parameters.AddWithValue("id", id); await seed.ExecuteNonQueryAsync(); }
        await using var token = db.Data.CreateCommand("SELECT xmin FROM tenants WHERE tenant_id=@id");
        token.Parameters.AddWithValue("id", id);
        var version = (uint)(await token.ExecuteScalarAsync())!;
        var services = new ServiceCollection();
        services.AddSingleton(db.Data);
        services.AddTenantProvisioning();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IProvisioningStore>();
        var results = await Task.WhenAll(store.SetDisabledAsync(id, true, version, default),
            store.SetDisabledAsync(id, true, version, default));
        Assert.Single(results.Where(x => x));
        Assert.False(await store.SetDisabledAsync(id, false, version, default));
    }

    [PostgresFact]
    public async Task Inbox_concurrent_deliveries_claim_once()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        async Task<bool> Deliver()
        {
            await using var c = await db.Data.OpenConnectionAsync();
            await using var tx = await c.BeginTransactionAsync();
            var claimed = await ProcessedMessageInbox.TryClaimAsync(c, tx, id, "test", default);
            if (claimed)
            {
                await using var effect = new NpgsqlCommand("INSERT INTO effects VALUES (@id)", c, tx);
                effect.Parameters.AddWithValue("id", id);
                await effect.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
            return claimed;
        }
        var results = await Task.WhenAll(Deliver(), Deliver());
        Assert.Single(results.Where(x => x));
        await using var count = db.Data.CreateCommand("SELECT count(*) FROM effects");
        Assert.Equal(1L, await count.ExecuteScalarAsync());
    }

    [BrokerFact]
    public async Task Broker_duplicate_message_id_published_twice_mutates_state_once()
    {
        await using var db = await Sandbox.CreateAsync();
        var factory = new ConnectionFactory { Uri = new Uri(Environment.GetEnvironmentVariable("SOCIETY_TEST_RABBITMQ")!), AutomaticRecoveryEnabled = false };
        await using var broker = await factory.CreateConnectionAsync();
        await using var channel = await broker.CreateChannelAsync(new CreateChannelOptions(true, true));
        var queue = "society.test.duplicate." + Guid.NewGuid().ToString("N");
        var id = Guid.NewGuid();
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
        try
        {
            var properties = new BasicProperties { MessageId = id.ToString() };
            var body = Encoding.UTF8.GetBytes(id.ToString());
            await channel.BasicPublishAsync("", queue, mandatory: true, properties, body);
            await channel.BasicPublishAsync("", queue, mandatory: true, properties, body);
            var applied = 0;
            for (var i = 0; i < 2; i++)
            {
                var delivery = await channel.BasicGetAsync(queue, autoAck: false);
                Assert.NotNull(delivery);
                Assert.Equal(id.ToString(), delivery!.BasicProperties.MessageId);
                await using var c = await db.Data.OpenConnectionAsync();
                await using var tx = await c.BeginTransactionAsync();
                if (await ProcessedMessageInbox.TryClaimAsync(c, tx, Guid.Parse(delivery.BasicProperties.MessageId!), "duplicate-test", default))
                {
                    await using var effect = new NpgsqlCommand("INSERT INTO effects VALUES (@id)", c, tx);
                    effect.Parameters.AddWithValue("id", id);
                    await effect.ExecuteNonQueryAsync();
                    applied++;
                }
                await tx.CommitAsync();
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
            }
            Assert.Equal(1, applied);
            await using var count = db.Data.CreateCommand("SELECT count(*) FROM effects");
            Assert.Equal(1L, await count.ExecuteScalarAsync());
            Assert.Null(await channel.BasicGetAsync(queue, autoAck: false));
        }
        finally { await channel.QueueDeleteAsync(queue, ifUnused: false, ifEmpty: false); }
    }

    [BrokerFact]
    public async Task Broker_redelivery_after_commit_before_ack_does_not_repeat_effect()
    {
        await using var db = await Sandbox.CreateAsync();
        var factory = new ConnectionFactory { Uri = new Uri(Environment.GetEnvironmentVariable("SOCIETY_TEST_RABBITMQ")!), AutomaticRecoveryEnabled = false };
        await using var broker = await factory.CreateConnectionAsync();
        var queue = "society.test.redelivery." + Guid.NewGuid().ToString("N");
        var id = Guid.NewGuid();
        await using var admin = await broker.CreateChannelAsync(new CreateChannelOptions(true, true));
        await admin.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
        try
        {
            await admin.BasicPublishAsync("", queue, mandatory: true,
                new BasicProperties { MessageId = id.ToString() }, Encoding.UTF8.GetBytes(id.ToString()));

            async Task<bool> Apply(Guid messageId)
            {
                await using var c = await db.Data.OpenConnectionAsync();
                await using var tx = await c.BeginTransactionAsync();
                var claimed = await ProcessedMessageInbox.TryClaimAsync(c, tx, messageId, "redelivery-test", default);
                if (claimed)
                {
                    await using var effect = new NpgsqlCommand("INSERT INTO effects VALUES (@id)", c, tx);
                    effect.Parameters.AddWithValue("id", messageId);
                    await effect.ExecuteNonQueryAsync();
                }
                await tx.CommitAsync();
                return claimed;
            }

            await using (var first = await broker.CreateChannelAsync())
            {
                var delivery = await first.BasicGetAsync(queue, autoAck: false);
                Assert.NotNull(delivery);
                Assert.False(delivery!.Redelivered);
                Assert.Equal(id, Guid.Parse(Encoding.UTF8.GetString(delivery.Body.Span)));
                Assert.True(await Apply(id));
                // Closing the channel without ACK simulates a crash after database commit.
            }
            await using var second = await broker.CreateChannelAsync();
            BasicGetResult? redelivery = null;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (redelivery is null && !timeout.IsCancellationRequested)
            {
                redelivery = await second.BasicGetAsync(queue, autoAck: false, timeout.Token);
                if (redelivery is null) await Task.Delay(50, timeout.Token);
            }
            Assert.NotNull(redelivery);
            Assert.True(redelivery!.Redelivered);
            Assert.Equal(id.ToString(), redelivery.BasicProperties.MessageId);
            Assert.False(await Apply(Guid.Parse(redelivery.BasicProperties.MessageId!)));
            await second.BasicAckAsync(redelivery.DeliveryTag, multiple: false);
            Assert.Null(await second.BasicGetAsync(queue, autoAck: false));
            await using var count = db.Data.CreateCommand("SELECT count(*) FROM effects");
            Assert.Equal(1L, await count.ExecuteScalarAsync());
        }
        finally { await admin.QueueDeleteAsync(queue, ifUnused: false, ifEmpty: false); }
    }
}
