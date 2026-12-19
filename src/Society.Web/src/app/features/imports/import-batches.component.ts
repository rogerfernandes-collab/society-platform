import { Component, computed, DestroyRef, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { catchError, EMPTY, switchMap, timer } from 'rxjs';
import { uiErrorMessage } from '../../core/problem-details';
import { BatchSummary, Controls, ImportApiService, ImportBatch } from './import-api.service';

@Component({
  selector: 'app-import-batches',
  imports: [FormsModule],
  styleUrl: '../transactions/transactions.scss',
  template: `
    <section class="page">
      <div class="eyebrow">ACCOUNTING</div><h1>Transaction imports</h1>
      <p>Upload a CSV or XLSX file up to 2 MB. Confirm valid rows to create drafts.</p>
      <button type="button" (click)="downloadTemplate()">Download Excel template</button>
      <form class="panel filters" (ngSubmit)="upload()">
        <label (dragover)="$event.preventDefault()" (drop)="drop($event)">
          Choose or drop a file
          <input type="file" accept=".csv,.xlsx" (change)="choose($event)">
        </label>
        @if (file()) { <span>{{ file()?.name }}</span> }
        <label><input type="checkbox" name="useControls" [(ngModel)]="useControls"> Include control totals</label>
        @if (useControls) {
          <label>Income<input type="number" min="0" step="any" name="income" [(ngModel)]="controls.income" required></label>
          <label>Expense<input type="number" min="0" step="any" name="expense" [(ngModel)]="controls.expense" required></label>
          <label>Debits<input type="number" min="0" step="any" name="debits" [(ngModel)]="controls.debits" required></label>
          <label>Credits<input type="number" min="0" step="any" name="credits" [(ngModel)]="controls.credits" required></label>
        }
        <button type="submit" [disabled]="!file() || busy()">Upload</button>
      </form>
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
      @if (notice()) { <p role="status">{{ notice() }}</p> }
      <div class="panel">
        <h2>Import batches</h2>
        @if (loading()) { <p role="status">Loading batches…</p> }
        @else if (!batches().length) { <p>No import batches yet.</p> }
        @for (batch of batches(); track batch.id) {
          <p><button type="button" (click)="select(batch.id)">{{ batch.fileName }}</button> {{ batch.status }}</p>
        }
      </div>
      @if (detail(); as batch) {
        <div class="panel table-wrap">
          <h2>Batch details</h2><p>Status: {{ batch.status }}</p>
          @if (batch.status === 'Staged' || batch.status === 'Confirmed') {
            <label>Processing <progress aria-label="Batch processing"></progress></label>
          } @else if (batch.status !== 'Failed') {
            <label>Processing <progress aria-label="Batch processing" value="1" max="1"></progress></label>
          }
          @if (batch.error) { <p role="alert">{{ batch.error }}</p> }
          @if (batch.controlsMatch !== null) { <p>Control totals: {{ batch.controlsMatch ? 'Matched' : 'Mismatch' }}</p> }
          @if (batch.computedTotals; as totals) {
            <p>Income {{ totals.income }} · Expense {{ totals.expense }} · Debits {{ totals.debits }} · Credits {{ totals.credits }}</p>
          }
          <button type="button" [disabled]="busy() || !hasReady() || batch.controlsMatch === false" (click)="confirm()">Confirm valid rows</button>
          <button type="button" [disabled]="busy()" (click)="downloadErrors()">Download errors CSV</button>
          <table><thead><tr><th>Row</th><th>Status</th><th>Error</th></tr></thead>
            <tbody>@for (row of batch.rows; track row.rowNumber) {
              <tr><td>{{ row.rowNumber }}</td><td>{{ row.status }}</td><td>{{ row.error }}</td></tr>
            }</tbody>
          </table>
        </div>
      }
    </section>
  `,
})
export class ImportBatchesComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { initialValue: this.route.snapshot.paramMap });
  private readonly tenant = computed(() => this.params().get('tenantId') ?? '');
  private readonly api = inject(ImportApiService);
  private readonly destroy = inject(DestroyRef);
  readonly batches = signal<BatchSummary[]>([]);
  readonly detail = signal<ImportBatch | null>(null);
  readonly file = signal<File | null>(null);
  readonly selected = signal<string | null>(null);
  readonly busy = signal(false);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  readonly hasReady = computed(() => (this.detail()?.status === 'Validated' || this.detail()?.status === 'ValidatedWithErrors') && (this.detail()?.rows.some(r => r.status === 'Ready') ?? false));
  private readonly refresh = signal(0);
  useControls = false;
  controls: Controls = { income: 0, expense: 0, debits: 0, credits: 0 };

  constructor() {
    effect(onCleanup => {
      const tenant = this.tenant();
      this.selected.set(null); this.detail.set(null); this.batches.set([]); this.file.set(null);
      this.error.set(''); this.notice.set(''); this.busy.set(false);
      if (!tenant) return;
      const sub = this.api.list(tenant).subscribe({
        next: list => this.batches.set(list),
        error: (e: unknown) => this.error.set(uiErrorMessage(e, 'Import batches could not be loaded.')),
      });
      onCleanup(() => sub.unsubscribe());
    });
    effect(onCleanup => {
      const tenant = this.tenant(), id = this.selected(); this.refresh();
      if (!tenant || !id) return;
      // Polling remains authoritative even when the hub is unavailable or reconnecting.
      const poll = timer(0, 5000).pipe(switchMap(() => this.api.get(tenant, id).pipe(
        catchError((e: unknown) => { this.error.set(uiErrorMessage(e, 'Batch refresh failed. Retrying.')); return EMPTY; }),
      ))).subscribe(batch => { this.detail.set(batch); });
      const hub = this.api.hub();
      let active = true;
      const subscribe = async () => {
        if (!active) return;
        try { await hub.invoke('Subscribe', tenant, id); } catch { /* Polling continues. */ }
      };
      hub.on('BatchChanged', (batchId: string) => {
        if (active && batchId === id) this.refresh.update(n => n + 1);
      });
      hub.onreconnected(() => { void subscribe(); });
      void hub.start().then(subscribe).catch(() => { /* Polling continues. */ });
      onCleanup(() => { active = false; poll.unsubscribe(); void hub.stop().catch(() => {}); });
    });
  }
  choose(event: Event): void {
    const target = event.target;
    if (target instanceof HTMLInputElement) this.setFile(target.files?.[0] ?? null);
  }
  drop(event: DragEvent): void { event.preventDefault(); this.setFile(event.dataTransfer?.files[0] ?? null); }
  private setFile(file: File | null): void {
    this.error.set('');
    if (file && (!/\.(csv|xlsx)$/i.test(file.name) || file.size > 2097152 || file.size === 0)) {
      this.file.set(null); this.error.set('Choose a nonempty CSV or XLSX file up to 2 MB.'); return;
    }
    this.file.set(file);
  }
  select(id: string): void { this.error.set(''); this.detail.set(null); this.selected.set(id); }
  upload(): void {
    const file = this.file(), tenant = this.tenant();
    if (!file || this.busy()) return;
    this.busy.set(true); this.error.set('');
    this.api.upload(tenant, file, this.useControls ? this.controls : null).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: result => {
        if (tenant !== this.tenant()) return;
        this.busy.set(false); this.file.set(null); this.notice.set('Upload queued.'); this.select(result.id); this.reloadList(tenant);
      },
      error: (e: unknown) => { if (tenant === this.tenant()) { this.busy.set(false); this.error.set(uiErrorMessage(e, 'Upload failed.')); } },
    });
  }
  private reloadList(tenant: string): void {
    this.api.list(tenant).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: list => { if (tenant === this.tenant()) this.batches.set(list); },
      error: (e: unknown) => { if (tenant === this.tenant()) this.error.set(uiErrorMessage(e, 'Batch list refresh failed.')); },
    });
  }
  confirm(): void {
    const tenant = this.tenant(), id = this.selected();
    if (!id || this.busy() || !this.hasReady()) return;
    this.busy.set(true); this.error.set('');
    this.api.confirm(tenant, id).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: batch => {
        if (tenant !== this.tenant()) return;
        this.busy.set(false); if (id === this.selected()) this.detail.set(batch);
        this.notice.set('Valid rows confirmed.'); this.reloadList(tenant);
      },
      error: (e: unknown) => { if (tenant === this.tenant()) { this.busy.set(false); this.error.set(uiErrorMessage(e, 'Confirmation failed. Refresh the batch before retrying.')); } },
    });
  }
  downloadErrors(): void {
    const tenant = this.tenant(), id = this.selected();
    if (!id) return;
    this.api.errors(tenant, id).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: blob => {
        if (tenant !== this.tenant() || id !== this.selected()) return;
        const url = URL.createObjectURL(blob), link = document.createElement('a');
        link.href = url; link.download = 'import-errors.csv'; link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
      },
      error: (e: unknown) => { if (tenant === this.tenant()) this.error.set(uiErrorMessage(e, 'Error download failed.')); },
    });
  }
  downloadTemplate(): void {
    const tenant = this.tenant();
    if (!tenant) return;
    this.error.set('');
    this.api.template(tenant).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: blob => {
        if (tenant !== this.tenant()) return;
        const url = URL.createObjectURL(blob), link = document.createElement('a');
        link.href = url; link.download = 'transaction-import-template.xlsx'; link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
      },
      error: (e: unknown) => { if (tenant === this.tenant()) this.error.set(uiErrorMessage(e, 'Template download failed.')); },
    });
  }
}
