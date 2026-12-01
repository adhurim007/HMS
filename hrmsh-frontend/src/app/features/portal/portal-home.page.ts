import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { PortalOverview, PortalService, STATUS_LABEL } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
  selector: 'app-portal-home',
  standalone: true,
  imports: [CommonModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`.tile { background: var(--vz-secondary-bg); border-radius: .5rem; } .tile:hover { box-shadow: 0 2px 10px rgba(0,0,0,.06); }`],
  template: `
    <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>
    <div *ngIf="!data() && !error()" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></div>

    <ng-container *ngIf="data() as d">
      <h3 class="mb-1">Hello, {{ d.fullName }}</h3>
      <p class="text-muted mb-4">Record number {{ d.medicalRecordNumber }}</p>

      <div class="row g-3 mb-4">
        <div class="col-6 col-lg-3">
          <a routerLink="/portal/appointments" class="tile d-block p-3 text-decoration-none text-body h-100">
            <i class="ri-calendar-check-line fs-3 text-primary"></i>
            <div class="fs-4 fw-semibold">{{ d.upcomingAppointments.length }}</div>
            <div class="text-muted small">upcoming appointments</div>
          </a>
        </div>
        <div class="col-6 col-lg-3">
          <a routerLink="/portal/results" class="tile d-block p-3 text-decoration-none text-body h-100">
            <i class="ri-test-tube-line fs-3 text-info"></i>
            <div class="fs-4 fw-semibold">{{ d.resultsLast90Days }}</div>
            <div class="text-muted small">lab results in the last 90 days</div>
          </a>
        </div>
        <div class="col-6 col-lg-3">
          <a routerLink="/portal/documents" [queryParams]="{ tab: 'prescriptions' }" class="tile d-block p-3 text-decoration-none text-body h-100">
            <i class="ri-capsule-line fs-3 text-success"></i>
            <div class="fs-4 fw-semibold">{{ d.prescriptions }}</div>
            <div class="text-muted small">prescriptions</div>
          </a>
        </div>
        <div class="col-6 col-lg-3">
          <a routerLink="/portal/documents" [queryParams]="{ tab: 'invoices' }" class="tile d-block p-3 text-decoration-none text-body h-100">
            <i class="ri-bill-line fs-3" [ngClass]="d.balance > 0 ? 'text-warning' : 'text-secondary'"></i>
            <div class="fs-4 fw-semibold">{{ d.balance | number: '1.2-2' }} €</div>
            <div class="text-muted small">{{ d.unpaidInvoices ? 'to pay on ' + d.unpaidInvoices + ' invoice(s)' : 'nothing to pay' }}</div>
          </a>
        </div>
      </div>

      <div class="card">
        <div class="card-header d-flex align-items-center">
          <h5 class="card-title mb-0 flex-grow-1">Next appointments</h5>
          <a routerLink="/portal/book" class="btn btn-primary btn-sm"><i class="ri-add-line me-1"></i>Book an appointment</a>
        </div>
        <ul class="list-group list-group-flush">
          <li class="list-group-item text-muted" *ngIf="d.upcomingAppointments.length === 0">No upcoming appointments.</li>
          <li class="list-group-item d-flex flex-wrap gap-2 align-items-center" *ngFor="let a of d.upcomingAppointments">
            <div class="fw-semibold me-2">{{ a.start | date: 'EEE dd.MM.yyyy, HH:mm' }}</div>
            <div class="flex-grow-1">{{ a.doctor || 'Doctor to be assigned' }}<span class="text-muted" *ngIf="a.department"> · {{ a.department }}</span></div>
            <span class="badge" [ngClass]="status(a.status).cls">{{ status(a.status).label }}</span>
          </li>
        </ul>
      </div>
    </ng-container>
  `,
})
export class PortalHomePage implements OnInit {
  private readonly portal = inject(PortalService);
  readonly data = signal<PortalOverview | null>(null);
  readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.portal.overview().subscribe({ next: (d) => this.data.set(d), error: (e) => this.error.set(apiErrorMessage(e)) });
  }

  status(s: string) {
    return STATUS_LABEL[s] ?? { label: s, cls: 'bg-secondary-subtle text-secondary' };
  }
}
