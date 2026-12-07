export enum VisitStatus {
  Open = 0,
  Completed = 1,
}

export interface VisitServiceLineDto {
  id: number;
  serviceItemId: number;
  serviceName?: string | null;
  quantity: number;
  unitPrice: number;
  notes?: string | null;
  isBilled: boolean;
}

export interface VisitDto {
  id: number;
  facilityId?: number | null;
  patientId: number;
  patientName?: string | null;
  medicalRecordNumber?: string | null;
  doctorId?: number | null;
  doctorName?: string | null;
  status: VisitStatus;
  hasPrescription: boolean;
  visitDate: string;
  visitFormTemplate: string;
  clinicalDataJson?: string | null;
  chiefComplaint?: string | null;
  notes?: string | null;
  diagnosis?: string | null;
  diagnosisCode?: string | null;
  services?: VisitServiceLineDto[];
}

export interface VisitListDto {
  id: number;
  patientId: number;
  patientName?: string | null;
  medicalRecordNumber?: string | null;
  doctorId?: number | null;
  doctorName?: string | null;
  status: VisitStatus;
  hasPrescription: boolean;
  visitDate: string;
  visitFormTemplate: string;
  chiefComplaint?: string | null;
  diagnosis?: string | null;
  diagnosisCode?: string | null;
}

export interface PagedApiResponse<T> {
  success: boolean;
  items: T[];
  totalCount: number;
}

export enum MyDayState {
  InVisit = 0,
  Waiting = 1,
  Expected = 2,
  Done = 3,
  NoShow = 4,
}

export interface MyDayRowDto {
  state: MyDayState;
  patientId: number;
  patientName: string;
  medicalRecordNumber?: string | null;
  dateOfBirth?: string | null;
  allergies: string[];
  appointmentId?: number | null;
  scheduledStart?: string | null;
  reason?: string | null;
  ticketId?: number | null;
  ticketCode?: string | null;
  ticketStatus?: number | null;
  triageLevel?: import('../triage/triage.api').TriageLevel | null;
  waitMinutes?: number | null;
  visitId?: number | null;
  visitStatus?: VisitStatus | null;
}

export interface MyDayDto {
  date: string;
  doctorName: string;
  staffMemberId: number;
  departmentId?: number | null;
  rows: MyDayRowDto[];
  unfinishedVisits: { id: number; patientId: number; patientName: string; visitDate: string }[];
}
