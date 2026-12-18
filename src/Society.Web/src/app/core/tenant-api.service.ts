import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { RuntimeConfigService } from './runtime-config.service';

export type TenantEntityType = 'trust' | 'society';

export interface TenantSummary {
  tenantId: string;
  name: string;
  entityType: TenantEntityType;
  status: 'pending' | 'active' | 'disabled';
  provisioningState?: 'pending' | 'complete' | 'failed';
  version?: number;
}

export interface CreateTenantRequest {
  name: string;
  entityType: TenantEntityType;
  initialAdminEmail: string;
}

export interface TenantMembership extends TenantSummary {
  accessLevel: 'read-only' | 'write';
  isTenantAdmin: boolean;
}

export interface TenantUser {
  identitySubject: string;
  email: string | null;
  accessLevel: 'read-only' | 'write';
  isTenantAdmin: boolean;
  status: 'active' | 'disabled';
  createdAt: string;
  updatedAt: string;
  disabledAt: string | null;
}

export interface TenantInvitation {
  invitationId: string;
  email: string;
  accessLevel: 'read-only' | 'write';
  isTenantAdmin: boolean;
  status: 'pending' | 'accepted' | 'expired' | 'revoked';
  createdAt: string;
  acceptedAt: string | null;
  identityProvisioningStatus?: string | null;
}

export interface TenantAccess {
  accessLevel: 'read-only' | 'write';
  isTenantAdmin: boolean;
}

export interface CreateTenantInvitationRequest {
  firstName?: string; lastName?: string; initialPassword?: string;
  email: string;
  accessLevel: 'read-only' | 'write';
  isTenantAdmin: boolean;
}

export interface TenantProfile {
  tenantId: string;
  version: number;
  displayName: string;
  entityType: TenantEntityType;
  addresses: { addressKind: string; addressLine1: string; addressLine2?: string | null; city: string; state: string; postalCode: string; country: string }[];
  contacts: { contactKind: string; name: string; email?: string | null; phone?: string | null }[];
  registrations: { registrationType: string; registrationTypeName: string; registrationNumber: string; registeringAuthority: string; registrationDate: string }[];
}

export type TenantProfileUpdate = Omit<TenantProfile, 'tenantId' | 'registrations'> & {
  registrations: Omit<TenantProfile['registrations'][number], 'registrationTypeName'>[];
};

export interface AccountingSettings {
  financialYearStartMonth: number;
  financialYearStartDay: number;
  amountDecimalPlaces: number;
  commencedThisFinancialYear: boolean;
  financialYearLocked: boolean;
  version: number;
  currentFinancialYearStart: string;
  currentFinancialYearEnd: string;
  currency: string;
  basis: string;
}

export type AccountingSettingsUpdate = Pick<AccountingSettings,
  'financialYearStartMonth' | 'financialYearStartDay' | 'amountDecimalPlaces' | 'commencedThisFinancialYear' | 'version'
> & { lockFinancialYear: boolean };
@Injectable({ providedIn: 'root' })
export class TenantApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfigService);

  listTenants() {
    return this.http.get<TenantSummary[]>(`${this.config.config()?.apiBaseUrl}/api/v1/admin/tenants`);
  }

  createTenant(request: CreateTenantRequest) {
    return this.http.post<TenantSummary>(`${this.config.config()?.apiBaseUrl}/api/v1/admin/tenants`, request);
  }

  changeTenantLifecycle(tenantId: string, action: 'disable' | 'reactivate' | 'retry-provisioning', version: number) {
    return this.http.post<void>(`${this.config.config()?.apiBaseUrl}/api/v1/admin/tenants/${tenantId}/${action}`, {},
      { headers: { 'If-Match': `"${version}"` } });
  }

  listMyTenants() {
    return this.http.get<TenantMembership[]>(`${this.config.config()?.apiBaseUrl}/api/v1/me/tenants`);
  }

  acceptInvitations() {
    return this.http.post<{ acceptedTenantIds: string[] }>(`${this.config.config()?.apiBaseUrl}/api/v1/me/invitations/accept`, {});
  }

  getAccountingSettings(tenantId: string) {
    return this.http.get<AccountingSettings>(`${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenantId}/settings`);
  }

  saveAccountingSettings(tenantId: string, settings: AccountingSettingsUpdate) {
    return this.http.put<AccountingSettings>(`${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenantId}/settings`, settings);
  }
  getProfile(tenantId: string) {
    return this.http.get<TenantProfile>(`${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenantId}/profile`);
  }

  saveProfile(tenantId: string, profile: TenantProfileUpdate) {
    return this.http.put<void>(`${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenantId}/profile`, profile);
  }

  getTenantAccess(tenantId: string) {
    return this.http.get<TenantAccess>(`${this.config.config()?.apiBaseUrl}/api/v1/me/tenants/${tenantId}/access`);
  }

  listTenantUsers(tenantId: string) {
    return this.http.get<TenantUser[]>(`${this.config.config()?.apiBaseUrl}/api/v1/tenants/${tenantId}/users`);
  }

  listTenantInvitations(tenantId: string) {
    return this.http.get<TenantInvitation[]>(`${this.config.config()?.apiBaseUrl}/api/v1/tenants/${tenantId}/invitations`);
  }

  createTenantInvitation(tenantId: string, invitation: CreateTenantInvitationRequest) {
    return this.http.post<TenantInvitation>(`${this.config.config()?.apiBaseUrl}/api/v1/tenants/${tenantId}/invitations`, invitation);
  }

  revokeTenantInvitation(tenantId: string, invitationId: string) {
    return this.http.post<void>(`${this.config.config()?.apiBaseUrl}/api/v1/tenants/${tenantId}/invitations/${invitationId}/revoke`, {});
  }

  updateTenantUser(tenantId: string, user: Pick<TenantUser, 'identitySubject' | 'accessLevel' | 'isTenantAdmin'>) {
    return this.http.put<void>(`${this.config.config()?.apiBaseUrl}/api/v1/tenants/${tenantId}/users/${encodeURIComponent(user.identitySubject)}`, {
      accessLevel: user.accessLevel,
      isTenantAdmin: user.isTenantAdmin,
    });
  }

  changeTenantUserStatus(tenantId: string, user: TenantUser, action: 'deactivate' | 'reactivate') {
    return this.http.post<void>(`${this.config.config()?.apiBaseUrl}/api/v1/tenants/${tenantId}/users/${encodeURIComponent(user.identitySubject)}/${action}`, {});
  }
}
