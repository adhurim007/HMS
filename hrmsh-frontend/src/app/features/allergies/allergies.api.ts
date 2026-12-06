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

export type InteractionSeverity = 'Moderate' | 'Major' | 'Contraindicated';

export interface DrugInteraction {
  productId: number;
  medicine: string;
  otherMedicine: string;
  /** The other medicine is something the patient already takes (another prescription, a ward order). */
  otherIsCurrentTherapy: boolean;
  severity: InteractionSeverity;
  effect: string;
  needsReason: boolean;
  message: string;
}

/** Allergy conflicts and interactions of medicines about to be prescribed, dispensed or sold. */
export interface MedicationSafetyReport {
  allergyConflicts: AllergyConflict[];
  interactions: DrugInteraction[];
  needsReason: boolean;
  hasFindings: boolean;
}

export const EMPTY_SAFETY: MedicationSafetyReport = { allergyConflicts: [], interactions: [], needsReason: false, hasFindings: false };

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

/** Reads allergy conflicts and interactions from a 409 (prescribing, dispensing or selling without a reason). */
export function safetyReportFrom(err: unknown): MedicationSafetyReport | null {
  const e = (err as { error?: { errors?: { allergyConflicts?: AllergyConflict[]; interactions?: DrugInteraction[] } } })?.error?.errors;
  const allergyConflicts = Array.isArray(e?.allergyConflicts) ? e!.allergyConflicts! : [];
  const interactions = Array.isArray(e?.interactions) ? e!.interactions! : [];
  if (!allergyConflicts.length && !interactions.length) return null;
  return { allergyConflicts, interactions, needsReason: true, hasFindings: true };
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

  /** Allergies and interactions (within the medicines and with the current therapy). */
  safetyCheck(patientId: number, productIds: number[], excludePrescriptionId?: number | null): Observable<MedicationSafetyReport> {
    return this.http
      .post<{ data: MedicationSafetyReport }>(`${this.base(patientId)}/safety-check`, { productIds, excludePrescriptionId: excludePrescriptionId ?? null })
      .pipe(map((r) => r.data ?? EMPTY_SAFETY));
  }

  check(patientId: number, productIds: number[]): Observable<AllergyConflict[]> {
    return this.http.post<{ data: AllergyConflict[] }>(`${this.base(patientId)}/check`, { productIds }).pipe(map((r) => r.data ?? []));
  }
}
