import { Injectable } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import {
  ApiResponse,
  QueueBoardDto,
  QueueDisplayDto,
  QueuePriority,
  QueueTicketAction,
  QueueTicketDto,
} from './queue.api';

@Injectable({ providedIn: 'root' })
export class QueueService {
  constructor(private readonly api: ApiService) {}

  board(departmentId?: number | null, doctorId?: number | null): Observable<QueueBoardDto> {
    const params: Record<string, string> = {};
    if (departmentId) params['departmentId'] = String(departmentId);
    if (doctorId) params['doctorId'] = String(doctorId);
    return this.api.get<ApiResponse<QueueBoardDto>>('queue/board', params).pipe(map((r) => r.data as QueueBoardDto));
  }

  display(departmentId?: number | null): Observable<QueueDisplayDto> {
    const params: Record<string, string> = {};
    if (departmentId) params['departmentId'] = String(departmentId);
    return this.api.get<ApiResponse<QueueDisplayDto>>('queue/display', params).pipe(map((r) => r.data as QueueDisplayDto));
  }

  checkIn(payload: {
    patientId: number;
    departmentId?: number | null;
    doctorId?: number | null;
    appointmentId?: number | null;
    priority: QueuePriority;
    notes?: string | null;
  }): Observable<QueueTicketDto> {
    return this.api.post<ApiResponse<QueueTicketDto>>('queue/check-in', payload).pipe(map((r) => r.data as QueueTicketDto));
  }

  callNext(departmentId: number | null, doctorId: number | null, room: string | null): Observable<QueueTicketDto | null> {
    return this.api
      .post<ApiResponse<QueueTicketDto | null>>('queue/call-next', { departmentId, doctorId, room })
      .pipe(map((r) => r.data ?? null));
  }

  act(ticketId: number, action: QueueTicketAction, room?: string | null): Observable<QueueTicketDto> {
    return this.api
      .post<ApiResponse<QueueTicketDto>>(`queue/tickets/${ticketId}/action`, { action, room: room ?? null })
      .pipe(map((r) => r.data as QueueTicketDto));
  }
}
