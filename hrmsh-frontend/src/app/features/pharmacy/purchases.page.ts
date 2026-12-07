import { tr } from '../../core/i18n/i18n.service';
import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PharmacyService } from './pharmacy.service';
import { BarcodeScanComponent } from '../../shared/barcode-scan.component';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { StockFlowService } from './stock-flow.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { ProductListDto, PharmacyPurchaseInvoiceDto } from './pharmacy.api';

@Component({
    selector: 'app-pharmacy-purchases-page',
    imports: [CommonModule, FormsModule, BarcodeScanComponent, TranslatePipe],
    templateUrl: './purchases.page.html',
    styleUrl: './purchases.page.scss'
})
export class PharmacyPurchasesPage implements OnInit {
  loadingProducts = false;
  products: ProductListDto[] = [];

  // Header
  supplierName = '';
  supplierReference = '';
  invoiceDate: string | null = null; // YYYY-MM-DD from <input type="date">
  paidAmount = 0;

  // Line draft (single "add line" row)
  draftProductId: number | null = null;
  draftBatchNumber: string | null = null;
  draftExpiryDate: string | null = null;
  draftQuantity = 1;
  draftUnitPurchasePrice = 0;

  lines: {
    productId: number;
    batchNumber?: string | null;
    expiryDate: string;
    quantity: number;
    unitPurchasePrice: number;
  }[] = [];

  submitting = false;
  error = '';
  createdInvoice: PharmacyPurchaseInvoiceDto | null = null;

  constructor(
    private readonly pharmacy: PharmacyService,
    private readonly stockFlow: StockFlowService,
  ) {}

  /** A scanned package picks its product in the draft line; batch, expiry, quantity and price are then typed. */
  onScan(code: string): void {
    this.error = '';
    this.stockFlow.scan(code).subscribe({
      next: (p) => {
        if (!this.products.some((x) => x.id === p.id)) {
          this.products = [...this.products, { id: p.id, code: p.code, name: p.name, unit: p.unit, defaultSalePrice: p.defaultSalePrice, isActive: p.isActive }];
        }
        this.draftProductId = p.id;
      },
      error: (err) => (this.error = apiErrorMessage(err)),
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

  addLine(): void {
    this.error = '';

    if (this.draftProductId == null) {
      this.error = tr('ui.selectAProduct');
      return;
    }
    if (!this.draftExpiryDate) {
      this.error = tr('ui.expiryDateIsRequired');
      return;
    }
    if (this.draftQuantity <= 0) {
      this.error = tr('ui.quantityMustBeGreaterThan0');
      return;
    }
    if (this.draftUnitPurchasePrice < 0) {
      this.error = tr('ui.unitPurchasePriceCannotBeNegative');
      return;
    }

    this.lines.push({
      productId: this.draftProductId,
      batchNumber: this.draftBatchNumber ?? null,
      expiryDate: this.draftExpiryDate,
      quantity: Number(this.draftQuantity),
      unitPurchasePrice: Number(this.draftUnitPurchasePrice),
    });

    // Reset draft (keep expiry/price defaults for fast entry)
    this.draftProductId = null;
    this.draftBatchNumber = null;
    this.draftQuantity = 1;
  }

  removeLine(idx: number): void {
    this.lines.splice(idx, 1);
  }

  submit(): void {
    this.error = '';
    this.createdInvoice = null;

    if (this.lines.length === 0) {
      this.error = tr('ui.addAtLeastOnePurchaseLine');
      return;
    }
    if (this.paidAmount < 0) {
      this.error = tr('ui.paidAmountCannotBeNegative');
      return;
    }

    this.submitting = true;
    this.pharmacy
      .createPurchaseInvoice({
        invoiceDate: this.invoiceDate,
        supplierName: this.supplierName || null,
        supplierReference: this.supplierReference || null,
        paidAmount: Number(this.paidAmount),
        items: this.lines,
      })
      .subscribe({
        next: (dto) => {
          this.createdInvoice = dto;
          this.submitting = false;
          // Reset form
          this.supplierName = '';
          this.supplierReference = '';
          this.invoiceDate = null;
          this.paidAmount = 0;
          this.lines = [];
        },
        error: (err) => {
          this.submitting = false;
          this.error = err?.error?.message || err?.message || 'Failed to create purchase invoice.';
        },
      });
  }

  getProductName(id: number | null): string {
    if (id == null) return '-';
    return this.products.find((p) => p.id === id)?.name ?? String(id);
  }
}

