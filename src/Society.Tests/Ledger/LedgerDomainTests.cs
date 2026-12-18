using Society.Domain.Ledger;
using Xunit;

namespace Society.Tests.Ledger;

public sealed class LedgerDomainTests
{
    private readonly Guid tenant = Guid.NewGuid();
    private readonly Guid cash = Guid.NewGuid();
    private readonly Guid income = Guid.NewGuid();
    private FiscalYear Year(bool closed = false, bool opening = true) =>
        FiscalYear.Restore(tenant, new(2026, 4, 1), closed, opening);

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    [InlineData(1.001, 2)]
    [InlineData(1, 3)]
    public void Money_rejects_invalid_amounts(double amount, int precision) =>
        Assert.Throws<LedgerRuleException>(() => Money.Create((decimal)amount, precision));

    [Fact]
    public void Journal_requires_balanced_positive_lines_and_preserves_its_input()
    {
        var lines = new List<JournalLine>
        {
            JournalLine.Create(cash, JournalSide.Debit, Money.Create(12.34m, 2)),
            JournalLine.Create(income, JournalSide.Credit, Money.Create(12.34m, 2))
        };
        var entry = JournalEntry.Create(tenant, Guid.NewGuid(), new(2026, 5, 1), Year(), lines, 2);
        lines.Clear();
        Assert.Equal(2, entry.Lines.Count);
        Assert.IsType<JournalEntryCreated>(entry.Events[0]);
        Assert.IsType<JournalPosted>(entry.Events[1]);
        Assert.Throws<LedgerRuleException>(() => JournalEntry.Create(tenant, Guid.NewGuid(), new(2026, 5, 1), Year(),
            [entry.Lines[0], JournalLine.Create(income, JournalSide.Credit, Money.Create(12m, 2))], 2));
    }

    [Fact]
    public void Posted_journal_is_immutable_and_reversal_offsets_without_changing_original()
    {
        var date = new DateOnly(2026, 5, 1);
        var entry = JournalEntry.Create(tenant, Guid.NewGuid(), date, Year(),
            [JournalLine.Create(cash, JournalSide.Debit, Money.Create(10, 2)),
             JournalLine.Create(income, JournalSide.Credit, Money.Create(10, 2))], 2);
        Assert.Throws<LedgerRuleException>(() => entry.Post(Year(), 2));
        Assert.Throws<LedgerRuleException>(() => entry.Reverse(date, Year(closed: true), 2));
        var reversal = entry.Reverse(date.AddDays(1), Year(), 2);
        Assert.Equal(entry.Id, reversal.ReversesJournalId);
        Assert.Equal(JournalSide.Debit, entry.Lines[0].Side);
        Assert.Equal(JournalSide.Credit, reversal.Lines[0].Side);
        Assert.Throws<LedgerRuleException>(() => reversal.Reverse(date.AddDays(2), Year(), 2));
    }

    [Fact]
    public void Journal_rejects_invalid_line_and_tenant_precision()
    {
        Assert.Throws<LedgerRuleException>(() => JournalLine.Create(Guid.Empty, JournalSide.Debit, Money.Create(1, 2)));
        Assert.Throws<LedgerRuleException>(() => JournalLine.Create(cash, (JournalSide)99, Money.Create(1, 2)));
        var amount = Money.Create(1.0001m, 4);
        Assert.Throws<LedgerRuleException>(() => JournalEntry.Create(tenant, Guid.NewGuid(), new(2026, 5, 1), Year(),
            [JournalLine.Create(cash, JournalSide.Debit, amount), JournalLine.Create(income, JournalSide.Credit, amount)], 2));
    }

    [Fact]
    public void Fiscal_year_enforces_boundaries_opening_and_close()
    {
        var year = Year();
        Assert.Equal(new DateOnly(2027, 3, 31), year.End);
        year.RequirePostingDate(tenant, year.Start);
        year.RequirePostingDate(tenant, year.End);
        Assert.Throws<LedgerRuleException>(() => year.RequirePostingDate(tenant, year.End.AddDays(1)));
        Assert.Throws<LedgerRuleException>(() => year.RequirePostingDate(Guid.NewGuid(), year.Start));
        Assert.Throws<LedgerRuleException>(() => Year(opening: false).RequirePostingDate(tenant, year.Start));
        year.Close();
        Assert.Throws<LedgerRuleException>(() => year.RequirePostingDate(tenant, year.Start));
        Assert.Throws<LedgerRuleException>(year.Close);
        year.Reopen();
        year.RequirePostingDate(tenant, year.Start);
        Assert.Throws<LedgerRuleException>(year.Reopen);
        Assert.Equal(2, year.Events.Count);
    }

    [Fact]
    public void Draft_creates_balanced_income_journal_and_rejects_other_tenant_accounts()
    {
        var accounts = new Dictionary<Guid, LedgerAccountReference>
        {
            [cash] = new(tenant, cash, LedgerAccountKind.Cash, true, true),
            [income] = new(tenant, income, LedgerAccountKind.Income, true, true)
        };
        TransactionDraft Create() => TransactionDraft.Create(tenant, new(2026, 5, 1), TransactionKind.Income,
            Money.Create(25, 2), " Donation ", cash, null, [new(income, Money.Create(25, 2))], 2, accounts);
        var draft = Create();
        Assert.Equal("Donation", draft.Description);
        var journal = draft.PrepareJournal(Year(), 2);
        Assert.Equal(JournalSide.Debit, journal.Lines[0].Side);
        Assert.Equal(JournalSide.Credit, journal.Lines[1].Side);
        accounts[income] = accounts[income] with { TenantId = Guid.NewGuid() };
        Assert.Throws<LedgerRuleException>(Create);
    }

    [Fact]
    public void Draft_rejects_unbalanced_allocations_and_same_account_transfers()
    {
        var accounts = new Dictionary<Guid, LedgerAccountReference>
        {
            [cash] = new(tenant, cash, LedgerAccountKind.Cash, true, true),
            [income] = new(tenant, income, LedgerAccountKind.Income, true, true)
        };
        Assert.Throws<LedgerRuleException>(() => TransactionDraft.Create(tenant, new(2026, 5, 1), TransactionKind.Income,
            Money.Create(25, 2), "Donation", cash, null, [new(income, Money.Create(24, 2))], 2, accounts));
        Assert.Throws<LedgerRuleException>(() => TransactionDraft.Create(tenant, new(2026, 5, 1), TransactionKind.Transfer,
            Money.Create(25, 2), "Transfer", cash, cash, [], 2, accounts));
    }
}
