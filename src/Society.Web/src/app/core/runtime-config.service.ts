import { Injectable, signal } from '@angular/core';

export interface RuntimeConfig {
  apiBaseUrl: string;
  keycloak: {
    url: string;
    realm: string;
    clientId: string;
  };
}

@Injectable({ providedIn: 'root' })
export class RuntimeConfigService {
  readonly config = signal<RuntimeConfig | null>(null);
  readonly error = signal<string | null>(null);

  async load(): Promise<void> {
    try {
      const response = await fetch('/app-config.json', { cache: 'no-store' });
      if (!response.ok) {
        throw new Error(`Could not load application configuration (${response.status}).`);
      }

      const value = (await response.json()) as RuntimeConfig;
      if (!value.apiBaseUrl || !value.keycloak?.url || !value.keycloak.realm || !value.keycloak.clientId) {
        throw new Error('Application configuration is incomplete.');
      }

      this.config.set(value);
    } catch {
      this.error.set('The application configuration could not be loaded. Refresh the page or contact support.');
    }
  }
}
