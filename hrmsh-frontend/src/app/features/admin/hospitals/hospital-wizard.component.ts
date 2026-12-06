import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../../environments/environment';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DrawerComponent, FeedbackService } from '../../../shared/ui';

export const OPTIONAL_MODULES = ['appointments', 'queue', 'laboratory', 'inpatient', 'insurance', 'pharmacy'] as const;

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PHONE = /^[0-9+()\- /]*$/;
const FISCAL = /^[0-9A-Za-z\- ]*$/;

function emptyForm() {
  return {
    name: '', code: '', legalName: '', taxNumber: '', businessNumber: '', address: '', city: '', phone: '', email: '',
    facilityName: '', facilityAddress: '', departments: '', adminEmail: '', adminPassword: '', adminPassword2: '',
    brandColor: '#1F4E79', documentFooter: '',
    modules: Object.fromEntries(OPTIONAL_MODULES.map((m) => [m, true])) as Record<string, boolean>,
  };
}

/** Registers a new hospital in five steps; nothing is saved until the last one. */
@Component({
  selector: 'app-hospital-wizard',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, TranslatePipe, DrawerComponent],
  template: `
<hms-drawer [open]="open()" size="wide" [title]="'hospWizard.title' | t" [subtitle]="stepLabel()" (closed)="closed.emit()">
  <div class="progress mb-3" style="height: 4px" aria-hidden="true"><div class="progress-bar" [style.width.%]="(step() + 1) * 100 / steps.length"></div></div>
  @if (error()) { <div class="alert alert-danger" role="alert">{{ error() }}</div> }

  <div class="row g-3" (keydown.enter)="onEnter($event)">
  @switch (step()) {
    @case (0) {
      <div class="col-md-8"><label class="form-label" for="hw-name">{{ 'hospWizard.name' | t }} *</label><input id="hw-name" class="form-control" maxlength="200" [(ngModel)]="f.name" /></div>
      <div class="col-md-4"><label class="form-label" for="hw-code">{{ 'hospWizard.code' | t }}</label><input id="hw-code" class="form-control" maxlength="50" [(ngModel)]="f.code" /></div>
      <div class="col-12"><label class="form-label" for="hw-legal">{{ 'hospWizard.legalName' | t }}</label><input id="hw-legal" class="form-control" maxlength="200" [(ngModel)]="f.legalName" /></div>
      <div class="col-md-6"><label class="form-label" for="hw-tax">{{ 'hospWizard.taxNumber' | t }}</label><input id="hw-tax" class="form-control" maxlength="50" [(ngModel)]="f.taxNumber" /></div>
      <div class="col-md-6"><label class="form-label" for="hw-biz">{{ 'hospWizard.businessNumber' | t }}</label><input id="hw-biz" class="form-control" maxlength="50" [(ngModel)]="f.businessNumber" /></div>
      <div class="col-md-8"><label class="form-label" for="hw-addr">{{ 'hospWizard.address' | t }}</label><input id="hw-addr" class="form-control" maxlength="500" [(ngModel)]="f.address" /></div>
      <div class="col-md-4"><label class="form-label" for="hw-city">{{ 'hospWizard.city' | t }}</label><input id="hw-city" class="form-control" maxlength="100" [(ngModel)]="f.city" /></div>
      <div class="col-md-6"><label class="form-label" for="hw-phone">{{ 'hospWizard.phone' | t }}</label><input id="hw-phone" class="form-control" maxlength="50" [(ngModel)]="f.phone" /></div>
      <div class="col-md-6"><label class="form-label" for="hw-email">{{ 'hospWizard.email' | t }}</label><input id="hw-email" type="email" class="form-control" maxlength="200" [(ngModel)]="f.email" /></div>
    }
    @case (1) {
      <div class="col-12"><label class="form-label" for="hw-fac">{{ 'hospWizard.facilityName' | t }} *</label><input id="hw-fac" class="form-control" maxlength="200" [(ngModel)]="f.facilityName" /></div>
      <div class="col-12"><label class="form-label" for="hw-faddr">{{ 'hospWizard.facilityAddress' | t }}</label><input id="hw-faddr" class="form-control" maxlength="500" [(ngModel)]="f.facilityAddress" [placeholder]="f.address" /></div>
      <div class="col-12"><label class="form-label" for="hw-deps">{{ 'hospWizard.departments' | t }}</label><textarea id="hw-deps" class="form-control" rows="6" [(ngModel)]="f.departments"></textarea>
        <div class="form-text">{{ 'hospWizard.departmentsHint' | t }}</div></div>
    }
    @case (2) {
      <div class="col-12 text-muted small">{{ 'hospWizard.adminHint' | t }}</div>
      <div class="col-12"><label class="form-label" for="hw-aemail">{{ 'hospWizard.adminEmail' | t }} *</label><input id="hw-aemail" type="email" class="form-control" maxlength="256" autocomplete="off" [(ngModel)]="f.adminEmail" /></div>
      <div class="col-md-6"><label class="form-label" for="hw-pw">{{ 'hospWizard.adminPassword' | t }} *</label><input id="hw-pw" type="password" class="form-control" autocomplete="new-password" [(ngModel)]="f.adminPassword" /></div>
      <div class="col-md-6"><label class="form-label" for="hw-pw2">{{ 'hospWizard.adminPassword2' | t }} *</label><input id="hw-pw2" type="password" class="form-control" autocomplete="new-password" [(ngModel)]="f.adminPassword2" /></div>
    }
    @case (3) {
      <div class="col-md-4"><label class="form-label" for="hw-color">{{ 'hospWizard.brandColor' | t }}</label><input id="hw-color" type="color" class="form-control form-control-color w-100" [(ngModel)]="f.brandColor" /></div>
      <div class="col-md-8"><label class="form-label" for="hw-logo">{{ 'hospWizard.logo' | t }}</label><input id="hw-logo" type="file" class="form-control" accept="image/png,image/jpeg,image/webp" (change)="onLogo($event)" />
        <div class="form-text">{{ logo()?.name ?? ('hospWizard.logoHint' | t) }}</div></div>
      <div class="col-12"><label class="form-label" for="hw-foot">{{ 'hospWizard.documentFooter' | t }}</label><input id="hw-foot" class="form-control" maxlength="500" [(ngModel)]="f.documentFooter" /></div>
    }
    @case (4) {
      <div class="col-12 text-muted small">{{ 'hospModules.hint' | t }}</div>
      @for (m of modules; track m) {
        <div class="col-md-6"><div class="form-check form-switch">
          <input class="form-check-input" type="checkbox" role="switch" [id]="'hw-m-' + m" [(ngModel)]="f.modules[m]" />
          <label class="form-check-label" [for]="'hw-m-' + m">{{ ('perm.module.' + m) | t }}</label>
        </div></div>
      }
      <div class="col-12"><div class="border rounded p-2 small">
        <strong>{{ f.name }}</strong> · {{ f.facilityName }} · {{ f.adminEmail }}
      </div></div>
    }
  }
  </div>

  <ng-container drawer-footer>
    @if (step() > 0) { <button type="button" class="btn btn-light me-auto" [disabled]="busy()" (click)="back()">{{ 'hospWizard.back' | t }}</button> }
    <button type="button" class="btn btn-light" [disabled]="busy()" (click)="closed.emit()">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="next()">{{ (step() === steps.length - 1 ? 'hospWizard.finish' : 'hospWizard.next') | t }}</button>
  </ng-container>
</hms-drawer>
  `,
})
export class HospitalWizardComponent {
  readonly open = input(false);
  readonly closed = output<void>();
  readonly done = output<void>();

  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  readonly steps = ['hospital', 'facility', 'admin', 'brand', 'modules'];
  readonly modules = OPTIONAL_MODULES;
  readonly step = signal(0);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly logo = signal<File | null>(null);
  readonly stepLabel = computed(() => `${this.step() + 1}/${this.steps.length} · ${this.i18n.t('hospWizard.step.' + this.steps[this.step()])}`);
  f = emptyForm();

