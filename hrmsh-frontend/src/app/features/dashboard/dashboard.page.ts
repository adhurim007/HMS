import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DashboardService } from './dashboard.service';
import { DashboardSummaryDto, StockExpiryAlertRow } from './dashboard.api';
import { AuthService } from '../../core/services/auth.service';

interface Bar {
  label: string;
  amount: number;
  heightPct: number;
  isToday: boolean;
}

/**
 * Home dashboard. One request (`dashboard/summary`) returns the KPIs the user's roles may see:
 * front desk, finance (revenue, outstanding, cash shift), pharmacy (expiry, dispensing) and,
 * for doctors, today's own appointment list.
 */
@Component({
  selector: 'app-dashboard-page',
  standalone: true,
  imports: [CommonModule, RouterLink],
  templateUrl: './dashboard.page.html',
  styleUrl: './dashboard.page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardPage implements OnInit {
  private readonly dashboard = inject(DashboardService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly loading = signal(true);
  readonly summary = signal<DashboardSummaryDto | null>(null);
  readonly stockAlerts = signal<StockExpiryAlertRow[]>([]);
  readonly today = new Date();
  readonly greeting = this.buildGreeting();
  readonly userName = (this.auth.getEmail() ?? '').split('@')[0];

  readonly appointmentStatus: Record<number, { label: string; css: string }> = {
    1: { label: 'Pending', css: 'bg-warning-subtle text-warning' },
    2: { label: 'Confirmed', css: 'bg-info-subtle text-info' },
    3: { label: 'Completed', css: 'bg-success-subtle text-success' },
    4: { label: 'Cancelled', css: 'bg-danger-subtle text-danger' },
    5: { label: 'No-show', css: 'bg-dark-subtle text-body' },
  };

  /** Bar chart data for the last 14 days of revenue (pure CSS, no chart library needed). */
  readonly revenueBars = computed<Bar[]>(() => {
    const series = this.summary()?.revenueLast14Days ?? [];
    const max = Math.max(1, ...series.map((d) => d.amount));
    const todayKey = this.today.toDateString();
    return series.map((d) => {
      const date = new Date(d.date);
      return {
        label: date.toLocaleDateString(undefined, { day: '2-digit', month: '2-digit' }),
        amount: d.amount,
        heightPct: Math.max(2, Math.round((d.amount / max) * 100)),
        isToday: date.toDateString() === todayKey,
      };
    });
  });

  readonly revenue14Total = computed(() =>
    (this.summary()?.revenueLast14Days ?? []).reduce((sum, d) => sum + d.amount, 0),
  );

  readonly attendanceRate = computed(() => {
    const s = this.summary();
    if (!s) return null;
    const finished = s.appointmentsCompletedToday + s.appointmentsNoShowToday;
    return finished === 0 ? null : Math.round((s.appointmentsCompletedToday / finished) * 100);
  });

  ngOnInit(): void {
    this.reload();
  }

  reload(): void {
    this.loading.set(true);
    this.dashboard
      .getSummary()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((s) => {
        this.summary.set(s);
        this.loading.set(false);
        if (s?.batchesExpiringIn30Days != null) {
          this.dashboard
            .getStockExpiryAlerts(30)
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe((rows) => this.stockAlerts.set(rows.slice(0, 8)));
        }
      });
  }

  private buildGreeting(): string {
    const h = new Date().getHours();
    if (h < 12) return 'Good morning';
    if (h < 18) return 'Good afternoon';
    return 'Good evening';
  }
}
