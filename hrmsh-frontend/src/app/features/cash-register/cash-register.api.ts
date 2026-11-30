export enum CashRegisterSessionStatus {
  Open = 0,
  Closed = 1,
}

export interface CashRegisterMethodTotalDto {
  method: string;
  count: number;
  amount: number;
}

export interface CashRegisterPaymentDto {
  id: number;
  invoiceId: number;
  invoiceNumber: string;
  patientName: string;
  paymentDate: string;
  amount: number;
  method?: string | null;
  reference?: string | null;
}

export interface CashRegisterSessionDto {
  id: number;
  facilityId?: number | null;
  status: CashRegisterSessionStatus;
  openedByUserId: number;
  openedByName: string;
  openedAt: string;
  openingBalance: number;
  openingNotes?: string | null;
  closedByName?: string | null;
  closedAt?: string | null;
  countedCash?: number | null;
  closingNotes?: string | null;
  totalCollected: number;
  cashCollected: number;
  expectedCash: number;
  difference?: number | null;
  paymentsCount: number;
  byMethod: CashRegisterMethodTotalDto[];
  payments: CashRegisterPaymentDto[];
}

export interface ApiResponse<T> {
  success: boolean;
  message?: string | null;
  data?: T | null;
}

export interface PagedApiResponse<T> {
  success: boolean;
  items: T[];
  totalCount: number;
}
