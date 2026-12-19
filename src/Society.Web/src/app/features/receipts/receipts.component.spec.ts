import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ChartApiService } from '../../core/chart-api.service';
import { ReceiptApiService } from './receipt-api.service';
import { ReceiptsComponent } from './receipts.component';
import { TransactionApiService } from '../transactions/transaction-api.service';

describe('Receipt capture', () => {
  const api = { list: vi.fn(() => of([])), upload: vi.fn(() => throwError(() => new Error('Upload failed'))) };
  beforeEach(async () => {
    const params = convertToParamMap({ tenantId: 'tenant-1' });
    await TestBed.configureTestingModule({ imports: [ReceiptsComponent], providers: [
      { provide: ActivatedRoute, useValue: { paramMap: of(params), snapshot: { paramMap: params } } },
      { provide: ReceiptApiService, useValue: api },
      { provide: ChartApiService, useValue: { get: () => of({ accounts: [] }) } },
      { provide: TransactionApiService, useValue: {} },
    ] }).compileComponents();
  });
  afterEach(() => vi.clearAllMocks());
  it('shows upload errors without leaving the form busy', () => {
    const fixture = TestBed.createComponent(ReceiptsComponent); fixture.detectChanges();
    const component = fixture.componentInstance;
    component.file.set(new File(['image'], 'receipt.png')); component.upload(); fixture.detectChanges();
    expect(api.upload).toHaveBeenCalledWith('tenant-1', expect.any(File));
    expect(component.busy()).toBe(false);
    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')).not.toBeNull();
  });
});
