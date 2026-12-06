import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';

export enum DiscountKind {
  Percent = 0,
  Amount = 1,
}

export enum DiscountStatus {
  Pending = 0,
  Approved = 1,
  Rejected = 2,
}

export interface InvoiceDiscount {
  id: number;
  invoiceId: number;
  invoiceNumber: string;
  patientName: string;
  invoiceTotal: number;
  kind: DiscountKind;
  value: number;
  amount: number;
  percent: number;
  reason: string;
  status: DiscountStatus;
  requestedAt: string;
  requestedByName?: string | null;
  decidedAt?: string | null;
  decidedByName?: string | null;
  decisionNote?: string | null;
}

/** limitPercent null = no limit (managers and administrators). */
export interface DiscountLimit {
  limitPercent: number | null;
  canApprove: boolean;
}

export interface ExpenseCategory {
  id: number;
  name: string;
  accountCode?: string | null;
  isActive: boolean;
}

export interface Expense {
  id: number;
  facilityId?: number | null;
  categoryId: number;
  categoryName: string;
  supplierId?: number | null;
  supplierName?: string | null;
  payeeName?: string | null;
  expenseDate: string;
  description: string;
  amount: number;
  documentNumber?: string | null;
  dueDate?: string | null;
  paidAt?: string | null;
  paymentMethod?: string | null;
  paymentReference?: string | null;
  paidFromTill: boolean;
  recordedByName?: string | null;
  notes?: string | null;
  /** The day is closed: the expense can no longer change. */
  locked: boolean;
}

export interface ExpenseList {
  items: Expense[];
  totalCount: number;
  total: number;
  paid: number;
  unpaid: number;
  byCategory: { category: string; amount: number; count: number }[];
}

export interface ExpenseFilter {
  from?: string | null;
  to?: string | null;
  categoryId?: number | null;
  paid?: boolean | null;
  search?: string | null;
  page?: number;
  pageSize?: number;
}

export interface SaveExpense {
  id?: number | null;
  categoryId: number;
  expenseDate: string;
  description: string;
  amount: number;
  supplierId?: number | null;
  payeeName?: string | null;
  documentNumber?: string | null;
  dueDate?: string | null;
  notes?: string | null;
  payNow?: boolean;
  paymentMethod?: string | null;
  paymentReference?: string | null;
}

export interface AmountByKey {
  key: string;
  amount: number;
  count: number;
}

export interface DailyClose {
  date: string;
  facilityId?: number | null;
  invoicesCount: number;
  invoicedTotal: number;
  discountsCount: number;
  discountsTotal: number;
  creditNotesCount: number;
  creditNotesTotal: number;
  collectedTotal: number;
  refundsTotal: number;
  netCollected: number;
  cashCollected: number;
  collectedByMethod: AmountByKey[];
  expensesCount: number;
  expensesTotal: number;
  expensesPaidTotal: number;
  cashPaidOut: number;
  expensesByCategory: AmountByKey[];
  netCashFlow: number;
  cashSessionsClosed: number;
  cashSessionsOpen: number;
  cashDifference: number;
  closing?: { id: number; closedAt: string; closedByName?: string | null; note?: string | null } | null;
}

interface Wrapped<T> {
  data: T;
}

@Injectable({ providedIn: 'root' })
export class FinanceService {
  private readonly http = inject(HttpClient);
  private readonly discounts = `${environment.apiUrl}/invoice-discounts`;
  private readonly expenses = `${environment.apiUrl}/expenses`;

  // ── discounts
  invoiceDiscounts(invoiceId: number): Observable<InvoiceDiscount[]> {
    return this.http.get<Wrapped<InvoiceDiscount[]>>(`${this.discounts}/invoice/${invoiceId}`).pipe(map((r) => r.data));
  }

  myLimit(invoiceId?: number | null): Observable<DiscountLimit> {
    let params = new HttpParams();
    if (invoiceId) params = params.set('invoiceId', invoiceId);
    return this.http.get<Wrapped<DiscountLimit>>(`${this.discounts}/my-limit`, { params }).pipe(map((r) => r.data));
  }

