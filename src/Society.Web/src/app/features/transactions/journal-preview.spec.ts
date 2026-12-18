import { amountUnits, formatUnits, journalPreview } from './journal-preview';
import { parseLedgerJson, TransactionInput } from './transaction-api.service';

describe('Journal preview', () => {
  const income: TransactionInput = { date: '2026-05-01', kind: 'Income', amount: '100.25', description: 'Donation',
    settlementAccountId: 'bank', destinationAccountId: null,
    allocations: [{ accountId: 'donations', amount: '70.25' }, { accountId: 'fees', amount: '30' }] };

  it('balances split income using exact decimal arithmetic', () => {
    const result = journalPreview(income, 2);
    expect(result.balanced).toBe(true);
    expect(result.debit).toBe(1002500n);
    expect(result.credit).toBe(result.debit);
    expect(result.lines[0].debit).toBe(result.debit);
    expect(journalPreview({ ...income, allocations: [{ accountId: 'donations', amount: '100.24' }] }, 2).balanced).toBe(false);
  });

  it('reverses the settlement side for expenses and validates transfers', () => {
    const expense = journalPreview({ ...income, kind: 'Expense' }, 2);
    expect(expense.lines[0].credit).toBe(1002500n);
    const transfer = { ...income, kind: 'Transfer' as const, destinationAccountId: 'cash', allocations: [] };
    expect(journalPreview(transfer, 2).balanced).toBe(true);
    expect(journalPreview({ ...transfer, destinationAccountId: 'bank' }, 2).balanced).toBe(false);
  });

  it('enforces precision and preserves large JSON amounts', () => {
    expect(amountUnits('1.001', 2)).toBeNull();
    expect(amountUnits('1.0001', 4)).toBe(10001n);
    const parsed = parseLedgerJson<{ amount: string; description: string }>(
      '{"amount":99999999999999.9999,"description":"amount: 123"}');
    expect(parsed.amount).toBe('99999999999999.9999');
    expect(parsed.description).toBe('amount: 123');
    expect(formatUnits(amountUnits(parsed.amount, 4)!, 4)).toBe('9,99,99,99,99,99,999.9999');
  });
});
