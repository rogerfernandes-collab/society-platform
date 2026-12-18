namespace Society.Domain.Ledger;

public enum JournalSide { Debit, Credit }

public sealed class JournalLine
{
    public Guid AccountId { get; }
    public JournalSide Side { get; }
    public Money Amount { get; }

    private JournalLine(Guid accountId, JournalSide side, Money amount)
    {
        AccountId = accountId;
        Side = side;
        Amount = amount;
    }

    public static JournalLine Create(Guid accountId, JournalSide side, Money amount)
    {
        if (accountId == Guid.Empty || !Enum.IsDefined(side) || amount is null)
            throw new LedgerRuleException("A journal line requires an account, side and amount.");
        return new JournalLine(accountId, side, amount);
    }
}

public sealed record JournalEntryCreated(Guid TenantId, Guid JournalEntryId, Guid TransactionId) : ILedgerEvent;

// A journal entry represents a complete balanced posting and is immutable after creation.
public sealed class JournalEntry
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid TransactionId { get; private set; }
    public DateOnly Date { get; private set; }
    public IReadOnlyList<JournalLine> Lines { get; private set; } = [];
    public IReadOnlyList<ILedgerEvent> Events { get; private set; } = [];

    private JournalEntry() { }

    public static JournalEntry Create(Guid tenantId, Guid transactionId, DateOnly date, FiscalYear year,
        IReadOnlyList<JournalLine> lines, int precision)
    {
        if (tenantId == Guid.Empty || transactionId == Guid.Empty || year is null)
            throw new LedgerRuleException("A tenant, transaction and financial year are required.");
        year.RequirePostingDate(tenantId, date);
        if (lines is null || lines.Count is < 2 or > 1001 || lines.Any(l => l is null))
            throw new LedgerRuleException("A journal requires at least two valid lines.");
        var copy = lines.ToArray();
        if (copy.Select(l => l.AccountId).Distinct().Count() != copy.Length)
            throw new LedgerRuleException("A journal may contain only one line per account.");
        // Revalidate against the tenant precision even if Money was created with a different precision.
        foreach (var line in copy) Money.Create(line.Amount.Amount, precision);
        var debits = copy.Where(l => l.Side == JournalSide.Debit).Sum(l => l.Amount.Amount);
        var credits = copy.Where(l => l.Side == JournalSide.Credit).Sum(l => l.Amount.Amount);
        if (debits <= 0 || debits != credits)
            throw new LedgerRuleException("Journal debits and credits must balance.");
        var id = Guid.NewGuid();
        return new JournalEntry { Id = id, TenantId = tenantId, TransactionId = transactionId, Date = date,
            Lines = Array.AsReadOnly(copy), Events = Array.AsReadOnly<ILedgerEvent>([new JournalEntryCreated(tenantId, id, transactionId)]) };
    }
}
