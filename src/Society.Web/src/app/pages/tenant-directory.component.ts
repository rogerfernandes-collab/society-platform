import { OnboardingLinkComponent } from './onboarding-link.component';
import { Component, OnDestroy, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TenantApiService, TenantSummary } from '../core/tenant-api.service';

@Component({
  selector: 'app-tenant-directory',
  imports: [OnboardingLinkComponent, FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, RouterLink],
  templateUrl: './tenant-directory.component.html',
  styleUrl: './tenant-directory.component.scss',
})
export class TenantDirectoryComponent implements OnInit, OnDestroy {
  readonly tenants = signal<TenantSummary[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly actionError = signal(false);
  readonly actionPending = signal<string | null>(null);
  private refreshTimer?: ReturnType<typeof setInterval>;
  search = '';
  statusFilter = 'all';

  constructor(private readonly tenantApi: TenantApiService) {}

  ngOnInit(): void {
    this.refreshTimer = setInterval(() => {
      if (!this.loading() && !this.actionPending() && this.tenants().some(t => t.provisioningState === 'pending' && t.status !== 'disabled')) {
        this.tenantApi.listTenants().subscribe({ next: tenants => this.tenants.set(tenants), error: () => {} });
      }
    }, 5000);
    this.tenantApi.listTenants().subscribe({
      next: (tenants) => { this.tenants.set(tenants); this.loading.set(false); },
      error: () => { this.loadError.set(true); this.loading.set(false); },
    });
  }

  ngOnDestroy(): void { if (this.refreshTimer) clearInterval(this.refreshTimer); }

  changeLifecycle(tenant: TenantSummary, action: 'disable' | 'reactivate' | 'retry-provisioning'): void {
    this.actionError.set(false);
    this.actionPending.set(tenant.tenantId);
    this.tenantApi.changeTenantLifecycle(tenant.tenantId, action).subscribe({
      next: () => { this.actionPending.set(null); this.retry(); },
      error: () => { this.actionPending.set(null); this.actionError.set(true); this.retry(); },
    });
  }

  get filteredTenants(): TenantSummary[] {
    const query = this.search.trim().toLowerCase();
    return this.tenants().filter((tenant) => {
      const matchesQuery = !query || tenant.name.toLowerCase().includes(query);
      const matchesStatus = this.statusFilter === 'all' || tenant.status === this.statusFilter;
      return matchesQuery && matchesStatus;
    });
  }

  retry(): void {
    this.loading.set(true);
    this.loadError.set(false);
    this.ngOnInit();
  }
}
