import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export enum StaffShiftKind {
  Morning = 0,
  Evening = 1,
  Night = 2,
  Day = 3,
  OnCall = 4,
  Custom = 5,
}

export enum StaffLeaveKind {
  Annual = 0,
  Sick = 1,
  Unpaid = 2,
  Training = 3,
  Other = 4,
}

export enum StaffLeaveStatus {
  Requested = 0,
  Approved = 1,
  Rejected = 2,
  Cancelled = 3,
}

/** Default local times of each kind (end not after start = next day). */
export const SHIFT_TIMES: Record<StaffShiftKind, [string, string]> = {
  [StaffShiftKind.Morning]: ['07:00', '15:00'],
  [StaffShiftKind.Evening]: ['15:00', '23:00'],
  [StaffShiftKind.Night]: ['23:00', '07:00'],
  [StaffShiftKind.Day]: ['08:00', '16:00'],
  [StaffShiftKind.OnCall]: ['08:00', '08:00'],
  [StaffShiftKind.Custom]: ['09:00', '17:00'],
};

export interface RosterShift {
  id: number;
  date: string;
  start: string;
  end: string;
  kind: StaffShiftKind;
  hours: number;
  departmentId?: number | null;
  note?: string | null;
}

export interface RosterLeave {
  id: number;
  fromDate: string;
  toDate: string;
  kind: StaffLeaveKind;
  status: StaffLeaveStatus;
}

export interface RosterStaff {
  id: number;
  fullName: string;
  staffType: number;
  departmentId?: number | null;
  departmentName?: string | null;
  hours: number;
  shifts: RosterShift[];
  leaves: RosterLeave[];
}

export interface Roster {
  from: string;
  to: string;
  days: { date: string; onShift: number; onCall: string[]; onLeave: number }[];
  staff: RosterStaff[];
  canEdit: boolean;
}

export interface StaffLeave {
  id: number;
  staffMemberId: number;
  staffName: string;
  kind: StaffLeaveKind;
  fromDate: string;
  toDate: string;
  days: number;
  status: StaffLeaveStatus;
  reason?: string | null;
  requestedAt: string;
  requestedByName?: string | null;
  decidedAt?: string | null;
  decidedByName?: string | null;
  decisionNote?: string | null;
}

interface Wrapped<T> {
  data: T;
}

@Injectable({ providedIn: 'root' })
export class StaffRosterService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/staff-roster`;

  roster(from: string, days: number, departmentId: number | null, staffType: number | null): Observable<Roster> {
    let params = new HttpParams().set('from', from).set('days', days);
    if (departmentId) params = params.set('departmentId', departmentId);
    if (staffType) params = params.set('staffType', staffType);
    return this.http.get<Wrapped<Roster>>(this.base, { params }).pipe(map((r) => r.data));
  }

  saveShift(body: { id?: number | null; staffMemberId: number; date: string; start: string; end: string; kind: StaffShiftKind; note?: string | null }): Observable<number> {
    return this.http.post<Wrapped<number>>(`${this.base}/shifts`, body).pipe(map((r) => r.data));
  }

  deleteShift(id: number): Observable<unknown> {
    return this.http.delete(`${this.base}/shifts/${id}`);
  }

  copyWeek(fromWeekStart: string, toWeekStart: string): Observable<{ copied: number; skipped: number }> {
    return this.http.post<Wrapped<{ copied: number; skipped: number }>>(`${this.base}/copy-week`, { fromWeekStart, toWeekStart }).pipe(map((r) => r.data));
  }

  leaves(status: StaffLeaveStatus | null): Observable<StaffLeave[]> {
    let params = new HttpParams();
    if (status !== null) params = params.set('status', status);
    return this.http.get<Wrapped<StaffLeave[]>>(`${this.base}/leaves`, { params }).pipe(map((r) => r.data));
  }

  requestLeave(body: { staffMemberId?: number | null; kind: StaffLeaveKind; fromDate: string; toDate: string; reason?: string | null }): Observable<StaffLeave> {
    return this.http.post<Wrapped<StaffLeave>>(`${this.base}/leaves`, body).pipe(map((r) => r.data));
  }

  decideLeave(id: number, approve: boolean, note: string | null, removeShifts: boolean): Observable<StaffLeave> {
    return this.http.post<Wrapped<StaffLeave>>(`${this.base}/leaves/${id}/decide`, { approve, note, removeShifts }).pipe(map((r) => r.data));
  }

  cancelLeave(id: number): Observable<unknown> {
    return this.http.post(`${this.base}/leaves/${id}/cancel`, {});
  }
}

export function isoDate(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

export function addDays(iso: string, n: number): string {
  const [y, m, d] = iso.split('-').map(Number);
  return isoDate(new Date(y, m - 1, d + n));
}

export function mondayOf(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  const dt = new Date(y, m - 1, d);
  const shift = (dt.getDay() + 6) % 7;
  return isoDate(new Date(y, m - 1, d - shift));
}
