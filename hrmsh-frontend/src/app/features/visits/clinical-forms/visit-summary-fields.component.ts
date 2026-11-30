import { Component, Input } from '@angular/core';
import { FormGroup, ReactiveFormsModule } from '@angular/forms';

/** Chief complaint, notes and diagnosis: the plain visit form used by General, Dentistry and unknown departments. */
@Component({
  selector: 'app-visit-summary-fields',
  standalone: true,
  imports: [ReactiveFormsModule],
  template: `
<div class="row g-3 mt-2" [formGroup]="form">
  <div class="col-12">
    <label class="form-label" for="vs-complaint">Chief complaint</label>
    <input id="vs-complaint" type="text" class="form-control" formControlName="chiefComplaint" placeholder="Brief reason for visit" />
  </div>
  <div class="col-12">
    <label class="form-label" for="vs-notes">Notes</label>
    <textarea id="vs-notes" rows="3" class="form-control" formControlName="notes" placeholder="Clinical notes"></textarea>
  </div>
  <div class="col-12">
    <label class="form-label" for="vs-diagnosis">Diagnosis</label>
    <input id="vs-diagnosis" type="text" class="form-control" formControlName="diagnosis" placeholder="Diagnosis if known" />
  </div>
</div>
`,
})
export class VisitSummaryFieldsComponent {
  @Input({ required: true }) form!: FormGroup;
}
