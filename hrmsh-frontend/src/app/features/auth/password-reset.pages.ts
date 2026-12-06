import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { tr } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

const SHELL_STYLES = `
  .wrap { min-height: 100vh; display: flex; align-items: center; justify-content: center; background: var(--bs-tertiary-bg, #f3f6f9); padding: 1rem; }
  .card { width: 100%; max-width: 26rem; }
`;

/** Asks for the e-mail and sends a reset link; the answer is the same whether or not the address has an account. */
@Component({
  selector: 'app-forgot-password-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, TranslatePipe],
  styles: [SHELL_STYLES],
  template: `
<div class="wrap">
  <div class="card shadow-sm">
    <div class="card-body p-4">
      <h5 class="text-primary">{{ 'auth.forgot.title' | t }}</h5>
      @if (sent()) {
        <div class="alert alert-success small mt-3" role="status">{{ 'auth.forgot.sent' | t }}</div>
      } @else {
        <p class="text-muted small">{{ 'auth.forgot.subtitle' | t }}</p>
        <form (ngSubmit)="submit()">
          <label class="form-label" for="fp-email">{{ 'auth.login.email' | t }}</label>
          <input id="fp-email" name="email" type="email" class="form-control mb-3" autocomplete="email" [(ngModel)]="email" />
          @if (error()) { <div class="alert alert-danger py-2 small" role="alert">{{ error() }}</div> }
          <button type="submit" class="btn btn-success w-100" [disabled]="busy()">{{ 'auth.forgot.send' | t }}</button>
        </form>
      }
      <div class="text-center mt-3"><a routerLink="/auth/login" class="small">{{ 'auth.forgot.back' | t }}</a></div>
    </div>
  </div>
</div>
  `,
})
export class ForgotPasswordPage {
  private readonly auth = inject(AuthService);
  email = '';
  readonly busy = signal(false);
  readonly sent = signal(false);
  readonly error = signal<string | null>(null);

  submit(): void {
    if (!EMAIL.test(this.email.trim())) {
      this.error.set(tr('auth.login.emailInvalid'));
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.auth.forgotPassword(this.email.trim()).subscribe({
      next: () => { this.busy.set(false); this.sent.set(true); },
      error: (e) => { this.busy.set(false); this.error.set(apiErrorMessage(e, tr('auth.forgot.failed'))); },
    });
  }
}

/** Sets a new password with the token from the e-mailed link. */
@Component({
  selector: 'app-reset-password-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, TranslatePipe],
  styles: [SHELL_STYLES],
  template: `
<div class="wrap">
  <div class="card shadow-sm">
    <div class="card-body p-4">
      <h5 class="text-primary">{{ 'auth.reset.title' | t }}</h5>
      @if (!token) {
        <div class="alert alert-warning small mt-3">{{ 'auth.reset.badLink' | t }}</div>
      } @else {
        <p class="text-muted small">{{ email }}</p>
        <form (ngSubmit)="submit()">
          <label class="form-label" for="rp-new">{{ 'auth.reset.newPassword' | t }}</label>
          <input id="rp-new" name="pw" type="password" class="form-control mb-2" autocomplete="new-password" [(ngModel)]="password" />
          <label class="form-label" for="rp-again">{{ 'auth.reset.repeat' | t }}</label>
          <input id="rp-again" name="pw2" type="password" class="form-control mb-2" autocomplete="new-password" [(ngModel)]="repeat" />
          <div class="form-text mb-3">{{ 'auth.reset.rules' | t }}</div>
          @if (error()) { <div class="alert alert-danger py-2 small" role="alert">{{ error() }}</div> }
          <button type="submit" class="btn btn-success w-100" [disabled]="busy()">{{ 'auth.reset.save' | t }}</button>
        </form>
      }
      <div class="text-center mt-3"><a routerLink="/auth/login" class="small">{{ 'auth.forgot.back' | t }}</a></div>
    </div>
  </div>
</div>
  `,
})
export class ResetPasswordPage implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  email = '';
  token = '';
  password = '';
  repeat = '';
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  ngOnInit(): void {
    const q = this.route.snapshot.queryParamMap;
    this.email = q.get('email') ?? '';
    this.token = q.get('token') ?? '';
    if (!this.email) this.token = '';
  }

  submit(): void {
    if (this.password.length < 8) { this.error.set(tr('auth.reset.tooShort')); return; }
    if (this.password !== this.repeat) { this.error.set(tr('auth.reset.mismatch')); return; }
    this.busy.set(true);
    this.error.set(null);
    this.auth.resetPassword(this.email, this.token, this.password).subscribe({
      next: () => {
        this.busy.set(false);
        this.router.navigate(['/auth/login'], { queryParams: { reset: 1 } });
      },
      error: (e) => { this.busy.set(false); this.error.set(apiErrorMessage(e, tr('auth.reset.failed'))); },
    });
  }
}
