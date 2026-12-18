import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { routes } from './app.routes';
import { RuntimeConfigService } from './core/runtime-config.service';
import { authInterceptor } from './core/auth.interceptor';
import { problemDetailsInterceptor } from './core/problem-details.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideHttpClient(withInterceptors([problemDetailsInterceptor, authInterceptor])),
    provideAppInitializer(() => {
      const runtimeConfig = inject(RuntimeConfigService);
      return runtimeConfig.load();
    }),
  ]
};
