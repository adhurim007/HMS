import { ChangeDetectionStrategy, Component, EventEmitter, Input, OnChanges, Output, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PAYMENT_METHODS, paymentMethodLabel } from '../billing.api';
import { CreditNotesService, InvoiceCreditInfo } from './credit-notes.api';
import { DrawerComponent, FeedbackService } from '../../../shared/ui';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { AuthService } from '../../../core/services/auth.service';
import { PdfService } from '../../../core/services/pdf.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

interface LineChoice {
  invoiceItemId: number;
  description: string;
  unitPrice: number;
  remaining: number;
  selected: boolean;
  quantity: number;
}

/** Credit notes of one invoice: the list (with PDF) and a drawer to credit the whole invoice or chosen lines. */
@Component({
  selector: 'app-invoice-credit-notes',
  imports: [CommonModule, FormsModule, DrawerComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (info(); as i) {
      <div class="card mb-3">
        <div class="card-header d-flex align-items-center py-2">
          <h6 class="mb-0 flex-grow-1"><i class="ri-file-reduce-line me-1"></i>{{ 'cn.title' | t }}</h6>
          @if (canIssue && i.canCredit) {
            <button type="button" class="btn btn-sm btn-soft-danger" (click)="open()"><i class="ri-add-line me-1"></i>{{ 'cn.issue' | t }}</button>
          }
        </div>
        <div class="card-body py-2">
          @if (i.creditedAmount > 0) {
            <div class="small mb-2">
              {{ 'cn.original' | t }}: <strong>{{ i.originalAmount | number: '1.2-2' }}</strong> ·
              {{ 'cn.credited' | t }}: <strong class="text-danger">−{{ i.creditedAmount | number: '1.2-2' }}</strong> ·
              {{ 'cn.now' | t }}: <strong>{{ i.totalAmount | number: '1.2-2' }}</strong>
            </div>
          }
          @if (!i.canCredit && i.blockedReason && i.creditNotes.length === 0) {
            <div class="small text-muted">{{ i.blockedReason }}</div>
          }
          @if (i.creditNotes.length === 0 && i.canCredit) {
            <div class="small text-muted">{{ 'cn.none' | t }}</div>
          }
          @for (n of i.creditNotes; track n.id) {
            <div class="d-flex align-items-start gap-2 py-1 border-bottom">
              <div class="flex-grow-1 small">
                <div><strong>{{ n.number }}</strong> · {{ n.issuedAt | date: 'dd.MM.yyyy HH:mm' }} · {{ n.issuedByName }}</div>
                <div class="text-muted">{{ n.reason }}</div>
                @if (n.refundAmount > 0) {
                  <div class="text-danger">{{ 'cn.refunded' | t }}: {{ n.refundAmount | number: '1.2-2' }} ({{ label(n.refundMethod) }})</div>
                }
              </div>
              <span class="fw-semibold text-danger">−{{ n.amount | number: '1.2-2' }}</span>
              <button type="button" class="btn btn-sm btn-light" (click)="pdf(n.id)" [attr.aria-label]="'PDF ' + n.number"><i class="ri-printer-line"></i></button>
            </div>
          }
        </div>
      </div>

      <hms-drawer [open]="editing()" size="wide" [title]="'cn.issue' | t" [subtitle]="i.invoiceNumber" (closed)="editing.set(false)">
        <div class="btn-group w-100 mb-3" role="group">
          <input type="radio" class="btn-check" id="cn-full" [checked]="full()" (change)="full.set(true)" />
          <label class="btn btn-outline-secondary btn-sm" for="cn-full">{{ 'cn.full' | t }}</label>
          <input type="radio" class="btn-check" id="cn-part" [checked]="!full()" (change)="full.set(false)" />
          <label class="btn btn-outline-secondary btn-sm" for="cn-part">{{ 'cn.partial' | t }}</label>
        </div>

        @if (!full()) {
          <table class="table table-sm align-middle">
            <thead class="table-light"><tr><th></th><th>{{ 'cn.line' | t }}</th><th class="text-end">{{ 'cn.price' | t }}</th><th style="width:110px">{{ 'cn.qty' | t }}</th></tr></thead>
            <tbody>
              @for (l of lines(); track l.invoiceItemId) {
                <tr [class.text-muted]="l.remaining <= 0">
                  <td><input type="checkbox" class="form-check-input" [disabled]="l.remaining <= 0" [(ngModel)]="l.selected" (ngModelChange)="touch()" [attr.aria-label]="l.description" /></td>
                  <td>{{ l.description }} @if (l.remaining <= 0) { <span class="small">({{ 'cn.alreadyCredited' | t }})</span> }</td>
                  <td class="text-end">{{ l.unitPrice | number: '1.2-2' }}</td>
                  <td><input type="number" class="form-control form-control-sm" min="0.01" [max]="l.remaining" step="1" [disabled]="!l.selected" [(ngModel)]="l.quantity" (ngModelChange)="touch()" [attr.aria-label]="'cn.qty' | t" /></td>
                </tr>
              }
            </tbody>
          </table>
          <div class="row g-2 mb-3">
            <div class="col-8"><label class="form-label small" for="cn-free">{{ 'cn.freeLine' | t }}</label><input id="cn-free" class="form-control form-control-sm" maxlength="300" [(ngModel)]="freeDescription" [placeholder]="'cn.freePh' | t" /></div>
            <div class="col-4"><label class="form-label small" for="cn-free-amt">{{ 'cn.amount' | t }}</label><input id="cn-free-amt" type="number" step="0.01" min="0" class="form-control form-control-sm" [(ngModel)]="freeAmount" (ngModelChange)="touch()" /></div>
          </div>
        }

        <div class="mb-3">
          <label class="form-label" for="cn-reason">{{ 'cn.reason' | t }} *</label>
          <textarea id="cn-reason" class="form-control" rows="2" maxlength="500" [(ngModel)]="reason" [placeholder]="'cn.reasonPh' | t"></textarea>
        </div>

        <div class="border rounded p-2 bg-light">
          <div class="d-flex justify-content-between"><span>{{ 'cn.creditTotal' | t }}</span><strong class="text-danger">−{{ total() | number: '1.2-2' }}</strong></div>
          <div class="d-flex justify-content-between"><span>{{ 'cn.invoiceAfter' | t }}</span><strong>{{ (i.totalAmount - total()) | number: '1.2-2' }}</strong></div>
          @if (refund() > 0) {
            <div class="d-flex justify-content-between align-items-center mt-1 text-danger">
              <span>{{ 'cn.refundToPatient' | t }}</span><strong>{{ refund() | number: '1.2-2' }}</strong>
            </div>
            <div class="mt-2">
              <label class="form-label small" for="cn-method">{{ 'cn.refundMethod' | t }}</label>
              <select id="cn-method" class="form-select form-select-sm" [(ngModel)]="refundMethod">
                @for (m of methods; track m) { <option [ngValue]="m">{{ label(m) }}</option> }
              </select>
            </div>
          }
          @if (total() > 0 && total() === i.totalAmount) {
            <div class="small text-muted mt-1">{{ 'cn.releaseNote' | t }}</div>
          }
          @if (total() > i.totalAmount) {
            <div class="small text-danger mt-1">{{ 'cn.tooMuch' | t }}</div>
          }
        </div>

        <div drawer-footer class="d-flex gap-2 w-100">
          <button type="button" class="btn btn-light ms-auto" (click)="editing.set(false)">{{ 'common.close' | t }}</button>
          <button type="button" class="btn btn-danger" (click)="issue()" [disabled]="busy() || !reason.trim() || total() <= 0 || total() > i.totalAmount">
            {{ 'cn.issue' | t }}
          </button>
        </div>
      </hms-drawer>
    }
  `,
})
export class InvoiceCreditNotesComponent implements OnChanges {
  private readonly api = inject(CreditNotesService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly pdfService = inject(PdfService);

  @Input({ required: true }) invoiceId!: number;
  /** Fires after a credit note changed the invoice, so the page reloads totals and payments. */
  @Output() readonly changed = new EventEmitter<void>();

  readonly canIssue = ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Manager'].some((r) => inject(AuthService).hasRole(r));
  readonly methods = PAYMENT_METHODS;
  readonly label = paymentMethodLabel;
  readonly info = signal<InvoiceCreditInfo | null>(null);
  readonly editing = signal(false);
  readonly full = signal(true);
  readonly busy = signal(false);
  readonly lines = signal<LineChoice[]>([]);
  private readonly version = signal(0);

  reason = '';
  refundMethod = 'Cash';
  freeDescription = '';
  freeAmount: number | null = null;

  readonly total = computed(() => {
    this.version();
    const i = this.info();
    if (!i) return 0;
    if (this.full()) return i.totalAmount;
    const fromLines = this.lines()
      .filter((l) => l.selected && l.quantity > 0)
      .reduce((s, l) => s + (l.quantity === this.itemQty(l.invoiceItemId) ? this.itemTotal(l.invoiceItemId) : Math.round(l.unitPrice * l.quantity * 100) / 100), 0);
    return Math.round((fromLines + (this.freeAmount && this.freeAmount > 0 ? this.freeAmount : 0)) * 100) / 100;
  });

  readonly refund = computed(() => {
    const i = this.info();
    return i ? Math.max(0, Math.round((i.paidAmount - (i.totalAmount - this.total())) * 100) / 100) : 0;
  });

  ngOnChanges(): void {
    if (this.invoiceId) this.load();
  }

  private itemQty(id: number): number {
    return this.info()?.items.find((x) => x.invoiceItemId === id)?.quantity ?? 0;
  }

  private itemTotal(id: number): number {
    return this.info()?.items.find((x) => x.invoiceItemId === id)?.lineTotal ?? 0;
  }

  touch(): void {
    this.version.update((v) => v + 1);
  }

  load(): void {
    this.api.info(this.invoiceId).subscribe({
      next: (i) => this.info.set(i),
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  open(): void {
    const i = this.info();
    if (!i) return;
    this.lines.set(i.items.map((x) => ({
      invoiceItemId: x.invoiceItemId, description: x.description, unitPrice: x.unitPrice,
      remaining: x.remainingQuantity, selected: false, quantity: x.remainingQuantity,
    })));
    this.full.set(true);
    this.reason = '';
    this.refundMethod = 'Cash';
    this.freeDescription = '';
    this.freeAmount = null;
    this.editing.set(true);
  }

  async issue(): Promise<void> {
    const i = this.info();
    if (!i) return;
    const ok = await this.feedback.confirm({
      title: `${this.i18n.t('cn.confirmTitle')} −${this.total().toFixed(2)}?`,
      message: this.refund() > 0 ? `${this.i18n.t('cn.confirmRefund')} ${this.refund().toFixed(2)} (${this.label(this.refundMethod)}).` : this.i18n.t('cn.confirmText'),
      danger: true,
      confirmText: this.i18n.t('cn.issue'),
    });
    if (!ok) return;

    const lines = this.full()
      ? null
      : [
          ...this.lines().filter((l) => l.selected && l.quantity > 0).map((l) => ({ invoiceItemId: l.invoiceItemId, quantity: l.quantity })),
          ...(this.freeAmount && this.freeAmount > 0 ? [{ description: this.freeDescription.trim() || this.i18n.t('cn.discount'), amount: this.freeAmount }] : []),
        ];
    this.busy.set(true);
    this.api.issue(i.invoiceId, { reason: this.reason.trim(), fullCredit: this.full(), lines, refundMethod: this.refund() > 0 ? this.refundMethod : null }).subscribe({
      next: (n) => {
        this.busy.set(false);
        this.editing.set(false);
        this.feedback.success(`${this.i18n.t('cn.issued')}: ${n.number}`);
        this.load();
        this.changed.emit();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  pdf(id: number): void {
    this.pdfService.open(`credit-notes/${id}/pdf`).subscribe({ error: (e) => this.feedback.error(apiErrorMessage(e)) });
  }
}
