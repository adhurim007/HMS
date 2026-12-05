import { ChangeDetectionStrategy, Component, Input, OnChanges, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  CertificateType,
  ClinicalDocumentsService,
  IssueCertificate,
  IssueReferral,
  MedicalCertificate,
  PatientDocuments,
  Referral,
  ReferralStatus,
  SPECIALTIES,
} from '../clinical-documents/clinical-documents.api';
import { DrawerComponent, EmptyStateComponent, FeedbackService, StatusBadgeComponent, type Tone } from '../../shared/ui';
import { Icd10PickerComponent } from '../../shared/icd10-picker.component';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { PdfService } from '../../core/services/pdf.service';
import { apiErrorMessage } from '../../core/utils/api-error';

function iso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/**
 * "Documents" tab of the patient card: medical certificates (sick leave, fitness, school) and referral letters.
 * Doctors issue them in a drawer; everyone with access prints the PDF; referrals are followed until completed.
 */
@Component({
  selector: 'app-patient-documents',
  imports: [CommonModule, FormsModule, DrawerComponent, EmptyStateComponent, StatusBadgeComponent, Icd10PickerComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="d-flex flex-wrap gap-2 align-items-center mb-3">
      <h6 class="mb-0 flex-grow-1">{{ 'docs.title' | t }}</h6>
      @if (isDoctor) {
        <button type="button" class="btn btn-sm btn-primary" (click)="openCertificate()"><i class="ri-file-shield-2-line me-1"></i>{{ 'docs.newCertificate' | t }}</button>
        <button type="button" class="btn btn-sm btn-soft-primary" (click)="openReferral()"><i class="ri-share-forward-line me-1"></i>{{ 'docs.newReferral' | t }}</button>
      }
    </div>

    @if (loading()) {
      <div class="text-center py-4"><div class="spinner-border text-primary" role="status"></div></div>
    }
    @if (!loading() && data(); as d) {
      @if (d.certificates.length === 0 && d.referrals.length === 0) {
        <hms-empty-state icon="ri-file-list-3-line" [title]="'docs.empty' | t" [text]="(isDoctor ? 'docs.emptyDoctor' : 'docs.emptyOther') | t" />
      }

      @if (d.certificates.length > 0) {
        <div class="text-uppercase text-muted small fw-semibold mb-1">{{ 'docs.certificates' | t }}</div>
        <div class="list-group mb-3">
          @for (c of d.certificates; track c.id) {
            <div class="list-group-item d-flex flex-wrap gap-2 align-items-center">
              <div class="flex-grow-1">
                <div class="fw-semibold">{{ ('docs.type.' + c.type) | t }} <span class="text-muted fw-normal small">· {{ c.number }}</span></div>
                <div class="small text-muted">
                  {{ c.validFrom | date: 'dd.MM.yyyy' }}@if (c.validTo) { – {{ c.validTo | date: 'dd.MM.yyyy' }} ({{ c.days }} {{ 'docs.days' | t }})}
                  · {{ c.doctorName }}
                  @if (c.diagnosisCode) { · {{ c.diagnosisCode }} }
                </div>
                @if (c.cancelReason) { <div class="small text-danger">{{ c.cancelReason }}</div> }
              </div>
              <hms-status-badge [tone]="c.status === 'Cancelled' ? 'danger' : 'success'" dot>{{ ('docs.status.' + c.status) | t }}</hms-status-badge>
              <button type="button" class="btn btn-sm btn-soft-secondary" (click)="pdf('certificates', c.id)" [attr.aria-label]="'PDF ' + c.number"><i class="ri-file-pdf-2-line"></i></button>
              @if (isDoctor && c.status === 'Issued') {
                <button type="button" class="btn btn-sm btn-soft-danger" (click)="cancelCertificate(c)">{{ 'common.cancel' | t }}</button>
              }
            </div>
          }
        </div>
      }

      @if (d.referrals.length > 0) {
        <div class="text-uppercase text-muted small fw-semibold mb-1">{{ 'docs.referrals' | t }}</div>
        <div class="list-group">
          @for (r of d.referrals; track r.id) {
            <div class="list-group-item">
              <div class="d-flex flex-wrap gap-2 align-items-center">
                <div class="flex-grow-1">
                  <div class="fw-semibold">
                    {{ r.toSpecialty }}@if (r.toInstitution) { <span class="fw-normal"> · {{ r.toInstitution }}</span>}
                    <span class="text-muted fw-normal small">· {{ r.number }}</span>
                  </div>
                  <div class="small text-muted">{{ r.issuedAt | date: 'dd.MM.yyyy' }} · {{ r.doctorName }} · {{ r.reason | slice: 0 : 90 }}{{ r.reason.length > 90 ? '…' : '' }}</div>
                  @if (r.statusNote) { <div class="small"><i class="ri-chat-1-line me-1"></i>{{ r.statusNote }}</div> }
                </div>
                @if (r.urgency !== 'Routine') {
                  <hms-status-badge [tone]="r.urgency === 'Emergency' ? 'danger' : 'warning'">{{ ('docs.urgency.' + r.urgency) | t }}</hms-status-badge>
                }
                <hms-status-badge [tone]="referralTone(r.status)" dot>{{ ('docs.refStatus.' + r.status) | t }}</hms-status-badge>
                <button type="button" class="btn btn-sm btn-soft-secondary" (click)="pdf('referrals', r.id)" [attr.aria-label]="'PDF ' + r.number"><i class="ri-file-pdf-2-line"></i></button>
                @if (canFollow && (r.status === 'Issued' || r.status === 'Scheduled')) {
                  <button type="button" class="btn btn-sm btn-soft-primary" (click)="openStatus(r)">{{ 'docs.update' | t }}</button>
                }
              </div>
            </div>
          }
        </div>
      }
    }

    <!-- certificate drawer -->
    <hms-drawer [open]="certOpen()" [title]="'docs.newCertificate' | t" (closed)="certOpen.set(false)">
      <div class="mb-3">
        <label class="form-label" for="dc-type">{{ 'docs.certType' | t }}</label>
        <select id="dc-type" class="form-select" [(ngModel)]="cert.type">
          @for (t of certTypes; track t) { <option [ngValue]="t">{{ ('docs.type.' + t) | t }}</option> }
        </select>
      </div>
      <div class="row g-2 mb-3">
        <div class="col-6">
          <label class="form-label" for="dc-from">{{ 'docs.from' | t }}</label>
          <input id="dc-from" type="date" class="form-control" [(ngModel)]="cert.validFrom" />
        </div>
        <div class="col-6">
          <label class="form-label" for="dc-to">{{ 'docs.to' | t }}</label>
          <input id="dc-to" type="date" class="form-control" [(ngModel)]="cert.validTo" [min]="cert.validFrom" />
        </div>
        <div class="col-12 small text-muted">
          @for (n of [1, 3, 5, 7, 14]; track n) {
            <button type="button" class="btn btn-sm btn-link px-1 py-0" (click)="setDays(n)">{{ n }} {{ 'docs.days' | t }}</button>
          }
        </div>
      </div>
      <div class="mb-2">
        <label class="form-label">{{ 'docs.diagnosis' | t }}</label>
        <hms-icd10-picker [code]="cert.diagnosisCode ?? null" (picked)="cert.diagnosisCode = $event?.code ?? null; cert.diagnosis = $event ? ($event.localTitle || $event.title) : null" />
      </div>
      <div class="form-check mb-3">
        <input id="dc-show" type="checkbox" class="form-check-input" [(ngModel)]="cert.showDiagnosis" />
        <label class="form-check-label" for="dc-show">{{ 'docs.showDiagnosis' | t }}</label>
        <div class="form-text">{{ 'docs.showDiagnosisHint' | t }}</div>
      </div>
      <div class="mb-3">
        <label class="form-label" for="dc-rec">{{ 'docs.recommendation' | t }}</label>
        <textarea id="dc-rec" class="form-control" rows="3" maxlength="1000" [(ngModel)]="cert.recommendation" [placeholder]="'docs.recommendationPh' | t"></textarea>
      </div>
      <div drawer-footer class="d-flex gap-2 justify-content-end">
        <button type="button" class="btn btn-light" (click)="certOpen.set(false)">{{ 'common.close' | t }}</button>
        <button type="button" class="btn btn-primary" (click)="saveCertificate()" [disabled]="busy()"><i class="ri-printer-line me-1"></i>{{ 'docs.issuePrint' | t }}</button>
      </div>
    </hms-drawer>

    <!-- referral drawer -->
    <hms-drawer [open]="refOpen()" [title]="'docs.newReferral' | t" size="wide" (closed)="refOpen.set(false)">
      <div class="row g-2 mb-3">
        <div class="col-md-6">
          <label class="form-label" for="dr-spec">{{ 'docs.toSpecialty' | t }} *</label>
          <input id="dr-spec" class="form-control" list="dr-spec-list" [(ngModel)]="ref.toSpecialty" maxlength="200" />
          <datalist id="dr-spec-list">@for (s of specialties; track s) { <option [value]="s"></option> }</datalist>
        </div>
        <div class="col-md-6">
          <label class="form-label" for="dr-urg">{{ 'docs.urgencyLabel' | t }}</label>
          <select id="dr-urg" class="form-select" [(ngModel)]="ref.urgency">
            <option value="Routine">{{ 'docs.urgency.Routine' | t }}</option>
            <option value="Urgent">{{ 'docs.urgency.Urgent' | t }}</option>
            <option value="Emergency">{{ 'docs.urgency.Emergency' | t }}</option>
          </select>
        </div>
        <div class="col-md-6">
          <label class="form-label" for="dr-inst">{{ 'docs.toInstitution' | t }}</label>
          <input id="dr-inst" class="form-control" [(ngModel)]="ref.toInstitution" maxlength="300" [placeholder]="'docs.toInstitutionPh' | t" />
        </div>
        <div class="col-md-6">
          <label class="form-label" for="dr-doc">{{ 'docs.toDoctor' | t }}</label>
          <input id="dr-doc" class="form-control" [(ngModel)]="ref.toDoctor" maxlength="200" />
        </div>
      </div>
      <div class="mb-3">
        <label class="form-label" for="dr-reason">{{ 'docs.reason' | t }} *</label>
        <textarea id="dr-reason" class="form-control" rows="3" maxlength="2000" [(ngModel)]="ref.reason" [placeholder]="'docs.reasonPh' | t"></textarea>
      </div>
      <div class="mb-3">
        <label class="form-label" for="dr-sum">{{ 'docs.summary' | t }}</label>
        <textarea id="dr-sum" class="form-control" rows="4" maxlength="4000" [(ngModel)]="ref.clinicalSummary" [placeholder]="'docs.summaryPh' | t"></textarea>
      </div>
      <div class="mb-3">
        <label class="form-label">{{ 'docs.diagnosis' | t }}</label>
        <hms-icd10-picker [code]="ref.diagnosisCode ?? null" (picked)="ref.diagnosisCode = $event?.code ?? null; ref.diagnosis = $event ? ($event.localTitle || $event.title) : null" />
      </div>
      <div drawer-footer class="d-flex gap-2 justify-content-end">
        <button type="button" class="btn btn-light" (click)="refOpen.set(false)">{{ 'common.close' | t }}</button>
        <button type="button" class="btn btn-primary" (click)="saveReferral()" [disabled]="busy()"><i class="ri-printer-line me-1"></i>{{ 'docs.issuePrint' | t }}</button>
      </div>
    </hms-drawer>

    <!-- referral follow-up drawer -->
    <hms-drawer [open]="!!statusFor()" [title]="'docs.update' | t" [subtitle]="statusFor()?.number ?? null" (closed)="statusFor.set(null)">
      <div class="mb-3">
        <label class="form-label" for="ds-status">{{ 'docs.newStatus' | t }}</label>
        <select id="ds-status" class="form-select" [(ngModel)]="newStatus">
          @if (statusFor()?.status === 'Issued') { <option value="Scheduled">{{ 'docs.refStatus.Scheduled' | t }}</option> }
          <option value="Completed">{{ 'docs.refStatus.Completed' | t }}</option>
          <option value="Cancelled">{{ 'docs.refStatus.Cancelled' | t }}</option>
        </select>
      </div>
      <div class="mb-3">
        <label class="form-label" for="ds-note">{{ 'docs.note' | t }}</label>
        <textarea id="ds-note" class="form-control" rows="3" maxlength="1000" [(ngModel)]="statusNote" [placeholder]="('docs.notePh.' + newStatus) | t"></textarea>
      </div>
      <div drawer-footer class="d-flex gap-2 justify-content-end">
        <button type="button" class="btn btn-light" (click)="statusFor.set(null)">{{ 'common.close' | t }}</button>
        <button type="button" class="btn btn-primary" (click)="saveStatus()" [disabled]="busy()">{{ 'common.save' | t }}</button>
      </div>
    </hms-drawer>
  `,
})
export class PatientDocumentsComponent implements OnChanges {
  private readonly api = inject(ClinicalDocumentsService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly pdfService = inject(PdfService);
  private readonly auth = inject(AuthService);

  @Input({ required: true }) patientId!: number;
  /** Pre-fills new documents with the visit (when opened from a visit). */
  @Input() visitId: number | null = null;

  readonly isDoctor = this.auth.hasRole('Doctor');
  readonly canFollow = ['Doctor', 'Reception', 'SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r));
  readonly certTypes: CertificateType[] = ['SickLeave', 'FitnessCertificate', 'SchoolExcuse', 'General'];
  readonly specialties = SPECIALTIES;

  readonly data = signal<PatientDocuments | null>(null);
  readonly loading = signal(false);
  readonly busy = signal(false);
  readonly certOpen = signal(false);
  readonly refOpen = signal(false);
  readonly statusFor = signal<Referral | null>(null);

  cert: IssueCertificate = this.emptyCert();
  ref: IssueReferral = this.emptyRef();
  newStatus: ReferralStatus = 'Scheduled';
  statusNote = '';

  ngOnChanges(): void {
    if (this.patientId) this.load();
  }

  private t(key: string): string {
    return this.i18n.t(key);
  }

  load(): void {
    this.loading.set(true);
    this.api.forPatient(this.patientId).subscribe({
      next: (d) => {
        this.data.set(d);
        this.loading.set(false);
      },
      error: (e) => {
        this.loading.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  private emptyCert(): IssueCertificate {
    const today = new Date();
    const end = new Date(today);
    end.setDate(end.getDate() + 2);
    return { patientId: 0, type: 'SickLeave', validFrom: iso(today), validTo: iso(end), showDiagnosis: false, diagnosisCode: null, diagnosis: null, recommendation: null };
  }

  private emptyRef(): IssueReferral {
    return { patientId: 0, toSpecialty: '', urgency: 'Routine', reason: '', clinicalSummary: null, toInstitution: null, toDoctor: null, diagnosisCode: null, diagnosis: null };
  }

  openCertificate(): void {
    this.cert = { ...this.emptyCert(), patientId: this.patientId, visitId: this.visitId };
    this.certOpen.set(true);
  }

  openReferral(): void {
    this.ref = { ...this.emptyRef(), patientId: this.patientId, visitId: this.visitId };
    this.refOpen.set(true);
  }

  setDays(n: number): void {
    const from = new Date(this.cert.validFrom || iso(new Date()));
    from.setDate(from.getDate() + n - 1);
    this.cert.validTo = iso(from);
  }

  saveCertificate(): void {
    const body: IssueCertificate = {
      ...this.cert,
      validTo: this.cert.validTo || null,
      recommendation: this.cert.recommendation?.trim() || null,
    };
    this.busy.set(true);
    this.api.issueCertificate(body).subscribe({
      next: (c) => {
        this.busy.set(false);
        this.certOpen.set(false);
        this.feedback.success(`${this.t('docs.issued')} ${c.number}`);
        this.pdf('certificates', c.id);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  saveReferral(): void {
    this.busy.set(true);
    this.api.issueReferral({ ...this.ref, toSpecialty: this.ref.toSpecialty.trim(), reason: this.ref.reason.trim() }).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.refOpen.set(false);
        this.feedback.success(`${this.t('docs.issued')} ${r.number}`);
        this.pdf('referrals', r.id);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  async cancelCertificate(c: MedicalCertificate): Promise<void> {
    const reason = window.prompt(`${this.t('docs.cancelReason')} (${c.number})`);
    if (!reason?.trim()) return;
    if (!(await this.feedback.confirm({ title: `${this.t('docs.cancelConfirm')} ${c.number}?`, danger: true, confirmText: this.t('common.cancel') }))) return;
    this.api.cancelCertificate(c.id, reason.trim()).subscribe({
      next: () => {
        this.feedback.success(this.t('docs.cancelled'));
        this.load();
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  openStatus(r: Referral): void {
    this.newStatus = r.status === 'Issued' ? 'Scheduled' : 'Completed';
    this.statusNote = '';
    this.statusFor.set(r);
  }

  saveStatus(): void {
    const r = this.statusFor();
    if (!r) return;
    this.busy.set(true);
    this.api.referralStatus(r.id, this.newStatus, this.statusNote.trim() || null).subscribe({
      next: () => {
        this.busy.set(false);
        this.statusFor.set(null);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  referralTone(s: ReferralStatus): Tone {
    return s === 'Completed' ? 'success' : s === 'Cancelled' ? 'danger' : s === 'Scheduled' ? 'info' : 'warning';
  }

  pdf(kind: 'certificates' | 'referrals', id: number): void {
    this.pdfService.open(this.api.pdfPath(kind, id)).subscribe({ error: (e) => this.feedback.error(apiErrorMessage(e)) });
  }
}
