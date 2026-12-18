namespace Society.Domain.Ledger;

public enum JournalSide { Debit, Credit }
public enum JournalState { Draft, Posted }

public sealed class JournalLine
{
    public Guid AccountId { get; }
    public JournalSide Side { get; }
    public Money Amount { get; }

    private JournalLine(Guid accountId, JournalSide side, Money amount)
    { AccountId = accountId; Side = side; Amount = amount; }

    public static JournalLine Create(Guid accountId, JournalSide side, Money amount)
    {
        if (accountId == Guid.Empty || !Enum.IsDefined(side) || amount is null)
            throw new LedgerRuleException("A journal line requires an account, side and amount.");
        return new(accountId, side, amount);
    }
}

public sealed record JournalEntryCreated(Guid TenantId, Guid JournalEntryId, Guid TransactionId) : ILedgerEvent;
public sealed record JournalPosted(Guid TenantId, Guid JournalEntryId, Guid TransactionId) : ILedgerEvent;
public sealed record JournalReversed(Guid TenantId, Guid OriginalJournalId, Guid ReversalJournalId) : ILedgerEvent;

public sealed class JournalEntry
{
    private readonly List<ILedgerEvent> events = [];
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid TransactionId { get; private set; }
    public DateOnly Date { get; private set; }
    public Guid? ReversesJournalId { get; private set; }
    public JournalState State { get; private set; }
    public IReadOnlyList<JournalLine> Lines { get; private set; } = [];
    public IReadOnlyList<ILedgerEvent> Events => events.AsReadOnly();

    private JournalEntry() { }

    public static JournalEntry Create(Guid tenantId, Guid transactionId, DateOnly date, IReadOnlyList<JournalLine> lines, int precision)
    {
        if (tenantId == Guid.Empty || transactionId == Guid.Empty || date == default)
            throw new LedgerRuleException("A tenant, transaction and date are required.");
        ValidateLines(lines, precision);
        var entry = new JournalEntry { Id = Guid.NewGuid(), TenantId = tenantId, TransactionId = transactionId,
            Date = date, Lines = Array.AsReadOnly(lines.ToArray()), State = JournalState.Draft };
        entry.events.Add(new JournalEntryCreated(tenantId, entry.Id, transactionId));
        return entry;
    }

    public static JournalEntry Create(Guid tenantId, Guid transactionId, DateOnly date, FiscalYear year,
        IReadOnlyList<JournalLine> lines, int precision) => Create(tenantId, transactionId, date, lines, precision).Post(year, precision);

    public JournalEntry Post(FiscalYear year, int precision)
    {
        if (State != JournalState.Draft || year is null) throw new LedgerRuleException("Only drafts can be posted.");
        year.RequirePostingDate(TenantId, Date);
        ValidateLines(Lines, precision);
        State = JournalState.Posted;
        events.Add(new JournalPosted(TenantId, Id, TransactionId));
        return this;
    }

    public JournalEntry Reverse(DateOnly date, FiscalYear year, int precision)
    {
        if (State != JournalState.Posted || ReversesJournalId.HasValue || date < Date)
            throw new LedgerRuleException("Only an original posted journal can be reversed on or after its date.");
        var lines = Lines.Select(l => JournalLine.Create(l.AccountId,
            l.Side == JournalSide.Debit ? JournalSide.Credit : JournalSide.Debit, l.Amount)).ToArray();
        var reversal = Create(TenantId, TransactionId, date, lines, precision);
        reversal.ReversesJournalId = Id;
        reversal.Post(year, precision);
        reversal.events.Add(new JournalReversed(TenantId, Id, reversal.Id));
        return reversal;
    }

    public static JournalEntry RestorePosted(Guid id, Guid tenantId, Guid transactionId, DateOnly date,
        IReadOnlyList<JournalLine> lines, int precision, Guid? reversesJournalId = null)
    {
        if (id == Guid.Empty || tenantId == Guid.Empty || transactionId == Guid.Empty || date == default
            || reversesJournalId == Guid.Empty || reversesJournalId == id)
            throw new LedgerRuleException("Invalid posted journal identity.");
        ValidateLines(lines, precision);
        return new JournalEntry { Id = id, TenantId = tenantId, TransactionId = transactionId, Date = date,
            Lines = Array.AsReadOnly(lines.ToArray()), State = JournalState.Posted, ReversesJournalId = reversesJournalId };
    }

    private static void ValidateLines(IReadOnlyList<JournalLine> lines, int precision)
    {
        if (lines is null || lines.Count is < 2 or > 1001 || lines.Any(l => l is null)
            || lines.Select(l => l.AccountId).Distinct().Count() != lines.Count)
            throw new LedgerRuleException("A journal requires distinct valid account lines.");
        foreach (var line in lines) Money.Create(line.Amount.Amount, precision);
        var debits = lines.Where(l => l.Side == JournalSide.Debit).Sum(l => l.Amount.Amount);
        var credits = lines.Where(l => l.Side == JournalSide.Credit).Sum(l => l.Amount.Amount);
        if (debits <= 0 || debits != credits) throw new LedgerRuleException("Journal debits and credits must balance.");
    }
}
