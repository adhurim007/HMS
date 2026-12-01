import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export type ReportValueKind = 'Text' | 'Integer' | 'Decimal' | 'Money' | 'Percent' | 'Date' | number;
export type ReportPeriodMode = 'Range' | 'AsOf' | 'None' | number;

export interface ReportColumn {
  key: string;
  title: string;
  kind: ReportValueKind;
}

export interface ReportKpi {
  label: string;
  value: string;
  hint?: string | null;
}

export interface ReportChart {
  title: string;
  labelKey: string;
  valueKey: string;
  maxBars: number;
}

export interface ReportDefinition {
  key: string;
  title: string;
  description: string;
  category: string;
  icon: string;
  periodMode: ReportPeriodMode;
  groupBy: { key: string; label: string }[];
  roles: string[];
}

export interface ReportResult {
  key: string;
  title: string;
  subtitle?: string | null;
  from?: string | null;
  to?: string | null;
  groupBy?: string | null;
  columns: ReportColumn[];
  rows: Record<string, unknown>[];
  totals?: Record<string, unknown> | null;
  kpis: ReportKpi[];
  chart?: ReportChart | null;
  generatedAt: string;
  generatedBy?: string | null;
  note?: string | null;
  emptyMessage?: string | null;
}

export interface ReportParams {
  from?: string | null;
  to?: string | null;
  groupBy?: string | null;
}

/** Enum values may arrive as names or numbers depending on serializer settings. */
export function kindOf(k: ReportValueKind): 'Text' | 'Integer' | 'Decimal' | 'Money' | 'Percent' | 'Date' {
  return typeof k === 'number' ? (['Text', 'Integer', 'Decimal', 'Money', 'Percent', 'Date'] as const)[k] ?? 'Text' : k;
}

export function periodOf(p: ReportPeriodMode): 'Range' | 'AsOf' | 'None' {
  return typeof p === 'number' ? (['Range', 'AsOf', 'None'] as const)[p] ?? 'Range' : p;
}

@Injectable({ providedIn: 'root' })
export class ReportCenterService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/report-center`;

  catalog(): Observable<ReportDefinition[]> {
    return this.http.get<{ data: ReportDefinition[] }>(this.base).pipe(map((r) => r.data ?? []));
  }

  run(key: string, p: ReportParams): Observable<ReportResult> {
    return this.http.get<{ data: ReportResult }>(`${this.base}/${key}`, { params: this.params(p) }).pipe(map((r) => r.data));
  }

  /** Downloads the report as an Excel workbook or a PDF. */
  export(key: string, p: ReportParams, format: 'xlsx' | 'pdf'): Observable<Blob> {
    return this.http.get(`${this.base}/${key}/export`, { params: this.params(p).set('format', format), responseType: 'blob' });
  }

  private params(p: ReportParams): HttpParams {
    let hp = new HttpParams();
    if (p.from) hp = hp.set('from', p.from);
    if (p.to) hp = hp.set('to', p.to);
    if (p.groupBy) hp = hp.set('groupBy', p.groupBy);
    return hp;
  }
}
