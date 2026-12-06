import { ChangeDetectionStrategy, Component, Input, OnChanges, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';

interface Vitals {
  recordedAt: string; systolicBp?: number | null; diastolicBp?: number | null; heartRate?: number | null; respiratoryRate?: number | null;
  spO2?: number | null; temperature?: number | null; weightKg?: number | null; heightCm?: number | null; bloodGlucose?: number | null;
  painScore?: number | null; news2Score?: number | null; news2Risk?: string | number | null;
}

export interface PatientSummary {
  patientId: number; fullName: string; medicalRecordNumber: string; dateOfBirth?: string | null; ageYears?: number | null;
  gender: string | number; bloodGroup?: string | null; chronicConditions?: string | null; legacyAllergies?: string | null;
  allergies: { id: number; substance: string; category: string; severity: string; reaction?: string | null }[];
  diagnoses: { code?: string | null; text: string; lastSeenAt: string; times: number; source: string }[];
  medications: { medicine: string; dose?: string | null; frequency?: string | null; duration?: string | null; since: string; prescribedBy?: string | null; source: string; status?: string | null }[];
  recentVisits: { id: number; at: string; doctor?: string | null; chiefComplaint?: string | null; diagnosisCode?: string | null; diagnosis?: string | null }[];
  recentResults: { orderId: number; at: string; test: string; value: string; unit?: string | null; referenceRange?: string | null; flag: string | number; validated: boolean }[];
  latestVitals?: Vitals | null; previousVitals?: Vitals | null;
  upcomingAppointments: { id: number; start: string; doctor?: string | null; status: string | number; reason?: string | null }[];
  activeAdmission?: { id: number; admittedAt: string; ward?: string | null; bed?: string | null; diagnosis?: string | null; attendingDoctor?: string | null } | null;
  openCriticalValues: number;
}

/** One-page clinical summary on the patient card (first tab). */
@Component({
  selector: 'app-patient-summary',
  imports: [CommonModule, RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .sum-card { border: 1px solid var(--bs-border-color); border-radius: 8px; padding: 12px; height: 100%; }
    .sum-card h6 { font-size: 13px; text-transform: uppercase; letter-spacing: .03em; color: var(--bs-secondary-color); margin-bottom: 8px; }
    .sum-list { list-style: none; padding: 0; margin: 0; }
    .sum-list li { padding: 4px 0; border-bottom: 1px dashed var(--bs-border-color); font-size: 13px; }
    .sum-list li:last-child { border-bottom: 0; }
    .vital { min-width: 92px; }
    .vital .v { font-size: 18px; font-weight: 600; }
  `],
  template: `
    @if (error()) { <div class="alert alert-danger">{{ error() }}</div> }
    @if (!data() && !error()) { <div class="text-center py-4"><div class="spinner-border text-primary"></div></div> }
    @if (data(); as s) {
      @if (s.openCriticalValues > 0) {
        <a routerLink="/diagnostics/critical-values" class="alert alert-danger d-flex align-items-center py-2 text-decoration-none">
          <i class="ri-alarm-warning-fill me-2"></i>{{ 'summary.critical' | t: { count: s.openCriticalValues } }}
        </a>
      }
      @if (s.activeAdmission; as a) {
        <div class="alert alert-info py-2 small">
          <i class="ri-hotel-bed-line me-1"></i>{{ 'summary.admitted' | t }} {{ a.admittedAt | date: 'dd.MM.yyyy' }}
          · {{ a.ward }} {{ a.bed ? '/ ' + a.bed : '' }} @if (a.diagnosis) { · {{ a.diagnosis }} } @if (a.attendingDoctor) { · {{ a.attendingDoctor }} }
        </div>
      }
      <div class="d-flex flex-wrap gap-3 small text-muted mb-3">
        @if (s.ageYears != null) { <span><strong class="text-body">{{ s.ageYears }}</strong> {{ 'summary.years' | t }}</span> }
        @if (s.bloodGroup) { <span>{{ 'summary.blood' | t }} <strong class="text-body">{{ s.bloodGroup }}</strong></span> }
        @if (s.chronicConditions) { <span>{{ 'summary.chronic' | t }}: <strong class="text-body">{{ s.chronicConditions }}</strong></span> }
      </div>

      <div class="row g-3">
        <div class="col-md-6">
          <div class="sum-card">
            <h6><i class="ri-alarm-warning-line me-1 text-danger"></i>{{ 'summary.allergies' | t }}</h6>
            @if (!s.allergies.length && !s.legacyAllergies) { <div class="small text-muted">{{ 'summary.noAllergies' | t }}</div> }
            <ul class="sum-list">
              @for (a of s.allergies; track a.id) {
                <li><span class="badge me-1" [ngClass]="a.severity === 'LifeThreatening' || a.severity === 'Severe' ? 'bg-danger' : 'bg-warning text-dark'">{{ ('summary.sev.' + a.severity) | t }}</span>
                  <strong>{{ a.substance }}</strong> @if (a.reaction) { <span class="text-muted">– {{ a.reaction }}</span> }</li>
              }
              @if (s.legacyAllergies) { <li class="text-muted fst-italic">{{ 'summary.legacy' | t }}: {{ s.legacyAllergies }}</li> }
            </ul>
          </div>
        </div>
        <div class="col-md-6">
          <div class="sum-card">
            <h6><i class="ri-stethoscope-line me-1"></i>{{ 'summary.diagnoses' | t }}</h6>
            @if (!s.diagnoses.length) { <div class="small text-muted">{{ 'summary.none' | t }}</div> }
            <ul class="sum-list">
              @for (d of s.diagnoses; track d.code + d.text) {
                <li>@if (d.code) { <span class="badge bg-light text-body border me-1">{{ d.code }}</span> }{{ d.text }}
                  <span class="text-muted float-end">{{ d.lastSeenAt | date: 'dd.MM.yy' }}@if (d.times > 1) { · {{ d.times }}× }</span></li>
              }
            </ul>
          </div>
        </div>
        <div class="col-md-6">
          <div class="sum-card">
            <h6><i class="ri-capsule-line me-1"></i>{{ 'summary.therapy' | t }}</h6>
            @if (!s.medications.length) { <div class="small text-muted">{{ 'summary.noTherapy' | t }}</div> }
            <ul class="sum-list">
              @for (m of s.medications; track $index) {
                <li><strong>{{ m.medicine }}</strong> {{ m.dose }} @if (m.frequency) { · {{ m.frequency }} } @if (m.duration) { · {{ m.duration }} }
                  <div class="text-muted">
                    <span class="badge me-1" [ngClass]="m.source === 'ward' ? 'bg-info-subtle text-info' : 'bg-light text-body border'">{{ ('summary.src.' + m.source) | t }}</span>
                    {{ m.since | date: 'dd.MM.yy' }} @if (m.prescribedBy) { · {{ m.prescribedBy }} }
                  </div></li>
              }
            </ul>
          </div>
        </div>
        <div class="col-md-6">
          <div class="sum-card">
            <h6><i class="ri-heart-pulse-line me-1"></i>{{ 'summary.vitals' | t }}
              @if (s.latestVitals) { <span class="text-muted text-lowercase fw-normal">· {{ s.latestVitals.recordedAt | date: 'dd.MM HH:mm' }}</span> }</h6>
            @if (s.latestVitals; as v) {
              <div class="d-flex flex-wrap gap-3">
                @if (v.systolicBp) { <div class="vital"><div class="small text-muted">{{ 'summary.bp' | t }}</div><div class="v">{{ v.systolicBp }}/{{ v.diastolicBp }} {{ trend(v.systolicBp, s.previousVitals?.systolicBp) }}</div></div> }
                @if (v.heartRate) { <div class="vital"><div class="small text-muted">{{ 'summary.hr' | t }}</div><div class="v">{{ v.heartRate }} {{ trend(v.heartRate, s.previousVitals?.heartRate) }}</div></div> }
                @if (v.spO2) { <div class="vital"><div class="small text-muted">SpO₂</div><div class="v">{{ v.spO2 }}%</div></div> }
                @if (v.temperature) { <div class="vital"><div class="small text-muted">{{ 'summary.temp' | t }}</div><div class="v">{{ v.temperature }}°</div></div> }
                @if (v.respiratoryRate) { <div class="vital"><div class="small text-muted">{{ 'summary.rr' | t }}</div><div class="v">{{ v.respiratoryRate }}</div></div> }
                @if (v.weightKg) { <div class="vital"><div class="small text-muted">{{ 'summary.weight' | t }}</div><div class="v">{{ v.weightKg }} kg</div></div> }
                @if (v.bloodGlucose) { <div class="vital"><div class="small text-muted">{{ 'summary.glucose' | t }}</div><div class="v">{{ v.bloodGlucose }}</div></div> }
                @if (v.news2Score != null) { <div class="vital"><div class="small text-muted">NEWS2</div><div class="v" [class.text-danger]="v.news2Score >= 5">{{ v.news2Score }}</div></div> }
              </div>
            } @else { <div class="small text-muted">{{ 'summary.noVitals' | t }}</div> }
          </div>
        </div>
        <div class="col-md-6">
          <div class="sum-card">
            <h6><i class="ri-test-tube-line me-1"></i>{{ 'summary.results' | t }}</h6>
            @if (!s.recentResults.length) { <div class="small text-muted">{{ 'summary.none' | t }}</div> }
            <ul class="sum-list">
              @for (r of s.recentResults; track $index) {
                <li [class.text-danger]="isAbnormal(r.flag)">{{ r.test }}: <strong>{{ r.value }}</strong> {{ r.unit }}
                  @if (r.referenceRange) { <span class="text-muted">({{ r.referenceRange }})</span> }
                  @if (!r.validated) { <span class="badge bg-warning-subtle text-warning ms-1">{{ 'summary.notValidated' | t }}</span> }
                  <span class="text-muted float-end">{{ r.at | date: 'dd.MM.yy' }}</span></li>
              }
            </ul>
          </div>
        </div>
        <div class="col-md-6">
          <div class="sum-card">
            <h6><i class="ri-calendar-check-line me-1"></i>{{ 'summary.visits' | t }}</h6>
            @if (!s.recentVisits.length) { <div class="small text-muted">{{ 'summary.none' | t }}</div> }
            <ul class="sum-list">
              @for (v of s.recentVisits; track v.id) {
                <li>{{ v.at | date: 'dd.MM.yyyy' }} · {{ v.doctor || '–' }}
                  <div class="text-muted">{{ v.diagnosisCode }} {{ v.diagnosis || v.chiefComplaint }}</div></li>
              }
            </ul>
            @if (s.upcomingAppointments.length) {
              <h6 class="mt-3">{{ 'summary.next' | t }}</h6>
              <ul class="sum-list">
                @for (a of s.upcomingAppointments; track a.id) { <li>{{ a.start | date: 'dd.MM.yyyy HH:mm' }} · {{ a.doctor || '–' }} @if (a.reason) { · {{ a.reason }} }</li> }
              </ul>
            }
          </div>
        </div>
      </div>
    }
  `,
})
export class PatientSummaryComponent implements OnChanges {
  @Input({ required: true }) patientId!: number;
  private readonly api = inject(ApiService);
  readonly data = signal<PatientSummary | null>(null);
  readonly error = signal('');

  ngOnChanges(): void {
    if (!this.patientId) return;
    this.data.set(null);
    this.error.set('');
    this.api.get<{ data: PatientSummary }>(`Patients/${this.patientId}/summary`).subscribe({
      next: (r) => this.data.set(r.data),
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  isAbnormal(flag: string | number): boolean {
    return flag !== 'Normal' && flag !== 1;
  }

  trend(now?: number | null, before?: number | null): string {
    if (now == null || before == null || now === before) return '';
    return now > before ? '↑' : '↓';
  }
}
