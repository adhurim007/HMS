import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { FeedbackService, PageHeaderComponent } from '../../../shared/ui';

enum NotificationKind { AppointmentReminder = 0, ResultReady = 1, InvoiceIssued = 2, PortalMessage = 3, AppointmentBooked = 4, AppointmentCancelled = 5 }
enum MessageChannel { Email = 0, Sms = 1 }

interface Template {
  kind: NotificationKind;
  channel: MessageChannel;
  subject?: string | null;
  body: string;
  isActive: boolean;
  isCustom: boolean;
  placeholders: string[];
  maxLength: number;
}

interface Preview { subject?: string | null; body: string; length: number; smsParts: number; }

interface Editable extends Template { dirty: boolean; preview: Preview | null; }

const KIND_KEYS = ['appointmentReminder', 'resultReady', 'invoiceIssued', 'portalMessage', 'appointmentBooked', 'appointmentCancelled'];
const TOKEN = /\{\{\s*([A-Za-z]+)\s*\}\}/g;

/** Texts of patient notifications (e-mail and SMS) with placeholders, preview and reset to the built-in text. */
@Component({
  selector: 'app-notification-templates-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, TranslatePipe, PageHeaderComponent],
  styles: [`
    .token { font-family: var(--vz-font-monospace); font-size: .75rem; }
    .preview { white-space: pre-wrap; font-size: .85rem; background: var(--vz-tertiary-bg, #f8fafc); border-radius: .5rem; padding: .5rem .75rem; }
  `],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'notifTpl.title' | t" [subtitle]="'notifTpl.subtitle' | t" />

  <div class="alert alert-info py-2 small">{{ 'notifTpl.channelsHint' | t }}</div>
  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  @for (kind of kinds; track kind) {
    <h5 class="mt-3">{{ kindKey(kind) | t }}</h5>
    <p class="text-muted small mb-2">{{ kindHintKey(kind) | t }}</p>
    <div class="row g-3">
      @for (tpl of byKind(kind); track tpl.channel) {
        <div class="col-xl-6">
          <div class="card h-100">
            <div class="card-header d-flex align-items-center gap-2">
              <i [class]="tpl.channel === 0 ? 'ri-mail-line' : 'ri-message-2-line'" aria-hidden="true"></i>
              <span class="fw-semibold">{{ (tpl.channel === 0 ? 'notifTpl.email' : 'notifTpl.sms') | t }}</span>
              @if (tpl.isCustom) { <span class="badge bg-info-subtle text-info-emphasis">{{ 'notifTpl.custom' | t }}</span> }
              <div class="form-check form-switch ms-auto mb-0">
                <input class="form-check-input" type="checkbox" role="switch" [id]="'on-' + kind + '-' + tpl.channel" [(ngModel)]="tpl.isActive" (ngModelChange)="touch(tpl)" />
                <label class="form-check-label small" [for]="'on-' + kind + '-' + tpl.channel">{{ (tpl.isActive ? 'notifTpl.on' : 'notifTpl.off') | t }}</label>
              </div>
            </div>
            <div class="card-body">
              @if (tpl.channel === 0) {
                <label class="form-label small" [for]="'sub-' + kind">{{ 'notifTpl.subject' | t }}</label>
                <input class="form-control form-control-sm mb-2" [id]="'sub-' + kind" maxlength="200" [(ngModel)]="tpl.subject" (ngModelChange)="touch(tpl)" />
              }
              <label class="form-label small" [for]="'body-' + kind + '-' + tpl.channel">{{ 'notifTpl.body' | t }}</label>
              <textarea class="form-control form-control-sm font-monospace" [id]="'body-' + kind + '-' + tpl.channel" [rows]="tpl.channel === 0 ? 7 : 3"
                [attr.maxlength]="tpl.maxLength" [(ngModel)]="tpl.body" (ngModelChange)="touch(tpl)" #ta></textarea>
              <div class="d-flex justify-content-between small mt-1">
                <span [class.text-danger]="unknown(tpl).length > 0">
                  @if (unknown(tpl).length) { {{ 'notifTpl.unknown' | t }}: {{ unknown(tpl).join(', ') }} }
                </span>
                <span class="text-muted">{{ tpl.body.length }} / {{ tpl.maxLength }}</span>
              </div>
              <div class="d-flex flex-wrap gap-1 mt-2" [attr.aria-label]="'notifTpl.placeholders' | t">
                @for (p of tpl.placeholders; track p) {
                  <button type="button" class="btn btn-sm btn-light token py-0" (click)="insert(tpl, p, ta)" [title]="placeholderKey(p) | t">{{ tokenOf(p) }}</button>
                }
              </div>
              @if (tpl.preview; as pv) {
                <div class="mt-2">
                  <div class="small text-muted mb-1">{{ 'notifTpl.preview' | t }}@if (tpl.channel === 1) { · {{ pv.length }} {{ 'notifTpl.chars' | t }}, {{ pv.smsParts }} SMS }</div>
                  @if (pv.subject) { <div class="fw-semibold small">{{ pv.subject }}</div> }
                  <div class="preview">{{ pv.body }}</div>
                </div>
              }
            </div>
            <div class="card-footer d-flex gap-2">
              <button type="button" class="btn btn-sm btn-light" [disabled]="busy()" (click)="preview(tpl)">{{ 'notifTpl.showPreview' | t }}</button>
              @if (tpl.isCustom) { <button type="button" class="btn btn-sm btn-outline-secondary" [disabled]="busy()" (click)="reset(tpl)">{{ 'notifTpl.reset' | t }}</button> }
              <button type="button" class="btn btn-sm btn-primary ms-auto" [disabled]="busy() || !tpl.dirty" (click)="save(tpl)">{{ 'common.save' | t }}</button>
            </div>
          </div>
        </div>
      }
    </div>
  }
</div>
  `,
})
export class NotificationTemplatesPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly base = `${environment.apiUrl}/notification-templates`;

  readonly kinds = [NotificationKind.AppointmentReminder, NotificationKind.ResultReady, NotificationKind.InvoiceIssued, NotificationKind.PortalMessage, NotificationKind.AppointmentBooked, NotificationKind.AppointmentCancelled];
  readonly templates = signal<Editable[]>([]);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly grouped = computed(() => this.templates());

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.http.get<{ data: Template[] }>(this.base).pipe(map((r) => r.data)).subscribe({
      next: (list) => this.templates.set(list.map((t) => ({ ...t, dirty: false, preview: null }))),
      error: (e) => this.error.set(apiErrorMessage(e, this.i18n.t('notifTpl.errors.load'))),
    });
  }

  byKind(kind: NotificationKind): Editable[] {
    return this.grouped().filter((t) => t.kind === kind);
  }

  kindKey(k: NotificationKind): string { return `notifTpl.kinds.${KIND_KEYS[k]}`; }
  kindHintKey(k: NotificationKind): string { return `notifTpl.kindHints.${KIND_KEYS[k]}`; }
  placeholderKey(p: string): string { return `notifTpl.ph.${p}`; }
  tokenOf(p: string): string { return '{' + '{' + p + '}' + '}'; }

  touch(t: Editable): void {
    t.dirty = true;
    t.preview = null;
  }

  unknown(t: Editable): string[] {
    const names = [...`${t.channel === MessageChannel.Email ? t.subject ?? '' : ''}\n${t.body}`.matchAll(TOKEN)].map((m) => m[1]);
    const allowed = new Set(t.placeholders.map((p) => p.toLowerCase()));
    return [...new Set(names.filter((n) => !allowed.has(n.toLowerCase())))];
  }

  insert(t: Editable, p: string, ta: HTMLTextAreaElement): void {
    const token = `{{${p}}}`;
    const start = ta.selectionStart ?? t.body.length;
    const end = ta.selectionEnd ?? start;
    t.body = t.body.slice(0, start) + token + t.body.slice(end);
    this.touch(t);
    this.templates.update((l) => [...l]);
    setTimeout(() => { ta.focus(); ta.setSelectionRange(start + token.length, start + token.length); });
  }

  preview(t: Editable): void {
    if (!this.check(t)) return;
    this.busy.set(true);
    this.http.post<{ data: Preview }>(`${this.base}/preview`, { kind: t.kind, channel: t.channel, subject: t.subject ?? null, body: t.body })
      .pipe(map((r) => r.data)).subscribe({
        next: (p) => { this.busy.set(false); t.preview = p; this.templates.update((l) => [...l]); },
        error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))); },
      });
  }

  save(t: Editable): void {
    if (!this.check(t)) return;
    this.busy.set(true);
    this.http.put<{ data: Template }>(this.base, { kind: t.kind, channel: t.channel, subject: t.subject ?? null, body: t.body, isActive: t.isActive })
      .pipe(map((r) => r.data)).subscribe({
        next: (saved) => {
          this.busy.set(false);
          this.templates.update((l) => l.map((x) => (x === t ? { ...saved, dirty: false, preview: t.preview } : x)));
          this.feedback.success(this.i18n.t('common.saved'));
        },
        error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))); },
      });
  }

  async reset(t: Editable): Promise<void> {
    const ok = await this.feedback.confirm({ title: this.i18n.t('notifTpl.resetTitle'), message: this.i18n.t('notifTpl.resetMessage'),
      confirmText: this.i18n.t('notifTpl.reset') });
    if (!ok) return;
    this.busy.set(true);
    this.http.delete(`${this.base}/${t.kind}/${t.channel}`).subscribe({
      next: () => { this.busy.set(false); this.load(); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))); },
    });
  }

  private check(t: Editable): boolean {
    if (!t.body.trim()) { this.feedback.warning(this.i18n.t('notifTpl.errors.body')); return false; }
    if (t.channel === MessageChannel.Email && !(t.subject ?? '').trim()) { this.feedback.warning(this.i18n.t('notifTpl.errors.subject')); return false; }
    if (t.body.length > t.maxLength) { this.feedback.warning(this.i18n.t('notifTpl.errors.length')); return false; }
    if (this.unknown(t).length) { this.feedback.warning(this.i18n.t('notifTpl.errors.unknown')); return false; }
    return true;
  }
}
