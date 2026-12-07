import { PageHeaderComponent, StatCardComponent } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable, Subject, catchError, debounceTime, distinctUntilChanged, interval, map, of, switchMap } from 'rxjs';
import {
  BedBoardBedDto,
  BedBoardDto,
  BedBoardWardDto,
  BedStatus,
  DischargeDisposition,
  InpatientService,
  NEWS2_META,
  News2Risk,
} from './inpatient.api';
import { PatientsService } from '../patients/patients.service';
import { PatientDto } from '../patients/patients.api';
import { DoctorsService } from '../doctors/doctors.service';
import { DoctorDto } from '../doctors/doctors.api';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { Icd10PickerComponent } from '../../shared/icd10-picker.component';

type Dialog =
  | { kind: 'admit'; bed: BedBoardBedDto; ward: BedBoardWardDto }
  | { kind: 'occupied'; bed: BedBoardBedDto; ward: BedBoardWardDto }
  | { kind: 'bed'; bed: BedBoardBedDto; ward: BedBoardWardDto }
  | { kind: 'ward' }
  | { kind: 'beds'; ward: BedBoardWardDto };

/**
 * Inpatient bed board: every ward and bed at a glance (free / occupied / cleaning / out of service),
 * the patient in each bed with length of stay and latest NEWS2, and one-click admit, transfer and discharge.
 */
