import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { FeedbackService } from '../../shared/ui';

export interface SessionRow {
  id: number;
  createdAt: string;
  lastSeenAt: string;
  expiresAt: string;
  ipAddress?: string | null;
  userAgent?: string | null;
  isCurrent: boolean;
}

export interface LoginAttemptRow {
  id: number;
  userId?: number | null;
  email: string;
  succeeded: boolean;
  failure?: number | null;
  ipAddress?: string | null;
  userAgent?: string | null;
  at: string;
}

export const FAILURE_KEYS = ['unknownUser', 'wrongPassword', 'lockedOut', 'twoFactorFailed'];

/** A readable browser / system name from a user-agent string. */
export function deviceOf(ua: string | null | undefined): string {
  if (!ua) return '—';
  const browser = /Edg\//.test(ua) ? 'Edge' : /OPR\//.test(ua) ? 'Opera' : /Chrome\//.test(ua) ? 'Chrome' : /Firefox\//.test(ua) ? 'Firefox'
    : /Safari\//.test(ua) ? 'Safari' : ua.split(' ')[0];
  const os = /Windows/.test(ua) ? 'Windows' : /Android/.test(ua) ? 'Android' : /iPhone|iPad/.test(ua) ? 'iOS' : /Mac OS/.test(ua) ? 'macOS'
    : /Linux/.test(ua) ? 'Linux' : '';
  return os ? `${browser} · ${os}` : browser;
}

interface Wrapped<T> { data: T; }

