import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { RuntimeConfigService } from '../../core/runtime-config.service';
import { problemDetailsInterceptor } from '../../core/problem-details.interceptor';
import { FiscalYearComponent } from './fiscal-year.component';

describe('Fiscal year controls', () => {
  let fixture: ComponentFixture<FiscalYearComponent>;
  let http: HttpTestingController;
  const base = '/api/v1/accounting/tenants/tenant-1/fiscal-years';
  const year = { start: '2026-04-01', end: '2027-03-31', isClosed: false, hasOpeningJournal: true, version: 0 };
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [FiscalYearComponent],
      providers: [provideRouter([]), provideHttpClient(withInterceptors([problemDetailsInterceptor])), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ tenantId: 'tenant-1' })),
          snapshot: { paramMap: convertToParamMap({ tenantId: 'tenant-1' }) } } },
        { provide: RuntimeConfigService, useValue: { config: () => ({ apiBaseUrl: '' }) } }],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(FiscalYearComponent);
    fixture.detectChanges();
    http.expectOne(base).flush(year);
    http.expectOne('/api/v1/me/tenants/tenant-1/access').flush({ isTenantAdmin: true, accessLevel: 'write' });
    fixture.detectChanges();
  });
  afterEach(() => { http.verify(); vi.restoreAllMocks(); });

  it('sends the year version and displays a conflict', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    fixture.componentInstance.change('close');
    const request = http.expectOne({ method: 'POST', url: base + '/2026-04-01/close' });
    expect(request.request.headers.get('If-Match')).toBe('"0"');
    request.flush({ detail: 'Year changed.' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent)
      .toContain('Reload the latest details');
  });

  it('reopens a closed year using the latest version', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    fixture.componentInstance.year.set({ ...year, isClosed: true, version: 17 });
    fixture.componentInstance.change('reopen');
    const request = http.expectOne({ method: 'POST', url: base + '/2026-04-01/reopen' });
    expect(request.request.headers.get('If-Match')).toBe('"17"');
    request.flush(null);
    fixture.detectChanges();
    http.expectOne(base).flush({ ...year, version: 18 });
    http.expectOne('/api/v1/me/tenants/tenant-1/access').flush({ isTenantAdmin: true, accessLevel: 'write' });
  });
});
