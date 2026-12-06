import { Component } from '@angular/core';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { NgIf } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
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
  });
  showPassword = false;
  year = new Date().getFullYear();
  errorMessage = '';
  loading = false;

  constructor(
    private readonly fb: FormBuilder,
    private readonly auth: AuthService,
    private readonly router: Router,
  ) {}

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.errorMessage = '';
    this.loading = true;
    const { email, password } = this.form.value;

    this.auth.login(email!, password!).subscribe({
      next: () => {
        this.loading = false;
        // Patients have their own portal; staff go to their dashboard.
        this.router.navigateByUrl(this.auth.hasRole('Patient') ? '/portal' : '/dashboard');
      },
      error: (err) => {
        this.loading = false;
        this.errorMessage = this.loginError(err);
      },
    });
  }

  /** A readable reason instead of the raw HTTP text ("Http failure response … 401"). */
  private loginError(err: unknown): string {
    if (err instanceof HttpErrorResponse && err.status === 401) {
      const message = (err.error as { message?: string } | null)?.message ?? '';
      return /lock|bllok/i.test(message) ? tr('auth.login.locked') : tr('auth.login.invalid');
    }
    return apiErrorMessage(err, tr('auth.login.failed'));
  }
}

