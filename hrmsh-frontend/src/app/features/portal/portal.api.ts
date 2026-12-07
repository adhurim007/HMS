import { tr } from '../../core/i18n/i18n.service';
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

/** API enums arrive as numbers; these arrays give the name of each value (index = value). */
export const THREAD_CATEGORIES = ['General', 'Appointment', 'Results', 'Prescription', 'Billing'] as const;
export type PortalThreadCategory = 0 | 1 | 2 | 3 | 4;
export enum PortalThreadStatus { Open = 0, Closed = 1 }
export const NOTICE_KINDS = ['Message', 'Result', 'Appointment', 'Invoice'] as const;

export interface PortalThread {
  id: number;
  patientId: number;
  patientName: string;
  medicalRecordNumber?: string | null;
  doctorId?: number | null;
  doctorName?: string | null;
  category: PortalThreadCategory;
  subject: string;
  status: PortalThreadStatus;
  lastMessageAt: string;
  unread: boolean;
  lastMessagePreview?: string | null;
}

export interface PortalMessage {
  id: number;
  fromPatient: boolean;
  authorName: string;
  body: string;
  sentAt: string;
}

export interface PortalThreadDetail {
  thread: PortalThread;
  messages: PortalMessage[];
}

export interface PortalFamilyMember {
  patientId: number;
  fullName: string;
  medicalRecordNumber: string;
  dateOfBirth?: string | null;
  relationship: string;
  isSelf: boolean;
}


export interface PortalNotice {
  /** Index into NOTICE_KINDS. */
  kind: number;
  title: string;
  at: string;
  link: string;
  relatedId?: number | null;
}

/** Family member whose record the portal shows (sent as X-Portal-Patient by the HTTP interceptor). */
export const PORTAL_PATIENT_KEY = 'hms.portalPatient';
export const PORTAL_PATIENT_HEADER = 'X-Portal-Patient';

export function actingPortalPatient(): string | null {
  try { return sessionStorage.getItem(PORTAL_PATIENT_KEY); } catch { return null; }
}

export function setActingPortalPatient(id: number | null): void {
  try {
    if (id === null) sessionStorage.removeItem(PORTAL_PATIENT_KEY);
    else sessionStorage.setItem(PORTAL_PATIENT_KEY, String(id));
  } catch { /* storage unavailable */ }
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

  family(): Observable<PortalFamilyMember[]> {
    return this.get('family');
  }

  notices(): Observable<PortalNotice[]> {
    return this.get('notices');
  }

  threads(): Observable<PortalThread[]> {
    return this.get('messages');
  }

  thread(id: number): Observable<PortalThreadDetail> {
    return this.get(`messages/${id}`);
  }

  startThread(body: { category: PortalThreadCategory; subject: string; body: string; doctorId: number | null }): Observable<number> {
    return this.http.post<{ data: { id: number } }>(`${this.base}/messages`, body).pipe(map((r) => r.data.id));
  }

  reply(id: number, body: string): Observable<PortalMessage> {
    return this.http.post<{ data: PortalMessage }>(`${this.base}/messages/${id}/reply`, { body }).pipe(map((r) => r.data));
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
  Pending: { label: tr('ui.awaitingConfirmation'), cls: 'bg-warning-subtle text-warning' },
  Confirmed: { label: tr('ui.confirmed'), cls: 'bg-success-subtle text-success' },
  Completed: { label: tr('ui.completed'), cls: 'bg-secondary-subtle text-secondary' },
  Cancelled: { label: tr('ui.cancelled'), cls: 'bg-danger-subtle text-danger' },
  NoShow: { label: tr('ui.missed'), cls: 'bg-danger-subtle text-danger' },
};
