import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export enum ShiftKind {
  Morning = 0,
  Evening = 1,
  Night = 2,
}

export enum NursingTaskCategory {
  Vitals = 0,
  Care = 1,
  Procedure = 2,
  Observation = 3,
  Other = 4,
}

export enum NursingTaskStatus {
  Open = 0,
  Done = 1,
  Skipped = 2,
  Cancelled = 3,
}

export interface NursingTaskDto {
  id: number;
  admissionId: number;
  title: string;
  category: NursingTaskCategory;
  dueAt: string;
  repeatEveryHours: number | null;
  details: string | null;
  status: NursingTaskStatus;
  overdue: boolean;
  completedAt: string | null;
  completedByName: string | null;
  completionNote: string | null;
  createdByName: string | null;
}

export interface NursingHandoverDto {
  id: number;
  admissionId: number;
  shiftDate: string;
  shift: ShiftKind;
  situation: string;
  background: string | null;
  assessment: string | null;
  recommendation: string | null;
  writtenAt: string;
  authorName: string | null;
  acknowledgedAt: string | null;
  acknowledgedByName: string | null;
  mine: boolean;
}

export interface ShiftPatientDto {
  admissionId: number;
  patientId: number;
  patientName: string;
  medicalRecordNumber: string;
  age: number | null;
  wardName: string;
  bedCode: string;
  dayOfStay: number;
  diagnosis: string | null;
  news2Score: number | null;
  news2Risk: number | null;
  vitalsAt: string | null;
  activeAllergies: number;
  medsScheduled: number;
  medsGiven: number;
  medsDue: number;
  medsOverdue: number;
  medsNotGiven: number;
  tasks: NursingTaskDto[];
  incomingHandover: NursingHandoverDto | null;
  outgoingHandover: NursingHandoverDto | null;
}

export interface ShiftBoardDto {
  shiftDate: string;
  shift: ShiftKind;
  startsAt: string;
  endsAt: string;
  isCurrent: boolean;
  patients: ShiftPatientDto[];
}

export interface HandoverDraftDto {
  situation: string;
  background: string;
  assessment: string;
  recommendation: string;
}

export interface SbarInput {
  situation: string;
  background: string | null;
  assessment: string | null;
  recommendation: string | null;
}

interface Envelope<T> {
  success: boolean;
  data: T;
}

@Injectable({ providedIn: 'root' })
export class NursingService {
  private readonly api = inject(ApiService);

  board(q: { wardId?: number | null; date?: string | null; shift?: ShiftKind | null }): Observable<ShiftBoardDto> {
    const params: Record<string, string> = {};
    if (q.wardId) params['wardId'] = String(q.wardId);
    if (q.date) params['date'] = q.date;
    if (q.shift !== null && q.shift !== undefined) params['shift'] = String(q.shift);
    return this.api.get<Envelope<ShiftBoardDto>>('nursing/board', params).pipe(map((r) => r.data));
  }

  createTask(admissionId: number, body: { title: string; category: NursingTaskCategory; dueAt: string; repeatEveryHours: number | null; details: string | null }): Observable<NursingTaskDto> {
    return this.api.post<Envelope<NursingTaskDto>>(`nursing/admissions/${admissionId}/tasks`, { admissionId, ...body }).pipe(map((r) => r.data));
  }

  complete(taskId: number, status: NursingTaskStatus, note: string | null): Observable<NursingTaskDto> {
    return this.api.post<Envelope<NursingTaskDto>>(`nursing/tasks/${taskId}/complete`, { status, note }).pipe(map((r) => r.data));
  }

  cancel(taskId: number): Observable<unknown> {
    return this.api.post(`nursing/tasks/${taskId}/cancel`, {});
  }

  draft(admissionId: number): Observable<HandoverDraftDto> {
    return this.api.get<Envelope<HandoverDraftDto>>(`nursing/admissions/${admissionId}/handover-draft`).pipe(map((r) => r.data));
  }

  saveHandover(admissionId: number, body: SbarInput): Observable<NursingHandoverDto> {
    return this.api.post<Envelope<NursingHandoverDto>>(`nursing/admissions/${admissionId}/handovers`, { admissionId, ...body }).pipe(map((r) => r.data));
  }

  acknowledge(id: number): Observable<NursingHandoverDto> {
    return this.api.post<Envelope<NursingHandoverDto>>(`nursing/handovers/${id}/acknowledge`, {}).pipe(map((r) => r.data));
  }
}
