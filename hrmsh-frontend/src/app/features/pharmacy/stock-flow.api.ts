import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface ScannedProduct {
  id: number;
  code: string;
  name: string;
  barcode?: string | null;
  strength?: string | null;
  unit?: string | null;
  defaultSalePrice?: number | null;
  isActive: boolean;
  /** Non-expired quantity in the active facility. */
  inFacility: number;
}

export enum StockTransferStatus {
  Requested = 0,
  Shipped = 1,
  Received = 2,
  Cancelled = 3,
}

export interface StockTransferLine {
  id: number;
  productId: number;
  productCode: string;
  productName: string;
  unit?: string | null;
  quantityRequested: number;
  quantityShipped: number;
  picks: { sourceBatchId: number; batchNumber?: string | null; expiryDate?: string | null; quantity: number }[];
}

export interface StockTransfer {
  id: number;
  number: string;
  fromFacilityId: number;
  fromFacilityName: string;
  toFacilityId: number;
  toFacilityName: string;
  status: StockTransferStatus;
  /** 'in' when the active facility receives it, 'out' when it sends it. */
  direction: '' | 'in' | 'out';
  requestedAt: string;
  requestedByName?: string | null;
  requestNote?: string | null;
  shippedAt?: string | null;
  shippedByName?: string | null;
  receivedAt?: string | null;
  receivedByName?: string | null;
  receiveNote?: string | null;
  cancelledAt?: string | null;
  cancelledByName?: string | null;
  cancelReason?: string | null;
  lines: StockTransferLine[];
}

export enum StockWriteOffKind {
  SupplierReturn = 0,
  Expired = 1,
  Damaged = 2,
  Other = 3,
}

export interface ExpiringBatch {
  stockBatchId: number;
  productId: number;
  productCode: string;
  productName: string;
  unit?: string | null;
  facilityId?: number | null;
  batchNumber?: string | null;
  expiryDate?: string | null;
  quantityOnHand: number;
  unitCost?: number | null;
  value: number;
  daysLeft: number;
  expired: boolean;
}

export interface StockWriteOff {
  id: number;
  number: string;
  kind: StockWriteOffKind;
  facilityId?: number | null;
  supplierId?: number | null;
  supplierName?: string | null;
  supplierReference?: string | null;
  reason: string;
  postedAt: string;
  postedByName?: string | null;
  totalValue: number;
  lines: { productId: number; productName: string; stockBatchId: number; batchNumber?: string | null; expiryDate?: string | null; quantity: number; unitCost: number; value: number }[];
}

export interface StockWriteOffList {
  items: StockWriteOff[];
  totals: { kind: StockWriteOffKind; count: number; value: number }[];
  totalValue: number;
}

interface Wrapped<T> {
  data: T;
}

@Injectable({ providedIn: 'root' })
export class StockFlowService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiUrl;

  scan(code: string): Observable<ScannedProduct> {
    return this.http.get<Wrapped<ScannedProduct>>(`${this.api}/products/scan`, { params: new HttpParams().set('code', code) }).pipe(map((r) => r.data));
  }

  // ── transfers
  transfers(open: boolean): Observable<StockTransfer[]> {
    return this.http.get<Wrapped<StockTransfer[]>>(`${this.api}/stock-transfers`, { params: new HttpParams().set('open', open) }).pipe(map((r) => r.data));
  }

  requestTransfer(body: { fromFacilityId: number; toFacilityId?: number | null; note?: string | null; lines: { productId: number; quantity: number }[] }): Observable<StockTransfer> {
    return this.http.post<Wrapped<StockTransfer>>(`${this.api}/stock-transfers`, body).pipe(map((r) => r.data));
  }

  ship(id: number, quantities: { lineId: number; quantity: number }[] | null): Observable<StockTransfer> {
    return this.http.post<Wrapped<StockTransfer>>(`${this.api}/stock-transfers/${id}/ship`, { quantities }).pipe(map((r) => r.data));
  }

  receive(id: number, note: string | null): Observable<StockTransfer> {
    return this.http.post<Wrapped<StockTransfer>>(`${this.api}/stock-transfers/${id}/receive`, { note }).pipe(map((r) => r.data));
  }

  cancel(id: number, reason: string): Observable<StockTransfer> {
    return this.http.post<Wrapped<StockTransfer>>(`${this.api}/stock-transfers/${id}/cancel`, { note: reason }).pipe(map((r) => r.data));
  }

  // ── write-offs and returns
  expiring(days: number): Observable<{ batches: ExpiringBatch[]; expiredValue: number; expiringValue: number }> {
    return this.http
      .get<Wrapped<{ batches: ExpiringBatch[]; expiredValue: number; expiringValue: number }>>(`${this.api}/stock-write-offs/expiring`, {
        params: new HttpParams().set('days', days),
      })
      .pipe(map((r) => r.data));
  }

  writeOffs(f: { from?: string | null; to?: string | null; kind?: StockWriteOffKind | null }): Observable<StockWriteOffList> {
    let params = new HttpParams();
    if (f.from) params = params.set('from', f.from);
    if (f.to) params = params.set('to', f.to);
    if (f.kind !== null && f.kind !== undefined) params = params.set('kind', f.kind);
    return this.http.get<Wrapped<StockWriteOffList>>(`${this.api}/stock-write-offs`, { params }).pipe(map((r) => r.data));
  }

  createWriteOff(body: {
    kind: StockWriteOffKind;
    reason: string;
    lines: { stockBatchId: number; quantity: number }[];
    supplierId?: number | null;
    supplierReference?: string | null;
  }): Observable<StockWriteOff> {
    return this.http.post<Wrapped<StockWriteOff>>(`${this.api}/stock-write-offs`, body).pipe(map((r) => r.data));
  }
}