  discountRequests(pendingOnly: boolean): Observable<InvoiceDiscount[]> {
    return this.http
      .get<Wrapped<InvoiceDiscount[]>>(`${this.discounts}/requests`, { params: new HttpParams().set('pendingOnly', pendingOnly) })
      .pipe(map((r) => r.data));
  }

  requestDiscount(body: { invoiceId: number; kind: DiscountKind; value: number; reason: string }): Observable<InvoiceDiscount> {
    return this.http.post<Wrapped<InvoiceDiscount>>(this.discounts, body).pipe(map((r) => r.data));
  }

  decideDiscount(id: number, approve: boolean, note: string | null): Observable<InvoiceDiscount> {
    return this.http.post<Wrapped<InvoiceDiscount>>(`${this.discounts}/${id}/decide`, { approve, note }).pipe(map((r) => r.data));
  }

  // ── expenses
  list(f: ExpenseFilter): Observable<ExpenseList> {
    let params = new HttpParams();
    for (const [k, v] of Object.entries(f)) {
      if (v !== null && v !== undefined && v !== '') params = params.set(k, String(v));
    }
    return this.http.get<Wrapped<ExpenseList>>(this.expenses, { params }).pipe(map((r) => r.data));
  }

  save(body: SaveExpense): Observable<Expense> {
    return body.id
      ? this.http.put<Wrapped<Expense>>(`${this.expenses}/${body.id}`, body).pipe(map((r) => r.data))
      : this.http.post<Wrapped<Expense>>(this.expenses, body).pipe(map((r) => r.data));
  }

  pay(id: number, paymentMethod: string, paymentReference: string | null): Observable<unknown> {
    return this.http.post(`${this.expenses}/${id}/pay`, { paymentMethod, paymentReference });
  }

  remove(id: number): Observable<unknown> {
    return this.http.delete(`${this.expenses}/${id}`);
  }

  categories(activeOnly = false): Observable<ExpenseCategory[]> {
    return this.http
      .get<Wrapped<ExpenseCategory[]>>(`${this.expenses}/categories`, { params: new HttpParams().set('activeOnly', activeOnly) })
      .pipe(map((r) => r.data));
  }

  saveCategory(c: { id?: number | null; name: string; accountCode?: string | null; isActive: boolean }): Observable<number> {
    return c.id
      ? this.http.put<Wrapped<number>>(`${this.expenses}/categories/${c.id}`, c).pipe(map((r) => r.data))
      : this.http.post<Wrapped<number>>(`${this.expenses}/categories`, c).pipe(map((r) => r.data));
  }

  // ── daily close and export
  dailyClose(date: string | null): Observable<DailyClose> {
    let params = new HttpParams();
    if (date) params = params.set('date', date);
    return this.http.get<Wrapped<DailyClose>>(`${this.expenses}/daily-close`, { params }).pipe(map((r) => r.data));
  }

  closeDay(date: string, note: string | null): Observable<DailyClose> {
    return this.http.post<Wrapped<DailyClose>>(`${this.expenses}/daily-close`, { date, note }).pipe(map((r) => r.data));
  }

  reopenDay(date: string): Observable<unknown> {
    return this.http.post(`${this.expenses}/daily-close/reopen`, { date, note: null });
  }

  /** The accounting CSV for a date range, saved through a temporary link. */
  exportCsv(from: string, to: string): Observable<void> {
    return this.http
      .get(`${this.expenses}/export`, { params: new HttpParams().set('from', from).set('to', to), responseType: 'blob' })
      .pipe(
        map((blob) => {
          const url = URL.createObjectURL(blob);
          const a = document.createElement('a');
          a.href = url;
          a.download = from === to ? `kontabiliteti-${from}.csv` : `kontabiliteti-${from}_${to}.csv`;
          a.click();
          setTimeout(() => URL.revokeObjectURL(url), 10_000);
        }),
      );
  }
}

/** Today in the browser's zone as yyyy-MM-dd. */
export function todayIso(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}
