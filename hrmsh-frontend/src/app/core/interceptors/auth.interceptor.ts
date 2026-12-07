import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { FacilityContextService } from '../services/facility-context.service';
import { noteFailedChange } from '../app-error-handler';
import { storedLang } from '../i18n/i18n.service';
import { PORTAL_PATIENT_HEADER, actingPortalPatient, setActingPortalPatient } from '../../features/portal/portal.api';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const facilityContext = inject(FacilityContextService);
  const facilityId = facilityContext.getActiveFacilityId();

  // The API answers (dashboards, messages, PDFs) in the user's language.
  const headers: Record<string, string> = { 'Accept-Language': storedLang() };
  if (auth.isAuthenticated()) {
    headers['Authorization'] = `Bearer ${auth.getToken()}`;
  }
  if (facilityId) {
    headers['X-Facility-Id'] = String(facilityId);
  }
  // Patient portal: the family member being viewed (the API checks the link on every request).
  const actingPatient = req.url.includes('/portal/') ? actingPortalPatient() : null;
  if (actingPatient) {
    headers[PORTAL_PATIENT_HEADER] = actingPatient;
  }

  const outgoing =
    req.clone({ setHeaders: headers });

  return next(outgoing).pipe(
    catchError((err: unknown) => {
      if (err instanceof HttpErrorResponse && req.method !== 'GET') {
        noteFailedChange(err);
      }
      // The family link was ended: fall back to the account holder's own record.
      if (actingPatient && err instanceof HttpErrorResponse && err.status === 403) {
        setActingPortalPatient(null);
      }
      // Expired or revoked token: drop the session and send the user to login.
      if (
        err instanceof HttpErrorResponse &&
        err.status === 401 &&
        !req.url.includes('Auth/login')
      ) {
        auth.clearSession();
        router.navigate(['/auth/login'], {
          queryParams: { returnUrl: router.url },
        });
      }
      return throwError(() => err);
    }),
  );
};
