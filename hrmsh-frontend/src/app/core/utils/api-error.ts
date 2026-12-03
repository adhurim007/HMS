import { HttpErrorResponse } from '@angular/common/http';
import { tr } from '../i18n/i18n.service';

/**
 * Turns an API error (ApiResponse.Fail payload, validation errors, network error) into one readable line.
 * Messages from the API already come in the user's language (Accept-Language); the fallbacks here are translated too.
 */
export function apiErrorMessage(err: unknown, fallback?: string): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) {
      return tr('errors.offline');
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
      return tr('errors.forbidden');
    }
    if (err.status === 429) {
      return tr('errors.tooManyRequests');
    }
  }
  if (err instanceof Error && err.message) {
    return err.message;
  }
  return fallback ?? tr('errors.generic');
}
