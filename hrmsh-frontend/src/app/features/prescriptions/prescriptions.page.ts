import { tr } from '../../core/i18n/i18n.service';
import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subject, debounceTime } from 'rxjs';
import { PdfService } from '../../core/services/pdf.service';
import { AuthService } from '../../core/services/auth.service';
import { InvoicePaymentsComponent } from '../billing/payments/invoice-payments.component';
import { apiErrorMessage } from '../../core/utils/api-error';
import { AllergiesService, AllergyConflict, DrugInteraction, safetyReportFrom } from '../allergies/allergies.api';
import { AllergyWarningsComponent } from '../allergies/allergy-warnings.component';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import {
  PrescriptionDto,
  PrescriptionListItemDto,
} from '../visits/visit-prescription.api';
import { VisitPrescriptionService } from '../visits/visit-prescription.service';

@Component({
    selector: 'app-prescriptions-page',
    imports: [CommonModule, FormsModule, AllergyWarningsComponent, TranslatePipe, InvoicePaymentsComponent],
    templateUrl: './prescriptions.page.html',
    styleUrl: './prescriptions.page.scss'
})
export class PrescriptionsPage implements OnInit {
  prescriptions: PrescriptionListItemDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = 10;

  search = '';
  statusFilter: number | null = null;
  fromFilter: string | null = null;
  toFilter: string | null = null;

  loading = false;

  // Selected for print
  selected: PrescriptionListItemDto | null = null;
  selectedDetails: PrescriptionDto | null = null;
  printLoading = false;
  dispensing = false;
  dispenseError = '';

  readonly statuses = [
    { value: null, label: tr('ui.allStatuses') },
    { value: 1, label: tr('ui.draft') },
    { value: 2, label: tr('ui.issued') },
    { value: 3, label: tr('ui.dispensed') },
    { value: 4, label: tr('ui.cancelled') },
  ];

  /** Quantity to hand out per prescription line (defaults to the prescribed quantity). */
  dispenseQty: Record<number, number> = {};
  notice = '';
  /** The invoice of the medicines just handed out, to be paid here. */
  payInvoiceId: number | null = null;
  /** As the API: doctors, nurses and reception only read. */
  readonly mayDispense = inject(AuthService).hasAnyRole('HospitalAdmin', 'Manager', 'Pharmacist');
  allergyConflicts: AllergyConflict[] = [];
  interactions: DrugInteraction[] = [];
  /** The pharmacist's reason for dispensing despite an allergy conflict or a major interaction. */
  safetyReason = '';
  private readonly allergies = inject(AllergiesService);
  private readonly i18n = inject(I18nService);

  private readonly search$ = new Subject<void>();
  private readonly destroyRef = inject(DestroyRef);
  private readonly pdf = inject(PdfService);

  constructor(private readonly service: VisitPrescriptionService) {}

