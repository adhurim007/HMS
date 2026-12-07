import { FIELD_ERRORS } from '../../shared/forms/field-errors';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { PortalService } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Public page: create the portal account with the code from the reception desk. */
@Component({
    selector: 'app-portal-activate',
    imports: [CommonModule, ReactiveFormsModule, FIELD_ERRORS, RouterLink, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    styles: [`:host { display: block; min-height: 100vh; background: var(--vz-body-bg); } .box { max-width: 480px; }`],
    template: `
    <div class="container box py-5">
      <div class="text-center mb-4">
        <i class="ri-heart-pulse-line display-6 text-primary"></i>
        <h3 class="mt-2 mb-1">{{ 'ui.createYourPatientAccount' | t }}</h3>
        <p class="text-muted mb-0">{{ 'ui.useTheCodeYouReceivedFromThe' | t }}</p>
      </div>

      <div class="card" *ngIf="!done(); else doneTpl">
        <form class="card-body" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>
          <div class="mb-3">
            <label class="form-label" for="pa-code">{{ 'ui.activationCode' | t }}</label>
            <input id="pa-code" class="form-control text-uppercase" formControlName="code" placeholder="XXXX-XXXX" autocomplete="one-time-code" />
          </div>
          <div class="row g-2 mb-3">
            <div class="col-sm-6">
              <label class="form-label" for="pa-mrn">{{ 'ui.recordNumber' | t }}</label>
              <input id="pa-mrn" class="form-control" formControlName="medicalRecordNumber" />
            </div>
            <div class="col-sm-6">
              <label class="form-label" for="pa-dob">{{ 'ui.dateOfBirth' | t }}</label>
              <input id="pa-dob" type="date" class="form-control" formControlName="dateOfBirth" autocomplete="bday" />
            </div>
          </div>
          <div class="mb-3">
            <label class="form-label" for="pa-email">{{ 'ui.emailYourSignInName' | t }}</label>
            <input id="pa-email" type="email" class="form-control" formControlName="email" autocomplete="email" />
          </div>
          <div class="mb-3">
            <label class="form-label" for="pa-pw">{{ 'ui.password' | t }}</label>
            <input id="pa-pw" type="password" class="form-control" formControlName="password" autocomplete="new-password" aria-describedby="pa-pw-help" />
            <div id="pa-pw-help" class="form-text">{{ 'ui.atLeast8CharactersWithUpperAnd' | t }}</div>
          </div>
          <div class="mb-3">
            <label class="form-label" for="pa-pw2">{{ 'ui.repeatPassword' | t }}</label>
            <input id="pa-pw2" type="password" class="form-control" formControlName="confirm" autocomplete="new-password" />
            <div class="text-danger small mt-1" *ngIf="form.touched && mismatch()">{{ 'ui.thePasswordsDoNotMatch' | t }}</div>
          </div>
          <button type="submit" class="btn btn-primary w-100" [disabled]="busy()">{{ busy() ? ('ui.creating2' | t) : ('ui.createAccount' | t) }}</button>
          <div class="text-danger small mt-2" *ngIf="form.touched && form.invalid">{{ 'ui.pleaseFillInEveryField' | t }}</div>
        </form>
      </div>
      <ng-template #doneTpl>
        <div class="alert alert-success" role="status">
          <h5 class="alert-heading">{{ 'ui.yourAccountIsReady' | t }}</h5>
          <p class="mb-2">{{ 'ui.youCanNowSignInWithYour' | t }}</p>
          <a routerLink="/auth/login" class="btn btn-success">{{ 'ui.signIn' | t }}</a>
        </div>
      </ng-template>
      <p class="text-center mt-3"><a routerLink="/auth/login">{{ 'ui.backToSignIn' | t }}</a></p>
    </div>
  `
})
export class PortalActivatePage {
  private readonly portal = inject(PortalService);
  private readonly fb = inject(FormBuilder);
  readonly busy = signal(false);
  readonly done = signal(false);
  readonly error = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    code: ['', Validators.required],
    medicalRecordNumber: ['', Validators.required],
    dateOfBirth: ['', Validators.required],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8)]],
    confirm: ['', Validators.required],
  });

  mismatch(): boolean {
    const v = this.form.getRawValue();
    return !!v.confirm && v.password !== v.confirm;
  }

  submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.mismatch()) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.error.set(null);
    this.portal
      .activate({ code: v.code.trim(), medicalRecordNumber: v.medicalRecordNumber.trim(), dateOfBirth: v.dateOfBirth, email: v.email.trim(), password: v.password })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.done.set(true);
        },
        error: (e) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(e));
        },
      });
  }
}
