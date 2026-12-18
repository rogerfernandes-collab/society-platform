import { Component, computed, DestroyRef, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { ChartApiService, LedgerAccount } from '../../core/chart-api.service';
import { uiErrorMessage } from '../../core/problem-details';
import { TenantApiService } from '../../core/tenant-api.service';
import { amountUnits, formatUnits, journalPreview } from './journal-preview';
import { JournalPreviewComponent } from './journal-preview.component';
import { TransactionApiService, TransactionDetail } from './transaction-api.service';

@Component({
  selector: 'app-transaction-detail',
  imports: [RouterLink, FormsModule, JournalPreviewComponent],
  styleUrl: './transactions.scss',
  template: `
    <section class="page">
      <a [routerLink]="['/tenant', tenant(), 'transactions']">← Transactions</a>
      <div class="eyebrow">ACCOUNTING</div>
      <div class="heading"><h1>Transaction details</h1>
        @if (canEdit() && detail()?.summary?.status === 'Draft') {
          <a class="primary" [routerLink]="['/tenant', tenant(), 'transactions', id(), 'edit']">Edit draft</a>
        }
      </div>
      @if (loading()) { <p role="status">Loading transaction…</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p><button type="button" (click)="reload()">Retry</button> }
      @if (detail(); as d) {
        <div class="actions">
          @if (canPost() && d.summary.status === 'Draft') {
            <button type="button" [disabled]="busy()" (click)="post()">Post to ledger</button>
          }
          @if (isAdmin() && d.summary.status === 'Posted') {
            <label>Reversal date<input type="date" [(ngModel)]="reversalDate" [min]="d.summary.date"></label>
            <button type="button" [disabled]="busy() || !reversalDate || reversalDate < d.summary.date" (click)="reverse()">Reverse entry</button>
          }
        </div>
        <section class="panel">
          <h2>{{ d.summary.description }}</h2>
          <dl><dt>Date</dt><dd>{{ d.summary.date }}</dd><dt>Type</dt><dd>{{ d.summary.kind }}</dd>
            <dt>Status</dt><dd>{{ d.summary.status }}</dd><dt>Amount (INR)</dt><dd>{{ money(d.summary.amount) }}</dd>
            <dt>Settlement account</dt><dd>{{ name(d.settlementAccountId) }}</dd>
            @if (d.destinationAccountId) { <dt>Destination</dt><dd>{{ name(d.destinationAccountId) }}</dd> }
          </dl>
          @if (d.allocations.length) {
            <h3>Allocations</h3>
            <table><thead><tr><th>Account</th><th>Amount (INR)</th></tr></thead>
              <tbody>@for (a of d.allocations; track a.accountId) {
                <tr><td>{{ name(a.accountId) }}</td><td>{{ money(a.amount) }}</td></tr>
              }</tbody></table>
          }
        </section>
        @if (d.summary.status === 'Draft') {
          <app-journal-preview [preview]="preview()!" [names]="names()" [precision]="precision()"></app-journal-preview>
        }
      }
    </section>
  `,
})
export class TransactionDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { initialValue: this.route.snapshot.paramMap });
  readonly tenant = computed(() => this.params().get('tenantId') ?? '');
  readonly id = computed(() => this.params().get('id') ?? '');
  private readonly api = inject(TransactionApiService);
  private readonly chart = inject(ChartApiService);
  private readonly tenants = inject(TenantApiService);
  private readonly destroy = inject(DestroyRef);
  readonly detail = signal<TransactionDetail | null>(null);
  readonly canEdit = signal(false);
  readonly canPost = signal(false);
  readonly isAdmin = signal(false);
  readonly busy = signal(false);
  reversalDate = new Date(Date.now() + 330 * 60000).toISOString().slice(0, 10);
  readonly precision = signal(2);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly names = signal<ReadonlyMap<string, string>>(new Map());
  private readonly refresh = signal(0);
  readonly preview = computed(() => {
    const d = this.detail();
    return d ? journalPreview({ date: d.summary.date, kind: d.summary.kind, amount: d.summary.amount,
      description: d.summary.description, settlementAccountId: d.settlementAccountId,
      destinationAccountId: d.destinationAccountId, allocations: d.allocations }, this.precision()) : null;
  });

  constructor() {
    effect(onCleanup => {
      const tenant = this.tenant(), id = this.id();
      this.refresh();
      this.detail.set(null); this.loading.set(true); this.error.set(''); this.canEdit.set(false); this.canPost.set(false); this.isAdmin.set(false);
      const sub = forkJoin({ detail: this.api.get(tenant, id), chart: this.chart.get(tenant),
        settings: this.tenants.getAccountingSettings(tenant), access: this.tenants.getTenantAccess(tenant) }).subscribe({
        next: r => {
          this.names.set(new Map(r.chart.accounts.map((a: LedgerAccount) => [a.accountId, `${a.code} · ${a.name}`])));
          this.precision.set(r.settings.amountDecimalPlaces); this.canEdit.set(r.access.accessLevel === 'write');
          this.canPost.set(r.access.accessLevel === 'write' || r.access.isTenantAdmin); this.isAdmin.set(r.access.isTenantAdmin);
          this.detail.set(r.detail); this.loading.set(false);
        },
        error: (e: unknown) => { this.loading.set(false); this.error.set(uiErrorMessage(e, 'Transaction could not be loaded.')); },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }
  reload(): void { this.refresh.update(n => n + 1); }
  post(): void {
    const d = this.detail();
    if (!d || !this.canPost() || this.busy() || !window.confirm('Post this draft to the ledger?')) return;
    this.run(this.api.post(this.tenant(), d.summary.id, d.summary.version));
  }
  reverse(): void {
    const d = this.detail();
    if (!d || !this.isAdmin() || this.busy() || !this.reversalDate || this.reversalDate < d.summary.date ||
      !window.confirm('Create an offsetting reversal journal?')) return;
    this.run(this.api.reverse(this.tenant(), d.summary.id, d.summary.version, this.reversalDate));
  }
  private run(request: import('rxjs').Observable<void>): void {
    const tenant = this.tenant(), id = this.id();
    this.busy.set(true); this.error.set('');
    request.pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: () => { this.busy.set(false); if (tenant === this.tenant() && id === this.id()) this.reload(); },
      error: (e: unknown) => { this.busy.set(false); if (tenant === this.tenant() && id === this.id()) this.error.set(uiErrorMessage(e, 'Ledger action failed.')); },
    });
  }
  name(id: string): string { return this.names().get(id) ?? id; }
  money(value: string): string { return formatUnits(amountUnits(value, 4) ?? 0n, this.precision()); }
}
