import { Component, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TenantApiService, TenantSummary } from '../core/tenant-api.service';

@Component({
  selector: 'app-tenant-directory',
  imports: [DatePipe, FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, RouterLink],
  templateUrl: './tenant-directory.component.html',
  styleUrl: './tenant-directory.component.scss',
})
export class TenantDirectoryComponent implements OnInit {
  readonly tenants = signal<TenantSummary[]>([]);
  readonly loading = signal(true);
  readonly apiUnavailable = signal(false);
  search = '';
  statusFilter = 'all';

  constructor(private readonly tenantApi: TenantApiService) {}

  ngOnInit(): void {
    this.tenantApi.listTenants().subscribe({
      next: (tenants) => { this.tenants.set(tenants); this.loading.set(false); },
      error: () => { this.apiUnavailable.set(true); this.loading.set(false); },
    });
  }

  get filteredTenants(): TenantSummary[] {
    const query = this.search.trim().toLowerCase();
    return this.tenants().filter((tenant) => {
      const matchesQuery = !query || tenant.name.toLowerCase().includes(query) || tenant.tenantId.toLowerCase().includes(query);
      const matchesStatus = this.statusFilter === 'all' || tenant.status === this.statusFilter;
      return matchesQuery && matchesStatus;
    });
  }

  retry(): void {
    this.loading.set(true);
    this.apiUnavailable.set(false);
    this.ngOnInit();
  }
}
