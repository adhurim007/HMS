import { Injectable, inject } from '@angular/core';
import { Observable, of } from 'rxjs';
import { catchError, map, shareReplay } from 'rxjs/operators';
import { ApiService } from './api.service';
import { AuthService } from './auth.service';

/** Modules the administrator opened to, or closed for, the current user in the permission matrix. */
export interface MyPermissions {
  grantedViews: string[];
  deniedViews: string[];
}

const EMPTY: MyPermissions = { grantedViews: [], deniedViews: [] };

/** First path segment(s) → module of the permission matrix. Pages not listed are never affected by it. */
const MODULE_OF_PATH: ReadonlyArray<[string, string]> = [
  ['admin/staff', 'staff'],
  ['admin/doctor-revenue-rules', 'staff'],
  ['admin/service-catalog', 'billing'],
  ['admin/services-config', 'billing'],
  ['admin/hospitals', ''],
  ['admin/permissions', ''],
  ['admin/', 'administration'],
  ['patients', 'patients'],
  ['appointments', 'appointments'],
  ['queue-display', ''],
  ['queue', 'queue'],
  ['visits', 'visits'],
  ['my-day', 'visits'],
  ['prescriptions', 'visits'],
  ['doctors', 'staff'],
  ['diagnostics/critical-values', ''],   // a critical value must always reach the doctor
  ['diagnostics', 'laboratory'],
  ['inpatient', 'inpatient'],
  ['billing', 'billing'],
  ['cash-register', 'billing'],
  ['installments', 'billing'],
  ['insurance', 'insurance'],
  ['pharmacy', 'pharmacy'],
  ['reports', 'reports'],
];

export function moduleOfPath(path: string): string | null {
  const p = path.replace(/^\//, '');
  const hit = MODULE_OF_PATH.find(([prefix]) => (prefix.endsWith('/') ? p.startsWith(prefix) : p === prefix || p.startsWith(prefix + '/')));
  return hit && hit[1] ? hit[1] : null;
}

@Injectable({ providedIn: 'root' })
export class PermissionsService {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private cache: { token: string; data$: Observable<MyPermissions> } | null = null;

  /** Loaded once per sign-in; a failure means "no changes" so pages keep their usual roles. */
  mine(): Observable<MyPermissions> {
    const token = this.auth.getToken() ?? '';
    if (!token) return of(EMPTY);
    if (this.cache?.token !== token) {
      this.cache = {
        token,
        data$: this.api.get<{ data: MyPermissions }>('permissions/me').pipe(
          map((r) => r.data ?? EMPTY),
          catchError(() => of(EMPTY)),
          shareReplay(1),
        ),
      };
    }
    return this.cache.data$;
  }

  /** After an administrator changes the matrix. */
  refresh(): void {
    this.cache = null;
  }
}
