import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export type AllergyCategory = 'Medication' | 'Food' | 'Environmental' | 'Other';
export type AllergySeverity = 'Mild' | 'Moderate' | 'Severe' | 'LifeThreatening';
export type AllergyMatchKind = 'SameSubstance' | 'SameClass' | 'CrossReactivity';

export interface PatientAllergy {
  id: number;
  patientId: number;
  substance: string;
  category: AllergyCategory;
  severity: AllergySeverity;
  reaction?: string | null;
  notes?: string | null;
  isActive: boolean;
  recordedAt: string;
  recordedByName?: string | null;
}

export interface AllergyConflict {
  allergyId: number;
  substance: string;
  severity: AllergySeverity;
  reaction?: string | null;
  productId: number;
  medicine: string;
  kind: AllergyMatchKind;
  message: string;
}

export interface SaveAllergy {
  substance: string;
  category: AllergyCategory;
  severity: AllergySeverity;
  reaction?: string | null;
  notes?: string | null;
  isActive: boolean;
}

/** Common substances offered in the allergy form (free text is accepted too). */
export const COMMON_ALLERGENS = [
  'Penicilinë', 'Cefalosporina', 'Aspirinë', 'NSAID (ibuprofen, diklofenak)', 'Sulfonamide', 'Makrolide', 'Kinolone', 'Opioide',
  'Kontrast me jod', 'Lateks', 'Arra', 'Kikirikë', 'Vezë', 'Qumësht', 'Peshk / fruta deti', 'Polen', 'Pluhur shtëpie', 'Thumbim blete',
];

/** Reads the allergy warnings from a 409 returned when saving a prescription. */
export function allergyConflictsFrom(err: unknown): AllergyConflict[] | null {
  const list = (err as { error?: { errors?: { allergyConflicts?: AllergyConflict[] } } })?.error?.errors?.allergyConflicts;
  return Array.isArray(list) && list.length > 0 ? list : null;
}

@Injectable({ providedIn: 'root' })
export class AllergiesService {
  private readonly http = inject(HttpClient);
  private base(patientId: number): string {
    return `${environment.apiUrl}/patients/${patientId}/allergies`;
  }

  list(patientId: number): Observable<PatientAllergy[]> {
    return this.http.get<{ data: PatientAllergy[] }>(this.base(patientId)).pipe(map((r) => r.data ?? []));
  }

  save(patientId: number, id: number | null, body: SaveAllergy): Observable<PatientAllergy> {
    const req = id == null ? this.http.post<{ data: PatientAllergy }>(this.base(patientId), body) : this.http.put<{ data: PatientAllergy }>(`${this.base(patientId)}/${id}`, body);
    return req.pipe(map((r) => r.data));
  }

  remove(patientId: number, id: number): Observable<void> {
    return this.http.delete(`${this.base(patientId)}/${id}`).pipe(map(() => undefined));
  }

  check(patientId: number, productIds: number[]): Observable<AllergyConflict[]> {
    return this.http.post<{ data: AllergyConflict[] }>(`${this.base(patientId)}/check`, { productIds }).pipe(map((r) => r.data ?? []));
  }
}
