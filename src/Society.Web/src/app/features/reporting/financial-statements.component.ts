import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal, effect } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { uiErrorMessage } from '../../core/problem-details';
import { TransactionApiService } from '../transactions/transaction-api.service';
import { FinancialReport, ReportClass, ReportFilters, ReportKind, ReportingApiService } from './reporting-api.service';

@Component({
  selector: 'app-financial-statements',
  imports: [FormsModule, DecimalPipe],
  styleUrl: '../transactions/transactions.scss',
  template: `
    <section class="page">
      <div class="eyebrow">REPORTING</div>
      <h1>Financial statements</h1>
      <p>Basic statements from posted ledger entries. Amounts are in INR.</p>
      <form class="panel filters" (ngSubmit)="apply()">
        <label>Statement<select name="kind" [(ngModel)]="kind">
          <option value="income-expense">Income &amp; Expense</option><option value="balance-sheet">Balance Sheet</option>
        </select></label>
        <label>Financial year start<input type="date" name="start" [(ngModel)]="start" required></label>
        <label>As of<input type="date" name="asOf" [(ngModel)]="asOf" required></label>
        <label><input type="checkbox" name="compare" [(ngModel)]="compare"> Compare previous year</label>
        <button type="submit" [disabled]="initializing()">Apply filters</button>
      </form>
      @if (loading() || initializing()) { <p role="status">Loading statement…</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p><button type="button" (click)="retry()">Retry</button> }
      @if (report(); as r) {
        <div class="panel table-wrap">
          <div class="heading"><h2>{{ selectedKind() === 'income-expense' ? 'Income & Expense' : 'Balance Sheet' }}</h2>
            <div class="actions">
              <button type="button" [disabled]="downloading()" (click)="download('pdf')">PDF</button>
              <button type="button" [disabled]="downloading()" (click)="download('xlsx')">Excel</button>
            </div>
          </div>
          <p>{{ r.fiscalYearStart }} to {{ r.asOf }}</p>
          @if (comparison() && r.previousYear !== 'Available') {
            <p>Previous year: {{ r.previousYear === 'NotApplicable' ? 'Not applicable' : 'Unavailable' }}</p>
          }
          @if (!r.rows.length) { <p>No posted balances are available.</p> }
          @else {
            <table>
              <thead><tr><th>Account</th><th>Current year</th>
                @if (comparison()) { <th>Previous year</th><th>Variance</th> }
              </tr></thead>
              <tbody>
                @for (group of groups(); track group) {
                  <tr><th colspan="4">{{ group }}</th></tr>
                  @for (row of r.rows; track $index) {
                    @if (row.class === group) {
                      <tr><td>{{ row.code }} {{ row.name }}</td><td>{{ row.current | number:'1.2-4' }}</td>
                        @if (comparison()) { <td>{{ row.previous === null ? '—' : (row.previous | number:'1.2-4') }}</td>
                          <td>{{ row.variance === null ? '—' : (row.variance | number:'1.2-4') }}</td> }
                      </tr>
                    }
                  }
                }
                <tr><th>{{ selectedKind() === 'income-expense' ? 'Surplus / deficit' : 'Liabilities and equity' }}</th>
                  <th>{{ total(r) | number:'1.2-4' }}</th>
                  @if (comparison()) { <th>{{ previousTotal(r) === null ? '—' : (previousTotal(r) | number:'1.2-4') }}</th><th></th> }
                </tr>
              </tbody>
            </table>
          }
        </div>
      }
    </section>
  `,
})
export class FinancialStatementsComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { initialValue: this.route.snapshot.paramMap });
  private readonly tenant = computed(() => this.params().get('tenantId') ?? '');
  private readonly api = inject(ReportingApiService);
  private readonly years = inject(TransactionApiService);
  private readonly destroy = inject(DestroyRef);
  readonly report = signal<FinancialReport | null>(null);
  readonly error = signal('');
  readonly loading = signal(false);
  readonly initializing = signal(true);
  readonly downloading = signal(false);
  readonly selectedKind = signal<ReportKind>('income-expense');
  readonly comparison = signal(true);
  readonly groups = computed<ReportClass[]>(() => this.selectedKind() === 'income-expense'
    ? ['Income', 'Expense'] : ['Asset', 'Liability', 'Equity']);
  private readonly filters = signal<ReportFilters | null>(null);
  private readonly refresh = signal(0);
  kind: ReportKind = 'income-expense';
  start = ''; asOf = ''; compare = true;

  constructor() {
    effect(onCleanup => {
      const tenant = this.tenant();
      this.initializing.set(true); this.filters.set(null); this.report.set(null); this.error.set('');
      const sub = this.years.fiscalYear(tenant).subscribe({
        next: year => { this.start = year.start; this.asOf = year.end; this.initializing.set(false); this.apply(); },
        error: (e: unknown) => { this.initializing.set(false); this.error.set(uiErrorMessage(e, 'Financial year could not be loaded.')); },
      });
      onCleanup(() => sub.unsubscribe());
    });
    effect(onCleanup => {
      const tenant = this.tenant(), filters = this.filters(), kind = this.selectedKind();
      this.refresh();
      if (!filters) return;
      this.loading.set(true); this.report.set(null); this.error.set('');
      const sub = this.api.get(tenant, kind, filters).subscribe({
        next: r => { this.report.set(r); this.loading.set(false); },
        error: (e: unknown) => { this.loading.set(false); this.error.set(uiErrorMessage(e, 'Statement could not be loaded.')); },
      });
      onCleanup(() => sub.unsubscribe());
    });

  }
  apply(): void {
    if (!this.start || !this.asOf || this.asOf < this.start) {
      this.error.set('Select a valid financial year and reporting date.'); return;
    }
    this.selectedKind.set(this.kind); this.comparison.set(this.compare);
    this.filters.set({ fiscalYearStart: this.start, asOf: this.asOf, comparePreviousYear: this.compare });
  }
  retry(): void {
    if (!this.filters()) {
      this.years.fiscalYear(this.tenant()).pipe(takeUntilDestroyed(this.destroy)).subscribe({
        next: year => { this.start = year.start; this.asOf = year.end; this.apply(); },
        error: (e: unknown) => this.error.set(uiErrorMessage(e, 'Financial year could not be loaded.')),
      });
    } else this.refresh.update(n => n + 1);
  }
  download(format: 'pdf' | 'xlsx'): void {
    const filters = this.filters(), tenant = this.tenant();
    if (!filters || this.downloading()) return;
    this.downloading.set(true);
    this.api.export(tenant, this.selectedKind(), filters, format).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: blob => {
        this.downloading.set(false);
        if (tenant !== this.tenant()) return;
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url; link.download = `${this.selectedKind()}-${filters.asOf}.${format}`; link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
      },
      error: (e: unknown) => { this.downloading.set(false); this.error.set(uiErrorMessage(e, 'Export could not be downloaded.')); },
    });
  }
  total(r: FinancialReport): number {
    return this.selectedKind() === 'income-expense' ? r.currentSurplus : r.currentLiabilities + r.currentEquity;
  }
  previousTotal(r: FinancialReport): number | null {
    return this.selectedKind() === 'income-expense' ? r.previousSurplus
      : r.previousLiabilities === null || r.previousEquity === null ? null : r.previousLiabilities + r.previousEquity;
  }
}
