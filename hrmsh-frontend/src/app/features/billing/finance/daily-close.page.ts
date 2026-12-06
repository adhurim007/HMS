import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { FeedbackService, PageHeaderComponent, StatCardComponent } from '../../../shared/ui';
import { DailyClose, FinanceService, todayIso } from './finance.api';

/**
 * The day's close: what was invoiced, discounted, credited, collected and spent, the cash shifts, and closing the day
 * (which locks its expenses). Also the accounting export (CSV) for any date range.
 */
@Component({
  selector: 'app-daily-close-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DatePipe, DecimalPipe, TranslatePipe, PageHeaderComponent, StatCardComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'finance.close.title' | t" [subtitle]="'finance.close.subtitle' | t">
    <a routerLink="/billing/expenses" class="btn btn-outline-secondary btn-sm">{{ 'menu.finance.expenses' | t }}</a>
    <a routerLink="/cash-register" class="btn btn-outline-secondary btn-sm">{{ 'finance.close.cashRegister' | t }}</a>
  </hms-page-header>

  <div class="d-flex flex-wrap align-items-end gap-2 mb-3">
    <div>
      <label class="form-label small mb-1" for="dc-date">{{ 'finance.date' | t }}</label>
      <input id="dc-date" type="date" class="form-control form-control-sm" [max]="today" [(ngModel)]="date" (change)="load()" />
    </div>
    <button type="button" class="btn btn-sm btn-light" (click)="shift(-1)" [attr.aria-label]="'finance.close.previousDay' | t">‹</button>
    <button type="button" class="btn btn-sm btn-light" (click)="shift(1)" [disabled]="date >= today" [attr.aria-label]="'finance.close.nextDay' | t">›</button>
    @if (d(); as s) {
      @if (s.closing) {
        <span class="badge bg-success-subtle text-success fs-6 ms-2"><i class="ri-lock-line me-1" aria-hidden="true"></i>{{ 'finance.close.closed' | t }}</span>
      } @else {
        <span class="badge bg-warning-subtle text-warning fs-6 ms-2">{{ 'finance.close.open' | t }}</span>
      }
    }
  </div>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  @if (d(); as s) {
    <div class="row g-3 mb-3">
      <div class="col-sm-6 col-xl-3"><hms-stat-card [label]="'finance.close.invoiced' | t" [value]="(s.invoicedTotal | number: '1.2-2') ?? ''" [note]="s.invoicesCount + ' ' + ('finance.close.invoices' | t)" icon="ri-file-list-3-line" /></div>
      <div class="col-sm-6 col-xl-3"><hms-stat-card [label]="'finance.close.netCollected' | t" [value]="(s.netCollected | number: '1.2-2') ?? ''" [note]="('finance.close.refunds' | t) + ': ' + (s.refundsTotal | number: '1.2-2')" icon="ri-hand-coin-line" /></div>
      <div class="col-sm-6 col-xl-3"><hms-stat-card [label]="'finance.close.expensesPaid' | t" [value]="(s.expensesPaidTotal | number: '1.2-2') ?? ''" [note]="s.expensesCount + ' ' + ('finance.expenses.records' | t)" icon="ri-wallet-3-line" /></div>
      <div class="col-sm-6 col-xl-3"><hms-stat-card [label]="'finance.close.netCashFlow' | t" [value]="(s.netCashFlow | number: '1.2-2') ?? ''" icon="ri-scales-3-line"
                                                     [chip]="s.netCashFlow < 0 ? ('finance.close.negative' | t) : null" chipTone="warning" /></div>
    </div>

    <div class="row g-3">
      <div class="col-lg-4">
        <div class="card h-100">
          <div class="card-header"><h6 class="mb-0">{{ 'finance.close.revenue' | t }}</h6></div>
          <table class="table table-sm mb-0">
            <tbody>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.invoiced' | t }} ({{ s.invoicesCount }})</th><td class="text-end">{{ s.invoicedTotal | number: '1.2-2' }}</td></tr>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.discounts' | t }} ({{ s.discountsCount }})</th><td class="text-end text-danger">−{{ s.discountsTotal | number: '1.2-2' }}</td></tr>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.creditNotes' | t }} ({{ s.creditNotesCount }})</th><td class="text-end text-danger">−{{ s.creditNotesTotal | number: '1.2-2' }}</td></tr>
            </tbody>
          </table>
        </div>
      </div>
      <div class="col-lg-4">
        <div class="card h-100">
          <div class="card-header"><h6 class="mb-0">{{ 'finance.close.collected' | t }}</h6></div>
          <table class="table table-sm mb-0">
            <tbody>
              @for (m of s.collectedByMethod; track m.key) {
                <tr><th scope="row" class="fw-normal">{{ m.key }} ({{ m.count }})</th><td class="text-end">{{ m.amount | number: '1.2-2' }}</td></tr>
              } @empty { <tr><td colspan="2" class="text-muted small">{{ 'finance.close.noPayments' | t }}</td></tr> }
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.refunds' | t }}</th><td class="text-end text-danger">−{{ s.refundsTotal | number: '1.2-2' }}</td></tr>
              <tr class="table-light"><th scope="row">{{ 'finance.close.netCollected' | t }}</th><td class="text-end fw-semibold">{{ s.netCollected | number: '1.2-2' }}</td></tr>
            </tbody>
          </table>
        </div>
      </div>
      <div class="col-lg-4">
        <div class="card h-100">
          <div class="card-header"><h6 class="mb-0">{{ 'finance.close.cash' | t }}</h6></div>
          <table class="table table-sm mb-0">
            <tbody>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.cashIn' | t }}</th><td class="text-end">{{ s.cashCollected | number: '1.2-2' }}</td></tr>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.cashOut' | t }}</th><td class="text-end text-danger">−{{ s.cashPaidOut | number: '1.2-2' }}</td></tr>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.sessions' | t }}</th><td class="text-end">{{ s.cashSessionsClosed }} / {{ s.cashSessionsClosed + s.cashSessionsOpen }}</td></tr>
              <tr><th scope="row" class="fw-normal">{{ 'finance.close.difference' | t }}</th>
                <td class="text-end" [class.text-danger]="s.cashDifference < 0" [class.text-success]="s.cashDifference > 0">{{ s.cashDifference | number: '1.2-2' }}</td></tr>
            </tbody>
          </table>
          @if (s.cashSessionsOpen > 0) {
            <div class="card-footer small text-warning"><i class="ri-error-warning-line me-1" aria-hidden="true"></i>{{ 'finance.close.openSessionsHint' | t }}</div>
          }
        </div>
      </div>

      <div class="col-lg-6">
        <div class="card">
          <div class="card-header"><h6 class="mb-0">{{ 'finance.expenses.byCategory' | t }}</h6></div>
          <ul class="list-group list-group-flush">
            @for (c of s.expensesByCategory; track c.key) {
              <li class="list-group-item d-flex justify-content-between py-2"><span>{{ c.key }} <span class="text-muted small">· {{ c.count }}</span></span><strong>{{ c.amount | number: '1.2-2' }}</strong></li>
            } @empty { <li class="list-group-item text-muted small">{{ 'finance.expenses.empty' | t }}</li> }
          </ul>
        </div>
      </div>

      <div class="col-lg-6">
        <div class="card">
          <div class="card-header"><h6 class="mb-0">{{ 'finance.close.closeDay' | t }}</h6></div>
          <div class="card-body">
            @if (s.closing; as c) {
              <p class="mb-1">{{ 'finance.close.closedBy' | t }} <strong>{{ c.closedByName }}</strong> · {{ c.closedAt | date: 'dd.MM.yyyy HH:mm' }}</p>
              @if (c.note) { <p class="text-muted small mb-2">{{ c.note }}</p> }
              <p class="small text-muted">{{ 'finance.close.lockedHint' | t }}</p>
              @if (canReopen) {
                <button type="button" class="btn btn-sm btn-outline-danger" [disabled]="busy()" (click)="reopen()">{{ 'finance.close.reopen' | t }}</button>
              }
            } @else {
              <p class="small text-muted">{{ 'finance.close.closeHint' | t }}</p>
              <label class="form-label" for="dc-note">{{ 'finance.close.note' | t }}</label>
              <textarea id="dc-note" class="form-control mb-2" rows="2" maxlength="1000" [(ngModel)]="note"></textarea>
              <button type="button" class="btn btn-primary" [disabled]="busy() || s.cashSessionsOpen > 0" (click)="close()">
                <i class="ri-lock-line me-1" aria-hidden="true"></i>{{ 'finance.close.closeDay' | t }}
              </button>
            }
          </div>
        </div>
      </div>
    </div>
  }

  <div class="card mt-3">
    <div class="card-header"><h6 class="mb-0">{{ 'finance.export.title' | t }}</h6></div>
    <div class="card-body">
      <p class="small text-muted">{{ 'finance.export.hint' | t }}</p>
      <div class="d-flex flex-wrap align-items-end gap-2">
        <div>
          <label class="form-label small mb-1" for="ex-from">{{ 'finance.from' | t }}</label>
          <input id="ex-from" type="date" class="form-control form-control-sm" [(ngModel)]="exportFrom" />
        </div>
        <div>
          <label class="form-label small mb-1" for="ex-to">{{ 'finance.to' | t }}</label>
          <input id="ex-to" type="date" class="form-control form-control-sm" [(ngModel)]="exportTo" />
        </div>
        <button type="button" class="btn btn-sm btn-outline-primary" [disabled]="busy()" (click)="exportCsv()">
          <i class="ri-download-2-line me-1" aria-hidden="true"></i>{{ 'finance.export.download' | t }}
        </button>
      </div>
    </div>
  </div>
