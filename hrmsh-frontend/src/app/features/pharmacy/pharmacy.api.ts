export interface ProductDto {
  id: number;
  code: string;
  name: string;
  genericName?: string | null;
  barcode?: string | null;
  strength?: string | null;
  unit?: string | null;
  defaultSalePrice?: number | null;
  reorderLevel?: number | null;
  isActive: boolean;
}

export interface ProductListDto {
  id: number;
  code: string;
  name: string;
  genericName?: string | null;
  barcode?: string | null;
  unit?: string | null;
  defaultSalePrice?: number | null;
  isActive: boolean;
  reorderLevel?: number | null;
  onHand?: number;
  isLowStock?: boolean;
}

export interface StockBatchDto {
  id: number;
  productId: number;
  batchNumber?: string | null;
  expiryDate?: string | null;
  unitCost?: number | null;
  quantityOnHand: number;
  facilityId?: number | null;
  facilityName?: string | null;
}

export type StockMovementType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8; // Purchase, Adjustment, Sale, Return, TransferOut, TransferIn, SupplierReturn, WriteOff

export interface StockFacilityDto {
  id: number;
  name: string;
}

/** Usable quantity of one product per facility; unassigned = legacy stock without a facility. */
export interface FacilityStockRowDto {
  productId: number;
  code: string;
  name: string;
  unit?: string | null;
  reorderLevel?: number | null;
  total: number;
  unassigned: number;
  byFacility: Record<string, number>;
}

export interface FacilityStockDto {
  facilities: StockFacilityDto[];
  hasUnassigned: boolean;
  rows: FacilityStockRowDto[];
}

export interface TransferStockResultDto {
  fromBatchId: number;
  toBatchId: number;
  quantity: number;
  remainingInSource: number;
}

export interface StockMovementDto {
  id: number;
  productId: number;
  stockBatchId?: number | null;
  type: StockMovementType;
  quantity: number;
  reason?: string | null;
  movementDate: string;
}

export interface PharmacyPurchaseInvoiceItemDto {
  id: number;
  productId: number;
  batchNumber?: string | null;
  expiryDate: string;
  quantity: number;
  unitPurchasePrice: number;
  lineTotal: number;
}

export interface PharmacyPurchaseInvoiceDto {
  id: number;
  invoiceNumber: string;
  invoiceDate: string;
  supplierName?: string | null;
  supplierReference?: string | null;
  totalAmount: number;
  paidAmount: number;
  status: InvoiceStatus;
  items: PharmacyPurchaseInvoiceItemDto[];
}

// Keep consistent naming with existing billing invoices.
export type InvoiceStatus = 'Draft' | 'Unpaid' | 'PartiallyPaid' | 'Paid' | 'Cancelled' | number;

export interface PharmacySaleRow {
  id: number;
  invoiceNumber: string;
  invoiceDate: string;
  patientId: number;
  patientName: string;
  medicalRecordNumber: string;
  lines: { name: string; quantity: number }[];
  totalAmount: number;
  paidAmount: number;
  outstanding: number;
  status: InvoiceStatus;
}

/** A page of the pharmacy's sales; the totals cover every sale that matches the filter. */
export interface PharmacySales {
  items: PharmacySaleRow[];
  totalCount: number;
  soldTotal: number;
  outstandingTotal: number;
}

export interface PagedApiResponse<T> {
  success: boolean;
  items: T[];
  totalCount: number;
}

