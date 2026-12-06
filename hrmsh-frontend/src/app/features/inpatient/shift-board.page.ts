import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { InpatientService } from './inpatient.api';
import {
  NursingHandoverDto,
  NursingService,
  NursingTaskCategory,
  NursingTaskDto,
  NursingTaskStatus,
  SbarInput,
  ShiftBoardDto,
  ShiftKind,
  ShiftPatientDto,
} from './nursing.api';

interface TaskDraft {
  title: string;
  category: NursingTaskCategory;
  dueAt: string;
  repeat: number | null;
}

/** The ward's shift at a glance: doses, tasks and vitals per patient, and the SBAR handover between shifts. */
@Component({
  selector: 'app-shift-board-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DatePipe, TranslatePipe],
  template: `
<div class="container-fluid py-3">
  <div class="d-flex flex-wrap justify-content-between align-items-end gap-2 mb-3">
    <div>
      <h4 class="mb-0">{{ 'nursing.title' | t }}</h4>
      @if (board(); as b) {
        <div class="text-muted small">
          {{ ('nursing.shift.' + b.shift) | t }} · {{ b.startsAt | date: 'dd.MM HH:mm' }} – {{ b.endsAt | date: 'dd.MM HH:mm' }}
          @if (b.isCurrent) { <span class="badge bg-success-subtle text-success ms-1">{{ 'nursing.now' | t }}</span> }
        </div>
      }
    </div>
    <div class="d-flex flex-wrap gap-2 align-items-end">
      <div>
        <label class="form-label small mb-0" for="sb-ward">{{ 'nursing.ward' | t }}</label>
        <select id="sb-ward" class="form-select form-select-sm" [ngModel]="wardId()" (ngModelChange)="wardId.set($event); load()">
          <option [ngValue]="null">{{ 'nursing.allWards' | t }}</option>
          @for (w of wards(); track w.id) { <option [ngValue]="w.id">{{ w.name }}</option> }
        </select>
      </div>
      <div>
        <label class="form-label small mb-0" for="sb-date">{{ 'nursing.date' | t }}</label>
        <input id="sb-date" type="date" class="form-control form-control-sm" [ngModel]="date()" (ngModelChange)="date.set($event || null); load()" />
      </div>
      <div>
        <label class="form-label small mb-0" for="sb-shift">{{ 'nursing.shiftLabel' | t }}</label>
        <select id="sb-shift" class="form-select form-select-sm" [ngModel]="shift()" (ngModelChange)="shift.set($event); load()">
          <option [ngValue]="null">{{ 'nursing.current' | t }}</option>
          @for (s of shifts; track s) { <option [ngValue]="s">{{ ('nursing.shift.' + s) | t }}</option> }
        </select>
      </div>
      <button type="button" class="btn btn-sm btn-outline-secondary" (click)="date.set(null); shift.set(null); load()">{{ 'nursing.now' | t }}</button>
    </div>
  </div>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  @if (board(); as b) {
    <div class="d-flex flex-wrap gap-2 mb-3" aria-live="polite">
      <span class="badge bg-light text-dark border">{{ 'nursing.patients' | t }}: {{ b.patients.length }}</span>
      <span class="badge" [class.bg-danger]="summary().medsOverdue" [class.bg-light]="!summary().medsOverdue" [class.text-dark]="!summary().medsOverdue">{{ 'nursing.medsOverdue' | t }}: {{ summary().medsOverdue }}</span>
      <span class="badge" [class.bg-danger]="summary().tasksOverdue" [class.bg-light]="!summary().tasksOverdue" [class.text-dark]="!summary().tasksOverdue">{{ 'nursing.tasksOverdue' | t }}: {{ summary().tasksOverdue }}</span>
      <span class="badge" [class.bg-warning]="summary().toConfirm" [class.bg-light]="!summary().toConfirm" [class.text-dark]="true">{{ 'nursing.handoversToConfirm' | t }}: {{ summary().toConfirm }}</span>
    </div>

    @if (!b.patients.length) { <p class="text-muted">{{ 'nursing.empty' | t }}</p> }

    <div class="row g-3">
      @for (p of b.patients; track p.admissionId) {
        <div class="col-xl-6">
          <div class="card h-100" [class.border-danger]="p.news2Risk === 3">
            <div class="card-header d-flex justify-content-between align-items-start gap-2">
              <div>
                <div class="fw-semibold">
                  <span class="badge bg-secondary me-1">{{ p.wardName }} · {{ p.bedCode }}</span>
                  <a [routerLink]="['/inpatient/admissions', p.admissionId]">{{ p.patientName }}</a>
                  @if (p.age !== null) { <span class="text-muted small">, {{ p.age }} {{ 'nursing.years' | t }}</span> }
                </div>
                <div class="small text-muted">{{ 'nursing.day' | t }} {{ p.dayOfStay }}{{ p.diagnosis ? ' · ' + p.diagnosis : '' }}</div>
              </div>
              <div class="text-end">
                @if (p.news2Score !== null) {
                  <span class="badge" [class]="newsClass(p.news2Risk)" [title]="(p.vitalsAt | date: 'dd.MM HH:mm') ?? ''">NEWS2 {{ p.news2Score }}</span>
                } @else { <span class="badge bg-light text-muted border">{{ 'nursing.noVitals' | t }}</span> }
                @if (p.activeAllergies) { <span class="badge bg-danger-subtle text-danger ms-1"><i class="ri-alert-line" aria-hidden="true"></i> {{ 'nursing.allergies' | t }}: {{ p.activeAllergies }}</span> }
              </div>
            </div>
            <div class="card-body">
              <div class="small mb-2">
                <i class="ri-capsule-line me-1" aria-hidden="true"></i>{{ 'nursing.doses' | t }}: {{ p.medsGiven }}/{{ p.medsScheduled }}
                @if (p.medsDue) { <span class="badge bg-warning text-dark ms-1">{{ 'nursing.due' | t }} {{ p.medsDue }}</span> }
                @if (p.medsOverdue) { <span class="badge bg-danger ms-1">{{ 'nursing.late' | t }} {{ p.medsOverdue }}</span> }
                @if (p.medsNotGiven) { <span class="badge bg-secondary ms-1">{{ 'nursing.notGiven' | t }} {{ p.medsNotGiven }}</span> }
                <a class="ms-2" [routerLink]="['/inpatient/admissions', p.admissionId]">{{ 'nursing.openMar' | t }}</a>
              </div>

              @if (p.incomingHandover; as h) {
                <div class="border rounded p-2 mb-2 small" [class.border-warning]="!h.acknowledgedAt">
                  <div class="d-flex justify-content-between">
                    <strong>{{ 'nursing.incomingHandover' | t }}</strong>
                    <span class="text-muted">{{ h.authorName }} · {{ h.writtenAt | date: 'dd.MM HH:mm' }}</span>
                  </div>
                  <div><strong>S:</strong> {{ h.situation }}</div>
                  @if (h.recommendation) { <div class="text-pre"><strong>R:</strong> {{ h.recommendation }}</div> }
                  @if (expanded() === 'in-' + h.id) {
                    @if (h.background) { <div class="text-pre"><strong>B:</strong> {{ h.background }}</div> }
                    @if (h.assessment) { <div class="text-pre"><strong>A:</strong> {{ h.assessment }}</div> }
                  }
                  <div class="d-flex justify-content-between align-items-center mt-1">
                    <button type="button" class="btn btn-link btn-sm p-0" (click)="toggle('in-' + h.id)">{{ (expanded() === 'in-' + h.id ? 'nursing.less' : 'nursing.more') | t }}</button>
                    @if (h.acknowledgedAt) {
                      <span class="text-success"><i class="ri-check-double-line" aria-hidden="true"></i> {{ h.acknowledgedByName }}</span>
                    } @else if (!h.mine) {
                      <button type="button" class="btn btn-sm btn-warning" (click)="acknowledge(h)">{{ 'nursing.confirmRead' | t }}</button>
                    }
                  </div>
                </div>
              }

              <ul class="list-unstyled mb-2">
                @for (t of p.tasks; track t.id) {
                  <li class="d-flex justify-content-between align-items-center border-bottom py-1 gap-2">
                    <span [class.text-decoration-line-through]="t.status !== 0" [class.text-danger]="t.overdue">
                      <span class="text-muted small me-1">{{ t.dueAt | date: 'HH:mm' }}</span>
                      {{ t.title }}
                      @if (t.repeatEveryHours) { <span class="badge bg-light text-muted border">↻ {{ t.repeatEveryHours }}h</span> }
                      @if (t.status !== 0) { <span class="small text-muted">· {{ ('nursing.status.' + t.status) | t }} {{ t.completedByName }}{{ t.completionNote ? ' — ' + t.completionNote : '' }}</span> }
                    </span>
                    @if (t.status === 0) {
                      <span class="text-nowrap">
                        <button type="button" class="btn btn-sm btn-soft-success py-0" (click)="complete(t, 1)">{{ 'nursing.done' | t }}</button>
                        <button type="button" class="btn btn-sm btn-link py-0" (click)="complete(t, 2)">{{ 'nursing.skip' | t }}</button>
                        <button type="button" class="btn btn-sm btn-link text-danger py-0" [title]="'nursing.cancelTask' | t" (click)="cancel(t)"><i class="ri-close-line" aria-hidden="true"></i><span class="visually-hidden">{{ 'nursing.cancelTask' | t }}</span></button>
                      </span>
                    }
                  </li>
                } @empty { <li class="small text-muted">{{ 'nursing.noTasks' | t }}</li> }
              </ul>

              @if (adding() === p.admissionId) {
                <form class="row g-1 align-items-end mb-2" (ngSubmit)="addTask(p)">
                  <div class="col-12 col-md-5"><input class="form-control form-control-sm" name="title" [(ngModel)]="draft.title" [placeholder]="'nursing.taskTitle' | t" maxlength="200" required [attr.aria-label]="'nursing.taskTitle' | t" /></div>
                  <div class="col-6 col-md-3">
                    <select class="form-select form-select-sm" name="category" [(ngModel)]="draft.category" [attr.aria-label]="'nursing.category' | t">
                      @for (c of categories; track c) { <option [ngValue]="c">{{ ('nursing.category.' + c) | t }}</option> }
                    </select>
                  </div>
                  <div class="col-6 col-md-4"><input type="datetime-local" class="form-control form-control-sm" name="dueAt" [(ngModel)]="draft.dueAt" required [attr.aria-label]="'nursing.dueAt' | t" /></div>
                  <div class="col-6 col-md-4">
                    <select class="form-select form-select-sm" name="repeat" [(ngModel)]="draft.repeat" [attr.aria-label]="'nursing.repeat' | t">
                      <option [ngValue]="null">{{ 'nursing.once' | t }}</option>
                      @for (h of repeats; track h) { <option [ngValue]="h">{{ 'nursing.every' | t }} {{ h }}h</option> }
                    </select>
                  </div>
                  <div class="col-6 col-md-8 text-end">
                    <button type="button" class="btn btn-sm btn-light" (click)="adding.set(null)">{{ 'common.cancel' | t }}</button>
                    <button type="submit" class="btn btn-sm btn-primary" [disabled]="!draft.title.trim() || !draft.dueAt">{{ 'common.save' | t }}</button>
                  </div>
                </form>
              }

              @if (writing() === p.admissionId) {
                <form class="border rounded p-2 bg-light-subtle" (ngSubmit)="saveHandover(p)">
                  <div class="small text-muted mb-1">{{ 'nursing.sbarHint' | t }}</div>
                  <label class="form-label small mb-0" for="s-{{ p.admissionId }}">S — {{ 'nursing.sbar.s' | t }}</label>
                  <textarea id="s-{{ p.admissionId }}" class="form-control form-control-sm mb-1" rows="2" name="s" [(ngModel)]="sbar.situation" maxlength="2000" required></textarea>
                  <label class="form-label small mb-0" for="b-{{ p.admissionId }}">B — {{ 'nursing.sbar.b' | t }}</label>
                  <textarea id="b-{{ p.admissionId }}" class="form-control form-control-sm mb-1" rows="3" name="b" [(ngModel)]="sbar.background" maxlength="4000"></textarea>
                  <label class="form-label small mb-0" for="a-{{ p.admissionId }}">A — {{ 'nursing.sbar.a' | t }}</label>
                  <textarea id="a-{{ p.admissionId }}" class="form-control form-control-sm mb-1" rows="3" name="a" [(ngModel)]="sbar.assessment" maxlength="4000"></textarea>
                  <label class="form-label small mb-0" for="r-{{ p.admissionId }}">R — {{ 'nursing.sbar.r' | t }}</label>
                  <textarea id="r-{{ p.admissionId }}" class="form-control form-control-sm mb-2" rows="3" name="r" [(ngModel)]="sbar.recommendation" maxlength="4000"></textarea>
                  <div class="text-end">
                    <button type="button" class="btn btn-sm btn-light" (click)="writing.set(null)">{{ 'common.cancel' | t }}</button>
                    <button type="submit" class="btn btn-sm btn-primary" [disabled]="!sbar.situation.trim() || busy()">{{ 'nursing.saveHandover' | t }}</button>
                  </div>
                </form>
              }
            </div>
            <div class="card-footer d-flex justify-content-between align-items-center">
              <button type="button" class="btn btn-sm btn-outline-primary" (click)="startTask(p)"><i class="ri-add-line" aria-hidden="true"></i> {{ 'nursing.addTask' | t }}</button>
              @if (b.isCurrent) {
                <span>
                  @if (p.outgoingHandover; as o) {
                    <span class="small me-2" [class.text-success]="o.acknowledgedAt" [class.text-muted]="!o.acknowledgedAt">
                      {{ (o.acknowledgedAt ? 'nursing.handoverConfirmed' : 'nursing.handoverWritten') | t }}
                    </span>
                  }
                  @if (!p.outgoingHandover?.acknowledgedAt) {
                    <button type="button" class="btn btn-sm btn-primary" (click)="startHandover(p)">{{ (p.outgoingHandover ? 'nursing.editHandover' : 'nursing.writeHandover') | t }}</button>
                  }
                </span>
              }
            </div>
          </div>
        </div>
      }
    </div>
  } @else if (!error()) {
    <p class="text-muted">{{ 'common.loading' | t }}</p>
  }
</div>
`,
  styles: [`.text-pre { white-space: pre-line; }`],
})
export class ShiftBoardPage implements OnInit {
  private readonly api = inject(NursingService);
  private readonly inpatient = inject(InpatientService);
  private readonly i18n = inject(I18nService);

