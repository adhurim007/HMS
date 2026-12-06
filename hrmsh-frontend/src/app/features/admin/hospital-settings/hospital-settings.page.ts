import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { map } from 'rxjs';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { AuthService } from '../../../core/services/auth.service';
import { ApiService } from '../../../core/services/api.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { FeedbackService, PageHeaderComponent, SkeletonComponent } from '../../../shared/ui';
import { HospitalSettings, HospitalSettingsApi, HospitalSettingsUpdate } from './hospital-settings.api';

/** Every editable field as a string (empty = not set). */
type Form = { [K in Exclude<keyof HospitalSettingsUpdate, 'hospitalId'>]-?: string };

const EMPTY: Form = {
  name: '', legalName: '', taxNumber: '', businessNumber: '', address: '', city: '', phone: '', email: '',
  website: '', bankName: '', bankAccount: '', brandColor: '#0E7C7B', documentFooter: '',
  discountLimitStaffPercent: '10', discountLimitFinancePercent: '25',
};

const MAX_LOGO_BYTES = 512 * 1024;
const LOGO_TYPES = ['image/png', 'image/jpeg', 'image/webp'];

/**
 * Hospital settings: identity, legal numbers, contacts, bank and the branding every printed document uses
 * (logo, colour, footer). The preview shows the document header as it will print.
 */
