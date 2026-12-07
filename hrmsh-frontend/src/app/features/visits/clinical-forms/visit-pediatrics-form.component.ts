import { Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormGroup, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { VisitClinicalV1, computeBmiKgM } from '../visit-clinical.models';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';

/**
 * Pediatrics visit form: vitals with growth measurements (BMI shown live) and the structured report.
 * Edits the shared clinical draft object in place (two-way ngModel), plus the summary fields of the parent visit form.
 */
@Component({
    selector: 'app-visit-pediatrics-form',
    imports: [CommonModule, FormsModule, ReactiveFormsModule, TranslatePipe],
    template: `
<ng-container [formGroup]="form">
<div class="row g-2 mt-3">
  <div class="col-12"><h6 class="mb-0">{{ 'visitForm.vitals' | t }}</h6></div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.weight' | t }}</label>
    <div class="input-group">
      <input
        type="number"
        step="0.01"
        class="form-control"
        [(ngModel)]="draft.vitals!.weightValue"
        name="wVal"
        [ngModelOptions]="{ standalone: true }"
      />
      <select
        class="form-select"
        style="max-width: 5.5rem"
        [(ngModel)]="draft.vitals!.weightUnit"
        name="wUnit"
        [ngModelOptions]="{ standalone: true }"
      >
        <option value="kg">kg</option>
        <option value="g">g</option>
      </select>
    </div>
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.height' | t }}</label>
    <input
      type="number"
      step="0.1"
      class="form-control"
      [(ngModel)]="draft.vitals!.heightCm"
      name="hCm"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.head' | t }}</label>
    <input
      type="number"
      step="0.1"
      class="form-control"
      [(ngModel)]="draft.vitals!.headCircumferenceCm"
      name="headC"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.temp' | t }}</label>
    <input
      type="number"
      step="0.1"
      class="form-control"
      [(ngModel)]="draft.vitals!.temperatureC"
      name="tempC"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.spo2' | t }}</label>
    <input
      type="number"
      class="form-control"
      [(ngModel)]="draft.vitals!.spo2"
      name="spo2"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.glucose' | t }}</label>
    <input
      type="number"
      class="form-control"
      [(ngModel)]="draft.vitals!.glucoseMgDl"
      name="glu"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.pulse' | t }}</label>
    <input
      type="number"
      class="form-control"
      [(ngModel)]="draft.vitals!.pulseBpm"
      name="pulse"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.bpSys' | t }}</label>
    <input
      type="number"
      class="form-control"
      [(ngModel)]="draft.vitals!.bloodPressureSystolic"
      name="bps"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4">
    <label class="form-label">{{ 'visitForm.bpDia' | t }}</label>
    <input
      type="number"
      class="form-control"
      [(ngModel)]="draft.vitals!.bloodPressureDiastolic"
      name="bpd"
      [ngModelOptions]="{ standalone: true }"
    />
  </div>
  <div class="col-md-4 d-flex align-items-end">
    <div class="small text-muted" *ngIf="pediatricBmi != null">
      BMI: <span class="fw-semibold">{{ pediatricBmi }}</span>
    </div>
  </div>
</div>
<div class="row g-3 mt-2">
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.complaints' | t }}</label>
    <textarea
      rows="2"
      class="form-control"
      [(ngModel)]="draft.complaintsHtml"
      name="compP"
      [ngModelOptions]="{ standalone: true }"
    ></textarea>
  </div>
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.diagnoses' | t }}</label>
    <textarea
      rows="2"
      class="form-control"
      [(ngModel)]="draft.diagnosesHtml"
      name="dxP"
      [ngModelOptions]="{ standalone: true }"
    ></textarea>
  </div>
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.therapies' | t }}</label>
    <textarea
      rows="2"
      class="form-control"
      [(ngModel)]="draft.therapiesHtml"
      name="thP"
      [ngModelOptions]="{ standalone: true }"
    ></textarea>
  </div>
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.advice' | t }}</label>
    <textarea
      rows="2"
      class="form-control"
      [(ngModel)]="draft.adviceHtml"
      name="advP"
      [ngModelOptions]="{ standalone: true }"
    ></textarea>
  </div>
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.complaint' | t }}</label>
    <input
      type="text"
      class="form-control"
      formControlName="chiefComplaint"
    />
  </div>
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.sumNotes' | t }}</label>
    <textarea
      rows="2"
      class="form-control"
      formControlName="notes"
    ></textarea>
  </div>
  <div class="col-12">
    <label class="form-label">{{ 'visitForm.sumDiagnosis' | t }}</label>
    <input
      type="text"
      class="form-control"
      formControlName="diagnosis"
    />
  </div>
</div>
</ng-container>
`
})
export class VisitPediatricsFormComponent {
  /** The parent visit form (chief complaint, notes, diagnosis). */
  @Input({ required: true }) form!: FormGroup;
  /** Clinical data stored in Visit.clinicalDataJson; mutated in place. */
  @Input({ required: true }) draft!: VisitClinicalV1;

  get pediatricBmi(): number | null {
    const w = this.draft.vitals?.weightValue;
    const hCm = this.draft.vitals?.heightCm;
    const unit = (this.draft.vitals?.weightUnit || 'kg').toLowerCase();
    if (w == null || hCm == null || hCm <= 0) return null;
    let kg = Number(w);
    if (unit === 'g') kg = kg / 1000;
    if (!Number.isFinite(kg) || kg <= 0) return null;
    return computeBmiKgM(kg, hCm / 100);
  }
}
