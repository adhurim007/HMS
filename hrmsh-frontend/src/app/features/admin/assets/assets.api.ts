import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';

export enum RoomKind { Consultation = 0, Procedure = 1, Operating = 2, Laboratory = 3, Imaging = 4, Ward = 5, Storage = 6, Office = 7, Other = 8 }
export enum RoomStatus { Available = 0, InUse = 1, Cleaning = 2, Maintenance = 3, OutOfService = 4 }
export enum EquipmentStatus { InService = 0, UnderMaintenance = 1, OutOfOrder = 2, Retired = 3 }
export enum MaintenanceKind { Preventive = 0, Repair = 1, Calibration = 2, Inspection = 3 }

export const ROOM_KIND_KEYS = ['consultation', 'procedure', 'operating', 'laboratory', 'imaging', 'ward', 'storage', 'office', 'other'];
export const ROOM_STATUS_KEYS = ['available', 'inUse', 'cleaning', 'maintenance', 'outOfService'];
export const EQUIPMENT_STATUS_KEYS = ['inService', 'underMaintenance', 'outOfOrder', 'retired'];
export const MAINTENANCE_KIND_KEYS = ['preventive', 'repair', 'calibration', 'inspection'];

export interface AssetsSummary {
  rooms: number;
  roomsAvailable: number;
  roomsOutOfUse: number;
  equipment: number;
  equipmentOutOfOrder: number;
  maintenanceOverdue: number;
  maintenanceDueSoon: number;
  warrantiesEndingSoon: number;
  canManage: boolean;
}

export interface Room {
  id: number;
  facilityId: number;
  facilityName: string;
  departmentId?: number | null;
  departmentName?: string | null;
  name: string;
  code?: string | null;
  kind: RoomKind;
  floor?: string | null;
  status: RoomStatus;
  statusNote?: string | null;
  statusChangedAt?: string | null;
  note?: string | null;
  isActive: boolean;
  equipmentCount: number;
}

export interface Equipment {
  id: number;
  facilityId: number;
  facilityName: string;
  roomId?: number | null;
  roomName?: string | null;
  name: string;
  inventoryNumber: string;
  category?: string | null;
  manufacturer?: string | null;
  model?: string | null;
  serialNumber?: string | null;
  purchaseDate?: string | null;
  warrantyUntil?: string | null;
  status: EquipmentStatus;
  statusNote?: string | null;
  maintenanceIntervalDays?: number | null;
  lastMaintenanceOn?: string | null;
  nextMaintenanceDue?: string | null;
  dueInDays?: number | null;
  isOverdue: boolean;
  warrantyActive: boolean;
  note?: string | null;
}

export interface MaintenanceRecord {
  id: number;
  equipmentId: number;
  kind: MaintenanceKind;
  performedOn: string;
  performedBy?: string | null;
  cost?: number | null;
  description: string;
  statusAfter: EquipmentStatus;
  nextDueOn?: string | null;
  recordedByName?: string | null;
  createdAt: string;
}

export interface RoomBody {
  id: number | null;
  facilityId: number;
  departmentId: number | null;
  name: string;
  code: string | null;
  kind: RoomKind;
  floor: string | null;
  note: string | null;
  isActive: boolean;
}

export interface EquipmentBody {
  id: number | null;
  facilityId: number;
  roomId: number | null;
  name: string;
  inventoryNumber: string;
  category: string | null;
  manufacturer: string | null;
  model: string | null;
  serialNumber: string | null;
  purchaseDate: string | null;
  warrantyUntil: string | null;
  maintenanceIntervalDays: number | null;
  nextMaintenanceDue: string | null;
  note: string | null;
}

export interface MaintenanceBody {
  kind: MaintenanceKind;
  performedOn: string;
  performedBy: string | null;
  cost: number | null;
  description: string;
  statusAfter: EquipmentStatus;
  nextDueOn: string | null;
}

export interface EquipmentFilter {
  facilityId?: number | null;
  status?: EquipmentStatus | null;
  search?: string | null;
  dueWithinDays?: number | null;
  includeRetired?: boolean;
}

interface Wrapped<T> { data: T; }

@Injectable({ providedIn: 'root' })
export class AssetsService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/assets`;

  summary(): Observable<AssetsSummary> {
    return this.http.get<Wrapped<AssetsSummary>>(`${this.base}/summary`).pipe(map((r) => r.data));
  }

  rooms(facilityId: number | null, includeInactive: boolean): Observable<Room[]> {
    let params = new HttpParams().set('includeInactive', includeInactive);
    if (facilityId) params = params.set('facilityId', facilityId);
    return this.http.get<Wrapped<Room[]>>(`${this.base}/rooms`, { params }).pipe(map((r) => r.data));
  }

  saveRoom(body: RoomBody): Observable<number> {
    return this.http.post<Wrapped<number>>(`${this.base}/rooms`, body).pipe(map((r) => r.data));
  }

  setRoomStatus(id: number, status: RoomStatus, note: string | null): Observable<unknown> {
    return this.http.post(`${this.base}/rooms/${id}/status`, { status, note });
  }

  equipment(f: EquipmentFilter): Observable<Equipment[]> {
    let params = new HttpParams();
    if (f.facilityId) params = params.set('facilityId', f.facilityId);
    if (f.status !== null && f.status !== undefined) params = params.set('status', f.status);
    if (f.search?.trim()) params = params.set('search', f.search.trim());
    if (f.dueWithinDays !== null && f.dueWithinDays !== undefined) params = params.set('dueWithinDays', f.dueWithinDays);
    if (f.includeRetired) params = params.set('includeRetired', true);
    return this.http.get<Wrapped<Equipment[]>>(`${this.base}/equipment`, { params }).pipe(map((r) => r.data));
  }

  saveEquipment(body: EquipmentBody): Observable<number> {
    return this.http.post<Wrapped<number>>(`${this.base}/equipment`, body).pipe(map((r) => r.data));
  }

  setEquipmentStatus(id: number, status: EquipmentStatus, note: string | null): Observable<unknown> {
    return this.http.post(`${this.base}/equipment/${id}/status`, { status, note });
  }

  history(id: number): Observable<MaintenanceRecord[]> {
    return this.http.get<Wrapped<MaintenanceRecord[]>>(`${this.base}/equipment/${id}/maintenance`).pipe(map((r) => r.data));
  }

  recordMaintenance(id: number, body: MaintenanceBody): Observable<MaintenanceRecord> {
    return this.http.post<Wrapped<MaintenanceRecord>>(`${this.base}/equipment/${id}/maintenance`, body).pipe(map((r) => r.data));
  }
}