@Component({
    selector: 'app-inpatient-page',
    imports: [CommonModule, FormsModule, RouterLink, Icd10PickerComponent, TranslatePipe, PageHeaderComponent, StatCardComponent],
    templateUrl: './inpatient.page.html',
    styleUrl: './inpatient.page.scss',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class InpatientPage implements OnInit {
  private readonly service = inject(InpatientService);
  private readonly patients = inject(PatientsService);
  private readonly doctorsService = inject(DoctorsService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly BedStatus = BedStatus;
  readonly Disposition = DischargeDisposition;
  readonly news2Meta = NEWS2_META;
  readonly dispositions = [
    { value: DischargeDisposition.Home, label: tr('ui.home') },
    { value: DischargeDisposition.TransferredToOtherHospital, label: tr('ui.transferredToAnotherHospital') },
    { value: DischargeDisposition.AgainstMedicalAdvice, label: tr('ui.leftAgainstMedicalAdvice') },
    { value: DischargeDisposition.Deceased, label: tr('ui.deceased') },
  ];

  readonly board = signal<BedBoardDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly dialog = signal<Dialog | null>(null);
  readonly filter = signal<'all' | 'free' | 'risk'>('all');
  readonly doctors = signal<DoctorDto[]>([]);

  readonly isWardAdmin = ['SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r));
  readonly canDischarge = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor'].some((r) => this.auth.hasRole(r));

  // Admit form
  readonly patientSearch = signal('');
  readonly patientResults = signal<PatientDto[]>([]);
  readonly selectedPatient = signal<PatientDto | null>(null);
  private readonly terms$ = new Subject<string>();
  admitDoctorId: number | null = null;
  admitReason = '';
  admitDiagnosis = '';
  admitDiagnosisCode: string | null = null;

  // Occupied-bed actions
  transferBedId: number | null = null;
  transferReason = '';
  dischargeDisposition = DischargeDisposition.Home;
  dischargeSummary = '';
  createStayInvoice = true;
  dischargeDiagnosis = '';
  dischargeDiagnosisCode: string | null = null;
  followUp = '';

  // Ward admin
  wardName = '';
  wardCode = '';
  wardFloor = '';
  wardRate = 0;
  bedsPrefix = '';
  bedsStart = 1;
  bedsCount = 4;

  readonly freeBeds = computed(() =>
    (this.board()?.wards ?? []).flatMap((w) =>
      w.beds.filter((b) => b.status === BedStatus.Available).map((b) => ({ id: b.id, label: `${w.name} · ${b.code}` })),
    ),
  );

  readonly visibleWards = computed(() => {
    const f = this.filter();
    return (this.board()?.wards ?? []).map((w) => ({
      ...w,
      beds: w.beds.filter((b) =>
        f === 'free'
          ? b.status === BedStatus.Available
          : f === 'risk'
            ? (b.occupant?.latestNews2Risk ?? -1) >= News2Risk.LowMedium
            : true,
      ),
    }));
  });

  ngOnInit(): void {
    this.refresh();
    interval(30_000).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.refresh(true));

    this.doctorsService
      .getDoctors({ pageNumber: 1, pageSize: 200, isActive: true })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((r) => this.doctors.set((r as any).items ?? (r as any).Items ?? []));

    this.terms$
      .pipe(
        map((t) => t.trim()),
        debounceTime(250),
        distinctUntilChanged(),
        switchMap((t) =>
          t.length < 2
            ? of([] as PatientDto[])
            : this.patients.getPatients({ pageNumber: 1, pageSize: 8, search: t }).pipe(
                map((r) => (r as any).items ?? (r as any).Items ?? []),
                catchError(() => of([] as PatientDto[])),
              ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((list) => this.patientResults.set(list));
  }

  refresh(silent = false): void {
    this.service
      .board()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (b) => this.board.set(b),
        error: (err) => {
          if (!silent) this.error.set(apiErrorMessage(err));
        },
      });
  }

  openBed(ward: BedBoardWardDto, bed: BedBoardBedDto): void {
    this.error.set(null);
    if (bed.status === BedStatus.Occupied && bed.occupant) {
      this.transferBedId = null;
      this.transferReason = '';
      this.dischargeDisposition = DischargeDisposition.Home;
      this.dischargeSummary = '';
      this.createStayInvoice = ward.dailyRate > 0;
      this.dischargeDiagnosis = bed.occupant.diagnosis ?? '';
      this.dischargeDiagnosisCode = null;
      this.followUp = '';
      this.dialog.set({ kind: 'occupied', bed, ward });
    } else if (bed.status === BedStatus.Available) {
      this.selectedPatient.set(null);
      this.patientSearch.set('');
      this.patientResults.set([]);
      this.admitDoctorId = null;
      this.admitReason = '';
      this.admitDiagnosis = '';
      this.admitDiagnosisCode = null;
      this.dialog.set({ kind: 'admit', bed, ward });
    } else {
      this.dialog.set({ kind: 'bed', bed, ward });
    }
  }

  onPatientSearch(value: string): void {
    this.patientSearch.set(value);
    this.selectedPatient.set(null);
    this.terms$.next(value);
  }

  pickPatient(p: PatientDto): void {
    this.selectedPatient.set(p);
    this.patientSearch.set(`${p.fullName} (MRN ${p.medicalRecordNumber})`);
    this.patientResults.set([]);
  }

  admit(): void {
    const d = this.dialog();
    const p = this.selectedPatient();
    if (d?.kind !== 'admit' || !p) return;
    this.run(
      this.service.admit({
        patientId: p.id,
        bedId: d.bed.id,
        attendingDoctorId: this.admitDoctorId,
        reason: this.admitReason || null,
        diagnosis: this.admitDiagnosis || null,
        diagnosisCode: this.admitDiagnosisCode,
      }),
    );
  }

  transfer(): void {
    const d = this.dialog();
    if (d?.kind !== 'occupied' || !d.bed.occupant || !this.transferBedId) return;
    this.run(this.service.transfer(d.bed.occupant.admissionId, this.transferBedId, this.transferReason || null));
  }

  discharge(): void {
    const d = this.dialog();
    if (d?.kind !== 'occupied' || !d.bed.occupant) return;
    if (!confirm(tr('ui.dischargeName', { name: d.bed.occupant.patientName }))) return;
    this.run(
      this.service.discharge(d.bed.occupant.admissionId, this.dischargeDisposition, this.dischargeSummary || null, this.createStayInvoice, {
        dischargeDiagnosis: this.dischargeDiagnosis || null,
        dischargeDiagnosisCode: this.dischargeDiagnosisCode,
        followUpInstructions: this.followUp || null,
      }),
    );
  }

  /** Picking an ICD-10 code fills an empty diagnosis text with the code's title. */
  onAdmitIcd(code: { code: string; title: string } | null): void {
    if (code && !this.admitDiagnosis.trim()) this.admitDiagnosis = code.title;
  }

  onDischargeIcd(code: { code: string; title: string } | null): void {
    if (code && !this.dischargeDiagnosis.trim()) this.dischargeDiagnosis = code.title;
  }

  setStatus(bed: BedBoardBedDto, status: BedStatus): void {
    this.run(this.service.setBedStatus(bed.id, status));
  }

  openWardDialog(): void {
    this.wardName = '';
    this.wardCode = '';
    this.wardFloor = '';
    this.wardRate = 0;
    this.dialog.set({ kind: 'ward' });
  }

  createWard(): void {
    if (!this.wardName.trim()) return;
    this.run(
      this.service.createWard({
        name: this.wardName,
        code: this.wardCode || null,
        floor: this.wardFloor || null,
        dailyRate: Number(this.wardRate) || 0,
      }),
    );
  }

  openBedsDialog(ward: BedBoardWardDto): void {
    this.bedsPrefix = ward.code ? `${ward.code}-` : '';
    this.bedsStart = ward.beds.length + 1;
    this.bedsCount = 4;
    this.dialog.set({ kind: 'beds', ward });
  }

  addBeds(): void {
    const d = this.dialog();
    if (d?.kind !== 'beds') return;
    this.run(this.service.addBeds(d.ward.id, this.bedsPrefix, Number(this.bedsStart), Number(this.bedsCount)));
  }

  close(): void {
    this.dialog.set(null);
  }

  bedClass(bed: BedBoardBedDto): string {
    const risk = bed.occupant?.latestNews2Risk;
    if (bed.status === BedStatus.Occupied) {
      if (risk === News2Risk.High) return 'bed occupied risk-high';
      if (risk === News2Risk.Medium) return 'bed occupied risk-medium';
      return 'bed occupied';
    }
    return (
      {
        [BedStatus.Available]: 'bed available',
        [BedStatus.Cleaning]: 'bed cleaning',
        [BedStatus.OutOfService]: 'bed oos',
      } as Record<number, string>
    )[bed.status] ?? 'bed';
  }

  private run<T>(obs: Observable<T>): void {
    this.busy.set(true);
    this.error.set(null);
    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        this.dialog.set(null);
        this.refresh();
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }
}
