import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export enum BedStatus {
  Available = 0,
  Occupied = 1,
  Cleaning = 2,
  OutOfService = 3,
}

export enum DischargeDisposition {
  Home = 0,
  TransferredToOtherHospital = 1,
  AgainstMedicalAdvice = 2,
  Deceased = 3,
}

export enum News2Risk {
  Low = 0,
  LowMedium = 1,
  Medium = 2,
  High = 3,
}

export interface WardDto {
  id: number;
  facilityId: number;
  departmentId?: number | null;
  name: string;
  code?: string | null;
  floor?: string | null;
  dailyRate: number;
  isActive: boolean;
}

export interface BedOccupantDto {
  admissionId: number;
  patientId: number;
  patientName: string;
  medicalRecordNumber?: string | null;
  admittedAt: string;
  daysAdmitted: number;
  doctorName?: string | null;
  diagnosis?: string | null;
  latestNews2?: number | null;
  latestNews2Risk?: News2Risk | null;
  latestVitalsAt?: string | null;
}

export interface BedBoardBedDto {
  id: number;
  code: string;
  status: BedStatus;
  occupant?: BedOccupantDto | null;
}

export interface BedBoardWardDto {
  id: number;
  name: string;
  code?: string | null;
  floor?: string | null;
  dailyRate: number;
  occupied: number;
  beds: BedBoardBedDto[];
}

export interface BedBoardDto {
  totalBeds: number;
  occupied: number;
  available: number;
  cleaning: number;
  outOfService: number;
  occupancyPercent: number;
  wards: BedBoardWardDto[];
}

export interface AdmissionDto {
  id: number;
  patientId: number;
  patientName: string;
  wardName: string;
  bedCode: string;
  doctorName?: string | null;
  admittedAt: string;
  status: number;
  dischargedAt?: string | null;
  stayInvoiceId?: number | null;
  lengthOfStayDays: number;
}

interface ApiResponse<T> {
  success: boolean;
  message?: string | null;
  data?: T | null;
}

@Injectable({ providedIn: 'root' })
export class InpatientService {
  private readonly api = inject(ApiService);

  board(): Observable<BedBoardDto> {
    return this.api.get<ApiResponse<BedBoardDto>>('inpatient/board').pipe(map((r) => r.data as BedBoardDto));
  }

  createWard(body: { name: string; code?: string | null; floor?: string | null; dailyRate: number }): Observable<WardDto> {
    return this.api.post<ApiResponse<WardDto>>('inpatient/wards', body).pipe(map((r) => r.data as WardDto));
  }

  addBeds(wardId: number, prefix: string, startNumber: number, count: number): Observable<number> {
    return this.api
      .post<ApiResponse<number>>(`inpatient/wards/${wardId}/beds`, { prefix, startNumber, count })
      .pipe(map((r) => r.data ?? 0));
  }

  setBedStatus(bedId: number, status: BedStatus): Observable<BedStatus> {
    return this.api.put<ApiResponse<BedStatus>>(`inpatient/beds/${bedId}/status`, { status }).pipe(map((r) => r.data as BedStatus));
  }

  admit(body: { patientId: number; bedId: number; attendingDoctorId?: number | null; reason?: string | null; diagnosis?: string | null; diagnosisCode?: string | null }): Observable<AdmissionDto> {
    return this.api.post<ApiResponse<AdmissionDto>>('inpatient/admissions', body).pipe(map((r) => r.data as AdmissionDto));
  }

  transfer(admissionId: number, toBedId: number, reason: string | null): Observable<AdmissionDto> {
    return this.api
      .post<ApiResponse<AdmissionDto>>(`inpatient/admissions/${admissionId}/transfer`, { toBedId, reason })
      .pipe(map((r) => r.data as AdmissionDto));
  }

  discharge(
    admissionId: number,
    disposition: DischargeDisposition,
    summary: string | null,
    createStayInvoice: boolean,
    extra: { dischargeDiagnosis?: string | null; dischargeDiagnosisCode?: string | null; followUpInstructions?: string | null } = {},
  ): Observable<AdmissionDto> {
    return this.api
      .post<ApiResponse<AdmissionDto>>(`inpatient/admissions/${admissionId}/discharge`, { disposition, summary, createStayInvoice, ...extra })
      .pipe(map((r) => r.data as AdmissionDto));
  }

  admission(id: number): Observable<AdmissionDetailDto> {
    return this.api.get<ApiResponse<AdmissionDetailDto>>(`inpatient/admissions/${id}`).pipe(map((r) => r.data as AdmissionDetailDto));
  }

  mar(admissionId: number, date?: string | null): Observable<MarDto> {
    const params: Record<string, string> = date ? { date } : {};
    return this.api.get<ApiResponse<MarDto>>(`inpatient/admissions/${admissionId}/mar`, params).pipe(map((r) => r.data as MarDto));
  }

  createOrder(admissionId: number, body: {
    productId?: number | null; drugName: string; dose: string; route: MedicationRoute;
    scheduleTimes?: string | null; isPrn: boolean; instructions?: string | null;
  }): Observable<MedicationOrderDto> {
    return this.api.post<ApiResponse<MedicationOrderDto>>(`inpatient/admissions/${admissionId}/medication-orders`, body)
      .pipe(map((r) => r.data as MedicationOrderDto));
  }

