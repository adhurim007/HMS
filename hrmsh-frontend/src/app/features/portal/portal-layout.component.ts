import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';

/** Patient portal shell: simple top navigation (collapses on phones), no staff sidebar. */
@Component({
  selector: 'app-portal-layout',
  standalone: true,
  imports: [CommonModule, RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      :host { display: block; min-height: 100vh; background: var(--vz-body-bg); }
      .portal-nav { background: var(--vz-secondary-bg); border-bottom: 1px solid var(--vz-border-color); }
      .portal-nav .nav-link { color: var(--vz-body-color); border-radius: 0.375rem; }
      .portal-nav .nav-link.active { background: var(--vz-primary); color: #fff; }
      .portal-main { max-width: 1080px; }
      .brand { color: var(--vz-primary); }
    `,
  ],
  template: `
    <nav class="portal-nav sticky-top" aria-label="Patient portal">
      <div class="container portal-main d-flex align-items-center py-2 gap-2 flex-wrap">
        <a routerLink="/portal" class="fw-bold fs-17 text-decoration-none brand me-3">
          <i class="ri-heart-pulse-line me-1"></i>My health
        </a>
        <button
          type="button"
          class="btn btn-sm btn-soft-secondary ms-auto d-md-none"
          (click)="open.set(!open())"
          [attr.aria-expanded]="open()"
          aria-controls="portal-links"
          aria-label="Menu"
        >
          <i class="ri-menu-line"></i>
        </button>
        <ul id="portal-links" class="nav gap-1 flex-column flex-md-row w-100 w-md-auto" [class.d-none]="!open()" [class.d-md-flex]="true">
          <li class="nav-item" *ngFor="let l of links">
            <a class="nav-link py-1 px-2" [routerLink]="l.route" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: l.exact }" (click)="open.set(false)">
              <i class="me-1" [ngClass]="l.icon"></i>{{ l.label }}
            </a>
          </li>
        </ul>
        <button type="button" class="btn btn-sm btn-soft-danger ms-md-auto" (click)="logout()">
          <i class="ri-logout-box-r-line me-1"></i>Sign out
        </button>
      </div>
    </nav>
    <main class="container portal-main py-4">
      <router-outlet />
    </main>
    <footer class="container portal-main pb-4 text-muted small">
      For urgent medical problems call 112. This portal shows the information your hospital has shared with you.
    </footer>
  `,
})
export class PortalLayoutComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly open = signal(false);

  readonly links = [
    { label: 'Home', route: '/portal', icon: 'ri-home-4-line', exact: true },
    { label: 'Appointments', route: '/portal/appointments', icon: 'ri-calendar-check-line', exact: false },
    { label: 'Results', route: '/portal/results', icon: 'ri-test-tube-line', exact: false },
    { label: 'Documents', route: '/portal/documents', icon: 'ri-file-list-3-line', exact: false },
    { label: 'Profile', route: '/portal/profile', icon: 'ri-user-settings-line', exact: false },
  ];

  logout(): void {
    this.auth.logout();
    this.router.navigateByUrl('/auth/login');
  }
}
