import { ChangeDetectorRef, Component, EventEmitter, Input, OnChanges, OnDestroy, Output, SimpleChanges, inject } from '@angular/core';
import { Subscription } from 'rxjs';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PatientsService } from '../features/patients/patients.service';
import { PatientDto } from '../features/patients/patients.api';
import { I18nService } from '../core/i18n/i18n.service';
import { TranslatePipe } from '../core/i18n/translate.pipe';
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
    imports: [CommonModule, FormsModule, TranslatePipe],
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
    <div class="small text-muted mt-1" *ngIf="loading">{{ 'common.loading' | t }}</div>

    <div class="small text-danger mt-1" *ngIf="searchError">{{ searchError }}</div>

    <div class="mt-2" *ngIf="results.length > 0">
      <div class="list-group">
        <button type="button" class="list-group-item list-group-item-action" *ngFor="let p of results" (click)="select(p)">
          {{ p.fullName }} ({{ p.medicalRecordNumber }})
        </button>
      </div>
    </div>

    <div class="mt-2" *ngIf="showCreate">
      <div class="text-muted small mb-1">{{ 'picker.notFound' | t }}</div>
      <div class="row g-2">
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-mrn'">{{ 'ui.mrn' | t }}</label>
          <input [id]="uid + '-mrn'" type="text" class="form-control form-control-sm" [(ngModel)]="newMrn" [ngModelOptions]="{ standalone: true }" />
        </div>
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-name'">{{ 'picker.fullName' | t }}</label>
          <input [id]="uid + '-name'" type="text" class="form-control form-control-sm" [(ngModel)]="newFullName" [ngModelOptions]="{ standalone: true }" />
        </div>
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-gender'">{{ 'picker.gender' | t }}</label>
          <select [id]="uid + '-gender'" class="form-select form-select-sm" [(ngModel)]="newGender" [ngModelOptions]="{ standalone: true }">
            <option *ngFor="let g of genders" [ngValue]="g.value">{{ g.label | t }}</option>
          </select>
        </div>
        <div class="col-md-6">
          <label class="form-label form-label-sm" [for]="uid + '-phone'">{{ 'picker.phone' | t }}</label>
          <input [id]="uid + '-phone'" type="text" class="form-control form-control-sm" [(ngModel)]="newPhone" [ngModelOptions]="{ standalone: true }" />
        </div>
        <div class="col-12 text-danger small" *ngIf="createError">{{ createError }}</div>
        <div class="col-12 d-flex justify-content-end">
          <button type="button" class="btn btn-primary btn-sm" [disabled]="creating" (click)="create()">
            {{ (creating ? 'common.loading' : 'picker.add') | t }}
          </button>
        </div>
      </div>
    </div>
  `
})
export class PatientPickerComponent implements OnChanges, OnDestroy {
  private static seq = 0;
  private readonly patients = inject(PatientsService);
  private readonly i18n = inject(I18nService);
  /** Hosts may be OnPush: answers that arrive later must ask for a redraw. */
  private readonly cdr = inject(ChangeDetectorRef);

  @Input() text = '';
  @Input() placeholder = 'Search by name or MRN';
  @Output() readonly textChange = new EventEmitter<string>();
  @Output() readonly picked = new EventEmitter<PatientDto>();
  @Output() readonly cleared = new EventEmitter<void>();

  readonly uid = `pp${++PatientPickerComponent.seq}`;
  readonly genders = [
    { value: 0, label: 'picker.unknown' },
    { value: 1, label: 'picker.male' },
    { value: 2, label: 'picker.female' },
  ];

  loading = false;
  searchError = '';
  results: PatientDto[] = [];
  showCreate = false;
  creating = false;
  createError = '';
  newMrn = '';
  newFullName = '';
  newGender = 0;
  newPhone = '';

  private typed: string | null = null;
  private request: Subscription | null = null;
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
      this.request = this.patients
        .getPatients({ pageNumber: 1, pageSize: 10, sortBy: 'mrn', sortDesc: false, search: normalizePatientSearch(term) })
        .subscribe({
          next: (res) => {
            this.loading = false;
            this.results = res.items ?? [];
            if (this.results.length === 0) this.openCreate(term);
            this.cdr.markForCheck();
          },
          // A failed search does not mean the patient is new: offering to register them would make duplicates.
          error: (err) => {
            this.loading = false;
            this.searchError = apiErrorMessage(err);
            this.cdr.markForCheck();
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
      this.createError = this.i18n.t('picker.required');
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
          this.cdr.markForCheck();
        },
        error: (err) => {
          this.creating = false;
          this.createError = apiErrorMessage(err);
          this.cdr.markForCheck();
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
    const isName = /\p{L}{2}/u.test(term);
    this.newMrn = isName ? '' : term;
    this.newFullName = isName ? term : '';
    this.newGender = 0;
    this.newPhone = '';
    this.createError = '';
  }

  private closePanels(): void {
    this.clearTimer();
    this.loading = false;
    this.searchError = '';
    this.results = [];
    this.showCreate = false;
    this.createError = '';
  }

  private clearTimer(): void {
    // An answer to an older search must not replace the newer one.
    this.request?.unsubscribe();
    this.request = null;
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
