import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { RuntimeConfigService } from './runtime-config.service';

export type TenantEntityType = 'trust' | 'society';

export interface TenantSummary {
  tenantId: string;
  name: string;
  entityType: TenantEntityType;
  status: 'pending' | 'active' | 'disabled';
  createdAt: string;
}

export interface CreateTenantRequest {
  name: string;
  entityType: TenantEntityType;
  initialAdminEmail: string;
}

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
}
