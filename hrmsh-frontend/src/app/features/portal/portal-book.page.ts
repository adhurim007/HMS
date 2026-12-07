import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { PortalDoctor, PortalService, PortalSlot } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

function iso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Three steps: doctor → day and time (one week at a time) → confirm. */
@Component({
    selector: 'app-portal-book',
    imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    styles: [`.doc { cursor: pointer; } .doc.active { border-color: var(--vz-primary) !important; box-shadow: 0 0 0 1px var(--vz-primary); } .slot { min-width: 70px; }`],
    template: `
    <div class="d-flex align-items-center mb-3">
      <a routerLink="/portal/appointments" class="btn btn-sm btn-soft-secondary me-2" [attr.aria-label]="'ui.back' | t"><i class="ri-arrow-left-line"></i></a>
      <h4 class="mb-0">{{ 'ui.bookAnAppointment' | t }}</h4>
    </div>
    <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>

    <!-- 1. doctor -->
    <h6 class="text-uppercase text-muted small">{{ 'ui.1Doctor' | t }}</h6>
    <input type="search" class="form-control mb-2" [placeholder]="'ui.searchByNameSpecialtyOrDepartment' | t" [(ngModel)]="filter" [attr.aria-label]="'ui.searchDoctors' | t" />
    <div class="row g-2 mb-4">
      <div class="col-12 text-muted" *ngIf="loadingDoctors()">{{ 'ui.loadingDoctors' | t }}</div>
      <div class="col-12 text-muted" *ngIf="!loadingDoctors() && doctors().length === 0">{{ 'ui.onlineBookingIsNotAvailableYetPlease' | t }}</div>
      <div class="col-md-6 col-lg-4" *ngFor="let d of filtered()">
        <button type="button" class="doc w-100 text-start border rounded p-3 bg-transparent" [class.active]="doctor()?.id === d.id" (click)="pickDoctor(d)" [attr.aria-pressed]="doctor()?.id === d.id">
          <div class="fw-semibold"><i class="ri-stethoscope-line me-1 text-primary"></i>{{ d.fullName }}</div>
          <div class="small text-muted">{{ d.specialty || d.department || ('ui.generalPractice' | t) }}</div>
        </button>
      </div>
    </div>

    <!-- 2. time -->
    <ng-container *ngIf="doctor() as d">
      <div class="d-flex align-items-center mb-2">
        <h6 class="text-uppercase text-muted small mb-0 flex-grow-1">{{ 'ui.2DayAndTime' | t }}</h6>
        <div class="btn-group btn-group-sm">
          <button type="button" class="btn btn-soft-secondary" (click)="shift(-7)" [disabled]="weekStart() <= today" [attr.aria-label]="'ui.previousWeek' | t"><i class="ri-arrow-left-s-line"></i></button>
          <button type="button" class="btn btn-soft-secondary disabled">{{ weekStart() | date: 'dd.MM' }} – {{ weekEnd() | date: 'dd.MM' }}</button>
          <button type="button" class="btn btn-soft-secondary" (click)="shift(7)" [attr.aria-label]="'ui.nextWeek' | t"><i class="ri-arrow-right-s-line"></i></button>
        </div>
      </div>
      <div *ngIf="loadingSlots()" class="text-muted mb-3">{{ 'ui.lookingForFreeTimes' | t }}</div>
      <div *ngIf="!loadingSlots() && days().length === 0" class="text-muted mb-3">{{ 'ui.noFreeTimesThisWeekTryThe' | t }}</div>
      <div class="mb-3" *ngFor="let day of days()">
        <div class="fw-semibold mb-1">{{ day.date | date: 'EEEE, dd.MM.yyyy' }}</div>
        <div class="d-flex flex-wrap gap-1">
          <button type="button" class="btn btn-sm slot" *ngFor="let s of day.slots"
                  [ngClass]="slot()?.start === s.start ? 'btn-primary' : 'btn-soft-primary'" (click)="slot.set(s)" [attr.aria-pressed]="slot()?.start === s.start">
            {{ s.start | date: 'HH:mm' }}
          </button>
        </div>
      </div>
    </ng-container>

    <!-- 3. confirm -->
    <div class="card border-primary" *ngIf="doctor() && slot()">
      <div class="card-body">
        <h6 class="text-uppercase text-muted small">{{ 'ui.3Confirm' | t }}</h6>
        <p class="mb-2"><strong>{{ doctor()!.fullName }}</strong> · {{ slot()!.start | date: 'EEEE, dd.MM.yyyy, HH:mm' }}</p>
        <label class="form-label small" for="reason">{{ 'ui.reasonForTheVisitOptional' | t }}</label>
        <textarea id="reason" class="form-control mb-3" rows="2" maxlength="500" [(ngModel)]="reason" [placeholder]="'ui.eGCheckUpCoughForALc' | t"></textarea>
        <button type="button" class="btn btn-primary" (click)="book()" [disabled]="busy()">
          <i class="ri-check-line me-1"></i>{{ busy() ? ('ui.booking' | t) : ('ui.bookThisTime' | t) }}
        </button>
        <p class="small text-muted mt-2 mb-0">{{ 'ui.theAppointmentIsConfirmedByTheReception' | t }}</p>
      </div>
    </div>
  `
})
export class PortalBookPage implements OnInit {
  private readonly portal = inject(PortalService);
  private readonly router = inject(Router);

