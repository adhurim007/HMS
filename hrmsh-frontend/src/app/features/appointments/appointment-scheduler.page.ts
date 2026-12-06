import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AppointmentsService } from './appointments.service';
import { AppointmentCalendarDto, AppointmentStatus, CalendarAppointmentDto, CalendarDoctorDto } from './appointments.api';
import { localDateKey } from './appointments-calendar.component';
import { EmptyStateComponent, FeedbackService } from '../../shared/ui';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';

type Mode = 'day' | 'week';

interface Block {
  appt: CalendarAppointmentDto;
  top: number;
  height: number;
  status: string;
}

interface FreeSlot {
  start: Date;
  end: Date;
  top: number;
  height: number;
}

interface Column {
  key: string;
  date: Date;
  doctor: CalendarDoctorDto;
  title: string;
  subtitle: string;
  isToday: boolean;
  work: { top: number; height: number } | null;
  blocks: Block[];
  free: FreeSlot[];
}

/** Pixels per minute of the grid: an hour is 84 px, a 15-minute row 21 px. */
const PX = 1.4;
const SNAP = 5;
const STATUS = ['', 'Pending', 'Confirmed', 'Completed', 'Cancelled', 'NoShow'];

/**
 * Day and week appointment calendar. Day: one column per doctor. Week: one doctor, one column per day.
 * Free slots inside working hours open the booking form; appointments are moved by dragging them to another time or doctor.
 */
