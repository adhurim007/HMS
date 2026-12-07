import { FeedbackService } from '../../shared/ui/feedback.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { FIELD_ERRORS, applyServerErrors, notBlankValidator, notFutureValidator, phoneValidator } from '../../shared/forms/field-errors';
import { AvatarComponent, PageHeaderComponent } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, ValidatorFn, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { BarcodeScanComponent } from '../../shared/barcode-scan.component';
import { PatientsService } from './patients.service';
import { PatientDto } from './patients.api';
import { PossibleDuplicatesComponent } from './duplicates/possible-duplicates.component';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { AuthService } from '../../core/services/auth.service';

const mrnValidator: ValidatorFn = (c) => (!c.value || /^[A-Za-z0-9\-/.]+$/.test(String(c.value).trim()) ? null : { mrn: 'validation.mrn' });

@Component({
    selector: 'app-patients-page',
    imports: [CommonModule, ReactiveFormsModule, FIELD_ERRORS, RouterLink, PossibleDuplicatesComponent, TranslatePipe, BarcodeScanComponent, PageHeaderComponent, AvatarComponent],
    templateUrl: './patients.page.html',
    styleUrl: './patients.page.scss'
})
export class PatientsPage implements OnInit {
  readonly bloodGroups = ['A+', 'A-', 'B+', 'B-', 'AB+', 'AB-', 'O+', 'O-'];
  patients: PatientDto[] = [];
  totalCount = 0;
  pageNumber = 1;
  pageSize = 10;
  search = '';
  sortBy: string | null = null;
  sortDesc = false;
  loading = false;

  genders = [
    { value: 0, label: tr('ui.unknown') },
    { value: 1, label: tr('ui.male') },
    { value: 2, label: tr('ui.female') },
  ];

  private readonly feedback = inject(FeedbackService);
  saving = false;
  editingId: number | null = null;
  readonly canBill = this.auth.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Finance');
  readonly canDelete = this.auth.hasAnyRole('HospitalAdmin', 'Manager');
  readonly canManageDuplicates = ['SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r));
  showForm = false;

  readonly form = this.fb.group({
    medicalRecordNumber: ['', [Validators.required, Validators.maxLength(50), mrnValidator]],
    fullName: ['', [Validators.required, notBlankValidator, Validators.minLength(2), Validators.maxLength(200)]],
    dateOfBirth: ['', notFutureValidator],
    gender: [1, Validators.required],
    phone: ['', phoneValidator],
    email: ['', [Validators.email, Validators.maxLength(200)]],
    address: ['', Validators.maxLength(500)],
    bloodGroup: [''],
    chronicConditions: ['', Validators.maxLength(2000)],
    allergies: ['', Validators.maxLength(2000)],
    parentGuardianName: [''],
    pediatricMtl: ['' as string | number, [Validators.min(0.01), Validators.max(500)]],
    pediatricGjtl: ['' as string | number, [Validators.min(0.01), Validators.max(500)]],
    pediatricPkl: ['' as string | number, [Validators.min(0.01), Validators.max(500)]],
    priorLiveBirth: [null as boolean | null],
    priorAbortion: [null as boolean | null],
  });

  constructor(
    private readonly patientsService: PatientsService,
    private readonly fb: FormBuilder,
    private readonly auth: AuthService,
    private readonly router: Router,
  ) {}

  scanError = '';

  /** A scanned patient card (QR or barcode of the record number) opens the patient directly. */
  onScanned(code: string): void {
    const mrn = code.trim();
    this.scanError = '';
    if (!mrn) return;
    this.patientsService.getPatientByMrn(mrn).subscribe({
      next: (p) => this.router.navigate(['/patients', p.id, 'card']),
      error: () => { this.scanError = mrn; },
    });
  }

  readonly math = Math;

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading = true;
    this.patientsService
      .getPatients({
        pageNumber: this.pageNumber,
        pageSize: this.pageSize,
        sortBy: this.sortBy,
        sortDesc: this.sortDesc,
        search: this.search || null,
      })
      .subscribe({
        next: (res) => {
          this.loading = false;
          this.patients = res.items;
          this.totalCount = res.totalCount;
        },
        error: () => {
          this.loading = false;
        },
      });
  }

  onSearchChange(value: string): void {
    this.search = value;
    this.pageNumber = 1;
    this.load();
  }

  changePage(delta: number): void {
    const next = this.pageNumber + delta;
    if (next < 1) return;
    const maxPage = Math.max(1, Math.ceil(this.totalCount / this.pageSize));
    if (next > maxPage) return;
    this.pageNumber = next;
    this.load();
  }

  changePageSize(size: number): void {
    this.pageSize = size;
    this.pageNumber = 1;
    this.load();
  }

  sort(column: string): void {
    if (this.sortBy === column) {
      this.sortDesc = !this.sortDesc;
    } else {
      this.sortBy = column;
      this.sortDesc = false;
    }
    this.load();
  }

