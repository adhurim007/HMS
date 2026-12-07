import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Subscription, timer } from 'rxjs';
import { switchMap, catchError } from 'rxjs/operators';
import { of } from 'rxjs';
import { CriticalAlertsService, LabCriticalAlertDto, CRITICAL_ALERT_ROLES } from './critical-alerts.service';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/**
 * Red bar above every page while a critical laboratory value waits: the doctor's own, or for the laboratory
 * the ones nobody confirmed in time. Checked every minute (only while the tab is visible) and cannot be dismissed:
 * it goes away once the value is confirmed.
 */
@Component({
  selector: 'hms-critical-alert-banner',
  imports: [RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .crit-bar { background: var(--vz-danger); color: #fff; border-radius: 8px; padding: 8px 12px; margin-bottom: 12px;
      display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .crit-bar a { color: #fff; }
    .crit-pulse { animation: crit-pulse 1.6s ease-in-out infinite; }
    @keyframes crit-pulse { 50% { opacity: .45; } }
    @media (prefers-reduced-motion: reduce) { .crit-pulse { animation: none; } }
  `],
  template: `
    @if (alerts().length) {
      <div class="crit-bar" role="alert" aria-live="assertive">
        <i class="ri-alarm-warning-fill fs-18 crit-pulse" aria-hidden="true"></i>
        <span class="fw-semibold">{{ 'critical.banner' | t: { count: alerts().length } }}</span>
        <span class="small">
          {{ first().patientName }} · {{ first().testName }} <strong>{{ first().value }}{{ first().unit ? ' ' + first().unit : '' }}</strong>
          @if (first().needsCall && !first().isMine) { · {{ 'critical.needsCall' | t }} }
        </span>
        <span class="flex-grow-1"></span>
        <a routerLink="/diagnostics/critical-values" class="btn btn-sm btn-light text-danger fw-semibold">{{ 'critical.open' | t }}</a>
      </div>
    }
  `,
})
export class CriticalAlertBannerComponent implements OnInit {
  private readonly service = inject(CriticalAlertsService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly alerts = signal<LabCriticalAlertDto[]>([]);
  private sub?: Subscription;

  first(): LabCriticalAlertDto {
    return this.alerts()[0];
  }

  ngOnInit(): void {
    if (!CRITICAL_ALERT_ROLES.some((r) => this.auth.hasRole(r))) return;
    this.sub = timer(0, 60_000)
      .pipe(switchMap(() => (document.hidden ? of(null) : this.service.mine().pipe(catchError(() => of(null))))))
      .subscribe((list) => {
        if (list) this.alerts.set(list);
      });
    const onVisible = () => {
      if (!document.hidden) this.refresh();
    };
    document.addEventListener('visibilitychange', onVisible);
    window.addEventListener('hms:critical-alerts-changed', onVisible);
    this.destroyRef.onDestroy(() => {
      this.sub?.unsubscribe();
      document.removeEventListener('visibilitychange', onVisible);
      window.removeEventListener('hms:critical-alerts-changed', onVisible);
    });
  }

  refresh(): void {
    this.service.mine().subscribe({ next: (l) => this.alerts.set(l), error: () => {} });
  }
}