/** Profile section: two-step sign-in, open sessions and the person's own sign-in history. */
@Component({
  selector: 'app-profile-security',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, TranslatePipe],
  styles: [`.codes { font-family: var(--vz-font-monospace); columns: 2; } .key { font-family: var(--vz-font-monospace); letter-spacing: .05em; }`],
  template: `
<div class="row g-3 mt-1">
  <div class="col-xl-5">
    <div class="card h-100">
      <div class="card-header"><h5 class="card-title mb-0">{{ 'security.twoFactor.title' | t }}</h5></div>
      <div class="card-body">
        @if (enabled()) {
          <div class="alert alert-success py-2 small"><i class="ri-shield-check-line me-1" aria-hidden="true"></i>{{ 'security.twoFactor.on' | t }}
            · {{ 'security.twoFactor.codesLeft' | t }}: {{ codesLeft() }}</div>
        } @else {
          <p class="text-muted small">{{ 'security.twoFactor.explain' | t }}</p>
        }

        @if (codes().length) {
          <div class="alert alert-warning small">
            <div class="fw-semibold mb-1">{{ 'security.twoFactor.saveCodes' | t }}</div>
            <ul class="codes list-unstyled mb-0">@for (c of codes(); track c) { <li>{{ c }}</li> }</ul>
          </div>
        }

        @if (!enabled() && !setup()) {
          <button type="button" class="btn btn-primary btn-sm" [disabled]="busy()" (click)="startSetup()">{{ 'security.twoFactor.setUp' | t }}</button>
        }
        @if (setup(); as s) {
          <ol class="small ps-3">
            <li>{{ 'security.twoFactor.step1' | t }}</li>
            <li>{{ 'security.twoFactor.step2' | t }} <div class="key my-1">{{ s.sharedKey }}</div>
              <a [href]="s.authenticatorUri" class="small">{{ 'security.twoFactor.openApp' | t }}</a></li>
            <li>{{ 'security.twoFactor.step3' | t }}</li>
          </ol>
          <div class="d-flex gap-2">
            <input class="form-control form-control-sm w-auto" inputmode="numeric" maxlength="6" autocomplete="one-time-code" [(ngModel)]="code"
              [attr.aria-label]="'security.twoFactor.code' | t" [placeholder]="'security.twoFactor.code' | t" />
            <button type="button" class="btn btn-primary btn-sm" [disabled]="busy()" (click)="enable()">{{ 'security.twoFactor.enable' | t }}</button>
            <button type="button" class="btn btn-light btn-sm" (click)="setup.set(null)">{{ 'common.cancel' | t }}</button>
          </div>
        }
        @if (enabled()) {
          <label class="form-label small mt-2" for="tf-pw">{{ 'security.twoFactor.passwordToChange' | t }}</label>
          <div class="d-flex flex-wrap gap-2">
            <input id="tf-pw" type="password" class="form-control form-control-sm w-auto" autocomplete="current-password" [(ngModel)]="password" />
            <button type="button" class="btn btn-outline-secondary btn-sm" [disabled]="busy()" (click)="newCodes()">{{ 'security.twoFactor.newCodes' | t }}</button>
            <button type="button" class="btn btn-outline-danger btn-sm" [disabled]="busy()" (click)="disable()">{{ 'security.twoFactor.disable' | t }}</button>
          </div>
        }
      </div>
    </div>
  </div>

  <div class="col-xl-7">
    <div class="card h-100">
      <div class="card-header d-flex align-items-center">
        <h5 class="card-title mb-0">{{ 'security.sessions.title' | t }}</h5>
        @if (sessions().length > 1) {
          <button type="button" class="btn btn-outline-danger btn-sm ms-auto" [disabled]="busy()" (click)="revokeOthers()">{{ 'security.sessions.signOutOthers' | t }}</button>
        }
      </div>
      <div class="card-body p-0">
        <table class="table table-sm align-middle mb-0">
          <thead><tr><th>{{ 'security.sessions.device' | t }}</th><th>{{ 'security.sessions.ip' | t }}</th><th>{{ 'security.sessions.lastSeen' | t }}</th><th></th></tr></thead>
          <tbody>
            @for (s of sessions(); track s.id) {
              <tr>
                <td class="small">{{ device(s.userAgent) }} @if (s.isCurrent) { <span class="badge bg-success-subtle text-success-emphasis ms-1">{{ 'security.sessions.current' | t }}</span> }</td>
                <td class="small font-monospace">{{ s.ipAddress ?? '—' }}</td>
                <td class="small">{{ s.lastSeenAt | date: 'dd.MM.yyyy HH:mm' }}</td>
                <td class="text-end">@if (!s.isCurrent) { <button type="button" class="btn btn-sm btn-light" (click)="revoke(s)">{{ 'security.sessions.signOut' | t }}</button> }</td>
              </tr>
            } @empty { <tr><td colspan="4" class="text-muted small text-center py-3">{{ 'security.sessions.none' | t }}</td></tr> }
          </tbody>
        </table>
        <h6 class="px-3 pt-3">{{ 'security.history.title' | t }}</h6>
        <table class="table table-sm align-middle mb-0">
          <tbody>
            @for (a of attempts(); track a.id) {
              <tr>
                <td class="small">{{ a.at | date: 'dd.MM.yyyy HH:mm' }}</td>
                <td class="small">@if (a.succeeded) { <span class="text-success">{{ 'security.history.ok' | t }}</span> }
                  @else { <span class="text-danger">{{ failureKey(a.failure) | t }}</span> }</td>
                <td class="small font-monospace">{{ a.ipAddress ?? '—' }}</td>
                <td class="small text-muted">{{ device(a.userAgent) }}</td>
              </tr>
            } @empty { <tr><td class="text-muted small text-center py-3">{{ 'security.history.none' | t }}</td></tr> }
          </tbody>
        </table>
      </div>
    </div>
  </div>
</div>
  `,
})
export class ProfileSecurityComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly api = environment.apiUrl;

  readonly enabled = signal(false);
  readonly codesLeft = signal(0);
  readonly setup = signal<{ sharedKey: string; authenticatorUri: string } | null>(null);
  readonly codes = signal<string[]>([]);
  readonly sessions = signal<SessionRow[]>([]);
  readonly attempts = signal<LoginAttemptRow[]>([]);
  readonly busy = signal(false);
  code = '';
  password = '';

  readonly device = deviceOf;

  ngOnInit(): void {
    this.loadStatus();
    this.loadSessions();
    this.http.get<Wrapped<LoginAttemptRow[]>>(`${this.api}/account-security/login-attempts`, { params: { mine: true, days: 30 } })
      .pipe(map((r) => r.data.slice(0, 10))).subscribe({ next: (a) => this.attempts.set(a), error: () => {} });
  }

  failureKey(f: number | null | undefined): string {
    return `security.failures.${FAILURE_KEYS[f ?? 1] ?? 'wrongPassword'}`;
  }

  private loadStatus(): void {
    this.http.get<Wrapped<{ enabled: boolean; recoveryCodesLeft: number }>>(`${this.api}/Profile/two-factor`).pipe(map((r) => r.data)).subscribe({
      next: (s) => { this.enabled.set(s.enabled); this.codesLeft.set(s.recoveryCodesLeft); },
      error: () => {},
    });
  }

  private loadSessions(): void {
    this.http.get<Wrapped<SessionRow[]>>(`${this.api}/account-security/sessions`).pipe(map((r) => r.data))
      .subscribe({ next: (s) => this.sessions.set(s), error: () => {} });
  }

  startSetup(): void {
    this.codes.set([]);
    this.call(this.http.post<Wrapped<{ sharedKey: string; authenticatorUri: string }>>(`${this.api}/Profile/two-factor/setup`, {}), (r) => {
      this.code = '';
      this.setup.set(r.data);
    });
  }

  enable(): void {
    if (!/^\d{6}$/.test(this.code.replace(/\s/g, ''))) {
      this.feedback.warning(this.i18n.t('security.twoFactor.codeFormat'));
      return;
    }
    this.call(this.http.post<Wrapped<{ codes: string[] }>>(`${this.api}/Profile/two-factor/enable`, { code: this.code.replace(/\s/g, '') }), (r) => {
      this.setup.set(null);
      this.codes.set(r.data.codes);
      this.feedback.success(this.i18n.t('security.twoFactor.enabled'));
      this.loadStatus();
    });
  }

  newCodes(): void {
    if (!this.password) { this.feedback.warning(this.i18n.t('security.twoFactor.passwordNeeded')); return; }
    this.call(this.http.post<Wrapped<{ codes: string[] }>>(`${this.api}/Profile/two-factor/recovery-codes`, { password: this.password }), (r) => {
      this.password = '';
      this.codes.set(r.data.codes);
      this.loadStatus();
    });
  }

  async disable(): Promise<void> {
    if (!this.password) { this.feedback.warning(this.i18n.t('security.twoFactor.passwordNeeded')); return; }
    const ok = await this.feedback.confirm({ title: this.i18n.t('security.twoFactor.disableTitle'), message: this.i18n.t('security.twoFactor.disableMessage'),
      confirmText: this.i18n.t('security.twoFactor.disable'), danger: true });
    if (!ok) return;
    this.call(this.http.post(`${this.api}/Profile/two-factor/disable`, { password: this.password }), () => {
      this.password = '';
      this.codes.set([]);
      this.feedback.success(this.i18n.t('security.twoFactor.disabled'));
      this.loadStatus();
    });
  }

  revoke(s: SessionRow): void {
    this.call(this.http.delete(`${this.api}/account-security/sessions/${s.id}`), () => this.loadSessions());
  }

  async revokeOthers(): Promise<void> {
    const ok = await this.feedback.confirm({ title: this.i18n.t('security.sessions.signOutOthers'), message: this.i18n.t('security.sessions.signOutOthersMessage'),
      confirmText: this.i18n.t('security.sessions.signOut') });
    if (!ok) return;
    this.call(this.http.post(`${this.api}/account-security/sessions/revoke-all`, {}), () => this.loadSessions());
  }

  private call<T>(obs: import('rxjs').Observable<T>, ok: (r: T) => void): void {
    this.busy.set(true);
    obs.subscribe({
      next: (r) => { this.busy.set(false); ok(r); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))); },
    });
  }
}
