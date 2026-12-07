import { tr } from '../../core/i18n/i18n.service';
import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PharmacyService } from './pharmacy.service';
import { ProductListDto } from './pharmacy.api';
import { PatientsService } from '../patients/patients.service';
import { PatientDto } from '../patients/patients.api';
import { InvoiceDto } from '../billing/billing.api';
import { AllergiesService, AllergyConflict, DrugInteraction, safetyReportFrom } from '../allergies/allergies.api';
import { AllergyWarningsComponent } from '../allergies/allergy-warnings.component';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { BarcodeScanComponent } from '../../shared/barcode-scan.component';
import { StockFlowService } from './stock-flow.api';
import { InvoicePaymentsComponent } from '../billing/payments/invoice-payments.component';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
    selector: 'app-pharmacy-sales-page',
    imports: [CommonModule, FormsModule, AllergyWarningsComponent, TranslatePipe, BarcodeScanComponent, InvoicePaymentsComponent],
    templateUrl: './sales.page.html',
    styleUrl: './sales.page.scss'
})
export class PharmacySalesPage implements OnInit {
  products: ProductListDto[] = [];

  loadingProducts = false;
  submitting = false;
  error = '';

  // Patient selection (by MRN)
  patientMrn = '';
  patientLoading = false;
  patient: PatientDto | null = null;
  patientId: number | null = null;

  // Sales line draft
  draftProductId: number | null = null;
  draftQuantity = 1;
  lines: { productId: number; quantity: number }[] = [];

  createdInvoice: InvoiceDto | null = null;

  /** Allergy conflicts and interactions of the cart with the patient's allergies and current therapy. */
  allergyConflicts: AllergyConflict[] = [];
  interactions: DrugInteraction[] = [];
  safetyReason = '';

  constructor(
    private readonly pharmacy: PharmacyService,
    private readonly patients: PatientsService,
    private readonly allergies: AllergiesService,
    private readonly i18n: I18nService,
    private readonly stockFlow: StockFlowService,
  ) {}

  get needsSafetyReason(): boolean {
    return this.allergyConflicts.length > 0 || this.interactions.some((i) => i.needsReason);
  }

  /** Re-checks the cart whenever the patient or the lines change. */
  private checkSafety(): void {
    const ids = [...new Set(this.lines.map((l) => l.productId))];
    if (this.patientId == null || ids.length === 0) {
      this.allergyConflicts = [];
      this.interactions = [];
      return;
    }
    this.allergies.safetyCheck(this.patientId, ids).subscribe({
      next: (r) => {
        this.allergyConflicts = r.allergyConflicts;
        this.interactions = r.interactions;
      },
      error: () => {},
    });
  }

  ngOnInit(): void {
    this.loadProducts();
  }

  loadProducts(): void {
    this.loadingProducts = true;
    this.pharmacy
      .getProducts({
        page: 1,
        pageSize: 500,
        search: null,
        isActive: true,
        sortBy: 'Name',
        sortDescending: false,
      })
      .subscribe({
        next: (res) => {
          this.products = res.items ?? [];
          this.loadingProducts = false;
        },
        error: () => {
          this.products = [];
          this.loadingProducts = false;
        },
      });
  }

  loadPatient(): void {
    this.error = '';
    this.patient = null;
    this.patientId = null;

    const mrn = this.patientMrn?.trim();
    if (!mrn) {
      this.error = tr('ui.enterPatientMrn');
      return;
    }

    this.patientLoading = true;
    this.patients.getPatientByMrn(mrn).subscribe({
      next: (p) => {
        this.patient = p;
        this.patientId = p.id;
        this.patientLoading = false;
        this.checkSafety();
      },
      error: (err) => {
        this.patient = null;
        this.patientId = null;
        this.patientLoading = false;
        this.error =
          apiErrorMessage(err);
      },
    });
  }

  addLine(): void {
    this.error = '';
    if (this.patientId == null) {
      this.error = tr('ui.loadAPatientFirst');
      return;
    }
    if (this.draftProductId == null) {
      this.error = tr('ui.selectAProduct');
      return;
    }
    if (this.draftQuantity <= 0) {
      this.error = tr('ui.quantityMustBeGreaterThan0');
      return;
    }

    this.lines.push({
      productId: this.draftProductId,
      quantity: Number(this.draftQuantity),
    });

    this.draftProductId = null;
    this.draftQuantity = 1;
    this.checkSafety();
  }

  /** A scanned package adds one of the product to the cart (or one more to its line). */
  onScan(code: string): void {
    this.error = '';
    if (this.patientId == null) {
      this.error = this.i18n.t('barcode.patientFirst');
      return;
    }
    this.stockFlow.scan(code).subscribe({
      next: (p) => {
        if (!p.isActive) {
          this.error = this.i18n.t('barcode.inactive');
          return;
        }
        if (!this.products.some((x) => x.id === p.id)) {
          this.products = [...this.products, { id: p.id, code: p.code, name: p.name, unit: p.unit, defaultSalePrice: p.defaultSalePrice, isActive: true, onHand: p.inFacility }];
        }
        const line = this.lines.find((l) => l.productId === p.id);
        if (line) line.quantity += 1;
        else this.lines.push({ productId: p.id, quantity: 1 });
        if (p.inFacility < (line?.quantity ?? 1)) this.error = this.i18n.t('barcode.lowStock').replace('{0}', String(p.inFacility));
        this.checkSafety();
      },
      error: (err) => (this.error = apiErrorMessage(err)),
    });
  }

  removeLine(idx: number): void {
    this.lines.splice(idx, 1);
    this.checkSafety();
  }

  submit(): void {
    this.error = '';
    this.createdInvoice = null;

    if (this.patientId == null) {
      this.error = tr('ui.loadAPatientFirst');
      return;
    }
    if (this.lines.length === 0) {
      this.error = tr('ui.addAtLeastOneProductLine');
      return;
    }
    if (this.needsSafetyReason && !this.safetyReason.trim()) {
      this.error = this.i18n.t('safety.saleReasonRequired');
      return;
    }

    this.submitting = true;
    this.pharmacy
      .createPharmacySale({
        patientId: this.patientId,
        items: this.lines,
        safetyOverrideReason: this.needsSafetyReason ? this.safetyReason.trim() : null,
      })
      .subscribe({
        next: (inv) => {
          this.createdInvoice = inv;
          this.submitting = false;
          // Reset cart for next sale, keep the patient
          this.lines = [];
          this.draftProductId = null;
          this.draftQuantity = 1;
          this.allergyConflicts = [];
          this.interactions = [];
          this.safetyReason = '';
        },
        error: (err) => {
          this.submitting = false;
          const report = safetyReportFrom(err);
          if (report) {
            this.allergyConflicts = report.allergyConflicts;
            this.interactions = report.interactions;
          }
          this.error = apiErrorMessage(err);
        },
      });
  }

  getProductName(id: number): string {
    return this.products.find((p) => p.id === id)?.name ?? String(id);
  }
}

