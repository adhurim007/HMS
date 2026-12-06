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
