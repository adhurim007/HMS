import { Component, DestroyRef, HostListener, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, interval } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { FeedbackService } from '../../shared/ui';
import { BillingService } from '../billing/billing.service';
import { ServiceItemListDto } from '../billing/billing.api';
import { PatientDocumentsComponent } from '../patients/patient-documents.component';
import { PatientSummary } from '../patients/patient-summary.component';
import { PatientVitalsComponent } from '../patients/patient-vitals.component';
import { AppointmentBookingDrawerComponent, BookingRequest } from '../appointments/appointment-booking-drawer.component';
import { VisitGynecologyFormComponent } from './clinical-forms/visit-gynecology-form.component';
import { VisitPediatricsFormComponent } from './clinical-forms/visit-pediatrics-form.component';
import { VisitSummaryFieldsComponent } from './clinical-forms/visit-summary-fields.component';
import { VisitClinicalV1, VisitFormTemplate, defaultClinicalDraft, parseClinicalJson } from './visit-clinical.models';
import { VisitLabComponent } from './visit-lab.component';
import { VisitPrescriptionPage } from './visit-prescription.page';
import { VisitQuickFillComponent } from './visit-quick-fill.component';
import { VisitDto, VisitStatus } from './visits.api';
import { VisitServicePayload, VisitsService } from './visits.service';

type Tab = 'notes' | 'prescription' | 'lab' | 'vitals' | 'documents';

interface ServiceRow {
  id: number | null;
  serviceItemId: number | null;
  serviceName: string | null;
  quantity: number;
  unitPrice: number | null;
  notes: string | null;
  isBilled: boolean;
}

/**
 * One screen for a visit: notes, diagnosis, services, prescription, laboratory, vital signs, documents and the next
 * appointment, with the patient's allergies, therapy and history beside them. What the doctor types is saved by itself.
 */
