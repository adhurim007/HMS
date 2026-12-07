import { tr } from '../../core/i18n/i18n.service';
import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map, tap } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { environment } from '../../../environments/environment';

export enum ClaimStatus {
  Draft = 0,
  Submitted = 1,
  Approved = 2,
  PartiallyApproved = 3,
  Rejected = 4,
  Paid = 5,
  Cancelled = 6,
}

export const CLAIM_STATUS_META: Record<ClaimStatus, { label: string; css: string; icon: string }> = {
  [ClaimStatus.Draft]: { label: tr('ui.draft'), css: 'bg-light text-body', icon: 'ri-draft-line' },
  [ClaimStatus.Submitted]: { label: tr('ui.submitted'), css: 'bg-info-subtle text-info', icon: 'ri-send-plane-line' },
  [ClaimStatus.Approved]: { label: tr('ui.approved'), css: 'bg-primary-subtle text-primary', icon: 'ri-checkbox-circle-line' },
  [ClaimStatus.PartiallyApproved]: { label: tr('ui.partiallyApproved'), css: 'bg-warning-subtle text-warning', icon: 'ri-contrast-line' },
  [ClaimStatus.Rejected]: { label: tr('ui.rejected'), css: 'bg-danger-subtle text-danger', icon: 'ri-close-circle-line' },
  [ClaimStatus.Paid]: { label: tr('ui.paid'), css: 'bg-success-subtle text-success', icon: 'ri-money-euro-circle-line' },
  [ClaimStatus.Cancelled]: { label: tr('ui.cancelled'), css: 'bg-light text-muted', icon: 'ri-forbid-line' },
};

export interface InsurancePlanDto {
  id: number;
  insurerId: number;
  name: string;
  servicesCoveragePercent: number;
  laboratoryCoveragePercent: number;
  pharmacyCoveragePercent: number;
  copayPerInvoice: number;
  annualLimit?: number | null;
  isActive: boolean;
}

export interface InsurerDto {
  id: number;
  name: string;
  code?: string | null;
  phone?: string | null;
  email?: string | null;
  paymentTermsDays: number;
  isActive: boolean;
  plans: InsurancePlanDto[];
}

export interface PatientInsuranceDto {
  id: number;
  patientId: number;
  insurancePlanId: number;
  planName: string;
  insurerId: number;
  insurerName: string;
  policyNumber: string;
  holderName?: string | null;
  validFrom: string;
  validTo?: string | null;
  isPrimary: boolean;
  isActive: boolean;
  isValidToday: boolean;
}

export interface ClaimDto {
  id: number;
  claimNumber: string;
  invoiceId: number;
  invoiceNumber: string;
  patientId: number;
  patientName: string;
  insurerId: number;
  insurerName: string;
  policyNumber: string;
  claimedAmount: number;
  approvedAmount?: number | null;
  paidAmount: number;
  status: ClaimStatus;
  createdAt: string;
  submittedAt?: string | null;
  decidedAt?: string | null;
  paidAt?: string | null;
  decisionNote?: string | null;
  daysOutstanding?: number | null;
  isOverdue: boolean;
}

export interface InvoiceInsuranceDto {
  invoiceId: number;
  totalAmount: number;
  insurerAmount: number;
  patientAmount: number;
  patientPaid: number;
  insurerPaid: number;
  patientInsuranceId?: number | null;
  policyLabel?: string | null;
  claim?: ClaimDto | null;
}

interface ApiResponse<T> {
  success: boolean;
  data?: T | null;
}

@Injectable({ providedIn: 'root' })
export class InsuranceService {
  private readonly api = inject(ApiService);
  private readonly http = inject(HttpClient);

  insurers(includeInactive = false): Observable<InsurerDto[]> {
    return this.api
      .get<ApiResponse<InsurerDto[]>>('insurance/insurers', includeInactive ? { includeInactive: 'true' } : {})
      .pipe(map((r) => r.data ?? []));
  }

  saveInsurer(id: number | null, body: Partial<InsurerDto>): Observable<number> {
    const req = id ? this.api.put<ApiResponse<number>>(`insurance/insurers/${id}`, body) : this.api.post<ApiResponse<number>>('insurance/insurers', body);
    return req.pipe(map((r) => r.data as number));
  }

