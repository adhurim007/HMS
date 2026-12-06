import { Component } from '@angular/core';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { NgIf } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { HttpErrorResponse } from '@angular/common/http';
import { tr } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
    selector: 'app-login-page',
    imports: [ReactiveFormsModule, RouterLink, NgIf, TranslatePipe],
    templateUrl: './login.page.html',
    styleUrl: './login.page.scss'
})
export class LoginPage {
  readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
    code: [''],
  });
  /** The password was accepted; the authenticator (or recovery) code is asked next. */
  needsCode = false;
  showPassword = false;
  year = new Date().getFullYear();
  errorMessage = '';
  loading = false;

  constructor(
    private readonly fb: FormBuilder,
    private readonly auth: AuthService,
    private readonly router: Router,
    route: ActivatedRoute,
  ) {
    this.resetDone = route.snapshot.queryParamMap.has('reset');
  }

  /** Arrived here after setting a new password from the e-mailed link. */
  readonly resetDone: boolean;

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.errorMessage = '';
    this.loading = true;
    const { email, password, code } = this.form.value;
    if (this.needsCode && !(code ?? '').trim()) {
      this.loading = false;
      this.errorMessage = tr('auth.login.codeRequired');
      return;
    }

    this.auth.login(email!, password!, this.needsCode ? code : null).subscribe({
      next: (outcome) => {
        this.loading = false;
        if (outcome === 'twoFactor') {
          this.needsCode = true;
          setTimeout(() => document.getElementById('code-input')?.focus());
          return;
        }
        // Patients have their own portal; staff go to their dashboard.
        this.router.navigateByUrl(this.auth.hasRole('Patient') ? '/portal' : '/dashboard');
      },
      error: (err) => {
        this.loading = false;
        this.errorMessage = this.loginError(err);
      },
    });
  }

  /** Back to e-mail and password (another account, or a mistyped address). */
  restart(): void {
    this.needsCode = false;
    this.errorMessage = '';
    this.form.patchValue({ code: '', password: '' });
  }

  /** A readable reason instead of the raw HTTP text ("Http failure response … 401"). */
  private loginError(err: unknown): string {
    if (err instanceof HttpErrorResponse && err.status === 401) {
      const message = (err.error as { message?: string } | null)?.message ?? '';
      if (/lock|bllok/i.test(message)) return tr('auth.login.locked');
      if (this.needsCode) return tr('auth.login.codeInvalid');
      return tr('auth.login.invalid');
    }
    return apiErrorMessage(err, tr('auth.login.failed'));
  }
}

