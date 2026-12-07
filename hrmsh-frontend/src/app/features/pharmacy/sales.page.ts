import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subject, Subscription, debounceTime } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { PharmacyService } from './pharmacy.service';
import { PharmacySaleRow, PharmacySales, ProductListDto } from './pharmacy.api';
import { PatientDto } from '../patients/patients.api';
import { InvoiceDto, invoiceStatusKey, invoiceTone } from '../billing/billing.api';
import { AllergiesService, AllergyConflict, DrugInteraction, safetyReportFrom } from '../allergies/allergies.api';
import { AllergyWarningsComponent } from '../allergies/allergy-warnings.component';
import { InvoicePaymentsComponent } from '../billing/payments/invoice-payments.component';
import { BarcodeScanComponent } from '../../shared/barcode-scan.component';
import { PatientPickerComponent } from '../../shared/patient-picker.component';
import { AvatarComponent, DrawerComponent, EmptyStateComponent, FeedbackService, PageHeaderComponent, StatusBadgeComponent } from '../../shared/ui';
import { localDay } from '../../shared/forms/field-errors';
import { StockFlowService } from './stock-flow.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { tr } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';

interface SaleProduct {
  id: number;
  code: string;
  name: string;
  unit?: string | null;
  price: number | null;
  stock: number;
}

interface CartLine {
  product: SaleProduct;
  quantity: number;
}

type SalesFilter = 'today' | 'unpaid' | 'range';

