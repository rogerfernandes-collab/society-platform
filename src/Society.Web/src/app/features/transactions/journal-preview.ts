import { TransactionDetail, TransactionInput } from './transaction-api.service';

export interface PreviewLine { accountId: string; debit: bigint; credit: bigint; }
export interface JournalPreview { lines: PreviewLine[]; debit: bigint; credit: bigint; balanced: boolean; }
const scale = 10000n;

export function amountUnits(value: string, precision: number): bigint | null {
  const match = /^(\d{1,14})(?:\.(\d+))?$/.exec(value.trim());
  if (!match || (precision !== 2 && precision !== 4) || (match[2]?.length ?? 0) > precision) return null;
  return BigInt(match[1]) * scale + BigInt((match[2] ?? '').padEnd(4, '0'));
}

export function formatUnits(value: bigint, precision: number): string {
  return `${(value / scale).toLocaleString('en-IN')}.${(value % scale).toString().padStart(4, '0').slice(0, precision)}`;
}

// Compare the saved snapshot before posting a separately saved draft.
export function matchesDraft(detail: TransactionDetail, input: TransactionInput): boolean {
  const s = detail.summary;
  const allocations = new Map(detail.allocations.map(a => [a.accountId, amountUnits(a.amount, 4)]));
  return s.status === 'Draft' && s.date === input.date && s.kind === input.kind && s.description === input.description
    && amountUnits(s.amount, 4) === amountUnits(input.amount, 4)
    && detail.settlementAccountId === input.settlementAccountId
    && detail.destinationAccountId === input.destinationAccountId
    && allocations.size === input.allocations.length
    && input.allocations.every(a => allocations.get(a.accountId) === amountUnits(a.amount, 4));
}

export function journalPreview(input: TransactionInput, precision: number): JournalPreview {
  const total = amountUnits(input.amount, precision) ?? 0n;
  const income = input.kind === 'Income';
  const lines: PreviewLine[] = [{
    accountId: input.settlementAccountId, debit: income ? total : 0n, credit: income ? 0n : total
  }];
  if (input.kind === 'Transfer') {
    lines.push({ accountId: input.destinationAccountId ?? '', debit: total, credit: 0n });
  } else {
    for (const allocation of input.allocations) {
      const amount = amountUnits(allocation.amount, precision) ?? 0n;
      lines.push({ accountId: allocation.accountId, debit: income ? 0n : amount, credit: income ? amount : 0n });
    }
  }
  const debit = lines.reduce((n, line) => n + line.debit, 0n);
  const credit = lines.reduce((n, line) => n + line.credit, 0n);
  const ids = lines.map(line => line.accountId);
  const balanced = total > 0n && debit === credit && ids.every(Boolean) && new Set(ids).size === ids.length
    && (input.kind === 'Transfer' || (input.allocations.length > 0 &&
      input.allocations.every(a => (amountUnits(a.amount, precision) ?? 0n) > 0n)));
  return { lines, debit, credit, balanced };
}
