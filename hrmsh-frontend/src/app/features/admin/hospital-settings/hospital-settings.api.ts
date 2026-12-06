import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';

export interface HospitalSettings {
  hospitalId: number;
  name: string;
  code?: string | null;
  legalName?: string | null;
  taxNumber?: string | null;
  businessNumber?: string | null;
  address?: string | null;
  city?: string | null;
  phone?: string | null;
  email?: string | null;
  website?: string | null;
  bankName?: string | null;
  bankAccount?: string | null;
  brandColor?: string | null;
  documentFooter?: string | null;
  /** Largest discount (%) reception staff give without approval. */
  discountLimitStaffPercent?: number | null;
  /** Largest discount (%) the finance role gives without approval. */
  discountLimitFinancePercent?: number | null;
  hasLogo: boolean;
  updatedAt?: string | null;
}

export type HospitalSettingsUpdate = Omit<HospitalSettings, 'hasLogo' | 'updatedAt' | 'code' | 'hospitalId'> & { hospitalId?: number | null };

interface ApiResponse<T> {
  success?: boolean;
  data?: T;
}

@Injectable({ providedIn: 'root' })
export class HospitalSettingsApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/hospital-settings`;

  get(hospitalId: number | null): Observable<HospitalSettings> {
    return this.http.get<ApiResponse<HospitalSettings>>(this.base, { params: this.params(hospitalId) }).pipe(map((r) => r.data!));
  }

  update(body: HospitalSettingsUpdate): Observable<HospitalSettings> {
    return this.http.put<ApiResponse<HospitalSettings>>(this.base, body).pipe(map((r) => r.data!));
  }

  /** The logo as a blob (the API needs the bearer token, so an <img src> to the API cannot be used directly). */
  logo(hospitalId: number | null): Observable<Blob | null> {
    return this.http
      .get(`${this.base}/logo`, { params: this.params(hospitalId), responseType: 'blob', observe: 'response' })
      .pipe(map((r) => (r.status === 204 || !r.body?.size ? null : r.body)));
  }

  uploadLogo(hospitalId: number | null, file: File): Observable<HospitalSettings> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http
      .post<ApiResponse<HospitalSettings>>(`${this.base}/logo`, form, { params: this.params(hospitalId) })
      .pipe(map((r) => r.data!));
  }

  deleteLogo(hospitalId: number | null): Observable<HospitalSettings> {
    return this.http.delete<ApiResponse<HospitalSettings>>(`${this.base}/logo`, { params: this.params(hospitalId) }).pipe(map((r) => r.data!));
  }

  private params(hospitalId: number | null): HttpParams {
    return hospitalId ? new HttpParams().set('hospitalId', String(hospitalId)) : new HttpParams();
  }
}
