import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpParams } from '@angular/common/http';
import { map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DrawerComponent, FeedbackService, PageHeaderComponent, StatCardComponent } from '../../../shared/ui';
import { FAILURE_KEYS, LoginAttemptRow, SessionRow, deviceOf } from '../../profile/profile-security.component';

interface Overview {
  failedLast24h: number;
  successfulLast24h: number;
  activeSessions: number;
  distinctFailedAddresses: number;
  suspicious: { email: string; userId?: number | null; failures: number; lastAt: string }[];
}

interface Wrapped<T> { data: T; }

/** Administrators: sign-ins of the hospital, repeated failures, unlocking accounts and ending their sessions. */
@Component({
  selector: 'app-account-security-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, TranslatePipe, PageHeaderComponent, StatCardComponent, DrawerComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'security.admin.title' | t" [subtitle]="'security.admin.subtitle' | t" />
  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  @if (overview(); as o) {
    <div class="row g-3 mb-3">
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'security.admin.failed24' | t" [value]="o.failedLast24h" icon="ri-error-warning-line"
        [chipTone]="o.failedLast24h ? 'warning' : 'success'" [chip]="o.suspicious.length ? (o.suspicious.length + ' ' + ('security.admin.flagged' | t)) : null" /></div>
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'security.admin.ok24' | t" [value]="o.successfulLast24h" icon="ri-login-circle-line" /></div>
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'security.admin.sessions' | t" [value]="o.activeSessions" icon="ri-computer-line" /></div>
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'security.admin.addresses' | t" [value]="o.distinctFailedAddresses" icon="ri-global-line" /></div>
    </div>
    @if (o.suspicious.length) {
      <div class="card mb-3 border-warning">
        <div class="card-header"><h6 class="mb-0">{{ 'security.admin.flaggedTitle' | t }}</h6></div>
        <ul class="list-group list-group-flush">
          @for (s of o.suspicious; track s.email) {
            <li class="list-group-item d-flex flex-wrap align-items-center gap-2">
              <span class="fw-semibold">{{ s.email }}</span>
              <span class="badge bg-warning text-dark">{{ s.failures }} {{ 'security.admin.failures' | t }}</span>
              <span class="small text-muted">{{ 'security.admin.last' | t }} {{ s.lastAt | date: 'dd.MM HH:mm' }}</span>
              @if (s.userId) {
                <button type="button" class="btn btn-sm btn-light ms-auto" (click)="unlock(s.userId)">{{ 'security.admin.unlock' | t }}</button>
                <button type="button" class="btn btn-sm btn-light" (click)="openSessions(s.userId, s.email)">{{ 'security.admin.viewSessions' | t }}</button>
              } @else { <span class="small text-muted ms-auto">{{ 'security.admin.noAccount' | t }}</span> }
            </li>
          }
        </ul>
      </div>
    }
  }

  <div class="d-flex flex-wrap gap-2 mb-2">
    <input type="search" class="form-control form-control-sm w-auto" [placeholder]="'security.admin.search' | t" [(ngModel)]="search" (keyup.enter)="load()"
      [attr.aria-label]="'common.search' | t" />
    <select class="form-select form-select-sm w-auto" [(ngModel)]="days" (ngModelChange)="load()" [attr.aria-label]="'security.admin.period' | t">
      @for (d of [1, 7, 30, 90]; track d) { <option [ngValue]="d">{{ 'security.admin.lastDays' | t }} {{ d }}</option> }
    </select>
    <div class="form-check align-self-center">
      <input id="failed-only" type="checkbox" class="form-check-input" [(ngModel)]="failedOnly" (ngModelChange)="load()" />
      <label class="form-check-label small" for="failed-only">{{ 'security.admin.failedOnly' | t }}</label>
    </div>
    <button type="button" class="btn btn-sm btn-light" (click)="load()">{{ 'common.search' | t }}</button>
  </div>

  <div class="card table-responsive">
    <table class="table table-sm table-hover align-middle mb-0">
      <thead><tr>
        <th>{{ 'security.admin.when' | t }}</th><th>{{ 'security.admin.email' | t }}</th><th>{{ 'security.admin.result' | t }}</th>
        <th>{{ 'security.sessions.ip' | t }}</th><th>{{ 'security.sessions.device' | t }}</th><th></th>
      </tr></thead>
      <tbody>
        @for (a of attempts(); track a.id) {
          <tr>
            <td class="small text-nowrap">{{ a.at | date: 'dd.MM.yyyy HH:mm:ss' }}</td>
            <td class="small">{{ a.email }}</td>
            <td class="small">@if (a.succeeded) { <span class="text-success">{{ 'security.history.ok' | t }}</span> }
              @else { <span class="text-danger">{{ failureKey(a.failure) | t }}</span> }</td>
            <td class="small font-monospace">{{ a.ipAddress ?? '—' }}</td>
            <td class="small text-muted">{{ device(a.userAgent) }}</td>
            <td class="text-end">@if (a.userId) {
              <button type="button" class="btn btn-sm btn-light" (click)="openSessions(a.userId, a.email)" [title]="'security.admin.viewSessions' | t"
                [attr.aria-label]="'security.admin.viewSessions' | t"><i class="ri-computer-line" aria-hidden="true"></i></button> }</td>
          </tr>
        } @empty { <tr><td colspan="6" class="text-center text-muted py-4">{{ 'security.history.none' | t }}</td></tr> }
      </tbody>
    </table>
  </div>
</div>

<hms-drawer [open]="drawerOpen()" [title]="'security.sessions.title' | t" [subtitle]="drawerEmail()" (closed)="drawerOpen.set(false)">
  <ul class="list-group list-group-flush">
    @for (s of userSessions(); track s.id) {
      <li class="list-group-item px-0 d-flex align-items-center gap-2">
        <div><div class="small">{{ device(s.userAgent) }}</div>
          <div class="small text-muted">{{ s.ipAddress ?? '—' }} · {{ s.lastSeenAt | date: 'dd.MM.yyyy HH:mm' }}</div></div>
        <button type="button" class="btn btn-sm btn-light ms-auto" (click)="revoke(s)">{{ 'security.sessions.signOut' | t }}</button>
      </li>
    } @empty { <li class="list-group-item px-0 text-muted small">{{ 'security.sessions.none' | t }}</li> }
  </ul>
  <div drawer-footer class="d-flex gap-2">
    <button type="button" class="btn btn-outline-secondary" (click)="unlock(drawerUser())">{{ 'security.admin.unlock' | t }}</button>
    <button type="button" class="btn btn-outline-danger ms-auto" [disabled]="!userSessions().length" (click)="revokeAll()">{{ 'security.admin.signOutAll' | t }}</button>
  </div>
</hms-drawer>
  `,
})
export class AccountSecurityPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly api = environment.apiUrl;

  readonly overview = signal<Overview | null>(null);
  readonly attempts = signal<LoginAttemptRow[]>([]);
  readonly userSessions = signal<SessionRow[]>([]);
  readonly drawerOpen = signal(false);
  readonly drawerUser = signal(0);
  readonly drawerEmail = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  search = '';
  days = 7;
  failedOnly = false;

  readonly device = deviceOf;

  ngOnInit(): void {
    this.load();
  }

  failureKey(f: number | null | undefined): string {
    return `security.failures.${FAILURE_KEYS[f ?? 1] ?? 'wrongPassword'}`;
  }

  load(): void {
    this.error.set(null);
    this.http.get<Wrapped<Overview>>(`${this.api}/account-security/overview`).pipe(map((r) => r.data))
      .subscribe({ next: (o) => this.overview.set(o), error: (e) => this.error.set(apiErrorMessage(e, this.i18n.t('security.admin.loadError'))) });
    let params = new HttpParams().set('days', this.days).set('failedOnly', this.failedOnly);
    if (this.search.trim()) params = params.set('search', this.search.trim());
    this.http.get<Wrapped<LoginAttemptRow[]>>(`${this.api}/account-security/login-attempts`, { params }).pipe(map((r) => r.data))
      .subscribe({ next: (a) => this.attempts.set(a), error: (e) => this.error.set(apiErrorMessage(e, this.i18n.t('security.admin.loadError'))) });
  }

  openSessions(userId: number, email: string): void {
    this.drawerUser.set(userId);
    this.drawerEmail.set(email);
    this.userSessions.set([]);
    this.drawerOpen.set(true);
    this.loadSessions();
  }

  private loadSessions(): void {
    this.http.get<Wrapped<SessionRow[]>>(`${this.api}/account-security/sessions`, { params: { userId: this.drawerUser() } }).pipe(map((r) => r.data))
      .subscribe({ next: (s) => this.userSessions.set(s), error: (e) => this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))) });
  }

  revoke(s: SessionRow): void {
    this.http.delete(`${this.api}/account-security/sessions/${s.id}`).subscribe({
      next: () => this.loadSessions(),
      error: (e) => this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))),
    });
  }

  async revokeAll(): Promise<void> {
    const ok = await this.feedback.confirm({ title: this.i18n.t('security.admin.signOutAll'), message: this.i18n.t('security.admin.signOutAllMessage'),
      confirmText: this.i18n.t('security.sessions.signOut'), danger: true });
    if (!ok) return;
    this.http.post(`${this.api}/account-security/sessions/revoke-all`, {}, { params: { userId: this.drawerUser() } }).subscribe({
      next: () => { this.feedback.success(this.i18n.t('security.admin.signedOut')); this.loadSessions(); this.load(); },
      error: (e) => this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))),
    });
  }

  unlock(userId: number | null | undefined): void {
    if (!userId) return;
    this.http.post(`${this.api}/Users/${userId}/unlock`, {}).subscribe({
      next: () => this.feedback.success(this.i18n.t('security.admin.unlocked')),
      error: (e) => this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))),
    });
  }
}