@Component({
  selector: 'app-visit-workspace-page',
  imports: [
    CommonModule, FormsModule, ReactiveFormsModule, RouterLink, TranslatePipe, VisitSummaryFieldsComponent, VisitPediatricsFormComponent,
    VisitGynecologyFormComponent, VisitQuickFillComponent, VisitPrescriptionPage, VisitLabComponent, PatientVitalsComponent,
    PatientDocumentsComponent, AppointmentBookingDrawerComponent,
  ],
  styles: [`
    .side h6 { font-size: 12px; text-transform: uppercase; letter-spacing: .03em; color: var(--bs-secondary-color); margin: 14px 0 4px; }
    .side ul { list-style: none; margin: 0; padding: 0; font-size: 13px; }
    .side li { padding: 3px 0; border-bottom: 1px dashed var(--bs-border-color); }
    .side li:last-child { border-bottom: 0; }
  `],
  template: `
@if (loadError) { <div class="alert alert-danger">{{ loadError }}</div> }
@if (visit; as v) {
  <div class="d-flex flex-wrap align-items-center gap-2 mb-3">
    <div class="me-auto">
      <h4 class="mb-0">
        <a [routerLink]="['/patients', v.patientId, 'card']" class="text-body">{{ v.patientName }}</a>
        <span class="badge ms-2 align-middle fs-12" [ngClass]="done ? 'bg-success-subtle text-success' : 'bg-info-subtle text-info'">{{ (done ? 'visit.status.completed' : 'visit.status.open') | t }}</span>
      </h4>
      <div class="text-muted small">
        {{ v.visitDate | date: 'dd.MM.yyyy' }} @if (v.doctorName) { · {{ v.doctorName }} }
        @if (summary?.medicalRecordNumber) { · {{ summary!.medicalRecordNumber }} }
        @if (summary?.ageYears != null) { · {{ summary!.ageYears }} {{ 'summary.years' | t }} }
      </div>
    </div>
    @if (editable) {
      <span class="small" role="status" [class.text-danger]="saveError" [class.text-muted]="!saveError">
        @if (saveError) { <i class="ri-error-warning-line me-1"></i>{{ saveError }} }
        @else if (saving) { {{ 'visit.saving' | t }} }
        @else if (dirty) { {{ 'visit.unsaved' | t }} }
        @else { <i class="ri-check-line me-1"></i>{{ 'visit.saved' | t }} }
      </span>
      @if (saveError || dirty) { <button type="button" class="btn btn-sm btn-soft-primary" [disabled]="saving" (click)="flush()">{{ 'common.save' | t }}</button> }
    }
    @if (canBill && hasUnbilled) {
      <a class="btn btn-sm btn-soft-warning" routerLink="/billing" [queryParams]="{ source: 'visit', patientId: v.patientId }"><i class="ri-bill-line me-1"></i>{{ 'visit.invoice' | t }}</a>
    }
    @if (canWrite) {
      <button type="button" class="btn btn-sm btn-soft-info" (click)="followUp()"><i class="ri-calendar-event-line me-1"></i>{{ 'visit.followUp' | t }}</button>
      @if (done) {
        <button type="button" class="btn btn-sm btn-soft-secondary" [disabled]="busy" (click)="reopen()">{{ 'visit.reopen' | t }}</button>
      } @else {
        <button type="button" class="btn btn-sm btn-success" [disabled]="busy" (click)="complete()"><i class="ri-check-double-line me-1"></i>{{ 'visit.finish' | t }}</button>
      }
    }
    <a class="btn btn-sm btn-light" [routerLink]="isDoctor ? '/my-day' : '/visits'">{{ (isDoctor ? 'visit.backMyDay' : 'visit.backList') | t }}</a>
  </div>

  <div class="row g-3">
    <div class="col-xl-8">
      <ul class="nav nav-tabs mb-3">
        @for (x of tabs; track x) {
          <li class="nav-item"><button type="button" class="nav-link" [class.active]="tab === x" (click)="openTab(x)">{{ ('visit.tab.' + x) | t }}</button></li>
        }
      </ul>

      <div [hidden]="tab !== 'notes'">
        <div class="card"><div class="card-body">
          <fieldset [disabled]="!editable">
            @if (editable) { <app-visit-quick-fill [form]="form" /> }
            @switch (v.visitFormTemplate) {
              @case (Template.Pediatrics) { <app-visit-pediatrics-form [form]="form" [draft]="draft" /> }
              @case (Template.Gynecology) { <app-visit-gynecology-form [form]="form" [draft]="draft" /> }
              @default { <app-visit-summary-fields [form]="form" /> }
            }

            <div class="d-flex justify-content-between align-items-center mt-4 mb-2">
              <h5 class="mb-0">{{ 'visit.services' | t }}</h5>
              @if (editable) { <button type="button" class="btn btn-soft-primary btn-sm" (click)="addRow()"><i class="ri-add-line me-1"></i>{{ 'visit.addService' | t }}</button> }
            </div>
            @if (rows.length) {
              <div class="table-responsive">
                <table class="table table-sm align-middle mb-0">
                  <thead class="table-light"><tr>
                    <th>{{ 'visit.service' | t }}</th><th style="width: 80px">{{ 'visit.qty' | t }}</th><th style="width: 110px">{{ 'visit.price' | t }}</th><th>{{ 'visit.note' | t }}</th><th style="width: 40px"></th>
                  </tr></thead>
                  <tbody>
                    @for (r of rows; track r; let i = $index) {
                      <tr>
                        <td>
                          <select class="form-select form-select-sm" [(ngModel)]="r.serviceItemId" (ngModelChange)="servicePicked(r)" [name]="'svc' + i" [disabled]="r.isBilled || !editable" [attr.aria-label]="'visit.service' | t">
                            <option [ngValue]="null">{{ 'visit.pickService' | t }}</option>
                            @if (r.serviceItemId && !isListed(r.serviceItemId)) { <option [ngValue]="r.serviceItemId">{{ r.serviceName }}</option> }
                            @for (s of services; track s.id) { <option [ngValue]="s.id">{{ s.name }}</option> }
                          </select>
                        </td>
                        <td><input type="number" min="1" class="form-control form-control-sm" [(ngModel)]="r.quantity" [name]="'qty' + i" [disabled]="r.isBilled || !editable" [attr.aria-label]="'visit.qty' | t" /></td>
                        <td><input type="number" min="0" step="0.01" class="form-control form-control-sm" [(ngModel)]="r.unitPrice" [name]="'prc' + i" [disabled]="r.isBilled || !editable" [attr.aria-label]="'visit.price' | t" /></td>
                        <td><input type="text" class="form-control form-control-sm" [(ngModel)]="r.notes" [name]="'nt' + i" [disabled]="r.isBilled || !editable" [attr.aria-label]="'visit.note' | t" /></td>
                        <td class="text-end">
                          @if (r.isBilled) { <span class="badge bg-success-subtle text-success">{{ 'visit.billed' | t }}</span> }
                          @else if (editable) { <button type="button" class="btn btn-link text-danger btn-sm p-0" (click)="rows.splice(i, 1)" [attr.aria-label]="'common.delete' | t"><i class="ri-delete-bin-line"></i></button> }
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            } @else { <div class="text-muted small">{{ 'visit.noServices' | t }}</div> }
          </fieldset>
        </div></div>
      </div>

      @if (opened.has('prescription')) { <div [hidden]="tab !== 'prescription'"><app-visit-prescription-page [embeddedVisitId]="v.id" /></div> }
      @if (opened.has('lab')) { <div [hidden]="tab !== 'lab'"><app-visit-lab [visit]="v" [canOrder]="canWrite" /></div> }
      @if (opened.has('vitals')) { <div [hidden]="tab !== 'vitals'"><app-patient-vitals [patientId]="v.patientId" /></div> }
      @if (opened.has('documents')) { <div [hidden]="tab !== 'documents'"><app-patient-documents [patientId]="v.patientId" [visitId]="v.id" /></div> }
    </div>

    <div class="col-xl-4">
      <div class="card side sticky-xl-top" style="top: 1rem"><div class="card-body pt-1">
        @if (summary; as s) {
          <h6 class="text-danger"><i class="ri-alarm-warning-line me-1"></i>{{ 'summary.allergies' | t }}</h6>
          @if (!s.allergies.length && !s.legacyAllergies) { <div class="small text-muted">{{ 'summary.noAllergies' | t }}</div> }
          @for (a of s.allergies; track a.id) { <span class="badge bg-danger me-1 mb-1">{{ a.substance }}</span> }
          @if (s.legacyAllergies) { <div class="small text-danger">{{ s.legacyAllergies }}</div> }
          @if (s.chronicConditions) { <h6>{{ 'summary.chronic' | t }}</h6><div class="small">{{ s.chronicConditions }}</div> }

          @if (s.latestVitals; as x) {
            <h6>{{ 'summary.vitals' | t }} · {{ x.recordedAt | date: 'dd.MM HH:mm' }}</h6>
            <div class="d-flex flex-wrap gap-3 small">
              @if (x.systolicBp) { <span>{{ 'summary.bp' | t }} <strong>{{ x.systolicBp }}/{{ x.diastolicBp }}</strong></span> }
              @if (x.heartRate) { <span>{{ 'summary.hr' | t }} <strong>{{ x.heartRate }}</strong></span> }
              @if (x.spO2) { <span>SpO₂ <strong>{{ x.spO2 }}%</strong></span> }
              @if (x.temperature) { <span>{{ 'summary.temp' | t }} <strong>{{ x.temperature }}°</strong></span> }
              @if (x.weightKg) { <span>{{ 'summary.weight' | t }} <strong>{{ x.weightKg }} kg</strong></span> }
            </div>
          }
          @if (s.medications.length) {
            <h6>{{ 'summary.therapy' | t }}</h6>
            <ul>@for (m of s.medications.slice(0, 6); track $index) { <li><strong>{{ m.medicine }}</strong> {{ m.dose }} {{ m.frequency }}</li> }</ul>
          }
          @if (s.diagnoses.length) {
            <h6>{{ 'summary.diagnoses' | t }}</h6>
            <ul>@for (d of s.diagnoses.slice(0, 6); track $index) { <li>{{ d.code }} {{ d.text }}</li> }</ul>
          }
          @if (pastVisits.length) {
            <h6>{{ 'summary.visits' | t }}</h6>
            <ul>@for (p of pastVisits; track p.id) {
              <li><a [routerLink]="['/visits', p.id]">{{ p.at | date: 'dd.MM.yyyy' }}</a> · {{ p.doctor }}<div class="text-muted">{{ p.diagnosisCode }} {{ p.diagnosis || p.chiefComplaint }}</div></li>
            }</ul>
          }
          @if (s.recentResults.length) {
            <h6>{{ 'summary.results' | t }}</h6>
            <ul>@for (r of s.recentResults.slice(0, 6); track $index) { <li [class.text-danger]="r.flag !== 'Normal' && r.flag !== 1">{{ r.test }}: <strong>{{ r.value }}</strong> {{ r.unit }}</li> }</ul>
          }
          @if (s.upcomingAppointments.length) {
            <h6>{{ 'summary.next' | t }}</h6>
            <ul>@for (a of s.upcomingAppointments; track a.id) { <li>{{ a.start | date: 'dd.MM.yyyy HH:mm' }} · {{ a.doctor }}</li> }</ul>
          }
        } @else if (summaryError) { <div class="small text-danger mt-2">{{ summaryError }}</div> }
      </div></div>
    </div>
  </div>

  <app-appointment-booking-drawer [request]="booking" (closed)="booking = null" (saved)="booking = null; loadSummary()" />
}
`,
})
export class VisitWorkspacePage implements OnInit {
  private readonly visits = inject(VisitsService);
  private readonly billing = inject(BillingService);
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly Template = VisitFormTemplate;
  readonly isDoctor = this.auth.hasRole('Doctor');
  readonly canWrite = this.isDoctor || this.auth.hasRole('SuperAdmin');
  readonly canBill = ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager'].some((r) => this.auth.hasRole(r));
  readonly tabs: Tab[] = this.canWrite ? ['notes', 'prescription', 'lab', 'vitals', 'documents'] : ['notes', 'lab', 'vitals', 'documents'];
  tab: Tab = 'notes';
  readonly opened = new Set<Tab>(['notes']);

