using Society.Application.Profiles;
using Society.Domain.Ledger;

namespace Society.Application.Ledger;

public sealed class ListTransactionsHandler(ITenantAccessVerifier access, ITransactionStore store)
{
    public async Task<TransactionPage> HandleAsync(ListTransactions query, string authorization, CancellationToken ct)
    {
        if (query.TenantId == Guid.Empty || await access.VerifyAsync(query.TenantId, authorization, ct) is null)
            throw new LedgerAccessException();
        if (query.Offset < 0 || query.Limit is < 1 or > 200 || query.From > query.To
            || (query.Kind.HasValue && !Enum.IsDefined(query.Kind.Value))
            || (query.Status.HasValue && !Enum.IsDefined(query.Status.Value)))
            throw new LedgerRuleException("Invalid transaction filters or pagination.");
        return await store.ListAsync(query, ct);
    }
}
