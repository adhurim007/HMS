import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ClinicalDocumentsService, DocumentVerification } from './clinical-documents.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';

/**
 * Public page (no sign-in): employers, schools and other clinics check a printed certificate or referral by the code
 * at the bottom of the document. Only validity, dates, the doctor and the patient's initials are shown.
 */
@Component({
  selector: 'app-verify-document',
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`:host { display: block; min-height: 100vh; background: var(--vz-body-bg); } .box { max-width: 520px; } .code { letter-spacing: .12em; }`],
  template: `
    <div class="container box py-5">
      <div class="text-center mb-4">
        <i class="ri-shield-check-line display-6 text-primary"></i>
        <h3 class="mt-2 mb-1">{{ 'verify.title' | t }}</h3>
        <p class="text-muted mb-0">{{ 'verify.subtitle' | t }}</p>
      </div>

      <form class="d-flex gap-2 mb-4" (ngSubmit)="check()">
        <input class="form-control text-uppercase code" name="code" [(ngModel)]="code" placeholder="XXXXX-XXXXX" [attr.aria-label]="'verify.code' | t" autocomplete="off" />
        <button type="submit" class="btn btn-primary" [disabled]="busy()">{{ 'verify.check' | t }}</button>
      </form>

      @if (error()) {
        <div class="alert alert-danger" role="alert"><i class="ri-close-circle-line me-1"></i>{{ error() }}</div>
      }
      @if (result(); as r) {
        <div class="card border-2" [class.border-success]="r.isValid" [class.border-danger]="!r.isValid">
          <div class="card-body">
            <div class="d-flex align-items-center gap-2 mb-3">
              <i class="fs-2" [ngClass]="r.isValid ? 'ri-checkbox-circle-fill text-success' : 'ri-close-circle-fill text-danger'"></i>
              <div>
                <div class="fs-5 fw-semibold">{{ r.statusText }}</div>
                <div class="text-muted small">{{ r.kind }} · {{ r.number }}</div>
              </div>
            </div>
            <dl class="row mb-0 small">
              <dt class="col-5 fw-normal text-muted">{{ 'verify.issued' | t }}</dt><dd class="col-7">{{ r.issuedAt | date: 'dd.MM.yyyy' }}</dd>
              @if (r.validFrom) {
                <dt class="col-5 fw-normal text-muted">{{ 'verify.period' | t }}</dt>
                <dd class="col-7">{{ r.validFrom | date: 'dd.MM.yyyy' }}@if (r.validTo) { – {{ r.validTo | date: 'dd.MM.yyyy' }}}</dd>
              }
              <dt class="col-5 fw-normal text-muted">{{ 'verify.patient' | t }}</dt><dd class="col-7">{{ r.patientInitials }}@if (r.patientBirthYear) { · {{ r.patientBirthYear }}}</dd>
              <dt class="col-5 fw-normal text-muted">{{ 'verify.doctor' | t }}</dt><dd class="col-7">{{ r.doctorName || '—' }}</dd>
              <dt class="col-5 fw-normal text-muted">{{ 'verify.institution' | t }}</dt><dd class="col-7">{{ r.hospitalName || '—' }}</dd>
            </dl>
          </div>
        </div>
        <p class="small text-muted mt-2">{{ 'verify.privacy' | t }}</p>
      }
      <p class="text-center mt-4"><a routerLink="/auth/login" class="small">{{ 'verify.toLogin' | t }}</a></p>
    </div>
  `,
})
export class VerifyDocumentPage implements OnInit {
  private readonly api = inject(ClinicalDocumentsService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly result = signal<DocumentVerification | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  code = '';

  ngOnInit(): void {
    const c = this.route.snapshot.paramMap.get('code');
    if (c) {
      this.code = c;
      this.check();
    }
  }

  check(): void {
    const c = this.code.trim();
    if (!c) return;
    this.busy.set(true);
    this.error.set(null);
    this.result.set(null);
    this.router.navigate(['/verify', c.toUpperCase()], { replaceUrl: true });
    this.api.verify(c).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.result.set(r);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }
}
