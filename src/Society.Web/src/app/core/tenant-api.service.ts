import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { RuntimeConfigService } from './runtime-config.service';

export type TenantEntityType = 'trust' | 'society';

export interface TenantSummary {
  tenantId: string;
  name: string;
  entityType: TenantEntityType;
  status: 'pending' | 'active' | 'disabled';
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

export interface TenantProfile {
  tenantId: string;
  displayName: string;
  entityType: TenantEntityType;
  addresses: { addressKind: string; addressLine1: string; addressLine2?: string | null; city: string; state: string; postalCode: string; country: string }[];
  contacts: { contactKind: string; name: string; email?: string | null; phone?: string | null }[];
  registrations: { registrationType: string; registrationTypeName: string; registrationNumber: string; registeringAuthority: string; registrationDate: string }[];
}

export type TenantProfileUpdate = Omit<TenantProfile, 'tenantId' | 'registrations'> & {
  registrations: Omit<TenantProfile['registrations'][number], 'registrationTypeName'>[];
};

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

  listMyTenants() {
    return this.http.get<TenantMembership[]>(`${this.config.config()?.apiBaseUrl}/api/v1/me/tenants`);
  }

  acceptInvitations() {
    return this.http.post<{ acceptedTenantIds: string[] }>(`${this.config.config()?.apiBaseUrl}/api/v1/me/invitations/accept`, {});
  }

  getProfile(tenantId: string) {
    return this.http.get<TenantProfile>(`${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenantId}/profile`);
  }

  saveProfile(tenantId: string, profile: TenantProfileUpdate) {
    return this.http.put<void>(`${this.config.config()?.apiBaseUrl}/api/v1/accounting/tenants/${tenantId}/profile`, profile);
  }
}
