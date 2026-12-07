import { HttpErrorResponse } from '@angular/common/http';
import { ErrorHandler, Injectable, inject } from '@angular/core';
import { FeedbackService } from '../shared/ui/feedback.service';
import { apiErrorMessage } from './utils/api-error';

/** Failed requests that tried to change something (POST, PUT, DELETE); filled by the interceptor. */
const failedChanges = new WeakSet<object>();

export function noteFailedChange(err: HttpErrorResponse): void {
  failedChanges.add(err);
}

const RELOADED_KEY = 'hms.reloadedAt';

/**
 * Last stop for errors no page handled. A save that failed is shown to the user instead of vanishing
 * in the console, and a page whose files were replaced by a newer version is reloaded once.
 */
@Injectable()
export class AppErrorHandler extends ErrorHandler {
  private readonly feedback = inject(FeedbackService);

  override handleError(error: unknown): void {
    super.handleError(error);
    const err = (error as { rejection?: unknown })?.rejection ?? error;

    if (err instanceof HttpErrorResponse) {
      // Signing in again is handled by the interceptor; background reads stay quiet unless the server is down.
      if (err.status !== 401 && (failedChanges.has(err) || err.status === 0 || err.status >= 500)) {
        this.feedback.error(apiErrorMessage(err));
      }
      return;
    }

    if (err instanceof Error && /dynamically imported module|Importing a module script failed/i.test(err.message)) {
      const last = Number(sessionStorage.getItem(RELOADED_KEY) ?? 0);
      if (Date.now() - last > 30_000) {
        sessionStorage.setItem(RELOADED_KEY, String(Date.now()));
        location.reload();
      }
    }
  }
}
