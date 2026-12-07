import type { Tone } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
export type InvoiceStatus = 'Draft' | 'Unpaid' | 'PartiallyPaid' | 'Paid' | 'Cancelled' | number;

export interface UnbilledVisitServiceDto {
  id: number;
  visitId: number;
  visitDate: string;
  doctorName?: string | null;
  serviceItemId: number;
  serviceName: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
  notes?: string | null;
}

export interface UnbilledPrescriptionItemDto {
  id: number;
  prescriptionId: number;
  visitId: number;
  visitDate: string;
  doctorName?: string | null;
  productId: number;
  productName: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface InvoiceLineInput {
  visitServiceId?: number | null;
  laboratoryOrderItemId?: number | null;
  serviceItemId?: number | null;
  productId?: number | null;
  prescriptionItemId?: number | null;
  description: string;
  unitPrice: number;
  quantity: number;
}

export interface UnbilledLaboratoryItemDto {
  id: number;
  laboratoryOrderId: number;
  orderedAt: string;
  doctorName?: string | null;
  testName: string;
  unitPrice: number;
  lineTotal: number;
}

export interface InvoiceItemDto {
  id: number;
  serviceItemId?: number | null;
  productId?: number | null;
  laboratoryOrderItemId?: number | null;
  prescriptionItemId?: number | null;
  description: string;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
}

export interface InvoiceDto {
  id: number;
  invoiceNumber: string;
  patientId: number;
  invoiceDate: string;
  totalAmount: number;
  paidAmount: number;
  /** Sum of credit notes, already subtracted from totalAmount. */
  creditedAmount: number;
  /** Sum of approved discounts, already subtracted from totalAmount. */
  discountAmount?: number;
  status: InvoiceStatus;
  items: InvoiceItemDto[];
}

export interface InvoiceListDto {
  id: number;
  invoiceNumber: string;
  patientId: number;
  invoiceDate: string;
  totalAmount: number;
  paidAmount: number;
  creditedAmount?: number;
  discountAmount?: number;
  status: InvoiceStatus;
}

export interface PaymentDto {
  id: number;
  invoiceId: number;
  installmentItemId?: number | null;
  paymentDate: string;
  amount: number;
  method?: string | null;
  reference?: string | null;
}

export interface InvoicePaymentDto {
  id: number;
  paymentDate: string;
  amount: number;
  method?: string | null;
  reference?: string | null;
  fromInsurer: boolean;
  isRefund: boolean;
  reversesPaymentId?: number | null;
  reversalReason?: string | null;
  isReversed: boolean;
  recordedBy?: string | null;
  canReverse: boolean;
}

export interface InvoicePaymentsDto {
  invoiceId: number;
  invoiceDate: string;
  totalAmount: number;
  paidAmount: number;
  /** What the patient still owes (without the insurer's share). */
  outstanding: number;
  blockedReason?: string | null;
  hasOpenShift: boolean;
  activePlanId?: number | null;
  payments: InvoicePaymentDto[];
}

/** How a patient pays; insurers pay only through their claims. */
export const PAYMENT_METHODS = ['Cash', 'Card', 'POS', 'Bank Transfer'];

/** Payment methods are stored in English; unknown ones are shown as written. */
export function paymentMethodLabel(method?: string | null): string {
  const m = method || 'Cash';
  const label = tr('pay.' + m);
  return label === 'pay.' + m ? m : label;
}

export type InstallmentPlanStatus = 'Active' | 'Completed' | 'Cancelled' | number;
export type InstallmentItemStatus = 'Pending' | 'PartiallyPaid' | 'Paid' | 'Overdue' | number;

export interface InstallmentItemDto {
  id: number;
  dueDate: string;
  amount: number;
  paidAmount: number;
  remainingAmount: number;
  status: InstallmentItemStatus;
}

export interface InstallmentPlanDto {
  id: number;
  invoiceId: number;
  patientId: number;
  startDate: string;
  totalAmount: number;
  status: InstallmentPlanStatus;
  items: InstallmentItemDto[];
}

export interface PaymentHistoryRowDto {
  paymentId: number;
  invoiceId: number;
  invoiceNumber: string;
  installmentItemId?: number | null;
  paymentDate: string;
  amount: number;
  method?: string | null;
  reference?: string | null;
}

export interface PatientPaymentHistoryDto {
  patientId: number;
  installmentPlans: InstallmentPlanDto[];
  payments: PaymentHistoryRowDto[];
}

export interface ServiceItemDto {
  id: number;
  code: string;
  name: string;
  price: number;
  isActive: boolean;
  /** Length of an appointment for this service; empty = the doctor's usual slot. */
  durationMinutes?: number | null;
}

export interface ServiceItemListDto {
  id: number;
  code: string;
  name: string;
  price: number;
  isActive: boolean;
  /** Length of an appointment for this service; empty = the doctor's usual slot. */
  durationMinutes?: number | null;
}

export interface PagedApiResponse<T> {
  success: boolean;
  items: T[];
  totalCount: number;
}

const INVOICE_STATUS = ['', 'Draft', 'Unpaid', 'PartiallyPaid', 'Paid', 'Cancelled'];

/** Translation key of an invoice status, whether the API sent its name or its number. */
export function invoiceStatusKey(status: unknown): string {
  return 'inv.status.' + (typeof status === 'number' ? INVOICE_STATUS[status] : String(status ?? ''));
}

export function invoiceTone(status: unknown): Tone {
  const name = invoiceStatusKey(status).split('.')[2];
  return (({ Unpaid: 'danger', PartiallyPaid: 'warning', Paid: 'success' }) as Record<string, Tone>)[name] ?? 'neutral';
}
