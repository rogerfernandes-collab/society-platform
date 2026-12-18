using Society.Application;
using Society.Application.Ledger;
using Society.Application.Profiles;
using Society.Domain.Ledger;
using Xunit;

namespace Society.Tests.Ledger;

public sealed class TransactionHandlerTests
{
    private readonly Guid tenant = Guid.NewGuid();
    private readonly Guid cash = Guid.NewGuid();
    private readonly Guid income = Guid.NewGuid();

    [Theory]
    [InlineData(null)]
    [InlineData("read-only")]
    public async Task Draft_requires_write_access(string? level)
    {
        var store = new Store(tenant, cash, income);
        var handler = new CreateTransactionDraftHandler(new Access(new(false, level)), store, TestUnitOfWork.Instance);
        await Assert.ThrowsAsync<LedgerAccessException>(() => handler.HandleAsync(Command(), "Bearer token", default));
        Assert.Null(store.Saved);
    }

    [Fact]
    public async Task Draft_uses_tenant_setup_and_unit_of_work()
    {
        var store = new Store(tenant, cash, income);
        var work = new Work();
        var handler = new CreateTransactionDraftHandler(new Access(new(false, "write")), store, work);
        var id = await handler.HandleAsync(Command(), "Bearer token", default);
        Assert.Equal(id, store.Saved?.Id);
        Assert.Equal(tenant, store.Saved?.TenantId);
        Assert.True(work.Executed);
    }

    [Fact]
    public async Task List_requires_membership_and_valid_paging()
    {
        var store = new Store(tenant, cash, income);
        await Assert.ThrowsAsync<LedgerAccessException>(() =>
            new ListTransactionsHandler(new Access(null), store).HandleAsync(new(tenant), "Bearer token", default));
        var handler = new ListTransactionsHandler(new Access(new(false, "read-only")), store);
        await Assert.ThrowsAsync<LedgerRuleException>(() => handler.HandleAsync(new(tenant, Limit: 201), "Bearer token", default));
        var page = await handler.HandleAsync(new(tenant), "Bearer token", default);
        Assert.Empty(page.Items);
    }

    private CreateTransactionDraft Command() =>
        new(tenant, new(2026, 5, 1), TransactionKind.Income, 25, "Donation", cash, null, [new(income, 25)]);

    private sealed class Access(TenantPermission? permission) : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) => Task.FromResult(permission);
    }

    private sealed class Work : IUnitOfWork
    {
        public bool Executed { get; private set; }
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, Func<T, bool> shouldCommit, CancellationToken ct)
        {
            Executed = true;
            return operation(ct);
        }
    }

    private sealed class Store(Guid tenant, Guid cash, Guid income) : ITransactionStore
    {
        public TransactionDraft? Saved { get; private set; }
        public Task<DraftSetup?> GetDraftSetupAsync(Guid tenantId, IReadOnlyCollection<Guid> accountIds, CancellationToken ct) =>
            Task.FromResult<DraftSetup?>(tenantId != tenant ? null : new(2, new Dictionary<Guid, LedgerAccountReference>
            {
                [cash] = new(tenant, cash, LedgerAccountKind.Cash, true, true),
                [income] = new(tenant, income, LedgerAccountKind.Income, true, true)
            }));
        public Task AddDraftAsync(TransactionDraft draft, CancellationToken ct) { Saved = draft; return Task.CompletedTask; }
        public Task<bool> ReviseDraftAsync(TransactionDraft draft, uint version, CancellationToken ct) => Task.FromResult(false);
        public Task<TransactionDetail?> GetAsync(Guid tenantId, Guid id, CancellationToken ct) => Task.FromResult<TransactionDetail?>(null);
        public Task<TransactionPage> ListAsync(ListTransactions query, CancellationToken ct) => Task.FromResult(new TransactionPage([], 0));
    }
}
