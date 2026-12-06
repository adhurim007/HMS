import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { FeedbackService, PageHeaderComponent } from '../../../shared/ui';
import { DiscountKind, DiscountStatus, FinanceService, InvoiceDiscount } from './finance.api';

/** Discounts above the requester's limit wait here for a manager to approve or reject them. */
@Component({
  selector: 'app-discount-requests-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, DecimalPipe, TranslatePipe, PageHeaderComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'finance.discounts.title' | t" [subtitle]="'finance.discounts.subtitle' | t" [count]="pendingOnly() ? items().length : null">
    <div class="btn-group btn-group-sm" role="group" [attr.aria-label]="'finance.discounts.title' | t">
      <button type="button" class="btn" [class.btn-primary]="pendingOnly()" [class.btn-outline-primary]="!pendingOnly()" (click)="setPending(true)">{{ 'finance.discounts.pending' | t }}</button>
      <button type="button" class="btn" [class.btn-primary]="!pendingOnly()" [class.btn-outline-primary]="pendingOnly()" (click)="setPending(false)">{{ 'finance.discounts.history' | t }}</button>
    </div>
  </hms-page-header>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  <div class="card">
    <div class="table-responsive">
      <table class="table table-sm align-middle mb-0">
        <thead class="table-light">
          <tr>
            <th scope="col">{{ 'finance.discounts.requested' | t }}</th>
            <th scope="col">{{ 'finance.discounts.invoice' | t }}</th>
            <th scope="col" class="text-end">{{ 'finance.discounts.invoiceTotal' | t }}</th>
            <th scope="col" class="text-end">{{ 'finance.discounts.discount' | t }}</th>
            <th scope="col">{{ 'finance.discounts.reason' | t }}</th>
            <th scope="col">{{ 'finance.discounts.status' | t }}</th>
            <th scope="col"><span class="visually-hidden">{{ 'common.actions' | t }}</span></th>
          </tr>
        </thead>
        <tbody>
          @for (d of items(); track d.id) {
            <tr>
              <td class="text-nowrap small">{{ d.requestedAt | date: 'dd.MM.yyyy HH:mm' }}<div class="text-muted">{{ d.requestedByName }}</div></td>
              <td>{{ d.invoiceNumber }}<div class="small text-muted">{{ d.patientName }}</div></td>
              <td class="text-end">{{ d.invoiceTotal | number: '1.2-2' }}</td>
              <td class="text-end text-nowrap fw-semibold">
                {{ d.amount | number: '1.2-2' }}
                <div class="small text-muted">{{ d.percent | number: '1.0-2' }}%@if (d.kind === kinds.Percent) { · {{ 'finance.discounts.percentKind' | t }} }</div>
              </td>
              <td class="small" style="max-width: 22rem">{{ d.reason }}</td>
              <td class="small">
                @switch (d.status) {
                  @case (statuses.Pending) { <span class="badge bg-warning-subtle text-warning">{{ 'finance.discounts.statusPending' | t }}</span> }
                  @case (statuses.Approved) { <span class="badge bg-success-subtle text-success">{{ 'finance.discounts.statusApproved' | t }}</span> }
                  @case (statuses.Rejected) { <span class="badge bg-danger-subtle text-danger">{{ 'finance.discounts.statusRejected' | t }}</span> }
                }
                @if (d.decidedByName) { <div class="text-muted">{{ d.decidedByName }} · {{ d.decidedAt | date: 'dd.MM HH:mm' }}</div> }
                @if (d.decisionNote) { <div class="text-muted fst-italic">{{ d.decisionNote }}</div> }
              </td>
              <td class="text-end" style="min-width: 15rem">
                @if (d.status === statuses.Pending) {
                  <input class="form-control form-control-sm mb-1" maxlength="500" [placeholder]="'finance.discounts.notePlaceholder' | t"
                         [attr.aria-label]="'finance.discounts.note' | t" [ngModel]="notes[d.id]" (ngModelChange)="notes[d.id] = $event" />
                  <div class="d-flex gap-1 justify-content-end">
                    <button type="button" class="btn btn-sm btn-success" [disabled]="busy() === d.id" (click)="decide(d, true)">{{ 'finance.discounts.approve' | t }}</button>
                    <button type="button" class="btn btn-sm btn-outline-danger" [disabled]="busy() === d.id" (click)="decide(d, false)">{{ 'finance.discounts.reject' | t }}</button>
                  </div>
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="7" class="text-center text-muted py-4">{{ (pendingOnly() ? 'finance.discounts.nonePending' : 'finance.discounts.none') | t }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  </div>
</div>
`,
})
export class DiscountRequestsPage implements OnInit {
  private readonly api = inject(FinanceService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);

  readonly kinds = DiscountKind;
  readonly statuses = DiscountStatus;
  readonly items = signal<InvoiceDiscount[]>([]);
  readonly pendingOnly = signal(true);
  readonly error = signal('');
  readonly busy = signal<number | null>(null);
  notes: Record<number, string> = {};

  ngOnInit(): void {
    this.load();
  }

  setPending(v: boolean): void {
    this.pendingOnly.set(v);
    this.load();
  }

  private load(): void {
    this.error.set('');
    this.api.discountRequests(this.pendingOnly()).subscribe({
      next: (d) => this.items.set(d),
      error: (e) => this.error.set(apiErrorMessage(e, this.i18n.t('common.error'))),
    });
  }

  decide(d: InvoiceDiscount, approve: boolean): void {
    const note = (this.notes[d.id] ?? '').trim();
    if (!approve && !note) {
      this.feedback.warning(this.i18n.t('finance.discounts.rejectNeedsNote'));
      return;
    }
    this.busy.set(d.id);
    this.api.decideDiscount(d.id, approve, note || null).subscribe({
      next: () => {
        this.busy.set(null);
        delete this.notes[d.id];
        this.feedback.success(this.i18n.t(approve ? 'finance.discounts.approved' : 'finance.discounts.rejected'));
        this.load();
      },
      error: (e) => {
        this.busy.set(null);
        this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error')));
        this.load();
      },
    });
  }
}
