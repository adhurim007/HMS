import { Injectable } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import {
  ApiResponse,
  CashRegisterSessionDto,
  CashRegisterSessionStatus,
  PagedApiResponse,
} from './cash-register.api';

export interface CashRegisterHistoryQuery {
  from?: string | null;
  to?: string | null;
  status?: CashRegisterSessionStatus | null;
  onlyMine?: boolean;
  page: number;
  pageSize: number;
}

@Injectable({ providedIn: 'root' })
export class CashRegisterService {
  constructor(private readonly api: ApiService) {}

  current(): Observable<CashRegisterSessionDto | null> {
    return this.api
      .get<ApiResponse<CashRegisterSessionDto | null>>('cash-register/current')
      .pipe(map((r) => r.data ?? null));
  }

  get(id: number): Observable<CashRegisterSessionDto> {
    return this.api
      .get<ApiResponse<CashRegisterSessionDto>>(`cash-register/sessions/${id}`)
      .pipe(map((r) => r.data as CashRegisterSessionDto));
  }

  history(query: CashRegisterHistoryQuery): Observable<PagedApiResponse<CashRegisterSessionDto>> {
    const params: Record<string, string> = {
      page: String(query.page),
      pageSize: String(query.pageSize),
    };
    if (query.from) params['from'] = query.from;
    if (query.to) params['to'] = query.to;
    if (query.status !== null && query.status !== undefined) params['status'] = String(query.status);
    if (query.onlyMine) params['onlyMine'] = 'true';
    return this.api.get<PagedApiResponse<CashRegisterSessionDto>>('cash-register/sessions', params);
  }

  open(openingBalance: number, notes: string | null): Observable<CashRegisterSessionDto> {
    return this.api
      .post<ApiResponse<CashRegisterSessionDto>>('cash-register/open', { openingBalance, notes })
      .pipe(map((r) => r.data as CashRegisterSessionDto));
  }

  close(id: number, countedCash: number, notes: string | null): Observable<CashRegisterSessionDto> {
    return this.api
      .post<ApiResponse<CashRegisterSessionDto>>(`cash-register/sessions/${id}/close`, {
        countedCash,
        notes,
      })
      .pipe(map((r) => r.data as CashRegisterSessionDto));
  }
}