  savePlan(insurerId: number, id: number | null, body: Partial<InsurancePlanDto>): Observable<InsurancePlanDto> {
    const path = id ? `insurance/insurers/${insurerId}/plans/${id}` : `insurance/insurers/${insurerId}/plans`;
    const req = id ? this.api.put<ApiResponse<InsurancePlanDto>>(path, body) : this.api.post<ApiResponse<InsurancePlanDto>>(path, body);
    return req.pipe(map((r) => r.data as InsurancePlanDto));
  }

  policies(patientId: number): Observable<PatientInsuranceDto[]> {
    return this.api.get<ApiResponse<PatientInsuranceDto[]>>(`insurance/patients/${patientId}/policies`).pipe(map((r) => r.data ?? []));
  }

  savePolicy(patientId: number, id: number | null, body: {
    insurancePlanId: number; policyNumber: string; holderName?: string | null; validFrom: string; validTo?: string | null; isPrimary: boolean; isActive: boolean;
  }): Observable<number> {
    const path = id ? `insurance/patients/${patientId}/policies/${id}` : `insurance/patients/${patientId}/policies`;
    const req = id ? this.api.put<ApiResponse<number>>(path, body) : this.api.post<ApiResponse<number>>(path, body);
    return req.pipe(map((r) => r.data as number));
  }

  invoiceCoverage(invoiceId: number): Observable<InvoiceInsuranceDto> {
    return this.api.get<ApiResponse<InvoiceInsuranceDto>>(`insurance/invoices/${invoiceId}`).pipe(map((r) => r.data as InvoiceInsuranceDto));
  }

  apply(invoiceId: number, patientInsuranceId: number | null): Observable<InvoiceInsuranceDto> {
    return this.api
      .post<ApiResponse<InvoiceInsuranceDto>>(`insurance/invoices/${invoiceId}/apply`, { patientInsuranceId })
      .pipe(map((r) => r.data as InvoiceInsuranceDto));
  }

  claims(q: { status?: ClaimStatus | null; insurerId?: number | null; overdueOnly?: boolean; page: number; pageSize: number }) {
    const params: Record<string, string> = { page: String(q.page), pageSize: String(q.pageSize) };
    if (q.status !== null && q.status !== undefined) params['status'] = String(q.status);
    if (q.insurerId) params['insurerId'] = String(q.insurerId);
    if (q.overdueOnly) params['overdueOnly'] = 'true';
    return this.api.get<{ items: ClaimDto[]; totalCount: number }>('insurance/claims', params);
  }

  submit(claimIds: number[]): Observable<number> {
    return this.api.post<ApiResponse<number>>('insurance/claims/submit', { claimIds }).pipe(map((r) => r.data ?? 0));
  }

  decide(id: number, approvedAmount: number, note: string | null): Observable<ClaimDto> {
    return this.api.post<ApiResponse<ClaimDto>>(`insurance/claims/${id}/decision`, { approvedAmount, note }).pipe(map((r) => r.data as ClaimDto));
  }

  pay(id: number, amount: number, reference: string | null): Observable<ClaimDto> {
    return this.api.post<ApiResponse<ClaimDto>>(`insurance/claims/${id}/payments`, { amount, reference }).pipe(map((r) => r.data as ClaimDto));
  }

  remittance(insurerId: number, totalAmount: number, reference: string): Observable<{ allocated: number; unallocated: number; claimsTouched: number; claimsPaid: number }> {
    return this.api
      .post<ApiResponse<{ allocated: number; unallocated: number; claimsTouched: number; claimsPaid: number }>>('insurance/remittances', { insurerId, totalAmount, reference })
      .pipe(map((r) => r.data!));
  }

  /** Downloads the claims CSV (auth header added by the interceptor). */
  exportCsv(insurerId: number | null, status: ClaimStatus | null): Observable<Blob> {
    const params: Record<string, string> = {};
    if (insurerId) params['insurerId'] = String(insurerId);
    if (status !== null) params['status'] = String(status);
    return this.http.get(`${environment.apiUrl}/insurance/claims/export`, { params, responseType: 'blob' }).pipe(
      tap((blob) => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `claims-${new Date().toISOString().slice(0, 10)}.csv`;
        a.click();
        setTimeout(() => URL.revokeObjectURL(url), 10_000);
      }),
    );
  }
}