  ngOnInit(): void {
    // Typing in the search box reloads once the user pauses, not on every keystroke.
    this.search$.pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.applyFilters());
    this.load();
  }

  onSearch(): void {
    this.search$.next();
  }

  load(): void {
    this.loading = true;
    this.service
      .getList({
        page: this.page,
        pageSize: this.pageSize,
        status: this.statusFilter,
        from: this.fromFilter,
        to: this.toFilter,
        search: this.search || null,
      })
      .subscribe({
        next: (res) => {
          this.loading = false;
          this.prescriptions = res.items ?? [];
          this.totalCount = res.totalCount ?? 0;
        },
        error: () => {
          this.loading = false;
          this.prescriptions = [];
          this.totalCount = 0;
        },
      });
  }

  applyFilters(): void {
    this.page = 1;
    this.load();
  }

  clearFilters(): void {
    this.search = '';
    this.statusFilter = null;
    this.fromFilter = null;
    this.toFilter = null;
    this.page = 1;
    this.load();
  }

  changePage(delta: number): void {
    const next = this.page + delta;
    if (next < 1) return;
    const maxPage = Math.max(1, Math.ceil(this.totalCount / this.pageSize));
    if (next > maxPage) return;
    this.page = next;
    this.load();
  }

  changePageSize(size: number): void {
    this.pageSize = size;
    this.page = 1;
    this.load();
  }

  openForPrint(p: PrescriptionListItemDto): void {
    this.selected = p;
    this.selectedDetails = null;
    this.printLoading = true;
    this.dispenseError = '';
    this.service.getByVisit(p.visitId).subscribe({
      next: (dto) => {
        this.printLoading = false;
        this.selectedDetails = dto;
        this.allergyConflicts = [];
        this.interactions = [];
        this.safetyReason = '';
        const ids = (dto?.items ?? []).map((i) => i.productId);
        if (dto && ids.length)
          this.allergies.safetyCheck(dto.patientId, ids, dto.id).subscribe({
            next: (r) => {
              this.allergyConflicts = r.allergyConflicts;
              this.interactions = r.interactions;
            },
            error: () => {},
          });
        this.dispenseQty = Object.fromEntries((dto?.items ?? []).map((i) => [i.id, i.quantity]));
      },
      error: () => {
        this.printLoading = false;
        this.selectedDetails = null;
      },
    });
  }

  closePrint(): void {
    this.selected = null;
    this.selectedDetails = null;
    this.dispensing = false;
    this.dispenseError = '';
  }

  /** Opens the printable A5 prescription (PDF) in a new tab. */
  print(): void {
    if (!this.selected) return;
    this.pdf.open(`Prescriptions/${this.selected.id}/pdf`).subscribe({
      error: (err) => (this.dispenseError = apiErrorMessage(err)),
    });
  }

  canDispense(): boolean {
    const s = this.selected?.status;
    return this.mayDispense && !!this.selectedDetails && s !== 3 && s !== 4;
  }

  /** The pharmacist confirms with a reason when there is an allergy conflict or a major interaction. */
  get needsSafetyReason(): boolean {
    return this.allergyConflicts.length > 0 || this.interactions.some((i) => i.needsReason);
  }

  dispenseTotal(): number {
    return Object.values(this.dispenseQty).reduce((t, q) => t + (Number(q) || 0), 0);
  }

  statusLabel(s: number): string {
    return this.statuses.find((x) => x.value === s)?.label ?? String(s);
  }

  statusClass(s: number): string {
    return s === 3 ? 'bg-success-subtle text-success' : s === 4 ? 'bg-danger-subtle text-danger' : s === 2 ? 'bg-info-subtle text-info' : 'bg-warning-subtle text-warning';
  }

  dispense(): void {
    if (!this.selected || !this.selectedDetails) return;
    const items = this.selectedDetails.items.map((i) => ({
      prescriptionItemId: i.id,
      quantity: Math.max(0, Math.min(i.quantity, Number(this.dispenseQty[i.id]) || 0)),
    }));
    if (!items.some((i) => i.quantity > 0)) {
      this.dispenseError = tr('ui.enterAQuantityForAtLeastOne');
      return;
    }
    if (this.needsSafetyReason && !this.safetyReason.trim()) {
      this.dispenseError = this.i18n.t('safety.dispenseReasonRequired');
      return;
    }
    if (!confirm(this.i18n.t('rx.confirmDispense', { count: items.reduce((t, i) => t + i.quantity, 0) }))) return;
    this.dispensing = true;
    this.dispenseError = '';

    this.service
      .dispense(this.selected.id, {
        items,
        safetyOverrideReason: this.needsSafetyReason ? this.safetyReason.trim() : null,
      })
      .subscribe({
        next: (invoiceId) => {
          this.dispensing = false;
          this.closePrint();
          this.notice = this.i18n.t('rx.dispensed');
          this.payInvoiceId = invoiceId || null;
          this.load();
        },
        error: (err) => {
          this.dispensing = false;
          const status = err?.status;
          const backendMessage = err?.error?.message as string | undefined;

          if (status === 403) {
            this.dispenseError = tr('rx.notAllowed');
          } else if (status === 409 && safetyReportFrom(err)) {
            const report = safetyReportFrom(err)!;
            this.allergyConflicts = report.allergyConflicts;
            this.interactions = report.interactions;
            this.dispenseError = backendMessage ?? '';
          } else if (status === 409 && backendMessage) {
            // Backend 409 is used for business conflicts like insufficient stock.
            this.dispenseError = backendMessage;
          } else {
            this.dispenseError = backendMessage || apiErrorMessage(err);
          }

        },
      });
  }
}

