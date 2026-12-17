import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { RuntimeConfigService } from './runtime-config.service';

export interface LedgerAccount {
  accountId: string; code: string; name: string; accountType: string; classification: string; reportGroup: string;
  isPostable: boolean; isActive: boolean; isDeleted: boolean; isSystemControlled: boolean; version: number; normalSide: 'D' | 'C';
}
export interface ChartOption { code: string; name: string; accountType: string; }
export interface ChartDefault { transactionType: string; role: string; accountId: string; }
export interface ChartView {
  accounts: LedgerAccount[]; classifications: ChartOption[]; reportGroups: ChartOption[];
  transactionTypes: string[]; defaults: ChartDefault[];
}
export type AccountInput = Pick<LedgerAccount, 'code' | 'name' | 'classification' | 'reportGroup' | 'isPostable' | 'isActive' | 'version'>;

@Injectable({ providedIn: 'root' })
export class ChartApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfigService);
  private url(tenant: string) { return `${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenant}/chart`; }
  get(tenant: string) { return this.http.get<ChartView>(this.url(tenant)); }
  save(tenant: string, id: string | null, input: AccountInput) {
    const url = this.url(tenant) + '/accounts';
    return id ? this.http.put<LedgerAccount>(url + '/' + id, input) : this.http.post<LedgerAccount>(url, input);
  }
  delete(tenant: string, account: LedgerAccount) {
    return this.http.delete<void>(this.url(tenant) + '/accounts/' + account.accountId, { params: { version: account.version } });
  }
  setDefault(tenant: string, type: string, role: string, accountId: string | null) {
    return this.http.put<void>(`${this.url(tenant)}/defaults/${type}/${role}`, { accountId });
  }
}
