import { Component, Input, OnChanges, SimpleChanges } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormGroup, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { VisitClinicalV1 } from '../visit-clinical.models';

/**
 * Gynecology visit form with three tabs: report, colposcopy and spermiogram.
 * Edits the shared clinical draft object in place (two-way ngModel), plus the summary fields of the parent visit form.
 */
@Component({
  selector: 'app-visit-gynecology-form',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule],
  template: `
<ng-container [formGroup]="form">
<ul class="nav nav-tabs mt-3">
  <li class="nav-item">
    <button
      type="button"
      class="nav-link"
      [class.active]="gynTab === 'report'"
      (click)="gynTab = 'report'"
    >
      Doctor report
    </button>
  </li>
  <li class="nav-item">
    <button
      type="button"
      class="nav-link"
      [class.active]="gynTab === 'colposcopy'"
      (click)="gynTab = 'colposcopy'"
    >
      Colposcopy
    </button>
  </li>
  <li class="nav-item">
    <button
      type="button"
      class="nav-link"
      [class.active]="gynTab === 'spermiogram'"
      (click)="gynTab = 'spermiogram'"
    >
      Spermiogram
    </button>
  </li>
</ul>
<div class="tab-content border border-top-0 rounded-bottom p-3 mb-3">
  <ng-container *ngIf="gynTab === 'report'">
    <div class="row g-2">
      <div class="col-12"><h6 class="mb-2">Vitals</h6></div>
      <div class="col-md-4">
        <label class="form-label">Weight</label>
        <div class="input-group">
          <input
            type="number"
            step="0.01"
            class="form-control"
            [(ngModel)]="draft.vitals!.weightValue"
            name="gw"
            [ngModelOptions]="{ standalone: true }"
          />
          <select
            class="form-select"
            style="max-width: 5.5rem"
            [(ngModel)]="draft.vitals!.weightUnit"
            name="gwu"
            [ngModelOptions]="{ standalone: true }"
          >
            <option value="kg">kg</option>
            <option value="g">g</option>
          </select>
        </div>
      </div>
      <div class="col-md-4">
        <label class="form-label">Height (cm)</label>
        <input
          type="number"
          step="0.1"
          class="form-control"
          [(ngModel)]="draft.vitals!.heightCm"
          name="gh"
          [ngModelOptions]="{ standalone: true }"
        />
      </div>
      <div class="col-md-4">
        <label class="form-label">Temp (°C)</label>
        <input
          type="number"
          step="0.1"
          class="form-control"
          [(ngModel)]="draft.vitals!.temperatureC"
          name="gt"
          [ngModelOptions]="{ standalone: true }"
        />
      </div>
      <div class="col-md-4">
        <label class="form-label">SpO₂ (%)</label>
        <input
          type="number"
          class="form-control"
          [(ngModel)]="draft.vitals!.spo2"
          name="go2"
          [ngModelOptions]="{ standalone: true }"
        />
      </div>
      <div class="col-md-4">
        <label class="form-label">Pulse</label>
        <input
          type="number"
          class="form-control"
          [(ngModel)]="draft.vitals!.pulseBpm"
          name="gp"
          [ngModelOptions]="{ standalone: true }"
        />
      </div>
      <div class="col-md-4">
        <label class="form-label">BP sys / dia</label>
        <div class="input-group">
          <input
            type="number"
            class="form-control"
            [(ngModel)]="draft.vitals!.bloodPressureSystolic"
            name="gbs"
            [ngModelOptions]="{ standalone: true }"
          />
          <input
            type="number"
            class="form-control"
            [(ngModel)]="draft.vitals!.bloodPressureDiastolic"
            name="gbd"
            [ngModelOptions]="{ standalone: true }"
          />
        </div>
      </div>
    </div>
    <div class="row g-3 mt-2">
      <div class="col-12">
        <label class="form-label">Complaints</label>
        <textarea
          rows="2"
          class="form-control"
          [(ngModel)]="draft.complaintsHtml"
          name="gcomp"
          [ngModelOptions]="{ standalone: true }"
        ></textarea>
      </div>
      <div class="col-12">
        <label class="form-label">Examinations</label>
        <textarea
          rows="2"
          class="form-control"
          [(ngModel)]="draft.examinationsHtml"
          name="gex"
          [ngModelOptions]="{ standalone: true }"
        ></textarea>
      </div>
      <div class="col-12">
        <label class="form-label">Diagnoses</label>
        <textarea
          rows="2"
          class="form-control"
          [(ngModel)]="draft.diagnosesHtml"
          name="gdx"
          [ngModelOptions]="{ standalone: true }"
        ></textarea>
      </div>
      <div class="col-12">
        <label class="form-label">Therapies</label>
        <textarea
          rows="2"
          class="form-control"
          [(ngModel)]="draft.therapiesHtml"
          name="gth"
          [ngModelOptions]="{ standalone: true }"
        ></textarea>
      </div>
      <div class="col-12">
        <label class="form-label">Summary — chief complaint</label>
        <input type="text" class="form-control" formControlName="chiefComplaint" />
      </div>
      <div class="col-12">
        <label class="form-label">Summary — notes</label>
        <textarea rows="2" class="form-control" formControlName="notes"></textarea>
      </div>
      <div class="col-12">
        <label class="form-label">Summary — diagnosis</label>
        <input type="text" class="form-control" formControlName="diagnosis" />
      </div>
    </div>
  </ng-container>
  <ng-container *ngIf="gynTab === 'colposcopy'">
    <label class="form-label">Colposcopic report</label>
    <textarea
      rows="8"
      class="form-control"
      [(ngModel)]="draft.colposcopyHtml"
      name="gcol"
      [ngModelOptions]="{ standalone: true }"
    ></textarea>
  </ng-container>
  <ng-container *ngIf="gynTab === 'spermiogram'">
    <label class="form-label">Spermiogram</label>
    <textarea
      rows="8"
      class="form-control"
      [(ngModel)]="draft.spermiogramHtml"
      name="gsper"
      [ngModelOptions]="{ standalone: true }"
    ></textarea>
  </ng-container>
</div>
</ng-container>
`,
})
export class VisitGynecologyFormComponent implements OnChanges {
  /** The parent visit form (chief complaint, notes, diagnosis). */
  @Input({ required: true }) form!: FormGroup;
  /** Clinical data stored in Visit.clinicalDataJson; mutated in place. */
  @Input({ required: true }) draft!: VisitClinicalV1;

  gynTab: 'report' | 'colposcopy' | 'spermiogram' = 'report';

  ngOnChanges(changes: SimpleChanges): void {
    // A new draft means a new or different visit: start again on the report tab.
    if (changes['draft']) this.gynTab = 'report';
  }
}
