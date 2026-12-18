import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { RuntimeConfigService } from './runtime-config.service';

export interface OpeningLine { accountId: string; debit: string; credit: string; }
export interface OpeningJournal { journalId: string; financialYearStart: string; postedAt: string; lines: OpeningLine[]; zeroBalances: boolean; }
export interface OpeningView { financialYearStart: string; precision: number; journal: OpeningJournal | null; }
export interface OpeningInput {
  financialYearStart: string; confirmZeroBalances: boolean;
  lines: { accountId: string; debit: string; credit: string }[];
}

@Injectable({ providedIn: 'root' })
export class OpeningBalanceApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfigService);
  private url(tenant: string) { return `${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenant}/opening-balances`; }
  get(tenant: string) { return this.http.get<OpeningView>(this.url(tenant)); }
  post(tenant: string, input: OpeningInput) { return this.http.post<OpeningJournal>(this.url(tenant), input); }
}
