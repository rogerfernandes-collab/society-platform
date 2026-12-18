import { Component, OnInit, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { TenantApiService, TenantProfile } from '../core/tenant-api.service';
import { ApiHttpError, uiErrorMessage } from '../core/problem-details';

@Component({
  selector: 'app-tenant-profile',
  imports: [FormsModule, RouterLink],
  template: `
    <section class="tenant-content">
      <a class="back" routerLink="/tenant">← All organisations</a>
      @if (loading()) { <p>Loading organisation profile…</p> }
      @if (error()) { <div class="notice error" role="alert">We could not load this organisation. It may be unavailable or your access may have changed.</div> }
      @if (!loading() && !error()) {
        <div class="eyebrow">ORGANISATION PROFILE</div>
        <h1>{{ displayName || 'Complete your organisation profile' }}</h1>
        <a class="users-link" [routerLink]="['/tenant', tenantId, 'settings']">Accounting settings →</a>
        @if (canManageUsers()) { <a class="users-link" [routerLink]="['/tenant', tenantId, 'users']">Manage users and invitations →</a> }
        <p>These details are stored in the Accounting database and are visible only to authorised members of this organisation.</p>
        @if (saved()) { <div class="notice">Profile saved.</div> }
        @if (saveError()) { <div class="notice error" role="alert">{{ saveError() }} <button type="button" (click)="load()">Reload profile</button></div> }
        <form (ngSubmit)="save()">
          <fieldset [disabled]="!canManageUsers() || saving()">
          <label>Organisation name<input name="displayName" [(ngModel)]="displayName" required maxlength="160"></label>
          <label>Organisation type<select name="entityType" [(ngModel)]="entityType"><option value="trust">Trust</option><option value="society">Society</option></select></label>
          <h2>Registration</h2>
          <label>Registration category<select name="registrationType" [(ngModel)]="registrationType" required><option value="">Select registration type</option><option value="maharashtra-society">Maharashtra Society</option><option value="maharashtra-public-trust">Maharashtra Public Trust</option><option value="maharashtra-private-trust">Maharashtra Private Trust</option></select></label>
          <div class="grid">
            <label>Registration number<input name="registrationNumber" [(ngModel)]="registrationNumber" maxlength="100" [required]="!!registrationType"></label>
            <label>Registering authority<input name="registeringAuthority" [(ngModel)]="registeringAuthority" maxlength="160" [required]="!!registrationType"></label>
            <label>Registration date<input name="registrationDate" type="date" [(ngModel)]="registrationDate" [required]="!!registrationType"></label>
          </div>
          <h2>Registered address</h2>
          <label>Address line 1<input name="addressLine1" [(ngModel)]="addressLine1" maxlength="200"></label>
          <label>Address line 2<input name="addressLine2" [(ngModel)]="addressLine2" maxlength="200"></label>
          <div class="grid">
            <label>City<input name="city" [(ngModel)]="city" [required]="!!addressLine1"></label><label>State<input name="state" [(ngModel)]="state" [required]="!!addressLine1"></label><label>Postal code<input name="postalCode" [(ngModel)]="postalCode" [required]="!!addressLine1"></label>
          </div>
          <h2>Primary contact</h2>
          <div class="grid">
            <label>Contact name<input name="contactName" [(ngModel)]="contactName"></label><label>Email<input name="contactEmail" type="email" [(ngModel)]="contactEmail"></label><label>Phone<input name="contactPhone" [(ngModel)]="contactPhone"></label>
          </div>
          @if (canManageUsers()) { <button type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save profile' }}</button> }
          </fieldset>
        </form>
      }
    </section>
  `,
  styles: [`
    :host{display:block}.tenant-content{width:min(100% - 40px,780px);margin:auto;padding:38px 0 55px}.back{display:inline-block;margin-bottom:28px;color:#32614f;font-size:12px;text-decoration:none}.eyebrow{color:#648475;font-size:9px;font-weight:800;letter-spacing:.16em}h1{margin:12px 0;color:#203b30;font-family:Georgia,serif;font-size:clamp(32px,4vw,44px);font-weight:400}.users-link{display:inline-block;margin:2px 0 16px;color:#286247;font-size:12px;font-weight:650;text-decoration:none}p{color:#6f7e75;font-size:13px;line-height:1.7}.notice{margin:18px 0;padding:12px 15px;border:1px solid #d2e4d5;border-radius:8px;background:#f3faf3;color:#315c41;font-size:12px}.notice.error{border-color:#f0d3ce;background:#fff7f5;color:#8f4135}form{display:grid;gap:16px;margin-top:26px;padding:24px;border:1px solid #e5e9df;border-radius:12px;background:white}label{display:grid;gap:7px;color:#4b5e52;font-size:11px;font-weight:650}input,select{box-sizing:border-box;width:100%;min-height:40px;padding:9px 10px;border:1px solid #dce4dd;border-radius:6px;background:#fff;color:#24392e;font:inherit;font-weight:400}h2{margin:13px 0 0;color:#294638;font-family:Georgia,serif;font-size:20px;font-weight:400}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:13px}button{justify-self:start;padding:11px 20px;border:0;border-radius:6px;background:#286247;color:#fff;font-size:12px;font-weight:650;cursor:pointer}button:disabled{opacity:.6}
    fieldset{display:grid;gap:16px;min-width:0;margin:0;padding:0;border:0}
  `],
})
export class TenantProfileComponent implements OnInit {
  readonly loading = signal(true); readonly error = signal(false); readonly saving = signal(false); readonly saved = signal(false); readonly saveError = signal('');
  private version = 0;
  readonly canManageUsers = signal(false);
  readonly tenantId: string;
  displayName = ''; entityType: 'trust' | 'society' = 'society';
  registrationType = ''; registrationNumber = ''; registeringAuthority = ''; registrationDate = '';
  addressLine1 = ''; addressLine2 = ''; city = ''; state = 'Maharashtra'; postalCode = '';
  contactName = ''; contactEmail = ''; contactPhone = '';

  constructor(route: ActivatedRoute, private readonly api: TenantApiService) {
    this.tenantId = route.snapshot.paramMap.get('tenantId') ?? '';
  }

  ngOnInit(): void {
    this.api.getTenantAccess(this.tenantId).subscribe({ next: (access) => this.canManageUsers.set(access.isTenantAdmin), error: () => this.canManageUsers.set(false) });
    this.load();
  }

  load(): void {
    this.loading.set(true); this.error.set(false); this.saveError.set('');
    this.api.getProfile(this.tenantId).subscribe({
      next: (profile) => { this.loadProfile(profile); this.loading.set(false); },
      error: (error: unknown) => {
        if (error instanceof ApiHttpError && error.status === 404) this.loading.set(false);
        else { this.error.set(true); this.loading.set(false); }
      },
    });
  }

  save(): void {
    if (!this.version || this.saving()) { this.saveError.set('Reload the profile before saving.'); return; }
    if (!this.displayName.trim() || !this.registrationType || !this.registrationNumber.trim() || !this.registeringAuthority.trim() || !this.registrationDate) {
      this.saveError.set('Enter the organisation name and complete the registration details.'); return;
    }
    this.saving.set(true); this.saved.set(false); this.saveError.set('');
    const addresses = this.addressLine1.trim() ? [{ addressKind: 'registered', addressLine1: this.addressLine1, addressLine2: this.addressLine2 || null, city: this.city, state: this.state, postalCode: this.postalCode, country: 'India' }] : [];
    const contacts = this.contactName.trim() ? [{ contactKind: 'primary', name: this.contactName, email: this.contactEmail || null, phone: this.contactPhone || null }] : [];
    const registrations = this.registrationType ? [{ registrationType: this.registrationType, registrationNumber: this.registrationNumber, registeringAuthority: this.registeringAuthority, registrationDate: this.registrationDate }] : [];
    this.api.saveProfile(this.tenantId, { displayName: this.displayName, entityType: this.entityType, addresses, contacts, registrations, version: this.version }).subscribe({
      next: () => {
        this.saved.set(true);
        this.api.getProfile(this.tenantId).subscribe({
          next: profile => { this.loadProfile(profile); this.saving.set(false); },
          error: () => { this.saving.set(false); this.saveError.set('Saved successfully. Reload the page before making further changes.'); this.version = 0; },
        });
      },
      error: (error: unknown) => { this.saving.set(false); this.saveError.set(uiErrorMessage(error, 'Profile could not be saved. Check the details and try again.')); },
    });
  }

  private loadProfile(profile: TenantProfile): void {
    this.version = profile.version;
    this.displayName = profile.displayName; this.entityType = profile.entityType;
    const address = profile.addresses[0]; if (address) { this.addressLine1 = address.addressLine1; this.addressLine2 = address.addressLine2 ?? ''; this.city = address.city; this.state = address.state; this.postalCode = address.postalCode; }
    const contact = profile.contacts[0]; if (contact) { this.contactName = contact.name; this.contactEmail = contact.email ?? ''; this.contactPhone = contact.phone ?? ''; }
    const registration = profile.registrations[0]; if (registration) { this.registrationType = registration.registrationType; this.registrationNumber = registration.registrationNumber; this.registeringAuthority = registration.registeringAuthority; this.registrationDate = registration.registrationDate; }
  }
}
