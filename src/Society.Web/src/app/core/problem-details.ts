import { HttpErrorResponse } from '@angular/common/http';

export interface ApiProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors: Readonly<Record<string, readonly string[]>>;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function text(value: unknown): string | undefined {
  return typeof value === 'string' && value.trim() ? value.trim() : undefined;
}

export function parseProblemDetails(body: unknown): ApiProblemDetails {
  let value: unknown = body;
  if (typeof value === 'string') {
    try { value = JSON.parse(value) as unknown; } catch { value = undefined; }
  }
  if (!isRecord(value)) return { errors: {} };
  const errors: Record<string, string[]> = {};
  if (isRecord(value['errors'])) {
    for (const [field, messages] of Object.entries(value['errors'])) {
      const items = Array.isArray(messages) ? messages : [messages];
      const valid = items.map(text).filter((item): item is string => item !== undefined);
      if (valid.length) errors[field] = valid;
    }
  }
  return {
    title: text(value['title']),
    detail: text(value['detail']) ?? text(value['message']),
    status: typeof value['status'] === 'number' ? value['status'] : undefined,
    errors,
  };
}

export class ApiHttpError extends Error {
  readonly status: number;
  readonly problem: ApiProblemDetails;

  constructor(response: HttpErrorResponse) {
    const body: unknown = response.error;
    const problem = parseProblemDetails(body);
    super(problem.detail ?? problem.title ?? 'The request failed.');
    this.status = response.status;
    this.problem = problem;
  }
}

export function uiErrorMessage(error: unknown, fallback: string): string {
  if (!(error instanceof ApiHttpError)) return fallback;
  if (error.status === 400) {
    const messages = Object.values(error.problem.errors).flat();
    return messages.length ? messages.join(' ') : error.problem.detail ?? 'Check the entered values and try again.';
  }
  if (error.status === 409) {
    return (error.problem.detail ? error.problem.detail + ' ' : 'The data has changed. ') +
      'Reload the latest details and review before retrying.';
  }
  if (error.status === 0) return 'Cannot reach the server. Check your connection and try again.';
  if (error.status === 403) return 'Your account does not have permission for this action.';
  return fallback;
}
