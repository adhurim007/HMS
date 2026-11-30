import { HttpErrorResponse } from '@angular/common/http';

/**
 * Turns an API error (ApiResponse.Fail payload, validation errors, network error) into one readable line.
 */
export function apiErrorMessage(err: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) {
      return 'The server cannot be reached. Check your connection.';
    }
    const body = err.error as { message?: string; errors?: Record<string, string[]> } | null;
    if (body?.errors && typeof body.errors === 'object') {
      const first = Object.values(body.errors).flat().find((m) => typeof m === 'string');
      if (first) {
        return first;
      }
    }
    if (body?.message) {
      return body.message;
    }
    if (err.status === 403) {
      return 'You do not have permission for this action.';
    }
    if (err.status === 429) {
      return 'Too many attempts. Please wait a minute and try again.';
    }
  }
  if (err instanceof Error && err.message) {
    return err.message;
  }
  return fallback;
}
