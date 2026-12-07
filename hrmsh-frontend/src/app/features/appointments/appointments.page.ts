import { Component, DestroyRef, OnInit, ViewChild, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, debounceTime } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { DoctorsService } from '../doctors/doctors.service';
import { DoctorDto } from '../doctors/doctors.api';
import { PatientsService } from '../patients/patients.service';
import { AppointmentDrawersComponent } from './appointment-drawers.component';
import { AppointmentsCalendarComponent, localDateKey } from './appointments-calendar.component';
import { AppointmentDto, STATUS_NAMES, statusName } from './appointments.api';
import { AvatarComponent, EmptyStateComponent, PageHeaderComponent, StatusBadgeComponent, type Tone } from '../../shared/ui';
import { AppointmentsService } from './appointments.service';

const STATUS_TONE: Record<string, Tone> = { Pending: 'warning', Confirmed: 'primary', Completed: 'success', Cancelled: 'danger', NoShow: 'neutral' };
const QUICK = ['today', 'tomorrow', 'week', 'all'] as const;
type Quick = (typeof QUICK)[number];

/** Appointments as a list or a month; every row opens the appointment's panel with its actions. */
@Component({
  selector: 'app-appointments-page',
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe, AppointmentsCalendarComponent, AppointmentDrawersComponent, PageHeaderComponent, AvatarComponent, EmptyStateComponent, StatusBadgeComponent],
  templateUrl: './appointments.page.html',
  styleUrl: './appointments.page.scss',
})
export class AppointmentsPage implements OnInit {
  private readonly api = inject(AppointmentsService);
  private readonly doctorsApi = inject(DoctorsService);
  private readonly patients = inject(PatientsService);
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  @ViewChild('drawers') drawers!: AppointmentDrawersComponent;

  readonly quick = QUICK;
  readonly today = localDateKey(new Date());
  readonly statuses = STATUS_NAMES.filter((s) => s);
  readonly isDoctorOnly = this.auth.hasRole('Doctor') && !['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception'].some((r) => this.auth.hasRole(r));

  /** Nurses see the list; booking is for the desk and doctors. */
  readonly canBook = this.auth.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Doctor');

  view: 'list' | 'month' = 'list';
  items: AppointmentDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = 20;
  sortBy = 'scheduledstart';
  sortDesc = false;
  loading = false;
  error = '';

  search = '';
  status: string | null = null;
  doctorId: number | null = null;
  /** The list starts with today: the usual question at the desk. */
  from: string | null = localDateKey(new Date());
  to: string | null = localDateKey(new Date());
  patient: { id: number; name: string } | null = null;
  doctors: DoctorDto[] = [];
  month = new Date();
  readonly search$ = new Subject<void>();
  private seq = 0;

  get lastPage(): number { return Math.max(1, Math.ceil(this.totalCount / this.pageSize)); }

  ngOnInit(): void {
    this.search$.pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reload());
    const id = Number(this.route.snapshot.queryParamMap.get('patientId'));
    if (id > 0) {
      this.patient = { id, name: '#' + id };
      this.from = null;
      this.to = null;
      this.sortDesc = true;
      this.patients.getPatient(id).subscribe({ next: (p) => (this.patient = { id, name: p.fullName }), error: () => {} });
    }
    if (!this.isDoctorOnly) {
      this.doctorsApi
        .getDoctors({ pageNumber: 1, pageSize: 200, sortBy: 'fullName', sortDesc: false, search: null, departmentId: null, isActive: true })
        .subscribe({ next: (r) => (this.doctors = r.items ?? []), error: () => {} });
    }
    this.load();
  }

  reload(): void {
    this.page = 1;
    this.load();
  }

  load(): void {
    const seq = ++this.seq;
    const inMonth = this.view === 'month';
    const y = this.month.getFullYear();
    const m = this.month.getMonth();
    this.loading = true;
    this.error = '';
    this.api
      .getAppointments({
        pageNumber: inMonth ? 1 : this.page,
        pageSize: inMonth ? 1000 : this.pageSize,
        sortBy: inMonth ? 'scheduledstart' : this.sortBy,
        sortDesc: inMonth ? false : this.sortDesc,
        search: this.search.trim() || null,
        patientId: this.patient?.id,
        doctorId: this.doctorId,
        status: this.status,
        from: inMonth ? localDateKey(new Date(y, m, 1)) : this.from,
        to: inMonth ? localDateKey(new Date(y, m + 1, 0)) : this.to,
      })
      .subscribe({
        next: (r) => {
          if (seq !== this.seq) return;
          this.loading = false;
          this.items = r.items;
          this.totalCount = r.totalCount;
        },
        error: (e) => {
          if (seq !== this.seq) return;
          this.loading = false;
          this.error = apiErrorMessage(e);
        },
      });
  }

  setView(v: 'list' | 'month'): void {
    this.view = v;
    this.items = [];
    this.reload();
  }

  shiftMonth(n: number): void {
    this.month = n ? new Date(this.month.getFullYear(), this.month.getMonth() + n, 1) : new Date();
    this.load();
  }

  clearFilters(): void {
    this.search = '';
    this.status = null;
    this.doctorId = null;
    this.from = null;
    this.to = null;
    this.patient = null;
    this.reload();
  }

  sort(column: string): void {
    this.sortDesc = this.sortBy === column ? !this.sortDesc : false;
    this.sortBy = column;
    this.load();
  }

  go(delta: number): void {
    const next = this.page + delta;
    if (next < 1 || next > this.lastPage) return;
    this.page = next;
    this.load();
  }

  newAppointment(day?: Date): void {
    this.drawers.book({ patient: this.patient, doctorId: this.doctorId, start: day ? localDateKey(day) : null });
  }

  name(a: AppointmentDto): string { return statusName(a.status); }
  tone(a: AppointmentDto): Tone { return STATUS_TONE[statusName(a.status)]; }
  day(a: AppointmentDto): string { return a.scheduledStart.substring(0, 10); }

  /** Arrived today and not yet in the queue or with the doctor. */
  canArrive(a: AppointmentDto): boolean {
    return this.day(a) === this.today && ['Pending', 'Confirmed'].includes(this.name(a)) && !a.visitId && !a.ticketCode;
  }

  setQuick(q: Quick): void {
    [this.from, this.to] = this.quickRange(q);
    this.sortDesc = false;
    this.reload();
  }

  isQuick(q: Quick): boolean {
    const [from, to] = this.quickRange(q);
    return (this.from || null) === from && (this.to || null) === to;
  }

  private quickRange(q: Quick): [string | null, string | null] {
    if (q === 'all') return [null, null];
    const at = (days: number) => {
      const d = new Date();
      d.setDate(d.getDate() + days);
      return localDateKey(d);
    };
    return q === 'today' ? [at(0), at(0)] : q === 'tomorrow' ? [at(1), at(1)] : [at(0), at(6)];
  }
}
