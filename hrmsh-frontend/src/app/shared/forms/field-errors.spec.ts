import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { FIELD_ERRORS, applyServerErrors, notFutureValidator, phoneValidator } from './field-errors';

@Component({
  imports: [ReactiveFormsModule, FIELD_ERRORS],
  template: `<form [formGroup]="form"><input formControlName="name" /><button type="submit"></button></form>`,
})
class HostComponent {
  form = new FormGroup({ name: new FormControl('', Validators.required) });
}

describe('field errors', () => {
  function create() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    return { form: fixture.componentInstance.form, el, input: el.querySelector('input')! };
  }

  it('shows the error after a failed save and removes it once corrected', () => {
    const { form, el, input } = create();
    expect(el.querySelector('.hms-field-error')).toBeNull();
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    expect(input.classList).toContain('is-invalid');
    expect(el.querySelector('.hms-field-error')!.textContent).toBeTruthy();
    form.controls.name.setValue('Arta');
    expect(el.querySelector('.hms-field-error')).toBeNull();
    expect(input.classList).not.toContain('is-invalid');
  });

  it('puts server errors on their field', () => {
    const { form, el } = create();
    form.controls.name.setValue('x');
    const err = new HttpErrorResponse({ status: 400, error: { errors: { Name: ['Emri ekziston.'] } } });
    expect(applyServerErrors(form, err)).toBeTrue();
    expect(el.querySelector('.hms-field-error')!.textContent).toBe('Emri ekziston.');
    expect(applyServerErrors(form, new HttpErrorResponse({ status: 409 }))).toBeFalse();
  });

  it('checks phones and dates', () => {
    expect(phoneValidator(new FormControl('+383 44 123 456'))).toBeNull();
    expect(phoneValidator(new FormControl('abc'))).not.toBeNull();
    expect(notFutureValidator(new FormControl('2000-01-01'))).toBeNull();
    expect(notFutureValidator(new FormControl('2999-01-01'))).not.toBeNull();
  });
});
