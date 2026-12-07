import { tr } from '../../core/i18n/i18n.service';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export enum PurchaseOrderStatus {
  Draft = 0,
  Ordered = 1,
  PartiallyReceived = 2,
  Received = 3,
  Cancelled = 4,
}

export enum PurchaseOrderAction {
  Send = 0,
  Cancel = 1,
  Close = 2,
}

export const PO_STATUS_META: Record<PurchaseOrderStatus, { label: string; css: string }> = {
  [PurchaseOrderStatus.Draft]: { label: tr('ui.draft'), css: 'bg-light text-body' },
  [PurchaseOrderStatus.Ordered]: { label: tr('ui.ordered'), css: 'bg-info-subtle text-info' },
  [PurchaseOrderStatus.PartiallyReceived]: { label: tr('ui.partiallyReceived'), css: 'bg-warning-subtle text-warning' },
  [PurchaseOrderStatus.Received]: { label: tr('ui.received'), css: 'bg-success-subtle text-success' },
  [PurchaseOrderStatus.Cancelled]: { label: tr('ui.cancelled'), css: 'bg-danger-subtle text-danger' },
};

export interface SupplierDto {
  id: number;
  name: string;
  code?: string | null;
  contactPerson?: string | null;
  phone?: string | null;
  email?: string | null;
  address?: string | null;
  leadTimeDays: number;
  isActive: boolean;
}

export interface ReorderSuggestionDto {
  productId: number;
  productCode: string;
  productName: string;
  unit?: string | null;
  onHand: number;
  reorderLevel: number;
  onOrder: number;
  suggestedQuantity: number;
  lastUnitCost?: number | null;
}

export interface PurchaseOrderLineDto {
  id: number;
  productId: number;
  productName: string;
  quantityOrdered: number;
  quantityReceived: number;
  quantityOutstanding: number;
  unitPrice: number;
  lineTotal: number;
}

export interface PurchaseOrderDto {
  id: number;
  orderNumber: string;
  supplierId: number;
  supplierName: string;
  status: PurchaseOrderStatus;
  createdAt: string;
  orderedAt?: string | null;
  expectedAt?: string | null;
  receivedAt?: string | null;
  notes?: string | null;
  createdByName?: string | null;
  totalAmount: number;
  isLate: boolean;
  lines: PurchaseOrderLineDto[];
}

interface ApiResponse<T> {
  success: boolean;
  data?: T | null;
}

@Injectable({ providedIn: 'root' })
export class ProcurementService {
  private readonly api = inject(ApiService);

  suppliers(includeInactive = false): Observable<SupplierDto[]> {
    return this.api
      .get<ApiResponse<SupplierDto[]>>('procurement/suppliers', includeInactive ? { includeInactive: 'true' } : {})
      .pipe(map((r) => r.data ?? []));
  }

  saveSupplier(id: number | null, body: Partial<SupplierDto>): Observable<number> {
    const req = id
      ? this.api.put<ApiResponse<number>>(`procurement/suppliers/${id}`, body)
      : this.api.post<ApiResponse<number>>('procurement/suppliers', body);
    return req.pipe(map((r) => r.data as number));
  }

  suggestions(): Observable<ReorderSuggestionDto[]> {
    return this.api.get<ApiResponse<ReorderSuggestionDto[]>>('procurement/reorder-suggestions').pipe(map((r) => r.data ?? []));
  }

  orders(status: PurchaseOrderStatus | null, page: number, pageSize: number) {
    const params: Record<string, string> = { page: String(page), pageSize: String(pageSize) };
    if (status !== null) params['status'] = String(status);
    return this.api.get<{ items: PurchaseOrderDto[]; totalCount: number }>('procurement/orders', params);
  }

  createOrder(body: { supplierId: number; expectedAt?: string | null; notes?: string | null; lines: { productId: number; quantity: number; unitPrice: number }[] }) {
    return this.api.post<ApiResponse<PurchaseOrderDto>>('procurement/orders', body).pipe(map((r) => r.data as PurchaseOrderDto));
  }

  act(id: number, action: PurchaseOrderAction) {
    return this.api.post<ApiResponse<PurchaseOrderDto>>(`procurement/orders/${id}/action`, { action }).pipe(map((r) => r.data as PurchaseOrderDto));
  }

  receive(id: number, body: {
    supplierInvoiceReference?: string | null; paidAmount: number;
    lines: { lineId: number; quantity: number; batchNumber?: string | null; expiryDate: string; unitPrice?: number | null }[];
  }) {
    return this.api.post<ApiResponse<PurchaseOrderDto>>(`procurement/orders/${id}/receive`, body).pipe(map((r) => r.data as PurchaseOrderDto));
  }
}
