namespace Society.Domain.Ledger;

public enum TransactionKind { Income, Expense, Transfer }
public enum LedgerAccountKind { Cash, Bank, Income, Expense, Other }
public sealed record LedgerAccountReference(Guid TenantId, Guid Id, LedgerAccountKind Kind, bool IsActive, bool IsPostable);
public sealed record DraftAllocation(Guid AccountId, Money Amount);
public sealed record TransactionDraftCreated(Guid TenantId, Guid TransactionId) : ILedgerEvent;
public sealed record TransactionDraftRevised(Guid TenantId, Guid TransactionId) : ILedgerEvent;

public sealed class TransactionDraft
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public DateOnly Date { get; private set; }
    public TransactionKind Kind { get; private set; }
    public Money Amount { get; private set; } = null!;
    public string Description { get; private set; } = "";
    public Guid SettlementAccountId { get; private set; }
    public Guid? DestinationAccountId { get; private set; }
    public IReadOnlyList<DraftAllocation> Allocations { get; private set; } = [];
    public IReadOnlyList<ILedgerEvent> Events { get; private set; } = [];

    private TransactionDraft() { }

    public static TransactionDraft Revision(Guid id, TransactionDraft validated)
    {
        if (id == Guid.Empty || validated is null) throw new LedgerRuleException("A draft identifier is required.");
        return new TransactionDraft { Id = id, TenantId = validated.TenantId, Date = validated.Date,
            Kind = validated.Kind, Amount = validated.Amount, Description = validated.Description,
            SettlementAccountId = validated.SettlementAccountId, DestinationAccountId = validated.DestinationAccountId,
            Allocations = validated.Allocations, Events = Array.AsReadOnly<ILedgerEvent>([new TransactionDraftRevised(validated.TenantId, id)]) };
    }

    public static TransactionDraft Create(Guid tenantId, DateOnly date, TransactionKind kind, Money amount,
        string? description, Guid settlementAccountId, Guid? destinationAccountId,
        IReadOnlyList<DraftAllocation> allocations, int precision, IReadOnlyDictionary<Guid, LedgerAccountReference> accounts)
    {
        var text = description?.Trim();
        if (tenantId == Guid.Empty || date == default || !Enum.IsDefined(kind) || amount is null
            || string.IsNullOrEmpty(text) || text.Length > 1000 || allocations is null || allocations.Count > 1000)
            throw new LedgerRuleException("Provide a valid tenant, date, type, amount and description.");
        Money.Create(amount.Amount, precision);
        RequireAccount(tenantId, settlementAccountId, accounts, LedgerAccountKind.Cash, LedgerAccountKind.Bank);
        var copy = allocations.ToArray();
        if (kind == TransactionKind.Transfer)
        {
            if (destinationAccountId is null || destinationAccountId == settlementAccountId || copy.Length != 0)
                throw new LedgerRuleException("A transfer requires two different settlement accounts and no allocations.");
            RequireAccount(tenantId, destinationAccountId.Value, accounts, LedgerAccountKind.Cash, LedgerAccountKind.Bank);
        }
        else
        {
            if (destinationAccountId is not null || copy.Length == 0 || copy.Any(a => a is null || a.Amount is null)
                || copy.Select(a => a.AccountId).Distinct().Count() != copy.Length)
                throw new LedgerRuleException("Provide distinct account allocations.");
            foreach (var allocation in copy)
            {
                Money.Create(allocation.Amount.Amount, precision);
                RequireAccount(tenantId, allocation.AccountId, accounts,
                    kind == TransactionKind.Income ? LedgerAccountKind.Income : LedgerAccountKind.Expense);
            }
            if (copy.Sum(a => a.Amount.Amount) != amount.Amount)
                throw new LedgerRuleException("Allocations must total the transaction amount.");
        }
        var id = Guid.NewGuid();
        return new TransactionDraft { Id = id, TenantId = tenantId, Date = date, Kind = kind, Amount = amount,
            Description = text, SettlementAccountId = settlementAccountId, DestinationAccountId = destinationAccountId,
            Allocations = Array.AsReadOnly(copy), Events = Array.AsReadOnly<ILedgerEvent>([new TransactionDraftCreated(tenantId, id)]) };
    }

    public JournalEntry PrepareJournal(FiscalYear year, int precision)
    {
        var income = Kind == TransactionKind.Income;
        var lines = new List<JournalLine>
        {
            JournalLine.Create(SettlementAccountId, income ? JournalSide.Debit : JournalSide.Credit, Amount)
        };
        if (Kind == TransactionKind.Transfer)
            lines.Add(JournalLine.Create(DestinationAccountId!.Value, JournalSide.Debit, Amount));
        else
            lines.AddRange(Allocations.Select(a => JournalLine.Create(a.AccountId, income ? JournalSide.Credit : JournalSide.Debit, a.Amount)));
        return JournalEntry.Create(TenantId, Id, Date, year, lines, precision);
    }

    private static void RequireAccount(Guid tenant, Guid id, IReadOnlyDictionary<Guid, LedgerAccountReference> accounts,
        params LedgerAccountKind[] kinds)
    {
        if (id == Guid.Empty || !accounts.TryGetValue(id, out var account) || account.Id != id || account.TenantId != tenant
            || !account.IsActive || !account.IsPostable || !kinds.Contains(account.Kind))
            throw new LedgerRuleException("An account is unavailable or unsuitable for this transaction.");
    }
}
