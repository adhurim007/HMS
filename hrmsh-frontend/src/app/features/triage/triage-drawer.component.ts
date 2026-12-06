import { ChangeDetectionStrategy, Component, DestroyRef, EventEmitter, Input, OnChanges, Output, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, of, switchMap } from 'rxjs';
import {
  TRIAGE_LEVELS, TRIAGE_META, TRIAGE_SIGNS, TriageAssessment, TriageInput, TriageLevel, TriageService, TriageSign, TriageSuggestion, triageRank,
} from './triage.api';
import { DrawerComponent, FeedbackService } from '../../shared/ui';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';

export interface TriageTarget {
  ticketId: number;
  patientId: number;
  patientName: string;
  code: string;
}

/** Triage form: complaint, danger signs and observations; the colour is suggested live and can be changed (less urgent needs a reason). */
@Component({
  selector: 'app-triage-drawer',
  imports: [CommonModule, FormsModule, DrawerComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .lvl { border: 2px solid transparent; font-weight: 600; min-width: 0; }
    .lvl.active { box-shadow: 0 0 0 3px rgba(0,0,0,.25); }
    .sign-group { border-left: 4px solid; padding-left: .5rem; margin-bottom: .5rem; }
  `],
  template: `
    <hms-drawer [open]="!!target" size="wide" [title]="'triage.title' | t" [subtitle]="target ? target.code + ' · ' + target.patientName : null" (closed)="closed.emit()">
      @if (target) {
        <div class="mb-3">
          <label class="form-label" for="tr-cc">{{ 'triage.complaint' | t }} *</label>
          <input id="tr-cc" class="form-control" maxlength="500" [(ngModel)]="complaint" [placeholder]="'triage.complaintPh' | t" />
        </div>

        <h6 class="text-muted text-uppercase small mb-2">{{ 'triage.signs' | t }}</h6>
        @for (g of signGroups; track g.level) {
          <div class="sign-group" [style.border-color]="meta[g.level].color">
            @for (s of g.signs; track s) {
              <div class="form-check form-check-inline">
                <input class="form-check-input" type="checkbox" [id]="'tr-' + s" [checked]="signs().includes(s)" (change)="toggle(s)" />
                <label class="form-check-label small" [for]="'tr-' + s">{{ ('triage.sign.' + s) | t }}</label>
              </div>
            }
          </div>
        }

        <h6 class="text-muted text-uppercase small mt-3 mb-2">{{ 'triage.observations' | t }}</h6>
        <div class="row g-2">
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-rr">{{ 'triage.rr' | t }}</label><input id="tr-rr" type="number" class="form-control form-control-sm" [(ngModel)]="input.respiratoryRate" (ngModelChange)="changed()" /></div>
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-spo2">SpO₂ %</label><input id="tr-spo2" type="number" class="form-control form-control-sm" [(ngModel)]="input.spO2" (ngModelChange)="changed()" /></div>
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-t">{{ 'triage.temp' | t }}</label><input id="tr-t" type="number" step="0.1" class="form-control form-control-sm" [(ngModel)]="input.temperature" (ngModelChange)="changed()" /></div>
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-hr">{{ 'triage.hr' | t }}</label><input id="tr-hr" type="number" class="form-control form-control-sm" [(ngModel)]="input.heartRate" (ngModelChange)="changed()" /></div>
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-sbp">{{ 'triage.bp' | t }}</label>
            <div class="input-group input-group-sm">
              <input id="tr-sbp" type="number" class="form-control" [(ngModel)]="input.systolicBp" (ngModelChange)="changed()" [attr.aria-label]="'triage.systolic' | t" />
              <span class="input-group-text">/</span>
              <input type="number" class="form-control" [(ngModel)]="input.diastolicBp" [attr.aria-label]="'triage.diastolic' | t" />
            </div>
          </div>
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-pain">{{ 'triage.pain' | t }}</label><input id="tr-pain" type="number" min="0" max="10" class="form-control form-control-sm" [(ngModel)]="input.painScore" (ngModelChange)="changed()" /></div>
          <div class="col-4 col-md-3"><label class="form-label small" for="tr-glu">{{ 'triage.glucose' | t }}</label><input id="tr-glu" type="number" step="0.1" class="form-control form-control-sm" [(ngModel)]="input.bloodGlucose" (ngModelChange)="changed()" /></div>
          <div class="col-8 col-md-3"><label class="form-label small" for="tr-avpu">{{ 'triage.consciousness' | t }}</label>
            <select id="tr-avpu" class="form-select form-select-sm" [(ngModel)]="input.consciousness" (ngModelChange)="changed()">
              @for (c of [0, 1, 2, 3, 4]; track c) { <option [ngValue]="c">{{ ('triage.avpu.' + c) | t }}</option> }
            </select>
          </div>
          <div class="col-12">
            <div class="form-check">
              <input id="tr-o2" type="checkbox" class="form-check-input" [(ngModel)]="input.onSupplementalOxygen" (ngModelChange)="changed()" />
              <label class="form-check-label small" for="tr-o2">{{ 'triage.oxygen' | t }}</label>
            </div>
          </div>
        </div>

        <div class="border rounded p-2 mt-3" [style.borderColor]="suggestion() ? meta[suggestion()!.level].color : null">
          <div class="small text-muted">{{ 'triage.suggested' | t }}</div>
          @if (suggestion(); as s) {
            <div class="fw-semibold">
              <span class="badge me-1" [style.background]="meta[s.level].color" [style.color]="meta[s.level].text">{{ ('triage.level.' + s.level) | t }}</span>
              {{ 'triage.within' | t }} {{ s.targetMinutes }} min
              @if (s.news2Score != null) { <span class="text-muted small ms-2">NEWS2 {{ s.news2Score }}</span> }
            </div>
            @if (s.findings.length > 0) {
              <ul class="small mb-0 ps-3 mt-1">@for (f of s.findings; track $index) { <li>{{ f.reason }}</li> }</ul>
            }
          } @else {
            <div class="small">…</div>
          }
        </div>

        <h6 class="text-muted text-uppercase small mt-3 mb-2">{{ 'triage.level' | t }}</h6>
        <div class="d-flex gap-1 flex-wrap">
          @for (l of levels; track l) {
            <button type="button" class="btn btn-sm lvl flex-fill" [class.active]="level() === l"
              [style.background]="meta[l].color" [style.color]="meta[l].text" (click)="chosen.set(l)">
              {{ ('triage.level.' + l) | t }}
            </button>
          }
        </div>
        @if (needsReason()) {
          <div class="mt-2">
            <label class="form-label small text-danger" for="tr-reason">{{ 'triage.reason' | t }} *</label>
            <textarea id="tr-reason" class="form-control form-control-sm" rows="2" maxlength="500" [(ngModel)]="overrideReason"></textarea>
          </div>
        }
        <div class="mt-2">
          <label class="form-label small" for="tr-notes">{{ 'docs.note' | t }}</label>
          <textarea id="tr-notes" class="form-control form-control-sm" rows="2" maxlength="1000" [(ngModel)]="notes"></textarea>
        </div>
      }
      <div drawer-footer class="d-flex gap-2 w-100">
        <button type="button" class="btn btn-light ms-auto" (click)="closed.emit()">{{ 'common.close' | t }}</button>
        <button type="button" class="btn btn-primary" (click)="save()" [disabled]="busy() || !complaint.trim() || (needsReason() && !overrideReason.trim())">
          {{ 'common.save' | t }}
        </button>
      </div>
    </hms-drawer>
  `,
})
export class TriageDrawerComponent implements OnChanges {
  private readonly api = inject(TriageService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly probes = new Subject<void>();

  @Input() target: TriageTarget | null = null;
  @Output() readonly closed = new EventEmitter<void>();
  @Output() readonly saved = new EventEmitter<TriageAssessment>();

  readonly meta = TRIAGE_META;
  readonly levels = TRIAGE_LEVELS;
  readonly signGroups = TRIAGE_SIGNS;
  readonly signs = signal<TriageSign[]>([]);
  readonly suggestion = signal<TriageSuggestion | null>(null);
  /** Level picked by the nurse; null = follow the suggestion. */
  readonly chosen = signal<TriageLevel | null>(null);
  readonly level = computed(() => this.chosen() ?? this.suggestion()?.level ?? 'Standard');
  readonly needsReason = computed(() => {
    const s = this.suggestion();
    return !!s && !!this.chosen() && triageRank(this.chosen()!) > triageRank(s.level);
  });
  readonly busy = signal(false);

  complaint = '';
  overrideReason = '';
  notes = '';
  input: TriageInput = this.blank();

  constructor() {
    this.probes
      .pipe(
        debounceTime(350),
        switchMap(() => (this.target ? this.api.suggest(this.target.patientId, { ...this.input, signs: this.signs() }).pipe(catchError(() => of(null))) : of(null))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((s) => {
        if (s) this.suggestion.set(s);
      });
  }

  private blank(): TriageInput {
    return { onSupplementalOxygen: false, consciousness: 0, signs: [] };
  }

  ngOnChanges(): void {
    if (!this.target) return;
    this.complaint = '';
    this.overrideReason = '';
    this.notes = '';
    this.input = this.blank();
    this.signs.set([]);
    this.chosen.set(null);
    this.suggestion.set(null);
    this.changed();
  }

  toggle(s: TriageSign): void {
    this.signs.update((list) => (list.includes(s) ? list.filter((x) => x !== s) : [...list, s]));
    this.changed();
  }

  changed(): void {
    this.probes.next();
  }

  save(): void {
    const t = this.target;
    if (!t) return;
    this.busy.set(true);
    this.api
      .save(t.ticketId, {
        chiefComplaint: this.complaint.trim(),
        input: { ...this.input, signs: this.signs() },
        level: this.chosen(),
        overrideReason: this.needsReason() ? this.overrideReason.trim() : null,
        notes: this.notes.trim() || null,
      })
      .subscribe({
        next: (a) => {
          this.busy.set(false);
          this.feedback.success(`${this.i18n.t('triage.saved')}: ${this.i18n.t('triage.level.' + a.level)}`);
          this.saved.emit(a);
        },
        error: (e) => {
          this.busy.set(false);
          this.feedback.error(apiErrorMessage(e));
        },
      });
  }
}
