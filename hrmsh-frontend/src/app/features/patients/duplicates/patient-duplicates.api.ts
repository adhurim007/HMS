import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';

export type DuplicateReason = 'NameAndBirthDate' | 'NameAndPhone' | 'PhoneAndBirthDate' | 'NameOnly' | 'Email';
export type DuplicateConfidence = 'Medium' | 'High';

export interface DuplicatePatient {
  id: number;
  medicalRecordNumber: string;
  fullName: string;
  dateOfBirth?: string | null;
  gender: number;
  phone?: string | null;
  email?: string | null;
  visitCount: number;
  lastVisitAt?: string | null;
  createdAt: string;
}

export interface DuplicatePair {
  a: DuplicatePatient;
  b: DuplicatePatient;
  reason: DuplicateReason;
  confidence: DuplicateConfidence;
}

export interface PossibleDuplicate {
  patient: DuplicatePatient;
  reason: DuplicateReason;
  confidence: DuplicateConfidence;
}

export interface MergeResult {
  keptPatientId: number;
  medicalRecordNumber: string;
  mergedMedicalRecordNumber: string;
  recordsMoved: number;
}

export interface DuplicateProbe {
  fullName?: string | null;
  dateOfBirth?: string | null;
  phone?: string | null;
  email?: string | null;
  excludeId?: number | null;
}

@Injectable({ providedIn: 'root' })
export class PatientDuplicatesService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/patients/duplicates`;

  list(): Observable<DuplicatePair[]> {
    return this.http.get<{ data: DuplicatePair[] }>(this.base).pipe(map((r) => r.data ?? []));
  }

  check(probe: DuplicateProbe): Observable<PossibleDuplicate[]> {
    let params = new HttpParams();
    for (const [k, v] of Object.entries(probe)) {
      if (v !== null && v !== undefined && `${v}`.trim() !== '') params = params.set(k, `${v}`.trim());
    }
    return this.http.get<{ data: PossibleDuplicate[] }>(`${this.base}/check`, { params }).pipe(map((r) => r.data ?? []));
  }

  dismiss(patientIdA: number, patientIdB: number): Observable<void> {
    return this.http.post(`${this.base}/dismiss`, { patientIdA, patientIdB }).pipe(map(() => undefined));
  }

  merge(keepPatientId: number, mergePatientId: number): Observable<MergeResult> {
    return this.http.post<{ data: MergeResult }>(`${this.base}/merge`, { keepPatientId, mergePatientId }).pipe(map((r) => r.data));
  }
}