  readonly shifts = [ShiftKind.Morning, ShiftKind.Evening, ShiftKind.Night];
  readonly categories = [NursingTaskCategory.Vitals, NursingTaskCategory.Care, NursingTaskCategory.Procedure, NursingTaskCategory.Observation, NursingTaskCategory.Other];
  readonly repeats = [1, 2, 4, 6, 8, 12, 24];

  readonly board = signal<ShiftBoardDto | null>(null);
  readonly wards = signal<{ id: number; name: string }[]>([]);
  readonly wardId = signal<number | null>(null);
  readonly date = signal<string | null>(null);
  readonly shift = signal<ShiftKind | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly expanded = signal<string | null>(null);
  readonly adding = signal<number | null>(null);
  readonly writing = signal<number | null>(null);

  draft: TaskDraft = { title: '', category: NursingTaskCategory.Vitals, dueAt: '', repeat: null };
  sbar: SbarInput & { situation: string } = { situation: '', background: '', assessment: '', recommendation: '' };

  readonly summary = computed(() => {
    const p = this.board()?.patients ?? [];
    return {
      medsOverdue: p.reduce((n, x) => n + x.medsOverdue, 0),
      tasksOverdue: p.reduce((n, x) => n + x.tasks.filter((t) => t.overdue).length, 0),
      toConfirm: p.filter((x) => x.incomingHandover && !x.incomingHandover.acknowledgedAt && !x.incomingHandover.mine).length,
    };
  });

