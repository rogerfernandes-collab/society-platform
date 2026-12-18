import { Component, computed, DestroyRef, effect, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin, map, of, switchMap, tap, throwError } from 'rxjs';
import { ChartApiService, ChartView, LedgerAccount } from '../../core/chart-api.service';
import { ApiHttpError, uiErrorMessage } from '../../core/problem-details';
import { TenantApiService } from '../../core/tenant-api.service';
import { amountUnits, journalPreview, matchesDraft } from './journal-preview';
import { JournalPreviewComponent } from './journal-preview.component';
import { TransactionApiService, TransactionInput, TransactionKind } from './transaction-api.service';

function control(value = '') { return new FormControl(value, { nonNullable: true }); }
function allocation() {
  return new FormGroup({
    accountId: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    amount: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });
}
function todayInIndia(): string { return new Date(Date.now() + 330 * 60000).toISOString().slice(0, 10); }

@Component({
  selector: 'app-transaction-editor',
  imports: [ReactiveFormsModule, RouterLink, JournalPreviewComponent],
  styleUrl: './transactions.scss',
  template: `
    <section class="page">
      <a [routerLink]="['/tenant', tenant(), 'transactions']">← Transactions</a>
      <div class="eyebrow">ACCOUNTING</div><h1>{{ id() ? 'Edit draft' : 'New transaction' }}</h1>
      <p>Enter the transaction and review its journal lines. Saving creates or updates a draft.</p>
      @if (loading()) { <p role="status">Loading accounts and settings…</p> }
      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
        @if (savedDraftId(); as saved) {
          <a [routerLink]="['/tenant', tenant(), 'transactions', saved]">Open saved draft</a>
        } @else {
          <button type="button" class="secondary" (click)="reload()">{{ conflict() ? 'Reload latest (discard edits)' : 'Reload' }}</button>
        }
      }
      @if (ready() && !canEdit()) { <p role="status">You cannot edit this transaction with your current access or status.</p> }
      @if (ready() && canEdit()) {
        <form [formGroup]="form" (ngSubmit)="save()">
          <section class="panel">
            <h2>Transaction details</h2>
            <div class="grid">
              <label>Date<input type="date" formControlName="date"></label>
              <label>Type<select formControlName="kind"><option value="Income">Income</option>
                <option value="Expense">Expense</option><option value="Transfer">Transfer</option></select></label>
              <label>Amount (INR)<input inputmode="decimal" formControlName="amount" placeholder="0.00"></label>
              <label>{{ kind() === 'Income' ? 'Received into' : kind() === 'Expense' ? 'Paid from' : 'Transfer from' }}
                <select formControlName="settlement"><option value="">Select cash or bank</option>
                  @for (a of settlementAccounts(); track a.accountId) { <option [value]="a.accountId">{{ a.code }} · {{ a.name }}</option> }
                </select></label>
              @if (kind() === 'Transfer') {
                <label>Transfer to<select formControlName="destination"><option value="">Select cash or bank</option>
                  @for (a of settlementAccounts(); track a.accountId) { <option [value]="a.accountId">{{ a.code }} · {{ a.name }}</option> }
                </select></label>
              }
            </div>
            <label class="description">Description<textarea formControlName="description" maxlength="1000" rows="3"></textarea></label>
          </section>
          @if (kind() !== 'Transfer') {
            <section class="panel">
              <div class="heading"><h2>Account allocations</h2><button class="secondary" type="button" (click)="add()">Add split</button></div>
              <p>Allocate the full amount across {{ kind() === 'Income' ? 'income' : 'expense' }} accounts.</p>
              <div formArrayName="allocations">
                @for (row of allocations.controls; track row; let i = $index) {
                  <div class="split" [formGroupName]="i">
                    <label>Account<select formControlName="accountId"><option value="">Select account</option>
                      @for (a of allocationAccounts(); track a.accountId) { <option [value]="a.accountId">{{ a.code }} · {{ a.name }}</option> }
                    </select></label>
                    <label>Amount<input inputmode="decimal" formControlName="amount" placeholder="0.00"></label>
                    <button type="button" class="secondary" (click)="remove(i)">Remove</button>
                  </div>
                }
              </div>
            </section>
          }
          <app-journal-preview [preview]="preview()" [names]="names()" [precision]="precision()"></app-journal-preview>
          <div class="actions"><button type="submit" [disabled]="saving() || !valid() || !!savedDraftId()">{{ saving() ? 'Saving…' : 'Save draft' }}</button>
            <button type="button" [disabled]="saving() || !valid() || !!savedDraftId()" (click)="save(true)">Save and post</button>
            <a class="secondary" [routerLink]="['/tenant', tenant(), 'transactions']">Cancel</a></div>
        </form>
      }
    </section>
  `,
})
export class TransactionEditorComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroy = inject(DestroyRef);
  private readonly api = inject(TransactionApiService);
  private readonly chartApi = inject(ChartApiService);
  private readonly tenants = inject(TenantApiService);
  private readonly params = toSignal(this.route.paramMap, { initialValue: this.route.snapshot.paramMap });
  readonly tenant = computed(() => this.params().get('tenantId') ?? '');
  readonly id = computed(() => this.params().get('id'));
  readonly form = new FormGroup({
    date: new FormControl(todayInIndia(), { nonNullable: true, validators: [Validators.required] }),
    kind: new FormControl<TransactionKind>('Income', { nonNullable: true }),
    amount: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(1000)] }),
    settlement: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    destination: control(),
    allocations: new FormArray<ReturnType<typeof allocation>>([]),
  });
  private readonly changes = toSignal(this.form.valueChanges);
  readonly chart = signal<ChartView | null>(null);
  readonly precision = signal(2);
  readonly loading = signal(true);
  readonly ready = signal(false);
  readonly canEdit = signal(false);
  readonly saving = signal(false);
  readonly error = signal('');
  readonly conflict = signal(false);
  readonly savedDraftId = signal<string | null>(null);
  private readonly refresh = signal(0);
  private version = 0;
  readonly allocations = this.form.controls.allocations;
  readonly kind = computed(() => { this.changes(); return this.form.controls.kind.value; });
  readonly names = computed(() => new Map((this.chart()?.accounts ?? []).map(a => [a.accountId, `${a.code} · ${a.name}`])));
  readonly preview = computed(() => { this.changes(); return journalPreview(this.input(), this.precision()); });
  readonly valid = computed(() => {
    this.changes();
    const input = this.input();
    const settlements = this.settlementAccounts(), allocations = this.allocationAccounts();
    return this.form.valid && !!input.description.trim() && this.preview().balanced
      && settlements.some(a => a.accountId === input.settlementAccountId)
      && (input.kind === 'Transfer' ? settlements.some(a => a.accountId === input.destinationAccountId)
        : input.allocations.every(row => allocations.some(a => a.accountId === row.accountId)))
      && (amountUnits(input.amount, this.precision()) ?? 0n) > 0n;
  });

  constructor() {
    this.form.controls.kind.valueChanges.pipe(takeUntilDestroyed(this.destroy)).subscribe(() => this.defaults());
    effect(onCleanup => {
      const tenant = this.tenant(), id = this.id();
      this.refresh();
      this.loading.set(true); this.ready.set(false); this.canEdit.set(false); this.error.set(''); this.conflict.set(false); this.savedDraftId.set(null);
      const sub = forkJoin({
        chart: this.chartApi.get(tenant), settings: this.tenants.getAccountingSettings(tenant),
        access: this.tenants.getTenantAccess(tenant), detail: id ? this.api.get(tenant, id) : of(null),
      }).subscribe({
        next: r => {
          this.chart.set(r.chart); this.precision.set(r.settings.amountDecimalPlaces);
          this.version = r.detail?.summary.version ?? 0;
          this.form.reset({ date: todayInIndia(), kind: 'Income', amount: '', description: '', settlement: '', destination: '' }, { emitEvent: false });
          this.allocations.clear({ emitEvent: false });
          if (r.detail) {
            const d = r.detail;
            this.form.patchValue({ date: d.summary.date, kind: d.summary.kind, amount: d.summary.amount,
              description: d.summary.description, settlement: d.settlementAccountId,
              destination: d.destinationAccountId ?? '' }, { emitEvent: false });
            for (const a of d.allocations) {
              const row = allocation(); row.patchValue(a, { emitEvent: false }); this.allocations.push(row, { emitEvent: false });
            }
          } else this.defaults();
          this.form.updateValueAndValidity();
          this.canEdit.set(r.access.accessLevel === 'write' && (!r.detail || r.detail.summary.status === 'Draft'));
          this.ready.set(true); this.loading.set(false);
        },
        error: (e: unknown) => { this.loading.set(false); this.error.set(uiErrorMessage(e, 'Transaction setup could not be loaded.')); },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }

  settlementAccounts(): LedgerAccount[] {
    return (this.chart()?.accounts ?? []).filter(a => this.eligible(a) && (a.classification === 'cash' || a.classification === 'bank'));
  }
  allocationAccounts(): LedgerAccount[] {
    return (this.chart()?.accounts ?? []).filter(a => this.eligible(a) && a.accountType === (this.kind() === 'Income' ? 'income' : 'expense'));
  }
  private eligible(a: LedgerAccount): boolean { return a.isActive && a.isPostable && !a.isDeleted; }
  private defaults(): void {
    const kind = this.form.controls.kind.value;
    const get = (role: string) => this.chart()?.defaults.find(d => d.transactionType === kind.toUpperCase() && d.role === role)?.accountId ?? '';
    this.form.controls.settlement.setValue(get('settlement'), { emitEvent: false });
    this.form.controls.destination.setValue(kind === 'Transfer' ? get('destination') : '', { emitEvent: false });
    this.allocations.clear({ emitEvent: false });
    if (kind !== 'Transfer') {
      const row = allocation(); row.controls.accountId.setValue(get('allocation')); this.allocations.push(row, { emitEvent: false });
    }
    this.form.updateValueAndValidity();
  }
  add(): void { this.allocations.push(allocation()); }
  remove(index: number): void { this.allocations.removeAt(index); }
  reload(): void { this.refresh.update(n => n + 1); }
  private input(): TransactionInput {
    const f = this.form.getRawValue();
    return { date: f.date, kind: f.kind, amount: f.amount.trim(), description: f.description.trim(),
      settlementAccountId: f.settlement, destinationAccountId: f.kind === 'Transfer' ? f.destination : null,
      allocations: f.kind === 'Transfer' ? [] : f.allocations.map(a => ({ accountId: a.accountId, amount: a.amount.trim() })) };
  }
  save(postAfter = false): void {
    if (!this.canEdit() || !this.valid() || this.saving() || this.savedDraftId()) return;
    if (postAfter && !window.confirm('Save and post this transaction? Posted entries cannot be edited.')) return;
    const tenant = this.tenant(), id = this.id(), input = this.input();
    this.saving.set(true); this.error.set(''); this.conflict.set(false);
    const request = id ? this.api.revise(tenant, id, this.version, input).pipe(map(() => id))
      : this.api.create(tenant, input).pipe(map(result => result.id));
    const completed = postAfter ? request.pipe(
      tap(saved => this.savedDraftId.set(saved)),
      switchMap(saved => this.postSaved(tenant, saved, input))
    ) : request;
    completed.pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: savedId => {
        this.saving.set(false);
        if (tenant !== this.tenant() || id !== this.id()) return;
        if (savedId) void this.router.navigate(['/tenant', tenant, 'transactions', savedId]);
      },
      error: (e: unknown) => {
        this.saving.set(false);
        if (tenant !== this.tenant() || id !== this.id()) return;
        this.conflict.set(e instanceof ApiHttpError && e.status === 409);
        this.error.set(uiErrorMessage(e, 'Draft could not be saved.'));
      },
    });
  }
  private postSaved(tenant: string, saved: string, input: TransactionInput) {
    return this.api.get(tenant, saved).pipe(switchMap(detail => {
      if (!matchesDraft(detail, input)) {
        return throwError(() => new ApiHttpError(new HttpErrorResponse({
          status: 409, error: { detail: 'The saved draft changed before posting.' },
        })));
      }
      return this.api.post(tenant, saved, detail.summary.version).pipe(map(() => saved));
    }));
  }
}
