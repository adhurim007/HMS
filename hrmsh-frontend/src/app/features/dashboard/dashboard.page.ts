import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { interval } from 'rxjs';
import { DashboardService } from './dashboard.service';
import { ChartDto, KpiDto, RoleDashboardDto, RoleDashboardKey } from './dashboard.api';
import { ROLE_META, ROLE_SHORTCUTS } from './dashboard-shortcuts';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { AreaChartComponent } from '../../shared/charts/area-chart.component';
import { BarChartComponent } from '../../shared/charts/bar-chart.component';
import { HBarChartComponent } from '../../shared/charts/hbar-chart.component';
import { DonutChartComponent } from '../../shared/charts/donut-chart.component';
import { SparklineComponent } from '../../shared/charts/sparkline.component';
import { formatValue } from '../../shared/charts/chart-utils';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { SkeletonComponent } from '../../shared/ui';

const ROLE_KEY = 'dashboard.role';

/**
 * Role-based home dashboard. The server decides which dashboards the user may open
 * (management, doctor, nurse, reception, finance, pharmacy, laboratory) and returns KPI tiles,
 * charts and work lists; each role also gets shortcuts to the modules it uses most.
 */
@Component({
    selector: 'app-dashboard-page',
    imports: [
        CommonModule,
        RouterLink,
        AreaChartComponent,
        BarChartComponent,
        HBarChartComponent,
        DonutChartComponent,
        SparklineComponent,
        TranslatePipe,
        SkeletonComponent,
    ],
    templateUrl: './dashboard.page.html',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class DashboardPage implements OnInit {
  private readonly dashboard = inject(DashboardService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly i18n = inject(I18nService);

  readonly roleMeta = ROLE_META;
  readonly roles = signal<RoleDashboardKey[]>([]);
  readonly role = signal<RoleDashboardKey | null>(null);
  readonly data = signal<RoleDashboardDto | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly tableView = signal<Record<string, boolean>>({});
  readonly lastUpdated = signal<Date | null>(null);

  readonly today = new Date();
  readonly greetingKey = this.buildGreetingKey();
  /** "arta.krasniqi@…" → "Arta Krasniqi" */
  readonly displayName = (this.auth.getEmail() ?? '')
    .split('@')[0]
    .split(/[._-]+/)
    .filter(Boolean)
    .map((p) => p[0].toUpperCase() + p.slice(1))
    .join(' ');

  readonly shortcuts = computed(() => (this.role() ? ROLE_SHORTCUTS[this.role()!] : []));

  ngOnInit(): void {
    this.dashboard
      .getRoleDashboards()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((list) => {
        const roles = list.filter((r): r is RoleDashboardKey => r in ROLE_META);
        this.roles.set(roles);
        const saved = localStorage.getItem(ROLE_KEY) as RoleDashboardKey | null;
        const initial = saved && roles.includes(saved) ? saved : roles[0] ?? null;
        if (initial) {
          this.select(initial);
        } else {
          this.loading.set(false);
          this.error.set(this.i18n.t('dashboard.noDashboard'));
        }
      });

    // Keep the numbers fresh while the page is open.
    interval(120_000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.load(true));
  }

  select(role: RoleDashboardKey): void {
    this.role.set(role);
    localStorage.setItem(ROLE_KEY, role);
    this.data.set(null);
    this.load();
  }

  load(silent = false): void {
    const role = this.role();
    if (!role) return;
    if (!silent) this.loading.set(true);
    this.dashboard
      .getRoleDashboard(role)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (d) => {
          this.data.set(d);
          this.error.set(null);
          this.loading.set(false);
          this.lastUpdated.set(new Date());
        },
        error: (err) => {
          this.loading.set(false);
          if (!silent) this.error.set(apiErrorMessage(err));
        },
      });
  }

  toggleTable(key: string): void {
    this.tableView.update((t) => ({ ...t, [key]: !t[key] }));
  }

  /** Grid span on the 12-column dashboard grid (the server sends 4, 6, 8 or 12). */
  spanClass(width: number | null | undefined): string {
    return `span-${[4, 6, 8, 12].includes(width ?? 0) ? width : 6}`;
  }

  initials(text: string): string {
    const parts = (text ?? '').trim().split(/s+/).filter(Boolean);
    return ((parts[0]?.[0] ?? '') + (parts[1]?.[0] ?? '')).toUpperCase() || '•';
  }

  vals(c: ChartDto): number[] {
    return c.series.length ? c.series[0].values : [];
  }

  seriesName(c: ChartDto): string {
    return c.series.length ? c.series[0].name : c.title;
  }

  fmt(value: number | null | undefined, format: string): string {
    return formatValue(value ?? null, format);
  }

  /** Delta badge colour: up is good unless the KPI says an increase is bad. */
  deltaClass(k: KpiDto): string {
    if (k.deltaPercent === null || k.deltaPercent === undefined || k.deltaPercent === 0) return 'hms-badge--neutral';
    const up = k.deltaPercent > 0;
    const good = k.inverseDelta ? !up : up;
    return good ? 'hms-badge--success' : 'hms-badge--danger';
  }

  badgeClass(tone: string): string {
    return (
      {
        good: 'hms-badge--success',
        warning: 'hms-badge--warning',
        critical: 'hms-badge--danger',
        info: 'hms-badge--info',
      } as Record<string, string>
    )[tone] ?? 'hms-badge--neutral';
  }

  open(route: string | null | undefined): void {
    if (route) this.router.navigateByUrl(route);
  }

  private buildGreetingKey(): string {
    const h = new Date().getHours();
    if (h < 12) return 'dashboard.greeting.morning';
    if (h < 18) return 'dashboard.greeting.afternoon';
    return 'dashboard.greeting.evening';
  }
}
