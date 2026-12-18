using Society.Domain.AccountingSettings;

namespace Society.Domain.Ledger;

public interface ILedgerEvent;
public sealed record FiscalYearClosed(Guid TenantId, DateOnly Start) : ILedgerEvent;
public sealed record FiscalYearReopened(Guid TenantId, DateOnly Start) : ILedgerEvent;

public sealed class FiscalYear
{
    private readonly List<ILedgerEvent> events = [];
    public Guid TenantId { get; private set; }
    public DateOnly Start { get; private set; }
    public DateOnly End { get; private set; }
    public bool IsClosed { get; private set; }
    public bool HasOpeningJournal { get; private set; }
    public IReadOnlyList<ILedgerEvent> Events => events.AsReadOnly();

    private FiscalYear() { }

    public static FiscalYear Restore(Guid tenantId, DateOnly start, bool closed, bool hasOpeningJournal)
    {
        if (tenantId == Guid.Empty || start == default || start.Year == 9999
            || !FinancialYear.IsValidStart(start.Month, start.Day))
            throw new LedgerRuleException("Invalid financial year.");
        return new FiscalYear { TenantId = tenantId, Start = start, End = FinancialYear.EndFrom(start),
            IsClosed = closed, HasOpeningJournal = hasOpeningJournal };
    }

    public void RequirePostingDate(Guid tenantId, DateOnly date)
    {
        if (tenantId != TenantId || date < Start || date > End || IsClosed || !HasOpeningJournal)
            throw new LedgerRuleException("Posting requires an open financial year with an opening journal.");
    }

    // V1 closes the full year without an additional close checklist.
    public void Close()
    {
        if (IsClosed) throw new LedgerRuleException("The financial year is already closed.");
        IsClosed = true;
        events.Add(new FiscalYearClosed(TenantId, Start));
    }

    public void Reopen()
    {
        if (!IsClosed) throw new LedgerRuleException("The financial year is already open.");
        IsClosed = false;
        events.Add(new FiscalYearReopened(TenantId, Start));
    }
}
