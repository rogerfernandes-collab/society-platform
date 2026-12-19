using Society.Application.Profiles;
using Society.Domain.AccountingSettings;
using Society.Domain.Ledger;

namespace Society.Application.Ledger;

internal static class PostingAccess
{
    internal static async Task RequireAsync(ITenantAccessVerifier access, Guid tenant, string authorization, bool admin, CancellationToken ct)
    {
        var permission = tenant == Guid.Empty ? null : await access.VerifyAsync(tenant, authorization, ct);
        if (permission is null || (admin ? !permission.IsTenantAdmin :
            !permission.IsTenantAdmin && !string.Equals(permission.AccessLevel, "write", StringComparison.OrdinalIgnoreCase)))
            throw new LedgerAccessException();
    }
}

public sealed class PostTransactionHandler(ITenantAccessVerifier access, ITransactionStore transactions,
    ILedgerPostingStore ledger, IUnitOfWork work, Society.Application.Receipts.IReceiptStore? receipts = null)
{
    public async Task HandleAsync(PostTransaction command, string authorization, CancellationToken ct)
    {
        await PostingAccess.RequireAsync(access, command.TenantId, authorization, false, ct);
        await work.ExecuteAsync(async token =>
        {
            await ledger.LockTenantAsync(command.TenantId, token);
            var detail = await transactions.GetAsync(command.TenantId, command.Id, token);
            if (detail is null || command.Version == 0 || detail.Summary.Version != command.Version
                || detail.Summary.Status != TransactionStatus.Draft) throw new LedgerConflictException();
            var s = detail.Summary;
            var ids = detail.Allocations.Select(a => a.AccountId).Append(detail.SettlementAccountId);
            if (detail.DestinationAccountId is Guid destination) ids = ids.Append(destination);
            var setup = await transactions.GetDraftSetupAsync(command.TenantId, ids.Distinct().ToArray(), token)
                ?? throw new LedgerRuleException("Accounting setup is unavailable.");
            var year = await ledger.GetFiscalYearAsync(command.TenantId, s.Date, token)
                ?? throw new LedgerRuleException("Financial year is unavailable.");
            var validated = TransactionDraft.Create(command.TenantId, s.Date, s.Kind, Money.Create(s.Amount, setup.Precision),
                s.Description, detail.SettlementAccountId, detail.DestinationAccountId,
                detail.Allocations.Select(a => new DraftAllocation(a.AccountId, Money.Create(a.Amount, setup.Precision))).ToArray(),
                setup.Precision, setup.Accounts);
            var journal = TransactionDraft.Revision(s.Id, validated).PrepareJournal(year.Year, setup.Precision);
            if (!await ledger.SaveJournalAsync(journal, command.Version, false, token)) throw new LedgerConflictException();
            if (receipts is not null) await receipts.MarkPostedAsync(command.TenantId, command.Id, token);
            return true;
        }, result => result, ct);
    }
}

public sealed class ReverseTransactionHandler(ITenantAccessVerifier access, ITransactionStore transactions,
    ILedgerPostingStore ledger, IUnitOfWork work)
{
    public async Task HandleAsync(ReverseTransaction command, string authorization, CancellationToken ct)
    {
        await PostingAccess.RequireAsync(access, command.TenantId, authorization, true, ct);
        await work.ExecuteAsync(async token =>
        {
            await ledger.LockTenantAsync(command.TenantId, token);
            var detail = await transactions.GetAsync(command.TenantId, command.Id, token);
            if (detail is null || command.Version == 0 || detail.Summary.Version != command.Version
                || detail.Summary.Status != TransactionStatus.Posted) throw new LedgerConflictException();
            var year = await ledger.GetFiscalYearAsync(command.TenantId, command.Date, token)
                ?? throw new LedgerRuleException("Financial year is unavailable.");
            // Reversals retain the original amounts even if tenant precision has since changed.
            var original = await ledger.GetOriginalJournalAsync(command.TenantId, command.Id, 4, token)
                ?? throw new LedgerConflictException();
            var reversal = original.Reverse(command.Date, year.Year, 4);
            if (!await ledger.SaveJournalAsync(reversal, command.Version, true, token)) throw new LedgerConflictException();
            return true;
        }, result => result, ct);
    }
}

public sealed class GetFiscalYearHandler(ITenantAccessVerifier access, ILedgerPostingStore ledger, IUnitOfWork work, TimeProvider clock)
{
    public async Task<FiscalYearView?> HandleAsync(GetFiscalYear query, string authorization, CancellationToken ct)
    {
        if (query.TenantId == Guid.Empty || await access.VerifyAsync(query.TenantId, authorization, ct) is null)
            throw new LedgerAccessException();
        var snapshot = await work.ExecuteAsync(async token =>
            await ledger.GetFiscalYearAsync(query.TenantId, query.Date ?? FinancialYear.TodayInIndia(clock), token), _ => true, ct);
        return snapshot is null ? null : View(snapshot);
    }
    internal static FiscalYearView View(FiscalYearSnapshot s) => new(s.Year.Start, s.Year.End, s.Year.IsClosed, s.Year.HasOpeningJournal, s.Version);
}

public sealed class CloseFiscalYearHandler(ITenantAccessVerifier access, ILedgerPostingStore ledger, IUnitOfWork work)
{
    public Task HandleAsync(CloseFiscalYear command, string authorization, CancellationToken ct) =>
        ChangeAsync(command.TenantId, command.Start, command.Version, false, authorization, ct);

    internal async Task ChangeAsync(Guid tenant, DateOnly start, uint version, bool reopen, string authorization, CancellationToken ct)
    {
        await PostingAccess.RequireAsync(access, tenant, authorization, true, ct);
        await work.ExecuteAsync(async token =>
        {
            await ledger.LockTenantAsync(tenant, token);
            var snapshot = await ledger.GetFiscalYearAsync(tenant, start, token)
                ?? throw new LedgerRuleException("Financial year is unavailable.");
            if (snapshot.Year.Start != start) throw new LedgerRuleException("Use the financial-year start date.");
            if (snapshot.Version != version || (reopen ? !snapshot.Year.IsClosed : snapshot.Year.IsClosed))
                throw new LedgerConflictException();
            if (reopen) snapshot.Year.Reopen(); else snapshot.Year.Close();
            if (!await ledger.SaveFiscalYearAsync(snapshot.Year, version, token)) throw new LedgerConflictException();
            return true;
        }, result => result, ct);
    }
}

public sealed class ReopenFiscalYearHandler(CloseFiscalYearHandler close)
{
    public Task HandleAsync(ReopenFiscalYear command, string authorization, CancellationToken ct) =>
        close.ChangeAsync(command.TenantId, command.Start, command.Version, true, authorization, ct);
}
