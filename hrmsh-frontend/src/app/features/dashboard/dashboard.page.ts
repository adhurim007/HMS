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
    ],
    templateUrl: './dashboard.page.html',
    styleUrl: './dashboard.page.scss',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class DashboardPage implements OnInit {
  private readonly dashboard = inject(DashboardService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly roleMeta = ROLE_META;
  readonly roles = signal<RoleDashboardKey[]>([]);
  readonly role = signal<RoleDashboardKey | null>(null);
  readonly data = signal<RoleDashboardDto | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly tableView = signal<Record<string, boolean>>({});
  readonly lastUpdated = signal<Date | null>(null);

  readonly today = new Date();
  readonly greeting = this.buildGreeting();
  readonly userName = (this.auth.getEmail() ?? '').split('@')[0];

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
          this.error.set('No dashboard is available for your role yet.');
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

  colClass(c: ChartDto): string {
    switch (c.width) {
      case 12:
        return 'col-12';
      case 8:
        return 'col-xl-8';
      case 4:
        return 'col-xl-4 col-md-6';
      default:
        return 'col-xl-6';
    }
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
    if (k.deltaPercent === null || k.deltaPercent === undefined || k.deltaPercent === 0) return 'bg-light text-body';
    const up = k.deltaPercent > 0;
    const good = k.inverseDelta ? !up : up;
    return good ? 'bg-success-subtle text-success' : 'bg-danger-subtle text-danger';
  }

  toneClass(tone: string): string {
    return (
      {
        good: 'tone-good',
        warning: 'tone-warning',
        critical: 'tone-critical',
      } as Record<string, string>
    )[tone] ?? '';
  }

  badgeClass(tone: string): string {
    return (
      {
        good: 'bg-success-subtle text-success',
        warning: 'bg-warning-subtle text-warning',
        critical: 'bg-danger-subtle text-danger',
        info: 'bg-info-subtle text-info',
      } as Record<string, string>
    )[tone] ?? 'bg-light text-body';
  }

  open(route: string | null | undefined): void {
    if (route) this.router.navigateByUrl(route);
  }

  private buildGreeting(): string {
    const h = new Date().getHours();
    if (h < 12) return 'Good morning';
    if (h < 18) return 'Good afternoon';
    return 'Good evening';
  }
}
