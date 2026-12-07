import { FIELD_ERRORS } from '../../shared/forms/field-errors';
import { PageHeaderComponent, StatCardComponent } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subject, debounceTime, distinctUntilChanged, interval, switchMap, of, catchError, map } from 'rxjs';
import { QueueService } from './queue.service';
import {
  PRIORITY_META,
  QueueBoardDto,
  QueuePriority,
  QueueTicketAction,
  QueueTicketDto,
  QueueTicketStatus,
  STATUS_META,
} from './queue.api';
import { PatientsService } from '../patients/patients.service';
import { PatientDto } from '../patients/patients.api';
import { DepartmentsService } from '../admin/departments/departments.service';
import { DepartmentDto } from '../admin/departments/departments.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TriageDrawerComponent, TriageTarget } from '../triage/triage-drawer.component';
import { TRIAGE_META } from '../triage/triage.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { AuthService } from '../../core/services/auth.service';

const ROOM_KEY = 'queue.room';
const DEPT_KEY = 'queue.department';

/**
 * Waiting-room queue for reception and clinicians:
 * check a patient in (ticket number), call the next patient to a room, start/complete service,
 * mark no-shows, and follow the live board (auto-refresh every 10 s).
 */
@Component({
    selector: 'app-queue-page',
    imports: [CommonModule, ReactiveFormsModule, FIELD_ERRORS, FormsModule, RouterLink, TriageDrawerComponent, TranslatePipe, PageHeaderComponent, StatCardComponent],
    templateUrl: './queue.page.html',
    styleUrl: './queue.page.scss',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class QueuePage implements OnInit {
  private readonly queue = inject(QueueService);
  private readonly patientsService = inject(PatientsService);
  private readonly departmentsService = inject(DepartmentsService);
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  readonly Status = QueueTicketStatus;
  readonly Action = QueueTicketAction;
  readonly statusMeta = STATUS_META;
  readonly priorityMeta = PRIORITY_META;
  readonly triageMeta = TRIAGE_META;
  readonly canTriage = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Nurse', 'Doctor'].some((r) => inject(AuthService).hasRole(r));
  readonly triageTarget = signal<TriageTarget | null>(null);
  readonly priorities = [QueuePriority.Normal, QueuePriority.Elderly, QueuePriority.Urgent];

  readonly board = signal<QueueBoardDto | null>(null);
  readonly departments = signal<DepartmentDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly lastIssued = signal<QueueTicketDto | null>(null);
  readonly lastCalled = signal<QueueTicketDto | null>(null);
  readonly busy = signal(false);
  readonly showFinished = signal(false);

  // Call-next settings (remembered per workstation)
  room = localStorage.getItem(ROOM_KEY) ?? '';
  departmentFilter: number | null = Number(localStorage.getItem(DEPT_KEY)) || null;

  // Patient picker
  readonly patientSearch = signal('');
  readonly patientResults = signal<PatientDto[]>([]);
  readonly selectedPatient = signal<PatientDto | null>(null);
  private readonly patientTerms$ = new Subject<string>();

  readonly checkInForm = this.fb.group({
    departmentId: [null as number | null],
    priority: [QueuePriority.Normal, Validators.required],
    notes: [''],
  });

  readonly activeTickets = computed(() =>
    (this.board()?.tickets ?? []).filter(
      (t) => t.status === QueueTicketStatus.Waiting || t.status === QueueTicketStatus.Called || t.status === QueueTicketStatus.InService,
    ),
  );
  readonly finishedTickets = computed(() =>
    (this.board()?.tickets ?? []).filter(
      (t) => t.status === QueueTicketStatus.Completed || t.status === QueueTicketStatus.NoShow || t.status === QueueTicketStatus.Cancelled,
    ),
  );

  ngOnInit(): void {
    this.departmentsService
      .getDepartments({ pageNumber: 1, pageSize: 200 })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((r) => this.departments.set((r as any).items ?? (r as any).Items ?? []));

    this.patientTerms$
      .pipe(
        map((t) => t.trim()),
        debounceTime(250),
        distinctUntilChanged(),
        switchMap((t) =>
          t.length < 2
            ? of([] as PatientDto[])
            : this.patientsService.getPatients({ pageNumber: 1, pageSize: 8, search: t }).pipe(
                map((r) => (r as any).items ?? (r as any).Items ?? []),
                catchError(() => of([] as PatientDto[])),
              ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((list) => this.patientResults.set(list));

    this.refresh();
    interval(10_000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.refresh(true));
  }

  refresh(silent = false): void {
    this.queue
      .board(this.departmentFilter)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (b) => this.board.set(b),
        error: (err) => {
          if (!silent) this.error.set(apiErrorMessage(err));
        },
      });
  }

  onPatientSearch(value: string): void {
    this.patientSearch.set(value);
    this.selectedPatient.set(null);
    this.patientTerms$.next(value);
  }

  pickPatient(p: PatientDto): void {
    this.selectedPatient.set(p);
    this.patientSearch.set(`${p.fullName} (MRN ${p.medicalRecordNumber})`);
    this.patientResults.set([]);
  }

  checkIn(): void {
    const patient = this.selectedPatient();
    if (!patient) {
      this.error.set(tr('ui.selectAPatientFirst'));
      return;
    }
    const v = this.checkInForm.getRawValue();
    this.run(
      this.queue.checkIn({
        patientId: patient.id,
        departmentId: v.departmentId,
        priority: v.priority ?? QueuePriority.Normal,
        notes: v.notes || null,
      }),
      (ticket) => {
        this.lastIssued.set(ticket);
        this.selectedPatient.set(null);
        this.patientSearch.set('');
        this.checkInForm.reset({ departmentId: v.departmentId, priority: QueuePriority.Normal, notes: '' });
      },
    );
  }

  saveCallSettings(): void {
    localStorage.setItem(ROOM_KEY, this.room ?? '');
    if (this.departmentFilter) localStorage.setItem(DEPT_KEY, String(this.departmentFilter));
    else localStorage.removeItem(DEPT_KEY);
    this.refresh();
  }

  callNext(): void {
    this.saveCallSettings();
    this.run(this.queue.callNext(this.departmentFilter, null, this.room || null), (t) => {
      this.lastCalled.set(t);
      if (!t) this.error.set(tr('ui.nobodyIsWaiting'));
    });
  }

  act(t: QueueTicketDto, action: QueueTicketAction): void {
    this.run(this.queue.act(t.id, action, this.room || null), (updated) => {
      if (action === QueueTicketAction.Recall) this.lastCalled.set(updated);
    });
  }

  openTriage(t: QueueTicketDto): void {
    this.triageTarget.set({ ticketId: t.id, patientId: t.patientId, patientName: t.patientName, code: t.code });
  }

  triaged(): void {
    this.triageTarget.set(null);
    this.refresh(true);
  }

  printTicket(t: QueueTicketDto): void {
    const w = window.open('', '_blank', 'width=320,height=420');
    if (!w) return;
    const esc = (s: string) => s.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!);
    w.document.write(`<!doctype html><html><head><title>${esc(t.code)}</title>
      <style>body{font-family:Arial,sans-serif;text-align:center;padding:16px}
      .code{font-size:64px;font-weight:bold;margin:12px 0}.muted{color:#666;font-size:13px}</style></head>
      <body><div class="muted">Your number</div><div class="code">${esc(t.code)}</div>
      <div>${esc(t.departmentName ?? '')}</div>
      <div class="muted">${new Date(t.checkedInAt).toLocaleString()}</div>
      <p class="muted">Please wait until your number is shown on the screen.</p>
      <script>window.onload=()=>{window.print();setTimeout(()=>window.close(),300)}<\/script></body></html>`);
    w.document.close();
  }

  openDisplay(): void {
    const dept = this.departmentFilter ? `?departmentId=${this.departmentFilter}` : '';
    window.open(`/queue-display${dept}`, 'queue-display');
  }

  private run<T>(obs: import('rxjs').Observable<T>, done: (v: T) => void): void {
    this.busy.set(true);
    this.error.set(null);
    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (v) => {
        this.busy.set(false);
        done(v);
        this.refresh(true);
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }
}
