import { ChangeDetectionStrategy, Component, computed, inject, output, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { PatientPickerComponent } from '../../shared/patient-picker.component';
import { DrawerComponent, FeedbackService, StatusBadgeComponent, type Tone } from '../../shared/ui';
import { PatientDto } from '../patients/patients.api';
import { QueuePriority } from '../queue/queue.api';
import { QueueService } from '../queue/queue.service';
import { VisitsService } from '../visits/visits.service';
import { AppointmentBookingDrawerComponent, BookingRequest } from './appointment-booking-drawer.component';
import { AppointmentDto, WaitlistEntryDto, localInput, parseLocal, statusName } from './appointments.api';
import { AppointmentsService } from './appointments.service';

/**
 * The side panels shared by the appointment list and the calendar: booking, one appointment with its actions
 * (arrived → start visit → invoice, move, cancel), and the waiting list.
 *
 *   <app-appointment-drawers #drawers (changed)="load()" />   drawers.book({...}) · drawers.show(id) · drawers.openWaitlist()
 */
@Component({
  selector: 'app-appointment-drawers',
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe, DrawerComponent, StatusBadgeComponent, PatientPickerComponent, AppointmentBookingDrawerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
<app-appointment-booking-drawer [request]="booking()" (closed)="booking.set(null)" (saved)="onBooked()" />

<hms-drawer [open]="!!current()" [title]="current()?.patientName ?? ''" [subtitle]="current()?.medicalRecordNumber ?? null" (closed)="current.set(null)">
  @if (current(); as a) {
    <div class="d-flex align-items-center gap-3 mb-3">
      <div><div class="fs-22 fw-bold lh-1">{{ a.scheduledStart | date: 'HH:mm' }}@if (a.scheduledEnd) {<span class="text-muted fw-normal fs-16"> – {{ a.scheduledEnd | date: 'HH:mm' }}</span>}</div>
        <div class="hms-sub mt-1">{{ a.scheduledStart | date: 'EEEE, d MMMM y' }}</div></div>
      <div class="ms-auto text-end"><hms-status-badge [tone]="tone()" dot>{{ ('cal.status.' + status()) | t }}</hms-status-badge>
        @if (a.ticketCode) { <div class="hms-sub mt-1">{{ 'appt.ticket' | t }} <strong>{{ a.ticketCode }}</strong></div> }</div>
    </div>
    <dl class="hms-dl mb-3">
      <div><dt>{{ 'appt.doctor' | t }}</dt><dd>{{ a.doctorName || '–' }}</dd></div>
      @if (a.serviceName) { <div><dt>{{ 'appt.service' | t }}</dt><dd>{{ a.serviceName }}</dd></div> }
      @if (a.reason) { <div><dt>{{ 'appt.reason' | t }}</dt><dd>{{ a.reason }}</dd></div> }
      @if (a.patientPhone) { <div><dt>{{ 'appt.phone' | t }}</dt><dd><a [href]="'tel:' + a.patientPhone">{{ a.patientPhone }}</a></dd></div> }
      @if (a.statusReason) { <div><dt>{{ 'appt.cancelReason' | t }}</dt><dd>{{ a.statusReason }}</dd></div> }
    </dl>
    @if (a.noShowCount) { <div class="alert alert-warning py-1 small">{{ 'appt.noShows' | t: { count: a.noShowCount } }}</div> }

    <div class="d-grid gap-2">
      @if (a.visitId) {
        <a class="btn btn-primary" [routerLink]="['/visits', a.visitId]"><i class="ri-stethoscope-line me-1"></i>{{ 'appt.openVisit' | t }}</a>
      } @else if (canStart()) {
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="start(a)"><i class="ri-stethoscope-line me-1"></i>{{ 'myDay.start' | t }}</button>
      }
      @if (canCheckIn()) { <button type="button" class="btn btn-success" [disabled]="busy()" (click)="checkIn(a)"><i class="ri-user-follow-line me-1"></i>{{ 'appt.arrived' | t }}</button> }
      @if (a.hasUnbilledServices && canBill) { <a class="btn btn-soft-warning" routerLink="/billing" [queryParams]="{ source: 'visit', patientId: a.patientId }"><i class="ri-bill-line me-1"></i>{{ 'visit.invoice' | t }}</a> }
      @if (canBook && status() === 'Pending') { <button type="button" class="btn btn-soft-primary" [disabled]="busy()" (click)="setStatus(a, 'Confirmed')">{{ 'appt.confirm' | t }}</button> }
      @if (canBook && open()) {
        <button type="button" class="btn btn-soft-secondary" (click)="edit(a)"><i class="ri-edit-line me-1"></i>{{ 'appt.change' | t }}</button>
        @if (started(a)) { <button type="button" class="btn btn-soft-dark" [disabled]="busy()" (click)="setStatus(a, 'NoShow')"><i class="ri-user-unfollow-line me-1"></i>{{ 'appt.markNoShow' | t }}</button> }
        @if (!cancelling()) {
          <button type="button" class="btn btn-soft-danger" (click)="cancelling.set(true)">{{ 'appt.cancel' | t }}</button>
        } @else {
          <div class="border rounded p-2">
            <label class="form-label" for="ap-why">{{ 'appt.cancelReason' | t }}</label>
            <input id="ap-why" type="text" class="form-control mb-2" maxlength="300" [ngModel]="why()" (ngModelChange)="why.set($event)" />
            <button type="button" class="btn btn-danger btn-sm" [disabled]="busy()" (click)="setStatus(a, 'Cancelled')">{{ 'appt.cancel' | t }}</button>
            <button type="button" class="btn btn-light btn-sm ms-1" (click)="cancelling.set(false)">{{ 'appt.keep' | t }}</button>
          </div>
        }
      }
      <a class="btn btn-light" [routerLink]="['/patients', a.patientId, 'card']">{{ 'appt.card' | t }}</a>
    </div>
  }
  <ng-container drawer-footer><button type="button" class="btn btn-light" (click)="current.set(null)">{{ 'common.close' | t }}</button></ng-container>
</hms-drawer>

<hms-drawer [open]="waitOpen()" [title]="'wait.title' | t" [subtitle]="freed() ? ('wait.freed' | t) : null" (closed)="waitOpen.set(false)">
  @if (waitOpen()) {
    @for (w of waitlist(); track w.id) {
      <div class="border rounded p-2 mb-2">
        <div class="d-flex"><strong class="me-auto">{{ w.patientName }} @if (w.isUrgent) { <span class="badge bg-danger">{{ 'wait.urgent' | t }}</span> }</strong><span class="small text-muted">{{ w.createdAt | date: 'dd.MM.yyyy' }}</span></div>
        <div class="small text-muted">{{ w.doctorName || ('wait.anyDoctor' | t) }} @if (w.patientPhone) { · <a [href]="'tel:' + w.patientPhone">{{ w.patientPhone }}</a> }
          @if (w.preferredFrom || w.preferredTo) { · {{ w.preferredFrom | date: 'dd.MM' }}–{{ w.preferredTo | date: 'dd.MM' }} }</div>
        @if (w.notes) { <div class="small">{{ w.notes }}</div> }
        <div class="mt-1">
          <button type="button" class="btn btn-sm btn-primary" (click)="bookWaiting(w)">{{ 'appt.book' | t }}</button>
          <button type="button" class="btn btn-sm btn-light ms-1" [disabled]="busy()" (click)="removeWaiting(w)">{{ 'wait.remove' | t }}</button>
        </div>
      </div>
    } @empty { <p class="text-muted">{{ 'wait.empty' | t }}</p> }

    <h6 class="mt-4">{{ 'wait.add' | t }}</h6>
    @if (wPatient(); as p) { <div class="mb-2"><strong>{{ p.fullName }}</strong> <button type="button" class="btn btn-link btn-sm p-0" (click)="clearWaitPatient()">{{ 'appt.changePatient' | t }}</button></div> }
    @else { <div class="mb-2"><app-patient-picker [(text)]="wText" [placeholder]="'appt.patientSearch' | t" (picked)="wPatient.set($event)" /></div> }
    <div class="row g-2">
      @if (doctors().length > 1) {
        <div class="col-12"><select class="form-select" [(ngModel)]="wDoctorId" [attr.aria-label]="'appt.doctor' | t"><option [ngValue]="null">{{ 'wait.anyDoctor' | t }}</option>@for (d of doctors(); track d.id) { <option [ngValue]="d.id">{{ d.fullName }}</option> }</select></div>
      }
      <div class="col-6"><label class="form-label small" for="w-from">{{ 'visits.from' | t }}</label><input id="w-from" type="date" class="form-control" [(ngModel)]="wFrom" /></div>
      <div class="col-6"><label class="form-label small" for="w-to">{{ 'visits.to' | t }}</label><input id="w-to" type="date" class="form-control" [(ngModel)]="wTo" /></div>
      <div class="col-12"><input type="text" class="form-control" maxlength="500" [(ngModel)]="wNotes" [placeholder]="'wait.notes' | t" [attr.aria-label]="'wait.notes' | t" /></div>
      <div class="col-12 d-flex align-items-center">
        <div class="form-check mb-0"><input id="w-urg" type="checkbox" class="form-check-input" [(ngModel)]="wUrgent" /><label class="form-check-label" for="w-urg">{{ 'wait.urgent' | t }}</label></div>
        <button type="button" class="btn btn-soft-primary btn-sm ms-auto" [disabled]="!wPatient() || busy()" (click)="addWaiting()">{{ 'common.add' | t }}</button>
      </div>
    </div>
  }
  <ng-container drawer-footer><button type="button" class="btn btn-light" (click)="waitOpen.set(false)">{{ 'common.close' | t }}</button></ng-container>
</hms-drawer>
`,
})
export class AppointmentDrawersComponent {
  readonly changed = output<void>();

  private readonly api = inject(AppointmentsService);
  private readonly queue = inject(QueueService);
  private readonly visits = inject(VisitsService);
  private readonly auth = inject(AuthService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly router = inject(Router);

  readonly booking = signal<BookingRequest | null>(null);
  readonly current = signal<AppointmentDto | null>(null);
  readonly busy = signal(false);
  readonly cancelling = signal(false);
  readonly why = signal('');
  readonly waitOpen = signal(false);
  readonly waitlist = signal<WaitlistEntryDto[]>([]);
  /** The day and doctor of an appointment just cancelled: the waiting list shows who could take it. */
  readonly freed = signal<{ doctorId: number | null; start: string } | null>(null);
  readonly doctors = signal<{ id: number; fullName: string }[]>([]);
  readonly wPatient = signal<PatientDto | null>(null);
  wText = '';
  wDoctorId: number | null = null;
  wFrom: string | null = null;
  wTo: string | null = null;
  wNotes = '';
  wUrgent = false;

  readonly canBook = this.auth.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Doctor');
  readonly canBill = ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager'].some((r) => this.auth.hasRole(r));
  private readonly writesVisits = ['Doctor', 'SuperAdmin'].some((r) => this.auth.hasRole(r));

  readonly status = computed(() => (this.current() ? statusName(this.current()!.status) : 'Pending'));
  readonly tone = computed<Tone>(() => (({ Pending: 'warning', Confirmed: 'primary', Completed: 'success', Cancelled: 'danger' }) as Record<string, Tone>)[this.status()] ?? 'neutral');
  readonly open = computed(() => this.status() === 'Pending' || this.status() === 'Confirmed');
  private readonly isToday = computed(() => this.current()?.scheduledStart.substring(0, 10) === localInput(new Date()).substring(0, 10));
  readonly canCheckIn = computed(() => this.isToday() && (this.open() || this.status() === 'NoShow') && !this.current()!.visitId && (this.current()!.ticketStatus == null || this.current()!.ticketStatus === 4));
  readonly canStart = computed(() => this.writesVisits && this.isToday() && (this.open() || this.status() === 'NoShow'));

  // ───────── entry points ─────────

  book(r: BookingRequest): void {
    this.current.set(null);
    this.waitOpen.set(false);
    this.booking.set(r);
  }

  show(id: number): void {
    this.cancelling.set(false);
    this.why.set('');
    this.api.getAppointment(id).subscribe({ next: (a) => this.current.set(a), error: (e) => this.feedback.error(apiErrorMessage(e)) });
  }

  openWaitlist(freed: { doctorId: number | null; start: string } | null = null): void {
    this.freed.set(freed);
    this.waitOpen.set(true);
    this.loadWaitlist();
    if (!this.doctors().length) {
      const day = localInput(new Date()).substring(0, 10);
      this.api.getCalendar(day, day).subscribe({ next: (c) => this.doctors.set(c.doctors), error: () => {} });
    }
  }

  // ───────── one appointment ─────────

  started(a: AppointmentDto): boolean { return parseLocal(a.scheduledStart).getTime() <= Date.now(); }

  edit(a: AppointmentDto): void { this.book({ appointment: a }); }

  onBooked(): void {
    this.booking.set(null);
    this.changed.emit();
  }

  checkIn(a: AppointmentDto): void {
    this.run(this.queue.checkIn({ patientId: a.patientId, appointmentId: a.id, doctorId: a.doctorId, departmentId: a.departmentId, priority: QueuePriority.Normal }), (t) => {
      this.feedback.success(this.i18n.t('appt.checkedIn', { code: t.code }));
      this.show(a.id);
      this.changed.emit();
    });
  }

  start(a: AppointmentDto): void {
    this.run(this.visits.start({ appointmentId: a.id }), (v) => this.router.navigate(['/visits', v.id]));
  }

  setStatus(a: AppointmentDto, status: string): void {
    this.run(this.api.changeStatus(a.id, status, this.why().trim() || null), () => {
      this.current.set(null);
      this.changed.emit();
      if (status === 'Cancelled' && !this.started(a)) this.offerToWaiting(a);
    });
  }

  private offerToWaiting(a: AppointmentDto): void {
    const freed = { doctorId: a.doctorId ?? null, start: a.scheduledStart };
    this.api.getWaitlist(freed.doctorId, freed.start.substring(0, 10)).subscribe({
      next: (list) => {
        if (list.length) this.openWaitlist(freed);
      },
      error: () => {},
    });
  }

  // ───────── waiting list ─────────

  private loadWaitlist(): void {
    const f = this.freed();
    this.api.getWaitlist(f?.doctorId, f?.start.substring(0, 10)).subscribe({ next: (w) => this.waitlist.set(w), error: (e) => this.feedback.error(apiErrorMessage(e)) });
  }

  bookWaiting(w: WaitlistEntryDto): void {
    const f = this.freed();
    this.book({ patient: { id: w.patientId, name: w.patientName }, doctorId: f?.doctorId ?? w.doctorId ?? null, start: f?.start ?? null, reason: w.notes, waitlistEntryId: w.id });
  }

  removeWaiting(w: WaitlistEntryDto): void {
    this.run(this.api.removeFromWaitlist(w.id), () => this.loadWaitlist());
  }

  clearWaitPatient(): void {
    this.wPatient.set(null);
    this.wText = '';
  }

  addWaiting(): void {
    const payload = { patientId: this.wPatient()!.id, doctorId: this.wDoctorId, preferredFrom: this.wFrom || null, preferredTo: this.wTo || null, notes: this.wNotes.trim() || null, isUrgent: this.wUrgent };
    this.run(this.api.addToWaitlist(payload), () => {
      this.clearWaitPatient();
      this.wNotes = '';
      this.wUrgent = false;
      this.wFrom = null;
      this.wTo = null;
      this.loadWaitlist();
    });
  }

  private run<T>(call: Observable<T>, done: (v: T) => void): void {
    if (this.busy()) return;
    this.busy.set(true);
    call.subscribe({
      next: (v) => {
        this.busy.set(false);
        done(v);
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }
}
