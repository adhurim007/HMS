import { Injectable, signal } from '@angular/core';
import { Tone } from './status-badge.component';

export interface Toast {
  id: number;
  tone: Tone;
  message: string;
}

export interface ConfirmOptions {
  title: string;
  message?: string;
  confirmText?: string;
  cancelText?: string;
  /** Red confirm button for deleting, cancelling or other irreversible actions. */
  danger?: boolean;
}

interface PendingConfirm extends ConfirmOptions {
  resolve: (ok: boolean) => void;
}

/**
 * Toasts and confirmation dialogs, replacing the browser's alert() and confirm().
 * Rendered once by <hms-feedback-host> in the app root.
 *
 *   this.feedback.success('Pacienti u ruajt.');
 *   if (await this.feedback.confirm({ title: 'Ta fshij vizitën?', danger: true, confirmText: 'Fshije' })) { … }
 */
@Injectable({ providedIn: 'root' })
export class FeedbackService {
  readonly toasts = signal<Toast[]>([]);
  readonly pendingConfirm = signal<PendingConfirm | null>(null);
  private nextId = 1;

  success(message: string): void {
    this.show('success', message);
  }

  error(message: string): void {
    this.show('danger', message, 7000);
  }

  info(message: string): void {
    this.show('info', message);
  }

  warning(message: string): void {
    this.show('warning', message, 6000);
  }

  dismiss(id: number): void {
    this.toasts.update((list) => list.filter((t) => t.id !== id));
  }

  confirm(options: ConfirmOptions): Promise<boolean> {
    // A second confirm while one is open answers the first with "no".
    this.pendingConfirm()?.resolve(false);
    return new Promise<boolean>((resolve) => this.pendingConfirm.set({ ...options, resolve }));
  }

  /** Called by the dialog host. */
  answer(ok: boolean): void {
    const pending = this.pendingConfirm();
    this.pendingConfirm.set(null);
    pending?.resolve(ok);
  }

  private show(tone: Tone, message: string, durationMs = 4500): void {
    const id = this.nextId++;
    this.toasts.update((list) => [...list.slice(-3), { id, tone, message }]);
    setTimeout(() => this.dismiss(id), durationMs);
  }
}
