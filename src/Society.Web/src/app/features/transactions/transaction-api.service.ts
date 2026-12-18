import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map } from 'rxjs';
import { RuntimeConfigService } from '../../core/runtime-config.service';

export type TransactionKind = 'Income' | 'Expense' | 'Transfer';
export type TransactionStatus = 'Draft' | 'Posted' | 'Reversed';
export interface AllocationInput { accountId: string; amount: string; }
export interface TransactionInput {
  date: string; kind: TransactionKind; amount: string; description: string;
  settlementAccountId: string; destinationAccountId: string | null; allocations: AllocationInput[];
}
export interface TransactionSummary {
  id: string; date: string; kind: TransactionKind; amount: string; description: string;
  status: TransactionStatus; version: number;
}
export interface TransactionDetail {
  summary: TransactionSummary; settlementAccountId: string; destinationAccountId: string | null;
  allocations: AllocationInput[];
}
export interface TransactionPage { items: TransactionSummary[]; total: number; }
export interface TransactionFilters {
  from?: string; to?: string; kind?: TransactionKind; status?: TransactionStatus; offset: number; limit: number;
}
export interface FiscalYearView {
  start: string; end: string; isClosed: boolean; hasOpeningJournal: boolean; version: number;
}

// Preserve decimal amount tokens before JSON parsing can round them to IEEE-754 numbers.
export function parseLedgerJson<T>(json: string): T {
  const lossless = json.replace(/"(?:\\.|[^"\\])*"(?:\s*:\s*(-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?))?/g,
    (token: string, number: string | undefined) => number !== undefined && token.startsWith('"amount"')
      ? token.slice(0, -number.length) + JSON.stringify(number) : token);
  return JSON.parse(lossless) as T;
}

@Injectable({ providedIn: 'root' })
export class TransactionApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfigService);
  private url(tenant: string): string {
    return `${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenant}/transactions`;
  }
  list(tenant: string, filters: TransactionFilters) {
    let params = new HttpParams().set('offset', filters.offset).set('limit', filters.limit);
    for (const key of ['from', 'to', 'kind', 'status'] as const) {
      const value = filters[key];
      if (value) params = params.set(key, value);
    }
    return this.http.get(this.url(tenant), { params, responseType: 'text' })
      .pipe(map(json => parseLedgerJson<TransactionPage>(json)));
  }
  get(tenant: string, id: string) {
    return this.http.get(this.url(tenant) + '/' + id, { responseType: 'text' })
      .pipe(map(json => parseLedgerJson<TransactionDetail>(json)));
  }
  create(tenant: string, input: TransactionInput) {
    return this.http.post<{ id: string }>(this.url(tenant), input);
  }
  revise(tenant: string, id: string, version: number, input: TransactionInput) {
    return this.http.put<void>(this.url(tenant) + '/' + id, input, { headers: { 'If-Match': `"${version}"` } });
  }
  post(tenant: string, id: string, version: number) {
    return this.http.post<void>(this.url(tenant) + '/' + id + '/post', {}, { headers: { 'If-Match': `"${version}"` } });
  }
  reverse(tenant: string, id: string, version: number, date: string) {
    return this.http.post<void>(this.url(tenant) + '/' + id + '/reverse', { date }, { headers: { 'If-Match': `"${version}"` } });
  }
  fiscalYear(tenant: string, date?: string) {
    const url = `${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenant}/fiscal-years`;
    return this.http.get<FiscalYearView>(url, { params: date ? { date } : {} });
  }
  changeYear(tenant: string, year: FiscalYearView, action: 'close' | 'reopen') {
    const url = `${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenant}/fiscal-years/${year.start}/${action}`;
    return this.http.post<void>(url, {}, { headers: { 'If-Match': `"${year.version}"` } });
  }
}