  readonly today = iso(new Date());
  readonly doctors = signal<PortalDoctor[]>([]);
  readonly loadingDoctors = signal(true);
  readonly doctor = signal<PortalDoctor | null>(null);
  readonly weekStart = signal(this.today);
  readonly slots = signal<PortalSlot[]>([]);
  readonly loadingSlots = signal(false);
  readonly slot = signal<PortalSlot | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  filter = '';
  reason = '';

  readonly weekEnd = computed(() => {
    const d = new Date(this.weekStart());
    d.setDate(d.getDate() + 6);
    return iso(d);
  });

  readonly days = computed(() => {
    const byDay = new Map<string, PortalSlot[]>();
    for (const s of this.slots()) {
      const key = s.start.substring(0, 10);
      byDay.set(key, [...(byDay.get(key) ?? []), s]);
    }
    return [...byDay.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([date, slots]) => ({ date, slots }));
  });

  filtered(): PortalDoctor[] {
    const f = this.filter.trim().toLowerCase();
    return f ? this.doctors().filter((d) => [d.fullName, d.specialty, d.department].some((x) => x?.toLowerCase().includes(f))) : this.doctors();
  }

  ngOnInit(): void {
    this.portal.doctors().subscribe({
      next: (d) => {
        this.doctors.set(d);
        this.loadingDoctors.set(false);
      },
      error: (e) => {
        this.loadingDoctors.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }

  pickDoctor(d: PortalDoctor): void {
    this.doctor.set(d);
    this.weekStart.set(this.today);
    this.loadSlots();
  }

  shift(days: number): void {
    const d = new Date(this.weekStart());
    d.setDate(d.getDate() + days);
    const next = iso(d);
    this.weekStart.set(next < this.today ? this.today : next);
    this.loadSlots();
  }

  private loadSlots(): void {
    const d = this.doctor();
    if (!d) return;
    this.slot.set(null);
    this.loadingSlots.set(true);
    this.error.set(null);
    this.portal.slots(d.id, this.weekStart(), 7).subscribe({
      next: (s) => {
        this.slots.set(s);
        this.loadingSlots.set(false);
      },
      error: (e) => {
        this.slots.set([]);
        this.loadingSlots.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }

  book(): void {
    const d = this.doctor();
    const s = this.slot();
    if (!d || !s) return;
    this.busy.set(true);
    this.error.set(null);
    this.portal.book(d.id, s.start, this.reason.trim() || null).subscribe({
      next: () => this.router.navigate(['/portal/appointments']),
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e));
        this.loadSlots();   // the slot may have just been taken
      },
    });
  }
}
