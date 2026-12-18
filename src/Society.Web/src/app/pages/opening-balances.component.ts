import { uiErrorMessage } from '../core/problem-details';
import { Component, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { ChartApiService, LedgerAccount } from '../core/chart-api.service';
import { OpeningBalanceApiService, OpeningView } from '../core/opening-balance-api.service';
import { TenantApiService } from '../core/tenant-api.service';
import { forkJoin } from 'rxjs';

interface DraftLine { accountId: string; debit: string; credit: string; }

@Component({
  selector: 'app-opening-balances',
  imports: [FormsModule],
  template: `
    <section class="page">
      <div class="eyebrow">ACCOUNTING SETUP</div>
      <h1>Opening balances</h1>
      <p>Post one balanced opening journal at the start of the financial year.</p>
      @if (error()) { <p class="error" role="alert">{{ error() }}</p><button class="secondary" type="button" (click)="load()">Reload</button> }
      @if (loading()) { <p>Loading opening balances…</p> }
      @if (view(); as v) {
        <p>Financial-year start · {{ v.financialYearStart }} · Precision {{ v.precision }}</p>
        @if (v.journal; as journal) {
          <div class="panel">
            <h2>Posted opening journal</h2>
            <p>Journal {{ journal.journalId }} · Posted {{ journal.postedAt }}</p>
            @if (journal.zeroBalances) { <p>Zero opening balances confirmed.</p> }
            <table><thead><tr><th>Account</th><th>Debit</th><th>Credit</th></tr></thead>
              <tbody>@for (line of journal.lines; track line.accountId) {
                <tr><td>{{ accountName(line.accountId) }}</td><td>{{ line.debit }}</td><td>{{ line.credit }}</td></tr>
              }</tbody>
            </table>
            <p>Financial-year dates are locked. Posted opening balances cannot be edited in this screen.</p>
          </div>
        } @else if (isAdmin()) {
          <div class="panel">
            <h2>Enter balances</h2>
            <p>Use balance-sheet accounts. Include accumulated surplus or deficit where applicable.</p>
            <label class="check"><input type="checkbox" [(ngModel)]="zero" (ngModelChange)="zeroChanged()"> Confirm all opening balances are zero</label>
            @if (!zero) {
              @for (line of lines; track $index; let i = $index) {
                <div class="line">
                  <label>Account<select [(ngModel)]="line.accountId">
                    <option value="">Select account</option>
                    @for (a of eligible(); track a.accountId) { <option [value]="a.accountId">{{ a.code }} · {{ a.name }}</option> }
                  </select></label>
                  <label>Debit<input inputmode="decimal" [(ngModel)]="line.debit" placeholder="0"></label>
                  <label>Credit<input inputmode="decimal" [(ngModel)]="line.credit" placeholder="0"></label>
                  <button class="secondary" type="button" (click)="remove(i)">Remove</button>
                </div>
              }
              <button class="secondary" type="button" (click)="add()">Add line</button>
            }
            <p>Debit total {{ totals().debit }} · Credit total {{ totals().credit }}</p>
            <button type="button" [disabled]="busy() || !valid()" (click)="post()">{{ busy() ? 'Posting…' : 'Post opening journal' }}</button>
          </div>
        } @else { <p>Opening balances have not been posted. A Tenant Admin can complete setup.</p> }
      }
    </section>
  `,
  styles: [`
    :host{display:block}.page{width:min(100% - 40px,960px);margin:auto;padding:36px 0;color:#294638}
    .eyebrow{color:#648475;font-size:10px;font-weight:800;letter-spacing:.15em}h1{font:400 clamp(32px,4vw,44px) Georgia,serif;margin:12px 0}
    h2{font:400 23px Georgia,serif}p{font-size:13px;line-height:1.6}.panel{margin:20px 0;padding:20px;background:white;border:1px solid #e0e7df;border-radius:10px}
    .line{display:grid;grid-template-columns:minmax(160px,2fr) repeat(2,minmax(90px,1fr)) auto;gap:10px;align-items:end;margin:12px 0}
    label{display:grid;gap:6px;font-size:12px;font-weight:600}.check{display:flex;align-items:center;margin:12px 0}
    input:not([type=checkbox]),select{box-sizing:border-box;width:100%;padding:9px;border:1px solid #d5dfd7;border-radius:6px;background:white;color:#294638;font:inherit}
    button{border:0;border-radius:6px;background:#286247;color:white;padding:9px 13px;cursor:pointer}.secondary{background:#edf3ef;color:#315b47}button:disabled{opacity:.5;cursor:default}
    table{width:100%;border-collapse:collapse;font-size:12px}th,td{text-align:left;padding:10px 6px;border-bottom:1px solid #e5e9df}.error{color:#963f32}
    @media(max-width:650px){.line{grid-template-columns:1fr 1fr}.line label:first-child{grid-column:span 2}}
  `],
})
export class OpeningBalancesComponent implements OnInit {
  readonly tenantId: string;
  readonly view = signal<OpeningView | null>(null);
  readonly accounts = signal<LedgerAccount[]>([]);
  readonly isAdmin = signal(false);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal('');
  lines: DraftLine[] = [];
  zero = false;
  constructor(route: ActivatedRoute, private readonly api: OpeningBalanceApiService,
    private readonly chart: ChartApiService, private readonly tenants: TenantApiService) {
    this.tenantId = route.snapshot.paramMap.get('tenantId') ?? '';
  }
  ngOnInit(): void {
    this.tenants.getTenantAccess(this.tenantId).subscribe({ next: a => this.isAdmin.set(a.isTenantAdmin), error: () => this.isAdmin.set(false) });
    this.load();
  }
  load(): void {
    this.loading.set(true); this.error.set('');
    forkJoin({ view: this.api.get(this.tenantId), chart: this.chart.get(this.tenantId) }).subscribe({
      next: r => { this.view.set(r.view); this.accounts.set(r.chart.accounts); this.loading.set(false); },
      error: () => { this.loading.set(false); this.error.set('Opening balances could not be loaded.'); },
    });
  }
  eligible() { return this.accounts().filter(a => a.isActive && !a.isDeleted &&
    ['asset','liability','fund'].includes(a.accountType) && (a.isPostable || a.classification === 'accumulated-results')); }
  accountName(id: string) { const a = this.accounts().find(x => x.accountId === id); return a ? `${a.code} · ${a.name}` : id; }
  add(): void { this.lines = [...this.lines, { accountId: '', debit: '', credit: '' }]; }
  remove(i: number): void { this.lines = this.lines.filter((_, n) => n !== i); }
  zeroChanged(): void { if (this.zero) this.lines = []; }
  private amount(s: string): bigint | null {
    const precision = this.view()?.precision ?? 2;
    if (!s.trim()) return 0n;
    if (!/^\d+(\.\d+)?$/.test(s.trim())) return null;
    const [whole, fraction = ''] = s.trim().split('.');
    if (fraction.length > precision || whole.length > 14) return null;
    return BigInt(whole) * 10000n + BigInt(fraction.padEnd(4, '0'));
  }
  private format(n: bigint): string {
    const precision = this.view()?.precision ?? 2;
    return `${n / 10000n}.${(n % 10000n).toString().padStart(4, '0').slice(0, precision)}`;
  }
  private calculate() {
    let debit = 0n, credit = 0n, valid = true;
    const ids = new Set<string>();
    for (const line of this.lines) {
      const d = this.amount(line.debit), c = this.amount(line.credit);
      if (!line.accountId || ids.has(line.accountId) || d === null || c === null || (d > 0n) === (c > 0n)) { valid = false; continue; }
      ids.add(line.accountId); debit += d; credit += c;
    }
    return { debit, credit, valid };
  }
  totals() { const t = this.calculate(); return { debit: this.format(t.debit), credit: this.format(t.credit) }; }
  valid(): boolean {
    if (this.zero) return this.lines.length === 0;
    const t = this.calculate(); return t.valid && t.debit > 0n && t.debit === t.credit;
  }
  post(): void {
    const v = this.view();
    if (!v || !this.isAdmin() || !this.valid() || this.busy() ||
      !window.confirm('Post this opening journal and lock financial-year dates? This cannot be edited here.')) return;
    this.busy.set(true); this.error.set('');
    this.api.post(this.tenantId, { financialYearStart: v.financialYearStart, confirmZeroBalances: this.zero,
      lines: this.lines.map(l => ({ accountId: l.accountId, debit: l.debit.trim() || '0', credit: l.credit.trim() || '0' })) }).subscribe({
      next: () => { this.busy.set(false); this.load(); },
      error: (error: unknown) => {
        this.busy.set(false); this.error.set(uiErrorMessage(error, 'Posting failed. Reload and review.'));
      },
    });
  }
}