/** The pharmacy counter: sell to a patient and take the money, or find an earlier sale to collect what is owed. */
@Component({
  selector: 'app-pharmacy-sales-page',
  imports: [
    DatePipe, DecimalPipe, FormsModule, TranslatePipe, AllergyWarningsComponent, InvoicePaymentsComponent, BarcodeScanComponent, PatientPickerComponent,
    AvatarComponent, DrawerComponent, EmptyStateComponent, PageHeaderComponent, StatusBadgeComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sales.page.html',
  styleUrl: './sales.page.scss',
})
export class PharmacySalesPage implements OnInit {
  private readonly pharmacy = inject(PharmacyService);
  private readonly allergies = inject(AllergiesService);
  private readonly stockFlow = inject(StockFlowService);
  private readonly feedback = inject(FeedbackService);
  private readonly destroyRef = inject(DestroyRef);

  readonly invTone = invoiceTone;
  readonly invKey = invoiceStatusKey;

  readonly tab = signal<'sell' | 'list'>('sell');

  // ── selling ──
  readonly pickerText = signal('');
  readonly patient = signal<PatientDto | null>(null);
  readonly search = signal('');
  readonly products = signal<SaleProduct[]>([]);
  readonly productsLoading = signal(false);
  readonly productsTotal = signal(0);
  readonly cart = signal<CartLine[]>([]);
  readonly submitting = signal(false);
  readonly error = signal('');
  readonly sold = signal<InvoiceDto | null>(null);
  readonly conflicts = signal<AllergyConflict[]>([]);
  readonly interactions = signal<DrugInteraction[]>([]);
  readonly safetyReason = signal('');

  readonly total = computed(() => this.cart().reduce((sum, l) => sum + Math.round(l.quantity * (l.product.price ?? 0) * 100), 0) / 100);
  readonly overStock = computed(() => this.cart().some((l) => l.quantity > l.product.stock));
  readonly badQuantity = computed(() => this.cart().some((l) => !Number.isInteger(l.quantity) || l.quantity < 1));
  readonly needsReason = computed(() => this.conflicts().length > 0 || this.interactions().some((i) => i.needsReason));
  /** The first thing that still stops the sale, as a translation key. */
  readonly missing = computed(() => {
    if (!this.cart().length) return 'psale.needProducts';
    if (!this.patient()) return 'psale.needPatient';
    if (this.badQuantity()) return 'psale.needQuantity';
    if (this.overStock()) return 'psale.needStock';
    if (this.needsReason() && !this.safetyReason().trim()) return 'safety.saleReasonRequired';
    return null;
  });

  // ── sales so far ──
  readonly pageSize = 20;
  readonly filter = signal<SalesFilter>('today');
  readonly from = signal(localDay());
  readonly to = signal(localDay());
  readonly listSearch = signal('');
  readonly page = signal(1);
  readonly sales = signal<PharmacySales | null>(null);
  readonly salesLoading = signal(false);
  readonly salesError = signal('');
  readonly opened = signal<PharmacySaleRow | null>(null);

  private readonly searchTyped = new Subject<void>();
  private readonly listTyped = new Subject<void>();
  private productsRequest?: Subscription;
  private salesRequest?: Subscription;
  private safetyRequest?: Subscription;

  ngOnInit(): void {
    this.searchTyped.pipe(debounceTime(250), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.loadProducts());
    this.listTyped.pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reloadSales());
    this.loadProducts();
  }

  show(tab: 'sell' | 'list'): void {
    this.tab.set(tab);
    if (tab === 'list') this.reloadSales();
  }

  // ───────── patient ─────────

  onPatient(p: PatientDto): void {
    this.patient.set(p);
    this.safetyReason.set('');
    this.checkSafety();
  }

  onPatientCleared(): void {
    this.patient.set(null);
    this.safetyReason.set('');
    this.checkSafety();
  }

  changePatient(): void {
    this.pickerText.set('');
    this.onPatientCleared();
  }

  // ───────── products ─────────

  onSearch(value: string): void {
    this.search.set(value);
    this.searchTyped.next();
  }

  loadProducts(): void {
    this.productsRequest?.unsubscribe();
    this.productsLoading.set(true);
    this.productsRequest = this.pharmacy
      .getProducts({ page: 1, pageSize: 30, search: this.search().trim() || null, isActive: true, sortBy: 'Name' })
      .subscribe({
        next: (res) => {
          const found = (res.items ?? []).map(toSaleProduct);
          this.products.set(found);
          this.productsTotal.set(res.totalCount);
          this.productsLoading.set(false);
          // Lines already in the cart follow the newest price and stock.
          const byId = new Map(found.map((p) => [p.id, p]));
          this.cart.update((c) => c.map((l) => ({ ...l, product: byId.get(l.product.id) ?? l.product })));
        },
        error: (err) => {
          this.productsLoading.set(false);
          this.feedback.error(apiErrorMessage(err));
        },
      });
  }

  inCart(id: number): number {
    return this.cart().find((l) => l.product.id === id)?.quantity ?? 0;
  }

  canAdd(p: SaleProduct): boolean {
    return p.price != null && this.inCart(p.id) < p.stock;
  }

  add(p: SaleProduct): void {
    this.error.set('');
    if (p.price == null) {
      this.feedback.warning(tr('psale.noPriceOf').replace('{0}', p.name));
      return;
    }
    if (this.inCart(p.id) >= p.stock) {
      this.feedback.warning(tr('barcode.lowStock').replace('{0}', String(p.stock)));
      return;
    }
    const known = this.inCart(p.id) > 0;
    this.cart.update((c) =>
      known ? c.map((l) => (l.product.id === p.id ? { product: p, quantity: l.quantity + 1 } : l)) : [...c, { product: p, quantity: 1 }],
    );
    if (!known) this.checkSafety();
  }

  setQuantity(id: number, value: unknown): void {
    this.cart.update((c) => c.map((l) => (l.product.id === id ? { ...l, quantity: Number(value) || 0 } : l)));
  }

  remove(id: number): void {
    this.cart.update((c) => c.filter((l) => l.product.id !== id));
    this.checkSafety();
  }

  onScan(code: string): void {
    this.stockFlow.scan(code).subscribe({
      next: (p) => {
        if (!p.isActive) this.feedback.warning(tr('barcode.inactive'));
        else this.add({ id: p.id, code: p.code, name: p.name, unit: p.unit, price: p.defaultSalePrice ?? null, stock: p.inFacility });
      },
      error: (err) => this.feedback.error(apiErrorMessage(err)),
    });
  }

  // ───────── the sale ─────────

  /** Re-checks the cart against the patient's allergies and therapy; the server checks again when selling. */
  private checkSafety(): void {
    this.safetyRequest?.unsubscribe();
    this.conflicts.set([]);
    this.interactions.set([]);
    const patient = this.patient();
    const ids = this.cart().map((l) => l.product.id);
    if (!patient || !ids.length) return;
    this.safetyRequest = this.allergies.safetyCheck(patient.id, ids).subscribe({
      next: (r) => {
        this.conflicts.set(r.allergyConflicts);
        this.interactions.set(r.interactions);
      },
      error: () => {},
    });
  }

  submit(): void {
    const patient = this.patient();
    if (this.missing() || !patient || this.submitting()) return;
    this.error.set('');
    this.submitting.set(true);
    this.pharmacy
      .createPharmacySale({
        patientId: patient.id,
        items: this.cart().map((l) => ({ productId: l.product.id, quantity: l.quantity })),
        safetyOverrideReason: this.needsReason() ? this.safetyReason().trim() : null,
      })
      .subscribe({
        next: (inv) => {
          this.submitting.set(false);
          this.sold.set(inv);
          this.cart.set([]);
          this.safetyReason.set('');
          this.checkSafety();
          this.loadProducts();
        },
        error: (err) => {
          this.submitting.set(false);
          const report = safetyReportFrom(err);
          if (report) {
            this.conflicts.set(report.allergyConflicts);
            this.interactions.set(report.interactions);
          }
          this.error.set(apiErrorMessage(err));
          this.loadProducts();
        },
      });
  }

  newSale(): void {
    this.sold.set(null);
    this.error.set('');
    this.changePatient();
    this.onSearch('');
  }

  // ───────── sales so far ─────────

  setFilter(f: SalesFilter): void {
    this.filter.set(f);
    this.reloadSales();
  }

  onListSearch(value: string): void {
    this.listSearch.set(value);
    this.listTyped.next();
  }

  reloadSales(): void {
    this.page.set(1);
    this.loadSales();
  }

  turnPage(step: number): void {
    this.page.update((p) => p + step);
    this.loadSales();
  }

  loadSales(): void {
    const f = this.filter();
    this.salesRequest?.unsubscribe();
    this.salesLoading.set(true);
    this.salesError.set('');
    this.salesRequest = this.pharmacy
      .getPharmacySales({
        from: f === 'today' ? localDay() : f === 'range' ? this.from() : null,
        to: f === 'today' ? localDay() : f === 'range' ? this.to() : null,
        unpaid: f === 'unpaid',
        search: this.listSearch().trim(),
        page: this.page(),
        pageSize: this.pageSize,
      })
      .subscribe({
        next: (s) => {
          this.salesLoading.set(false);
          this.sales.set(s);
          // The last sale of the page was just paid and left the "unpaid" list.
          if (!s.items.length && s.totalCount > 0 && this.page() > 1) this.turnPage(-1);
        },
        error: (err) => {
          this.salesLoading.set(false);
          this.salesError.set(apiErrorMessage(err));
        },
      });
  }

  summary(row: PharmacySaleRow): string {
    return row.lines.map((l) => `${l.name} × ${l.quantity}`).join(', ');
  }
}

function toSaleProduct(p: ProductListDto): SaleProduct {
  return { id: p.id, code: p.code, name: p.name, unit: p.unit, price: p.defaultSalePrice ?? null, stock: p.onHand ?? 0 };
}
