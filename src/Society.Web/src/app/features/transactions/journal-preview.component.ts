import { Component, input } from '@angular/core';
import { formatUnits, JournalPreview } from './journal-preview';

@Component({
  selector: 'app-journal-preview',
  styleUrl: './transactions.scss',
  template: `
    <section class="panel">
      <h2>Journal preview</h2>
      <p>Calculated from the selected accounts and allocations.</p>
      <div class="table-wrap"><table><thead><tr><th>Account</th><th>Debit</th><th>Credit</th></tr></thead>
        <tbody>@for (line of preview().lines; track $index) {
          <tr><td>{{ accountName(line.accountId) }}</td><td>{{ line.debit ? format(line.debit) : '—' }}</td>
            <td>{{ line.credit ? format(line.credit) : '—' }}</td></tr>
        }</tbody>
        <tfoot><tr><th>Total</th><th>{{ format(preview().debit) }}</th><th>{{ format(preview().credit) }}</th></tr></tfoot>
      </table></div>
      <p [class.error]="!preview().balanced" role="status">{{ preview().balanced ? 'Debits and credits balance.' : 'Complete the accounts and amounts to balance the journal.' }}</p>
    </section>
  `,
})
export class JournalPreviewComponent {
  readonly preview = input.required<JournalPreview>();
  readonly names = input.required<ReadonlyMap<string, string>>();
  readonly precision = input(2);
  format(value: bigint): string { return formatUnits(value, this.precision()); }
  accountName(id: string): string { return this.names().get(id) ?? 'Select account'; }
}
