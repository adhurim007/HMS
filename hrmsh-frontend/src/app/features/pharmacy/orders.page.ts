import { tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import {
  PO_STATUS_META,
  ProcurementService,
  PurchaseOrderAction,
  PurchaseOrderDto,
  PurchaseOrderStatus,
  ReorderSuggestionDto,
  SupplierDto,
} from './procurement.api';
import { PdfService } from '../../core/services/pdf.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

interface SuggestionRow extends ReorderSuggestionDto {
  selected: boolean;
  quantity: number;
  price: number;
}

interface ReceiveRow {
  lineId: number;
  productName: string;
  outstanding: number;
  quantity: number;
  batchNumber: string;
  expiryDate: string;
  unitPrice: number;
}

/**
 * Pharmacy procurement: reorder suggestions → purchase order (draft → sent) → goods receipt
 * (batches with expiry dates go straight into stock), plus the supplier list.
 */
@Component({
    selector: 'app-purchase-orders-page',
    imports: [CommonModule, FormsModule, TranslatePipe],
    templateUrl: './orders.page.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    styles: [`.modal.d-block { background: transparent; } .num { max-width: 100px; }`]
})
export class PurchaseOrdersPage implements OnInit {
  private readonly service = inject(ProcurementService);
  private readonly pdf = inject(PdfService);
  private readonly destroyRef = inject(DestroyRef);

  readonly Status = PurchaseOrderStatus;
  readonly Action = PurchaseOrderAction;
  readonly meta = PO_STATUS_META;
  readonly filters: (PurchaseOrderStatus | null)[] = [null, PurchaseOrderStatus.Draft, PurchaseOrderStatus.Ordered,
    PurchaseOrderStatus.PartiallyReceived, PurchaseOrderStatus.Received, PurchaseOrderStatus.Cancelled];

  readonly tab = signal<'reorder' | 'orders' | 'suppliers'>('reorder');
  readonly suggestions = signal<SuggestionRow[]>([]);
  readonly orders = signal<PurchaseOrderDto[]>([]);
  readonly suppliers = signal<SupplierDto[]>([]);
  readonly expanded = signal<number | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly success = signal<string | null>(null);

  status: PurchaseOrderStatus | null = null;
  orderSupplierId: number | null = null;
  orderExpected = '';
  orderNotes = '';

  // dialogs
  readonly receiving = signal<PurchaseOrderDto | null>(null);
  receiveRows: ReceiveRow[] = [];
  receiveRef = '';
  receivePaid = 0;
  readonly supplierDialog = signal<{ id: number | null } | null>(null);
  supplierForm: Partial<SupplierDto> = {};

  readonly selectedRows = computed(() => this.suggestions().filter((s) => s.selected && s.quantity > 0));
  readonly orderTotal = computed(() => this.selectedRows().reduce((t, s) => t + s.quantity * s.price, 0));

  ngOnInit(): void {
    this.loadSuggestions();
    this.loadOrders();
    this.loadSuppliers();
  }

  loadSuggestions(): void {
    this.service.suggestions().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((list) =>
      this.suggestions.set(list.map((s) => ({ ...s, selected: s.suggestedQuantity > 0, quantity: s.suggestedQuantity, price: s.lastUnitCost ?? 0 }))),
    );
  }

  loadOrders(): void {
    this.service.orders(this.status, 1, 100).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((r) => this.orders.set(r.items ?? []));
  }

  loadSuppliers(): void {
    this.service.suppliers(true).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((s) => {
      this.suppliers.set(s);
      if (!this.orderSupplierId) this.orderSupplierId = s.find((x) => x.isActive)?.id ?? null;
    });
  }

  touch(): void {
    this.suggestions.set([...this.suggestions()]);
  }

  createOrder(): void {
    if (!this.orderSupplierId || !this.selectedRows().length) return;
    this.run(
      this.service.createOrder({
        supplierId: this.orderSupplierId,
        expectedAt: this.orderExpected || null,
        notes: this.orderNotes || null,
        lines: this.selectedRows().map((s) => ({ productId: s.productId, quantity: Number(s.quantity), unitPrice: Number(s.price) })),
      }),
      (po) => {
        this.success.set(`Draft ${po.orderNumber} created (${po.lines.length} lines). Review it and send it to the supplier.`);
        this.orderNotes = '';
        this.loadSuggestions();
        this.loadOrders();
        this.expanded.set(po.id);
        this.tab.set('orders');
      },
    );
  }

  act(po: PurchaseOrderDto, action: PurchaseOrderAction): void {
    if (action === PurchaseOrderAction.Cancel && !confirm(tr('ui.cancelName', { name: po.orderNumber }))) return;
    this.run(this.service.act(po.id, action), () => {
      this.loadOrders();
      this.loadSuggestions();
    });
  }

  print(po: PurchaseOrderDto): void {
    this.pdf.open(`procurement/orders/${po.id}/pdf`).subscribe({ error: (err) => this.error.set(apiErrorMessage(err)) });
  }

  openReceive(po: PurchaseOrderDto): void {
    const inOneYear = new Date();
    inOneYear.setMonth(inOneYear.getMonth() + 12);
    this.receiveRows = po.lines
      .filter((l) => l.quantityOutstanding > 0)
      .map((l) => ({
        lineId: l.id,
        productName: l.productName,
        outstanding: l.quantityOutstanding,
        quantity: l.quantityOutstanding,
        batchNumber: '',
        expiryDate: inOneYear.toISOString().slice(0, 10),
        unitPrice: l.unitPrice,
      }));
    this.receiveRef = '';
    this.receivePaid = 0;
    this.error.set(null);
    this.receiving.set(po);
  }

  confirmReceive(): void {
    const po = this.receiving();
    if (!po) return;
    const lines = this.receiveRows.filter((r) => Number(r.quantity) > 0);
    this.run(
      this.service.receive(po.id, {
        supplierInvoiceReference: this.receiveRef || null,
        paidAmount: Number(this.receivePaid) || 0,
        lines: lines.map((r) => ({
          lineId: r.lineId,
          quantity: Number(r.quantity),
          batchNumber: r.batchNumber || null,
          expiryDate: r.expiryDate,
          unitPrice: Number(r.unitPrice),
        })),
      }),
      (updated) => {
        this.receiving.set(null);
        this.success.set(`${updated.orderNumber}: goods received into stock (${this.meta[updated.status].label.toLowerCase()}).`);
        this.loadOrders();
        this.loadSuggestions();
      },
    );
  }

  openSupplier(s: SupplierDto | null): void {
    this.supplierForm = s ? { ...s } : { name: '', leadTimeDays: 3, isActive: true };
    this.error.set(null);
    this.supplierDialog.set({ id: s?.id ?? null });
  }

  saveSupplier(): void {
    const d = this.supplierDialog();
    if (!d) return;
    this.run(this.service.saveSupplier(d.id, { ...this.supplierForm, leadTimeDays: Number(this.supplierForm.leadTimeDays) || 0 }), () => {
      this.supplierDialog.set(null);
      this.loadSuppliers();
    });
  }

  private run<T>(obs: Observable<T>, done: (v: T) => void): void {
    this.busy.set(true);
    this.error.set(null);
    this.success.set(null);
    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (v) => {
        this.busy.set(false);
        done(v);
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }
}
