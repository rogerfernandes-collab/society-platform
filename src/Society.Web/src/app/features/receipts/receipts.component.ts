import { Component, DestroyRef, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, timer } from 'rxjs';
import { ChartApiService, LedgerAccount } from '../../core/chart-api.service';
import { uiErrorMessage } from '../../core/problem-details';
import { TransactionApiService, TransactionKind } from '../transactions/transaction-api.service';
import { ReceiptApiService, ReceiptDetail, ReceiptSummary } from './receipt-api.service';

@Component({
  selector:'app-receipts', imports:[FormsModule,RouterLink], styleUrl:'../transactions/transactions.scss',
  template:`
    <section class="page"><div class="eyebrow">ACCOUNTING</div><h1>Receipt capture</h1>
      <p>Upload a receipt, review extracted fields and create a draft for explicit posting.</p>
      <div class="panel"><input type="file" accept=".pdf,.png,.jpg,.jpeg" (change)="choose($event)">
        <button type="button" [disabled]="!file() || busy()" (click)="upload()">Upload receipt</button></div>
      @if (error()) { <p role="alert" class="error">{{ error() }}</p> }
      @if (notice()) { <p role="status">{{ notice() }}</p> }
      <div class="panel"><h2>Receipts</h2>
        @for (r of receipts(); track r.id) { <p><button type="button" (click)="select(r.id)">{{ r.fileName }}</button> {{ r.status }}</p> }
        @empty { <p>No receipts available.</p> }
      </div>
      @if (detail(); as d) {
        <div class="panel"><h2>Review receipt</h2><p>Status {{ d.summary.status }} · Confidence {{ d.summary.confidence === null ? 'Unavailable' : d.summary.confidence }}</p>
          @if (d.error) { <p role="alert">{{ d.error }}</p> }
          <div class="review">
            <div><h3>Document preview</h3>
              @if (previewUrl() && previewImage()) { <img [src]="previewUrl()" alt="Uploaded receipt" class="preview"> }
              @else if (previewUrl()) { <a [href]="previewUrl()" download="receipt.pdf">Download PDF for review</a> }
              @else { <p>Preview unavailable.</p> }
            </div>
            <form (ngSubmit)="create()"><h3>Transaction details</h3>
              <label>Date<input type="date" name="date" [(ngModel)]="date" required></label>
              <label>Type<select name="kind" [(ngModel)]="kind"><option value="Income">Income</option><option value="Expense">Expense</option></select></label>
              <label>Amount<input name="amount" type="number" min="0.0001" step="any" [(ngModel)]="amount" required></label>
              <label>Description<input name="description" [(ngModel)]="description" required></label>
              <label>Cash / bank<select name="settlement" [(ngModel)]="settlement" required><option value="">Select account</option>
                @for (a of settlementAccounts(); track a.accountId) { <option [value]="a.accountId">{{ a.code }} {{ a.name }}</option> }</select></label>
              <label>Allocation account<select name="allocation" [(ngModel)]="allocation" required><option value="">Select account</option>
                @for (a of allocationAccounts(); track a.accountId) { <option [value]="a.accountId">{{ a.code }} {{ a.name }}</option> }</select></label>
              <button type="submit" [disabled]="busy() || d.summary.status !== 'ReviewRequired'">Create draft</button>
            </form>
          </div>
          @if (d.summary.draftId; as id) {
            <p><a [routerLink]="['/tenant',tenant(), 'transactions',id]">Review draft</a></p>
            @if (draftVersion() !== null) { <button type="button" [disabled]="busy()" (click)="post()">Post draft</button> }
          }
        </div>
      }
    </section>
  `,
  styles:[`.review{display:grid;grid-template-columns:1fr 1fr;gap:24px}.review form,.review label{display:grid;gap:8px}.review form{align-content:start}.preview{max-width:100%;max-height:540px;object-fit:contain}@media(max-width:700px){.review{grid-template-columns:1fr}}`]
})
export class ReceiptsComponent {
  private readonly route=inject(ActivatedRoute);
  private readonly params=toSignal(this.route.paramMap,{initialValue:this.route.snapshot.paramMap});
  readonly tenant=()=>this.params().get('tenantId') ?? '';
  private readonly api=inject(ReceiptApiService);
  private readonly chart=inject(ChartApiService);
  private readonly ledger=inject(TransactionApiService);
  private readonly destroy=inject(DestroyRef);
  readonly receipts=signal<ReceiptSummary[]>([]);
  readonly detail=signal<ReceiptDetail|null>(null);
  readonly selected=signal<string|null>(null);
  readonly file=signal<File|null>(null);
  readonly busy=signal(false);
  readonly error=signal('');
  readonly notice=signal('');
  readonly previewUrl=signal('');
  readonly previewImage=signal(false);
  readonly accounts=signal<LedgerAccount[]>([]);
  readonly draftVersion=signal<number|null>(null);
  date=''; kind: Extract<TransactionKind,'Income'|'Expense'>='Expense'; amount=0; description=''; settlement=''; allocation='';
  constructor() {
    effect(clean=>{
      const t=this.tenant(); this.selected.set(null); this.detail.set(null); this.receipts.set([]); this.file.set(null);
      this.error.set(''); this.notice.set(''); this.busy.set(false); this.accounts.set([]);
      if(!t)return;
      const a=this.api.list(t).subscribe({next:r=>this.receipts.set(r),error:(e:unknown)=>this.fail(e)});
      const b=this.chart.get(t).subscribe({next:r=>this.accounts.set(r.accounts.filter(x=>x.isActive && x.isPostable && !x.isDeleted)),error:(e:unknown)=>this.fail(e)});
      clean(()=>{a.unsubscribe();b.unsubscribe();});
    });
    effect(clean=>{
      const t=this.tenant(),id=this.selected(); this.detail.set(null); this.draftVersion.set(null);
      if(!t || !id)return;
      let last='', initialized=false;
      const sub=timer(0,5000).pipe(switchMap(()=>this.api.get(t,id).pipe(catchError((e:unknown)=>{this.fail(e);return EMPTY;})))).subscribe(d=>{
        this.detail.set(d);
        if(!initialized && d.fields){this.date=d.fields.date??'';this.amount=d.fields.amount??0;this.description=d.fields.description??'';initialized=true;}
        if(d.summary.draftId && last!==d.summary.draftId){last=d.summary.draftId;
          this.ledger.get(t,last).pipe(takeUntilDestroyed(this.destroy)).subscribe({next:x=>{if(this.selected()===id && this.tenant()===t)this.draftVersion.set(x.summary.status==='Draft'?x.summary.version:null);},error:(e:unknown)=>this.fail(e)});
        }
      });
      const preview=this.api.preview(t,id).subscribe({next:b=>{
        const url=URL.createObjectURL(b); this.previewUrl.set(url); this.previewImage.set(b.type==='image/png'||b.type==='image/jpeg');
      },error:()=>this.previewUrl.set('')});
      clean(()=>{sub.unsubscribe();preview.unsubscribe();const url=this.previewUrl();if(url)URL.revokeObjectURL(url);this.previewUrl.set('');});
    });
  }
  private fail(e:unknown){this.error.set(uiErrorMessage(e,'Receipt operation failed.'));}
  choose(e:Event){const x=e.target;if(x instanceof HTMLInputElement){const f=x.files?.[0]??null;
    if(f && (f.size>2097152 || !/\.(pdf|png|jpe?g)$/i.test(f.name))){this.file.set(null);this.error.set('Choose a PDF, PNG or JPEG up to 2 MB.');return;}this.file.set(f);this.error.set('');}}
  select(id:string){this.error.set('');this.date='';this.amount=0;this.description='';this.settlement='';this.allocation='';this.selected.set(id);}
  settlementAccounts(){return this.accounts().filter(a=>a.classification==='cash'||a.classification==='bank');}
  allocationAccounts(){return this.accounts().filter(a=>a.accountType===this.kind.toLowerCase());}
  upload(){const f=this.file(),t=this.tenant();if(!f||this.busy())return;this.busy.set(true);
    this.api.upload(t,f).pipe(takeUntilDestroyed(this.destroy)).subscribe({next:r=>{if(t!==this.tenant())return;this.busy.set(false);this.file.set(null);this.select(r.id);this.notice.set('Receipt queued.');
      this.api.list(t).pipe(takeUntilDestroyed(this.destroy)).subscribe({next:x=>{if(t===this.tenant())this.receipts.set(x);},error:(e:unknown)=>this.fail(e)});
    },error:(e:unknown)=>{this.busy.set(false);this.fail(e);}});}
  create(){const id=this.selected(),t=this.tenant();if(!id||this.busy())return;
    if(!this.date||!this.description||!this.settlement||!this.allocation||this.amount<=0){this.error.set('Complete all transaction fields.');return;}
    this.busy.set(true);const amount=String(this.amount);
    this.api.draft(t,id,{date:this.date,kind:this.kind,amount,description:this.description,settlementAccountId:this.settlement,destinationAccountId:null,allocations:[{accountId:this.allocation,amount}]}).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next:r=>{this.busy.set(false);this.notice.set('Draft created. Review before posting.');this.detail.update(d=>d?{...d,summary:{...d.summary,status:'DraftCreated',draftId:r.id}}:d);
        this.ledger.get(t,r.id).pipe(takeUntilDestroyed(this.destroy)).subscribe({next:x=>this.draftVersion.set(x.summary.version),error:(e:unknown)=>this.fail(e)});},
      error:(e:unknown)=>{this.busy.set(false);this.fail(e);}});
  }
  post(){const t=this.tenant(),id=this.detail()?.summary.draftId,v=this.draftVersion();if(!id||v===null||this.busy()||!window.confirm('Post this reviewed draft?'))return;
    this.busy.set(true);this.ledger.post(t,id,v).pipe(takeUntilDestroyed(this.destroy)).subscribe({next:()=>{this.busy.set(false);this.draftVersion.set(null);this.notice.set('Draft posted.');},error:(e:unknown)=>{this.busy.set(false);this.fail(e);}});}
}