@Component({
  selector: 'app-hospital-settings-page',
  imports: [FormsModule, DatePipe, TranslatePipe, PageHeaderComponent, SkeletonComponent],
  templateUrl: './hospital-settings.page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HospitalSettingsPage implements OnInit {
  private readonly api = inject(HospitalSettingsApi);
  private readonly core = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly destroyRef = inject(DestroyRef);

  readonly isSuperAdmin = this.auth.hasRole('SuperAdmin');
  readonly hospitals = signal<{ id: number; name: string }[]>([]);
  readonly hospitalId = signal<number | null>(null);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly logoBusy = signal(false);
  readonly settings = signal<HospitalSettings | null>(null);
  readonly logoUrl = signal<string | null>(null);
  readonly submitted = signal(false);

  /** The form is a plain object edited with ngModel; `version` bumps on every change so computed() sees it. */
  form: Form = { ...EMPTY };
  private readonly version = signal(0);
  private saved = JSON.stringify(EMPTY);

  readonly dirty = computed(() => (this.version(), JSON.stringify(this.form) !== this.saved));
  readonly preview = computed(() => (this.version(), { ...this.form }));
  readonly accent = computed(() => (this.version(), /^#[0-9A-Fa-f]{6}$/.test(this.form.brandColor) ? this.form.brandColor : '#0E7C7B'));

  ngOnInit(): void {
    if (this.isSuperAdmin) {
      this.core
        .get<{ items?: { id: number; name: string }[] }>('Hospitals', { pageSize: '200', sortBy: 'name' })
        .pipe(map((r) => r.items ?? []), takeUntilDestroyed(this.destroyRef))
        .subscribe((list) => {
          this.hospitals.set(list);
          if (list.length) this.selectHospital(list[0].id);
          else this.loading.set(false);
        });
    } else {
      this.load();
    }
  }

  /** Non-empty parts joined for the preview lines. */
  join(parts: (string | null | undefined)[], separator = ' · '): string {
    return parts.map((p) => (p ?? '').trim()).filter((p) => p.length > 0).join(separator);
  }

  changed(): void {
    this.version.update((v) => v + 1);
  }

  async selectHospital(id: number): Promise<void> {
    if (this.dirty() && !(await this.feedback.confirm({ title: this.i18n.t('hospitalSettings.discardTitle'), message: this.i18n.t('hospitalSettings.discardText'), confirmText: this.i18n.t('hospitalSettings.discard'), danger: true }))) {
      return;
    }
    this.hospitalId.set(id);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.api
      .get(this.hospitalId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => {
          this.apply(s);
          this.loading.set(false);
        },
        error: (err) => {
          this.loading.set(false);
          this.feedback.error(apiErrorMessage(err));
        },
      });
  }

  // ---------- validation (the server checks the same rules)
  fieldError(field: 'name' | 'email' | 'brandColor' | 'phone' | 'website' | 'discountLimitStaffPercent' | 'discountLimitFinancePercent'): string | null {
    const v = (this.form[field] ?? '').trim();
    switch (field) {
      case 'discountLimitStaffPercent':
      case 'discountLimitFinancePercent': {
        const n = Number(v.replace(',', '.'));
        return v !== '' && Number.isFinite(n) && n >= 0 && n <= 100 ? null : 'hospitalSettings.errors.discountLimit';
      }
      case 'name':
        return v ? null : 'hospitalSettings.errors.nameRequired';
      case 'email':
        return !v || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v) ? null : 'hospitalSettings.errors.email';
      case 'brandColor':
        return !v || /^#[0-9A-Fa-f]{6}$/.test(v) ? null : 'hospitalSettings.errors.color';
      case 'phone':
        return !v || /^[0-9+()\- /]+$/.test(v) ? null : 'hospitalSettings.errors.phone';
      case 'website':
        return null;
    }
  }

  get valid(): boolean {
    return !this.fieldError('name') && !this.fieldError('email') && !this.fieldError('brandColor') && !this.fieldError('phone') &&
      !this.fieldError('discountLimitStaffPercent') && !this.fieldError('discountLimitFinancePercent');
  }

  save(): void {
    this.submitted.set(true);
    if (!this.valid) {
      this.feedback.warning(this.i18n.t('hospitalSettings.fixErrors'));
      return;
    }
    this.saving.set(true);
    this.api
      .update({
        ...this.form,
        discountLimitStaffPercent: Number(this.form.discountLimitStaffPercent.replace(',', '.')),
        discountLimitFinancePercent: Number(this.form.discountLimitFinancePercent.replace(',', '.')),
        hospitalId: this.hospitalId(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => {
          this.saving.set(false);
          this.apply(s, false);
          this.feedback.success(this.i18n.t('hospitalSettings.saved'));
        },
        error: (err) => {
          this.saving.set(false);
          this.feedback.error(apiErrorMessage(err));
        },
      });
  }

  reset(): void {
    this.form = JSON.parse(this.saved);
    this.submitted.set(false);
    this.changed();
  }

  // ---------- logo
  onLogoPicked(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (!LOGO_TYPES.includes(file.type)) {
      this.feedback.warning(this.i18n.t('hospitalSettings.logoType'));
      return;
    }
    if (file.size > MAX_LOGO_BYTES) {
      this.feedback.warning(this.i18n.t('hospitalSettings.logoSize'));
      return;
    }
    this.logoBusy.set(true);
    this.api
      .uploadLogo(this.hospitalId(), file)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => {
          this.logoBusy.set(false);
          this.settings.set(s);
          this.loadLogo();
          this.feedback.success(this.i18n.t('hospitalSettings.logoSaved'));
        },
        error: (err) => {
          this.logoBusy.set(false);
          this.feedback.error(apiErrorMessage(err));
        },
      });
  }

  async removeLogo(): Promise<void> {
    if (!(await this.feedback.confirm({ title: this.i18n.t('hospitalSettings.removeLogoTitle'), confirmText: this.i18n.t('hospitalSettings.removeLogo'), danger: true }))) {
      return;
    }
    this.logoBusy.set(true);
    this.api
      .deleteLogo(this.hospitalId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => {
          this.logoBusy.set(false);
          this.settings.set(s);
          this.setLogoUrl(null);
        },
        error: (err) => {
          this.logoBusy.set(false);
          this.feedback.error(apiErrorMessage(err));
        },
      });
  }

  private apply(s: HospitalSettings, reloadLogo = true): void {
    this.settings.set(s);
    this.form = {
      name: s.name ?? '',
      legalName: s.legalName ?? '',
      taxNumber: s.taxNumber ?? '',
      businessNumber: s.businessNumber ?? '',
      address: s.address ?? '',
      city: s.city ?? '',
      phone: s.phone ?? '',
      email: s.email ?? '',
      website: s.website ?? '',
      bankName: s.bankName ?? '',
      bankAccount: s.bankAccount ?? '',
      brandColor: s.brandColor ?? '#0E7C7B',
      documentFooter: s.documentFooter ?? '',
      discountLimitStaffPercent: String(s.discountLimitStaffPercent ?? 10),
      discountLimitFinancePercent: String(s.discountLimitFinancePercent ?? 25),
    };
    this.saved = JSON.stringify(this.form);
    this.submitted.set(false);
    this.changed();
    if (reloadLogo) this.loadLogo();
  }

  private loadLogo(): void {
    if (!this.settings()?.hasLogo) {
      this.setLogoUrl(null);
      return;
    }
    this.api
      .logo(this.hospitalId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (blob) => this.setLogoUrl(blob ? URL.createObjectURL(blob) : null), error: () => this.setLogoUrl(null) });
  }

  private setLogoUrl(url: string | null): void {
    const old = this.logoUrl();
    if (old) URL.revokeObjectURL(old);
    this.logoUrl.set(url);
  }
}
