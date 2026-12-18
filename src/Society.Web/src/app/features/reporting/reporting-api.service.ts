import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { RuntimeConfigService } from '../../core/runtime-config.service';

export type ReportKind = 'income-expense' | 'balance-sheet';
export type ReportClass = 'Asset' | 'Liability' | 'Equity' | 'Income' | 'Expense';
export interface ReportRow {
  accountId: string | null; code: string; name: string; class: ReportClass;
  current: number; previous: number | null; variance: number | null;
}
export interface FinancialReport {
  kind: 'IncomeExpense' | 'BalanceSheet'; fiscalYearStart: string; asOf: string;
  previousYear: 'Available' | 'Unavailable' | 'NotApplicable'; rows: ReportRow[];
  currentIncome: number; currentExpense: number; currentSurplus: number;
  previousIncome: number | null; previousExpense: number | null; previousSurplus: number | null;
  currentAssets: number; currentLiabilities: number; currentEquity: number;
  previousAssets: number | null; previousLiabilities: number | null; previousEquity: number | null;
}
export interface ReportFilters { fiscalYearStart: string; asOf: string; comparePreviousYear: boolean; }

@Injectable({ providedIn: 'root' })
export class ReportingApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfigService);
  private url(tenant: string, kind: ReportKind): string {
    return `${this.config.config()?.apiBaseUrl}/api/v1/reporting/tenants/${tenant}/reports/${kind}`;
  }
  private params(filters: ReportFilters): HttpParams {
    return new HttpParams().set('fiscalYearStart', filters.fiscalYearStart)
      .set('asOf', filters.asOf).set('comparePreviousYear', filters.comparePreviousYear);
  }
  get(tenant: string, kind: ReportKind, filters: ReportFilters) {
    return this.http.get<FinancialReport>(this.url(tenant, kind), { params: this.params(filters) });
  }
  export(tenant: string, kind: ReportKind, filters: ReportFilters, format: 'pdf' | 'xlsx') {
    return this.http.get(this.url(tenant, kind) + '/export', {
      params: this.params(filters).set('format', format), responseType: 'blob',
    });
  }
}
