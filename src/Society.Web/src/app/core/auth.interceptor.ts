import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { AuthService } from './auth.service';
import { RuntimeConfigService } from './runtime-config.service';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const token = inject(AuthService).accessToken;
  const apiBaseUrl = inject(RuntimeConfigService).config()?.apiBaseUrl;

  // Never forward an access token to a different host or an unconfigured URL.
  if (!token || !apiBaseUrl || !isApiRequest(request.url, apiBaseUrl)) {
    return next(request);
  }

  return next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};

function isApiRequest(requestUrl: string, apiBaseUrl: string): boolean {
  try {
    const api = new URL(apiBaseUrl, window.location.origin);
    const request = new URL(requestUrl, window.location.origin);
    const basePath = api.pathname.replace(/\/$/, '');
    return request.origin === api.origin && (basePath === '' || request.pathname === basePath || request.pathname.startsWith(`${basePath}/`));
  } catch {
    return false;
  }
}
