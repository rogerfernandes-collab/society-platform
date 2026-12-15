import { Injectable, computed, signal } from '@angular/core';
import type { KeycloakInstance } from 'keycloak-js';
import { RuntimeConfigService } from './runtime-config.service';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private keycloak: KeycloakInstance | null = null;
  private initialization: Promise<void> | null = null;
  readonly initialized = signal(false);
  readonly authenticated = signal(false);
  readonly unavailable = signal(false);
  readonly username = signal('');
  readonly canManageTenants = signal(false);
  readonly initials = computed(() => {
    const name = this.username();
    return name ? name.slice(0, 2).toUpperCase() : 'U';
  });

  constructor(private readonly runtimeConfig: RuntimeConfigService) {}

  initialize(): Promise<void> {
    if (this.initialized() && !this.unavailable()) return Promise.resolve();
    if (this.unavailable()) {
      this.initialized.set(false);
      this.unavailable.set(false);
      this.initialization = null;
    }
    if (!this.initialization) this.initialization = this.initializeClient();
    return this.initialization;
  }

  private async initializeClient(): Promise<void> {
    const config = this.runtimeConfig.config();
    if (!config) {
      this.unavailable.set(true);
      this.initialized.set(true);
      return;
    }

    try {
      const { default: Keycloak } = await import('keycloak-js');
      const client = new Keycloak(config.keycloak);
      await client.init({
        onLoad: 'check-sso',
        pkceMethod: 'S256',
        checkLoginIframe: false,
        silentCheckSsoRedirectUri: `${window.location.origin}/silent-check-sso.html`,
      });
      this.keycloak = client;
      await this.updatePrincipal();
      client.onAuthSuccess = () => { void this.updatePrincipal(); };
      client.onAuthLogout = () => { void this.updatePrincipal(); };
      client.onTokenExpired = () => void client.updateToken(30).then(() => this.updatePrincipal()).catch(() => this.logout());
    } catch {
      this.unavailable.set(true);
    } finally {
      this.initialized.set(true);
    }
  }

  get accessToken(): string | undefined {
    return this.keycloak?.token;
  }

  async login(returnUrl = '/workspace'): Promise<void> {
    await this.initialize();
    if (!this.keycloak) return;
    const safePath = this.isSafeReturnPath(returnUrl) ? returnUrl : '/workspace';
    await this.keycloak.login({ redirectUri: `${window.location.origin}${safePath}` });
  }

  async logout(): Promise<void> {
    await this.initialize();
    if (!this.keycloak) return;
    await this.keycloak.logout({ redirectUri: `${window.location.origin}/login` });
  }

  private async updatePrincipal(): Promise<void> {
    const parsed = this.keycloak?.tokenParsed as
      | { preferred_username?: string; realm_access?: { roles?: string[] } }
      | undefined;
    const roles = parsed?.realm_access?.roles ?? [];
    const isAuthenticated = Boolean(this.keycloak?.authenticated);
    this.authenticated.set(isAuthenticated);
    this.username.set(parsed?.preferred_username ?? '');
    this.canManageTenants.set(roles.includes('product-admin'));

    const config = this.runtimeConfig.config();
    const token = this.keycloak?.token;
    if (!isAuthenticated || !config || !token) {
      this.canManageTenants.set(false);
      return;
    }

    try {
      const response = await fetch(`${config.apiBaseUrl}/api/v1/auth/me`, {
        headers: { Authorization: `Bearer ${token}` },
        cache: 'no-store',
      });
      if (response.ok) {
        const principal = (await response.json()) as { isProductAdmin?: boolean };
        this.canManageTenants.set(principal.isProductAdmin === true);
      }
    } catch {
      // Keep the token role as a navigation hint if the API is temporarily unreachable.
    }
  }

  private isSafeReturnPath(value: string): boolean {
    try {
      const target = new URL(value, window.location.origin);
      const allowedPath = ['/admin', '/tenant', '/workspace', '/onboarding'].some(
        (prefix) => target.pathname === prefix || target.pathname.startsWith(`${prefix}/`),
      );
      return target.origin === window.location.origin && allowedPath;
    } catch {
      return false;
    }
  }
}
