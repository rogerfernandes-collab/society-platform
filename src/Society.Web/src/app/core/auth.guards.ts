import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const signedInGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  await auth.initialize();
  return auth.authenticated() || router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

export const tenantWorkspaceGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  await auth.initialize();
  if (!auth.authenticated()) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  return auth.canManageTenants() ? router.createUrlTree(['/admin/tenants']) : true;
};

export const productAdminGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  await auth.initialize();
  if (!auth.authenticated()) return router.createUrlTree(['/login']);
  return auth.canManageTenants() || router.createUrlTree(['/access-denied']);
};

export const loginGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  await auth.initialize();
  if (!auth.authenticated()) return true;
  return router.createUrlTree([auth.canManageTenants() ? '/admin/tenants' : '/tenant']);
};

export const workspaceGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  await auth.initialize();
  if (!auth.authenticated()) return router.createUrlTree(['/login']);
  return router.createUrlTree([auth.canManageTenants() ? '/admin/tenants' : '/tenant']);
};
