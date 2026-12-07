import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { ApiService } from '../../core/services/api.service';
import { AppointmentCalendarDto, AppointmentDto, PagedApiResponse, WaitlistEntryDto } from './appointments.api';

export interface AppointmentsQuery {
  pageNumber: number;
  pageSize: number;
  sortBy?: string | null;
  sortDesc?: boolean;
  search?: string | null;
  facilityId?: number | null;
  patientId?: number | null;
  doctorId?: number | null;
  departmentId?: number | null;
  from?: string | null;
  to?: string | null;
  status?: string | null;
}

@Injectable({ providedIn: 'root' })
export class AppointmentsService {
  constructor(private readonly api: ApiService) {}

  getAppointments(query: AppointmentsQuery): Observable<PagedApiResponse<AppointmentDto>> {
    const params: Record<string, string> = {
      pageNumber: String(query.pageNumber),
      pageSize: String(query.pageSize),
    };
    if (query.sortBy) {
      params['sortBy'] = query.sortBy;
      params['sortDesc'] = String(!!query.sortDesc);
    }
    if (query.search) {
      params['search'] = query.search;
    }
    if (query.facilityId != null) params['facilityId'] = String(query.facilityId);
    if (query.patientId != null) params['patientId'] = String(query.patientId);
    if (query.doctorId != null) params['doctorId'] = String(query.doctorId);
    if (query.departmentId != null)
      params['departmentId'] = String(query.departmentId);
    if (query.from) params['from'] = query.from;
    if (query.to) params['to'] = query.to;
    if (query.status) params['status'] = query.status as string;

    return this.api.get<PagedApiResponse<AppointmentDto>>('Appointments', params);
  }

  getAppointment(id: number): Observable<AppointmentDto> {
    return this.api
      .get<{ success: boolean; data: AppointmentDto }>(`Appointments/${id}`)
      .pipe(map((x) => x.data));
  }

  createAppointment(payload: {
    facilityId?: number | null;
    patientId: number;
    doctorId?: number | null;
    departmentId?: number | null;
    scheduledStart: string;
    scheduledEnd?: string | null;
    reason?: string | null;
    serviceItemId?: number | null;
    waitlistEntryId?: number | null;
  }): Observable<AppointmentDto> {
    return this.api
      .post<{ success: boolean; data: AppointmentDto }>('Appointments', payload)
      .pipe(map((x) => x.data));
  }

  updateAppointment(
    id: number,
    payload: {
      facilityId?: number | null;
      doctorId?: number | null;
      departmentId?: number | null;
      scheduledStart: string;
      scheduledEnd?: string | null;
      reason?: string | null;
      serviceItemId?: number | null;
    },
  ): Observable<AppointmentDto> {
    return this.api
      .put<{ success: boolean; data: AppointmentDto }>(`Appointments/${id}`, {
        id,
        ...payload,
      })
      .pipe(map((x) => x.data));
  }

  changeStatus(id: number, status: string, reason: string | null = null): Observable<void> {
    return this.api
      .patch<{ success: boolean }>(`Appointments/${id}/status?status=${status}${reason ? '&reason=' + encodeURIComponent(reason) : ''}`, {})
      .pipe(map(() => void 0));
  }

  /** Patients waiting for a free appointment; with a date, those whom that day suits. */
  getWaitlist(doctorId?: number | null, date?: string | null): Observable<WaitlistEntryDto[]> {
    const params: Record<string, string> = {};
    if (doctorId) params['doctorId'] = String(doctorId);
    if (date) params['date'] = date;
    return this.api.get<{ data: WaitlistEntryDto[] }>('Appointments/waitlist', params).pipe(map((x) => x.data));
  }

  addToWaitlist(payload: { patientId: number; doctorId: number | null; preferredFrom: string | null; preferredTo: string | null; notes: string | null; isUrgent: boolean }): Observable<WaitlistEntryDto> {
    return this.api.post<{ data: WaitlistEntryDto }>('Appointments/waitlist', payload).pipe(map((x) => x.data));
  }

  removeFromWaitlist(id: number): Observable<void> {
    return this.api.post<{ success: boolean }>(`Appointments/waitlist/${id}/remove`, {}).pipe(map(() => void 0));
  }

  /** Day / week grid (at most 14 days). Dates are local yyyy-MM-dd. */
  getCalendar(from: string, to: string, doctorIds: number[] = []): Observable<AppointmentCalendarDto> {
    const params: Record<string, string> = { from, to };
    let path = 'Appointments/calendar';
    if (doctorIds.length) path += '?' + doctorIds.map((id) => `doctorIds=${id}`).join('&');
    return this.api.get<{ success: boolean; data: AppointmentCalendarDto }>(path, params).pipe(map((x) => x.data));
  }

  /** Drag and drop: new start (local, no zone) and optionally another doctor; the length is kept. */
  reschedule(id: number, newStart: string, newDoctorId: number | null): Observable<AppointmentDto> {
    return this.api
      .put<{ success: boolean; data: AppointmentDto }>(`Appointments/${id}/reschedule`, { newStart, newDoctorId })
      .pipe(map((x) => x.data));
  }
}

