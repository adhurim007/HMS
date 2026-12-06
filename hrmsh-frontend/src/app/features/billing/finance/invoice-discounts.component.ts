import { ChangeDetectionStrategy, Component, EventEmitter, Input, OnChanges, Output, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { FeedbackService } from '../../../shared/ui';
import { DiscountKind, DiscountLimit, DiscountStatus, FinanceService, InvoiceDiscount } from './finance.api';

/**
 * Discounts of one invoice: the list and a small form to give one. Within the user's limit it applies at once;
 * above it, it waits for a manager.
 */
@Component({
  selector: 'app-invoice-discounts',
  standalone: true,
  imports: [FormsModule, DatePipe, DecimalPipe, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="card mb-3">
      <div class="card-header d-flex align-items-center py-2">
        <h6 class="mb-0 flex-grow-1"><i class="ri-percent-line me-1" aria-hidden="true"></i>{{ 'finance.discounts.cardTitle' | t }}</h6>
        @if (canRequest && !formOpen() && !hasPending()) {
          <button type="button" class="btn btn-sm btn-soft-primary" (click)="open()"><i class="ri-add-line me-1" aria-hidden="true"></i>{{ 'finance.discounts.give' | t }}</button>
        }
      </div>
      <div class="card-body py-2">
        @if (formOpen()) {
          <form class="border rounded p-2 mb-2" (ngSubmit)="submit()" novalidate>
            <div class="row g-2 align-items-end">
              <div class="col-5 col-md-3">
                <label class="form-label small mb-1" for="dsc-kind">{{ 'finance.discounts.kind' | t }}</label>
                <select id="dsc-kind" class="form-select form-select-sm" name="kind" [ngModel]="kind()" (ngModelChange)="kind.set(+$event)">
                  <option [value]="kinds.Percent">%</option>
                  <option [value]="kinds.Amount">{{ 'finance.amount' | t }}</option>
                </select>
              </div>
              <div class="col-7 col-md-3">
                <label class="form-label small mb-1" for="dsc-value">{{ 'finance.discounts.value' | t }}</label>
                <input id="dsc-value" class="form-control form-control-sm text-end" name="value" inputmode="decimal" maxlength="12"
                       [ngModel]="value()" (ngModelChange)="value.set($event)" />
              </div>
              <div class="col-md-6 small">
                @if (preview() > 0) {
                  {{ 'finance.discounts.willBe' | t }} <strong>{{ preview() | number: '1.2-2' }}</strong> ({{ previewPercent() | number: '1.0-2' }}%)
                  @if (needsApproval()) {
                    <div class="text-warning">{{ 'finance.discounts.needsApproval' | t }}</div>
                  }
                }
              </div>
              <div class="col-12">
                <label class="form-label small mb-1" for="dsc-reason">{{ 'finance.discounts.reason' | t }} *</label>
                <input id="dsc-reason" class="form-control form-control-sm" name="reason" maxlength="500" [(ngModel)]="reason" />
              </div>
            </div>
            <div class="small text-muted mt-1">
              @if (limit(); as l) {
                @if (l.limitPercent === null) { {{ 'finance.discounts.noLimit' | t }} }
                @else { {{ 'finance.discounts.yourLimit' | t }}: {{ l.limitPercent | number: '1.0-2' }}% }
              }
            </div>
            @if (formError()) { <div class="text-danger small mt-1" role="alert">{{ formError() }}</div> }
            <div class="d-flex justify-content-end gap-2 mt-2">
              <button type="button" class="btn btn-sm btn-light" (click)="formOpen.set(false)">{{ 'common.cancel' | t }}</button>
              <button type="submit" class="btn btn-sm btn-primary" [disabled]="busy()">{{ (needsApproval() ? 'finance.discounts.sendForApproval' : 'finance.discounts.apply') | t }}</button>
            </div>
          </form>
        }
        @for (d of items(); track d.id) {
          <div class="d-flex align-items-start gap-2 py-1 border-bottom small">
            <div class="flex-grow-1">
              <div>{{ d.requestedAt | date: 'dd.MM.yyyy HH:mm' }} · {{ d.requestedByName }}</div>
              <div class="text-muted">{{ d.reason }}</div>
              @if (d.decisionNote && d.status !== statuses.Approved) { <div class="text-muted fst-italic">{{ d.decisionNote }}</div> }
            </div>
            @switch (d.status) {
              @case (statuses.Pending) { <span class="badge bg-warning-subtle text-warning">{{ 'finance.discounts.statusPending' | t }}</span> }
              @case (statuses.Approved) { <span class="badge bg-success-subtle text-success">{{ 'finance.discounts.statusApproved' | t }}</span> }
              @case (statuses.Rejected) { <span class="badge bg-danger-subtle text-danger">{{ 'finance.discounts.statusRejected' | t }}</span> }
            }
            <span class="fw-semibold text-nowrap" [class.text-danger]="d.status === statuses.Approved" [class.text-decoration-line-through]="d.status === statuses.Rejected">−{{ d.amount | number: '1.2-2' }}</span>
          </div>
        } @empty {
          @if (!formOpen()) { <div class="small text-muted">{{ 'finance.discounts.noneOnInvoice' | t }}</div> }
        }
      </div>
    </div>
  `,
})
export class InvoiceDiscountsComponent implements OnChanges {
  private readonly api = inject(FinanceService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);
  private readonly auth = inject(AuthService);

  @Input({ required: true }) invoiceId!: number;
  @Input() total = 0;
  @Input() paid = 0;
  @Output() readonly changed = new EventEmitter<void>();

  readonly kinds = DiscountKind;
  readonly statuses = DiscountStatus;
  readonly canRequest = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance', 'Reception'].some((r) => this.auth.hasRole(r));

  readonly items = signal<InvoiceDiscount[]>([]);
  readonly limit = signal<DiscountLimit | null>(null);
  readonly hasPending = computed(() => this.items().some((d) => d.status === DiscountStatus.Pending));
  readonly formOpen = signal(false);
  readonly busy = signal(false);
  readonly formError = signal('');
  readonly kind = signal<DiscountKind>(DiscountKind.Percent);
  readonly value = signal('');
  private readonly totalSig = signal(0);
  reason = '';

  private readonly numeric = computed(() => Number(String(this.value() ?? '').replace(',', '.')));
  readonly preview = computed(() => {
    const v = this.numeric();
    if (!Number.isFinite(v) || v <= 0) return 0;
    return this.kind() === DiscountKind.Percent ? Math.round(this.totalSig() * v) / 100 : Math.round(v * 100) / 100;
  });
  readonly previewPercent = computed(() => (this.totalSig() > 0 ? (this.preview() / this.totalSig()) * 100 : 100));
  readonly needsApproval = computed(() => {
    const l = this.limit();
    return !!l && l.limitPercent !== null && this.previewPercent() > l.limitPercent + 1e-9;
  });

  ngOnChanges(): void {
    this.totalSig.set(this.total ?? 0);
    this.load();
  }

  private load(): void {
    if (!this.invoiceId) return;
    this.api.invoiceDiscounts(this.invoiceId).subscribe({ next: (d) => this.items.set(d), error: () => this.items.set([]) });
  }

  open(): void {
    this.kind.set(DiscountKind.Percent);
    this.value.set('');
    this.reason = '';
    this.formError.set('');
    this.formOpen.set(true);
    this.api.myLimit(this.invoiceId).subscribe({ next: (l) => this.limit.set(l), error: () => this.limit.set(null) });
  }

  submit(): void {
    const v = this.numeric();
    const outstanding = Math.max(0, (this.total ?? 0) - (this.paid ?? 0));
    if (!Number.isFinite(v) || v <= 0) return this.formError.set(this.i18n.t('finance.errors.amount'));
    if (this.kind() === DiscountKind.Percent && v > 100) return this.formError.set(this.i18n.t('finance.errors.percent'));
    if (this.preview() > outstanding + 0.005) return this.formError.set(this.i18n.t('finance.errors.overOutstanding'));
    if (!this.reason.trim()) return this.formError.set(this.i18n.t('finance.errors.reason'));
    this.busy.set(true);
    this.formError.set('');
    this.api.requestDiscount({ invoiceId: this.invoiceId, kind: this.kind(), value: v, reason: this.reason.trim() }).subscribe({
      next: (d) => {
        this.busy.set(false);
        this.formOpen.set(false);
        this.feedback.success(this.i18n.t(d.status === DiscountStatus.Approved ? 'finance.discounts.appliedOk' : 'finance.discounts.sentOk'));
        this.load();
        this.changed.emit();
      },
      error: (e) => {
        this.busy.set(false);
        this.formError.set(apiErrorMessage(e, this.i18n.t('common.error')));
      },
    });
  }
}
