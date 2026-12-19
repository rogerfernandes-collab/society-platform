using Society.Application.Profiles;
using Society.Domain.Ledger;

namespace Society.Application.Ledger;

public sealed class CreateTransactionDraftHandler(ITenantAccessVerifier access, ITransactionStore store, IUnitOfWork work)
{
    public async Task<Guid> HandleAsync(CreateTransactionDraft command, string authorization, CancellationToken ct)
    {
        await DraftBuilder.AuthorizeAsync(access, command, authorization, ct);
        return await work.ExecuteAsync(async token =>
        {
            var draft = await DraftBuilder.BuildAsync(store, command, token);
            await store.AddDraftAsync(draft, token);
            return draft.Id;
        }, _ => true, ct);
    }
}

public static class DraftBuilder
{
    internal static async Task AuthorizeAsync(ITenantAccessVerifier access, CreateTransactionDraft command, string authorization, CancellationToken ct)
    {
        var permission = await access.VerifyAsync(command.TenantId, authorization, ct);
        if (command.TenantId == Guid.Empty || !string.Equals(permission?.AccessLevel, "write", StringComparison.OrdinalIgnoreCase))
            throw new LedgerAccessException();
        if (command.Allocations is null || command.Allocations.Count > 1000 || command.Allocations.Any(a => a is null))
            throw new LedgerRuleException("Invalid allocations.");
    }

    public static async Task<TransactionDraft> BuildAsync(ITransactionStore store, CreateTransactionDraft command, CancellationToken token)
    {
        var ids = command.Allocations.Select(a => a.AccountId).Append(command.SettlementAccountId);
        if (command.DestinationAccountId is Guid destination) ids = ids.Append(destination);
        var accountIds = ids.Distinct().ToArray();
        var setup = await store.GetDraftSetupAsync(command.TenantId, accountIds, token)
            ?? throw new LedgerRuleException("Tenant accounting setup is unavailable.");
        return BuildFromSetup(command, setup);
    }

    public static TransactionDraft BuildFromSetup(CreateTransactionDraft command, DraftSetup setup)
    {
        return TransactionDraft.Create(command.TenantId, command.Date, command.Kind,
            Money.Create(command.Amount, setup.Precision), command.Description, command.SettlementAccountId,
            command.DestinationAccountId, command.Allocations.Select(a =>
                new DraftAllocation(a.AccountId, Money.Create(a.Amount, setup.Precision))).ToArray(),
            setup.Precision, setup.Accounts);
    }
}
