import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, ComponentFixture } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of } from 'rxjs';
import { RuntimeConfigService } from '../../core/runtime-config.service';
import { FinancialStatementsComponent } from './financial-statements.component';

describe('Financial statements', () => {
  let fixture: ComponentFixture<FinancialStatementsComponent>;
  let http: HttpTestingController;
  const params = convertToParamMap({ tenantId: 'tenant-1' });
  const report = { kind: 'IncomeExpense', fiscalYearStart: '2026-04-01', asOf: '2027-03-31', previousYear: 'Unavailable',
    rows: [], currentIncome: 0, currentExpense: 0, currentSurplus: 0, previousIncome: null, previousExpense: null,
    previousSurplus: null, currentAssets: 0, currentLiabilities: 0, currentEquity: 0,
    previousAssets: null, previousLiabilities: null, previousEquity: null };
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [FinancialStatementsComponent], providers: [
      provideHttpClient(), provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { paramMap: of(params), snapshot: { paramMap: params } } },
      { provide: RuntimeConfigService, useValue: { config: () => ({ apiBaseUrl: '' }) } },
    ] }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(FinancialStatementsComponent);
    fixture.detectChanges();
    http.expectOne(r => r.url.includes('/fiscal-years')).flush({ start: '2026-04-01', end: '2027-03-31' });
    fixture.detectChanges();
  });
  afterEach(() => http.verify());
  it('renders unavailable comparison and requests a filtered balance sheet', () => {
    http.expectOne(r => r.url.includes('/reports/income-expense')).flush(report);
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Unavailable');
    fixture.componentInstance.kind = 'balance-sheet';
    fixture.componentInstance.compare = false;
    fixture.componentInstance.apply(); fixture.detectChanges();
    const request = http.expectOne(r => r.url.includes('/reports/balance-sheet'));
    expect(request.request.params.get('comparePreviousYear')).toBe('false');
    request.flush({ ...report, kind: 'BalanceSheet' });
  });
  it('shows report failures and retries', () => {
    http.expectOne(r => r.url.includes('/reports/income-expense')).flush({ detail: 'Unavailable' }, { status: 503, statusText: 'Unavailable' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')).not.toBeNull();
    fixture.componentInstance.retry(); fixture.detectChanges();
    http.expectOne(r => r.url.includes('/reports/income-expense')).flush(report);
  });
  it('requests the selected export format', () => {
    http.expectOne(r => r.url.includes('/reports/income-expense')).flush(report);
    fixture.componentInstance.download('xlsx');
    const request = http.expectOne(r => r.url.includes('/export'));
    expect(request.request.params.get('format')).toBe('xlsx');
    request.flush(new Blob(), { status: 500, statusText: 'Failed' });
    expect(fixture.componentInstance.error()).toBeTruthy();
  });
});
