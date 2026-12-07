import { FIELD_ERRORS } from '../../shared/forms/field-errors';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { Icd10Code, Icd10PickerComponent } from '../../shared/icd10-picker.component';
import { DepartmentsService } from '../admin/departments/departments.service';
import { ClinicalFavoritesService, ClinicalTemplateDto, FavoriteDto, FavoriteKind } from './clinical-favorites.api';

/** A clinician's visit templates (own, and shared ones that administrators manage) and pinned favourites. */
@Component({
  selector: 'app-clinical-templates-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, FIELD_ERRORS, RouterLink, TranslatePipe, Icd10PickerComponent],
  template: `
<div class="container-fluid py-3">
  <div class="d-flex justify-content-between align-items-center mb-3 flex-wrap gap-2">
    <div>
      <h4 class="mb-0">{{ 'visits.templates.title' | t }}</h4>
      <div class="text-muted small">{{ 'visits.templates.subtitle' | t }}</div>
    </div>
    <div class="d-flex gap-2">
      <a routerLink="/visits" class="btn btn-outline-secondary btn-sm">{{ 'visits.templates.backToVisits' | t }}</a>
      <button type="button" class="btn btn-primary btn-sm" (click)="startNew()"><i class="ri-add-line me-1" aria-hidden="true"></i>{{ 'visits.templates.new' | t }}</button>
    </div>
  </div>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  <div class="row g-3">
    <div class="col-lg-7">
      @if (editing()) {
        <div class="card mb-3">
          <div class="card-header"><h5 class="card-title mb-0">{{ (editingId() ? 'visits.templates.edit' : 'visits.templates.new') | t }}</h5></div>
          <form class="card-body" [formGroup]="form" (ngSubmit)="save()">
            <div class="row g-2">
              <div class="col-md-8">
                <label class="form-label" for="ct-name">{{ 'visits.templates.name' | t }}</label>
                <input id="ct-name" class="form-control" formControlName="name" maxlength="200" />
              </div>
              <div class="col-md-4 d-flex align-items-end">
                @if (managesShared) {
                  <div class="form-check">
                    <input id="ct-shared" type="checkbox" class="form-check-input" formControlName="shared" />
                    <label class="form-check-label" for="ct-shared">{{ 'visits.templates.sharedLabel' | t }}</label>
                  </div>
                }
              </div>
              @if (managesShared && form.value.shared) {
                <div class="col-md-6">
                  <label class="form-label" for="ct-dept">{{ 'visits.templates.department' | t }}</label>
                  <select id="ct-dept" class="form-select" formControlName="departmentId">
                    <option [value]="''">{{ 'visits.templates.allDepartments' | t }}</option>
                    @for (d of departments(); track d.id) { <option [value]="d.id">{{ d.name }}</option> }
                  </select>
                </div>
              }
              <div class="col-12">
                <label class="form-label" for="ct-complaint">{{ 'visits.templates.chiefComplaint' | t }}</label>
                <input id="ct-complaint" class="form-control" formControlName="chiefComplaint" maxlength="2000" />
              </div>
              <div class="col-12">
                <label class="form-label" for="ct-notes">{{ 'visits.templates.notes' | t }}</label>
                <textarea id="ct-notes" rows="6" class="form-control" formControlName="notes" maxlength="4000"></textarea>
              </div>
              <div class="col-md-6">
                <label class="form-label" for="ct-diagnosis">{{ 'visits.templates.diagnosis' | t }}</label>
                <input id="ct-diagnosis" class="form-control" formControlName="diagnosis" maxlength="2000" />
              </div>
              <div class="col-md-6">
                <label class="form-label">{{ 'visits.quickFill.diagnosisCode' | t }}</label>
                <hms-icd10-picker [code]="form.value.diagnosisCode ?? null" (picked)="onTemplateCode($event)" />
              </div>
              <div class="col-12 form-check ms-1">
                <input id="ct-active" type="checkbox" class="form-check-input" formControlName="isActive" />
                <label class="form-check-label" for="ct-active">{{ 'visits.templates.active' | t }}</label>
              </div>
            </div>
            <div class="d-flex justify-content-end gap-2 mt-3">
              <button type="button" class="btn btn-light" (click)="editing.set(false)">{{ 'common.cancel' | t }}</button>
              <button type="submit" class="btn btn-primary" [disabled]="form.invalid || saving()">{{ 'common.save' | t }}</button>
            </div>
          </form>
        </div>
      }

      <div class="card">
        <div class="card-header"><h5 class="card-title mb-0">{{ 'visits.templates.list' | t }}</h5></div>
        <div class="card-body p-0">
          @if (!templates().length) {
            <p class="text-muted p-3 mb-0">{{ 'visits.templates.empty' | t }}</p>
          } @else {
            <ul class="list-group list-group-flush">
              @for (t of templates(); track t.id) {
                <li class="list-group-item d-flex justify-content-between align-items-start gap-2">
                  <div class="flex-grow-1">
                    <div class="fw-semibold">
                      {{ t.name }}
                      @if (t.shared) { <span class="badge bg-info-subtle text-info ms-1">{{ 'visits.templates.shared' | t }}{{ t.departmentName ? ' · ' + t.departmentName : '' }}</span> }
                      @if (!t.isActive) { <span class="badge bg-secondary-subtle text-secondary ms-1">{{ 'visits.templates.inactive' | t }}</span> }
                    </div>
                    <div class="small text-muted text-truncate" style="max-width: 40rem">
                      {{ t.chiefComplaint }}{{ t.diagnosisCode ? ' · ' + t.diagnosisCode : '' }}{{ t.diagnosis ? ' ' + t.diagnosis : '' }}
                    </div>
                  </div>
                  @if (t.canEdit) {
                    <div class="text-nowrap">
                      <button type="button" class="btn btn-sm btn-link" (click)="edit(t)">{{ 'common.edit' | t }}</button>
                      <button type="button" class="btn btn-sm btn-link text-danger" (click)="remove(t)">{{ 'common.delete' | t }}</button>
                    </div>
                  }
                </li>
              }
            </ul>
          }
        </div>
      </div>
    </div>

    <div class="col-lg-5">
      <div class="card mb-3">
        <div class="card-header"><h5 class="card-title mb-0">{{ 'visits.templates.favoriteDiagnoses' | t }}</h5></div>
        <div class="card-body">
          <hms-icd10-picker [code]="null" [placeholder]="'visits.templates.addDiagnosis' | t" (picked)="pinDiagnosis($event)" />
          <ul class="list-unstyled mt-2 mb-0">
            @for (d of diagnoses(); track d.code) {
              <li class="d-flex justify-content-between align-items-center py-1 border-bottom">
                <span><strong>{{ d.code }}</strong> {{ d.label }}
                  @if (d.uses) { <span class="text-muted small">· {{ d.uses }}×</span> }</span>
                @if (d.pinned && d.id) {
                  <button type="button" class="btn btn-sm btn-link text-warning" [title]="'visits.quickFill.unpin' | t" (click)="unpin(d)"><i class="ri-star-fill" aria-hidden="true"></i><span class="visually-hidden">{{ 'visits.quickFill.unpin' | t }}</span></button>
                } @else {
                  <button type="button" class="btn btn-sm btn-link text-warning" [title]="'visits.quickFill.pin' | t" (click)="pinDiagnosisCode(d.code)"><i class="ri-star-line" aria-hidden="true"></i><span class="visually-hidden">{{ 'visits.quickFill.pin' | t }}</span></button>
                }
              </li>
            } @empty { <li class="text-muted small">{{ 'visits.templates.noFavorites' | t }}</li> }
          </ul>
        </div>
      </div>

      <div class="card">
        <div class="card-header"><h5 class="card-title mb-0">{{ 'visits.quickFill.favoriteMedicines' | t }}</h5></div>
        <div class="card-body">
          <p class="small text-muted">{{ 'visits.templates.medicinesHint' | t }}</p>
          <ul class="list-unstyled mb-0">
            @for (m of medicines(); track m.productId) {
              <li class="d-flex justify-content-between align-items-center py-1 border-bottom">
                <span>{{ m.label }} <span class="text-muted small">{{ m.dosage }} {{ m.frequency }} {{ m.duration }}</span>
                  @if (m.uses) { <span class="text-muted small">· {{ m.uses }}×</span> }</span>
                @if (m.pinned && m.id) {
                  <button type="button" class="btn btn-sm btn-link text-warning" [title]="'visits.quickFill.unpin' | t" (click)="unpin(m)"><i class="ri-star-fill" aria-hidden="true"></i><span class="visually-hidden">{{ 'visits.quickFill.unpin' | t }}</span></button>
                } @else {
                  <button type="button" class="btn btn-sm btn-link text-warning" [title]="'visits.quickFill.pin' | t" (click)="pinMedicine(m)"><i class="ri-star-line" aria-hidden="true"></i><span class="visually-hidden">{{ 'visits.quickFill.pin' | t }}</span></button>
                }
              </li>
            } @empty { <li class="text-muted small">{{ 'visits.templates.noFavorites' | t }}</li> }
          </ul>
        </div>
      </div>
    </div>
  </div>
</div>
`,
})
export class ClinicalTemplatesPage implements OnInit {
  private readonly api = inject(ClinicalFavoritesService);
  private readonly departmentsService = inject(DepartmentsService);
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);
  private readonly fb = inject(FormBuilder);

  readonly managesShared = ['SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r));

  readonly templates = signal<ClinicalTemplateDto[]>([]);
  readonly diagnoses = signal<FavoriteDto[]>([]);
  readonly medicines = signal<FavoriteDto[]>([]);
  readonly departments = signal<{ id: number; name: string }[]>([]);
  readonly editing = signal(false);
  readonly editingId = signal<number | null>(null);
  readonly saving = signal(false);
  readonly error = signal('');

  readonly form = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    shared: [false],
    departmentId: [''],
    chiefComplaint: [''],
    notes: [''],
    diagnosis: [''],
    diagnosisCode: [null as string | null],
    isActive: [true],
  });

  ngOnInit(): void {
    this.loadTemplates();
    this.loadFavorites();
    if (this.managesShared) {
      this.departmentsService.getDepartments({ pageNumber: 1, pageSize: 200, sortBy: 'name' }).subscribe({
        next: (r) => this.departments.set((r.items ?? []).map((d) => ({ id: d.id, name: d.name }))),
      });
    }
  }

  private fail(e: unknown): void {
    this.error.set(apiErrorMessage(e, this.i18n.t('common.error')));
  }

  private loadTemplates(): void {
    this.api.templates(false).subscribe({ next: (t) => this.templates.set(t), error: (e) => this.fail(e) });
  }

  private loadFavorites(): void {
    this.api.mine().subscribe({
      next: (f) => {
        this.diagnoses.set(f.diagnoses);
        this.medicines.set(f.medicines);
      },
      error: (e) => this.fail(e),
    });
  }

  startNew(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', shared: false, departmentId: '', chiefComplaint: '', notes: '', diagnosis: '', diagnosisCode: null, isActive: true });
    this.editing.set(true);
  }

  edit(t: ClinicalTemplateDto): void {
    this.editingId.set(t.id);
    this.form.reset({
      name: t.name,
      shared: t.shared,
      departmentId: t.departmentId ? String(t.departmentId) : '',
      chiefComplaint: t.chiefComplaint ?? '',
      notes: t.notes ?? '',
      diagnosis: t.diagnosis ?? '',
      diagnosisCode: t.diagnosisCode,
      isActive: t.isActive,
    });
    this.editing.set(true);
  }

  onTemplateCode(c: Icd10Code | null): void {
    this.form.patchValue({ diagnosisCode: c?.code ?? null });
    if (c && !String(this.form.value.diagnosis ?? '').trim()) this.form.patchValue({ diagnosis: c.localTitle || c.title });
  }

  save(): void {
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    const shared = this.managesShared && !!v.shared;
    this.saving.set(true);
    this.error.set('');
    this.api
      .saveTemplate(this.editingId(), {
        name: (v.name ?? '').trim(),
        shared,
        departmentId: shared && v.departmentId ? Number(v.departmentId) : null,
        chiefComplaint: v.chiefComplaint || null,
        notes: v.notes || null,
        diagnosis: v.diagnosis || null,
        diagnosisCode: v.diagnosisCode || null,
        isActive: !!v.isActive,
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.editing.set(false);
          this.loadTemplates();
        },
        error: (e) => {
          this.saving.set(false);
          this.fail(e);
        },
      });
  }

  remove(t: ClinicalTemplateDto): void {
    if (!confirm(this.i18n.t('visits.templates.confirmDelete'))) return;
    this.api.deleteTemplate(t.id).subscribe({ next: () => this.loadTemplates(), error: (e) => this.fail(e) });
  }

  pinDiagnosis(c: Icd10Code | null): void {
    if (c) this.pinDiagnosisCode(c.code);
  }

  pinDiagnosisCode(code: string | null): void {
    if (!code) return;
    this.api.pin({ kind: FavoriteKind.Diagnosis, code }).subscribe({ next: () => this.loadFavorites(), error: (e) => this.fail(e) });
  }

  pinMedicine(m: FavoriteDto): void {
    this.api
      .pin({
        kind: FavoriteKind.Medicine,
        productId: m.productId,
        dosage: m.dosage,
        frequency: m.frequency,
        duration: m.duration,
        quantity: m.quantity,
        instructions: m.instructions,
      })
      .subscribe({ next: () => this.loadFavorites(), error: (e) => this.fail(e) });
  }

  unpin(f: FavoriteDto): void {
    if (f.id) this.api.unpin(f.id).subscribe({ next: () => this.loadFavorites(), error: (e) => this.fail(e) });
  }
}