  stopOrder(orderId: number, reason: string | null): Observable<MedicationOrderDto> {
    return this.api.post<ApiResponse<MedicationOrderDto>>(`inpatient/medication-orders/${orderId}/stop`, { reason })
      .pipe(map((r) => r.data as MedicationOrderDto));
  }

  administer(orderId: number, scheduledFor: string | null, status: AdministrationStatus, notes: string | null): Observable<MarSlotDto> {
    return this.api.post<ApiResponse<MarSlotDto>>(`inpatient/medication-orders/${orderId}/administrations`, { scheduledFor, status, notes })
      .pipe(map((r) => r.data as MarSlotDto));
  }

  notes(admissionId: number): Observable<NursingNoteDto[]> {
    return this.api.get<ApiResponse<NursingNoteDto[]>>(`inpatient/admissions/${admissionId}/notes`).pipe(map((r) => r.data ?? []));
  }

  addNote(admissionId: number, category: NursingNoteCategory, text: string): Observable<NursingNoteDto> {
    return this.api.post<ApiResponse<NursingNoteDto>>(`inpatient/admissions/${admissionId}/notes`, { category, text })
      .pipe(map((r) => r.data as NursingNoteDto));
  }
}

export enum MedicationRoute {
  Oral = 0,
  Intravenous = 1,
  Intramuscular = 2,
  Subcutaneous = 3,
  Inhalation = 4,
  Topical = 5,
  Rectal = 6,
  Sublingual = 7,
  Other = 8,
}

export const ROUTE_LABELS: Record<MedicationRoute, string> = {
  [MedicationRoute.Oral]: 'PO (oral)',
  [MedicationRoute.Intravenous]: 'IV',
  [MedicationRoute.Intramuscular]: 'IM',
  [MedicationRoute.Subcutaneous]: 'SC',
  [MedicationRoute.Inhalation]: 'Inhaled',
  [MedicationRoute.Topical]: 'Topical',
  [MedicationRoute.Rectal]: 'PR (rectal)',
  [MedicationRoute.Sublingual]: 'SL',
  [MedicationRoute.Other]: 'Other',
};

export enum AdministrationStatus {
  Given = 0,
  Refused = 1,
  Held = 2,
  Missed = 3,
}

export enum NursingNoteCategory {
  Observation = 0,
  Care = 1,
  Handover = 2,
  Incident = 3,
}

export interface MedicationOrderDto {
  id: number;
  admissionId: number;
  productId?: number | null;
  drugName: string;
  dose: string;
  route: MedicationRoute;
  scheduleTimes?: string | null;
  isPrn: boolean;
  instructions?: string | null;
  startAt: string;
  endAt?: string | null;
  status: number; // 0 active, 1 stopped, 2 completed
  orderedByName?: string | null;
  stoppedAt?: string | null;
  stopReason?: string | null;
}

export interface MarSlotDto {
  scheduledFor: string;
  localTime: string;
  state: 'Given' | 'Refused' | 'Held' | 'Missed' | 'Due' | 'Overdue' | 'Upcoming' | string;
  recordedByName?: string | null;
  recordedAt?: string | null;
  notes?: string | null;
}

export interface MarDto {
  admissionId: number;
  date: string;
  orders: { order: MedicationOrderDto; slots: MarSlotDto[]; prnDoses: MarSlotDto[] }[];
  dueCount: number;
  overdueCount: number;
}

export interface NursingNoteDto {
  id: number;
  writtenAt: string;
  authorName?: string | null;
  category: NursingNoteCategory;
  text: string;
}

export interface AdmissionDetailDto {
  admission: AdmissionDto & {
    admissionReason?: string | null;
    admittingDiagnosis?: string | null;
    attendingDoctorId?: number | null;
    disposition?: number | null;
    dischargeSummary?: string | null;
    wardId: number;
    bedId: number;
  };
  medicalRecordNumber?: string | null;
  dateOfBirth?: string | null;
  allergies?: string | null;
  chronicConditions?: string | null;
  admittingDiagnosisCode?: string | null;
  dischargeDiagnosis?: string | null;
  dischargeDiagnosisCode?: string | null;
  followUpInstructions?: string | null;
  movements: { movedAt: string; fromBed?: string | null; toBed: string; reason?: string | null }[];
  latestVitals?: { news2Score?: number | null; news2Risk?: News2Risk | null; recordedAt: string } | null;
}

export const NEWS2_META: Record<News2Risk, { label: string; css: string }> = {
  [News2Risk.Low]: { label: 'news2.low', css: 'bg-success-subtle text-success' },
  [News2Risk.LowMedium]: { label: 'news2.lowMedium', css: 'bg-warning-subtle text-warning' },
  [News2Risk.Medium]: { label: 'news2.medium', css: 'bg-warning text-dark' },
  [News2Risk.High]: { label: 'news2.high', css: 'bg-danger text-white' },
};
