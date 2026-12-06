import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';

export interface CreditNoteLine {
  id: number;
  invoiceItemId?: number | null;
  description: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface CreditNote {
  id: number;
  number: string;
  invoiceId: number;
  invoiceNumber: string;
  patientId: number;
  issuedAt: string;
  issuedByName?: string | null;
  reason: string;
  amount: number;
  refundAmount: number;
  refundMethod?: string | null;
  refundPaymentId?: number | null;
  lines: CreditNoteLine[];
}

export interface CreditableItem {
  invoiceItemId: number;
  description: string;
  quantity: number;
  creditedQuantity: number;
  unitPrice: number;
  lineTotal: number;
  remainingQuantity: number;
}

export interface InvoiceCreditInfo {
  invoiceId: number;
  invoiceNumber: string;
  originalAmount: number;
  creditedAmount: number;
  totalAmount: number;
  paidAmount: number;
  canCredit: boolean;
  blockedReason?: string | null;
  items: CreditableItem[];
  creditNotes: CreditNote[];
}

export interface CreditLineInput {
  invoiceItemId?: number | null;
  quantity?: number | null;
  description?: string | null;
  amount?: number | null;
}

export interface IssueCreditNote {
  reason: string;
  fullCredit: boolean;
  lines: CreditLineInput[] | null;
  refundMethod?: string | null;
}

@Injectable({ providedIn: 'root' })
export class CreditNotesService {
  private readonly http = inject(HttpClient);

  info(invoiceId: number): Observable<InvoiceCreditInfo> {
    return this.http.get<{ data: InvoiceCreditInfo }>(`${environment.apiUrl}/invoices/${invoiceId}/credit`).pipe(map((r) => r.data));
  }

  issue(invoiceId: number, body: IssueCreditNote): Observable<CreditNote> {
    return this.http.post<{ data: CreditNote }>(`${environment.apiUrl}/invoices/${invoiceId}/credit-notes`, body).pipe(map((r) => r.data));
  }
}
