import { Component, DestroyRef, Input, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl } from '@angular/forms';
import { debounceTime } from 'rxjs';
import { AllergiesService, AllergyConflict, DrugInteraction, safetyReportFrom } from '../allergies/allergies.api';
import { AllergyWarningsComponent } from '../allergies/allergy-warnings.component';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { CommonModule } from '@angular/common';
import {
  FormArray,
  FormBuilder,
  FormGroup,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { VisitsService } from './visits.service';
import { VisitDto } from './visits.api';
import { PatientsService } from '../patients/patients.service';
import { PatientDto } from '../patients/patients.api';
import { PharmacyService } from '../pharmacy/pharmacy.service';
import { ProductListDto } from '../pharmacy/pharmacy.api';
import { VisitPrescriptionService } from './visit-prescription.service';
import { ClinicalFavoritesService, FavoriteDto, FavoriteKind } from './clinical-favorites.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import {
  PrescriptionDto,
  PrescriptionListItemDto,
} from './visit-prescription.api';

@Component({
    selector: 'app-visit-prescription-page',
    imports: [CommonModule, ReactiveFormsModule, RouterLink, AllergyWarningsComponent, TranslatePipe],
    templateUrl: './visit-prescription.page.html',
    styleUrl: './visit-prescription.page.scss'
})
export class VisitPrescriptionPage implements OnInit {
  /** Set when shown inside the visit screen instead of on its own page. */
  @Input() embeddedVisitId: number | null = null;
  savedMessage = '';
  visitId!: number;
  visit: VisitDto | null = null;
  patient: PatientDto | null = null;

  products: ProductListDto[] = [];

  loading = false;
  saving = false;
  error = '';

  // History for this patient
  history: PrescriptionListItemDto[] = [];
  historyLoading = false;
  historySelected: PrescriptionListItemDto | null = null;
  historySelectedDetails: PrescriptionDto | null = null;

  readonly form = this.fb.group({
    notes: [''],
    items: this.fb.array<FormGroup>([]),
  });

  get itemsArray(): FormArray<FormGroup> {
    return this.form.get('items') as FormArray<FormGroup>;
  }

