import { ChangeDetectionStrategy, Component, DestroyRef, EventEmitter, Input, OnChanges, Output, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { CLAIM_STATUS_META, ClaimStatus, InsuranceService, InvoiceInsuranceDto, PatientInsuranceDto } from './insurance.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/**
 * Insurance panel of an invoice: shows the patient / insurer split and lets the cashier apply
 * (or remove) one of the patient's valid policies while the claim is still a draft.
 */
@Component({
    selector: 'app-invoice-insurance',
    imports: [CommonModule, FormsModule, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <div class="border rounded p-3 mb-3">
      <div class="d-flex align-items-center mb-2">
        <h6 class="mb-0 flex-grow-1"><i class="ri-shield-cross-line me-1"></i>{{ 'ui.insurance' | t }}</h6>
        @if (data()?.claim; as c) {
          <span class="badge" [ngClass]="meta[c.status].css">{{ c.claimNumber }} · {{ meta[c.status].label }}</span>
        }
      </div>
      @if (error()) { <div class="alert alert-danger py-1 small mb-2">{{ error() }}</div> }

      @if (data(); as d) {
        <div class="row text-center g-2 mb-2">
          <div class="col-4"><div class="small text-muted">{{ 'ui.total' | t }}</div><div class="fw-semibold">{{ d.totalAmount | number: '1.2-2' }} €</div></div>
          <div class="col-4"><div class="small text-muted">{{ 'ui.insurerPays' | t }}</div><div class="fw-semibold text-primary">{{ d.insurerAmount | number: '1.2-2' }} €</div>
            <div class="small text-muted">{{ 'ui.paidLc' | t }} {{ d.insurerPaid | number: '1.2-2' }}</div></div>
          <div class="col-4"><div class="small text-muted">{{ 'ui.patientPays' | t }}</div><div class="fw-semibold">{{ d.patientAmount | number: '1.2-2' }} €</div>
            <div class="small" [class.text-success]="d.patientPaid >= d.patientAmount" [class.text-muted]="d.patientPaid < d.patientAmount">{{ 'ui.paidLc' | t }} {{ d.patientPaid | number: '1.2-2' }}</div></div>
        </div>
        @if (d.policyLabel) { <div class="small text-muted mb-2">{{ 'ui.policy' | t }}: {{ d.policyLabel }}</div> }

        @if (editable()) {
          @if (validPolicies().length) {
            <div class="d-flex gap-2">
              <select class="form-select form-select-sm" [(ngModel)]="policyId" [attr.aria-label]="'ui.policy' | t">
                <option [ngValue]="null">{{ 'ui.noInsurancePatientPaysAll' | t }}</option>
                @for (p of validPolicies(); track p.id) {
                  <option [ngValue]="p.id">{{ p.insurerName }} · {{ p.planName }} · {{ p.policyNumber }}</option>
                }
              </select>
              <button type="button" class="btn btn-sm btn-primary text-nowrap" (click)="apply()" [disabled]="busy()">{{ 'ui.apply' | t }}</button>
            </div>
          } @else {
            <p class="small text-muted mb-0">{{ 'ui.thePatientHasNoPolicyValidToday' | t }}</p>
          }
        } @else if (d.claim) {
          <p class="small text-muted mb-0">{{ 'ui.theClaimHasBeenSubmittedToThe' | t }}</p>
        }
      }
    </div>
  `
})
export class InvoiceInsuranceComponent implements OnChanges {
  @Input({ required: true }) invoiceId!: number;
  @Input({ required: true }) patientId!: number;
  @Output() changed = new EventEmitter<InvoiceInsuranceDto>();
  /** Emitted whenever the split is known (on load and after applying), so the payment form can default to the patient's share. */
  @Output() coverage = new EventEmitter<InvoiceInsuranceDto>();

  private readonly service = inject(InsuranceService);
  private readonly destroyRef = inject(DestroyRef);

  readonly meta = CLAIM_STATUS_META;
  readonly data = signal<InvoiceInsuranceDto | null>(null);
  readonly policies = signal<PatientInsuranceDto[]>([]);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  policyId: number | null = null;

  readonly validPolicies = computed(() => this.policies().filter((p) => p.isValidToday));
  readonly editable = computed(() => {
    const c = this.data()?.claim;
    return !c || c.status === ClaimStatus.Draft;
  });

  ngOnChanges(): void {
    if (!this.invoiceId) return;
    this.service.invoiceCoverage(this.invoiceId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((d) => {
      this.data.set(d);
      this.coverage.emit(d);
      this.policyId = d.patientInsuranceId ?? null;
    });
    this.service.policies(this.patientId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((p) => {
      this.policies.set(p);
      if (this.policyId === null && !this.data()?.patientInsuranceId) {
        this.policyId = p.find((x) => x.isPrimary && x.isValidToday)?.id ?? null;
      }
    });
  }

  apply(): void {
    this.busy.set(true);
    this.error.set(null);
    this.service
      .apply(this.invoiceId, this.policyId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (d) => {
          this.busy.set(false);
          this.data.set(d);
          this.coverage.emit(d);
          this.changed.emit(d);
        },
        error: (err) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(err));
        },
      });
  }
}