  openCreate(): void {
    this.editingId = null;
    this.form.reset({
      medicalRecordNumber: '',
      fullName: '',
      dateOfBirth: '',
      gender: 1,
      phone: '',
      email: '',
      address: '',
      bloodGroup: '',
      chronicConditions: '',
      allergies: '',
      parentGuardianName: '',
      pediatricMtl: '',
      pediatricGjtl: '',
      pediatricPkl: '',
      priorLiveBirth: null,
      priorAbortion: null,
    });
    this.showForm = true;
  }

  openEdit(patient: PatientDto): void {
    this.editingId = patient.id;
    this.form.reset({
      medicalRecordNumber: patient.medicalRecordNumber,
      fullName: patient.fullName,
      dateOfBirth: patient.dateOfBirth
        ? patient.dateOfBirth.substring(0, 10)
        : '',
      gender: typeof patient.gender === 'number' ? patient.gender : 1,
      phone: patient.phone ?? '',
      email: patient.email ?? '',
      address: patient.address ?? '',
      bloodGroup: this.normalizeBloodGroup(patient.bloodGroup),
      chronicConditions: patient.chronicConditions ?? '',
      allergies: patient.allergies ?? '',
      parentGuardianName: patient.parentGuardianName ?? '',
      pediatricMtl: patient.pediatricMtl ?? '',
      pediatricGjtl: patient.pediatricGjtl ?? '',
      pediatricPkl: patient.pediatricPkl ?? '',
      priorLiveBirth: patient.priorLiveBirth ?? null,
      priorAbortion: patient.priorAbortion ?? null,
    });
    this.showForm = true;
  }

  cancelForm(): void {
    this.showForm = false;
  }

  submit(): void {
    if (this.saving) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.value;
    const numOrNull = (v: string | number | null | undefined) => {
      if (v === '' || v === null || v === undefined) return null;
      const n = Number(v);
      return Number.isFinite(n) ? n : null;
    };

    const payload = {
      medicalRecordNumber: value.medicalRecordNumber!,
      fullName: value.fullName!,
      dateOfBirth: value.dateOfBirth || null,
      gender: Number(value.gender),
      phone: value.phone || null,
      email: value.email || null,
      address: value.address || null,
      bloodGroup: value.bloodGroup || null,
      chronicConditions: value.chronicConditions || null,
      allergies: value.allergies || null,
      parentGuardianName: value.parentGuardianName?.trim() || null,
      pediatricMtl: numOrNull(value.pediatricMtl),
      pediatricGjtl: numOrNull(value.pediatricGjtl),
      pediatricPkl: numOrNull(value.pediatricPkl),
      priorLiveBirth: value.priorLiveBirth ?? null,
      priorAbortion: value.priorAbortion ?? null,
    };

    this.saving = true;
    if (this.editingId == null) {
      this.patientsService.createPatient(payload).subscribe({
        next: () => this.saved(),
        error: (err) => this.saveFailed(err),
      });
    } else {
      this.patientsService
        .updatePatient(this.editingId, {
          fullName: payload.fullName,
          dateOfBirth: payload.dateOfBirth,
          gender: payload.gender,
          phone: payload.phone,
          email: payload.email,
          address: payload.address,
          bloodGroup: payload.bloodGroup,
          chronicConditions: payload.chronicConditions,
          allergies: payload.allergies,
          parentGuardianName: payload.parentGuardianName,
          pediatricMtl: payload.pediatricMtl,
          pediatricGjtl: payload.pediatricGjtl,
          pediatricPkl: payload.pediatricPkl,
          priorLiveBirth: payload.priorLiveBirth,
          priorAbortion: payload.priorAbortion,
        })
        .subscribe({
          next: () => this.saved(),
          error: (err) => this.saveFailed(err),
        });
    }
  }

  private saved(): void {
    this.saving = false;
    this.showForm = false;
    this.feedback.success(tr('validation.saved'));
    this.load();
  }

  private saveFailed(err: unknown): void {
    this.saving = false;
    applyServerErrors(this.form, err);
    this.feedback.error(apiErrorMessage(err));
  }

  age(dateOfBirth: string): number {
    const b = new Date(dateOfBirth);
    const n = new Date();
    const y = n.getFullYear() - b.getFullYear();
    return n.getMonth() < b.getMonth() || (n.getMonth() === b.getMonth() && n.getDate() < b.getDate()) ? y - 1 : y;
  }

  delete(patient: PatientDto): void {
    if (!confirm(tr('ui.deletePatientName', { name: patient.fullName }))) return;
    this.patientsService.deletePatient(patient.id).subscribe({
      next: () => this.load(),
    });
  }

  /** Maps legacy free-text values ("0 rh+", "a+") to the select options. */
  private normalizeBloodGroup(value: string | null | undefined): string {
    if (!value) return '';
    let v = value.trim().toUpperCase().replace(/\s+/g, '').replace('RH', '');
    if (v.startsWith('0')) v = 'O' + v.slice(1);
    return this.bloodGroups.includes(v) ? v : '';
  }
}
