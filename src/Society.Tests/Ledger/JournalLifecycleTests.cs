using Society.Domain.Ledger;
using Xunit;

namespace Society.Tests.Ledger;

public sealed class JournalLifecycleTests
{
    private readonly Guid tenant = Guid.NewGuid();
    private readonly Guid debit = Guid.NewGuid();
    private readonly Guid credit = Guid.NewGuid();
    private readonly DateOnly date = new(2026, 5, 1);

    private FiscalYear Year(bool closed = false, bool opening = true) =>
        FiscalYear.Restore(tenant, new(2026, 4, 1), closed, opening);

    private JournalEntry Draft() => JournalEntry.Create(tenant, Guid.NewGuid(), date,
        [JournalLine.Create(debit, JournalSide.Debit, Money.Create(10.25m, 2)),
         JournalLine.Create(credit, JournalSide.Credit, Money.Create(10.25m, 2))], 2);

    [Fact]
    public void Post_ClosedOrUninitializedYear_LeavesDraftUnchanged()
    {
        var entry = Draft();
        Assert.Throws<LedgerRuleException>(() => entry.Post(Year(closed: true), 2));
        Assert.Throws<LedgerRuleException>(() => entry.Post(Year(opening: false), 2));
        Assert.Equal(JournalState.Draft, entry.State);
        Assert.DoesNotContain(entry.Events, e => e is JournalPosted);
    }

    [Fact]
    public void Reverse_PostedJournal_CreatesExactOffsetAndPreservesOriginal()
    {
        var entry = Draft().Post(Year(), 2);
        var reversal = entry.Reverse(date.AddDays(1), Year(), 2);
        Assert.Equal(JournalState.Posted, entry.State);
        Assert.Equal(JournalState.Posted, reversal.State);
        Assert.NotEqual(entry.Id, reversal.Id);
        Assert.Equal(entry.Id, reversal.ReversesJournalId);
        Assert.Equal(entry.Lines[0].Amount, reversal.Lines[0].Amount);
        Assert.Equal(JournalSide.Debit, entry.Lines[0].Side);
        Assert.Equal(JournalSide.Credit, reversal.Lines[0].Side);
        Assert.Contains(reversal.Events, e => e is JournalReversed);
        Assert.Throws<LedgerRuleException>(() => reversal.Reverse(date.AddDays(2), Year(), 2));
    }

    [Fact]
    public void Reverse_DraftOrEarlierDate_IsRejected()
    {
        var draft = Draft();
        Assert.Throws<LedgerRuleException>(() => draft.Reverse(date, Year(), 2));
        var posted = draft.Post(Year(), 2);
        Assert.Throws<LedgerRuleException>(() => posted.Reverse(date.AddDays(-1), Year(), 2));
    }

    [Fact]
    public void Create_DuplicateAccountLines_IsRejected()
    {
        Assert.Throws<LedgerRuleException>(() => JournalEntry.Create(tenant, Guid.NewGuid(), date,
            [JournalLine.Create(debit, JournalSide.Debit, Money.Create(10, 2)),
             JournalLine.Create(debit, JournalSide.Credit, Money.Create(10, 2))], 2));
    }
}
