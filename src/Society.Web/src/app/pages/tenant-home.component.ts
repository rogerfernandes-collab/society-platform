import { Component, OnInit, signal } from '@angular/core';
import { TitleCasePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { TenantApiService, TenantMembership } from '../core/tenant-api.service';

@Component({
  selector: 'app-tenant-home',
  imports: [RouterLink, MatButtonModule, TitleCasePipe],
  template: `
    <section class="tenant-content">
      <div class="eyebrow">YOUR ORGANISATIONS</div>
      <h1>Select an organisation</h1>
      <p>Only organisations where your account has active access are listed here.</p>
      @if (loading()) { <p>Loading your organisations…</p> }
      @if (error()) { <div class="status-card"><strong>Organisations could not be loaded.</strong><span>Check your connection and retry.</span><button mat-button type="button" (click)="load()">Retry</button></div> }
      @if (!loading() && !error() && memberships().length === 0) {
        <div class="status-card"><strong>No active organisation access found.</strong><span>If you were invited, accept the invitation using the verified email on your account.</span></div>
      }
      @if (!loading() && !error()) {
        <button mat-button type="button" (click)="acceptInvitations()" [disabled]="accepting()">{{ accepting() ? 'Checking invitations…' : 'Check for invitations' }}</button>
      }
      @if (acceptError()) { <p role="alert">Invitation acceptance failed. Verify your email in your sign-in account and try again.</p> }
      <div class="organisation-list">
        @for (membership of memberships(); track membership.tenantId) {
          <a class="organisation-card" [routerLink]="['/tenant', membership.tenantId, 'profile']">
            <span class="org-mark">{{ membership.entityType === 'trust' ? 'T' : 'S' }}</span>
            <span class="org-details"><strong>{{ membership.name }}</strong><small>{{ membership.entityType | titlecase }} · {{ membership.accessLevel }}{{ membership.isTenantAdmin ? ' · Tenant Admin' : '' }}</small></span>
            <span aria-hidden="true">→</span>
          </a>
        }
      </div>
    </section>
  `,
  styles: [`
    :host{display:block}.tenant-content{width:min(100% - 40px,760px);margin:auto;padding:55px 0}.eyebrow{color:#648475;font-size:9px;font-weight:800;letter-spacing:.16em}.tenant-content h1{margin:13px 0 12px;color:#203b30;font-family:Georgia,serif;font-size:clamp(34px,5vw,48px);font-weight:400}.tenant-content>p{color:#6f7e75;font-size:13px;line-height:1.7}.status-card{display:grid;gap:8px;margin:24px 0;padding:18px;border:1px solid #e5e9df;border-radius:9px;background:#fbfcf8;color:#58695d}.status-card span{font-size:12px;line-height:1.6}.status-card button{justify-self:start}.organisation-list{display:grid;gap:10px;margin-top:26px}.organisation-card{display:flex;align-items:center;gap:15px;padding:17px;border:1px solid #e5e9df;border-radius:10px;background:white;color:#294638;text-decoration:none}.organisation-card:hover{border-color:#8cb29e}.org-mark{display:grid;place-items:center;width:38px;height:38px;border-radius:11px;background:#e3efe7;color:#32614f;font-family:Georgia,serif;font-size:20px}.org-details{display:grid;flex:1;gap:5px}.org-details strong{font-size:14px}.org-details small{color:#718177;font-size:11px;text-transform:capitalize}
  `],
})
export class TenantHomeComponent implements OnInit {
  readonly memberships = signal<TenantMembership[]>([]);
  readonly loading = signal(true);
  readonly error = signal(false);
  readonly accepting = signal(false);
  readonly acceptError = signal(false);

  constructor(private readonly api: TenantApiService) {}
  ngOnInit(): void { this.load(); }
  load(): void {
    this.loading.set(true); this.error.set(false);
    this.api.listMyTenants().subscribe({
      next: (items) => { this.memberships.set(items); this.loading.set(false); },
      error: () => { this.error.set(true); this.loading.set(false); },
    });
  }
  acceptInvitations(): void {
    this.accepting.set(true); this.acceptError.set(false);
    this.api.acceptInvitations().subscribe({
      next: () => { this.accepting.set(false); this.load(); },
      error: () => { this.accepting.set(false); this.acceptError.set(true); },
    });
  }
}
