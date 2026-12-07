import { FIELD_ERRORS, localDay, notPastValidator } from '../../shared/forms/field-errors';
import { DrawerComponent, FeedbackService, PageHeaderComponent, StatCardComponent, StatusBadgeComponent } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { BillingService } from '../billing/billing.service';
import { InvoicePaymentsComponent } from '../billing/payments/invoice-payments.component';
import { PatientsService } from './patients.service';
import { PatientDto } from './patients.api';
import {
  InstallmentItemDto,
  InstallmentPlanDto,
  InvoiceListDto,
  PaymentHistoryRowDto,
  invoiceStatusKey,
  invoiceTone,
  paymentMethodLabel,
} from '../billing/billing.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

@Component({
    selector: 'app-patient-billing-page',
    imports: [CommonModule, RouterLink, FormsModule, ReactiveFormsModule, FIELD_ERRORS, TranslatePipe, DrawerComponent, InvoicePaymentsComponent, PageHeaderComponent, StatCardComponent, StatusBadgeComponent],
    templateUrl: './patient-billing.page.html',
    styleUrl: './patient-billing.page.scss'
})
export class PatientBillingPage implements OnInit {
  readonly invTone = invoiceTone;
  readonly invKey = invoiceStatusKey;
  readonly methodLabel = paymentMethodLabel;
  readonly today = localDay;
  patientId!: number;
  patient: PatientDto | null = null;

  invoices: InvoiceListDto[] = [];
  totalInvoicesAmount = 0;
  totalPaidAmount = 0;
  outstandingAmount = 0;
  loading = false;
  saving = false;

  installmentPlans: InstallmentPlanDto[] = [];
  paymentHistoryRows: PaymentHistoryRowDto[] = [];

  /** Payment drawer: an invoice, or one installment of it. */
  paying: { invoiceId: number; title: string; installment: { id: number; remaining: number } | null } | null = null;

  /** Installment plan drawer. */
  planFor: { invoice: InvoiceListDto; remaining: number } | null = null;
  installmentForm = this.fb.nonNullable.group({
    installmentsCount: [3, [Validators.required, Validators.min(2), Validators.max(24)]],
    firstDueDate: ['', [Validators.required, notPastValidator]],
  });

  /** Plan being cancelled. */
  cancelling: InstallmentPlanDto | null = null;
  cancelReason = '';

  constructor(
    private readonly route: ActivatedRoute,
    private readonly billing: BillingService,
    private readonly patientsService: PatientsService,
    private readonly fb: FormBuilder,
    private readonly feedback: FeedbackService,
  ) {}

  ngOnInit(): void {
    this.patientId = Number(this.route.snapshot.paramMap.get('id'));
    if (!this.patientId) return;
    this.patientsService.getPatient(this.patientId).subscribe({ next: (p) => (this.patient = p) });
    this.reload();
  }

  reload(): void {
    this.loadInvoices();
    this.billing.getPatientPaymentHistory(this.patientId).subscribe({
      next: (h) => {
        this.installmentPlans = h.installmentPlans ?? [];
        this.paymentHistoryRows = h.payments ?? [];
      },
    });
  }

  private loadInvoices(): void {
    this.loading = true;
    this.billing
      .getInvoices({ patientId: this.patientId, status: null, from: null, to: null, page: 1, pageSize: 100, sortBy: 'InvoiceDate', sortDescending: true })
      .subscribe({
        next: (res) => {
          this.loading = false;
          this.invoices = res.items;
          this.totalInvoicesAmount = res.items.reduce((s, i) => s + i.totalAmount, 0);
          this.totalPaidAmount = res.items.reduce((s, i) => s + i.paidAmount, 0);
          this.outstandingAmount = this.totalInvoicesAmount - this.totalPaidAmount;
        },
        error: () => (this.loading = false),
      });
  }

  getOutstanding(inv: InvoiceListDto): number {
    return Math.max(0, inv.totalAmount - inv.paidAmount);
  }

