import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

/**
 * Blocks a route unless the user has one of `route.data.roles`.
 * Mirrors the backend [Authorize(Roles = ...)] so users never land on a page that only returns 403.
 */
export const roleGuard: CanActivateFn = (route) => {
  const roles = (route.data?.['roles'] as string[] | undefined) ?? [];
  if (roles.length === 0) {
    return true;
  }

  const auth = inject(AuthService);
  if (roles.some((r) => auth.hasRole(r))) {
    return true;
  }

  return inject(Router).createUrlTree(['/dashboard'], { queryParams: { denied: route.routeConfig?.path ?? '' } });
};
