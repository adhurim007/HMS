import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { ApiService } from '../../core/services/api.service';
import { MyDayDto, VisitDto, VisitListDto, VisitStatus, PagedApiResponse } from './visits.api';

/** A service line: with an id it updates that line, without one it adds a line. */
export interface VisitServicePayload {
  id?: number | null;
  serviceItemId: number;
  quantity: number;
  unitPrice: number | null;
  notes: string | null;
}

export interface VisitsQuery {
  search?: string | null;
  status?: VisitStatus | null;
  patientId?: number | null;
  doctorId?: number | null;
  from?: string | null;
  to?: string | null;
  page: number;
  pageSize: number;
  sortBy?: string | null;
  sortDescending?: boolean;
}

@Injectable({ providedIn: 'root' })
export class VisitsService {
  constructor(private readonly api: ApiService) {}

  getVisits(query: VisitsQuery): Observable<PagedApiResponse<VisitListDto>> {
    const params: Record<string, string> = {
      page: String(query.page),
      pageSize: String(query.pageSize),
    };
    if (query.patientId != null) params['patientId'] = String(query.patientId);
    if (query.doctorId != null) params['doctorId'] = String(query.doctorId);
    if (query.search) params['search'] = query.search;
    if (query.status != null) params['status'] = String(query.status);
    if (query.from) params['from'] = query.from;
    if (query.to) params['to'] = query.to;
    if (query.sortBy) params['sortBy'] = query.sortBy;
    if (query.sortDescending !== undefined)
      params['sortDescending'] = String(query.sortDescending);

    return this.api.get<PagedApiResponse<VisitListDto>>('Visits', params);
  }

  getVisit(id: number): Observable<VisitDto> {
    return this.api
      .get<{ success: boolean; data: VisitDto }>(`Visits/${id}`)
      .pipe(map((x) => x.data));
  }

  createVisit(payload: {
    patientId: number;
    doctorId?: number | null;
    visitDate?: string | null;
    chiefComplaint?: string | null;
    notes?: string | null;
    diagnosis?: string | null;
    diagnosisCode?: string | null;
    clinicalDataJson?: string | null;
    services?: VisitServicePayload[];
  }): Observable<VisitDto> {
    return this.api
      .post<{ success: boolean; data: VisitDto }>('Visits', payload)
      .pipe(map((x) => x.data));
  }

  updateVisit(
    id: number,
    payload: {
      facilityId?: number | null;
      doctorId?: number | null;
      visitDate?: string | null;
      chiefComplaint?: string | null;
      notes?: string | null;
      diagnosis?: string | null;
      diagnosisCode?: string | null;
      clinicalDataJson?: string | null;
      services?: VisitServicePayload[];
    },
  ): Observable<VisitDto> {
    return this.api
      .put<{ success: boolean; data: VisitDto }>(`Visits/${id}`, {
        id,
        ...payload,
      })
      .pipe(map((x) => x.data));
  }

  deleteVisit(id: number): Observable<void> {
    return this.api
      .delete<{ success: boolean }>(`Visits/${id}`)
      .pipe(map(() => void 0));
  }

  /** The visit of an appointment, a waiting-room ticket or a walk-in patient; starting twice returns the same visit. */
  start(payload: { appointmentId?: number | null; queueTicketId?: number | null; patientId?: number | null }): Observable<VisitDto> {
    return this.api.post<{ data: VisitDto }>('Visits/start', payload).pipe(map((x) => x.data));
  }

  complete(id: number): Observable<VisitDto> {
    return this.api.post<{ data: VisitDto }>(`Visits/${id}/complete`, {}).pipe(map((x) => x.data));
  }

  reopen(id: number): Observable<VisitDto> {
    return this.api.post<{ data: VisitDto }>(`Visits/${id}/reopen`, {}).pipe(map((x) => x.data));
  }

  myDay(): Observable<MyDayDto> {
    return this.api.get<{ data: MyDayDto }>('Visits/my-day').pipe(map((x) => x.data));
  }
}