  constructor() {
    // Every opening starts clean (and no password stays in memory after closing).
    effect(() => {
      this.open();
      this.f = emptyForm();
      this.step.set(0);
      this.error.set(null);
      this.logo.set(null);
    }, { allowSignalWrites: true });
  }

  onLogo(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0] ?? null;
    if (file && (!/^image\/(png|jpeg|webp)$/.test(file.type) || file.size > 512 * 1024)) {
      (event.target as HTMLInputElement).value = '';
      this.logo.set(null);
      this.error.set(this.i18n.t('hospWizard.errors.logo'));
      return;
    }
    this.error.set(null);
    this.logo.set(file);
  }

  onEnter(event: Event): void {
    const tag = (event.target as HTMLElement).tagName;
    if (tag !== 'INPUT' || (event.target as HTMLInputElement).type === 'file') return;
    event.preventDefault();
    this.next();
  }

  back(): void {
    this.error.set(null);
    this.step.update((s) => s - 1);
  }

  next(): void {
    if (this.busy()) return;
    const key = this.problem();
    this.error.set(key ? this.i18n.t('hospWizard.errors.' + key) : null);
    if (key) return;
    if (this.step() === 0 && !this.f.facilityName.trim()) this.f.facilityName = this.f.name.trim();
    if (this.step() < this.steps.length - 1) this.step.update((s) => s + 1);
    else this.save();
  }

  /** What is wrong on the current step (translation key), or null. */
  private problem(): string | null {
    const f = this.f;
    switch (this.step()) {
      case 0:
        if (!f.name.trim()) return 'name';
        if (!FISCAL.test(f.taxNumber) || !FISCAL.test(f.businessNumber)) return 'numbers';
        if (!PHONE.test(f.phone)) return 'phone';
        return f.email.trim() && !EMAIL.test(f.email.trim()) ? 'email' : null;
      case 1:
        if (!f.facilityName.trim()) return 'facility';
        return this.departmentList().length > 50 ? 'departments' : null;
      case 2:
        if (!EMAIL.test(f.adminEmail.trim())) return 'email';
        if (f.adminPassword.length < 8) return 'password';
        return f.adminPassword !== f.adminPassword2 ? 'passwordMatch' : null;
      default:
        return null;
    }
  }

  private departmentList(): string[] {
    return this.f.departments.split(/[\n,;]/).map((d) => d.trim()).filter((d) => d);
  }

  private save(): void {
    const { departments, adminPassword2, modules, ...rest } = this.f;
    const body = { ...rest, departments: this.departmentList(), activeModules: OPTIONAL_MODULES.filter((m) => modules[m]) };
    this.busy.set(true);
    this.http.post<{ data: { hospitalId: number } }>(`${environment.apiUrl}/Hospitals/register`, body).subscribe({
      next: (r) => {
        const file = this.logo();
        if (!file) return this.finish(null);
        const form = new FormData();
        form.append('file', file);
        // The hospital exists by now; a logo that fails can be added later in its settings.
        this.http.post(`${environment.apiUrl}/hospital-settings/logo?hospitalId=${r.data.hospitalId}`, form).subscribe({
          next: () => this.finish(null),
          error: () => this.finish('hospWizard.logoFailed'),
        });
      },
      error: (e) => { this.busy.set(false); this.error.set(apiErrorMessage(e)); },
    });
  }

  private finish(warning: string | null): void {
    this.busy.set(false);
    if (warning) this.feedback.warning(this.i18n.t(warning));
    else this.feedback.success(this.i18n.t('hospWizard.done'));
    this.done.emit();
  }
}