  visit: VisitDto | null = null;
  summary: PatientSummary | null = null;
  summaryError = '';
  pastVisits: PatientSummary['recentVisits'] = [];
  services: ServiceItemListDto[] = [];
  rows: ServiceRow[] = [];
  draft: VisitClinicalV1 = defaultClinicalDraft();
  booking: BookingRequest | null = null;

  loadError = '';
  saveError = '';
  saving = false;
  dirty = false;
  busy = false;
  private lastSaved = '';
  /** What the server refused: not sent again until the doctor changes something. */
  private refused = '';
  private pending: Promise<boolean> | null = null;

  readonly form = inject(FormBuilder).group({
    chiefComplaint: [''],
    notes: [''],
    diagnosis: [''],
    diagnosisCode: [null as string | null],
  });

  get done(): boolean { return this.visit?.status === VisitStatus.Completed; }
  get editable(): boolean { return this.canWrite && !this.done; }
  get hasUnbilled(): boolean { return this.rows.some((r) => r.id && !r.isBilled); }

  ngOnInit(): void {
    // The same page is reused when another visit of the patient is opened from the side panel.
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((p) => this.load(Number(p.get('id'))));
    if (this.canWrite) this.loadServices();
    interval(2000).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.tick());
  }

  private load(id: number): void {
    this.loadError = '';
    this.visits.getVisit(id).subscribe({
      next: (v) => {
        const otherPatient = this.visit?.patientId !== v.patientId;
        this.opened.clear();
        this.opened.add('notes');
        this.tab = 'notes';
        this.apply(v);
        if (otherPatient) this.summary = null;
        this.loadSummary();
      },
      error: (e) => (this.loadError = apiErrorMessage(e)),
    });
  }

  private apply(v: VisitDto): void {
    this.visit = v;
    this.form.reset({ chiefComplaint: v.chiefComplaint ?? '', notes: v.notes ?? '', diagnosis: v.diagnosis ?? '', diagnosisCode: v.diagnosisCode ?? null });
    this.draft = parseClinicalJson(v.clinicalDataJson);
    this.rows = (v.services ?? []).map((s) => ({
      id: s.id, serviceItemId: s.serviceItemId, serviceName: s.serviceName ?? null, quantity: s.quantity, unitPrice: s.unitPrice, notes: s.notes ?? null, isBilled: s.isBilled,
    }));
    if (this.editable) this.form.enable({ emitEvent: false });
    else this.form.disable({ emitEvent: false });
    this.lastSaved = this.snapshot();
    this.refused = '';
    this.saveError = '';
    this.dirty = false;
  }

  loadSummary(): void {
    const v = this.visit;
    if (!v) return;
    this.api.get<{ data: PatientSummary }>(`Patients/${v.patientId}/summary`).subscribe({
      next: (r) => {
        this.summary = r.data;
        this.pastVisits = r.data.recentVisits.filter((x) => x.id !== v.id);
      },
      error: (e) => (this.summaryError = apiErrorMessage(e)),
    });
  }

  private loadServices(): void {
    if (this.isDoctor && !this.auth.hasRole('SuperAdmin')) {
      this.billing.getServicesForMe().subscribe({ next: (s) => (this.services = s), error: () => {} });
    } else {
      this.billing.getServiceItems({ page: 1, pageSize: 500, isActive: true, sortBy: 'name', sortDescending: false }).subscribe({ next: (r) => (this.services = r.items), error: () => {} });
    }
  }

  openTab(t: Tab): void {
    this.tab = t;
    this.opened.add(t);
  }

  // ───────── services ─────────

  isListed(id: number): boolean { return this.services.some((s) => s.id === id); }

  addRow(): void {
    this.rows.push({ id: null, serviceItemId: null, serviceName: null, quantity: 1, unitPrice: null, notes: null, isBilled: false });
  }

  servicePicked(r: ServiceRow): void {
    const s = this.services.find((x) => x.id === r.serviceItemId);
    r.unitPrice = s?.price ?? null;
    r.serviceName = s?.name ?? null;
  }

  // ───────── saving ─────────

  private lines(): VisitServicePayload[] {
    return this.rows
      .filter((r) => r.serviceItemId)
      .map((r) => ({ id: r.id, serviceItemId: r.serviceItemId!, quantity: Math.max(1, Number(r.quantity) || 1), unitPrice: r.unitPrice == null ? null : Number(r.unitPrice), notes: r.notes || null }));
  }

  private payload() {
    const f = this.form.getRawValue();
    return {
      chiefComplaint: f.chiefComplaint || null,
      notes: f.notes || null,
      diagnosis: f.diagnosis || null,
      diagnosisCode: f.diagnosisCode || null,
      clinicalDataJson: this.visit?.visitFormTemplate === VisitFormTemplate.General ? null : JSON.stringify(this.draft),
      services: this.lines(),
    };
  }

  private snapshot(): string { return JSON.stringify(this.payload()); }

  /** Saves once the doctor has paused: two looks in a row with the same unsaved content. */
  private seen = '';
  private tick(): void {
    if (!this.visit || !this.editable) return;
    const now = this.snapshot();
    this.dirty = now !== this.lastSaved;
    if (this.dirty && now === this.seen && now !== this.refused && !this.saving) void this.save();
    this.seen = now;
  }

  /** One save at a time; a call while one is running waits for it and then saves what changed meanwhile. */
  async flush(): Promise<boolean> {
    if (this.pending) await this.pending;
    if (!this.visit || !this.editable || this.snapshot() === this.lastSaved) return true;
    return this.save();
  }

  private save(): Promise<boolean> {
    this.pending = this.doSave().finally(() => (this.pending = null));
    return this.pending;
  }

  private async doSave(): Promise<boolean> {
    const v = this.visit!;
    const sentRows = this.rows.filter((r) => r.serviceItemId);
    const sent = this.payload();
    this.saving = true;
    try {
      const saved = await firstValueFrom(this.visits.updateVisit(v.id, { facilityId: v.facilityId, ...sent }));
      if (this.visit?.id !== v.id) return true;
      // New lines learn their ids, so the next save updates them instead of adding them again.
      const known = new Set(sentRows.map((r) => r.id).filter((x) => x != null));
      const fresh = (saved.services ?? []).filter((s) => !known.has(s.id)).sort((a, b) => a.id - b.id);
      sentRows.forEach((r, i) => {
        if (r.id != null) {
          r.isBilled = saved.services?.find((s) => s.id === r.id)?.isBilled ?? r.isBilled;
          return;
        }
        const line = sent.services[i];
        const at = fresh.findIndex((s) => s.serviceItemId === line.serviceItemId && s.quantity === line.quantity);
        if (at < 0) return;
        const [match] = fresh.splice(at, 1);
        r.id = match.id;
        line.id = match.id;
        if (r.unitPrice == null) r.unitPrice = match.unitPrice;
        if (line.unitPrice == null) line.unitPrice = match.unitPrice;
      });
      this.lastSaved = JSON.stringify(sent);
      this.refused = '';
      this.saveError = '';
      this.dirty = this.snapshot() !== this.lastSaved;
      return true;
    } catch (e) {
      this.refused = JSON.stringify(sent);
      this.saveError = apiErrorMessage(e);
      return false;
    } finally {
      this.saving = false;
    }
  }

  async complete(): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    if (!(await this.flush())) {
      this.busy = false;
      this.feedback.error(this.saveError);
      return;
    }
    this.visits.complete(this.visit!.id).subscribe({
      next: (v) => {
        this.busy = false;
        this.apply(v);
        this.feedback.success(this.i18n.t('visit.finished'));
        if (this.isDoctor) this.router.navigate(['/my-day']);
      },
      error: (e) => {
        this.busy = false;
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  reopen(): void {
    this.busy = true;
    this.visits.reopen(this.visit!.id).subscribe({
      next: (v) => {
        this.busy = false;
        this.apply(v);
      },
      error: (e) => {
        this.busy = false;
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  followUp(): void {
    const v = this.visit!;
    this.booking = { patient: { id: v.patientId, name: v.patientName ?? '' }, doctorId: v.doctorId ?? null, reason: this.i18n.t('visit.followUpReason') };
  }

  /** Route guard: saves what is still unsaved before the visit is left; asks when that fails. */
  async canLeave(): Promise<boolean> {
    if (await this.flush()) return true;
    return this.feedback.confirm({ title: this.i18n.t('visit.leaveTitle'), message: this.saveError, confirmText: this.i18n.t('visit.leave'), danger: true });
  }

  @HostListener('window:beforeunload', ['$event'])
  beforeUnload(ev: BeforeUnloadEvent): void {
    if (this.visit && this.editable && this.snapshot() !== this.lastSaved) ev.preventDefault();
  }
}
