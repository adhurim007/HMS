import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export type CertificateType = 'SickLeave' | 'FitnessCertificate' | 'SchoolExcuse' | 'General';
export type DocumentStatus = 'Issued' | 'Cancelled';
export type ReferralUrgency = 'Routine' | 'Urgent' | 'Emergency';
export type ReferralStatus = 'Issued' | 'Scheduled' | 'Completed' | 'Cancelled';

export interface MedicalCertificate {
  id: number;
  number: string;
  patientId: number;
  visitId?: number | null;
  doctorId: number;
  doctorName?: string | null;
  type: CertificateType;
  issuedAt: string;
  validFrom: string;
  validTo?: string | null;
  days?: number | null;
  diagnosisCode?: string | null;
  diagnosis?: string | null;
  showDiagnosis: boolean;
  recommendation?: string | null;
  status: DocumentStatus;
  cancelReason?: string | null;
  verificationCode: string;
}

export interface Referral {
  id: number;
  number: string;
  patientId: number;
  doctorId: number;
  doctorName?: string | null;
  toSpecialty: string;
  toInstitution?: string | null;
  toDoctor?: string | null;
  urgency: ReferralUrgency;
  reason: string;
  clinicalSummary?: string | null;
  diagnosisCode?: string | null;
  diagnosis?: string | null;
  issuedAt: string;
  status: ReferralStatus;
  statusChangedAt?: string | null;
  statusNote?: string | null;
  verificationCode: string;
}

export interface PatientDocuments {
  certificates: MedicalCertificate[];
  referrals: Referral[];
}

export interface DocumentVerification {
  kind: string;
  number: string;
  isValid: boolean;
  statusText: string;
  issuedAt: string;
  validFrom?: string | null;
  validTo?: string | null;
  patientInitials: string;
  patientBirthYear?: number | null;
  doctorName?: string | null;
  hospitalName?: string | null;
}

export interface IssueCertificate {
  patientId: number;
  visitId?: number | null;
  type: CertificateType;
  validFrom: string;
  validTo?: string | null;
  diagnosisCode?: string | null;
  diagnosis?: string | null;
  showDiagnosis: boolean;
  recommendation?: string | null;
}

export interface IssueReferral {
  patientId: number;
  visitId?: number | null;
  toSpecialty: string;
  toInstitution?: string | null;
  toDoctor?: string | null;
  urgency: ReferralUrgency;
  reason: string;
  clinicalSummary?: string | null;
  diagnosisCode?: string | null;
  diagnosis?: string | null;
}

/** Specialties offered in the referral form (free text is also accepted). */
export const SPECIALTIES = [
  'Kardiologji', 'Neurologji', 'Ortopedi', 'Gastroenterologji', 'Pulmologji', 'Endokrinologji', 'Nefrologji', 'Urologji',
  'Gjinekologji', 'Pediatri', 'Dermatologji', 'Okulistikë', 'ORL', 'Psikiatri', 'Kirurgji e përgjithshme', 'Onkologji',
  'Reumatologji', 'Fizioterapi', 'Radiologji', 'Emergjenca',
];

@Injectable({ providedIn: 'root' })
export class ClinicalDocumentsService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/clinical-documents`;

  forPatient(patientId: number): Observable<PatientDocuments> {
    return this.http.get<{ data: PatientDocuments }>(`${this.base}/patients/${patientId}`).pipe(map((r) => r.data));
  }

  issueCertificate(body: IssueCertificate): Observable<MedicalCertificate> {
    return this.http.post<{ data: MedicalCertificate }>(`${this.base}/certificates`, body).pipe(map((r) => r.data));
  }

  cancelCertificate(id: number, reason: string): Observable<void> {
    return this.http.post(`${this.base}/certificates/${id}/cancel`, { reason }).pipe(map(() => undefined));
  }

  issueReferral(body: IssueReferral): Observable<Referral> {
    return this.http.post<{ data: Referral }>(`${this.base}/referrals`, body).pipe(map((r) => r.data));
  }

  referralStatus(id: number, status: ReferralStatus, note: string | null): Observable<Referral> {
    return this.http.post<{ data: Referral }>(`${this.base}/referrals/${id}/status`, { status, note }).pipe(map((r) => r.data));
  }

  verify(code: string): Observable<DocumentVerification> {
    return this.http.get<{ data: DocumentVerification }>(`${this.base}/verify/${encodeURIComponent(code)}`).pipe(map((r) => r.data));
  }

  pdfPath(kind: 'certificates' | 'referrals', id: number): string {
    return `clinical-documents/${kind}/${id}/pdf`;
  }
}