  invoiceNumber(id: number): string {
    return this.invoices.find((i) => i.id === id)?.invoiceNumber ?? '#' + id;
  }

  isPlan(plan: InstallmentPlanDto, name: 'Active' | 'Completed' | 'Cancelled'): boolean {
    return plan.status === name || plan.status === { Active: 1, Completed: 2, Cancelled: 3 }[name];
  }

  hasActivePlan(invoiceId: number): boolean {
    return this.installmentPlans.some((p) => p.invoiceId === invoiceId && this.isPlan(p, 'Active'));
  }

  planPaid(plan: InstallmentPlanDto): number {
    return plan.items.reduce((s, i) => s + i.paidAmount, 0);
  }

  isOverdue(plan: InstallmentPlanDto, item: InstallmentItemDto): boolean {
    return this.isPlan(plan, 'Active') && item.remainingAmount > 0 && item.dueDate.slice(0, 10) < localDay();
  }

  // ── payments ──

  openPayment(inv: InvoiceListDto): void {
    this.paying = { invoiceId: inv.id, title: inv.invoiceNumber, installment: null };
  }

  openInstallmentPayment(plan: InstallmentPlanDto, item: InstallmentItemDto): void {
    this.paying = { invoiceId: plan.invoiceId, title: this.invoiceNumber(plan.invoiceId), installment: { id: item.id, remaining: item.remainingAmount } };
  }

  onPaid(): void {
    // A paid installment is done; further payments go through its row or the invoice.
    if (this.paying?.installment) this.paying = null;
    this.reload();
  }

  // ── installment plans ──

  openInstallmentPlan(inv: InvoiceListDto): void {
    // The server knows what the patient owes without the insurer's share.
    this.billing.getInvoicePayments(inv.id).subscribe({
      next: (d) => {
        if (d.blockedReason) {
          this.feedback.warning(d.blockedReason);
          return;
        }
        this.installmentForm.reset({ installmentsCount: 3, firstDueDate: localDay() });
        this.planFor = { invoice: inv, remaining: d.outstanding };
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  /** The installments as they will be made: equal amounts, one a month; the last one takes the rounding. */
  planPreview(): { dueDate: string; amount: number }[] {
    const { installmentsCount, firstDueDate } = this.installmentForm.getRawValue();
    const count = Number(installmentsCount);
    if (!this.planFor || this.installmentForm.invalid || !Number.isInteger(count)) return [];
    const cents = Math.round(this.planFor.remaining * 100);
    const base = Math.floor(cents / count);
    const [y, m, d] = firstDueDate.split('-').map(Number);
    return Array.from({ length: count }, (_, i) => {
      const lastDay = new Date(y, m + i, 0).getDate();   // month is 1-based, so this is the last day of the i-th month
      const due = new Date(y, m - 1 + i, Math.min(d, lastDay));
      return { dueDate: localDay(due), amount: (i === count - 1 ? cents - base * (count - 1) : base) / 100 };
    });
  }

  submitInstallmentPlan(): void {
    const items = this.planPreview();
    if (!this.planFor || this.saving || !items.length) {
      this.installmentForm.markAllAsTouched();
      return;
    }
    this.saving = true;
    this.billing.createInstallmentPlan({ invoiceId: this.planFor.invoice.id, startDate: localDay(), items }).subscribe({
      next: () => {
        this.saving = false;
        this.planFor = null;
        this.feedback.success(tr('pmt.planCreated'));
        this.reload();
      },
      error: (e) => {
        this.saving = false;
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  startCancelPlan(plan: InstallmentPlanDto): void {
    this.cancelReason = '';
    this.cancelling = plan;
  }

  cancelPlan(): void {
    if (!this.cancelling || this.saving || !this.cancelReason.trim()) return;
    this.saving = true;
    this.billing.cancelInstallmentPlan(this.cancelling.id, this.cancelReason.trim()).subscribe({
      next: () => {
        this.saving = false;
        this.cancelling = null;
        this.feedback.success(tr('pmt.planCancelled'));
        this.reload();
      },
      error: (e) => {
        this.saving = false;
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }
}