  ngOnInit(): void {
    this.inpatient.board().subscribe({ next: (b) => this.wards.set(b.wards.map((w) => ({ id: w.id, name: w.name }))) });
    this.load();
  }

  load(): void {
    this.error.set('');
    // A date without a shift means the morning shift of that day.
    this.api.board({ wardId: this.wardId(), date: this.date(), shift: this.date() ? (this.shift() ?? ShiftKind.Morning) : this.shift() })
      .subscribe({ next: (b) => this.board.set(b), error: (e) => this.fail(e) });
  }

  private fail(e: unknown): void {
    this.error.set(apiErrorMessage(e, this.i18n.t('common.error')));
  }

  newsClass(risk: number | null): string {
    return risk === 3 ? 'bg-danger' : risk === 2 ? 'bg-warning text-dark' : risk === 1 ? 'bg-warning-subtle text-dark' : 'bg-success-subtle text-success';
  }

  toggle(key: string): void {
    this.expanded.set(this.expanded() === key ? null : key);
  }

  startTask(p: ShiftPatientDto): void {
    const d = new Date(Date.now() + 60 * 60 * 1000);
    d.setMinutes(0, 0, 0);
    const pad = (n: number) => String(n).padStart(2, '0');
    this.draft = {
      title: '',
      category: NursingTaskCategory.Vitals,
      dueAt: `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`,
      repeat: null,
    };
    this.adding.set(p.admissionId);
  }

