using Society.Application.Profiles;
using Society.Domain.Ledger;

namespace Society.Application.Ledger;

public sealed class ReviseTransactionDraftHandler(ITenantAccessVerifier access, ITransactionStore store, IUnitOfWork work)
{
    public async Task HandleAsync(ReviseTransactionDraft command, string authorization, CancellationToken ct)
    {
        await DraftBuilder.AuthorizeAsync(access, command.Details, authorization, ct);
        if (command.Id == Guid.Empty || command.Version == 0) throw new LedgerConflictException();
        await work.ExecuteAsync(async token =>
        {
            var validated = await DraftBuilder.BuildAsync(store, command.Details, token);
            var revision = TransactionDraft.Revision(command.Id, validated);
            if (!await store.ReviseDraftAsync(revision, command.Version, token)) throw new LedgerConflictException();
            return true;
        }, result => result, ct);
    }
}
