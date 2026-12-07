import { tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable, interval } from 'rxjs';
import {
  AdministrationStatus,
  AdmissionDetailDto,
  InpatientService,
  MarDto,
  MarSlotDto,
  MedicationOrderDto,
  MedicationRoute,
  NEWS2_META,
  NursingNoteCategory,
  NursingNoteDto,
  ROUTE_LABELS,
} from './inpatient.api';
import { PatientVitalsComponent } from '../patients/patient-vitals.component';
import { PdfService } from '../../core/services/pdf.service';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';

type Tab = 'mar' | 'notes' | 'vitals' | 'history';

/**
 * Inpatient record: medication administration record (MAR), nursing notes, vital signs,
 * bed history and the discharge letter for one admission.
 */
@Component({
    selector: 'app-admission-page',
    imports: [CommonModule, FormsModule, RouterLink, PatientVitalsComponent, TranslatePipe],
    templateUrl: './admission.page.html',
    styleUrl: './admission.page.scss',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class AdmissionPage implements OnInit {
  private readonly service = inject(InpatientService);
  private readonly pdf = inject(PdfService);
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  readonly news2Meta = NEWS2_META;
  readonly routeLabels = ROUTE_LABELS;
  readonly routes = Object.values(MedicationRoute).filter((v): v is MedicationRoute => typeof v === 'number');
  readonly Status = AdministrationStatus;
  readonly categories = [
    { value: NursingNoteCategory.Observation, label: tr('ui.observation'), css: 'bg-info-subtle text-info' },
    { value: NursingNoteCategory.Care, label: tr('ui.care'), css: 'bg-success-subtle text-success' },
    { value: NursingNoteCategory.Handover, label: tr('ui.handover'), css: 'bg-primary-subtle text-primary' },
    { value: NursingNoteCategory.Incident, label: tr('ui.incident'), css: 'bg-danger-subtle text-danger' },
  ];

  readonly isDoctor = ['SuperAdmin', 'HospitalAdmin', 'Doctor'].some((r) => this.auth.hasRole(r));
  readonly canChart = ['SuperAdmin', 'HospitalAdmin', 'Doctor', 'Nurse'].some((r) => this.auth.hasRole(r));

  admissionId = 0;
  readonly detail = signal<AdmissionDetailDto | null>(null);
  readonly mar = signal<MarDto | null>(null);
  readonly notes = signal<NursingNoteDto[]>([]);
  readonly tab = signal<Tab>('mar');
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly marDate = signal<string>(this.isoDate(new Date()));

  readonly isOpen = computed(() => this.detail()?.admission.status === 0);
  readonly isToday = computed(() => this.marDate() === this.isoDate(new Date()));

  /** Slot being charted (Given / Refused / Held) with its reason. */
  readonly charting = signal<{ order: MedicationOrderDto; slot: MarSlotDto | null } | null>(null);
  chartNotes = '';

  // New order form
  readonly showOrderForm = signal(false);
  order = this.emptyOrder();

  // Note form
  noteCategory = NursingNoteCategory.Observation;
  noteText = '';

  ngOnInit(): void {
    this.admissionId = Number(this.route.snapshot.paramMap.get('id'));
    this.loadDetail();
    this.loadMar();
    this.loadNotes();
    interval(60_000).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.loadMar());
  }

  loadDetail(): void {
    this.service.admission(this.admissionId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (d) => this.detail.set(d),
      error: (err) => this.error.set(apiErrorMessage(err)),
    });
  }

  loadMar(): void {
    this.service.mar(this.admissionId, this.marDate()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (m) => this.mar.set(m),
      error: (err) => this.error.set(apiErrorMessage(err)),
    });
  }

  loadNotes(): void {
    this.service.notes(this.admissionId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((n) => this.notes.set(n));
  }

  shiftDay(days: number): void {
    const d = new Date(this.marDate());
    d.setDate(d.getDate() + days);
    this.marDate.set(this.isoDate(d));
    this.loadMar();
  }

  // ----- MAR -----

  slotClass(state: string): string {
    return (
      {
        Given: 'slot-given',
        Refused: 'slot-refused',
        Held: 'slot-held',
        Missed: 'slot-refused',
        Due: 'slot-due',
        Overdue: 'slot-overdue',
        Upcoming: 'slot-upcoming',
      } as Record<string, string>
    )[state] ?? 'slot-upcoming';
  }

  slotIcon(state: string): string {
    return (
      {
        Given: 'ri-check-line',
        Refused: 'ri-close-line',
        Held: 'ri-pause-line',
        Missed: 'ri-close-line',
        Due: 'ri-time-line',
        Overdue: 'ri-alarm-warning-line',
        Upcoming: 'ri-time-line',
      } as Record<string, string>
    )[state] ?? 'ri-time-line';
  }

  canChartSlot(slot: MarSlotDto): boolean {
    return this.canChart && this.isOpen() && (slot.state === 'Due' || slot.state === 'Overdue');
  }

  openChart(order: MedicationOrderDto, slot: MarSlotDto | null): void {
    this.chartNotes = '';
    this.error.set(null);
    this.charting.set({ order, slot });
  }

  record(status: AdministrationStatus): void {
    const c = this.charting();
    if (!c) return;
    this.run(this.service.administer(c.order.id, c.slot?.scheduledFor ?? null, status, this.chartNotes || null), () => {
      this.charting.set(null);
      this.loadMar();
    });
  }

  stop(order: MedicationOrderDto): void {
    const reason = prompt(`Stop ${order.drugName}? Reason (optional):`);
    if (reason === null) return;
    this.run(this.service.stopOrder(order.id, reason || null), () => this.loadMar());
  }

  saveOrder(): void {
    const o = this.order;
    this.run(
      this.service.createOrder(this.admissionId, {
        drugName: o.drugName,
        dose: o.dose,
        route: Number(o.route) as MedicationRoute,
        scheduleTimes: o.isPrn ? null : o.scheduleTimes,
        isPrn: o.isPrn,
        instructions: o.instructions || null,
      }),
      () => {
        this.order = this.emptyOrder();
        this.showOrderForm.set(false);
        this.loadMar();
      },
    );
  }

  applyFrequency(times: string): void {
    this.order.scheduleTimes = times;
    this.order.isPrn = false;
  }

  // ----- Notes -----

  addNote(): void {
    if (!this.noteText.trim()) return;
    this.run(this.service.addNote(this.admissionId, this.noteCategory, this.noteText), () => {
      this.noteText = '';
      this.loadNotes();
    });
  }

  categoryMeta(c: NursingNoteCategory) {
    return this.categories.find((x) => x.value === c) ?? this.categories[0];
  }

  // ----- Documents -----

  printDischargeLetter(): void {
    this.pdf.dischargeLetter(this.admissionId).subscribe({ error: (err) => this.error.set(apiErrorMessage(err)) });
  }

  private emptyOrder() {
    return { drugName: '', dose: '', route: MedicationRoute.Oral, scheduleTimes: '08:00,20:00', isPrn: false, instructions: '' };
  }

  private isoDate(d: Date): string {
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
  }

  private run<T>(obs: Observable<T>, done: () => void): void {
    this.busy.set(true);
    this.error.set(null);
    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        done();
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }
}