</div>
`,
})
export class DailyClosePage implements OnInit {
  private readonly api = inject(FinanceService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);
  private readonly auth = inject(AuthService);

  readonly today = todayIso();
  readonly canReopen = ['SuperAdmin', 'HospitalAdmin'].some((r) => this.auth.hasRole(r));

  date = todayIso();
  note = '';
  exportFrom = todayIso().slice(0, 8) + '01';
  exportTo = todayIso();

  readonly d = signal<DailyClose | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);

  ngOnInit(): void {
    this.load();
  }

  private fail(e: unknown): string {
    return apiErrorMessage(e, this.i18n.t('common.error'));
  }

  load(): void {
    if (!this.date) return;
    this.error.set('');
    this.api.dailyClose(this.date).subscribe({ next: (d) => this.d.set(d), error: (e) => this.error.set(this.fail(e)) });
  }

  shift(days: number): void {
    const [y, m, dd] = this.date.split('-').map(Number);
    const next = new Date(y, m - 1, dd + days);
    const iso = `${next.getFullYear()}-${String(next.getMonth() + 1).padStart(2, '0')}-${String(next.getDate()).padStart(2, '0')}`;
    if (iso > this.today) return;
    this.date = iso;
    this.load();
  }

  async close(): Promise<void> {
    const ok = await this.feedback.confirm({
      title: this.i18n.t('finance.close.confirmTitle'),
      message: this.i18n.t('finance.close.confirmMessage'),
      confirmText: this.i18n.t('finance.close.closeDay'),
    });
    if (!ok) return;
    this.busy.set(true);
    this.api.closeDay(this.date, this.note.trim() || null).subscribe({
      next: (d) => {
        this.busy.set(false);
        this.note = '';
        this.d.set(d);
        this.feedback.success(this.i18n.t('finance.close.closedOk'));
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(this.fail(e));
      },
    });
  }

  async reopen(): Promise<void> {
    const ok = await this.feedback.confirm({
      title: this.i18n.t('finance.close.reopenTitle'),
      message: this.i18n.t('finance.close.reopenMessage'),
      confirmText: this.i18n.t('finance.close.reopen'),
      danger: true,
    });
    if (!ok) return;
    this.busy.set(true);
    this.api.reopenDay(this.date).subscribe({
      next: () => {
        this.busy.set(false);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(this.fail(e));
      },
    });
  }

  exportCsv(): void {
    if (!this.exportFrom || !this.exportTo) return;
    if (this.exportTo < this.exportFrom) {
      this.feedback.warning(this.i18n.t('finance.errors.range'));
      return;
    }
    this.busy.set(true);
    this.api.exportCsv(this.exportFrom, this.exportTo).subscribe({
      next: () => this.busy.set(false),
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(this.fail(e));
      },
    });
  }
}
