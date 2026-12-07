import { ChangeDetectionStrategy, Component, DestroyRef, Input, OnChanges, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { NEWS2_META, News2Risk } from '../inpatient/inpatient.api';

interface VitalSigns {
  id: number;
  recordedAt: string;
  recordedByName?: string | null;
  respiratoryRate?: number | null;
  spO2?: number | null;
  onSupplementalOxygen: boolean;
  temperature?: number | null;
  systolicBp?: number | null;
  diastolicBp?: number | null;
  heartRate?: number | null;
  consciousness: number;
  weightKg?: number | null;
  heightCm?: number | null;
  bmi?: number | null;
  painScore?: number | null;
  bloodGlucose?: number | null;
  notes?: string | null;
  news2Score?: number | null;
  news2Risk?: News2Risk | null;
}

interface Chart {
  key: keyof VitalSigns;
  label: string;
  unit: string;
  points: string;
  last: number | null;
  min: number;
  max: number;
}

const EMPTY_FORM = {
  respiratoryRate: null as number | null,
  spO2: null as number | null,
  onSupplementalOxygen: false,
  temperature: null as number | null,
  systolicBp: null as number | null,
  diastolicBp: null as number | null,
  heartRate: null as number | null,
  consciousness: 0,
  weightKg: null as number | null,
  heightCm: null as number | null,
  painScore: null as number | null,
  bloodGlucose: null as number | null,
  notes: '',
};

/**
 * Vital signs for a patient: quick entry form with live NEWS2 preview, trend sparklines and history table.
 * NEWS2 thresholds mirror the server calculation (RCP 2017, SpO2 scale 1).
 */
@Component({
    selector: 'app-patient-vitals',
    imports: [CommonModule, FormsModule, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    templateUrl: './patient-vitals.component.html',
    styles: [
        `
      .spark { width: 100%; height: 46px; }
      .spark polyline { fill: none; stroke: var(--vz-primary, #405189); stroke-width: 2; vector-effect: non-scaling-stroke; }
      .vital-input { max-width: 110px; }
      .news-preview { min-width: 130px; }
    `,
    ]
})
export class PatientVitalsComponent implements OnChanges {
  @Input({ required: true }) patientId!: number;

  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly news2Meta = NEWS2_META;
  readonly consciousnessOptions = [
    { value: 0, label: 'vitals.alert' },
    { value: 1, label: 'vitals.confusion' },
    { value: 2, label: 'vitals.voice' },
    { value: 3, label: 'vitals.toPain' },
    { value: 4, label: 'vitals.unresponsive' },
  ];
  readonly canRecord = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse'].some((r) => this.auth.hasRole(r));

  readonly rows = signal<VitalSigns[]>([]);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly showForm = signal(false);
  form = { ...EMPTY_FORM };

  /** Small trend charts (oldest → newest) for the main parameters. */
  readonly charts = computed<Chart[]>(() => {
    const data = [...this.rows()].reverse();
    const defs: { key: keyof VitalSigns; label: string; unit: string }[] = [
      { key: 'news2Score', label: 'vitals.news2', unit: '' },
      { key: 'heartRate', label: 'vitals.chartHr', unit: 'bpm' },
      { key: 'systolicBp', label: 'vitals.chartBp', unit: 'mmHg' },
      { key: 'spO2', label: 'vitals.chartSpo2', unit: '%' },
      { key: 'temperature', label: 'vitals.chartTemp', unit: '°C' },
      { key: 'respiratoryRate', label: 'vitals.chartRr', unit: '/min' },
    ];
    return defs.map((d) => {
      const values = data.map((r) => r[d.key] as number | null | undefined).filter((v): v is number => typeof v === 'number');
      const min = values.length ? Math.min(...values) : 0;
      const max = values.length ? Math.max(...values) : 0;
      const span = max - min || 1;
      const points = values
        .map((v, i) => `${values.length === 1 ? 50 : (i / (values.length - 1)) * 100},${40 - ((v - min) / span) * 36 - 2}`)
        .join(' ');
      return { ...d, points, last: values.length ? values[values.length - 1] : null, min, max };
    });
  });

  ngOnChanges(): void {
    this.load();
  }

  load(): void {
    if (!this.patientId) return;
    this.loading.set(true);
    this.api
      .get<{ data?: VitalSigns[] }>(`Patients/${this.patientId}/vitals`, { take: '50' })
      .pipe(map((r) => r.data ?? []), takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (rows) => {
          this.rows.set(rows);
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err));
          this.loading.set(false);
        },
      });
  }

  save(): void {
    this.saving.set(true);
    this.error.set(null);
    const body = { ...this.form, notes: this.form.notes || null, consciousness: Number(this.form.consciousness) };
    this.api
      .post<{ data?: VitalSigns }>(`Patients/${this.patientId}/vitals`, body)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.form = { ...EMPTY_FORM };
          this.showForm.set(false);
          this.load();
        },
        error: (err) => {
          this.saving.set(false);
          this.error.set(apiErrorMessage(err));
        },
      });
  }

  /** Client-side NEWS2 preview while typing (the server value is authoritative). */
  previewNews2(): { score: number; risk: News2Risk } | null {
    const f = this.form;
    if ([f.respiratoryRate, f.spO2, f.temperature, f.systolicBp, f.heartRate].some((v) => v === null || v === undefined || (v as unknown) === '')) {
      return null;
    }
    const rr = Number(f.respiratoryRate), sp = Number(f.spO2), t = Number(f.temperature);
    const sbp = Number(f.systolicBp), hr = Number(f.heartRate);
    const parts = [
      rr <= 8 ? 3 : rr <= 11 ? 1 : rr <= 20 ? 0 : rr <= 24 ? 2 : 3,
      sp <= 91 ? 3 : sp <= 93 ? 2 : sp <= 95 ? 1 : 0,
      f.onSupplementalOxygen ? 2 : 0,
      t <= 35 ? 3 : t <= 36 ? 1 : t <= 38 ? 0 : t <= 39 ? 1 : 2,
      sbp <= 90 ? 3 : sbp <= 100 ? 2 : sbp <= 110 ? 1 : sbp <= 219 ? 0 : 3,
      hr <= 40 ? 3 : hr <= 50 ? 1 : hr <= 90 ? 0 : hr <= 110 ? 1 : hr <= 130 ? 2 : 3,
      Number(f.consciousness) === 0 ? 0 : 3,
    ];
    const score = parts.reduce((a, b) => a + b, 0);
    const risk = score >= 7 ? News2Risk.High : score >= 5 ? News2Risk.Medium : parts.includes(3) ? News2Risk.LowMedium : News2Risk.Low;
    return { score, risk };
  }

  consciousnessLabel(v: number): string {
    return this.consciousnessOptions.find((o) => o.value === v)?.label ?? '';
  }
}
