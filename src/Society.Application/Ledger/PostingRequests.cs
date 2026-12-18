using Society.Domain.Ledger;

namespace Society.Application.Ledger;

public sealed record PostTransaction(Guid TenantId, Guid Id, uint Version);
public sealed record ReverseTransaction(Guid TenantId, Guid Id, uint Version, DateOnly Date);
public sealed record CloseFiscalYear(Guid TenantId, DateOnly Start, uint Version);
public sealed record ReopenFiscalYear(Guid TenantId, DateOnly Start, uint Version);
public sealed record GetFiscalYear(Guid TenantId, DateOnly? Date = null);
public sealed record FiscalYearView(DateOnly Start, DateOnly End, bool IsClosed, bool HasOpeningJournal, uint Version);
public sealed record FiscalYearSnapshot(FiscalYear Year, int Precision, uint Version);

// All methods participate in the caller's unit of work. LockTenantAsync serializes
// posting, reversal and year-state changes with chart and settings changes.
public interface ILedgerPostingStore
{
    Task LockTenantAsync(Guid tenant, CancellationToken ct);
    Task<FiscalYearSnapshot?> GetFiscalYearAsync(Guid tenant, DateOnly date, CancellationToken ct);
    Task<JournalEntry?> GetOriginalJournalAsync(Guid tenant, Guid transaction, int precision, CancellationToken ct);
    Task<bool> SaveJournalAsync(JournalEntry journal, uint transactionVersion, bool reversal, CancellationToken ct);
    Task<bool> SaveFiscalYearAsync(FiscalYear year, uint version, CancellationToken ct);
}
