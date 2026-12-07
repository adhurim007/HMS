export type AppointmentStatus =
  | 'Pending'
  | 'Confirmed'
  | 'Completed'
  | 'Cancelled'
  | 'NoShow'
  | number;

export interface AppointmentDto {
  id: number;
  facilityId?: number | null;
  patientId: number;
  doctorId?: number | null;
  departmentId?: number | null;
  scheduledStart: string;
  scheduledEnd?: string | null;
  status: AppointmentStatus;
  reason?: string | null;
  patientName?: string | null;
  medicalRecordNumber?: string | null;
  patientPhone?: string | null;
  doctorName?: string | null;
  departmentName?: string | null;
  serviceItemId?: number | null;
  serviceName?: string | null;
  statusReason?: string | null;
  visitId?: number | null;
  visitStatus?: number | null;
  ticketCode?: string | null;
  ticketStatus?: number | null;
  noShowCount: number;
  hasUnbilledServices: boolean;
}

export interface WaitlistEntryDto {
  id: number;
  patientId: number;
  patientName: string;
  medicalRecordNumber: string;
  patientPhone?: string | null;
  doctorId?: number | null;
  doctorName?: string | null;
  preferredFrom?: string | null;
  preferredTo?: string | null;
  notes?: string | null;
  isUrgent: boolean;
  createdAt: string;
}

/** Index = the number the API sends. */
export const STATUS_NAMES = ['', 'Pending', 'Confirmed', 'Completed', 'Cancelled', 'NoShow'];

export function statusName(s: AppointmentStatus): string {
  return typeof s === 'number' ? (STATUS_NAMES[s] ?? 'Pending') : s;
}

/** Appointment times carry no zone and are clinic time: "2026-12-01T09:00:00". */
export function parseLocal(s: string): Date {
  const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(s);
  return m ? new Date(+m[1], +m[2] - 1, +m[3], +m[4], +m[5]) : new Date(s);
}

/** Local "yyyy-MM-ddTHH:mm", the format of the API. */
export function localInput(d: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}

export interface PagedApiResponse<T> {
  success: boolean;
  items: T[];
  totalCount: number;
}


/** Working hours of one doctor on one date (local time, no zone). */
export interface CalendarWorkHoursDto {
  date: string;
  start: string;
  end: string;
}

export interface CalendarDoctorDto {
  id: number;
  fullName: string;
  departmentId?: number | null;
  slotMinutes: number;
  hours: CalendarWorkHoursDto[];
}

export interface CalendarAppointmentDto {
  id: number;
  doctorId: number;
  patientId: number;
  patientName: string;
  medicalRecordNumber?: string | null;
  start: string;
  end: string;
  status: AppointmentStatus;
  reason?: string | null;
  canMove: boolean;
}

/** Day / week grid: doctors with their hours and appointments; the visible part of the day in minutes from midnight. */
export interface AppointmentCalendarDto {
  from: string;
  to: string;
  dayStartMinutes: number;
  dayEndMinutes: number;
  doctors: CalendarDoctorDto[];
  appointments: CalendarAppointmentDto[];
}
