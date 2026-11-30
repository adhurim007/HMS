export interface PagedApiResponse<T> {
  success?: boolean;
  items?: T[];
  Items?: T[];
  totalCount?: number;
  TotalCount?: number;
}

export interface ApiResponse<T> {
  success?: boolean;
  message?: string | null;
  data?: T | null;
  Data?: T | null;
}

export interface DailyPaymentRow {
  date: string;
  totalAmount: number;
  paymentCount: number;
}

export interface StockExpiryAlertRow {
  batchId: number;
  productId: number;
  productCode: string;
  productName: string;
  batchNumber?: string | null;
  expiryDate?: string | null;
  quantityOnHand: number;
  daysUntilExpiry?: number | null;
}


export interface DailyAmountDto {
  date: string;
  amount: number;
}

export interface MethodAmountDto {
  method: string;
  amount: number;
}

export interface DashboardAppointmentDto {
  id: number;
  patientId: number;
  patientName: string;
  scheduledStart: string;
  status: number;
  reason?: string | null;
}

/** Sections that the user's roles may not see come back as null. */
export interface DashboardSummaryDto {
  generatedAtUtc: string;
  patientsTotal: number;
  newPatientsToday: number;
  appointmentsToday: number;
  appointmentsPendingToday: number;
  appointmentsCompletedToday: number;
  appointmentsNoShowToday: number;
  visitsToday: number;
  labOrdersOpen: number;
  labOrdersUrgentOpen: number;
  inpatientsCurrent: number;
  inpatientsAtRisk: number;
  revenueToday?: number | null;
  outstandingAmount?: number | null;
  outstandingInvoices?: number | null;
  revenueLast14Days?: DailyAmountDto[] | null;
  revenueTodayByMethod?: MethodAmountDto[] | null;
  batchesExpiringIn30Days?: number | null;
  expiredBatchesWithStock?: number | null;
  prescriptionsAwaitingDispense?: number | null;
  lowStockProducts?: number | null;
  myAppointmentsToday?: DashboardAppointmentDto[] | null;
  hasOpenCashShift?: boolean | null;
}
