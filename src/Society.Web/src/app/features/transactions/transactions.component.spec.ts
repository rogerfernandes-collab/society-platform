import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { RuntimeConfigService } from '../../core/runtime-config.service';
import { problemDetailsInterceptor } from '../../core/problem-details.interceptor';
import { TransactionsComponent } from './transactions.component';

describe('Transaction dashboard', () => {
  let fixture: ComponentFixture<TransactionsComponent>;
  let http: HttpTestingController;
  const base = '/api/v1/accounting/tenants/tenant-1';
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TransactionsComponent],
      providers: [provideRouter([]), provideHttpClient(withInterceptors([problemDetailsInterceptor])), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ tenantId: 'tenant-1' })),
          snapshot: { paramMap: convertToParamMap({ tenantId: 'tenant-1' }) } } },
        { provide: RuntimeConfigService, useValue: { config: () => ({ apiBaseUrl: '' }) } }],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TransactionsComponent);
    fixture.detectChanges();
    http.expectOne(r => r.url === base + '/transactions').flush({ total: 1, items: [
      { id: 'draft', date: '2026-05-01', kind: 'Income', amount: 25, description: 'Donation', status: 'Draft', version: 9 }] });
    http.expectOne(base + '/settings').flush({ amountDecimalPlaces: 2 });
    http.expectOne('/api/v1/me/tenants/tenant-1/access').flush({ accessLevel: 'write', isTenantAdmin: false });
    fixture.detectChanges();
  });
  afterEach(() => { http.verify(); vi.restoreAllMocks(); });
  it('posts a draft with its version and displays a stale conflict', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    fixture.componentInstance.post('draft', 9);
    const request = http.expectOne({ method: 'POST', url: base + '/transactions/draft/post' });
    expect(request.request.headers.get('If-Match')).toBe('"9"');
    request.flush({ detail: 'Transaction changed.' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent).toContain('Reload the latest details');
  });
});
