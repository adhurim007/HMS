import { ChangeDetectionStrategy, Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Subscription, filter } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { NOTICE_KINDS, PortalFamilyMember, PortalNotice, PortalService, actingPortalPatient, setActingPortalPatient } from './portal.api';

const NOTICE_ICON: Record<string, string> = {
  Message: 'ri-chat-3-line text-primary',
  Result: 'ri-test-tube-line text-info',
  Appointment: 'ri-calendar-check-line text-success',
  Invoice: 'ri-bill-line text-warning',
};

/** Patient portal shell: top navigation (collapses on phones), family switcher and notices; no staff sidebar. */
@Component({
  selector: 'app-portal-layout',
  imports: [CommonModule, RouterOutlet, RouterLink, RouterLinkActive, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      :host { display: block; min-height: 100vh; background: var(--vz-body-bg); }
      .portal-nav { background: var(--vz-secondary-bg); border-bottom: 1px solid var(--vz-border-color); }
      .portal-nav .nav-link { color: var(--vz-body-color); border-radius: 0.375rem; }
      .portal-nav .nav-link.active { background: var(--vz-primary); color: #fff; }
      .portal-main { max-width: 1080px; }
      .brand { color: var(--vz-primary); }
      .notices { position: absolute; right: 0; top: 100%; width: min(340px, 90vw); z-index: 1050; }
      .bell-count { position: absolute; top: -4px; right: -6px; font-size: .65rem; }
      .family-bar { background: var(--vz-warning-bg-subtle, #fff7e6); border-bottom: 1px solid var(--vz-border-color); }
    `,
  ],
  template: `
    <nav class="portal-nav sticky-top" [attr.aria-label]="'ui.patientPortal' | t">
      <div class="container portal-main d-flex align-items-center py-2 gap-2 flex-wrap">
        <a routerLink="/portal" class="fw-bold fs-17 text-decoration-none brand me-3">
          <i class="ri-heart-pulse-line me-1" aria-hidden="true"></i>{{ 'portal.brand' | t }}
        </a>
        <button type="button" class="btn btn-sm btn-soft-secondary ms-auto d-md-none" (click)="open.set(!open())"
                [attr.aria-expanded]="open()" aria-controls="portal-links" [attr.aria-label]="'portal.menu' | t">
          <i class="ri-menu-line" aria-hidden="true"></i>
        </button>
        <ul id="portal-links" class="nav gap-1 flex-column flex-md-row w-100 w-md-auto" [class.d-none]="!open()" [class.d-md-flex]="true">
          <li class="nav-item" *ngFor="let l of links">
            <a class="nav-link py-1 px-2" [routerLink]="l.route" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: l.exact }" (click)="open.set(false)">
              <i class="me-1" [ngClass]="l.icon" aria-hidden="true"></i>{{ l.label | t }}
            </a>
          </li>
        </ul>

        <div class="d-flex align-items-center gap-2 ms-md-auto">
          <select *ngIf="family().length > 1" class="form-select form-select-sm w-auto" [attr.aria-label]="'portal.family.switch' | t"
                  [value]="actingId()" (change)="switchTo($any($event.target).value)">
            <option *ngFor="let f of family()" [value]="f.patientId" [selected]="f.patientId === actingId()">
              {{ f.fullName }}{{ f.isSelf ? '' : ' (' + f.relationship + ')' }}
            </option>
          </select>

          <div class="position-relative">
            <button type="button" class="btn btn-sm btn-soft-primary position-relative" (click)="toggleNotices()"
                    [attr.aria-expanded]="noticesOpen()" [attr.aria-label]="'portal.notices.title' | t">
              <i class="ri-notification-3-line" aria-hidden="true"></i>
              <span class="badge rounded-pill bg-danger bell-count" *ngIf="notices().length">{{ notices().length }}</span>
            </button>
            <div class="card shadow notices mb-0" *ngIf="noticesOpen()">
              <div class="card-header py-2"><h6 class="card-title mb-0">{{ 'portal.notices.title' | t }}</h6></div>
              <ul class="list-group list-group-flush">
                <li class="list-group-item text-muted small" *ngIf="notices().length === 0">{{ 'portal.notices.none' | t }}</li>
                <li *ngFor="let n of notices()" class="list-group-item list-group-item-action d-flex gap-2 align-items-start" role="button" tabindex="0"
                    (click)="go(n)" (keydown.enter)="go(n)">
                  <i class="fs-5" [ngClass]="icon(kindName(n.kind))" aria-hidden="true"></i>
                  <div class="small">
                    <div class="fw-semibold">{{ ('portal.notices.' + kindName(n.kind)) | t }}</div>
                    <div class="text-muted">{{ n.title }} · {{ n.at | date: 'dd.MM.yyyy HH:mm' }}</div>
                  </div>
                </li>
              </ul>
            </div>
          </div>

          <button type="button" class="btn btn-sm btn-soft-danger" (click)="logout()">
            <i class="ri-logout-box-r-line me-1" aria-hidden="true"></i>{{ 'portal.signOut' | t }}
          </button>
        </div>
      </div>
    </nav>
    <div class="family-bar" *ngIf="actingMember() as m">
      <div class="container portal-main py-1 small d-flex gap-2 align-items-center">
        <i class="ri-parent-line" aria-hidden="true"></i>
        <span class="flex-grow-1">{{ 'portal.family.viewing' | t: { name: m.fullName } }}</span>
        <button type="button" class="btn btn-link btn-sm p-0" (click)="switchTo(null)">{{ 'portal.family.back' | t }}</button>
      </div>
    </div>
    <main class="container portal-main py-4">
      <router-outlet />
    </main>
    <footer class="container portal-main pb-4 text-muted small">{{ 'portal.footer' | t }}</footer>
  `,
})
export class PortalLayoutComponent implements OnInit, OnDestroy {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly portal = inject(PortalService);
  private sub?: Subscription;

  readonly open = signal(false);
  readonly family = signal<PortalFamilyMember[]>([]);
  readonly notices = signal<PortalNotice[]>([]);
  readonly noticesOpen = signal(false);
  readonly actingId = signal<number | null>(null);
  /** The family member being viewed, when it is not the account holder. */
  readonly actingMember = computed(() => this.family().find((f) => !f.isSelf && f.patientId === this.actingId()) ?? null);

  readonly links = [
    { label: 'portal.nav.home', route: '/portal', icon: 'ri-home-4-line', exact: true },
    { label: 'portal.nav.appointments', route: '/portal/appointments', icon: 'ri-calendar-check-line', exact: false },
    { label: 'portal.nav.results', route: '/portal/results', icon: 'ri-test-tube-line', exact: false },
    { label: 'portal.nav.messages', route: '/portal/messages', icon: 'ri-chat-3-line', exact: false },
    { label: 'portal.nav.documents', route: '/portal/documents', icon: 'ri-file-list-3-line', exact: false },
    { label: 'portal.nav.profile', route: '/portal/profile', icon: 'ri-user-settings-line', exact: false },
  ];

  ngOnInit(): void {
    this.portal.family().subscribe({
      next: (list) => {
        this.family.set(list);
        const stored = Number(actingPortalPatient());
        const self = list.find((f) => f.isSelf)?.patientId ?? null;
        // A stored family member that is no longer linked falls back to the account holder.
        if (stored && list.some((f) => f.patientId === stored)) this.actingId.set(stored);
        else { if (stored) setActingPortalPatient(null); this.actingId.set(self); }
      },
      error: () => {},
    });
    this.loadNotices();
    this.sub = this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.loadNotices());
  }

  ngOnDestroy(): void {
    this.sub?.unsubscribe();
  }

  private loadNotices(): void {
    this.portal.notices().subscribe({ next: (n) => this.notices.set(n), error: () => this.notices.set([]) });
  }

  toggleNotices(): void {
    this.noticesOpen.set(!this.noticesOpen());
  }

  kindName(kind: number): string {
    return NOTICE_KINDS[kind] ?? 'Message';
  }

  icon(kind: string): string {
    return NOTICE_ICON[kind] ?? 'ri-information-line';
  }

  go(n: PortalNotice): void {
    this.noticesOpen.set(false);
    this.router.navigate([n.link], n.kind === 0 && n.relatedId ? { queryParams: { id: n.relatedId } } : {});
  }

  /** Switches the whole portal to another family member; reloads so every page fetches that person's data. */
  switchTo(value: string | number | null): void {
    const id = value === null ? null : Number(value);
    const self = this.family().find((f) => f.isSelf)?.patientId;
    setActingPortalPatient(id === null || id === self ? null : id);
    window.location.assign('/portal');
  }

  logout(): void {
    setActingPortalPatient(null);
    this.auth.logout();
    this.router.navigateByUrl('/auth/login');
  }
}