@Component({
  selector: 'app-appointment-scheduler-page',
  imports: [CommonModule, FormsModule, RouterLink, EmptyStateComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .cal-wrap { overflow: auto; max-height: calc(100vh - 260px); border: 1px solid var(--bs-border-color); border-radius: .375rem; background: var(--bs-body-bg); }
    .cal-head { position: sticky; top: 0; z-index: 3; display: flex; background: var(--bs-tertiary-bg); border-bottom: 1px solid var(--bs-border-color); }
    .cal-body { display: flex; position: relative; }
    .cal-gutter { position: sticky; left: 0; z-index: 2; width: 56px; flex: 0 0 56px; background: var(--bs-tertiary-bg); border-right: 1px solid var(--bs-border-color); }
    .cal-head .cal-gutter { z-index: 4; }
    .cal-hour { position: absolute; left: 0; right: 0; font-size: 11px; color: var(--bs-secondary-color); text-align: right; padding-right: 6px; transform: translateY(-50%); }
    .cal-colhead { flex: 1 0 150px; min-width: 150px; padding: 6px 8px; border-right: 1px solid var(--bs-border-color); font-size: 13px; }
    .cal-colhead.today { background: var(--bs-primary-bg-subtle); }
    .cal-col { flex: 1 0 150px; min-width: 150px; position: relative; border-right: 1px solid var(--bs-border-color);
      background-color: var(--bs-secondary-bg);
      background-image: repeating-linear-gradient(to bottom, var(--bs-border-color) 0, var(--bs-border-color) 1px, transparent 1px, transparent 84px); }
    .cal-col.drop-target { outline: 2px dashed var(--bs-primary); outline-offset: -2px; }
    .cal-work { position: absolute; left: 0; right: 0; background-color: var(--bs-body-bg);
      background-image: repeating-linear-gradient(to bottom, var(--bs-border-color-translucent) 0, var(--bs-border-color-translucent) 1px, transparent 1px, transparent 21px); }
    .cal-free { position: absolute; left: 3px; right: 3px; border: 1px dashed transparent; border-radius: 4px; background: transparent; font-size: 11px;
      color: transparent; text-align: left; padding: 1px 6px; z-index: 1; }
    .cal-free:hover, .cal-free:focus-visible { border-color: var(--bs-success); color: var(--bs-success); background: var(--bs-success-bg-subtle); }
    .cal-appt { position: absolute; left: 3px; right: 3px; border-radius: 4px; padding: 2px 6px; font-size: 12px; line-height: 1.25; overflow: hidden;
      border-left: 4px solid; z-index: 2; box-shadow: 0 1px 2px rgba(0,0,0,.08); }
    .cal-appt.movable { cursor: grab; }
    .cal-appt.dragging { opacity: .45; }
    .st-Pending { background: var(--bs-warning-bg-subtle); border-color: var(--bs-warning); }
    .st-Confirmed { background: var(--bs-primary-bg-subtle); border-color: var(--bs-primary); }
    .st-Completed { background: var(--bs-success-bg-subtle); border-color: var(--bs-success); }
    .st-NoShow { background: var(--bs-secondary-bg); border-color: var(--bs-secondary); text-decoration: line-through; opacity: .75; }
    .cal-ghost { position: absolute; left: 3px; right: 3px; border: 2px dashed var(--bs-primary); border-radius: 4px; background: rgba(var(--bs-primary-rgb), .08);
      font-size: 11px; color: var(--bs-primary); padding: 1px 6px; z-index: 3; pointer-events: none; }
    .cal-now { position: absolute; left: 0; right: 0; height: 0; border-top: 2px solid var(--bs-danger); z-index: 3; pointer-events: none; }
    .legend-dot { display: inline-block; width: 10px; height: 10px; border-radius: 2px; border-left: 3px solid; margin-right: 4px; vertical-align: middle; }
  `],
  template: `
    <div class="page-title-box d-sm-flex align-items-center justify-content-between">
      <h4 class="mb-sm-0">{{ 'cal.title' | t }}</h4>
      <ol class="breadcrumb m-0">
        <li class="breadcrumb-item"><a routerLink="/appointments" class="text-reset">{{ 'cal.appointments' | t }}</a></li>
        <li class="breadcrumb-item active">{{ 'cal.title' | t }}</li>
      </ol>
    </div>

    <div class="card mb-3">
      <div class="card-body py-2 d-flex flex-wrap align-items-center gap-2">
        <div class="btn-group btn-group-sm">
          <button type="button" class="btn" [class.btn-primary]="mode() === 'day'" [class.btn-soft-primary]="mode() !== 'day'" (click)="setMode('day')">{{ 'cal.day' | t }}</button>
          <button type="button" class="btn" [class.btn-primary]="mode() === 'week'" [class.btn-soft-primary]="mode() !== 'week'" (click)="setMode('week')">{{ 'cal.week' | t }}</button>
        </div>
        <div class="btn-group btn-group-sm">
          <button type="button" class="btn btn-light" (click)="shift(-1)" [attr.aria-label]="'cal.previous' | t"><i class="ri-arrow-left-s-line"></i></button>
          <button type="button" class="btn btn-light" (click)="goToday()">{{ 'cal.today' | t }}</button>
          <button type="button" class="btn btn-light" (click)="shift(1)" [attr.aria-label]="'cal.next' | t"><i class="ri-arrow-right-s-line"></i></button>
        </div>
        <input type="date" class="form-control form-control-sm" style="max-width: 160px" [ngModel]="dateKey()" (ngModelChange)="pickDate($event)" />
        <strong class="ms-1">{{ rangeLabel() }}</strong>
        <span class="flex-grow-1"></span>
        @if (mode() === 'week' && allDoctors().length > 1) {
          <select class="form-select form-select-sm" style="max-width: 240px" [ngModel]="weekDoctorId()" (ngModelChange)="pickWeekDoctor($event)">
            @for (d of allDoctors(); track d.id) { <option [ngValue]="d.id">{{ d.fullName }}</option> }
          </select>
        }
        <button type="button" class="btn btn-sm btn-light" (click)="load()" [disabled]="loading()" [attr.aria-label]="'cal.refresh' | t"><i class="ri-refresh-line"></i></button>
      </div>
      @if (mode() === 'day' && allDoctors().length > 1) {
        <div class="card-body pt-0 pb-2 d-flex flex-wrap gap-1 align-items-center">
          <span class="small text-muted me-1">{{ 'cal.doctors' | t }}:</span>
          @for (d of allDoctors(); track d.id) {
            <button type="button" class="btn btn-sm py-0" [class.btn-primary]="!hidden().has(d.id)" [class.btn-outline-secondary]="hidden().has(d.id)" (click)="toggleDoctor(d.id)">{{ d.fullName }}</button>
          }
        </div>
      }
    </div>

    <div class="d-flex flex-wrap gap-3 small text-muted mb-2">
      <span><span class="legend-dot st-Pending"></span>{{ 'cal.status.Pending' | t }}</span>
      <span><span class="legend-dot st-Confirmed"></span>{{ 'cal.status.Confirmed' | t }}</span>
      <span><span class="legend-dot st-Completed"></span>{{ 'cal.status.Completed' | t }}</span>
      <span><span class="legend-dot st-NoShow"></span>{{ 'cal.status.NoShow' | t }}</span>
      <span class="ms-auto"><i class="ri-drag-move-line me-1"></i>{{ 'cal.hint' | t }}</span>
    </div>

    @if (error()) {
      <div class="alert alert-danger py-2">{{ error() }}</div>
    }

    @if (!loading() && columns().length === 0) {
      <hms-empty-state icon="ri-calendar-close-line" [title]="'cal.noDoctorsTitle' | t" [text]="'cal.noDoctorsText' | t" />
    } @else if (data()) {
      <div class="cal-wrap" [class.opacity-50]="loading()">
        <div class="cal-head">
          <div class="cal-gutter"></div>
          @for (c of columns(); track c.key) {
            <div class="cal-colhead" [class.today]="c.isToday">
              <div class="fw-semibold text-truncate">{{ c.title }}</div>
              <div class="small text-muted text-truncate">{{ c.subtitle }}</div>
            </div>
          }
        </div>
        <div class="cal-body" [style.height.px]="gridHeight()">
          <div class="cal-gutter" [style.height.px]="gridHeight()">
            @for (h of hours(); track h.minutes) {
              <div class="cal-hour" [style.top.px]="h.top">{{ h.label }}</div>
            }
          </div>
          @for (c of columns(); track c.key) {
            <div class="cal-col" [class.drop-target]="ghost()?.key === c.key"
                 (dragover)="dragOver($event, c)" (dragleave)="dragLeave($event, c)" (drop)="drop($event, c)">
              @if (c.work; as w) {
                <div class="cal-work" [style.top.px]="w.top" [style.height.px]="w.height"></div>
              }
              @for (f of c.free; track f.top) {
                <button type="button" class="cal-free" [style.top.px]="f.top" [style.height.px]="f.height - 2"
                        (click)="book(c, f)" [title]="('cal.bookAt' | t) + ' ' + time(f.start)">
                  + {{ time(f.start) }}
                </button>
              }
              @for (b of c.blocks; track b.appt.id) {
                <div class="cal-appt st-{{ b.status }}" [class.movable]="b.appt.canMove" [class.dragging]="dragging()?.id === b.appt.id"
                     [style.top.px]="b.top" [style.height.px]="b.height" [attr.draggable]="b.appt.canMove"
                     (dragstart)="dragStart($event, b)" (dragend)="dragEnd()" [title]="tooltip(b)">
                  <div class="fw-semibold text-truncate">{{ time(parse(b.appt.start)) }} {{ b.appt.patientName }}</div>
                  @if (b.height > 34 && b.appt.reason) { <div class="text-truncate text-muted">{{ b.appt.reason }}</div> }
                </div>
              }
              @if (ghost()?.key === c.key) {
                <div class="cal-ghost" [style.top.px]="ghost()!.top" [style.height.px]="ghost()!.height">{{ ghost()!.label }}</div>
              }
              @if (c.isToday && nowTop() !== null) {
                <div class="cal-now" [style.top.px]="nowTop()"></div>
              }
            </div>
          }
        </div>
      </div>
    }
  `,
})
export class AppointmentSchedulerPage implements OnInit {
  private readonly api = inject(AppointmentsService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly mode = signal<Mode>('day');
  readonly date = signal<Date>(startOfDay(new Date()));
  readonly data = signal<AppointmentCalendarDto | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly allDoctors = signal<CalendarDoctorDto[]>([]);
  readonly hidden = signal<Set<number>>(new Set());
  readonly weekDoctorId = signal<number | null>(null);
  readonly dragging = signal<CalendarAppointmentDto | null>(null);
  readonly ghost = signal<{ key: string; top: number; height: number; label: string; minutes: number } | null>(null);
  private grabOffset = 0;

  readonly dateKey = computed(() => localDateKey(this.date()));

  /** Monday of the anchor week, or the day itself. */
  readonly rangeStart = computed(() => (this.mode() === 'week' ? mondayOf(this.date()) : this.date()));
  readonly rangeEnd = computed(() => addDays(this.rangeStart(), this.mode() === 'week' ? 6 : 0));

  readonly rangeLabel = computed(() => {
    const fmt = (d: Date, withYear: boolean) => d.toLocaleDateString(this.locale(), { weekday: this.mode() === 'day' ? 'long' : undefined, day: 'numeric', month: 'long', year: withYear ? 'numeric' : undefined });
    return this.mode() === 'day' ? fmt(this.date(), true) : `${fmt(this.rangeStart(), false)} – ${fmt(this.rangeEnd(), true)}`;
  });

  readonly gridHeight = computed(() => {
    const d = this.data();
    return d ? (d.dayEndMinutes - d.dayStartMinutes) * PX : 0;
  });

  readonly hours = computed(() => {
    const d = this.data();
    if (!d) return [];
    const out: { minutes: number; top: number; label: string }[] = [];
    for (let m = Math.ceil(d.dayStartMinutes / 60) * 60; m <= d.dayEndMinutes; m += 60) {
      if (m === d.dayStartMinutes) continue;
      out.push({ minutes: m, top: (m - d.dayStartMinutes) * PX, label: `${pad(Math.floor(m / 60))}:00` });
    }
    return out;
  });

  readonly nowTop = computed(() => {
    const d = this.data();
    if (!d) return null;
    const now = new Date();
    const m = now.getHours() * 60 + now.getMinutes();
    return m < d.dayStartMinutes || m > d.dayEndMinutes ? null : (m - d.dayStartMinutes) * PX;
  });

  readonly columns = computed<Column[]>(() => {
    const d = this.data();
    if (!d) return [];
    const today = localDateKey(new Date());
    const now = Date.now();
    if (this.mode() === 'day') {
      return d.doctors
        .filter((doc) => !this.hidden().has(doc.id))
        .map((doc) => this.column(d, doc, this.date(), doc.fullName, this.hoursLabel(doc), today, now));
    }
    const doc = d.doctors.find((x) => x.id === this.weekDoctorId()) ?? d.doctors[0];
    if (!doc) return [];
    const days: Column[] = [];
    for (let i = 0; i < 7; i++) {
      const day = addDays(this.rangeStart(), i);
      const hasHours = doc.hours.some((h) => h.date.substring(0, 10) === localDateKey(day));
      const hasAppts = d.appointments.some((a) => a.doctorId === doc.id && a.start.substring(0, 10) === localDateKey(day));
      // Weekend days without hours or appointments are left out to give the working days more room.
      if (!hasHours && !hasAppts && (day.getDay() === 0 || day.getDay() === 6)) continue;
      days.push(this.column(d, doc, day, day.toLocaleDateString(this.locale(), { weekday: 'long' }), day.toLocaleDateString(this.locale(), { day: 'numeric', month: 'short' }), today, now));
    }
    return days;
  });

  ngOnInit(): void {
    const q = this.route.snapshot.queryParamMap;
    if (q.get('date')) {
      const d = parseDateKey(q.get('date')!);
      if (d) this.date.set(d);
    }
    if (q.get('mode') === 'week') this.mode.set('week');
    if (q.get('doctorId')) this.weekDoctorId.set(Number(q.get('doctorId')));
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');
    const ids = this.mode() === 'week' && this.weekDoctorId() ? [this.weekDoctorId()!] : [];
    this.api.getCalendar(localDateKey(this.rangeStart()), localDateKey(this.rangeEnd()), ids).subscribe({
      next: (r) => {
        this.data.set(r);
        if (this.mode() === 'day') this.allDoctors.set(r.doctors);
        else if (this.allDoctors().length === 0) this.loadDoctorList();
        if (this.mode() === 'week' && !this.weekDoctorId() && r.doctors[0]) this.weekDoctorId.set(r.doctors[0].id);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e));
        this.loading.set(false);
      },
    });
  }

  /** The week view asks for one doctor; the list for the picker comes from a day request. */
  private loadDoctorList(): void {
    this.api.getCalendar(localDateKey(this.date()), localDateKey(this.date())).subscribe({ next: (r) => this.allDoctors.set(r.doctors) });
  }

  setMode(m: Mode): void {
    if (m === this.mode()) return;
    this.mode.set(m);
    if (m === 'week' && !this.weekDoctorId()) this.weekDoctorId.set(this.allDoctors().find((d) => !this.hidden().has(d.id))?.id ?? null);
    this.syncUrl();
    this.load();
  }

  shift(dir: number): void {
    this.date.set(addDays(this.date(), dir * (this.mode() === 'week' ? 7 : 1)));
    this.syncUrl();
    this.load();
  }

  goToday(): void {
    this.date.set(startOfDay(new Date()));
    this.syncUrl();
    this.load();
  }

  pickDate(key: string): void {
    const d = parseDateKey(key);
    if (!d) return;
    this.date.set(d);
    this.syncUrl();
    this.load();
  }

  pickWeekDoctor(id: number): void {
    this.weekDoctorId.set(Number(id));
    this.syncUrl();
    this.load();
  }

  toggleDoctor(id: number): void {
    const next = new Set(this.hidden());
    if (next.has(id)) next.delete(id);
    else next.add(id);
    this.hidden.set(next);
  }

  /** A free slot opens the booking form of the appointments page, already filled in. */
  book(c: Column, f: FreeSlot): void {
    this.router.navigate(['/appointments'], {
      queryParams: {
        book: 1,
        doctorId: c.doctor.id,
        departmentId: c.doctor.departmentId ?? undefined,
        start: localInput(f.start),
        end: localInput(f.end),
      },
    });
  }

  // ───────── drag and drop ─────────

  dragStart(ev: DragEvent, b: Block): void {
    if (!b.appt.canMove) {
      ev.preventDefault();
      return;
    }
    this.dragging.set(b.appt);
    const rect = (ev.target as HTMLElement).getBoundingClientRect();
    this.grabOffset = ev.clientY - rect.top;
    ev.dataTransfer?.setData('text/plain', String(b.appt.id));
    if (ev.dataTransfer) ev.dataTransfer.effectAllowed = 'move';
  }

  dragEnd(): void {
    this.dragging.set(null);
    this.ghost.set(null);
  }

  dragOver(ev: DragEvent, c: Column): void {
    const appt = this.dragging();
    const d = this.data();
    if (!appt || !d) return;
    ev.preventDefault();
    if (ev.dataTransfer) ev.dataTransfer.dropEffect = 'move';
    const minutes = this.minutesAt(ev, c, d);
    const length = (parse(appt.end).getTime() - parse(appt.start).getTime()) / 60000;
    const height = Math.max(length, 15) * PX;
    const g = this.ghost();
    if (g && g.key === c.key && g.minutes === minutes) return;
    this.ghost.set({ key: c.key, minutes, top: (minutes - d.dayStartMinutes) * PX, height, label: `${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}` });
  }

  dragLeave(ev: DragEvent, c: Column): void {
    const to = ev.relatedTarget as Node | null;
    if (to && (ev.currentTarget as HTMLElement).contains(to)) return;
    if (this.ghost()?.key === c.key) this.ghost.set(null);
  }

  async drop(ev: DragEvent, c: Column): Promise<void> {
    ev.preventDefault();
    const appt = this.dragging();
    const d = this.data();
    this.dragEnd();
    if (!appt || !d) return;
    const minutes = this.minutesAt(ev, c, d);
    const newStart = new Date(c.date.getFullYear(), c.date.getMonth(), c.date.getDate(), Math.floor(minutes / 60), minutes % 60);
    const oldStart = parse(appt.start);
    const otherDoctor = c.doctor.id !== appt.doctorId;
    if (!otherDoctor && newStart.getTime() === oldStart.getTime()) return;

    const when = `${newStart.toLocaleDateString(this.locale(), { weekday: 'short', day: 'numeric', month: 'short' })} ${this.time(newStart)}`;
    const ok = await this.feedback.confirm({
      title: this.i18n.t('cal.moveTitle'),
      message: this.i18n.t(otherDoctor ? 'cal.moveToDoctor' : 'cal.moveMessage', { patient: appt.patientName, when, doctor: c.doctor.fullName }),
      confirmText: this.i18n.t('cal.move'),
    });
    if (!ok) return;
    this.api.reschedule(appt.id, localInput(newStart), otherDoctor ? c.doctor.id : null).subscribe({
      next: () => {
        this.feedback.success(this.i18n.t('cal.moved'));
        this.load();
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  /** Minute of the day under the pointer (top of the dragged block), snapped to 5 minutes and kept inside the grid. */
  private minutesAt(ev: DragEvent, c: Column, d: AppointmentCalendarDto): number {
    const col = ev.currentTarget as HTMLElement;
    const y = ev.clientY - col.getBoundingClientRect().top - this.grabOffset;
    const raw = d.dayStartMinutes + y / PX;
    const snapped = Math.round(raw / SNAP) * SNAP;
    return Math.min(Math.max(snapped, d.dayStartMinutes), d.dayEndMinutes - SNAP);
  }

  // ───────── helpers ─────────

  parse = parse;

  time(d: Date): string {
    return `${pad(d.getHours())}:${pad(d.getMinutes())}`;
  }

  tooltip(b: Block): string {
    const a = b.appt;
    const parts = [`${this.time(parse(a.start))}–${this.time(parse(a.end))}`, a.patientName];
    if (a.medicalRecordNumber) parts.push(a.medicalRecordNumber);
    parts.push(this.i18n.t('cal.status.' + b.status));
    if (a.reason) parts.push(a.reason);
    if (!a.canMove) parts.push(this.i18n.t('cal.cannotMove'));
    return parts.join(' · ');
  }

  private column(d: AppointmentCalendarDto, doc: CalendarDoctorDto, day: Date, title: string, subtitle: string, today: string, now: number): Column {
    const key = localDateKey(day);
    const top = (m: number) => (m - d.dayStartMinutes) * PX;
    const hours = doc.hours.find((h) => h.date.substring(0, 10) === key);
    const blocks: Block[] = d.appointments
      .filter((a) => a.doctorId === doc.id && a.start.substring(0, 10) === key)
      .map((a) => {
        const s = parse(a.start);
        const e = parse(a.end);
        const sm = minutesOf(s);
        const em = e.getDate() !== s.getDate() ? 24 * 60 : minutesOf(e);
        return { appt: a, top: top(sm), height: Math.max((em - sm) * PX - 2, 18), status: statusName(a.status) };
      });

    const free: FreeSlot[] = [];
    let work: Column['work'] = null;
    if (hours) {
      const ws = parse(hours.start);
      const we = parse(hours.end);
      work = { top: top(minutesOf(ws)), height: (minutesOf(we) - minutesOf(ws)) * PX };
      const step = Math.max(doc.slotMinutes || 30, 5);
      const busy = blocks.filter((b) => b.status !== 'NoShow').map((b) => [parse(b.appt.start).getTime(), parse(b.appt.end).getTime()]);
      for (let s = ws.getTime(); s + step * 60000 <= we.getTime(); s += step * 60000) {
        const e = s + step * 60000;
        if (s < now) continue;
        if (busy.some(([bs, be]) => bs < e && be > s)) continue;
        free.push({ start: new Date(s), end: new Date(e), top: top(minutesOf(new Date(s))), height: step * PX });
      }
    }
    return { key: `${doc.id}-${key}`, date: day, doctor: doc, title, subtitle, isToday: key === today, work, blocks, free };
  }

  /** "08:00–14:00" on the shown day, or "not working". */
  private hoursLabel(doc: CalendarDoctorDto): string {
    const h = doc.hours.find((x) => x.date.substring(0, 10) === this.dateKey());
    return h ? `${this.time(parse(h.start))}–${this.time(parse(h.end))}` : this.i18n.t('cal.notWorking');
  }

  private locale(): string {
    return this.i18n.lang === 'sq' ? 'sq' : 'en-GB';
  }

  private syncUrl(): void {
    this.router.navigate([], {
      relativeTo: this.route,
      replaceUrl: true,
      queryParams: { date: this.dateKey(), mode: this.mode() === 'week' ? 'week' : null, doctorId: this.mode() === 'week' ? this.weekDoctorId() : null },
    });
  }
}

function pad(n: number): string {
  return String(n).padStart(2, '0');
}

function startOfDay(d: Date): Date {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate());
}

function addDays(d: Date, n: number): Date {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
}

function mondayOf(d: Date): Date {
  const dow = (d.getDay() + 6) % 7; // Monday = 0
  return addDays(d, -dow);
}

function minutesOf(d: Date): number {
  return d.getHours() * 60 + d.getMinutes();
}

/** Server times carry no zone and are local: "2026-12-01T09:00:00". */
function parse(s: string): Date {
  const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(s);
  return m ? new Date(+m[1], +m[2] - 1, +m[3], +m[4], +m[5]) : new Date(s);
}

function parseDateKey(k: string): Date | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(k);
  return m ? new Date(+m[1], +m[2] - 1, +m[3]) : null;
}

/** Local "yyyy-MM-ddTHH:mm", the format of datetime-local inputs and of the API. */
function localInput(d: Date): string {
  return `${localDateKey(d)}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function statusName(s: AppointmentStatus): string {
  return typeof s === 'number' ? (STATUS[s] ?? 'Pending') : s;
}
