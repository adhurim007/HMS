import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { DrawerComponent, FeedbackService, PageHeaderComponent } from '../../shared/ui';
import {
  Roster, RosterShift, RosterStaff, SHIFT_TIMES, StaffLeave, StaffLeaveKind, StaffLeaveStatus, StaffRosterService, StaffShiftKind,
  addDays, isoDate, mondayOf,
} from './staff-roster.api';

const TIME = /^([01]?\d|2[0-3]):[0-5]\d$/;

interface ShiftForm {
  id: number | null;
  staff: RosterStaff | null;
  date: string;
  kind: StaffShiftKind;
  start: string;
  end: string;
  note: string;
}

/** The staff roster: a week per staff member with shifts, on-call and leaves; leave requests and their approval. */
@Component({
  selector: 'app-staff-roster-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, DecimalPipe, TranslatePipe, DrawerComponent, PageHeaderComponent],
  styles: [`
    .roster td, .roster th { min-width: 7.5rem; vertical-align: top; }
    .roster td.staff, .roster th.staff { min-width: 12rem; position: sticky; left: 0; background: var(--bs-body-bg); z-index: 1; }
    .chip { display: block; width: 100%; text-align: left; font-size: .78rem; border-radius: .35rem; padding: .1rem .35rem; margin-bottom: .2rem; border: 0; }
    .k0 { background: #e0f2fe; } .k1 { background: #fef3c7; } .k2 { background: #e0e7ff; } .k3 { background: #dcfce7; } .k4 { background: #fee2e2; } .k5 { background: #f1f5f9; }
    .leave { font-size: .75rem; border-radius: .35rem; padding: .1rem .35rem; background: repeating-linear-gradient(45deg, #f8fafc, #f8fafc 4px, #e2e8f0 4px, #e2e8f0 8px); }
    .today { background: rgba(14, 124, 123, .06); }
  `],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'roster.title' | t" [subtitle]="'roster.subtitle' | t">
    <button type="button" class="btn btn-outline-secondary btn-sm" (click)="openLeaveForm()"><i class="ri-suitcase-line me-1" aria-hidden="true"></i>{{ 'roster.requestLeave' | t }}</button>
    @if (roster()?.canEdit) {
      <button type="button" class="btn btn-outline-secondary btn-sm" [disabled]="busy()" (click)="copyWeek()"><i class="ri-file-copy-line me-1" aria-hidden="true"></i>{{ 'roster.copyWeek' | t }}</button>
    }
  </hms-page-header>

  <ul class="nav nav-tabs mb-3">
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="tab() === 'week'" (click)="tab.set('week')">{{ 'roster.week' | t }}</button></li>
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="tab() === 'leaves'" (click)="showLeaves()">
      {{ 'roster.leaves' | t }} @if (pendingLeaves()) { <span class="badge bg-warning text-dark ms-1">{{ pendingLeaves() }}</span> }</button></li>
  </ul>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  @if (tab() === 'week') {
    <div class="d-flex flex-wrap align-items-center gap-2 mb-2">
      <button type="button" class="btn btn-sm btn-light" (click)="move(-7)" [attr.aria-label]="'roster.previousWeek' | t">‹</button>
      <input type="date" class="form-control form-control-sm w-auto" [ngModel]="from()" (ngModelChange)="goTo($event)" [attr.aria-label]="'roster.week' | t" />
      <button type="button" class="btn btn-sm btn-light" (click)="move(7)" [attr.aria-label]="'roster.nextWeek' | t">›</button>
      <button type="button" class="btn btn-sm btn-link" (click)="goTo(today)">{{ 'roster.thisWeek' | t }}</button>
      <select class="form-select form-select-sm w-auto ms-auto" [ngModel]="staffType()" (ngModelChange)="staffType.set($event); load()" [attr.aria-label]="'roster.staffType' | t">
        <option [ngValue]="null">{{ 'roster.allStaff' | t }}</option>
        @for (t of staffTypes; track t.value) { <option [ngValue]="t.value">{{ t.key | t }}</option> }
      </select>
    </div>

    @if (roster(); as r) {
      <div class="table-responsive border rounded">
        <table class="table table-sm table-bordered roster mb-0">
          <thead class="table-light">
            <tr>
              <th scope="col" class="staff">{{ 'roster.staff' | t }}</th>
              @for (d of r.days; track d.date) {
                <th scope="col" [class.today]="d.date === today">
                  {{ d.date | date: 'EEE dd.MM' }}
                  <div class="small fw-normal text-muted">{{ d.onShift }} {{ 'roster.onShift' | t }}@if (d.onLeave) { · {{ d.onLeave }} {{ 'roster.onLeave' | t }} }</div>
                  @if (d.onCall.length) { <div class="small fw-normal text-danger"><i class="ri-alarm-warning-line" aria-hidden="true"></i> {{ d.onCall.join(', ') }}</div> }
                </th>
              }
            </tr>
          </thead>
          <tbody>
            @for (s of r.staff; track s.id) {
              <tr>
                <td class="staff">
                  <div class="fw-semibold">{{ s.fullName }}</div>
                  <div class="small text-muted">{{ typeKey(s.staffType) | t }}@if (s.departmentName) { · {{ s.departmentName }} } · {{ s.hours | number: '1.0-1' }} h</div>
                </td>
                @for (d of r.days; track d.date) {
                  <td [class.today]="d.date === today">
                    @for (l of leavesOn(s, d.date); track l.id) {
                      <div class="leave mb-1" [class.opacity-50]="l.status === leaveStatuses.Requested">{{ leaveKey(l.kind) | t }}@if (l.status === leaveStatuses.Requested) { ? }</div>
                    }
                    @for (sh of shiftsOn(s, d.date); track sh.id) {
                      <button type="button" class="chip" [class]="'chip k' + sh.kind" [disabled]="!r.canEdit" (click)="editShift(s, sh)"
                              [title]="sh.note ?? ''">{{ sh.start }}–{{ sh.end }} · {{ kindKey(sh.kind) | t }}</button>
                    }
                    @if (r.canEdit) {
                      <button type="button" class="btn btn-sm btn-link p-0 small" (click)="newShift(s, d.date)" [attr.aria-label]="('roster.addShift' | t) + ' ' + s.fullName + ' ' + d.date">
                        <i class="ri-add-line" aria-hidden="true"></i></button>
                    }
                  </td>
                }
              </tr>
            } @empty {
              <tr><td [attr.colspan]="r.days.length + 1" class="text-center text-muted py-4">{{ 'roster.noStaff' | t }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    }
  } @else {
    <div class="d-flex gap-2 mb-2">
      <select class="form-select form-select-sm w-auto" [ngModel]="leaveFilter()" (ngModelChange)="leaveFilter.set($event); loadLeaves()" [attr.aria-label]="'roster.status' | t">
        <option [ngValue]="null">{{ 'common.all' | t }}</option>
        <option [ngValue]="leaveStatuses.Requested">{{ 'roster.leaveStatus.requested' | t }}</option>
        <option [ngValue]="leaveStatuses.Approved">{{ 'roster.leaveStatus.approved' | t }}</option>
      </select>
    </div>
    <div class="card">
      <ul class="list-group list-group-flush">
        @for (l of leaves(); track l.id) {
          <li class="list-group-item">
            <div class="d-flex flex-wrap align-items-center gap-2">
              <strong>{{ l.staffName }}</strong>
              <span>{{ leaveKey(l.kind) | t }} · {{ l.fromDate | date: 'dd.MM.yyyy' }} – {{ l.toDate | date: 'dd.MM.yyyy' }} ({{ l.days }} {{ 'roster.days' | t }})</span>
              <span class="badge" [class]="leaveBadge(l.status)">{{ leaveStatusKey(l.status) | t }}</span>
              <span class="ms-auto small text-muted">{{ l.requestedByName }} · {{ l.requestedAt | date: 'dd.MM.yyyy' }}</span>
            </div>
            @if (l.reason) { <div class="small text-muted">{{ l.reason }}</div> }
            @if (l.decisionNote) { <div class="small fst-italic text-muted">{{ l.decidedByName }}: {{ l.decisionNote }}</div> }
            <div class="d-flex flex-wrap gap-2 justify-content-end mt-1">
              @if (l.status === leaveStatuses.Requested && roster()?.canEdit) {
                <input class="form-control form-control-sm w-auto" maxlength="500" [placeholder]="'roster.decisionNote' | t" [attr.aria-label]="'roster.decisionNote' | t"
                       [ngModel]="notes[l.id]" (ngModelChange)="notes[l.id] = $event" />
                <div class="form-check form-check-inline small mb-0 align-self-center">
                  <input class="form-check-input" type="checkbox" [id]="'rm' + l.id" [ngModel]="removeShifts[l.id]" (ngModelChange)="removeShifts[l.id] = $event" />
                  <label class="form-check-label" [for]="'rm' + l.id">{{ 'roster.removeShifts' | t }}</label>
                </div>
                <button type="button" class="btn btn-sm btn-success" [disabled]="busy()" (click)="decide(l, true)">{{ 'roster.approve' | t }}</button>
                <button type="button" class="btn btn-sm btn-outline-danger" [disabled]="busy()" (click)="decide(l, false)">{{ 'roster.reject' | t }}</button>
              }
              @if ((l.status === leaveStatuses.Requested || l.status === leaveStatuses.Approved) && l.toDate >= today) {
                <button type="button" class="btn btn-sm btn-link text-danger" [disabled]="busy()" (click)="cancelLeave(l)">{{ 'roster.cancelLeave' | t }}</button>
              }
            </div>
          </li>
        } @empty { <li class="list-group-item text-muted small">{{ 'roster.noLeaves' | t }}</li> }
      </ul>
    </div>
  }
</div>

<hms-drawer [open]="shiftOpen()" [title]="(shift.id ? 'roster.editShift' : 'roster.addShift') | t" [subtitle]="shift.staff?.fullName ?? null" (closed)="shiftOpen.set(false)">
  <div class="mb-2">
    <label class="form-label" for="sh-date">{{ 'roster.date' | t }}</label>
    <input id="sh-date" type="date" class="form-control" [(ngModel)]="shift.date" />
  </div>
  <div class="mb-2">
    <label class="form-label" for="sh-kind">{{ 'roster.kind' | t }}</label>
    <select id="sh-kind" class="form-select" [ngModel]="shift.kind" (ngModelChange)="setKind($event)">
      @for (k of kinds; track k) { <option [ngValue]="k">{{ kindKey(k) | t }}</option> }
    </select>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-6">
      <label class="form-label" for="sh-start">{{ 'roster.start' | t }}</label>
      <input id="sh-start" type="time" class="form-control" [(ngModel)]="shift.start" />
    </div>
    <div class="col-6">
      <label class="form-label" for="sh-end">{{ 'roster.end' | t }}</label>
      <input id="sh-end" type="time" class="form-control" [(ngModel)]="shift.end" />
    </div>
    <div class="col-12 form-text">{{ 'roster.nextDayHint' | t }}</div>
  </div>
  <div class="mb-2">
    <label class="form-label" for="sh-note">{{ 'roster.note' | t }}</label>
    <input id="sh-note" class="form-control" maxlength="300" [(ngModel)]="shift.note" />
  </div>
  @if (formError()) { <div class="alert alert-danger py-2 small" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex gap-2">
    @if (shift.id) { <button type="button" class="btn btn-outline-danger me-auto" [disabled]="busy()" (click)="deleteShift()">{{ 'common.delete' | t }}</button> }
    <button type="button" class="btn btn-light ms-auto" (click)="shiftOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="saveShift()">{{ 'common.save' | t }}</button>
  </div>
</hms-drawer>

<hms-drawer [open]="leaveOpen()" [title]="'roster.requestLeave' | t" (closed)="leaveOpen.set(false)">
  @if (roster()?.canEdit) {
    <div class="mb-2">
      <label class="form-label" for="lv-staff">{{ 'roster.staff' | t }}</label>
      <select id="lv-staff" class="form-select" [(ngModel)]="leave.staffMemberId">
        <option [ngValue]="null">{{ 'roster.myself' | t }}</option>
        @for (s of roster()?.staff ?? []; track s.id) { <option [ngValue]="s.id">{{ s.fullName }}</option> }
      </select>
      <div class="form-text">{{ 'roster.managerLeaveHint' | t }}</div>
    </div>
  }
  <div class="mb-2">
    <label class="form-label" for="lv-kind">{{ 'roster.kind' | t }}</label>
    <select id="lv-kind" class="form-select" [(ngModel)]="leave.kind">
      @for (k of leaveKinds; track k) { <option [ngValue]="k">{{ leaveKey(k) | t }}</option> }
    </select>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-6"><label class="form-label" for="lv-from">{{ 'finance.from' | t }}</label><input id="lv-from" type="date" class="form-control" [(ngModel)]="leave.fromDate" /></div>
    <div class="col-6"><label class="form-label" for="lv-to">{{ 'finance.to' | t }}</label><input id="lv-to" type="date" class="form-control" [min]="leave.fromDate" [(ngModel)]="leave.toDate" /></div>
  </div>
  <div class="mb-2">
    <label class="form-label" for="lv-reason">{{ 'roster.reason' | t }}</label>
    <textarea id="lv-reason" class="form-control" rows="2" maxlength="500" [(ngModel)]="leave.reason"></textarea>
  </div>
  @if (formError()) { <div class="alert alert-danger py-2 small" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="leaveOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="submitLeave()">{{ 'roster.send' | t }}</button>
  </div>
</hms-drawer>
`,
})
export class StaffRosterPage implements OnInit {
  private readonly api = inject(StaffRosterService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);

  readonly today = isoDate(new Date());
  readonly kinds = [StaffShiftKind.Morning, StaffShiftKind.Evening, StaffShiftKind.Night, StaffShiftKind.Day, StaffShiftKind.OnCall, StaffShiftKind.Custom];
  readonly leaveKinds = [StaffLeaveKind.Annual, StaffLeaveKind.Sick, StaffLeaveKind.Unpaid, StaffLeaveKind.Training, StaffLeaveKind.Other];
  readonly leaveStatuses = StaffLeaveStatus;
  readonly staffTypes = [
    { value: 1, key: 'roster.types.doctor' }, { value: 2, key: 'roster.types.nurse' }, { value: 3, key: 'roster.types.reception' },
    { value: 4, key: 'roster.types.pharmacist' }, { value: 5, key: 'roster.types.finance' }, { value: 6, key: 'roster.types.manager' },
    { value: 99, key: 'roster.types.other' },
  ];

  readonly tab = signal<'week' | 'leaves'>('week');
  readonly from = signal(mondayOf(this.today));
  readonly staffType = signal<number | null>(null);
  readonly roster = signal<Roster | null>(null);
  readonly leaves = signal<StaffLeave[]>([]);
  readonly leaveFilter = signal<StaffLeaveStatus | null>(StaffLeaveStatus.Requested);
  readonly pendingLeaves = computed(() => this.leaves().filter((l) => l.status === StaffLeaveStatus.Requested).length);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly formError = signal('');
  notes: Record<number, string> = {};
  removeShifts: Record<number, boolean> = {};

  readonly shiftOpen = signal(false);
  shift: ShiftForm = { id: null, staff: null, date: this.today, kind: StaffShiftKind.Morning, start: '07:00', end: '15:00', note: '' };

  readonly leaveOpen = signal(false);
  leave = { staffMemberId: null as number | null, kind: StaffLeaveKind.Annual, fromDate: this.today, toDate: this.today, reason: '' };

  ngOnInit(): void {
    this.load();
    this.loadLeaves();
  }

  private fail(e: unknown): string {
    return apiErrorMessage(e, this.i18n.t('common.error'));
  }

  load(): void {
    this.error.set('');
    this.api.roster(this.from(), 7, null, this.staffType()).subscribe({ next: (r) => this.roster.set(r), error: (e) => this.error.set(this.fail(e)) });
  }

  loadLeaves(): void {
    this.api.leaves(this.leaveFilter()).subscribe({ next: (l) => this.leaves.set(l), error: (e) => this.error.set(this.fail(e)) });
  }

  showLeaves(): void {
    this.tab.set('leaves');
    this.loadLeaves();
  }

  move(days: number): void {
    this.from.set(addDays(this.from(), days));
    this.load();
  }

  goTo(date: string): void {
    if (!date) return;
    this.from.set(mondayOf(date));
    this.load();
  }

  shiftsOn(s: RosterStaff, date: string): RosterShift[] {
    return s.shifts.filter((x) => x.date === date);
  }

  leavesOn(s: RosterStaff, date: string) {
    return s.leaves.filter((l) => l.fromDate <= date && l.toDate >= date);
  }

  kindKey(k: StaffShiftKind): string {
    return ['roster.kinds.morning', 'roster.kinds.evening', 'roster.kinds.night', 'roster.kinds.day', 'roster.kinds.onCall', 'roster.kinds.custom'][k];
  }

  leaveKey(k: StaffLeaveKind): string {
    return ['roster.leaveKinds.annual', 'roster.leaveKinds.sick', 'roster.leaveKinds.unpaid', 'roster.leaveKinds.training', 'roster.leaveKinds.other'][k];
  }

  leaveStatusKey(s: StaffLeaveStatus): string {
    return ['roster.leaveStatus.requested', 'roster.leaveStatus.approved', 'roster.leaveStatus.rejected', 'roster.leaveStatus.cancelled'][s];
  }

  leaveBadge(s: StaffLeaveStatus): string {
    return ['bg-warning-subtle text-warning', 'bg-success-subtle text-success', 'bg-danger-subtle text-danger', 'bg-secondary-subtle text-secondary'][s];
  }

  typeKey(t: number): string {
    return this.staffTypes.find((x) => x.value === t)?.key ?? 'roster.types.other';
  }

  // ── shifts
  newShift(s: RosterStaff, date: string): void {
    const [start, end] = SHIFT_TIMES[StaffShiftKind.Morning];
    this.shift = { id: null, staff: s, date, kind: StaffShiftKind.Morning, start, end, note: '' };
    this.formError.set('');
    this.shiftOpen.set(true);
  }

  editShift(s: RosterStaff, sh: RosterShift): void {
    this.shift = { id: sh.id, staff: s, date: sh.date, kind: sh.kind, start: sh.start, end: sh.end, note: sh.note ?? '' };
    this.formError.set('');
    this.shiftOpen.set(true);
  }

  setKind(k: StaffShiftKind): void {
    this.shift.kind = k;
    [this.shift.start, this.shift.end] = SHIFT_TIMES[k];
  }

  saveShift(): void {
    const f = this.shift;
    if (!f.staff || !f.date) return;
    if (!TIME.test(f.start) || !TIME.test(f.end)) return this.formError.set(this.i18n.t('roster.errors.time'));
    if (f.start === f.end && f.kind !== StaffShiftKind.OnCall) return this.formError.set(this.i18n.t('roster.errors.sameTime'));
    this.busy.set(true);
    this.api.saveShift({ id: f.id, staffMemberId: f.staff.id, date: f.date, start: f.start, end: f.end, kind: f.kind, note: f.note.trim() || null }).subscribe({
      next: () => {
        this.busy.set(false);
        this.shiftOpen.set(false);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.formError.set(this.fail(e));
      },
    });
  }

  deleteShift(): void {
    if (!this.shift.id) return;
    this.busy.set(true);
    this.api.deleteShift(this.shift.id).subscribe({
      next: () => {
        this.busy.set(false);
        this.shiftOpen.set(false);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.formError.set(this.fail(e));
      },
    });
  }

  async copyWeek(): Promise<void> {
    const target = addDays(this.from(), 7);
    const ok = await this.feedback.confirm({
      title: this.i18n.t('roster.copyTitle'),
      message: this.i18n.t('roster.copyMessage').replace('{0}', target),
      confirmText: this.i18n.t('roster.copyWeek'),
    });
    if (!ok) return;
    this.busy.set(true);
    this.api.copyWeek(this.from(), target).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.feedback.success(this.i18n.t('roster.copied').replace('{0}', String(r.copied)).replace('{1}', String(r.skipped)));
        this.move(7);
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(this.fail(e));
      },
    });
  }

  // ── leaves
  openLeaveForm(): void {
    this.leave = { staffMemberId: null, kind: StaffLeaveKind.Annual, fromDate: this.today, toDate: this.today, reason: '' };
    this.formError.set('');
    this.leaveOpen.set(true);
  }

  submitLeave(): void {
    const l = this.leave;
    if (!l.fromDate || !l.toDate) return this.formError.set(this.i18n.t('roster.errors.dates'));
    if (l.toDate < l.fromDate) return this.formError.set(this.i18n.t('finance.errors.range'));
    this.busy.set(true);
    this.api.requestLeave({ staffMemberId: l.staffMemberId, kind: l.kind, fromDate: l.fromDate, toDate: l.toDate, reason: l.reason.trim() || null }).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.leaveOpen.set(false);
        this.feedback.success(this.i18n.t(r.status === StaffLeaveStatus.Approved ? 'roster.leaveApproved' : 'roster.leaveSent'));
        this.load();
        this.loadLeaves();
      },
      error: (e) => {
        this.busy.set(false);
        this.formError.set(this.fail(e));
      },
    });
  }

  decide(l: StaffLeave, approve: boolean): void {
    const note = (this.notes[l.id] ?? '').trim();
    if (!approve && !note) return this.feedback.warning(this.i18n.t('roster.errors.rejectNote'));
    this.busy.set(true);
    this.api.decideLeave(l.id, approve, note || null, !!this.removeShifts[l.id]).subscribe({
      next: () => {
        this.busy.set(false);
        this.loadLeaves();
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(this.fail(e));
      },
    });
  }

  async cancelLeave(l: StaffLeave): Promise<void> {
    const ok = await this.feedback.confirm({ title: this.i18n.t('roster.cancelLeaveTitle'), confirmText: this.i18n.t('roster.cancelLeave'), danger: true });
    if (!ok) return;
    this.api.cancelLeave(l.id).subscribe({
      next: () => {
        this.loadLeaves();
        this.load();
      },
      error: (e) => this.feedback.error(this.fail(e)),
    });
  }
}
