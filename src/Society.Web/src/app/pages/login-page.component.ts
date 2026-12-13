import { Component, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'app-login-page',
  imports: [MatButtonModule, RouterLink],
  templateUrl: './login-page.component.html',
  styleUrl: './login-page.component.scss',
})
export class LoginPageComponent {
  readonly signingIn = signal(false);
  readonly message = signal('');
  private readonly returnUrl: string;

  constructor(private readonly auth: AuthService, route: ActivatedRoute) {
    this.returnUrl = route.snapshot.queryParamMap.get('returnUrl') ?? '/workspace';
  }

  async signIn(): Promise<void> {
    this.message.set('');
    this.signingIn.set(true);
    try {
      if (this.auth.unavailable()) await this.auth.initialize();
      if (this.auth.unavailable()) {
        this.message.set('We could not reach the sign-in service. Check that local services are running, then retry.');
        return;
      }
      await this.auth.login(this.returnUrl);
    } catch {
      this.message.set('Sign-in could not be started. Please try again.');
    } finally {
      this.signingIn.set(false);
    }
  }
}
