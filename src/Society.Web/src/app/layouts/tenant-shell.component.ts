import { Component, DestroyRef, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, distinctUntilChanged, filter, map, of, startWith, switchMap } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { AuthService } from '../core/auth.service';
import { TenantApiService } from '../core/tenant-api.service';

@Component({
  selector: 'app-tenant-shell',
  imports: [MatButtonModule, RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './tenant-shell.component.html',
  styleUrl: './tenant-shell.component.scss',
})
export class TenantShellComponent {
  readonly tenantId = signal<string | null>(null);
  readonly canManageUsers = signal(false);
  private readonly router = inject(Router);
  private readonly api = inject(TenantApiService);
  private readonly destroyRef = inject(DestroyRef);

  constructor(readonly auth: AuthService) {
    this.router.events.pipe(
      filter(event => event instanceof NavigationEnd),
      startWith(null),
      map(() => {
        let route = this.router.routerState.snapshot.root;
        while (route.firstChild) route = route.firstChild;
        return route.paramMap.get('tenantId');
      }),
      distinctUntilChanged(),
      switchMap(id => {
        this.tenantId.set(id);
        this.canManageUsers.set(false);
        return id ? this.api.getTenantAccess(id).pipe(catchError(() => of(null))) : of(null);
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(access => this.canManageUsers.set(access?.isTenantAdmin ?? false));
  }
  signOut(): void { void this.auth.logout(); }
}
