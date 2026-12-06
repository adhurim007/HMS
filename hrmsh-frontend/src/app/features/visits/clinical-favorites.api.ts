import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export enum FavoriteKind {
  Diagnosis = 0,
  Medicine = 1,
}

/** A pinned favourite (id set) or a suggestion from the clinician's own recent work (id null). */
export interface FavoriteDto {
  id: number | null;
  kind: FavoriteKind;
  code: string | null;
  label: string;
  productId: number | null;
  dosage: string | null;
  frequency: string | null;
  duration: string | null;
  quantity: number | null;
  instructions: string | null;
  pinned: boolean;
  uses: number;
}

export interface MyFavoritesDto {
  diagnoses: FavoriteDto[];
  medicines: FavoriteDto[];
}

export interface ClinicalTemplateDto {
  id: number;
  name: string;
  shared: boolean;
  departmentId: number | null;
  departmentName: string | null;
  chiefComplaint: string | null;
  notes: string | null;
  diagnosis: string | null;
  diagnosisCode: string | null;
  isActive: boolean;
  canEdit: boolean;
}

export interface ClinicalTemplateInput {
  name: string;
  shared: boolean;
  departmentId: number | null;
  chiefComplaint: string | null;
  notes: string | null;
  diagnosis: string | null;
  diagnosisCode: string | null;
  isActive: boolean;
}

export interface PinFavoriteInput {
  kind: FavoriteKind;
  code?: string | null;
  productId?: number | null;
  dosage?: string | null;
  frequency?: string | null;
  duration?: string | null;
  quantity?: number | null;
  instructions?: string | null;
}

interface Envelope<T> {
  success: boolean;
  data: T;
}

@Injectable({ providedIn: 'root' })
export class ClinicalFavoritesService {
  private readonly api = inject(ApiService);

  mine(): Observable<MyFavoritesDto> {
    return this.api.get<Envelope<MyFavoritesDto>>('clinical-favorites').pipe(map((r) => r.data));
  }

  pin(input: PinFavoriteInput): Observable<FavoriteDto> {
    return this.api.post<Envelope<FavoriteDto>>('clinical-favorites', input).pipe(map((r) => r.data));
  }

  unpin(id: number): Observable<unknown> {
    return this.api.delete(`clinical-favorites/${id}`);
  }

  templates(forPicker = true): Observable<ClinicalTemplateDto[]> {
    return this.api
      .get<Envelope<ClinicalTemplateDto[]>>('clinical-favorites/templates', { forPicker: String(forPicker) })
      .pipe(map((r) => r.data ?? []));
  }

  saveTemplate(id: number | null, input: ClinicalTemplateInput): Observable<number> {
    const req = id
      ? this.api.put<Envelope<number>>(`clinical-favorites/templates/${id}`, input)
      : this.api.post<Envelope<number>>('clinical-favorites/templates', input);
    return req.pipe(map((r) => r.data));
  }

  deleteTemplate(id: number): Observable<unknown> {
    return this.api.delete(`clinical-favorites/templates/${id}`);
  }
}
