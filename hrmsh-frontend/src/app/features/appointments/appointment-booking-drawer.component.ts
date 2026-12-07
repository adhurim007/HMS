import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { PatientPickerComponent } from '../../shared/patient-picker.component';
import { DrawerComponent, FeedbackService } from '../../shared/ui';
import { BillingService } from '../billing/billing.service';
import { ServiceItemListDto } from '../billing/billing.api';
import { PatientDto } from '../patients/patients.api';
import { AppointmentCalendarDto, AppointmentDto, localInput, parseLocal, statusName } from './appointments.api';
import { AppointmentsService } from './appointments.service';

/** What the booking form opens with. `appointment` means changing that one. */
export interface BookingRequest {
  patient?: { id: number; name: string } | null;
  doctorId?: number | null;
  /** Local "yyyy-MM-ddTHH:mm", or only the date. */
  start?: string | null;
  reason?: string | null;
  waitlistEntryId?: number | null;
  appointment?: AppointmentDto | null;
}

const pad = (n: number) => String(n).padStart(2, '0');

/** Books or changes an appointment: patient, doctor, service (sets the length), day and one of the free times. */
@Component({
  selector: 'app-appointment-booking-drawer',
  imports: [FormsModule, TranslatePipe, PatientPickerComponent, DrawerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
<hms-drawer [open]="!!request()" [title]="(editing() ? 'appt.editTitle' : 'appt.newTitle') | t" (closed)="closed.emit()">
  @if (request()) {
    @if (error()) { <div class="alert alert-danger py-2">{{ error() }}</div> }
    <div class="mb-3">
      <label class="form-label">{{ 'appt.patient' | t }} *</label>
      @if (patient(); as p) {
        <div class="d-flex align-items-center gap-2"><strong>{{ p.name }}</strong>
          @if (!editing()) { <button type="button" class="btn btn-link btn-sm p-0" (click)="clearPatient()">{{ 'appt.changePatient' | t }}</button> }
        </div>
        @if (noShows() > 0) { <div class="small text-danger"><i class="ri-user-unfollow-line me-1"></i>{{ 'appt.noShows' | t: { count: noShows() } }}</div> }
      } @else {
        <app-patient-picker [(text)]="pickerText" [placeholder]="'appt.patientSearch' | t" (picked)="pickPatient($event)" />
      }
    </div>
    <div class="row g-3">
      <div class="col-sm-6">
        <label class="form-label" for="bk-doctor">{{ 'appt.doctor' | t }} *</label>
        <select id="bk-doctor" class="form-select" [ngModel]="doctorId()" (ngModelChange)="doctorId.set($event); time.set('')">
          <option [ngValue]="null">{{ 'appt.pickDoctor' | t }}</option>
          @for (d of doctors(); track d.id) { <option [ngValue]="d.id">{{ d.fullName }}</option> }
        </select>
      </div>
      <div class="col-sm-6">
        <label class="form-label" for="bk-service">{{ 'appt.service' | t }}</label>
        <select id="bk-service" class="form-select" [ngModel]="serviceId()" (ngModelChange)="pickService($event)">
          <option [ngValue]="null">–</option>
          @for (s of services(); track s.id) { <option [ngValue]="s.id">{{ s.name }}{{ s.durationMinutes ? ' (' + s.durationMinutes + ' min)' : '' }}</option> }
        </select>
      </div>
      <div class="col-sm-5">
        <label class="form-label" for="bk-date">{{ 'appt.date' | t }} *</label>
        <input id="bk-date" type="date" class="form-control" [min]="today" [ngModel]="date()" (ngModelChange)="pickDate($event)" />
      </div>
      <div class="col-sm-4">
        <label class="form-label" for="bk-time">{{ 'appt.time' | t }} *</label>
        <input id="bk-time" type="time" class="form-control" [ngModel]="time()" (ngModelChange)="time.set($event)" />
      </div>
      <div class="col-sm-3">
        <label class="form-label" for="bk-len">{{ 'appt.minutes' | t }}</label>
        <input id="bk-len" type="number" min="5" step="5" class="form-control" [ngModel]="length()" (ngModelChange)="customLength.set($event)" />
      </div>
      @if (doctorId()) {
        <div class="col-12">
          <div class="small text-muted mb-1">{{ 'appt.freeTimes' | t }}</div>
          <div class="d-flex flex-wrap gap-1">
            @for (s of slots(); track s) {
              <button type="button" class="btn btn-sm" [class.btn-primary]="time() === s" [class.btn-soft-success]="time() !== s" (click)="time.set(s)">{{ s }}</button>
            } @empty { <span class="small">{{ (loading() ? 'common.loading' : 'appt.noFree') | t }}</span> }
          </div>
        </div>
      }
      <div class="col-12">
        <label class="form-label" for="bk-reason">{{ 'appt.reason' | t }}</label>
        <input id="bk-reason" type="text" class="form-control" maxlength="500" [ngModel]="reason()" (ngModelChange)="reason.set($event)" />
      </div>
    </div>
  }
  <ng-container drawer-footer>
    <button type="button" class="btn btn-light" (click)="closed.emit()">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="saving() || !ready()" (click)="save()">{{ (editing() ? 'common.save' : 'appt.book') | t }}</button>
  </ng-container>
</hms-drawer>
`,
})
export class AppointmentBookingDrawerComponent {
  readonly request = input<BookingRequest | null>(null);
  readonly closed = output<void>();
  readonly saved = output<AppointmentDto>();

  private readonly api = inject(AppointmentsService);
  private readonly billing = inject(BillingService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  readonly today = localInput(new Date()).substring(0, 10);
  readonly patient = signal<{ id: number; name: string } | null>(null);
  readonly noShows = signal(0);
  readonly doctorId = signal<number | null>(null);
  readonly serviceId = signal<number | null>(null);
  readonly date = signal('');
  readonly time = signal('');
  readonly customLength = signal<number | null>(null);
  readonly reason = signal('');
  readonly calendar = signal<AppointmentCalendarDto | null>(null);
  readonly services = signal<ServiceItemListDto[]>([]);
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly error = signal('');
  pickerText = '';
  private calendarSeq = 0;

  readonly editing = computed(() => this.request()?.appointment ?? null);
  readonly doctors = computed(() => this.calendar()?.doctors ?? []);
  readonly doctor = computed(() => this.doctors().find((d) => d.id === this.doctorId()) ?? null);
  readonly length = computed(() => this.customLength() || this.services().find((s) => s.id === this.serviceId())?.durationMinutes || this.doctor()?.slotMinutes || 30);
  readonly ready = computed(() => !!this.patient() && !!this.doctorId() && !!this.date() && !!this.time());

  /** Times of the day with enough room for the appointment, inside the doctor's hours. */
  readonly slots = computed<string[]>(() => {
    const cal = this.calendar();
    const doc = this.doctor();
    const hours = doc?.hours.find((h) => h.date.substring(0, 10) === this.date());
    if (!cal || !doc || !hours) return [];
    const own = this.editing()?.id;
    const busy = cal.appointments
      .filter((a) => a.doctorId === doc.id && a.id !== own && statusName(a.status) !== 'NoShow')
      .map((a) => [parseLocal(a.start).getTime(), parseLocal(a.end).getTime()]);
    const end = parseLocal(hours.end).getTime();
    const len = this.length() * 60000;
    const out: string[] = [];
    for (let s = parseLocal(hours.start).getTime(); s + len <= end; s += Math.max(5, doc.slotMinutes) * 60000) {
      if (s < Date.now() || busy.some(([b, e]) => b < s + len && e > s)) continue;
      const d = new Date(s);
      out.push(`${pad(d.getHours())}:${pad(d.getMinutes())}`);
    }
    return out;
  });

  constructor() {
    effect(() => {
      const r = this.request();
      if (r) untracked(() => this.open(r));
    });
  }

  private open(r: BookingRequest): void {
    const a = r.appointment;
    const start = a?.scheduledStart ?? r.start ?? this.today;
    this.error.set('');
    this.saving.set(false);
    this.pickerText = '';
    this.noShows.set(0);
    this.patient.set(a ? { id: a.patientId, name: a.patientName ?? '' } : (r.patient ?? null));
    if (this.patient()) this.loadNoShows();
    this.doctorId.set(a?.doctorId ?? r.doctorId ?? null);
    this.serviceId.set(a?.serviceItemId ?? null);
    this.customLength.set(a?.scheduledEnd ? Math.round((parseLocal(a.scheduledEnd).getTime() - parseLocal(a.scheduledStart).getTime()) / 60000) : null);
    this.reason.set(a?.reason ?? r.reason ?? '');
    this.time.set(start.length >= 16 ? start.substring(11, 16) : '');
    this.pickDate(start.substring(0, 10), true);
    if (!this.services().length) {
      this.billing.getServiceItems({ page: 1, pageSize: 500, isActive: true, sortBy: 'name', sortDescending: false }).subscribe({ next: (x) => this.services.set(x.items), error: () => {} });
    }
  }

  pickDate(key: string, keepTime = false): void {
    this.date.set(key);
    if (!keepTime) this.time.set('');
    if (!key) return;
    const seq = ++this.calendarSeq;
    this.loading.set(true);
    this.api.getCalendar(key, key).subscribe({
      next: (c) => {
        if (seq !== this.calendarSeq) return;
        this.loading.set(false);
        this.calendar.set(c);
        // A doctor books only for themself.
        if (c.doctors.length === 1 && !this.doctorId()) this.doctorId.set(c.doctors[0].id);
      },
      error: (e) => {
        if (seq !== this.calendarSeq) return;
        this.loading.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }

  pickService(id: number | null): void {
    this.serviceId.set(id);
    this.customLength.set(null);
  }

  pickPatient(p: PatientDto): void {
    this.patient.set({ id: p.id, name: p.fullName });
    this.loadNoShows();
  }

  clearPatient(): void {
    this.patient.set(null);
    this.pickerText = '';
    this.noShows.set(0);
  }

  private loadNoShows(): void {
    const id = this.patient()!.id;
    this.api.getAppointments({ pageNumber: 1, pageSize: 1, patientId: id, status: 'NoShow' }).subscribe({
      next: (r) => {
        if (this.patient()?.id === id) this.noShows.set(r.totalCount);
      },
      error: () => {},
    });
  }

  save(): void {
    if (this.saving() || !this.ready()) return;
    const start = `${this.date()}T${this.time()}`;
    const end = localInput(new Date(parseLocal(start).getTime() + this.length() * 60000));
    const a = this.editing();
    const common = {
      facilityId: a?.facilityId ?? null,
      doctorId: this.doctorId(),
      departmentId: this.doctor()?.departmentId ?? (a?.doctorId === this.doctorId() ? (a?.departmentId ?? null) : null),
      scheduledStart: start,
      scheduledEnd: end,
      reason: this.reason().trim() || null,
      serviceItemId: this.serviceId(),
    };
    this.saving.set(true);
    this.error.set('');
    const call = a
      ? this.api.updateAppointment(a.id, common)
      : this.api.createAppointment({ ...common, patientId: this.patient()!.id, waitlistEntryId: this.request()?.waitlistEntryId ?? null });
    call.subscribe({
      next: (dto) => {
        this.saving.set(false);
        this.feedback.success(this.i18n.t(a ? 'common.saved' : 'appt.booked'));
        this.saved.emit(dto);
      },
      error: (e) => {
        this.saving.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }
}
