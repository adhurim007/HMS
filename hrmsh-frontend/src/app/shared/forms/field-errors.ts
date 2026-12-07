import { HttpErrorResponse } from '@angular/common/http';
import { AfterViewInit, Directive, ElementRef, OnDestroy, inject } from '@angular/core';
import { AbstractControl, FormGroup, FormGroupDirective, NgControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { Subscription } from 'rxjs';
import { tr } from '../../core/i18n/i18n.service';

/** The message of a control's first error. */
export function fieldErrorText(errors: ValidationErrors): string {
  const [key, value] = Object.entries(errors)[0];
  switch (key) {
    case 'required':
      return tr('validation.required');
    case 'email':
      return tr('validation.email');
    case 'min':
      return tr('validation.min', { min: value.min });
    case 'max':
      return tr('validation.max', { max: value.max });
    case 'minlength':
      return tr('validation.minlength', { n: value.requiredLength });
    case 'maxlength':
      return tr('validation.maxlength', { n: value.requiredLength });
    case 'server':
      return String(value);
    default:
      return typeof value === 'string' ? tr(value) : tr('validation.invalid');
  }
}

let nextId = 1;

/** Marks an invalid field red and writes what is wrong under it, once the user has been there or tried to save. */
@Directive({ selector: '[formControlName]:not([noFieldError])' })
export class FieldErrorDirective implements AfterViewInit, OnDestroy {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly ngControl = inject(NgControl, { self: true });
  private message: HTMLElement | null = null;
  private sub?: Subscription;

  ngAfterViewInit(): void {
    this.sub = this.ngControl.control?.events.subscribe(() => this.refresh(this.ngControl.control!));
  }

  ngOnDestroy(): void {
    this.sub?.unsubscribe();
    this.message?.remove();
  }

  private refresh(control: AbstractControl): void {
    const errors = control.touched && control.invalid ? control.errors : null;
    this.host.classList.toggle('is-invalid', !!errors);
    if (!errors) {
      this.message?.remove();
      this.message = null;
      this.host.removeAttribute('aria-invalid');
      this.host.removeAttribute('aria-describedby');
      return;
    }
    if (!this.message) {
      this.message = document.createElement('div');
      this.message.className = 'hms-field-error';
      this.message.id = 'field-error-' + nextId++;
      (this.host.closest('.input-group') ?? this.host).after(this.message);
      this.host.setAttribute('aria-invalid', 'true');
      this.host.setAttribute('aria-describedby', this.message.id);
    }
    this.message.textContent = fieldErrorText(errors);
  }
}

/** Saving an incomplete form shows every error and moves to the first one. */
@Directive({ selector: 'form[formGroup]', host: { '(submit)': 'onSubmit()' } })
export class FormErrorsDirective {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly form = inject(FormGroupDirective, { self: true });

  onSubmit(): void {
    if (!this.form.form.invalid) return;
    this.form.form.markAllAsTouched();
    setTimeout(() => {
      const first = this.host.querySelector<HTMLElement>('.is-invalid');
      first?.scrollIntoView({ block: 'center', behavior: 'smooth' });
      first?.focus({ preventScroll: true });
    });
  }
}

export const FIELD_ERRORS = [FieldErrorDirective, FormErrorsDirective] as const;

/** Puts the API's validation errors on the fields they belong to. True when at least one found its field. */
export function applyServerErrors(form: FormGroup, err: unknown): boolean {
  const errors = err instanceof HttpErrorResponse && err.status === 400 ? err.error?.errors : null;
  if (!errors || typeof errors !== 'object') return false;
  let placed = false;
  for (const [key, messages] of Object.entries(errors as Record<string, string[]>)) {
    const control = form.get(key.charAt(0).toLowerCase() + key.slice(1));
    if (control && messages?.length) {
      control.setErrors({ server: messages[0] });
      control.markAsTouched();
      placed = true;
    }
  }
  return placed;
}

/** Same rule as the API: digits, spaces and + - ( ) . / */
export const phoneValidator: ValidatorFn = (c) =>
  !c.value || /^\+?[0-9 ()\-./]{6,25}$/.test(String(c.value).trim()) ? null : { phone: 'validation.phone' };

/** A day that has not come yet is refused. */
export const notFutureValidator: ValidatorFn = (c) =>
  !c.value || String(c.value).slice(0, 10) <= localDay() ? null : { future: 'validation.future' };

/** A day that has passed is refused. */
export const notPastValidator: ValidatorFn = (c) =>
  !c.value || String(c.value).slice(0, 10) >= localDay() ? null : { past: 'validation.past' };

/** Text made only of spaces counts as empty. */
export const notBlankValidator: ValidatorFn = (c) =>
  typeof c.value === 'string' && c.value && !c.value.trim() ? { required: true } : null;

/** A calendar day (today by default) as yyyy-mm-dd in the user's time zone. */
export function localDay(d = new Date()): string {
  return new Date(d.getTime() - d.getTimezoneOffset() * 60_000).toISOString().slice(0, 10);
}
