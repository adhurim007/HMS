import { ChangeDetectionStrategy, Component, EventEmitter, Input, OnChanges, Output, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { BillingService } from '../billing.service';
import { InvoicePaymentDto, InvoicePaymentsDto, PAYMENT_METHODS, paymentMethodLabel } from '../billing.api';
import { FeedbackService, StatusBadgeComponent } from '../../../shared/ui';
import { FIELD_ERRORS, applyServerErrors, localDay, notBlankValidator, notFutureValidator } from '../../../shared/forms/field-errors';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { tr } from '../../../core/i18n/i18n.service';
import { PdfService } from '../../../core/services/pdf.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

/** Everything about the money of one invoice: what is owed, taking a payment, and the payments so far (receipt, reversal). */
@Component({
  selector: 'app-invoice-payments',
  imports: [CommonModule, FormsModule, ReactiveFormsModule, RouterLink, FIELD_ERRORS, TranslatePipe, StatusBadgeComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (data(); as d) {
      <div class="card mb-3">
        <div class="card-header d-flex align-items-center gap-2">
          <h6 class="mb-0 flex-grow-1"><i class="ri-wallet-3-line me-1"></i>{{ 'pmt.title' | t }}</h6>
          <span class="hms-sub">{{ 'pmt.owes' | t }}</span>
          <strong class="fs-18 hms-num" [class.text-danger]="d.outstanding > 0" [class.text-success]="d.outstanding <= 0">{{ d.outstanding | number: '1.2-2' }} €</strong>
        </div>

        <div class="card-body">
          @if (lastPaymentId()) {
            <div class="alert alert-success py-2 d-flex justify-content-between align-items-center">
              <span><i class="ri-check-line me-1"></i>{{ 'ui.paymentRecorded' | t }}</span>
              <button type="button" class="btn btn-sm btn-success" (click)="receipt(lastPaymentId()!)"><i class="ri-printer-line me-1"></i>{{ 'ui.printReceipt' | t }}</button>
            </div>
          }

          @if (d.blockedReason) {
            <div class="text-muted">{{ d.blockedReason }}</div>
          } @else {
            @if (installment) {
              <div class="alert alert-info py-2">{{ 'pmt.installmentLeft' | t }}: <strong>{{ installment.remaining | number: '1.2-2' }} €</strong></div>
            } @else if (d.activePlanId) {
              <div class="alert alert-info py-2">{{ 'pmt.planNote' | t }}</div>
            }
            <form [formGroup]="form" (ngSubmit)="submit()">
              <div class="row g-3">
                <div class="col-12">
                  <span class="form-label d-block">{{ 'ui.paymentMethod' | t }}</span>
                  <div class="btn-group flex-wrap" role="group">
                    @for (m of methods; track m) {
                      <input type="radio" class="btn-check" noFieldError formControlName="method" [value]="m" [id]="uid + m" />
                      <label class="btn btn-outline-primary" [for]="uid + m">{{ label(m) }}</label>
                    }
                  </div>
                </div>
                @if (method() === 'Cash' && !d.hasOpenShift) {
                  <div class="col-12">
                    <div class="alert alert-warning py-2 mb-0"><i class="ri-alert-line me-1"></i>{{ 'pmt.noShift' | t }}
                      <a routerLink="/cash-register" class="alert-link">{{ 'pmt.openShift' | t }}</a></div>
                  </div>
                }
                <div class="col-sm-6 col-lg-4">
                  <label class="form-label" [for]="uid + 'amount'">{{ 'ui.amount' | t }} (€) *</label>
                  <div class="input-group">
                    <input [id]="uid + 'amount'" type="number" step="0.01" min="0.01" class="form-control" formControlName="amount" />
                    <button type="button" class="btn btn-light" (click)="payAll()">{{ 'pmt.all' | t }}</button>
                  </div>
                </div>
                <div class="col-sm-6 col-lg-4">
                  <label class="form-label" [for]="uid + 'date'">{{ 'ui.date' | t }} *</label>
                  <input [id]="uid + 'date'" type="date" class="form-control" formControlName="paymentDate" [min]="minDate()" [max]="today()" />
                </div>
                @if (method() === 'Cash') {
                  <div class="col-sm-6 col-lg-4">
                    <label class="form-label" [for]="uid + 'given'">{{ 'pmt.given' | t }}</label>
                    <input [id]="uid + 'given'" type="number" step="0.01" min="0" class="form-control" [ngModel]="given()" (ngModelChange)="given.set($event)" [ngModelOptions]="{ standalone: true }" />
                    @if (change() !== null) {
                      <div class="small mt-1" [class.text-danger]="change()! < 0" [class.text-success]="change()! >= 0">
                        {{ (change()! < 0 ? 'pmt.missing' : 'pmt.change') | t }}: <strong>{{ abs(change()!) | number: '1.2-2' }} €</strong>
                      </div>
                    }
                  </div>
                } @else {
                  <div class="col-sm-6 col-lg-4">
                    <label class="form-label" [for]="uid + 'ref'">{{ 'ui.reference' | t }}@if (method() === 'Bank Transfer') { * }</label>
                    <input [id]="uid + 'ref'" type="text" maxlength="200" class="form-control" formControlName="reference" />
                  </div>
                }
                <div class="col-12">
                  <button type="submit" class="btn btn-primary" [disabled]="saving() || (method() === 'Cash' && !d.hasOpenShift)">
                    <i class="ri-check-line me-1"></i>{{ (saving() ? 'ui.saving' : 'ui.recordPayment') | t }}
                  </button>
                </div>
              </div>
            </form>
          }
        </div>

        @if (d.payments.length) {
          <div class="table-responsive border-top">
            <table class="table align-middle mb-0">
              <thead><tr><th>{{ 'ui.date' | t }}</th><th>{{ 'ui.method' | t }}</th><th class="text-end">{{ 'ui.amount' | t }}</th><th></th></tr></thead>
              <tbody>
                @for (p of d.payments; track p.id) {
                  <tr>
                    <td>{{ p.paymentDate | date: 'dd.MM.yyyy HH:mm' }}<div class="hms-sub">{{ p.recordedBy }}</div></td>
                    <td>{{ label(p.method) }}
                      @if (p.isReversed) { <hms-status-badge tone="neutral">{{ 'pmt.reversed' | t }}</hms-status-badge> }
                      @if (p.reversesPaymentId) { <hms-status-badge tone="danger">{{ 'pmt.reversal' | t }}</hms-status-badge> }
                      @if (p.isRefund) { <hms-status-badge tone="danger">{{ 'pmt.refund' | t }}</hms-status-badge> }
                      @if (p.reversalReason || p.reference) { <div class="hms-sub">{{ p.reversalReason || p.reference }}</div> }
                    </td>
                    <td class="text-end hms-num fw-semibold" [class.text-danger]="p.amount < 0" [class.text-decoration-line-through]="p.isReversed">{{ p.amount | number: '1.2-2' }} €</td>
                    <td class="text-end text-nowrap">
                      @if (p.amount > 0 && !p.isReversed && !p.fromInsurer) {
                        <button type="button" class="btn btn-sm btn-light" (click)="receipt(p.id)" [title]="'ui.printReceipt' | t" [attr.aria-label]="'ui.printReceipt' | t"><i class="ri-printer-line"></i></button>
                      }
                      @if (p.canReverse) {
                        <button type="button" class="btn btn-sm btn-soft-danger ms-1" (click)="startReverse(p)"><i class="ri-arrow-go-back-line me-1"></i>{{ 'pmt.reverse' | t }}</button>
                      }
                    </td>
                  </tr>
                  @if (reversing()?.id === p.id) {
                    <tr><td colspan="4">
                      <label class="form-label" [for]="uid + 'why'">{{ 'pmt.reverseWhy' | t }} *</label>
                      <input [id]="uid + 'why'" class="form-control" maxlength="300" [ngModel]="reason()" (ngModelChange)="reason.set($event)" [placeholder]="'pmt.reversePh' | t" />
                      <div class="hms-sub my-2">{{ 'pmt.reverseNote' | t }}</div>
                      <button type="button" class="btn btn-sm btn-danger" [disabled]="saving() || !reason().trim()" (click)="reverse(p)">{{ 'pmt.reverseConfirm' | t }} {{ p.amount | number: '1.2-2' }} €</button>
                      <button type="button" class="btn btn-sm btn-light ms-2" (click)="reversing.set(null)">{{ 'ui.cancel' | t }}</button>
                    </td></tr>
                  }
                }
              </tbody>
            </table>
          </div>
        }
      </div>
    }
  `,
})
export class InvoicePaymentsComponent implements OnChanges {
  private static nextId = 1;
  private readonly billing = inject(BillingService);
  private readonly feedback = inject(FeedbackService);
  private readonly pdf = inject(PdfService);
  private readonly fb = inject(FormBuilder);

  @Input({ required: true }) invoiceId!: number;
  /** Pays this installment instead of the invoice as a whole. */
  @Input() installment: { id: number; remaining: number } | null = null;
  /** Fires after a payment or a reversal changed the invoice. */
  @Output() readonly changed = new EventEmitter<void>();

  readonly uid = 'pmt' + InvoicePaymentsComponent.nextId++ + '-';
  readonly methods = PAYMENT_METHODS;
  readonly label = paymentMethodLabel;
  readonly abs = Math.abs;
  readonly today = localDay;

  readonly data = signal<InvoicePaymentsDto | null>(null);
  readonly saving = signal(false);
  readonly lastPaymentId = signal<number | null>(null);
  readonly reversing = signal<InvoicePaymentDto | null>(null);
  readonly reason = signal('');
  readonly method = signal('Cash');
  readonly given = signal<number | null>(null);
  private readonly amount = signal(0);
  readonly change = computed(() => (this.given() ? Math.round((this.given()! - this.amount()) * 100) / 100 : null));
  readonly minDate = computed(() => this.data()?.invoiceDate?.slice(0, 10) ?? null);

  readonly form = this.fb.nonNullable.group({
    amount: [0, [Validators.required, Validators.min(0.01)]],
    method: ['Cash'],
    reference: [''],
    paymentDate: [localDay(), [Validators.required, notFutureValidator]],
  });

  constructor() {
    this.form.controls.method.valueChanges.subscribe((m) => {
      this.method.set(m);
      const ref = this.form.controls.reference;
      ref.setValidators(m === 'Bank Transfer' ? [Validators.required, notBlankValidator] : []);
      ref.updateValueAndValidity();
    });
    this.form.controls.amount.valueChanges.subscribe((a) => this.amount.set(Number(a) || 0));
  }

  ngOnChanges(): void {
    this.lastPaymentId.set(null);
    this.reversing.set(null);
    this.load();
  }

  load(): void {
    const id = this.invoiceId;
    this.billing.getInvoicePayments(id).subscribe({
      next: (d) => {
        if (id !== this.invoiceId) return;
        this.data.set(d);
        const max = this.max(d);
        this.form.controls.amount.setValidators([Validators.required, Validators.min(0.01), Validators.max(max)]);
        this.form.reset({ amount: max, method: this.method(), reference: '', paymentDate: localDay() });
        this.given.set(null);
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  private max(d: InvoicePaymentsDto): number {
    return this.installment ? Math.min(this.installment.remaining, d.outstanding) : d.outstanding;
  }

  payAll(): void {
    const d = this.data();
    if (d) this.form.controls.amount.setValue(this.max(d));
  }

  submit(): void {
    if (this.saving() || this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const body = { amount: Number(v.amount), method: v.method, reference: v.reference.trim() || null, paymentDate: v.paymentDate };
    this.saving.set(true);
    const save = this.installment
      ? this.billing.addInstallmentPayment({ installmentItemId: this.installment.id, ...body })
      : this.billing.addPayment({ invoiceId: this.invoiceId, ...body });
    save.subscribe({
      next: (p) => {
        this.saving.set(false);
        this.lastPaymentId.set(p.id);
        this.feedback.success(tr('ui.paymentRecorded'));
        this.load();
        this.changed.emit();
      },
      error: (e) => {
        this.saving.set(false);
        if (!applyServerErrors(this.form, e)) this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  startReverse(p: InvoicePaymentDto): void {
    this.reason.set('');
    this.reversing.set(p);
  }

  reverse(p: InvoicePaymentDto): void {
    this.saving.set(true);
    this.billing.reversePayment(p.id, this.reason().trim()).subscribe({
      next: () => {
        this.saving.set(false);
        this.reversing.set(null);
        this.lastPaymentId.set(null);
        this.feedback.success(tr('pmt.reversedOk'));
        this.load();
        this.changed.emit();
      },
      error: (e) => {
        this.saving.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  receipt(id: number): void {
    this.pdf.receipt(id).subscribe({ error: (e) => this.feedback.error(apiErrorMessage(e)) });
  }
}
