import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { interval } from 'rxjs';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { EmptyStateComponent, FeedbackService, PageHeaderComponent, StatCardComponent } from '../../shared/ui';
import { QueueTicketAction, QueueTicketStatus } from '../queue/queue.api';
import { QueueService } from '../queue/queue.service';
import { TRIAGE_META } from '../triage/triage.api';
import { MyDayDto, MyDayRowDto, MyDayState } from './visits.api';
import { VisitsService } from './visits.service';

/** The doctor's patients today: who is inside, who waits and how long, who is still to come. Refreshes by itself. */
@Component({
  selector: 'app-my-day-page',
  imports: [CommonModule, RouterLink, TranslatePipe, PageHeaderComponent, StatCardComponent, EmptyStateComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
<hms-page-header [title]="'myDay.title' | t" [subtitle]="subtitle()" />
@if (error()) { <div class="alert alert-danger py-2">{{ error() }}</div> }

@if (data(); as d) {
  <div class="row g-3 mb-3">
    <div class="col-6 col-md-3"><hms-stat-card [label]="'myDay.waiting' | t" [value]="count(State.Waiting)" icon="ri-user-follow-line" /></div>
    <div class="col-6 col-md-3"><hms-stat-card [label]="'myDay.inVisit' | t" [value]="count(State.InVisit)" icon="ri-stethoscope-line" /></div>
    <div class="col-6 col-md-3"><hms-stat-card [label]="'myDay.expected' | t" [value]="count(State.Expected)" icon="ri-calendar-event-line" /></div>
    <div class="col-6 col-md-3"><hms-stat-card [label]="'myDay.done' | t" [value]="count(State.Done)" icon="ri-check-double-line" /></div>
  </div>

  @if (d.unfinishedVisits.length) {
    <div class="alert alert-warning py-2">
      <strong>{{ 'myDay.unfinished' | t }}</strong>
      @for (v of d.unfinishedVisits; track v.id) { <a class="ms-2" [routerLink]="['/visits', v.id]">{{ v.patientName }} ({{ v.visitDate | date: 'dd.MM' }})</a> }
    </div>
  }

  @if (!d.rows.length) {
    <hms-empty-state icon="ri-sun-line" [title]="'myDay.emptyTitle' | t" [text]="'myDay.emptyText' | t" />
  } @else {
    <div class="card"><div class="table-responsive">
      <table class="table align-middle mb-0">
        <thead class="table-light"><tr>
          <th style="width: 90px">{{ 'myDay.time' | t }}</th><th>{{ 'visits.patient' | t }}</th><th>{{ 'myDay.reason' | t }}</th><th>{{ 'visits.status' | t }}</th><th class="text-end">{{ 'common.actions' | t }}</th>
        </tr></thead>
        <tbody>
          @for (r of d.rows; track $index) {
            <tr [class.table-info]="r.state === State.InVisit" [class.opacity-50]="r.state === State.Done || r.state === State.NoShow">
              <td class="fw-semibold">{{ r.scheduledStart ? (r.scheduledStart | date: 'HH:mm') : '–' }}</td>
              <td>
                <a [routerLink]="['/patients', r.patientId, 'card']" class="fw-medium">{{ r.patientName }}</a>
                @if (age(r) !== null) { <span class="text-muted small ms-1">{{ age(r) }} {{ 'summary.years' | t }}</span> }
                @if (r.allergies.length) { <div class="small text-danger"><i class="ri-alarm-warning-line me-1"></i>{{ r.allergies.join(', ') }}</div> }
              </td>
              <td class="small">{{ r.reason || '–' }}</td>
              <td>
                @if (r.triageLevel; as l) { <span class="badge me-1" [style.background]="triage[l].color" [style.color]="triage[l].text">{{ ('triage.level.' + l) | t }}</span> }
                <span class="badge bg-light text-body border">{{ ('myDay.state.' + r.state) | t }}</span>
                @if (r.ticketCode) { <span class="small text-muted ms-1">{{ r.ticketCode }}</span> }
                @if (r.waitMinutes != null) { <div class="small" [class.text-danger]="r.waitMinutes >= 30">{{ 'myDay.waits' | t: { min: r.waitMinutes } }}</div> }
              </td>
              <td class="text-end text-nowrap">
                @if (r.visitId) {
                  <a class="btn btn-sm" [class.btn-primary]="r.state === State.InVisit" [class.btn-light]="r.state !== State.InVisit" [routerLink]="['/visits', r.visitId]">{{ (r.state === State.InVisit ? 'myDay.continue' : 'visits.open') | t }}</a>
                } @else if (r.state !== State.Done) {
                  @if (r.ticketId && r.ticketStatus === Ticket.Waiting) { <button type="button" class="btn btn-sm btn-soft-info me-1" [disabled]="busy()" (click)="call(r)"><i class="ri-notification-4-line me-1"></i>{{ 'myDay.call' | t }}</button> }
                  <button type="button" class="btn btn-sm" [class.btn-primary]="r.state === State.Waiting" [class.btn-soft-primary]="r.state !== State.Waiting" [disabled]="busy()" (click)="start(r)">{{ 'myDay.start' | t }}</button>
                }
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div></div>
  }
}
`,
})
export class MyDayPage implements OnInit {
  private readonly visits = inject(VisitsService);
  private readonly queue = inject(QueueService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly State = MyDayState;
  readonly Ticket = QueueTicketStatus;
  readonly triage = TRIAGE_META;
  readonly data = signal<MyDayDto | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly subtitle = computed(() => {
    const d = this.data();
    return d ? `${d.doctorName} · ${d.date.substring(8, 10)}.${d.date.substring(5, 7)}.${d.date.substring(0, 4)}` : null;
  });

  ngOnInit(): void {
    this.load();
    interval(20_000).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.load());
  }

  load(): void {
    this.visits.myDay().subscribe({
      next: (d) => {
        this.data.set(d);
        this.error.set('');
      },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  count(s: MyDayState): number { return this.data()?.rows.filter((r) => r.state === s).length ?? 0; }

  age(r: MyDayRowDto): number | null {
    if (!r.dateOfBirth) return null;
    const b = new Date(r.dateOfBirth);
    const n = new Date();
    const y = n.getFullYear() - b.getFullYear();
    return n.getMonth() < b.getMonth() || (n.getMonth() === b.getMonth() && n.getDate() < b.getDate()) ? y - 1 : y;
  }

  call(r: MyDayRowDto): void {
    this.busy.set(true);
    // The room is the one set on the waiting-room page of this computer.
    this.queue.act(r.ticketId!, QueueTicketAction.Recall, localStorage.getItem('queue.room') || null).subscribe({
      next: () => {
        this.busy.set(false);
        this.feedback.success(this.i18n.t('myDay.called', { patient: r.patientName }));
        this.load();
      },
      error: (e) => this.failed(e),
    });
  }

  start(r: MyDayRowDto): void {
    this.busy.set(true);
    this.visits.start({ appointmentId: r.appointmentId, queueTicketId: r.ticketId, patientId: r.patientId }).subscribe({
      next: (v) => this.router.navigate(['/visits', v.id]),
      error: (e) => this.failed(e),
    });
  }

  private failed(e: unknown): void {
    this.busy.set(false);
    this.feedback.error(apiErrorMessage(e));
  }
}
