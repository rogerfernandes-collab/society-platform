import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { RuntimeConfigService } from '../core/runtime-config.service';
import { problemDetailsInterceptor } from '../core/problem-details.interceptor';
import { TenantProfileComponent } from './tenant-profile.component';

describe('TenantProfileComponent error states', () => {
  let fixture: ComponentFixture<TenantProfileComponent>;
  let http: HttpTestingController;
  const profileUrl = '/api/v1/accounting/tenants/tenant-1/profile';
  const profile = {
    tenantId: 'tenant-1', displayName: 'Example Trust', entityType: 'trust', version: 12,
    addresses: [], contacts: [], registrations: [{
      registrationType: 'maharashtra-public-trust', registrationTypeName: 'Public Trust',
      registrationNumber: '123', registeringAuthority: 'Authority', registrationDate: '2025-01-01',
    }],
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TenantProfileComponent],
      providers: [
        provideRouter([]), provideHttpClient(withInterceptors([problemDetailsInterceptor])), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ tenantId: 'tenant-1' }) } } },
        { provide: RuntimeConfigService, useValue: { config: () => ({ apiBaseUrl: '' }) } },
      ],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TenantProfileComponent);
    fixture.detectChanges();
    http.expectOne('/api/v1/me/tenants/tenant-1/access').flush({ isTenantAdmin: true });
    http.expectOne(profileUrl).flush(profile);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  function submit(): void {
    const form = (fixture.nativeElement as HTMLElement).querySelector('form');
    if (!form) throw new Error('Profile form not found');
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
  }

  it('Save_InvalidRequest_DisplaysValidationDetails', () => {
    submit();
    const request = http.expectOne({ method: 'PUT', url: profileUrl });
    expect(request.request.body.version).toBe(12);
    request.flush({ title: 'Bad Request', errors: { registration: ['Registration number is invalid.'] } },
      { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent)
      .toContain('Registration number is invalid.');
  });

  it('Save_StaleVersion_OffersReloadAndUsesLatestVersion', () => {
    submit();
    http.expectOne({ method: 'PUT', url: profileUrl }).flush({ detail: 'Profile changed.' },
      { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    const alert = (fixture.nativeElement as HTMLElement).querySelector('[role=alert]');
    expect(alert?.textContent).toContain('Reload the latest details');
    const reload = alert?.querySelector('button');
    expect(reload?.textContent).toContain('Reload profile');
    reload?.click();
    http.expectOne(profileUrl).flush({ ...profile, version: 13 });
    fixture.detectChanges();
    submit();
    const request = http.expectOne({ method: 'PUT', url: profileUrl });
    expect(request.request.body.version).toBe(13);
    request.flush(null);
    http.expectOne(profileUrl).flush({ ...profile, version: 14 });
  });
});
