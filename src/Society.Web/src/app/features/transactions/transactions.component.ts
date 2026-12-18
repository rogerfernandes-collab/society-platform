import { Component, computed, DestroyRef, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { TenantApiService } from '../../core/tenant-api.service';
import { uiErrorMessage } from '../../core/problem-details';
import { amountUnits, formatUnits } from './journal-preview';
import { TransactionApiService, TransactionFilters, TransactionKind, TransactionPage, TransactionStatus } from './transaction-api.service';

@Component({
  selector: 'app-transactions',
  imports: [FormsModule, RouterLink],
  styleUrl: './transactions.scss',
  template: `
    <section class="page">
      <div class="eyebrow">ACCOUNTING</div>
      <div class="heading"><h1>Transactions</h1>
        @if (canWrite()) { <a class="primary" [routerLink]="['/tenant', tenant(), 'transactions', 'new']">New transaction</a> }
      </div>
      <p>Review income, expenses and transfers for this organisation.</p>
      <form class="panel filters" (ngSubmit)="apply()">
        <label>From<input type="date" name="from" [(ngModel)]="from"></label>
        <label>To<input type="date" name="to" [(ngModel)]="to"></label>
        <label>Type<select name="kind" [(ngModel)]="kind"><option value="">All types</option>
          <option value="Income">Income</option><option value="Expense">Expense</option><option value="Transfer">Transfer</option></select></label>
        <label>Status<select name="status" [(ngModel)]="status"><option value="">All statuses</option>
          <option value="Draft">Draft</option><option value="Posted">Posted</option><option value="Reversed">Reversed</option></select></label>
        <button type="submit">Apply filters</button>
      </form>
      @if (loading()) { <p role="status">Loading transactions…</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p><button type="button" (click)="reload()">Retry</button> }
      @if (page(); as result) {
        <div class="panel table-wrap">
          @if (result.items.length === 0) { <p>No transactions match these filters.</p> }
          @else {
            <table><thead><tr><th>Date</th><th>Type</th><th>Description</th><th>Amount (INR)</th><th>Status</th></tr></thead>
              <tbody>@for (item of result.items; track item.id) {
                <tr><td>{{ item.date }}</td><td>{{ item.kind }}</td>
                  <td><a [routerLink]="['/tenant', tenant(), 'transactions', item.id]">{{ item.description }}</a></td>
                  <td>{{ money(item.amount) }}</td><td>{{ item.status }}
                    @if (canPost() && item.status === 'Draft') {
                      <button type="button" class="secondary" [disabled]="busy()" (click)="post(item.id, item.version)">Post</button>
                    }
                  </td></tr>
              }</tbody></table>
          }
          <div class="heading pagination">
            <span>{{ result.total }} transaction(s)</span>
            <div class="actions"><button type="button" [disabled]="filters().offset === 0" (click)="pageBy(-1)">Previous</button>
              <button type="button" [disabled]="filters().offset + filters().limit >= result.total" (click)="pageBy(1)">Next</button></div>
          </div>
        </div>
      }
    </section>
  `,
})
export class TransactionsComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { initialValue: this.route.snapshot.paramMap });
  readonly tenant = computed(() => this.params().get('tenantId') ?? '');
  private readonly api = inject(TransactionApiService);
  private readonly tenants = inject(TenantApiService);
  private readonly destroy = inject(DestroyRef);
  readonly page = signal<TransactionPage | null>(null);
  readonly canWrite = signal(false);
  readonly canPost = signal(false);
  readonly busy = signal(false);
  readonly precision = signal(2);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly filters = signal<TransactionFilters>({ offset: 0, limit: 50 });
  private readonly refresh = signal(0);
  from = ''; to = ''; kind: TransactionKind | '' = ''; status: TransactionStatus | '' = '';

  constructor() {
    effect(onCleanup => {
      const tenant = this.tenant(), filters = this.filters();
      this.refresh();
      this.page.set(null); this.canWrite.set(false); this.canPost.set(false); this.error.set(''); this.loading.set(true);
      const sub = forkJoin({ page: this.api.list(tenant, filters), access: this.tenants.getTenantAccess(tenant),
        settings: this.tenants.getAccountingSettings(tenant) }).subscribe({
        next: r => { this.page.set(r.page); this.precision.set(r.settings.amountDecimalPlaces);
          this.canWrite.set(r.access.accessLevel === 'write');
          this.canPost.set(r.access.accessLevel === 'write' || r.access.isTenantAdmin); this.loading.set(false); },
        error: (e: unknown) => { this.loading.set(false); this.error.set(uiErrorMessage(e, 'Transactions could not be loaded.')); },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }
  apply(): void {
    if (this.from && this.to && this.from > this.to) { this.error.set('The end date must follow the start date.'); return; }
    this.filters.set({ from: this.from || undefined, to: this.to || undefined, kind: this.kind || undefined,
      status: this.status || undefined, offset: 0, limit: 50 });
  }
  pageBy(direction: -1 | 1): void {
    this.filters.update(f => ({ ...f, offset: Math.max(0, f.offset + direction * f.limit) }));
  }
  reload(): void { this.refresh.update(n => n + 1); }
  post(id: string, version: number): void {
    if (!this.canPost() || this.busy() || !window.confirm('Post this draft to the ledger? Posted entries cannot be edited.')) return;
    const tenant = this.tenant();
    this.busy.set(true); this.error.set('');
    this.api.post(tenant, id, version).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: () => { this.busy.set(false); if (tenant === this.tenant()) this.reload(); },
      error: (e: unknown) => { this.busy.set(false); if (tenant === this.tenant()) this.error.set(uiErrorMessage(e, 'Posting failed.')); },
    });
  }
  money(value: string): string { return formatUnits(amountUnits(value, 4) ?? 0n, this.precision()); }
}
