using Society.Domain.Ledger;

namespace Society.Application.Ledger;

public sealed record AllocationInput(Guid AccountId, decimal Amount);
public sealed record CreateTransactionDraft(Guid TenantId, DateOnly Date, TransactionKind Kind, decimal Amount,
    string? Description, Guid SettlementAccountId, Guid? DestinationAccountId, IReadOnlyList<AllocationInput> Allocations);

public enum TransactionStatus { Draft, Posted, Reversed }
public sealed record TransactionSummary(Guid Id, DateOnly Date, TransactionKind Kind, decimal Amount,
    string Description, TransactionStatus Status, uint Version = 0);
public sealed record ReviseTransactionDraft(Guid Id, uint Version, CreateTransactionDraft Details);
public sealed record ListTransactions(Guid TenantId, DateOnly? From = null, DateOnly? To = null,
    TransactionKind? Kind = null, TransactionStatus? Status = null, int Offset = 0, int Limit = 50);
public sealed record TransactionPage(IReadOnlyList<TransactionSummary> Items, long Total);
public sealed record TransactionDetail(TransactionSummary Summary, Guid SettlementAccountId,
    Guid? DestinationAccountId, IReadOnlyList<AllocationInput> Allocations);

public sealed record DraftSetup(int Precision, IReadOnlyDictionary<Guid, LedgerAccountReference> Accounts);

// Implementations must scope every read/write to tenantId. Save and any outbox records
// participate in the same IUnitOfWork transaction.
public interface ITransactionStore
{
    Task<DraftSetup?> GetDraftSetupAsync(Guid tenantId, IReadOnlyCollection<Guid> accountIds, CancellationToken ct);
    Task AddDraftAsync(TransactionDraft draft, CancellationToken ct);
    Task<bool> ReviseDraftAsync(TransactionDraft draft, uint version, CancellationToken ct);
    Task<TransactionDetail?> GetAsync(Guid tenantId, Guid id, CancellationToken ct);
    Task<TransactionPage> ListAsync(ListTransactions query, CancellationToken ct);
}

public sealed class LedgerAccessException() : Exception("Tenant accounting access is required.");
public sealed class LedgerConflictException() : Exception("The draft changed or is no longer editable. Reload and review it.");
