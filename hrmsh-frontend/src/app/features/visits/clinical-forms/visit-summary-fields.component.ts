import { Component, Input } from '@angular/core';
import { FormGroup, ReactiveFormsModule } from '@angular/forms';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';

/** Chief complaint, notes and diagnosis: the plain visit form used by General, Dentistry and unknown departments. */
@Component({
    selector: 'app-visit-summary-fields',
    imports: [ReactiveFormsModule, TranslatePipe],
    template: `
<div class="row g-3 mt-2" [formGroup]="form">
  <div class="col-12">
    <label class="form-label" for="vs-complaint">{{ 'visitForm.complaint' | t }}</label>
    <input id="vs-complaint" type="text" class="form-control" formControlName="chiefComplaint" [placeholder]="'visitForm.phComplaint' | t" />
  </div>
  <div class="col-12">
    <label class="form-label" for="vs-notes">{{ 'visitForm.notes' | t }}</label>
    <textarea id="vs-notes" rows="6" class="form-control" formControlName="notes" [placeholder]="'visitForm.phNotes' | t"></textarea>
  </div>
  <div class="col-12">
    <label class="form-label" for="vs-diagnosis">{{ 'visitForm.diagnosis' | t }}</label>
    <input id="vs-diagnosis" type="text" class="form-control" formControlName="diagnosis" [placeholder]="'visitForm.phDiagnosis' | t" />
  </div>
</div>
`
})
export class VisitSummaryFieldsComponent {
  @Input({ required: true }) form!: FormGroup;
}
