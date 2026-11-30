import { Component, EventEmitter, Input, OnChanges, OnDestroy, Output, SimpleChanges, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PatientsService } from '../features/patients/patients.service';
import { PatientDto } from '../features/patients/patients.api';
import { apiErrorMessage } from '../core/utils/api-error';

/**
 * Patient search box with live results and, when nothing matches, a quick "register new patient" form.
 *
 *   <app-patient-picker [(text)]="pickerText" (picked)="onPicked($event)" (cleared)="onCleared()" />
 *
 * `text` is two-way so the host can prefill it (e.g. "Name (MRN)" when editing) or clear it on reset.
 * `cleared` fires as soon as the user edits the text, so the host can drop the previously selected patient.
 */
@Component({
  selector: 'app-patient-picker',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <input
      type="text"
      class="form-control"
      [placeholder]="placeholder"
      [ngModel]="text"
      (ngModelChange)="onInput($event)"
      [ngModelOptions]="{ standalone: true }"
      [attr.aria-label]="placeholder"
      autocomplete="off"
    />
    <div class="small text-muted mt-1" *ngIf="loading">Searching...</div>

    <div class="mt-2" *ngIf="results.length > 0">
      <div class="list-group">
        <button type="button" class="list-group-item list-group-item-action" *ngFor="let p of results" (click)="select(p)">
          {{ p.fullName }} ({{ p.medicalRecordNumber }})
        </button>
      </div>
    </div>

    <div class="mt-2" *ngIf="showCreate">
      <div class="text-muted small mb-1">No patient found. Create new patient.</div>
      <div class="row g-2">
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-mrn'">MRN</label>
          <input [id]="uid + '-mrn'" type="text" class="form-control form-control-sm" [(ngModel)]="newMrn" [ngModelOptions]="{ standalone: true }" />
        </div>
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-name'">Full name</label>
          <input [id]="uid + '-name'" type="text" class="form-control form-control-sm" [(ngModel)]="newFullName" [ngModelOptions]="{ standalone: true }" />
        </div>
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-gender'">Gender</label>
          <select [id]="uid + '-gender'" class="form-select form-select-sm" [(ngModel)]="newGender" [ngModelOptions]="{ standalone: true }">
            <option *ngFor="let g of genders" [ngValue]="g.value">{{ g.label }}</option>
          </select>
        </div>
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-phone'">Phone</label>
          <input [id]="uid + '-phone'" type="text" class="form-control form-control-sm" [(ngModel)]="newPhone" placeholder="Optional" [ngModelOptions]="{ standalone: true }" />
        </div>
        <div class="col-12 text-danger small" *ngIf="createError">{{ createError }}</div>
        <div class="col-12 d-flex justify-content-end">
          <button type="button" class="btn btn-primary btn-sm" [disabled]="creating" (click)="create()">
            {{ creating ? 'Adding…' : 'Add patient' }}
          </button>
        </div>
      </div>
    </div>
  `,
})
export class PatientPickerComponent implements OnChanges, OnDestroy {
  private static seq = 0;
  private readonly patients = inject(PatientsService);

  @Input() text = '';
  @Input() placeholder = 'Search by name or MRN';
  @Output() readonly textChange = new EventEmitter<string>();
  @Output() readonly picked = new EventEmitter<PatientDto>();
  @Output() readonly cleared = new EventEmitter<void>();

  readonly uid = `pp${++PatientPickerComponent.seq}`;
  readonly genders = [
    { value: 0, label: 'Unknown' },
    { value: 1, label: 'Male' },
    { value: 2, label: 'Female' },
  ];

  loading = false;
  results: PatientDto[] = [];
  showCreate = false;
  creating = false;
  createError = '';
  newMrn = '';
  newFullName = '';
  newGender = 0;
  newPhone = '';

  private typed: string | null = null;
  private timer: ReturnType<typeof setTimeout> | null = null;

  ngOnChanges(changes: SimpleChanges): void {
    // Text set by the host (reset, edit prefill) rather than typed here: close any open results.
    if (changes['text'] && this.text !== this.typed) this.closePanels();
  }

  ngOnDestroy(): void {
    this.clearTimer();
  }

  onInput(value: string): void {
    this.typed = value;
    this.text = value;
    this.textChange.emit(value);
    this.cleared.emit();
    this.closePanels();

    const term = (value ?? '').trim();
    if (term.length < 2) return;
    this.loading = true;
    this.timer = setTimeout(() => {
      this.patients
        .getPatients({ pageNumber: 1, pageSize: 10, sortBy: 'mrn', sortDesc: false, search: normalizePatientSearch(term) })
        .subscribe({
          next: (res) => {
            this.loading = false;
            this.results = res.items ?? [];
            if (this.results.length === 0) this.openCreate(term);
          },
          error: () => {
            this.loading = false;
            this.openCreate(term);
          },
        });
    }, 300);
  }

  select(p: PatientDto): void {
    this.setText(`${p.fullName} (${p.medicalRecordNumber})`);
    this.closePanels();
    this.picked.emit(p);
  }

  create(): void {
    const mrn = this.newMrn.trim();
    const fullName = this.newFullName.trim();
    if (!mrn || !fullName) {
      this.createError = 'Medical record number and full name are required to create a patient.';
      return;
    }
    this.creating = true;
    this.createError = '';
    this.patients
      .createPatient({
        medicalRecordNumber: mrn,
        fullName,
        dateOfBirth: null,
        gender: Number(this.newGender),
        phone: this.newPhone.trim() || null,
        email: null,
        address: null,
        bloodGroup: null,
        chronicConditions: null,
        allergies: null,
        parentGuardianName: null,
        pediatricMtl: null,
        pediatricGjtl: null,
        pediatricPkl: null,
        priorLiveBirth: null,
        priorAbortion: null,
      })
      .subscribe({
        next: (p) => {
          this.creating = false;
          this.select(p);
        },
        error: (err) => {
          this.creating = false;
          this.createError = apiErrorMessage(err);
        },
      });
  }

  private setText(value: string): void {
    this.typed = value;
    this.text = value;
    this.textChange.emit(value);
  }

  private openCreate(term: string): void {
    this.showCreate = true;
    this.newMrn = term;
    this.newFullName = '';
    this.newGender = 0;
    this.newPhone = '';
    this.createError = '';
  }

  private closePanels(): void {
    this.clearTimer();
    this.loading = false;
    this.results = [];
    this.showCreate = false;
    this.createError = '';
  }

  private clearTimer(): void {
    if (this.timer) {
      clearTimeout(this.timer);
      this.timer = null;
    }
  }
}

/** Personal numbers are often typed with separators ("123-456 789"); names are left as they are. */
export function normalizePatientSearch(term: string): string {
  return /[a-zA-Z]/.test(term) ? term : term.replace(/[\s\-().\/]/g, '');
}
