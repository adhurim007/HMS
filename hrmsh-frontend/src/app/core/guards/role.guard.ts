import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateFn, Router } from '@angular/router';
import { map } from 'rxjs/operators';
import { FeedbackService } from '../../shared/ui/feedback.service';
import { tr } from '../i18n/i18n.service';
import { AuthService } from '../services/auth.service';
import { PermissionsService, moduleOfPath } from '../services/permissions.service';

/** Full path of a route, e.g. "pharmacy/stock" or "patients/:id/card". */
function fullPath(route: ActivatedRouteSnapshot): string {
  return route.pathFromRoot.map((r) => r.routeConfig?.path ?? '').filter((p) => p).join('/');
}

function refuse(router: Router, feedback: FeedbackService, route: ActivatedRouteSnapshot) {
  feedback.warning(tr('role.denied'));
  return router.createUrlTree(['/dashboard'], { queryParams: { denied: route.routeConfig?.path ?? '' } });
}

/**
 * Blocks a route unless the user has one of `route.data.roles`.
 * Mirrors the backend [Authorize(Roles = ...)] so users never land on a page that only returns 403.
 * The administrator's permission matrix comes first: a module opened to one of the user's roles lets them in,
 * one closed to all of them keeps them out.
 */
export const roleGuard: CanActivateFn = (route) => {
  const roles = (route.data?.['roles'] as string[] | undefined) ?? [];
  const auth = inject(AuthService);
  const router = inject(Router);
  const path = fullPath(route);
  const module = moduleOfPath(path);
  const feedback = inject(FeedbackService);
  const denied = () => refuse(router, feedback, route);
  const byRole = roles.length === 0 || roles.some((r) => auth.hasRole(r)) || auth.hasRole('SuperAdmin');

  if (!module || auth.hasRole('SuperAdmin')) return byRole ? true : denied();
  return inject(PermissionsService)
    .mine()
    .pipe(map((p) => (p.grantedViews.includes(module) ? true : p.deniedViews.includes(module) ? denied() : byRole ? true : denied())));
};

/** On the main layout: pages without their own role list still follow modules the matrix closed. */
export const permissionChildGuard: CanActivateFn = (route) => {
  if (route.routeConfig?.canActivate?.includes(roleGuard)) return true;
  const module = moduleOfPath(fullPath(route));
  const auth = inject(AuthService);
  if (!module || auth.hasRole('SuperAdmin')) return true;
  const router = inject(Router);
  const feedback = inject(FeedbackService);
  return inject(PermissionsService)
    .mine()
    .pipe(map((p) => (p.deniedViews.includes(module) && !p.grantedViews.includes(module) ? refuse(router, feedback, route) : true)));
};