  /** Allergy warnings for the medicines in the form (checked while typing, and again by the server on save). */
  allergyConflicts: AllergyConflict[] = [];
  /** Interactions within the prescription and with what the patient already takes. */
  interactions: DrugInteraction[] = [];
  /** The prescription being edited, so it is not compared with itself. */
  private prescriptionId: number | null = null;
  readonly allergyReason = new FormControl('', { nonNullable: true });
  private readonly allergies = inject(AllergiesService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly i18n = inject(I18nService);
  private readonly favorites = inject(ClinicalFavoritesService);

  /** Pinned medicines first, then the ones this clinician prescribes most (with their usual dosing). */
  medicineFavorites: FavoriteDto[] = [];

  constructor(
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly fb: FormBuilder,
    private readonly visitsService: VisitsService,
    private readonly patientsService: PatientsService,
    private readonly pharmacyService: PharmacyService,
    private readonly prescriptions: VisitPrescriptionService,
  ) {}

  ngOnInit(): void {
    this.form.valueChanges.pipe(debounceTime(400), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.checkAllergies());
    const idParam = this.embeddedVisitId ? String(this.embeddedVisitId) : this.route.snapshot.paramMap.get('id');
    if (!idParam) {
      this.router.navigate(['/visits']);
      return;
    }
    this.visitId = Number(idParam);
    if (!this.visitId || Number.isNaN(this.visitId)) {
      this.router.navigate(['/visits']);
      return;
    }
    this.loadLookups();
    this.loadData();
    this.loadFavorites();
  }

  private loadLookups(): void {
    this.pharmacyService
      .getProducts({
        page: 1,
        pageSize: 500,
        search: null,
        isActive: true,
        sortBy: 'name',
        sortDescending: false,
      })
      .subscribe({
        next: (res) => {
          this.products = res.items ?? [];
        },
      });
  }

  private loadData(): void {
    this.loading = true;
    this.error = '';

    this.visitsService.getVisit(this.visitId).subscribe({
      next: (v) => {
        this.visit = v;
        this.patientsService.getPatient(v.patientId).subscribe({
          next: (p) => (this.patient = p),
        });
        this.loadHistory(v.patientId);
      },
    });

    this.prescriptions.getByVisit(this.visitId).subscribe({
      next: (p) => {
        this.loading = false;
        this.itemsArray.clear();
        this.prescriptionId = p?.id ?? null;
        if (p) {
          this.form.patchValue({
            notes: p.notes ?? '',
          });
          p.items.forEach((i) =>
            this.itemsArray.push(
              this.buildItemGroup({
                productId: i.productId,
                dosage: i.dosage ?? '',
                frequency: i.frequency ?? '',
                duration: i.duration ?? '',
                quantity: i.quantity,
                instructions: i.instructions ?? '',
              }),
            ),
          );
        } else {
          this.addItemRow();
        }
      },
      error: (err) => {
        this.loading = false;
        this.error =
          err?.error?.message ??
          err?.message ??
          'Failed to load prescription.';
        this.addItemRow();
      },
    });
  }

  private loadHistory(patientId: number): void {
    this.historyLoading = true;
    this.prescriptions
      .getList({
        page: 1,
        pageSize: 20,
        patientId,
        doctorId: null,
        status: null,
        from: null,
        to: null,
        search: null,
      })
      .subscribe({
        next: (res) => {
          this.historyLoading = false;
          this.history =
            res.items?.filter((x) => x.visitId !== this.visitId) ?? [];
        },
        error: () => {
          this.historyLoading = false;
          this.history = [];
        },
      });
  }

  openHistoryPrescription(p: PrescriptionListItemDto): void {
    this.historySelected = p;
    this.historySelectedDetails = null;
    this.prescriptions.getByVisit(p.visitId).subscribe({
      next: (dto) => (this.historySelectedDetails = dto),
      error: () => (this.historySelectedDetails = null),
    });
  }

  closeHistoryModal(): void {
    this.historySelected = null;
    this.historySelectedDetails = null;
  }

  private buildItemGroup(data?: {
    productId: number | null;
    dosage: string;
    frequency: string;
    duration: string;
    quantity: number;
    instructions: string;
  }): FormGroup {
    return this.fb.group({
      productId: [data?.productId ?? null, Validators.required],
      dosage: [data?.dosage ?? ''],
      frequency: [data?.frequency ?? ''],
      duration: [data?.duration ?? ''],
      quantity: [data?.quantity ?? 1, [Validators.required, Validators.min(1)]],
      instructions: [data?.instructions ?? ''],
    });
  }

  private loadFavorites(): void {
    this.favorites.mine().subscribe({
      next: (f) => (this.medicineFavorites = f.medicines),
      error: () => (this.medicineFavorites = []),
    });
  }

  favoriteHint(f: FavoriteDto): string {
    const dosing = [f.dosage, f.frequency, f.duration].filter(Boolean).join(' · ');
    const uses = f.uses ? `${this.i18n.t('visits.quickFill.usedTimes')}: ${f.uses}` : '';
    return [f.label, dosing, uses].filter(Boolean).join(' — ');
  }

  isMedicinePinned(productId: number | null): boolean {
    return !!productId && this.medicineFavorites.some((f) => f.pinned && f.productId === productId);
  }

  /** Fills the first empty line, or adds one, with the medicine and its usual dosing. */
  useMedicine(f: FavoriteDto): void {
    if (!f.productId) return;
    const values = {
      productId: f.productId,
      dosage: f.dosage ?? '',
      frequency: f.frequency ?? '',
      duration: f.duration ?? '',
      quantity: f.quantity ?? 1,
      instructions: f.instructions ?? '',
    };
    const empty = this.itemsArray.controls.find((g) => !g.value.productId);
    if (empty) empty.patchValue(values);
    else this.itemsArray.push(this.buildItemGroup(values));
    this.form.markAsDirty();
  }

  /** Pins the line's medicine with the dosing written on it; when already pinned, unpins it unless the dosing changed. */
  pinRow(index: number): void {
    const v = this.itemsArray.at(index).value;
    if (!v.productId) return;
    const pinned = this.medicineFavorites.find((f) => f.pinned && f.productId === v.productId);
    const same = pinned && (pinned.dosage ?? '') === (v.dosage ?? '') && (pinned.frequency ?? '') === (v.frequency ?? '')
      && (pinned.duration ?? '') === (v.duration ?? '') && (pinned.quantity ?? null) === (Number(v.quantity) || null)
      && (pinned.instructions ?? '') === (v.instructions ?? '');
    const req = same && pinned?.id
      ? this.favorites.unpin(pinned.id)
      : this.favorites.pin({
          kind: FavoriteKind.Medicine,
          productId: Number(v.productId),
          dosage: v.dosage || null,
          frequency: v.frequency || null,
          duration: v.duration || null,
          quantity: Number(v.quantity) || null,
          instructions: v.instructions || null,
        });
    req.subscribe({
      next: () => this.loadFavorites(),
      error: (e) => (this.error = apiErrorMessage(e, this.i18n.t('visits.quickFill.pinFailed'))),
    });
  }

  addItemRow(): void {
    this.itemsArray.push(this.buildItemGroup());
  }

  removeItemRow(index: number): void {
    this.itemsArray.removeAt(index);
  }

  private checkAllergies(): void {
    const patientId = this.visit?.patientId;
    const ids = [...new Set(this.itemsArray.controls.map((c) => Number(c.value?.productId)).filter((x) => x > 0))];
    if (!patientId || ids.length === 0) {
      this.allergyConflicts = [];
      this.interactions = [];
      return;
    }
    this.allergies.safetyCheck(patientId, ids, this.prescriptionId).subscribe({
      next: (r) => {
        this.allergyConflicts = r.allergyConflicts;
        this.interactions = r.interactions;
      },
      error: () => {},
    });
  }

  /** An allergy conflict or a major interaction needs the doctor's reason. */
  get needsReason(): boolean {
    return this.allergyConflicts.length > 0 || this.interactions.some((i) => i.needsReason);
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const v = this.form.value;
    const items =
      this.itemsArray.controls
        .map((ctrl) => ctrl.value as any)
        .filter((i) => i.productId && i.quantity && i.quantity > 0)
        .map((i) => ({
          productId: Number(i.productId),
          dosage: i.dosage || null,
          frequency: i.frequency || null,
          duration: i.duration || null,
          quantity: Number(i.quantity),
          instructions: i.instructions || null,
        })) ?? [];

    if (this.needsReason && !this.allergyReason.value.trim()) {
      this.error = this.i18n.t('safety.reasonRequired');
      return;
    }

    this.saving = true;
    this.error = '';
    this.savedMessage = '';

    this.prescriptions
      .upsert({
        visitId: this.visitId,
        notes: v.notes || null,
        items,
        allergyOverrideReason: this.needsReason ? this.allergyReason.value.trim() : null,
      })
      .subscribe({
        next: () => {
          this.saving = false;
          if (this.embeddedVisitId) {
            this.savedMessage = this.i18n.t('rx.saved');
            return;
          }
          this.router.navigate(['/visits', this.visitId]);
        },
        error: (err) => {
          this.saving = false;
          const report = safetyReportFrom(err);
          if (report) {
            // The server found something the live check missed: show it and ask for a reason.
            this.allergyConflicts = report.allergyConflicts;
            this.interactions = report.interactions;
            this.error = err?.error?.message ?? '';
            return;
          }
          this.error =
            err?.error?.message ??
            err?.message ??
            'Failed to save prescription.';
        },
      });
  }
}

