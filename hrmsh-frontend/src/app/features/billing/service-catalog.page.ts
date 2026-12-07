import { FIELD_ERRORS } from '../../shared/forms/field-errors';
import { tr } from '../../core/i18n/i18n.service';
import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { Subject, debounceTime } from 'rxjs';
import { BillingService } from './billing.service';
import { ServiceItemListDto } from './billing.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';

/** Service catalogue (codes, names, prices) used on visits and invoices. Split out of the billing page. */
@Component({
    selector: 'app-service-catalog-page',
    imports: [CommonModule, FormsModule, ReactiveFormsModule, FIELD_ERRORS, TranslatePipe],
    template: `
    <div class="row mb-3">
      <div class="col-12"><h4 class="mb-0">{{ 'ui.serviceCatalog' | t }}</h4></div>
    </div>

    <div class="alert alert-danger alert-dismissible" role="alert" *ngIf="error">
      {{ error }}
      <button type="button" class="btn-close" [attr.aria-label]="'ui.close' | t" (click)="error = ''"></button>
    </div>

    <div class="card mb-3">
      <div class="card-header d-flex align-items-center justify-content-between">
        <h5 class="card-title mb-0">{{ editingId == null ? ('ui.addService' | t) : ('ui.editService' | t) }}</h5>
        <button type="button" class="btn btn-soft-secondary btn-sm" (click)="cancelEdit()" *ngIf="editingId != null">
          <i class="ri-add-line me-1"></i> {{ 'ui.newService' | t }}
        </button>
      </div>
      <form [formGroup]="form" (ngSubmit)="submit()">
        <div class="card-body">
          <div class="row g-3">
            <div class="col-md-3">
              <label class="form-label" for="sc-code">{{ 'ui.code' | t }}</label>
              <input id="sc-code" type="text" class="form-control" formControlName="code" [placeholder]="'ui.eGConsultLc' | t" [readonly]="editingId != null" />
            </div>
            <div class="col-md-3">
              <label class="form-label" for="sc-name">{{ 'ui.name' | t }}</label>
              <input id="sc-name" type="text" class="form-control" formControlName="name" [placeholder]="'ui.serviceName' | t" />
            </div>
            <div class="col-md-2">
              <label class="form-label" for="sc-price">{{ 'ui.price' | t }}</label>
              <input id="sc-price" type="number" step="0.01" min="0" class="form-control" formControlName="price" />
            </div>
            <div class="col-md-2">
              <label class="form-label" for="sc-duration">{{ 'services.duration' | t }}</label>
              <input id="sc-duration" type="number" min="5" max="480" step="5" class="form-control" formControlName="durationMinutes" />
            </div>
            <div class="col-md-2" *ngIf="editingId != null">
              <label class="form-label">{{ 'ui.status' | t }}</label>
              <div class="form-check form-switch mt-2">
                <input type="checkbox" class="form-check-input" id="sc-active" formControlName="isActive" />
                <label class="form-check-label" for="sc-active">{{ 'ui.active' | t }}</label>
              </div>
            </div>
            <div class="col-md-2 d-flex align-items-end gap-2">
              <button type="submit" class="btn btn-primary" [disabled]="saving">{{ 'ui.save' | t }}</button>
              <button type="button" class="btn btn-soft-secondary" (click)="cancelEdit()" *ngIf="editingId != null">{{ 'ui.cancel' | t }}</button>
            </div>
          </div>
          <div class="text-danger small mt-2" *ngIf="form.touched && form.invalid">{{ 'ui.codeNameAndAPriceOf0' | t }}</div>
        </div>
      </form>
    </div>

    <div class="card mb-3">
      <div class="card-body">
        <div class="row g-2 align-items-end">
          <div class="col-md-4">
            <label class="form-label" for="sc-search">{{ 'ui.search' | t }}</label>
            <input id="sc-search" type="text" class="form-control" [placeholder]="'ui.codeOrName' | t" [(ngModel)]="search" (ngModelChange)="search$.next()" />
          </div>
          <div class="col-md-3">
            <label class="form-label" for="sc-status">{{ 'ui.status' | t }}</label>
            <select id="sc-status" class="form-select" [(ngModel)]="activeFilter" (change)="reload()">
              <option [ngValue]="null">{{ 'ui.all' | t }}</option>
              <option [ngValue]="true">{{ 'ui.active' | t }}</option>
              <option [ngValue]="false">{{ 'ui.inactive' | t }}</option>
            </select>
          </div>
        </div>
      </div>
    </div>

    <div class="card">
      <div class="card-header"><h5 class="card-title mb-0">{{ 'ui.serviceList' | t }}</h5></div>
      <div class="card-body">
        <div class="table-responsive">
          <table class="table align-middle table-hover mb-0">
            <thead class="table-light">
              <tr><th>{{ 'ui.code' | t }}</th><th>{{ 'ui.name' | t }}</th><th class="text-end">{{ 'ui.price' | t }}</th><th>{{ 'ui.status' | t }}</th><th class="text-end">{{ 'ui.actions' | t }}</th></tr>
            </thead>
            <tbody>
              <tr *ngIf="loading"><td colspan="5" class="text-center py-4"><div class="spinner-border text-primary" role="status"></div></td></tr>
              <tr *ngIf="!loading && items.length === 0"><td colspan="5" class="text-center py-4 text-muted">{{ 'ui.noServicesFoundUseTheFormAbove' | t }}</td></tr>
              <tr *ngFor="let s of items" [class.table-active]="s.id === editingId">
                <td>{{ s.code }}</td>
                <td>{{ s.name }}</td>
                <td class="text-end">{{ s.price | number: '1.2-2' }}</td>
                <td><span class="badge" [ngClass]="s.isActive ? 'bg-success-subtle text-success' : 'bg-secondary-subtle text-secondary'">{{ s.isActive ? ('ui.active' | t) : ('ui.inactive' | t) }}</span></td>
                <td class="text-end">
                  <button type="button" class="btn btn-soft-primary btn-sm me-1" (click)="edit(s)" [attr.aria-label]="'Edit ' + s.name"><i class="ri-edit-line"></i></button>
                  <button type="button" class="btn btn-soft-danger btn-sm" (click)="remove(s)" [attr.aria-label]="'Delete ' + s.name"><i class="ri-delete-bin-line"></i></button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <div class="d-flex justify-content-between align-items-center mt-2">
          <span class="text-muted">{{ 'ui.showing' | t }} {{ items.length ? (page - 1) * pageSize + 1 : 0 }}–{{ (page - 1) * pageSize + items.length }} {{ 'ui.ofLc' | t }} {{ total }}</span>
          <div class="btn-group btn-group-sm">
            <button type="button" class="btn btn-soft-secondary" (click)="changePage(-1)" [attr.aria-label]="'ui.previousPage' | t"><i class="ri-arrow-left-s-line"></i></button>
            <button type="button" class="btn btn-soft-secondary disabled">{{ 'ui.page' | t }} {{ page }}</button>
            <button type="button" class="btn btn-soft-secondary" (click)="changePage(1)" [attr.aria-label]="'ui.nextPage' | t"><i class="ri-arrow-right-s-line"></i></button>
          </div>
        </div>
      </div>
    </div>
  `
})
export class ServiceCatalogPage implements OnInit {
  private readonly billing = inject(BillingService);
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  items: ServiceItemListDto[] = [];
  total = 0;
  page = 1;
  readonly pageSize = 10;
  loading = false;
  saving = false;
  error = '';
  search = '';
  activeFilter: boolean | null = null;
  editingId: number | null = null;
  readonly search$ = new Subject<void>();

