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

  admit(body: { patientId: number; bedId: number; attendingDoctorId?: number | null; reason?: string | null; diagnosis?: string | null }): Observable<AdmissionDto> {
    return this.api.post<ApiResponse<AdmissionDto>>('inpatient/admissions', body).pipe(map((r) => r.data as AdmissionDto));
  }

  transfer(admissionId: number, toBedId: number, reason: string | null): Observable<AdmissionDto> {
    return this.api
      .post<ApiResponse<AdmissionDto>>(`inpatient/admissions/${admissionId}/transfer`, { toBedId, reason })
      .pipe(map((r) => r.data as AdmissionDto));
  }

  discharge(admissionId: number, disposition: DischargeDisposition, summary: string | null, createStayInvoice: boolean): Observable<AdmissionDto> {
    return this.api
      .post<ApiResponse<AdmissionDto>>(`inpatient/admissions/${admissionId}/discharge`, { disposition, summary, createStayInvoice })
      .pipe(map((r) => r.data as AdmissionDto));
  }
}

export const NEWS2_META: Record<News2Risk, { label: string; css: string }> = {
  [News2Risk.Low]: { label: 'Low', css: 'bg-success-subtle text-success' },
  [News2Risk.LowMedium]: { label: 'Low–medium', css: 'bg-warning-subtle text-warning' },
  [News2Risk.Medium]: { label: 'Medium', css: 'bg-warning text-dark' },
  [News2Risk.High]: { label: 'High', css: 'bg-danger text-white' },
};
