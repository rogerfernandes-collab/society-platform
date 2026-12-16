import { OnboardingLinkComponent } from './onboarding-link.component';
import { Component, OnDestroy, OnInit, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { forkJoin, Observable } from 'rxjs';
import { TenantApiService, TenantInvitation, TenantUser } from '../core/tenant-api.service';

@Component({
  selector: 'app-tenant-user-admin',
  imports: [OnboardingLinkComponent, FormsModule, RouterLink],
  template: `
    <section class="page">
      <a class="back" [routerLink]="['/tenant', tenantId, 'profile']">← Organisation profile</a>
      <div class="eyebrow">TENANT ADMINISTRATION</div>
      <h1>Users and invitations</h1>
      <p>Manage who can access this organisation. Read-only and Write are accounting permissions. Tenant Admin is an additional permission for profile and user management.</p>

      <section class="panel invite-panel">
        <div><h2>Create an invitation</h2><p>Regular accounts are provisioned automatically. Share the initial login details securely after provisioning. Tenant Admin accounts must be created manually in Keycloak first.</p></div>
        @if (notice()) { <div class="notice" role="status">{{ notice() }}</div> }
        @if (actionError()) { <div class="error" role="alert">{{ actionError() }}</div> }
        <app-onboarding-link></app-onboarding-link>
        @if (handoff(); as h) {
          <div class="notice" role="status">
            @if (h.status === 'ready-new') {
              <strong>Initial login details</strong>
              <p>Copy and share privately. The user must change the password on first login.</p>
              <a [href]="onboardingUrl" target="_blank" rel="noopener noreferrer">Open onboarding page</a>
              <button type="button" class="secondary" (click)="copyUrl()">Copy sign-in link only</button>
              <textarea #details readonly rows="4" [value]="handoffText(h)" (focus)="details.select()"></textarea>
              <button type="button" class="secondary" (click)="copyDetails(details)">Copy login details</button>
            } @else if (h.status === 'ready-existing') {
              <p>This email already has a Keycloak account. Ask the user to sign in with their existing password.</p>
            } @else if (h.status === 'failed') {
              <p>Provisioning failed. Revoke this invitation and check the Keycloak account before retrying.</p>
            } @else { <p>Provisioning login for {{ h.email }}. Keep this page open to receive the handoff.</p> }
            <button type="button" class="secondary" (click)="dismissHandoff()">Dismiss</button>
          </div>
        }
        <form class="invite-form" (ngSubmit)="invite()">
          @if (!isTenantAdmin) {
            <label>First name<input name="firstName" [(ngModel)]="firstName" required maxlength="100"></label>
            <label>Last name<input name="lastName" [(ngModel)]="lastName" required maxlength="100"></label>
          }
          <label>Email address<input name="inviteEmail" type="email" [(ngModel)]="email" required maxlength="254" autocomplete="email"></label>
          <label>Accounting access<select name="inviteAccess" [(ngModel)]="accessLevel"><option value="read-only">Read-only</option><option value="write">Write</option></select></label>
          <label class="check"><input name="inviteAdmin" type="checkbox" [(ngModel)]="isTenantAdmin"> Grant Tenant Admin permission</label>
          <button type="submit" [disabled]="busy()">{{ busy() ? 'Saving…' : 'Create invitation' }}</button>
        </form>
      </section>

      <section class="section">
        <div class="section-title"><div><div class="eyebrow">ACCESS CONTROL</div><h2>Organisation users</h2></div><button class="secondary" type="button" (click)="load()" [disabled]="loading()">Refresh</button></div>
        @if (loading()) { <p>Loading users…</p> }
        @if (loadError()) { <div class="error" role="alert">User access could not be loaded. Confirm your Tenant Admin permission and retry.</div> }
        @if (!loading() && !loadError() && users().length === 0) { <div class="empty">No users have accepted an invitation yet.</div> }
        @for (member of users(); track member.identitySubject) {
          <article class="member-card">
            <div class="member-top"><div><strong>{{ member.email || 'User account' }}</strong><small>Identity: {{ member.identitySubject }}</small></div><span class="badge" [class.disabled]="member.status === 'disabled'">{{ member.status }}</span></div>
            <div class="member-controls">
              <label>Accounting access<select [name]="'access-' + member.identitySubject" [(ngModel)]="member.accessLevel" [disabled]="member.status !== 'active'"><option value="read-only">Read-only</option><option value="write">Write</option></select></label>
              <label class="check"><input [name]="'admin-' + member.identitySubject" type="checkbox" [(ngModel)]="member.isTenantAdmin" [disabled]="member.status !== 'active'"> Tenant Admin</label>
              @if (member.status === 'active') {
                <button type="button" class="secondary" (click)="saveMember(member)" [disabled]="busy()">Save access</button>
                <button type="button" class="danger" (click)="deactivate(member)" [disabled]="busy()">Deactivate</button>
              } @else {
                <button type="button" class="secondary" (click)="reactivate(member)" [disabled]="busy()">Reactivate</button>
              }
            </div>
          </article>
        }
      </section>

      <section class="section">
        <div class="section-title"><div><div class="eyebrow">MANUAL ONBOARDING</div><h2>Invitations</h2></div></div>
        @if (invitations().length === 0 && !loading()) { <div class="empty">No invitations found.</div> }
        @for (invitation of invitations(); track invitation.invitationId) {
          <article class="invite-row">
            <div><strong>{{ invitation.email }}</strong><small>{{ invitation.identityProvisioningStatus || 'manual' }} · {{ invitation.accessLevel }}{{ invitation.isTenantAdmin ? ' · Tenant Admin' : '' }} · {{ invitation.status }}</small></div>
            @if (invitation.status === 'pending') { <button type="button" class="danger" (click)="revoke(invitation)" [disabled]="busy()">Revoke</button> }
          </article>
        }
      </section>
    </section>
  `,
  styles: [`
    :host{display:block}.page{width:min(100% - 40px,900px);margin:auto;padding:36px 0 60px}.back{display:inline-block;margin-bottom:26px;color:#32614f;font-size:12px;text-decoration:none}.eyebrow{color:#648475;font-size:9px;font-weight:800;letter-spacing:.16em}h1{margin:11px 0;color:#203b30;font-family:Georgia,serif;font-size:clamp(32px,4vw,45px);font-weight:400}h2{margin:5px 0;color:#294638;font-family:Georgia,serif;font-size:23px;font-weight:400}p{color:#6f7e75;font-size:12px;line-height:1.7}.panel,.member-card,.invite-row{border:1px solid #e5e9df;border-radius:10px;background:white}.panel{display:grid;gap:14px;margin-top:26px;padding:20px}.panel p{margin:6px 0 0}.invite-form{display:grid;grid-template-columns:2fr 1fr;align-items:end;gap:13px}.invite-form label,.member-controls>label{display:grid;gap:7px;color:#4b5e52;font-size:11px;font-weight:650}.invite-form input:not([type=checkbox]),select{box-sizing:border-box;min-height:39px;padding:9px 10px;border:1px solid #dce4dd;border-radius:6px;background:#fff;color:#24392e;font:inherit;font-weight:400}.check{display:flex!important;align-items:center;gap:8px!important;min-height:39px}.check input{width:16px;height:16px;accent-color:#286247}.invite-form button,.secondary,.danger{min-height:38px;padding:9px 14px;border:0;border-radius:6px;font-size:11px;font-weight:650;cursor:pointer}.invite-form button{justify-self:start;background:#286247;color:white}.secondary{background:#edf3ef;color:#315b47}.danger{background:#fff0ed;color:#914738}.section{display:grid;gap:10px;margin-top:34px}.section-title{display:flex;justify-content:space-between;align-items:center;margin-bottom:4px}.member-card{padding:15px}.member-top{display:flex;align-items:center;justify-content:space-between;gap:14px}.member-top>div,.invite-row>div{display:grid;gap:5px;min-width:0}.member-top strong,.invite-row strong{color:#294638;font-size:13px;overflow-wrap:anywhere}.member-top small,.invite-row small{color:#809087;font-size:10px;overflow-wrap:anywhere}.badge{padding:5px 8px;border-radius:999px;background:#eaf4ec;color:#3c684d;font-size:9px;text-transform:capitalize}.badge.disabled{background:#f0f0ee;color:#778078}.member-controls{display:flex;flex-wrap:wrap;align-items:end;gap:10px;margin-top:15px}.member-controls>label:first-child{min-width:135px}.member-controls select{min-width:130px}.empty{padding:18px;border:1px dashed #d8e1d9;border-radius:8px;color:#718177;background:#fbfcf8;font-size:12px}.invite-row{display:flex;justify-content:space-between;align-items:center;gap:12px;padding:13px 15px}.notice{padding:10px 12px;border:1px solid #d2e4d5;border-radius:7px;background:#f3faf3;color:#315c41;font-size:11px}.error{padding:11px 13px;border:1px solid #f0d3ce;border-radius:7px;background:#fff7f5;color:#8f4135;font-size:11px}@media(max-width:650px){.invite-form{grid-template-columns:1fr}.invite-form button{width:100%}.member-controls{align-items:stretch}.member-controls>*{flex:1}}
  `],
})
export class TenantUserAdminComponent implements OnInit, OnDestroy {
  readonly users = signal<TenantUser[]>([]);
  readonly invitations = signal<TenantInvitation[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly busy = signal(false);
  readonly notice = signal('');
  readonly actionError = signal('');
  readonly tenantId: string;
  email = ''; firstName = ''; lastName = '';
  readonly handoff = signal<{ id: string; email: string; password: string; status: string } | null>(null);
  private handoffTimer?: ReturnType<typeof setInterval>;
  accessLevel: 'read-only' | 'write' = 'write';
  isTenantAdmin = false;

  constructor(route: ActivatedRoute, private readonly api: TenantApiService) {
    this.tenantId = route.snapshot.paramMap.get('tenantId') ?? '';
  }

  ngOnInit(): void { this.load(); }
  ngOnDestroy(): void { this.dismissHandoff(); }

  load(): void {
    this.loading.set(true); this.loadError.set(false);
    forkJoin({ users: this.api.listTenantUsers(this.tenantId), invitations: this.api.listTenantInvitations(this.tenantId) }).subscribe({
      next: (result) => { this.users.set(result.users); this.invitations.set(result.invitations); this.loading.set(false); },
      error: () => { this.loadError.set(true); this.loading.set(false); },
    });
  }

  invite(): void {
    if (this.handoff()) { this.actionError.set('Finish or dismiss the current login handoff first.'); return; }
    this.busy.set(true); this.actionError.set(''); this.notice.set('');
    const email = this.email.trim();
    const bytes = crypto.getRandomValues(new Uint8Array(24));
    const password = 'Aa1!' + Array.from(bytes, b => b.toString(16).padStart(2, '0')).join('');
    this.api.createTenantInvitation(this.tenantId, {
      email, accessLevel: this.accessLevel, isTenantAdmin: this.isTenantAdmin,
      firstName: this.isTenantAdmin ? undefined : this.firstName,
      lastName: this.isTenantAdmin ? undefined : this.lastName,
      initialPassword: this.isTenantAdmin ? undefined : password,
    }).subscribe({
      next: invitation => {
        this.busy.set(false); this.email = ''; this.firstName = ''; this.lastName = '';
        this.notice.set(this.isTenantAdmin ? 'Manual administrator invitation saved.' : 'Invitation queued.');
        if (!this.isTenantAdmin) {
          this.handoff.set({ id: invitation.invitationId, email, password, status: 'pending' });
          this.handoffTimer = setInterval(() => this.refreshHandoff(), 3000);
        }
        this.load();
      },
      error: (error: { status?: number }) => { this.busy.set(false); this.actionError.set(error.status === 409 ? 'An active user or pending invitation already uses this email.' : 'Invitation could not be saved. Check the details and try again.'); },
    });
  }

  private refreshHandoff(): void {
    const handoff = this.handoff();
    if (!handoff) return;
    this.api.listTenantInvitations(this.tenantId).subscribe({
      next: items => {
        const invitation = items.find(i => i.invitationId === handoff.id);
        const status = invitation?.identityProvisioningStatus;
        if (status && status !== 'pending' && this.handoff()?.id === handoff.id) {
          this.handoff.set({ ...handoff, status, password: status === 'ready-new' ? handoff.password : '' });
          if (this.handoffTimer) clearInterval(this.handoffTimer);
          this.invitations.set(items);
        }
      },
      error: () => {},
    });
  }
  handoffText(h: { email: string; password: string }): string {
    return `Username: ${h.email}\nTemporary password: ${h.password}\n\nSign in:\n${this.onboardingUrl}`;
  }
  readonly onboardingUrl = new URL('/onboarding', window.location.origin).href;
  async copyUrl(): Promise<void> {
    try { await navigator.clipboard.writeText(this.onboardingUrl); this.notice.set('Sign-in link copied.'); }
    catch { this.notice.set('Open the onboarding page to copy its address.'); }
  }
  async copyDetails(input: HTMLTextAreaElement): Promise<void> {
    try { await navigator.clipboard.writeText(input.value); this.notice.set('Login details copied. Share through a secure channel.'); this.dismissHandoff(); }
    catch { input.focus(); input.select(); this.notice.set('Copy the selected details securely, then dismiss.'); }
  }
  dismissHandoff(): void {
    if (this.handoffTimer) clearInterval(this.handoffTimer);
    this.handoff.set(null);
  }
  saveMember(member: TenantUser): void {
    this.runAction(this.api.updateTenantUser(this.tenantId, member), 'User access updated.');
  }

  deactivate(member: TenantUser): void {
    if (!window.confirm(`Deactivate ${member.email || 'this user'} from this organisation?`)) return;
    this.runAction(this.api.changeTenantUserStatus(this.tenantId, member, 'deactivate'), 'User access deactivated.');
  }

  reactivate(member: TenantUser): void {
    this.runAction(this.api.changeTenantUserStatus(this.tenantId, member, 'reactivate'), 'User access reactivated.');
  }

  revoke(invitation: TenantInvitation): void {
    if (!window.confirm(`Revoke the pending invitation for ${invitation.email}?`)) return;
    this.runAction(this.api.revokeTenantInvitation(this.tenantId, invitation.invitationId), 'Invitation revoked.');
  }

  private runAction(request: Observable<void>, success: string): void {
    this.busy.set(true); this.actionError.set(''); this.notice.set('');
    request.subscribe({
      next: () => { this.busy.set(false); this.notice.set(success); this.load(); },
      error: (error: { status?: number; error?: { message?: string } }) => {
        this.busy.set(false);
        this.actionError.set(error.error?.message ?? (error.status === 403 ? 'Your Tenant Admin permission is required for this action.' : 'The change could not be saved. Refresh the user list and try again.'));
        this.load();
      },
    });
  }
}
