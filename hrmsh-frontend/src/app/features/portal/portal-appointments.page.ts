import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { PortalAppointment, PortalService, STATUS_LABEL } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
  selector: 'app-portal-appointments',
  standalone: true,
  imports: [CommonModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="d-flex align-items-center mb-3">
      <h4 class="mb-0 flex-grow-1">Appointments</h4>
      <a routerLink="/portal/book" class="btn btn-primary btn-sm"><i class="ri-add-line me-1"></i>Book</a>
    </div>
    <div class="alert alert-danger alert-dismissible" role="alert" *ngIf="error()">
      {{ error() }}<button type="button" class="btn-close" aria-label="Close" (click)="error.set(null)"></button>
    </div>
    <div class="alert alert-success alert-dismissible" role="status" *ngIf="notice()">
      {{ notice() }}<button type="button" class="btn-close" aria-label="Close" (click)="notice.set(null)"></button>
    </div>

    <h6 class="text-muted text-uppercase small">Upcoming</h6>
    <div class="list-group mb-4">
      <div class="list-group-item text-muted" *ngIf="upcoming().length === 0">No upcoming appointments.</div>
      <div class="list-group-item d-flex flex-wrap gap-2 align-items-center" *ngFor="let a of upcoming()">
        <div class="me-2">
          <div class="fw-semibold">{{ a.start | date: 'EEEE, dd.MM.yyyy' }}</div>
          <div class="text-muted">{{ a.start | date: 'HH:mm' }}<span *ngIf="a.end"> – {{ a.end | date: 'HH:mm' }}</span></div>
        </div>
        <div class="flex-grow-1">
          {{ a.doctor || 'Doctor to be assigned' }}<span class="text-muted" *ngIf="a.department"> · {{ a.department }}</span>
          <div class="small text-muted" *ngIf="a.reason">{{ a.reason }}</div>
        </div>
        <span class="badge" [ngClass]="status(a.status).cls">{{ status(a.status).label }}</span>
        <button type="button" class="btn btn-sm btn-soft-danger" *ngIf="a.canCancel" (click)="cancel(a)" [disabled]="busy()">Cancel</button>
        <span class="small text-muted" *ngIf="!a.canCancel && (a.status === 'Pending' || a.status === 'Confirmed')">To cancel, call the reception desk.</span>
      </div>
    </div>

    <h6 class="text-muted text-uppercase small">Past</h6>
    <div class="list-group">
      <div class="list-group-item text-muted" *ngIf="past().length === 0">No past appointments.</div>
      <div class="list-group-item d-flex flex-wrap gap-2 align-items-center" *ngFor="let a of past()">
        <div class="me-2 text-muted">{{ a.start | date: 'dd.MM.yyyy HH:mm' }}</div>
        <div class="flex-grow-1">{{ a.doctor || '—' }}<span class="text-muted" *ngIf="a.department"> · {{ a.department }}</span></div>
        <span class="badge" [ngClass]="status(a.status).cls">{{ status(a.status).label }}</span>
      </div>
    </div>
  `,
})
export class PortalAppointmentsPage implements OnInit {
  private readonly portal = inject(PortalService);
  readonly items = signal<PortalAppointment[]>([]);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);
  readonly busy = signal(false);

  private readonly now = Date.now();
  readonly upcoming = computed(() =>
    this.items().filter((a) => new Date(a.start).getTime() >= this.now && (a.status === 'Pending' || a.status === 'Confirmed'))
      .sort((x, y) => x.start.localeCompare(y.start)),
  );
  readonly past = computed(() => this.items().filter((a) => !this.upcoming().includes(a)));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.portal.appointments().subscribe({ next: (a) => this.items.set(a), error: (e) => this.error.set(apiErrorMessage(e)) });
  }

  cancel(a: PortalAppointment): void {
    if (!confirm(`Cancel your appointment on ${new Date(a.start).toLocaleString()}?`)) return;
    this.busy.set(true);
    this.portal.cancel(a.id).subscribe({
      next: () => {
        this.busy.set(false);
        this.notice.set('Your appointment was cancelled.');
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }

  status(s: string) {
    return STATUS_LABEL[s] ?? { label: s, cls: 'bg-secondary-subtle text-secondary' };
  }
}
