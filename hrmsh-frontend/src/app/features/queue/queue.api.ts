import { tr } from '../../core/i18n/i18n.service';
export enum QueueTicketStatus {
  Waiting = 0,
  Called = 1,
  InService = 2,
  Completed = 3,
  NoShow = 4,
  Cancelled = 5,
}

export enum QueuePriority {
  Normal = 0,
  Elderly = 1,
  Urgent = 2,
}

export enum QueueTicketAction {
  Recall = 0,
  StartService = 1,
  Complete = 2,
  NoShow = 3,
  Cancel = 4,
  ReturnToQueue = 5,
}

export interface QueueTicketDto {
  id: number;
  code: string;
  patientId: number;
  patientName: string;
  medicalRecordNumber?: string | null;
  departmentId?: number | null;
  departmentName?: string | null;
  doctorId?: number | null;
  doctorName?: string | null;
  appointmentId?: number | null;
  priority: QueuePriority;
  triageLevel?: import('../triage/triage.api').TriageLevel | null;
  triagedAt?: string | null;
  triageTargetMinutes?: number | null;
  isOverdue: boolean;
  status: QueueTicketStatus;
  checkedInAt: string;
  calledAt?: string | null;
  serviceStartedAt?: string | null;
  completedAt?: string | null;
  callCount: number;
  room?: string | null;
  notes?: string | null;
  waitMinutes: number;
}

export interface QueueBoardDto {
  serviceDate: string;
  waiting: number;
  inProgress: number;
  completed: number;
  noShow: number;
  averageWaitMinutes?: number | null;
  tickets: QueueTicketDto[];
}

export interface QueueDisplayCallDto {
  ticketId: number;
  code: string;
  room?: string | null;
  departmentName?: string | null;
  calledAt: string;
  callCount: number;
}

export interface QueueDisplayDto {
  generatedAtUtc: string;
  calls: QueueDisplayCallDto[];
  nextUp: string[];
  waitingCount: number;
}

export interface ApiResponse<T> {
  success: boolean;
  message?: string | null;
  data?: T | null;
}

export const STATUS_META: Record<QueueTicketStatus, { label: string; css: string }> = {
  [QueueTicketStatus.Waiting]: { label: tr('ui.waiting'), css: 'bg-warning-subtle text-warning' },
  [QueueTicketStatus.Called]: { label: tr('ui.called'), css: 'bg-info text-white' },
  [QueueTicketStatus.InService]: { label: tr('ui.inService'), css: 'bg-primary text-white' },
  [QueueTicketStatus.Completed]: { label: tr('ui.completed'), css: 'bg-success-subtle text-success' },
  [QueueTicketStatus.NoShow]: { label: tr('ui.noShow'), css: 'bg-dark-subtle text-body' },
  [QueueTicketStatus.Cancelled]: { label: tr('ui.cancelled'), css: 'bg-danger-subtle text-danger' },
};

export const PRIORITY_META: Record<QueuePriority, { label: string; css: string }> = {
  [QueuePriority.Normal]: { label: tr('ui.normal'), css: 'bg-light text-body' },
  [QueuePriority.Elderly]: { label: tr('ui.elderlyDisabled'), css: 'bg-info-subtle text-info' },
  [QueuePriority.Urgent]: { label: tr('ui.urgent'), css: 'bg-danger text-white' },
};
