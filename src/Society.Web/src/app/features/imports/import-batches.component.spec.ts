import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ImportApiService } from './import-api.service';
import { ImportBatchesComponent } from './import-batches.component';

describe('Import batches', () => {
  const api = { list: vi.fn(() => of([])), upload: vi.fn(() => throwError(() => new Error('Failed'))),
    template: vi.fn(() => throwError(() => new Error('Failed'))) };
  beforeEach(async () => {
    const params = convertToParamMap({ tenantId: 'tenant-1' });
    await TestBed.configureTestingModule({ imports: [ImportBatchesComponent], providers: [
      { provide: ActivatedRoute, useValue: { paramMap: of(params), snapshot: { paramMap: params } } },
      { provide: ImportApiService, useValue: api },
    ] }).compileComponents();
  });
  afterEach(() => vi.clearAllMocks());
  it('downloads the selected tenant template and handles errors', () => {
    const fixture = TestBed.createComponent(ImportBatchesComponent); fixture.detectChanges();
    fixture.componentInstance.downloadTemplate(); fixture.detectChanges();
    expect(api.template).toHaveBeenCalledWith('tenant-1');
    expect(fixture.componentInstance.error()).toBeTruthy();
  });
  it('rejects unsupported files before upload', () => {
    const fixture = TestBed.createComponent(ImportBatchesComponent); fixture.detectChanges();
    const input = document.createElement('input'); input.type = 'file';
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'bad.exe')] });
    fixture.componentInstance.choose({ target: input } as unknown as Event);
    fixture.componentInstance.upload(); fixture.detectChanges();
    expect(api.upload).not.toHaveBeenCalled();
    expect(fixture.componentInstance.error()).toContain('CSV or XLSX');
  });
  it('sends control totals and displays upload errors', () => {
    const fixture = TestBed.createComponent(ImportBatchesComponent); fixture.detectChanges();
    const component = fixture.componentInstance;
    component.file.set(new File(['data'], 'test.csv')); component.useControls = true;
    component.upload(); fixture.detectChanges();
    expect(api.upload).toHaveBeenCalledWith('tenant-1', expect.any(File), component.controls);
    expect(component.error()).toBeTruthy();
    expect(component.busy()).toBe(false);
  });
});
