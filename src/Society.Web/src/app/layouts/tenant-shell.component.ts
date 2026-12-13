import { Component } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'app-tenant-shell',
  imports: [MatButtonModule, RouterLink, RouterOutlet],
  templateUrl: './tenant-shell.component.html',
  styleUrl: './tenant-shell.component.scss',
})
export class TenantShellComponent {
  constructor(readonly auth: AuthService) {}
  signOut(): void { void this.auth.logout(); }
}
