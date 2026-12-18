import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { catchError, throwError } from 'rxjs';
import { ApiHttpError } from './problem-details';

export const problemDetailsInterceptor: HttpInterceptorFn = (request, next) =>
  next(request).pipe(catchError((error: unknown) =>
    throwError(() => error instanceof HttpErrorResponse ? new ApiHttpError(error) : error)));
