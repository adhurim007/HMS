import { Component, EventEmitter, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AppointmentDto } from './appointments.api';
import { DoctorCalendarSlotDto } from '../doctors/doctors.api';

export interface CalendarDay {
  date: Date;
  inMonth: boolean;
  key: string;
}

/** "yyyy-MM-dd" of a date in the browser's local time zone (never via toISOString, which is UTC). */
export function localDateKey(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Monday-first weeks covering the whole month of `month`. */
export function buildMonthWeeks(month: Date): CalendarDay[][] {
  const first = new Date(month.getFullYear(), month.getMonth(), 1);
  const last = new Date(month.getFullYear(), month.getMonth() + 1, 0);
  const start = new Date(first);
  start.setDate(first.getDate() - ((first.getDay() + 6) % 7));
  const end = new Date(last);
  end.setDate(last.getDate() + (6 - ((last.getDay() + 6) % 7)));

  const weeks: CalendarDay[][] = [];
  const cursor = new Date(start);
  while (cursor <= end) {
    const week: CalendarDay[] = [];
    for (let i = 0; i < 7; i++) {
      week.push({ date: new Date(cursor), inMonth: cursor.getMonth() === month.getMonth(), key: localDateKey(cursor) });
      cursor.setDate(cursor.getDate() + 1);
    }
    weeks.push(week);
  }
  return weeks;
}

const STATUS_CLASS: Record<string, string> = {
  Pending: 'bg-warning-subtle text-warning',
  Confirmed: 'bg-info-subtle text-info',
  Completed: 'bg-success-subtle text-success',
  Cancelled: 'bg-danger-subtle text-danger',
  NoShow: 'bg-secondary-subtle text-secondary',
};
const STATUS_BY_NUMBER = ['', 'Pending', 'Confirmed', 'Completed', 'Cancelled', 'NoShow'];

/**
 * Month grid for the appointments page. Doctors see their own appointments per day; reception sees the
 * selected doctor's bookable slots. Presentational only: the page loads data and handles the events.
 */
@Component({
  selector: 'app-appointments-calendar',
  standalone: true,
  imports: [CommonModule],
  styles: [
    `.calendar-slot-list { display: flex; flex-wrap: wrap; align-items: center; }
     .calendar-slot-btn { min-width: 58px; white-space: nowrap; padding: 0.15rem 0.35rem; }
     .cursor-pointer { cursor: pointer; }`,
  ],
  template: `
    <div class="d-flex justify-content-between align-items-center mb-3">
      <div class="btn-group btn-group-sm">
        <button type="button" class="btn btn-soft-secondary" (click)="previous.emit()" aria-label="Previous month">
          <i class="ri-arrow-left-s-line"></i>
        </button>
        <button type="button" class="btn btn-soft-secondary" (click)="today.emit()">Today</button>
        <button type="button" class="btn btn-soft-secondary" (click)="next.emit()" aria-label="Next month">
          <i class="ri-arrow-right-s-line"></i>
        </button>
      </div>
      <h5 class="mb-0">{{ month | date: 'MMMM yyyy' }}</h5>
      <span></span>
    </div>

    <div *ngIf="loading" class="text-center py-4">
      <div class="spinner-border text-primary" role="status"><span class="visually-hidden">Loading...</span></div>
    </div>

    <div class="table-responsive" *ngIf="!loading">
      <table class="table table-bordered mb-0 calendar-table">
        <thead class="table-light">
          <tr>
            <th class="text-center" *ngFor="let d of dayNames">{{ d }}</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let week of weeks">
            <td *ngFor="let day of week" class="align-top p-1" [class.table-active]="day.key === todayKey">
              <div
                class="small fw-semibold mb-1 cursor-pointer"
                [class.text-muted]="!day.inMonth"
                (click)="dayClick.emit({ date: day.date })"
                title="Create appointment on this day"
              >
                {{ day.date.getDate() }}
              </div>

              <ng-container *ngIf="doctorView">
                <div
                  class="calendar-event badge rounded-pill text-start w-100 mb-1"
                  *ngFor="let ap of appointmentsByDay[day.key] ?? []"
                  [ngClass]="statusClass(ap.status)"
                >
                  <div class="d-flex align-items-center justify-content-between gap-1">
                    <div class="d-block text-truncate">{{ ap.scheduledStart | date: 'HH:mm' }} · {{ patientName(ap.patientId) }}</div>
                    <button
                      type="button"
                      class="btn btn-link btn-sm p-0 text-danger"
                      title="Cancel appointment"
                      [attr.aria-label]="'Cancel appointment of ' + patientName(ap.patientId)"
                      [disabled]="isCancelled(ap.status)"
                      (click)="cancel.emit(ap); $event.stopPropagation()"
                    >
                      <i class="ri-close-circle-line"></i>
                    </button>
                  </div>
                </div>
              </ng-container>

              <ng-container *ngIf="!doctorView">
                <div class="calendar-slot-list">
                  <button
                    type="button"
                    class="btn btn-sm calendar-slot-btn me-1 mb-1"
                    *ngFor="let s of slotsByDate[day.key] ?? []"
                    [ngClass]="s.isAvailable ? 'btn-soft-success' : 'btn-soft-secondary'"
                    [disabled]="!s.isAvailable"
                    [title]="s.isAvailable ? 'Available' : 'Booked'"
                    (click)="dayClick.emit({ date: day.date, slot: s })"
                  >
                    {{ s.slotStart | date: 'HH:mm' }}
                  </button>
                </div>
              </ng-container>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  `,
})
export class AppointmentsCalendarComponent implements OnChanges {
  @Input({ required: true }) month!: Date;
  @Input() loading = false;
  /** Doctor: show own appointments. Otherwise: show the selected doctor's slots. */
  @Input() doctorView = false;
  @Input() appointments: AppointmentDto[] = [];
  /** Slots keyed by local "yyyy-MM-dd". */
  @Input() slotsByDate: Record<string, DoctorCalendarSlotDto[]> = {};
  @Input() patientName: (patientId: number) => string = (id) => `#${id}`;

  @Output() readonly previous = new EventEmitter<void>();
  @Output() readonly next = new EventEmitter<void>();
  @Output() readonly today = new EventEmitter<void>();
  @Output() readonly dayClick = new EventEmitter<{ date: Date; slot?: DoctorCalendarSlotDto }>();
  @Output() readonly cancel = new EventEmitter<AppointmentDto>();

  readonly dayNames = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];
  readonly todayKey = localDateKey(new Date());
  weeks: CalendarDay[][] = [];
  appointmentsByDay: Record<string, AppointmentDto[]> = {};

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['month']) this.weeks = buildMonthWeeks(this.month);
    if (changes['appointments']) {
      // Group by the local day of the start time (the API returns UTC instants).
      const byDay: Record<string, AppointmentDto[]> = {};
      for (const a of this.appointments) {
        if (!a.scheduledStart) continue;
        const key = localDateKey(new Date(a.scheduledStart));
        (byDay[key] ??= []).push(a);
      }
      Object.values(byDay).forEach((list) => list.sort((x, y) => x.scheduledStart.localeCompare(y.scheduledStart)));
      this.appointmentsByDay = byDay;
    }
  }

  statusClass(status: string | number): string {
    const name = typeof status === 'number' ? STATUS_BY_NUMBER[status] : status;
    return STATUS_CLASS[name] ?? 'bg-secondary-subtle text-secondary';
  }

  isCancelled(status: string | number): boolean {
    return status === 'Cancelled' || status === 4;
  }
}
