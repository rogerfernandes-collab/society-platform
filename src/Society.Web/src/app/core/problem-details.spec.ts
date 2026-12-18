import { HttpErrorResponse } from '@angular/common/http';
import { ApiHttpError, parseProblemDetails, uiErrorMessage } from './problem-details';

describe('ProblemDetails', () => {
  it('extracts validation errors from an RFC 7807 response', () => {
    const error = new ApiHttpError(new HttpErrorResponse({
      status: 400, error: { title: 'Bad Request', errors: { name: ['Name is required.'], date: ['Enter a valid date.'] } },
    }));
    expect(uiErrorMessage(error, 'Fallback')).toBe('Name is required. Enter a valid date.');
  });

  it('gives actionable conflict guidance with the server detail', () => {
    const error = new ApiHttpError(new HttpErrorResponse({ status: 409, error: { detail: 'Settings changed.' } }));
    expect(uiErrorMessage(error, 'Fallback')).toBe('Settings changed. Reload the latest details and review before retrying.');
  });

  it('handles malformed and legacy responses safely', () => {
    expect(parseProblemDetails('invalid JSON').errors).toEqual({});
    expect(parseProblemDetails('{"message":"Already exists."}').detail).toBe('Already exists.');
    expect(parseProblemDetails({ errors: { field: [null, 123, 'Required'] } }).errors).toEqual({ field: ['Required'] });
    expect(uiErrorMessage(new Error('unexpected'), 'Retry later.')).toBe('Retry later.');
  });

  it('guides users when the server is unreachable', () => {
    const error = new ApiHttpError(new HttpErrorResponse({ status: 0 }));
    expect(uiErrorMessage(error, 'Fallback')).toContain('connection');
  });
});
