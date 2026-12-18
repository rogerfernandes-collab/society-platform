import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { vi } from 'vitest';
import { BehaviorSubject } from 'rxjs';
import { RuntimeConfigService } from '../../core/runtime-config.service';
import { problemDetailsInterceptor } from '../../core/problem-details.interceptor';
import { TransactionEditorComponent } from './transaction-editor.component';

describe('Transaction editor', () => {
  let fixture: ComponentFixture<TransactionEditorComponent>;
  let http: HttpTestingController;
  let routeParams: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  const base = '/api/v1/accounting/tenants/tenant-1';
  const account = (accountId: string, classification: string, accountType: string) => ({
    accountId, classification, accountType, code: accountId, name: accountId, reportGroup: classification,
    isActive: true, isPostable: true, isDeleted: false, isSystemControlled: false, version: 1, normalSide: 'D',
  });
  const chart = { accounts: [account('bank', 'bank', 'asset'), account('donations', 'donations', 'income'),
    account('fees', 'annual-membership', 'income'), account('cash', 'cash', 'asset')],
    classifications: [], reportGroups: [], transactionTypes: ['INCOME', 'EXPENSE', 'TRANSFER'],
    defaults: [{ transactionType: 'INCOME', role: 'settlement', accountId: 'bank' },
      { transactionType: 'INCOME', role: 'allocation', accountId: 'donations' }] };

  beforeEach(async () => {
    routeParams = new BehaviorSubject(convertToParamMap({ tenantId: 'tenant-1', id: 'draft-1' }));
    await TestBed.configureTestingModule({
      imports: [TransactionEditorComponent],
      providers: [provideRouter([]), provideHttpClient(withInterceptors([problemDetailsInterceptor])), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: routeParams.asObservable(),
          snapshot: { paramMap: convertToParamMap({ tenantId: 'tenant-1', id: 'draft-1' }) } } },
        { provide: RuntimeConfigService, useValue: { config: () => ({ apiBaseUrl: '' }) } }],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TransactionEditorComponent);
    fixture.detectChanges();
    http.expectOne(base + '/chart').flush(chart);
    http.expectOne(base + '/settings').flush({ amountDecimalPlaces: 2 });
    http.expectOne('/api/v1/me/tenants/tenant-1/access').flush({ accessLevel: 'write', isTenantAdmin: false });
    http.expectOne(base + '/transactions/draft-1').flush({
      summary: { id: 'draft-1', date: '2026-05-01', kind: 'Income', amount: 100, description: 'Donation', status: 'Draft', version: 7 },
      settlementAccountId: 'bank', destinationAccountId: null, allocations: [{ accountId: 'donations', amount: 100 }],
    });
    fixture.detectChanges();
  });
  afterEach(() => http.verify());

  it('shows a validation problem and sends the current version on save', () => {
    fixture.componentInstance.save();
    const request = http.expectOne({ method: 'PUT', url: base + '/transactions/draft-1' });
    expect(request.request.headers.get('If-Match')).toBe('"7"');
    expect(request.request.body.allocations).toEqual([{ accountId: 'donations', amount: '100' }]);
    request.flush({ detail: 'Account is inactive.' }, { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent).toContain('Account is inactive.');
  });

  it('preserves edits on conflict and offers a reload', () => {
    fixture.componentInstance.save();
    http.expectOne(base + '/transactions/draft-1').flush({ detail: 'Draft changed.' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    expect(fixture.componentInstance.conflict()).toBe(true);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Reload latest (discard edits)');
  });

  it('does not post a draft changed after saving', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    fixture.componentInstance.save(true);
    http.expectOne({ method: 'PUT', url: base + '/transactions/draft-1' }).flush(null);
    http.expectOne({ method: 'GET', url: base + '/transactions/draft-1' }).flush({
      summary: { id: 'draft-1', date: '2026-05-01', kind: 'Income', amount: 100, description: 'Changed', status: 'Draft', version: 8 },
      settlementAccountId: 'bank', destinationAccountId: null, allocations: [{ accountId: 'donations', amount: 100 }],
    });
    http.expectNone(base + '/transactions/draft-1/post');
    expect(fixture.componentInstance.conflict()).toBe(true);
    expect(fixture.componentInstance.savedDraftId()).toBe('draft-1');
    vi.restoreAllMocks();
  });

  it('posts the matching saved draft with its current version', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.componentInstance.save(true);
    http.expectOne({ method: 'PUT', url: base + '/transactions/draft-1' }).flush(null);
    http.expectOne({ method: 'GET', url: base + '/transactions/draft-1' }).flush({
      summary: { id: 'draft-1', date: '2026-05-01', kind: 'Income', amount: 100, description: 'Donation', status: 'Draft', version: 8 },
      settlementAccountId: 'bank', destinationAccountId: null, allocations: [{ accountId: 'donations', amount: 100 }],
    });
    const post = http.expectOne({ method: 'POST', url: base + '/transactions/draft-1/post' });
    expect(post.request.headers.get('If-Match')).toBe('"8"');
    post.flush(null);
    vi.restoreAllMocks();
  });

  it('blocks saving an unbalanced split', () => {
    fixture.componentInstance.add();
    fixture.componentInstance.allocations.at(1).setValue({ accountId: 'fees', amount: '5' });
    expect(fixture.componentInstance.valid()).toBe(false);
    fixture.componentInstance.save();
    http.expectNone({ method: 'PUT', url: base + '/transactions/draft-1' });
  });

  it('applies tenant defaults to a new draft and allows overrides', () => {
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    routeParams.next(convertToParamMap({ tenantId: 'tenant-1' }));
    fixture.detectChanges();
    http.expectOne(base + '/chart').flush(chart);
    http.expectOne(base + '/settings').flush({ amountDecimalPlaces: 2 });
    http.expectOne('/api/v1/me/tenants/tenant-1/access').flush({ accessLevel: 'write' });
    fixture.detectChanges();
    expect(fixture.componentInstance.form.controls.settlement.value).toBe('bank');
    expect(fixture.componentInstance.allocations.at(0).controls.accountId.value).toBe('donations');
    fixture.componentInstance.allocations.at(0).controls.accountId.setValue('fees');
    fixture.componentInstance.allocations.at(0).controls.amount.setValue('10');
    fixture.componentInstance.form.controls.amount.setValue('10');
    fixture.componentInstance.form.controls.description.setValue('Membership');
    expect(fixture.componentInstance.valid()).toBe(true);
    fixture.componentInstance.save();
    const request = http.expectOne({ method: 'POST', url: base + '/transactions' });
    expect(request.request.body.allocations[0].accountId).toBe('fees');
    request.flush({ id: 'new-draft' });
  });
});
