import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { FacilityContextService } from '../services/facility-context.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const facilityContext = inject(FacilityContextService);
  const facilityId = facilityContext.getActiveFacilityId();

  const headers: Record<string, string> = {};
  if (auth.isAuthenticated()) {
    headers['Authorization'] = `Bearer ${auth.getToken()}`;
  }
  if (facilityId) {
    headers['X-Facility-Id'] = String(facilityId);
  }

  const outgoing =
    Object.keys(headers).length === 0 ? req : req.clone({ setHeaders: headers });

  return next(outgoing).pipe(
    catchError((err: unknown) => {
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
