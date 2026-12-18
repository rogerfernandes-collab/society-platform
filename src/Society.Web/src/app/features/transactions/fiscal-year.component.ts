import { Component, computed, DestroyRef, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { uiErrorMessage } from '../../core/problem-details';
import { TenantApiService } from '../../core/tenant-api.service';
import { FiscalYearView, TransactionApiService } from './transaction-api.service';

@Component({
  selector: 'app-fiscal-year',
  imports: [FormsModule, RouterLink],
  styleUrl: './transactions.scss',
  template: `
    <section class="page">
      <a [routerLink]="['/tenant', tenant(), 'transactions']">← Transactions</a>
      <div class="eyebrow">ACCOUNTING</div><h1>Financial year</h1>
      <p>Close or reopen a full financial year. Closed years block new postings.</p>
      <form class="panel filters" (ngSubmit)="lookup()">
        <label>Date within financial year<input type="date" name="date" [(ngModel)]="date" required></label>
        <button type="submit">Find year</button>
        <button class="secondary" type="button" (click)="current()">Current year</button>
      </form>
      @if (loading()) { <p role="status">Loading financial year…</p> }
      @if (error()) { <p role="alert" class="error">{{ error() }}</p><button type="button" (click)="reload()">Reload year</button> }
      @if (year(); as y) {
        <section class="panel">
          <h2>{{ y.start }} to {{ y.end }}</h2>
          <p>Status · {{ y.isClosed ? 'Closed' : 'Open' }}</p>
          <p>Opening journal · {{ y.hasOpeningJournal ? 'Posted' : 'Not posted' }}</p>
          @if (isAdmin()) {
            <button type="button" [disabled]="busy()" (click)="change(y.isClosed ? 'reopen' : 'close')">
              {{ y.isClosed ? 'Reopen year' : 'Close year' }}
            </button>
          } @else { <p>Only a Tenant Admin can close or reopen a year.</p> }
        </section>
      }
    </section>
  `,
})
export class FiscalYearComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { initialValue: this.route.snapshot.paramMap });
  readonly tenant = computed(() => this.params().get('tenantId') ?? '');
  private readonly api = inject(TransactionApiService);
  private readonly tenants = inject(TenantApiService);
  private readonly destroy = inject(DestroyRef);
  private readonly selectedDate = signal<string | undefined>(undefined);
  private readonly refresh = signal(0);
  readonly year = signal<FiscalYearView | null>(null);
  readonly isAdmin = signal(false);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal('');
  date = '';

  constructor() {
    effect(onCleanup => {
      const tenant = this.tenant(), date = this.selectedDate();
      this.refresh();
      this.year.set(null); this.error.set(''); this.isAdmin.set(false); this.loading.set(true);
      const sub = forkJoin({ year: this.api.fiscalYear(tenant, date), access: this.tenants.getTenantAccess(tenant) }).subscribe({
        next: r => { this.year.set(r.year); this.isAdmin.set(r.access.isTenantAdmin); this.loading.set(false); },
        error: (e: unknown) => { this.loading.set(false); this.error.set(uiErrorMessage(e, 'Financial year could not be loaded.')); },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }
  lookup(): void { if (this.date) { this.selectedDate.set(this.date); this.reload(); } }
  current(): void { this.date = ''; this.selectedDate.set(undefined); this.reload(); }
  reload(): void { this.refresh.update(n => n + 1); }
  change(action: 'close' | 'reopen'): void {
    const year = this.year(), tenant = this.tenant();
    if (!year || !this.isAdmin() || this.busy() ||
      !window.confirm(`${action === 'close' ? 'Close' : 'Reopen'} the full financial year ${year.start}?`)) return;
    this.busy.set(true); this.error.set('');
    this.api.changeYear(tenant, year, action).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: () => { this.busy.set(false); if (tenant === this.tenant()) this.reload(); },
      error: (e: unknown) => { this.busy.set(false); if (tenant === this.tenant()) this.error.set(uiErrorMessage(e, 'Year status could not be changed.')); },
    });
  }
}
