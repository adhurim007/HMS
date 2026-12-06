import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { ApiService } from '../../core/services/api.service';

/** 0 = confirmed by the doctor in the system, 1 = told by phone, 2 = told in person. */
export type CriticalAlertChannel = 0 | 1 | 2;

export interface LabCriticalAlertDto {
  id: number;
  patientId: number;
  patientName: string;
  medicalRecordNumber?: string | null;
  laboratoryOrderId: number;
  testName: string;
  value: string;
  unit?: string | null;
  referenceRange?: string | null;
  doctorId?: number | null;
  doctorName?: string | null;
  raisedAt: string;
  acknowledgedAt?: string | null;
  acknowledgedByName?: string | null;
  channel?: CriticalAlertChannel | null;
  communicatedTo?: string | null;
  note?: string | null;
  isMine: boolean;
  needsCall: boolean;
}

/** Roles that receive critical laboratory values (the API refuses the others). */
export const CRITICAL_ALERT_ROLES = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Laboratory', 'Laboratori'];

@Injectable({ providedIn: 'root' })
export class CriticalAlertsService {
  private readonly api = inject(ApiService);

  list(openOnly: boolean, days = 7): Observable<LabCriticalAlertDto[]> {
    return this.api
      .get<{ data: LabCriticalAlertDto[] }>('lab-critical-alerts', { openOnly: String(openOnly), days: String(days) })
      .pipe(map((r) => r.data ?? []));
  }

  mine(): Observable<LabCriticalAlertDto[]> {
    return this.api.get<{ data: LabCriticalAlertDto[] }>('lab-critical-alerts/mine').pipe(map((r) => r.data ?? []));
  }

  acknowledge(id: number, body: { channel: CriticalAlertChannel; communicatedTo?: string | null; note?: string | null }): Observable<LabCriticalAlertDto> {
    return this.api.post<{ data: LabCriticalAlertDto }>(`lab-critical-alerts/${id}/acknowledge`, body).pipe(map((r) => r.data));
  }
}
