import { uiErrorMessage } from '../core/problem-details';
import { Component, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { Observable } from 'rxjs';
import { AccountInput, ChartApiService, ChartView, LedgerAccount } from '../core/chart-api.service';
import { TenantApiService } from '../core/tenant-api.service';

@Component({
  selector: 'app-chart-of-accounts',
  imports: [FormsModule],
  template: `
    <section class="chart">
      <div class="eyebrow">ACCOUNTING SETUP</div>
      <h1>Chart of Accounts</h1>
      <p>Manage ledger accounts and transaction defaults for this organisation.</p>
      @if (message()) { <p role="status">{{ message() }}</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
      @if (loading()) { <p>Loading chart…</p> }
      @if (chart(); as data) {
        @if (isAdmin()) {
          <section class="panel">
            <h2>{{ editing ? 'Edit account' : 'Add account' }}</h2>
            <form (ngSubmit)="save()">
              <div class="grid">
                <label>Account code<input name="code" [(ngModel)]="form.code" required maxlength="20"></label>
                <label>Account name<input name="name" [(ngModel)]="form.name" required maxlength="160"></label>
                <label>Classification
                  <select name="classification" [(ngModel)]="form.classification" (ngModelChange)="classificationChanged()" required>
                    <option value="">Select classification</option>
                    @for (item of data.classifications; track item.code) { <option [value]="item.code">{{ item.accountType }} · {{ item.name }}</option> }
                  </select>
                </label>
                <label>Report group
                  <select name="group" [(ngModel)]="form.reportGroup" required>
                    <option value="">Select group</option>
                    @for (item of groups(); track item.code) { <option [value]="item.code">{{ item.name }}</option> }
                  </select>
                </label>
              </div>
              <label class="check"><input name="active" type="checkbox" [(ngModel)]="form.isActive" (ngModelChange)="activeChanged()"> Active</label>
              <label class="check"><input name="postable" type="checkbox" [(ngModel)]="form.isPostable" [disabled]="!form.isActive"> Allow postings</label>
              <div class="actions">
                <button type="submit" [disabled]="busy()">Save account</button>
                @if (editing) { <button type="button" class="secondary" (click)="reset()">Cancel</button> }
              </div>
            </form>
          </section>
          <section class="panel">
            <h2>Transaction defaults</h2>
            <p>Suggested accounts can be overridden when booking a transaction.</p>
            @for (type of data.transactionTypes; track type) {
              @for (role of roles(type); track role) {
                <div class="default-row">
                  <label>{{ type }} · {{ role }}
                    <select [ngModel]="defaultId(type, role)" (ngModelChange)="setDefault(type, role, $event)" [ngModelOptions]="{standalone:true}" [disabled]="busy()">
                      <option value="">No default</option>
                      @for (account of candidates(type, role); track account.accountId) {
                        <option [value]="account.accountId">{{ account.code }} · {{ account.name }}</option>
                      }
                    </select>
                  </label>
                </div>
              }
            }
          </section>
        }
        <section class="panel">
          <div class="actions"><h2>Ledger accounts</h2><label class="check"><input type="checkbox" [(ngModel)]="showDeleted"> Show deleted</label></div>
          <div class="table-wrap"><table>
            <thead><tr><th>Code</th><th>Account</th><th>Type</th><th>Normal side</th><th>Status</th><th></th></tr></thead>
            <tbody>
              @for (account of visible(); track account.accountId) {
                <tr><td>{{ account.code }}</td><td>{{ account.name }}</td><td>{{ account.accountType }}</td><td>{{ account.normalSide === 'D' ? 'Debit' : 'Credit' }}</td>
                  <td>{{ account.isDeleted ? 'Deleted' : account.isActive ? (account.isPostable ? 'Postable' : 'Non-postable') : 'Inactive' }}{{ account.isSystemControlled ? ' · System' : '' }}</td>
                  <td>@if (isAdmin() && !account.isDeleted && !account.isSystemControlled) {
                    <button class="secondary" type="button" (click)="edit(account)">Edit</button>
                    <button class="secondary" type="button" (click)="remove(account)" [disabled]="busy()">Delete</button>
                  }</td>
                </tr>
              }
            </tbody>
          </table></div>
        </section>
      }
    </section>
  `,
  styles: [`
    :host{display:block}.chart{width:min(100% - 40px,1000px);margin:auto;padding:36px 0;color:#294638}
    .eyebrow{color:#648475;font-size:10px;font-weight:800;letter-spacing:.15em}h1{font:400 clamp(32px,4vw,44px) Georgia,serif;margin:12px 0}
    h2{font:400 23px Georgia,serif;margin:0 0 12px}p{font-size:13px;line-height:1.6}.panel{margin:20px 0;padding:20px;background:white;border:1px solid #e0e7df;border-radius:10px}
    .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(190px,1fr));gap:12px}label{display:grid;gap:6px;font-size:12px;font-weight:600}
    input:not([type=checkbox]),select{box-sizing:border-box;width:100%;padding:9px;border:1px solid #d5dfd7;border-radius:6px;background:white;color:#294638;font:inherit}
    .check,.actions{display:flex;align-items:center;gap:10px}.check{margin:10px 0}.actions{flex-wrap:wrap;justify-content:space-between;margin-top:10px}
    button{border:0;border-radius:6px;background:#286247;color:white;padding:9px 13px;cursor:pointer}.secondary{background:#edf3ef;color:#315b47;margin:2px}
    .default-row{margin:10px 0;max-width:420px}.table-wrap{overflow:auto}table{width:100%;border-collapse:collapse;font-size:12px}th,td{text-align:left;padding:10px 6px;border-bottom:1px solid #e5e9df}th{text-transform:capitalize}.error{color:#963f32}
  `],
})
export class ChartOfAccountsComponent implements OnInit {
  readonly tenantId: string;
  readonly chart = signal<ChartView | null>(null);
  readonly isAdmin = signal(false);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly message = signal('');
  showDeleted = false;
  editing: string | null = null;
  form: AccountInput = this.empty();

  constructor(route: ActivatedRoute, private readonly api: ChartApiService, private readonly tenants: TenantApiService) {
    this.tenantId = route.snapshot.paramMap.get('tenantId') ?? '';
  }
  ngOnInit(): void {
    this.tenants.getTenantAccess(this.tenantId).subscribe({ next: a => this.isAdmin.set(a.isTenantAdmin), error: () => this.isAdmin.set(false) });
    this.load();
  }
  private empty(): AccountInput {
    return { code: '', name: '', classification: '', reportGroup: '', isActive: true, isPostable: true, version: 0 };
  }
  load(): void {
    this.loading.set(true);
    this.api.get(this.tenantId).subscribe({
      next: c => { this.chart.set(c); this.loading.set(false); },
      error: () => { this.loading.set(false); this.error.set('Chart could not be loaded.'); },
    });
  }
  groups() {
    const c = this.chart();
    const type = c?.classifications.find(x => x.code === this.form.classification)?.accountType;
    return c?.reportGroups.filter(x => x.accountType === type) ?? [];
  }
  classificationChanged(): void { this.form.reportGroup = this.form.classification; }
  activeChanged(): void { if (!this.form.isActive) this.form.isPostable = false; }
  visible() { return this.chart()?.accounts.filter(a => this.showDeleted || !a.isDeleted) ?? []; }
  edit(a: LedgerAccount): void {
    this.editing = a.accountId;
    this.form = { code: a.code, name: a.name, classification: a.classification, reportGroup: a.reportGroup,
      isActive: a.isActive, isPostable: a.isPostable, version: a.version };
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }
  reset(): void { this.editing = null; this.form = this.empty(); }
  save(): void {
    if (!this.isAdmin() || this.busy()) return;
    this.run(this.api.save(this.tenantId, this.editing, this.form), 'Account saved.', () => this.reset());
  }
  remove(a: LedgerAccount): void {
    if (!this.isAdmin() || !window.confirm('Mark this account as deleted? It will remain in the chart history.')) return;
    this.run(this.api.delete(this.tenantId, a), 'Account marked deleted.', () => { if (this.editing === a.accountId) this.reset(); });
  }
  roles(type: string) { return type === 'TRANSFER' ? ['settlement', 'destination'] : ['settlement', 'allocation']; }
  defaultId(type: string, role: string) {
    return this.chart()?.defaults.find(d => d.transactionType === type && d.role === role)?.accountId ?? '';
  }
  candidates(type: string, role: string) {
    return this.chart()?.accounts.filter(a => a.isActive && a.isPostable && !a.isDeleted &&
      (role === 'allocation' ? a.accountType === (type === 'INCOME' ? 'income' : 'expense') :
        a.classification === 'cash' || a.classification === 'bank')) ?? [];
  }
  setDefault(type: string, role: string, id: string): void {
    if (!this.isAdmin() || this.busy()) return;
    this.run(this.api.setDefault(this.tenantId, type, role, id || null), 'Default saved.');
  }
  private run(request: Observable<unknown>, success: string, after?: () => void): void {
    this.busy.set(true); this.error.set(''); this.message.set('');
    request.subscribe({
      next: () => { this.busy.set(false); this.message.set(success); after?.(); this.load(); },
      error: (error: unknown) => {
        this.busy.set(false); this.error.set(uiErrorMessage(error, 'Change could not be saved. Reload and review.'));
        this.load();
      },
    });
  }
}
