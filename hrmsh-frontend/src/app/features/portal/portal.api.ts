import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface PortalAppointment {
  id: number;
  start: string;
  end?: string | null;
  doctor?: string | null;
  department?: string | null;
  status: string;
  reason?: string | null;
  canCancel: boolean;
}

export interface PortalOverview {
  fullName: string;
  medicalRecordNumber: string;
  email?: string | null;
  phone?: string | null;
  address?: string | null;
  dateOfBirth?: string | null;
  upcomingAppointments: PortalAppointment[];
  balance: number;
  unpaidInvoices: number;
  resultsLast90Days: number;
  prescriptions: number;
}

export interface PortalVisit {
  id: number;
  date: string;
  doctor?: string | null;
  department?: string | null;
  diagnosis?: string | null;
  diagnosisCode?: string | null;
}

export interface PortalResultRow {
  test: string;
  value: string;
  unit?: string | null;
  referenceRange?: string | null;
  flag: string;
}

export interface PortalLabOrder {
  id: number;
  orderedAt: string;
  validatedAt?: string | null;
  doctor?: string | null;
  results: PortalResultRow[];
}

export interface PortalPrescription {
  id: number;
  date: string;
  doctor?: string | null;
  status: string;
  items: { medicine: string; dosage?: string | null; frequency?: string | null; duration?: string | null; quantity: number; instructions?: string | null }[];
}

export interface PortalInvoice {
  id: number;
  number: string;
  date: string;
  total: number;
  insurerShare: number;
  patientShare: number;
  patientPaid: number;
  balance: number;
  status: string;
}

export interface PortalDoctor {
  id: number;
  fullName: string;
  specialty?: string | null;
  department?: string | null;
}

export interface PortalSlot {
  start: string;
  end: string;
}

export type PortalDocumentKind = 'lab-report' | 'prescription' | 'invoice';

@Injectable({ providedIn: 'root' })
export class PortalService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/portal`;

  private get<T>(path: string, params?: HttpParams): Observable<T> {
    return this.http.get<{ data: T }>(`${this.base}/${path}`, { params }).pipe(map((r) => r.data));
  }

  activate(body: { medicalRecordNumber: string; dateOfBirth: string; code: string; email: string; password: string }): Observable<void> {
    return this.http.post(`${this.base}/activate`, body).pipe(map(() => undefined));
  }

  overview(): Observable<PortalOverview> {
    return this.get('overview');
  }

  appointments(): Observable<PortalAppointment[]> {
    return this.get('appointments');
  }

  cancel(id: number): Observable<void> {
    return this.http.post(`${this.base}/appointments/${id}/cancel`, {}).pipe(map(() => undefined));
  }

  doctors(): Observable<PortalDoctor[]> {
    return this.get('doctors');
  }

  slots(doctorId: number, from: string, days = 7): Observable<PortalSlot[]> {
    return this.get(`doctors/${doctorId}/slots`, new HttpParams().set('from', from).set('days', days));
  }

  book(doctorId: number, start: string, reason: string | null): Observable<PortalAppointment> {
    return this.http.post<{ data: PortalAppointment }>(`${this.base}/appointments`, { doctorId, start, reason }).pipe(map((r) => r.data));
  }

  visits(): Observable<PortalVisit[]> {
    return this.get('visits');
  }

  results(): Observable<PortalLabOrder[]> {
    return this.get('results');
  }

  prescriptions(): Observable<PortalPrescription[]> {
    return this.get('prescriptions');
  }

  invoices(): Observable<PortalInvoice[]> {
    return this.get('invoices');
  }

  updateProfile(body: { phone: string | null; email: string | null; address: string | null }): Observable<void> {
    return this.http.put(`${this.base}/profile`, body).pipe(map(() => undefined));
  }

  /** Opens one of the patient's PDFs in a new tab (tab opened inside the click so pop-up blockers allow it). */
  openDocument(kind: PortalDocumentKind, id: number): Observable<Blob> {
    const tab = window.open('', '_blank');
    return new Observable<Blob>((sub) => {
      this.http.get(`${this.base}/documents/${kind}/${id}`, { responseType: 'blob' }).subscribe({
        next: (blob) => {
          const url = URL.createObjectURL(blob);
          if (tab) tab.location.href = url;
          else window.open(url, '_blank');
          setTimeout(() => URL.revokeObjectURL(url), 60_000);
          sub.next(blob);
          sub.complete();
        },
        error: (err) => {
          tab?.close();
          sub.error(err);
        },
      });
    });
  }
}

export const STATUS_LABEL: Record<string, { label: string; cls: string }> = {
  Pending: { label: 'Awaiting confirmation', cls: 'bg-warning-subtle text-warning' },
  Confirmed: { label: 'Confirmed', cls: 'bg-success-subtle text-success' },
  Completed: { label: 'Completed', cls: 'bg-secondary-subtle text-secondary' },
  Cancelled: { label: 'Cancelled', cls: 'bg-danger-subtle text-danger' },
  NoShow: { label: 'Missed', cls: 'bg-danger-subtle text-danger' },
};