  addTask(p: ShiftPatientDto): void {
    if (!this.draft.title.trim() || !this.draft.dueAt) return;
    this.api
      .createTask(p.admissionId, {
        title: this.draft.title.trim(),
        category: this.draft.category,
        dueAt: new Date(this.draft.dueAt).toISOString(),
        repeatEveryHours: this.draft.repeat,
        details: null,
      })
      .subscribe({
        next: () => {
          this.adding.set(null);
          this.load();
        },
        error: (e) => this.fail(e),
      });
  }

  complete(t: NursingTaskDto, status: NursingTaskStatus): void {
    let note: string | null = null;
    if (status === NursingTaskStatus.Skipped) {
      note = prompt(this.i18n.t('nursing.skipReason'));
      if (!note?.trim()) return;
    }
    this.api.complete(t.id, status, note).subscribe({ next: () => this.load(), error: (e) => this.fail(e) });
  }

  cancel(t: NursingTaskDto): void {
    if (!confirm(this.i18n.t('nursing.confirmCancel'))) return;
    this.api.cancel(t.id).subscribe({ next: () => this.load(), error: (e) => this.fail(e) });
  }

  startHandover(p: ShiftPatientDto): void {
    const o = p.outgoingHandover;
    if (o) {
      this.sbar = { situation: o.situation, background: o.background ?? '', assessment: o.assessment ?? '', recommendation: o.recommendation ?? '' };
      this.writing.set(p.admissionId);
      return;
    }
    this.api.draft(p.admissionId).subscribe({
      next: (d) => {
        this.sbar = { ...d };
        this.writing.set(p.admissionId);
      },
      error: (e) => this.fail(e),
    });
  }

  saveHandover(p: ShiftPatientDto): void {
    this.busy.set(true);
    this.api
      .saveHandover(p.admissionId, {
        situation: this.sbar.situation.trim(),
        background: this.sbar.background || null,
        assessment: this.sbar.assessment || null,
        recommendation: this.sbar.recommendation || null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.writing.set(null);
          this.load();
        },
        error: (e) => {
          this.busy.set(false);
          this.fail(e);
        },
      });
  }

  acknowledge(h: NursingHandoverDto): void {
    this.api.acknowledge(h.id).subscribe({ next: () => this.load(), error: (e) => this.fail(e) });
  }
}
