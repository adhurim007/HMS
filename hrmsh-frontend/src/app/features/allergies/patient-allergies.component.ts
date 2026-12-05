import { ChangeDetectionStrategy, Component, EventEmitter, Input, OnChanges, Output, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AllergiesService, AllergyCategory, AllergySeverity, COMMON_ALLERGENS, PatientAllergy, SaveAllergy } from './allergies.api';
import { DrawerComponent, FeedbackService, StatusBadgeComponent, type Tone } from '../../shared/ui';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';

export function severityTone(s: AllergySeverity): Tone {
  return s === 'LifeThreatening' || s === 'Severe' ? 'danger' : s === 'Moderate' ? 'warning' : 'neutral';
}

/** Allergy card for the patient card: active allergies first, add/edit in a drawer, ruled-out ones kept but greyed. */
@Component({
  selector: 'app-patient-allergies',
  imports: [CommonModule, FormsModule, DrawerComponent, StatusBadgeComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="card mb-3" [class.border-danger]="active().length > 0">
      <div class="card-header d-flex align-items-center py-2">
        <h5 class="card-title mb-0 flex-grow-1">
          <i class="ri-alarm-warning-line me-1" [class.text-danger]="active().length > 0"></i>{{ 'allergy.title' | t }}
        </h5>
        @if (canEdit) {
          <button type="button" class="btn btn-sm btn-soft-danger" (click)="open(null)"><i class="ri-add-line me-1"></i>{{ 'allergy.add' | t }}</button>
        }
      </div>
      <div class="card-body py-2">
        @if (loading()) {
          <div class="text-muted small">…</div>
        } @else {
          @if (active().length === 0) {
            <div class="text-muted small">{{ 'allergy.none' | t }}</div>
          }
          @for (a of active(); track a.id) {
            <div class="d-flex align-items-start gap-2 py-1 border-bottom">
              <div class="flex-grow-1">
                <div class="fw-semibold">{{ a.substance }}</div>
                <div class="small text-muted">{{ ('allergy.cat.' + a.category) | t }}@if (a.reaction) { · {{ a.reaction }} }</div>
              </div>
              <hms-status-badge [tone]="tone(a.severity)">{{ ('allergy.sev.' + a.severity) | t }}</hms-status-badge>
              @if (canEdit) {
                <button type="button" class="btn btn-sm btn-link p-0" (click)="open(a)" [attr.aria-label]="('common.edit' | t) + ' ' + a.substance"><i class="ri-edit-line"></i></button>
              }
            </div>
          }
          @if (legacy) {
            <div class="small mt-2"><span class="text-muted">{{ 'allergy.legacy' | t }}:</span> {{ legacy }}</div>
          }
          @if (inactive().length > 0) {
            <div class="small text-muted mt-2">{{ 'allergy.ruledOut' | t }}: @for (a of inactive(); track a.id) { <s class="me-1">{{ a.substance }}</s> }</div>
          }
        }
      </div>
    </div>

    <hms-drawer [open]="editing() !== undefined" [title]="(editing() ? 'allergy.edit' : 'allergy.add') | t" (closed)="editing.set(undefined)">
      <div class="mb-3">
        <label class="form-label" for="al-sub">{{ 'allergy.substance' | t }} *</label>
        <input id="al-sub" class="form-control" list="al-sub-list" [(ngModel)]="form.substance" maxlength="200" [placeholder]="'allergy.substancePh' | t" />
        <datalist id="al-sub-list">@for (s of common; track s) { <option [value]="s"></option> }</datalist>
      </div>
      <div class="row g-2 mb-3">
        <div class="col-6">
          <label class="form-label" for="al-cat">{{ 'allergy.category' | t }}</label>
          <select id="al-cat" class="form-select" [(ngModel)]="form.category">
            @for (c of categories; track c) { <option [ngValue]="c">{{ ('allergy.cat.' + c) | t }}</option> }
          </select>
        </div>
        <div class="col-6">
          <label class="form-label" for="al-sev">{{ 'allergy.severity' | t }}</label>
          <select id="al-sev" class="form-select" [(ngModel)]="form.severity">
            @for (s of severities; track s) { <option [ngValue]="s">{{ ('allergy.sev.' + s) | t }}</option> }
          </select>
        </div>
      </div>
      <div class="mb-3">
        <label class="form-label" for="al-react">{{ 'allergy.reaction' | t }}</label>
        <input id="al-react" class="form-control" [(ngModel)]="form.reaction" maxlength="500" [placeholder]="'allergy.reactionPh' | t" />
      </div>
      <div class="mb-3">
        <label class="form-label" for="al-notes">{{ 'docs.note' | t }}</label>
        <textarea id="al-notes" class="form-control" rows="2" maxlength="1000" [(ngModel)]="form.notes"></textarea>
      </div>
      @if (editing()) {
        <div class="form-check mb-2">
          <input id="al-active" type="checkbox" class="form-check-input" [ngModel]="!form.isActive" (ngModelChange)="form.isActive = !$event" />
          <label class="form-check-label" for="al-active">{{ 'allergy.markRuledOut' | t }}</label>
        </div>
      }
      <div class="form-text">{{ 'allergy.hint' | t }}</div>
      <div drawer-footer class="d-flex gap-2">
        @if (editing()) {
          <button type="button" class="btn btn-soft-danger me-auto" (click)="remove()" [disabled]="busy()">{{ 'allergy.remove' | t }}</button>
        }
        <button type="button" class="btn btn-light ms-auto" (click)="editing.set(undefined)">{{ 'common.close' | t }}</button>
        <button type="button" class="btn btn-primary" (click)="save()" [disabled]="busy() || !form.substance.trim()">{{ 'common.save' | t }}</button>
      </div>
    </hms-drawer>
  `,
})
export class PatientAllergiesComponent implements OnChanges {
  private readonly api = inject(AllergiesService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly auth = inject(AuthService);

  @Input({ required: true }) patientId!: number;
  /** Old free-text allergies of the patient record, shown until they are entered as structured allergies. */
  @Input() legacy: string | null | undefined = null;
  @Output() readonly changed = new EventEmitter<PatientAllergy[]>();

  readonly canEdit = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse', 'Reception', 'Pharmacist'].some((r) => this.auth.hasRole(r));
  readonly common = COMMON_ALLERGENS;
  readonly categories: AllergyCategory[] = ['Medication', 'Food', 'Environmental', 'Other'];
  readonly severities: AllergySeverity[] = ['Mild', 'Moderate', 'Severe', 'LifeThreatening'];
  readonly items = signal<PatientAllergy[]>([]);
  readonly loading = signal(false);
  readonly busy = signal(false);
  /** undefined = closed, null = new, otherwise the allergy being edited. */
  readonly editing = signal<PatientAllergy | null | undefined>(undefined);
  readonly active = computed(() => this.items().filter((a) => a.isActive));
  readonly inactive = computed(() => this.items().filter((a) => !a.isActive));
  readonly tone = severityTone;

  form: SaveAllergy = this.blank();

  ngOnChanges(): void {
    if (this.patientId) this.load();
  }

  private blank(): SaveAllergy {
    return { substance: '', category: 'Medication', severity: 'Moderate', reaction: null, notes: null, isActive: true };
  }

  load(): void {
    this.loading.set(true);
    this.api.list(this.patientId).subscribe({
      next: (list) => {
        this.items.set(list);
        this.loading.set(false);
        this.changed.emit(list);
      },
      error: (e) => {
        this.loading.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  open(a: PatientAllergy | null): void {
    this.form = a ? { substance: a.substance, category: a.category, severity: a.severity, reaction: a.reaction ?? null, notes: a.notes ?? null, isActive: a.isActive } : this.blank();
    this.editing.set(a);
  }

  save(): void {
    const current = this.editing();
    this.busy.set(true);
    this.api.save(this.patientId, current?.id ?? null, { ...this.form, substance: this.form.substance.trim() }).subscribe({
      next: () => {
        this.busy.set(false);
        this.editing.set(undefined);
        this.feedback.success(this.i18n.t('allergy.saved'));
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  async remove(): Promise<void> {
    const a = this.editing();
    if (!a) return;
    if (!(await this.feedback.confirm({ title: `${this.i18n.t('allergy.removeConfirm')} ${a.substance}?`, message: this.i18n.t('allergy.removeHint'), danger: true, confirmText: this.i18n.t('allergy.remove') }))) return;
    this.api.remove(this.patientId, a.id).subscribe({
      next: () => {
        this.editing.set(undefined);
        this.load();
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }
}
