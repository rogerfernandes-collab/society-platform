using Society.Application.Profiles;

namespace Society.Application.Ledger;

public sealed class GetTransactionHandler(ITenantAccessVerifier access, ITransactionStore store)
{
    public async Task<TransactionDetail?> HandleAsync(Guid tenant, Guid id, string authorization, CancellationToken ct)
    {
        if (tenant == Guid.Empty || await access.VerifyAsync(tenant, authorization, ct) is null)
            throw new LedgerAccessException();
        return await store.GetAsync(tenant, id, ct);
    }
}
