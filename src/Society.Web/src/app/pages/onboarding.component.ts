import { Component, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { TenantApiService } from '../core/tenant-api.service';

@Component({
  selector: 'app-onboarding',
  imports: [RouterLink],
  template: `
    <main class="onboarding">
      <small>ORGANISATION ACCESS</small>
      <h1>Accept your invitation</h1>
      <p>Sign in with the verified email address that your administrator invited. Your administrator must arrange a sign-in account first.</p>
      @if (!ready()) { <p>Checking sign-in…</p> }
      @else if (!auth.authenticated()) {
        <button type="button" (click)="signIn()" [disabled]="busy()">Sign in to continue</button>
      } @else if (!done()) {
        <p>Signed in as {{ auth.username() }}.</p>
        <button type="button" (click)="accept()" [disabled]="busy()">{{ busy() ? 'Checking…' : 'Accept pending invitations' }}</button>
        <button type="button" class="secondary" (click)="auth.logout()">Switch account</button>
      } @else {
        <p role="status">{{ count() ? 'Invitation accepted.' : 'No pending invitations match your verified email.' }}</p>
        <a routerLink="/tenant">Open organisation workspace</a>
      }
      @if (error()) { <p role="alert">{{ error() }}</p> }
    </main>
  `,
  styles: [`
    :host{display:block}.onboarding{max-width:560px;margin:12vh auto;padding:28px;color:#294638}.onboarding small{letter-spacing:.15em;font-weight:700;color:#648475}.onboarding h1{font:400 40px Georgia,serif}.onboarding p{line-height:1.7}.onboarding button,.onboarding a{display:inline-block;background:#286247;color:white;border:0;border-radius:6px;padding:12px 16px;margin:8px 8px 0 0;cursor:pointer;text-decoration:none}.onboarding .secondary{background:#edf3ef;color:#315b47}
  `],
})
export class OnboardingComponent implements OnInit {
  readonly ready = signal(false);
  readonly busy = signal(false);
  readonly done = signal(false);
  readonly count = signal(0);
  readonly error = signal('');
  constructor(readonly auth: AuthService, private readonly api: TenantApiService) {}
  async ngOnInit(): Promise<void> { await this.auth.initialize(); this.ready.set(true); }
  async signIn(): Promise<void> {
    this.busy.set(true); this.error.set('');
    try {
      if (this.auth.unavailable()) throw new Error('Sign-in unavailable');
      await this.auth.login('/onboarding');
    } catch { this.error.set('Sign-in is unavailable. Check the local services and retry.'); }
    finally { this.busy.set(false); }
  }
  accept(): void {
    this.busy.set(true); this.error.set('');
    this.api.acceptInvitations().subscribe({
      next: result => {
        const response = result;
        this.count.set(response.acceptedTenantIds?.length ?? 0);
        this.done.set(true); this.busy.set(false);
      },
      error: () => { this.busy.set(false); this.error.set('Acceptance failed. Your sign-in email must be verified.'); },
    });
  }
}
