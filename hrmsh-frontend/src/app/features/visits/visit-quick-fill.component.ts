import { ChangeDetectionStrategy, Component, DestroyRef, Input, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { Icd10Code, Icd10PickerComponent } from '../../shared/icd10-picker.component';
import { ClinicalFavoritesService, ClinicalTemplateDto, FavoriteDto, FavoriteKind } from './clinical-favorites.api';

/**
 * Above the visit fields: apply a template, pick the ICD-10 code, or one click on a favourite / frequently used diagnosis.
 * Works on the parent visit form's chiefComplaint, notes, diagnosis and diagnosisCode controls.
 */
@Component({
  selector: 'app-visit-quick-fill',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icd10PickerComponent, TranslatePipe, RouterLink],
  template: `
<div class="border rounded p-2 mt-3 bg-light-subtle">
  <div class="row g-2 align-items-end">
    <div class="col-md-5">
      <label class="form-label small mb-1" for="qf-template">{{ 'visits.quickFill.template' | t }}</label>
      <div class="input-group input-group-sm">
        <select id="qf-template" class="form-select" #tpl>
          <option value="">{{ 'visits.quickFill.chooseTemplate' | t }}</option>
          @for (t of templates(); track t.id) {
            <option [value]="t.id">{{ t.name }}{{ t.shared ? ' · ' + ('visits.templates.shared' | t) : '' }}</option>
          }
        </select>
        <button type="button" class="btn btn-outline-primary" [disabled]="!tpl.value" (click)="applyTemplate(+tpl.value); tpl.value = ''">
          {{ 'visits.quickFill.apply' | t }}
        </button>
      </div>
      @if (!templates().length) {
        <div class="form-text"><a routerLink="/visits/templates">{{ 'visits.quickFill.noTemplates' | t }}</a></div>
      }
    </div>
    <div class="col-md-7">
      <label class="form-label small mb-1">{{ 'visits.quickFill.diagnosisCode' | t }}</label>
      <div class="d-flex gap-1">
        <div class="flex-grow-1">
          <hms-icd10-picker [code]="code()" [title]="codeTitle()" (picked)="onPicked($event)" />
        </div>
        @if (code()) {
          <button type="button" class="btn btn-sm" [class.btn-warning]="isPinned(code())" [class.btn-outline-warning]="!isPinned(code())"
                  [attr.aria-pressed]="isPinned(code())" [title]="(isPinned(code()) ? 'visits.quickFill.unpin' : 'visits.quickFill.pin') | t"
                  (click)="togglePin()">
            <i [class]="isPinned(code()) ? 'ri-star-fill' : 'ri-star-line'" aria-hidden="true"></i>
            <span class="visually-hidden">{{ 'visits.quickFill.pin' | t }}</span>
          </button>
        }
      </div>
    </div>
  </div>

  @if (diagnoses().length) {
    <div class="d-flex flex-wrap gap-1 mt-2 align-items-center" role="group" [attr.aria-label]="'visits.quickFill.favorites' | t">
      <span class="small text-muted me-1">{{ 'visits.quickFill.favorites' | t }}:</span>
      @for (d of diagnoses(); track d.code) {
        <button type="button" class="btn btn-sm py-0" [class.btn-soft-warning]="d.pinned" [class.btn-soft-secondary]="!d.pinned"
                [title]="d.uses ? (('visits.quickFill.usedTimes' | t) + ': ' + d.uses) : d.label" (click)="useDiagnosis(d)">
          @if (d.pinned) { <i class="ri-star-fill me-1" aria-hidden="true"></i> }
          <strong>{{ d.code }}</strong> {{ d.label }}
        </button>
      }
    </div>
  }
  @if (error()) { <div class="text-danger small mt-1">{{ error() }}</div> }
</div>
`,
})
export class VisitQuickFillComponent implements OnInit {
  @Input({ required: true }) form!: FormGroup;

  private readonly api = inject(ClinicalFavoritesService);
  private readonly i18n = inject(I18nService);
  private readonly destroyRef = inject(DestroyRef);

  readonly templates = signal<ClinicalTemplateDto[]>([]);
  readonly diagnoses = signal<FavoriteDto[]>([]);
  readonly codeTitle = signal<string | null>(null);
  readonly error = signal('');
  /** Mirrors the form's diagnosisCode control (the parent resets and patches it). */
  readonly code = signal<string | null>(null);

  ngOnInit(): void {
    const ctrl = this.form.get('diagnosisCode');
    this.code.set(ctrl?.value ?? null);
    ctrl?.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((v) => {
      this.code.set(v ?? null);
      if (!v) this.codeTitle.set(null);
    });
    this.api.templates(true).subscribe({ next: (t) => this.templates.set(t), error: () => this.templates.set([]) });
    this.loadFavorites();
  }

  private loadFavorites(): void {
    this.api.mine().subscribe({ next: (f) => this.diagnoses.set(f.diagnoses), error: () => this.diagnoses.set([]) });
  }

  isPinned(code: string | null): boolean {
    return !!code && this.diagnoses().some((d) => d.pinned && d.code?.toUpperCase() === code.toUpperCase());
  }

  onPicked(c: Icd10Code | null): void {
    this.setCode(c?.code ?? null, c ? c.localTitle || c.title : null);
  }

  useDiagnosis(d: FavoriteDto): void {
    this.setCode(d.code, d.label);
  }

  private setCode(code: string | null, title: string | null): void {
    this.form.patchValue({ diagnosisCode: code });
    this.codeTitle.set(title);
    const diag = this.form.get('diagnosis');
    // Fill the diagnosis text only when empty, so the doctor's wording is never overwritten.
    if (code && title && diag && !String(diag.value ?? '').trim()) diag.setValue(title);
    this.form.markAsDirty();
  }

  applyTemplate(id: number): void {
    const t = this.templates().find((x) => x.id === id);
    if (!t) return;
    const get = (k: string) => String(this.form.get(k)?.value ?? '').trim();
    const patch: Record<string, unknown> = {};
    if (t.chiefComplaint) patch['chiefComplaint'] = get('chiefComplaint') ? `${get('chiefComplaint')}; ${t.chiefComplaint}` : t.chiefComplaint;
    if (t.notes) patch['notes'] = get('notes') ? `${get('notes')}\n\n${t.notes}` : t.notes;
    if (t.diagnosis && !get('diagnosis')) patch['diagnosis'] = t.diagnosis;
    if (t.diagnosisCode && !this.form.get('diagnosisCode')?.value) {
      patch['diagnosisCode'] = t.diagnosisCode;
      this.codeTitle.set(t.diagnosis);
    }
    this.form.patchValue(patch);
    this.form.markAsDirty();
  }

  togglePin(): void {
    const code = this.code();
    if (!code) return;
    this.error.set('');
    const pinned = this.diagnoses().find((d) => d.pinned && d.code?.toUpperCase() === code.toUpperCase());
    const req = pinned?.id ? this.api.unpin(pinned.id) : this.api.pin({ kind: FavoriteKind.Diagnosis, code });
    req.subscribe({
      next: () => this.loadFavorites(),
      error: (e) => this.error.set(apiErrorMessage(e, this.i18n.t('visits.quickFill.pinFailed'))),
    });
  }
}
