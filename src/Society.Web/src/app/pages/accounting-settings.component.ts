import { Component, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TenantApiService, AccountingSettings, AccountingSettingsUpdate } from '../core/tenant-api.service';

@Component({
  selector: 'app-accounting-settings',
  imports: [FormsModule, RouterLink],
  template: `
    <section class="settings">
      <a [routerLink]="['/tenant', tenantId, 'profile']">← Organisation profile</a>
      <div class="eyebrow">ACCOUNTING SETUP</div>
      <h1>Financial year and settings</h1>
      @if (loading()) { <p>Loading settings…</p> }
      @if (error()) { <p role="alert" class="error">{{ error() }}</p><button type="button" (click)="load()">Reload settings</button> }
      @if (saved()) { <p role="status">Settings saved.</p> }
      @if (settings(); as current) {
        <p>Current financial year · {{ current.currentFinancialYearStart }} to {{ current.currentFinancialYearEnd }}</p>
        <form (ngSubmit)="save()">
          <fieldset [disabled]="!isAdmin() || saving()">
            <legend>Financial year</legend>
            <div class="grid">
              <label>Start month
                <select name="month" [(ngModel)]="month" [disabled]="current.financialYearLocked">
                  @for (label of months; track $index) { <option [ngValue]="$index + 1">{{ label }}</option> }
                </select>
              </label>
              <label>Start day
                <input name="day" type="number" min="1" max="31" required [(ngModel)]="day" [disabled]="current.financialYearLocked">
              </label>
            </div>
            @if (current.financialYearLocked) { <p>Financial-year dates are locked.</p> }
            <label class="check"><input name="commenced" type="checkbox" [(ngModel)]="commenced"> Organisation commenced in this financial year</label>
            <label>Amount decimal places
              <select name="precision" [(ngModel)]="precision"><option [ngValue]="2">2</option><option [ngValue]="4">4</option></select>
            </label>
            <p>Currency INR · Cash basis</p>
            @if (!current.financialYearLocked) {
              <label class="check"><input name="lock" type="checkbox" [(ngModel)]="lock"> Lock financial-year dates when saving</label>
              @if (lock) { <p>Locked dates cannot be changed through this screen.</p> }
            }
            @if (isAdmin()) { <button type="submit">{{ saving() ? 'Saving…' : 'Save settings' }}</button> }
          </fieldset>
        </form>
        @if (!isAdmin()) { <p>Only Tenant Admins can change accounting settings.</p> }
      }
    </section>
  `,
  styles: [`
    :host{display:block}.settings{width:min(100% - 40px,740px);margin:auto;padding:38px 0 55px;color:#294638}.settings a{color:#32614f;font-size:12px;text-decoration:none}.eyebrow{margin-top:28px;color:#648475;font-size:9px;font-weight:800;letter-spacing:.16em}h1{font:400 clamp(32px,4vw,44px) Georgia,serif}p{font-size:13px;line-height:1.6;color:#596e60}form{padding:22px;background:white;border:1px solid #e5e9df;border-radius:12px}fieldset{border:0;padding:0;margin:0;display:grid;gap:16px;min-width:0}legend{font:400 22px Georgia,serif;margin-bottom:16px}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}label{display:grid;gap:6px;font-size:12px;font-weight:600}input:not([type=checkbox]),select{box-sizing:border-box;width:100%;padding:10px;border:1px solid #dce4dd;border-radius:6px;background:white;color:#24392e;font:inherit}.check{display:flex;align-items:center;gap:8px}.check input{accent-color:#286247}button{justify-self:start;background:#286247;color:white;border:0;border-radius:6px;padding:11px 18px;cursor:pointer}.error{color:#914738}
  `],
})
export class AccountingSettingsComponent implements OnInit {
  readonly tenantId: string;
  readonly settings = signal<AccountingSettings | null>(null);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly isAdmin = signal(false);
  readonly error = signal('');
  readonly saved = signal(false);
  readonly months = ['January','February','March','April','May','June','July','August','September','October','November','December'];
  month = 4; day = 1; precision = 2; commenced = false; lock = false;

  constructor(route: ActivatedRoute, private readonly api: TenantApiService) {
    this.tenantId = route.snapshot.paramMap.get('tenantId') ?? '';
  }
  ngOnInit(): void {
    this.api.getTenantAccess(this.tenantId).subscribe({ next: a => this.isAdmin.set(a.isTenantAdmin), error: () => this.isAdmin.set(false) });
    this.load();
  }
  load(): void {
    this.loading.set(true); this.error.set(''); this.saved.set(false);
    this.api.getAccountingSettings(this.tenantId).subscribe({
      next: s => { this.apply(s); this.loading.set(false); },
      error: () => { this.loading.set(false); this.settings.set(null); this.error.set('Accounting settings could not be loaded.'); },
    });
  }
  save(): void {
    const current = this.settings();
    if (!current || !this.isAdmin() || this.saving()) return;
    if (this.lock && !window.confirm('Lock financial-year dates? This cannot be undone in the application.')) return;
    this.saving.set(true); this.error.set(''); this.saved.set(false);
    const input: AccountingSettingsUpdate = {
      financialYearStartMonth: this.month, financialYearStartDay: this.day,
      amountDecimalPlaces: this.precision, commencedThisFinancialYear: this.commenced,
      lockFinancialYear: this.lock, version: current.version,
    };
    this.api.saveAccountingSettings(this.tenantId, input).subscribe({
      next: s => { this.apply(s); this.saving.set(false); this.saved.set(true); },
      error: (e: { status?: number }) => {
        this.saving.set(false);
        this.error.set(e.status === 409 ? 'Settings changed or dates are locked. Reload to review.' :
          e.status === 400 ? 'Choose a valid annual start date and precision of 2 or 4.' : 'Settings could not be saved.');
      },
    });
  }
  private apply(s: AccountingSettings): void {
    this.settings.set(s); this.month = s.financialYearStartMonth; this.day = s.financialYearStartDay;
    this.precision = s.amountDecimalPlaces; this.commenced = s.commencedThisFinancialYear; this.lock = false;
  }
}
