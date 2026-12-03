import { ChangeDetectionStrategy, Component, ElementRef, effect, inject, viewChild } from '@angular/core';
import { FeedbackService } from './feedback.service';

const TOAST_ICONS: Record<string, string> = {
  success: 'ri-checkbox-circle-line',
  danger: 'ri-error-warning-line',
  warning: 'ri-alert-line',
  info: 'ri-information-line',
  neutral: 'ri-information-line',
  primary: 'ri-information-line',
};

/** Renders FeedbackService toasts and the confirmation dialog. Place once in the app root. */
@Component({
    selector: 'hms-feedback-host',
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <div class="hms-toasts" aria-live="polite">
      @for (t of feedback.toasts(); track t.id) {
        <div class="hms-toast hms-toast--{{ t.tone }}" role="status">
          <i [class]="icon(t.tone)" aria-hidden="true"></i>
          <span class="hms-toast-text">{{ t.message }}</span>
          <button type="button" class="hms-toast-close" (click)="feedback.dismiss(t.id)" aria-label="Mbyll">
            <i class="ri-close-line" aria-hidden="true"></i>
          </button>
        </div>
      }
    </div>

    @if (feedback.pendingConfirm(); as c) {
      <div class="hms-dialog-backdrop" (click)="feedback.answer(false)"></div>
      <div class="hms-dialog" role="alertdialog" aria-modal="true" aria-labelledby="hms-confirm-title" (keydown.escape)="feedback.answer(false)">
        <h2 id="hms-confirm-title" class="hms-dialog-title">{{ c.title }}</h2>
        @if (c.message) {
          <p class="hms-dialog-text">{{ c.message }}</p>
        }
        <div class="hms-dialog-actions">
          <button type="button" class="btn btn-light" (click)="feedback.answer(false)">{{ c.cancelText || 'Anulo' }}</button>
          <button #confirmBtn type="button" class="btn" [class.btn-danger]="c.danger" [class.btn-primary]="!c.danger" (click)="feedback.answer(true)">
            {{ c.confirmText || 'Po, vazhdo' }}
          </button>
        </div>
      </div>
    }
  `
})
export class FeedbackHostComponent {
  protected readonly feedback = inject(FeedbackService);
  private readonly confirmBtn = viewChild<ElementRef<HTMLButtonElement>>('confirmBtn');

  constructor() {
    // Move focus into the dialog when it opens so keyboard users can answer it.
    effect(() => this.confirmBtn()?.nativeElement.focus());
  }

  protected icon(tone: string): string {
    return TOAST_ICONS[tone] ?? TOAST_ICONS['info'];
  }
}
