import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpParams } from '@angular/common/http';
import { environment } from '../../../../environments/environment';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DrawerComponent, FeedbackService, PageHeaderComponent } from '../../../shared/ui';
import { todayIso } from './finance.api';

enum FiscalMode { Off = 0, Manual = 1 }

interface FiscalPayment {
  paymentId: number;
  paymentDate: string;
  invoiceNumber: string;
  patientName: string;
  amount: number;
  method?: string | null;
  fiscalNumber?: string | null;
  correctsNumber?: string | null;
  issuedAt?: string | null;
  issuedByName?: string | null;
}

interface FiscalDay { mode: FiscalMode; since?: string | null; payments: FiscalPayment[]; missingTotal: number; }

/** Fiscal receipt numbers of payments and refunds: which are recorded and which are still missing. */
@Component({
  selector: 'app-fiscal-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, DecimalPipe, TranslatePipe, PageHeaderComponent, DrawerComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'fiscal.title' | t" [subtitle]="'fiscal.subtitle' | t">
    @if (canManage && d(); as s) {
      <button type="button" class="btn btn-outline-secondary btn-sm" [disabled]="busy()" (click)="toggleMode()">{{ (s.mode === Mode.Off ? 'fiscal.switchOn' : 'fiscal.switchOff') | t }}</button>
    }
  </hms-page-header>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }
  @if (d(); as s) {
    @if (s.mode === Mode.Off) {
      <div class="alert alert-info">{{ 'fiscal.off' | t }}</div>
    } @else {
      <div class="d-flex flex-wrap align-items-end gap-3 mb-3">
        <div>
          <label class="form-label small mb-1" for="fi-date">{{ 'finance.date' | t }}</label>
          <input id="fi-date" type="date" class="form-control form-control-sm" [max]="today" [disabled]="missingOnly" [(ngModel)]="date" (change)="load()" />
        </div>
        <div class="form-check form-switch">
          <input id="fi-missing" type="checkbox" role="switch" class="form-check-input" [(ngModel)]="missingOnly" (ngModelChange)="load()" />
          <label class="form-check-label" for="fi-missing">{{ 'fiscal.missingOnly' | t }} <span class="badge" [class.bg-danger]="s.missingTotal > 0" [class.bg-success]="s.missingTotal === 0">{{ s.missingTotal }}</span></label>
        </div>
        <span class="text-muted small ms-auto">{{ 'fiscal.since' | t }} {{ s.since | date: 'dd.MM.yyyy HH:mm' }}</span>
      </div>
      <div class="card"><div class="table-responsive">
        <table class="table table-sm align-middle mb-0">
          <thead class="table-light"><tr><th>{{ 'finance.date' | t }}</th><th>{{ 'fiscal.invoice' | t }}</th><th>{{ 'fiscal.patient' | t }}</th><th class="text-end">{{ 'fiscal.amount' | t }}</th><th>{{ 'fiscal.receipt' | t }}</th><th></th></tr></thead>
          <tbody>
            @for (p of s.payments; track p.paymentId) {
              <tr>
                <td>{{ p.paymentDate | date: 'dd.MM.yyyy HH:mm' }}</td>
                <td>{{ p.invoiceNumber }}</td>
                <td>{{ p.patientName }}</td>
                <td class="text-end" [class.text-danger]="p.amount < 0">{{ p.amount | number: '1.2-2' }} €@if (p.amount < 0) { <div class="small">{{ 'fiscal.refund' | t }}</div> }</td>
                <td>
                  @if (p.fiscalNumber) {
                    <span class="fw-semibold">{{ p.fiscalNumber }}</span>
                    @if (p.correctsNumber) { <div class="small text-muted">{{ 'fiscal.corrects' | t }} {{ p.correctsNumber }}</div> }
                    <div class="small text-muted">{{ p.issuedByName }}</div>
                  } @else { <span class="badge bg-warning-subtle text-warning">{{ 'fiscal.missing' | t }}</span> }
                </td>
                <td class="text-end"><button type="button" class="btn btn-sm" [class.btn-primary]="!p.fiscalNumber" [class.btn-light]="!!p.fiscalNumber" (click)="edit(p)">{{ (p.fiscalNumber ? 'fiscal.correct' : 'fiscal.record') | t }}</button></td>
              </tr>
            } @empty { <tr><td colspan="6" class="text-center text-muted py-4">{{ 'fiscal.none' | t }}</td></tr> }
          </tbody>
        </table>
      </div></div>
    }
  }
</div>

<hms-drawer [open]="!!editing()" [title]="'fiscal.receipt' | t" [subtitle]="editing()?.invoiceNumber ?? null" (closed)="editing.set(null)">
  <form id="fiscal-form" (ngSubmit)="save()">
    <label class="form-label" for="fi-no">{{ 'fiscal.number' | t }} *</label>
    <input id="fi-no" name="number" class="form-control mb-3" maxlength="50" autocomplete="off" [(ngModel)]="number" />
    @if (editing()?.fiscalNumber) {
      <label class="form-label" for="fi-why">{{ 'fiscal.reason' | t }} *</label>
      <input id="fi-why" name="reason" class="form-control" maxlength="300" [(ngModel)]="reason" />
    }
  </form>
  <ng-container drawer-footer>
    <button type="button" class="btn btn-light" (click)="editing.set(null)">{{ 'common.cancel' | t }}</button>
    <button type="submit" form="fiscal-form" class="btn btn-primary" [disabled]="busy() || !number.trim() || (!!editing()?.fiscalNumber && !reason.trim())">{{ 'common.save' | t }}</button>
  </ng-container>
</hms-drawer>
  `,
})
export class FiscalPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly auth = inject(AuthService);
  private readonly base = `${environment.apiUrl}/fiscal`;

  readonly Mode = FiscalMode;
  readonly canManage = ['SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r));
  readonly today = todayIso();
  readonly d = signal<FiscalDay | null>(null);
  readonly editing = signal<FiscalPayment | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  date = this.today;
  missingOnly = false;
  number = '';
  reason = '';

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    let params = new HttpParams().set('missingOnly', this.missingOnly);
    if (this.date) params = params.set('date', this.date);
    this.http.get<{ data: FiscalDay }>(`${this.base}/payments`, { params }).subscribe({
      next: (r) => { this.error.set(null); this.d.set(r.data); },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  edit(p: FiscalPayment): void {
    this.number = p.fiscalNumber ?? '';
    this.reason = '';
    this.editing.set(p);
  }

  save(): void {
    const p = this.editing();
    if (!p || this.busy() || !this.number.trim() || (p.fiscalNumber && !this.reason.trim())) return;
    this.busy.set(true);
    this.http.post(`${this.base}/payments/${p.paymentId}/receipt`, { number: this.number.trim(), correctionReason: this.reason.trim() || null }).subscribe({
      next: () => { this.busy.set(false); this.editing.set(null); this.feedback.success(this.i18n.t('fiscal.saved')); this.load(); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e)); },
    });
  }

  async toggleMode(): Promise<void> {
    const on = this.d()?.mode === FiscalMode.Off;
    const ok = await this.feedback.confirm({
      title: this.i18n.t(on ? 'fiscal.switchOn' : 'fiscal.switchOff'),
      message: this.i18n.t(on ? 'fiscal.switchOnHint' : 'fiscal.switchOffHint'),
      confirmText: this.i18n.t(on ? 'fiscal.switchOn' : 'fiscal.switchOff'),
      danger: !on,
    });
    if (!ok) return;
    this.busy.set(true);
    this.http.put(`${this.base}/settings`, { mode: on ? FiscalMode.Manual : FiscalMode.Off }).subscribe({
      next: () => { this.busy.set(false); this.load(); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e)); },
    });
  }
}