  readonly form = this.fb.group({
    code: ['', [Validators.required, Validators.maxLength(50)]],
    name: ['', [Validators.required, Validators.maxLength(200)]],
    price: [0, [Validators.required, Validators.min(0)]],
    durationMinutes: [null as number | null, [Validators.min(5), Validators.max(480)]],
    isActive: [true],
  });

  ngOnInit(): void {
    this.search$.pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reload());
    this.load();
  }

  reload(): void {
    this.page = 1;
    this.load();
  }

  load(): void {
    this.loading = true;
    this.billing
      .getServiceItems({ page: this.page, pageSize: this.pageSize, search: this.search || null, isActive: this.activeFilter, sortBy: 'Name', sortDescending: false })
      .subscribe({
        next: (res) => {
          this.loading = false;
          this.items = res.items;
          this.total = res.totalCount;
        },
        error: (err) => {
          this.loading = false;
          this.error = apiErrorMessage(err);
        },
      });
  }

  changePage(delta: number): void {
    const next = this.page + delta;
    const max = Math.max(1, Math.ceil(this.total / this.pageSize));
    if (next < 1 || next > max) return;
    this.page = next;
    this.load();
  }

  edit(s: ServiceItemListDto): void {
    this.editingId = s.id;
    this.form.reset({ code: s.code, name: s.name, price: s.price, durationMinutes: s.durationMinutes ?? null, isActive: s.isActive });
  }

  cancelEdit(): void {
    this.editingId = null;
    this.form.reset({ code: '', name: '', price: 0, durationMinutes: null, isActive: true });
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const request =
      this.editingId == null
        ? this.billing.createServiceItem({ code: v.code!.trim(), name: v.name!.trim(), price: Number(v.price), durationMinutes: v.durationMinutes || null })
        : this.billing.updateServiceItem(this.editingId, { name: v.name!.trim(), price: Number(v.price), isActive: !!v.isActive, durationMinutes: v.durationMinutes || null });
    this.saving = true;
    this.error = '';
    request.subscribe({
      next: () => {
        this.saving = false;
        this.cancelEdit();
        this.load();
      },
      error: (err) => {
        this.saving = false;
        this.error = apiErrorMessage(err);
      },
    });
  }

  remove(s: ServiceItemListDto): void {
    if (!confirm(tr('ui.deleteServiceName', { name: s.name }))) return;
    this.billing.deleteServiceItem(s.id).subscribe({
      next: () => {
        if (this.editingId === s.id) this.cancelEdit();
        this.load();
      },
      error: (err) => (this.error = apiErrorMessage(err)),
    });
  }
}
