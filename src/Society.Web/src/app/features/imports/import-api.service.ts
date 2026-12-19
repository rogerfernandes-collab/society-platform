import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { RuntimeConfigService } from '../../core/runtime-config.service';
import { AuthService } from '../../core/auth.service';

export interface Controls { income: number; expense: number; debits: number; credits: number; }
export interface ImportRow { rowNumber: number; status: 'Ready' | 'Invalid' | 'Imported'; error: string | null; transactionId: string | null; }
export type BatchStatus = 'Staged' | 'Validated' | 'ValidatedWithErrors' | 'Confirmed' | 'Completed' | 'Failed';
export interface BatchSummary { id: string; fileName: string; status: BatchStatus; }
export interface ImportBatch { id: string; status: BatchStatus; rows: ImportRow[]; error: string | null; declaredTotals: Controls | null; computedTotals: Controls | null; controlsMatch: boolean | null; }
@Injectable({ providedIn: 'root' })
export class ImportApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfigService);
  private readonly auth = inject(AuthService);
  private url(tenant: string) { return `${this.config.config()?.apiBaseUrl}/api/v1/import/tenants/${tenant}/batches`; }
  list(tenant: string) { return this.http.get<BatchSummary[]>(this.url(tenant)); }
  get(tenant: string, id: string) { return this.http.get<ImportBatch>(this.url(tenant) + '/' + id); }
  upload(tenant: string, file: File, controls: Controls | null) {
    const body = new FormData(); body.append('file', file);
    if (controls) body.append('controls', JSON.stringify(controls));
    return this.http.post<{ id: string }>(this.url(tenant), body);
  }
  confirm(tenant: string, id: string) { return this.http.post<ImportBatch>(this.url(tenant) + '/' + id + '/confirm', {}); }
  errors(tenant: string, id: string) { return this.http.get(this.url(tenant) + '/' + id + '/errors', { responseType: 'blob' }); }
  template(tenant: string) { return this.http.get(this.url(tenant) + '/template.xlsx', { responseType: 'blob' }); }
  hub() {
    return new HubConnectionBuilder().withUrl(`${this.config.config()?.apiBaseUrl}/hubs/import`, {
      accessTokenFactory: () => this.auth.accessToken ?? '',
    }).withAutomaticReconnect().configureLogging(LogLevel.None).build();
  }
}
