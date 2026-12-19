import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { RuntimeConfigService } from '../../core/runtime-config.service';
import { TransactionInput } from '../transactions/transaction-api.service';
export interface ReceiptSummary { id: string; fileName: string; status: 'Staged'|'Processing'|'ReviewRequired'|'DraftCreated'|'Posted'|'Failed'; confidence: number|null; draftId: string|null; }
export interface ReceiptFields { date: string|null; amount: number|null; description: string|null; counterparty: string|null; reference: string|null; confidence: number; }
export interface ReceiptDetail { summary: ReceiptSummary; fields: ReceiptFields|null; error: string|null; }
@Injectable({providedIn:'root'})
export class ReceiptApiService {
  private readonly http=inject(HttpClient);
  private readonly config=inject(RuntimeConfigService);
  private url(t:string) { return `${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${t}/receipts`; }
  list(t:string) { return this.http.get<ReceiptSummary[]>(this.url(t)); }
  get(t:string,id:string) { return this.http.get<ReceiptDetail>(this.url(t)+'/'+id); }
  upload(t:string,file:File) { const data=new FormData(); data.append('file',file); return this.http.post<{id:string}>(this.url(t),data); }
  preview(t:string,id:string) { return this.http.get(this.url(t)+'/'+id+'/file',{responseType:'blob'}); }
  draft(t:string,id:string,input:TransactionInput) { return this.http.post<{id:string}>(this.url(t)+'/'+id+'/draft',input); }
}
