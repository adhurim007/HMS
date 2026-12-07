import { ChangeDetectionStrategy, Component, DestroyRef, Input, OnChanges, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { InsuranceService, InsurerDto, PatientInsuranceDto } from './insurance.api';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Patient's insurance policies: shown on the patient card, editable by reception / finance. */
@Component({
    selector: 'app-patient-insurance',
    imports: [CommonModule, FormsModule, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <div class="card">
      <div class="card-header d-flex align-items-center">
        <h5 class="card-title mb-0 flex-grow-1"><i class="ri-shield-cross-line me-1"></i>{{ 'ui.insurance' | t }}</h5>
        @if (canEdit) {
          <button type="button" class="btn btn-sm btn-soft-primary" (click)="startAdd()"><i class="ri-add-line"></i> {{ 'ui.policy' | t }}</button>
        }
      </div>
      <div class="card-body">
        @if (error()) { <div class="alert alert-danger py-1 small">{{ error() }}</div> }
        @if (editing()) {
          <form class="border rounded p-2 mb-3" (ngSubmit)="save()">
            <label class="form-label small" for="polPlan">{{ 'ui.insurerPlan' | t }}</label>
            <select id="polPlan" class="form-select form-select-sm mb-2" name="plan" [(ngModel)]="form.insurancePlanId" required>
              <option [ngValue]="null">{{ 'ui.choose' | t }}</option>
              @for (i of insurers(); track i.id) {
                <optgroup [label]="i.name">
                  @for (p of i.plans; track p.id) { <option [ngValue]="p.id">{{ p.name }} ({{ p.servicesCoveragePercent }}{{ 'ui.servicesP' | t }})</option> }
                </optgroup>
              }
            </select>
            <div class="row g-2">
              <div class="col-7"><label class="form-label small" for="polNo">{{ 'ui.policyNumber' | t }}</label>
                <input id="polNo" class="form-control form-control-sm" name="no" [(ngModel)]="form.policyNumber" required maxlength="60" /></div>
              <div class="col-5"><label class="form-label small" for="polHolder">{{ 'ui.holder' | t }}</label>
                <input id="polHolder" class="form-control form-control-sm" name="holder" [(ngModel)]="form.holderName" maxlength="200" [placeholder]="'ui.ifNotThePatientLc' | t" /></div>
              <div class="col-6"><label class="form-label small" for="polFrom">{{ 'ui.validFrom' | t }}</label>
                <input id="polFrom" type="date" class="form-control form-control-sm" name="from" [(ngModel)]="form.validFrom" required /></div>
              <div class="col-6"><label class="form-label small" for="polTo">{{ 'ui.validTo' | t }}</label>
                <input id="polTo" type="date" class="form-control form-control-sm" name="to" [(ngModel)]="form.validTo" /></div>
            </div>
            <div class="d-flex gap-3 my-2">
              <div class="form-check"><input id="polPrim" type="checkbox" class="form-check-input" name="prim" [(ngModel)]="form.isPrimary" /><label class="form-check-label small" for="polPrim">{{ 'ui.primary' | t }}</label></div>
              <div class="form-check"><input id="polAct" type="checkbox" class="form-check-input" name="act" [(ngModel)]="form.isActive" /><label class="form-check-label small" for="polAct">{{ 'ui.active' | t }}</label></div>
            </div>
            <div class="d-flex gap-2 justify-content-end">
              <button type="button" class="btn btn-sm btn-light" (click)="editing.set(false)">{{ 'ui.cancel' | t }}</button>
              <button type="submit" class="btn btn-sm btn-success" [disabled]="busy() || !form.insurancePlanId || !form.policyNumber">{{ 'ui.save' | t }}</button>
            </div>
          </form>
        }
        @for (p of policies(); track p.id) {
          <div class="d-flex align-items-start gap-2 py-2 border-bottom" [class.opacity-50]="!p.isActive">
            <div class="flex-grow-1">
              <div class="fw-semibold">{{ p.insurerName }} <span class="text-muted fw-normal">· {{ p.planName }}</span></div>
              <div class="small text-muted">{{ 'ui.no2' | t }} {{ p.policyNumber }}{{ p.holderName ? ' · holder ' + p.holderName : '' }} · {{ p.validFrom | date: 'dd.MM.yyyy' }} – {{ p.validTo ? (p.validTo | date: 'dd.MM.yyyy') : 'open' }}</div>
            </div>
            @if (p.isPrimary) { <span class="badge bg-primary-subtle text-primary">{{ 'ui.primary' | t }}</span> }
            <span class="badge" [class]="p.isValidToday ? 'bg-success-subtle text-success' : 'bg-light text-muted'">{{ p.isValidToday ? ('ui.valid' | t) : ('ui.notValidToday' | t) }}</span>
            @if (canEdit) { <button type="button" class="btn btn-sm btn-ghost-secondary py-0" (click)="startEdit(p)" [title]="'ui.editPolicy' | t"><i class="ri-pencil-line"></i></button> }
          </div>
        } @empty {
          <p class="text-muted small mb-0">{{ 'ui.noInsuranceOnFileThePatientPays' | t }}</p>
        }
      </div>
    </div>
  `
})
export class PatientInsuranceComponent implements OnChanges {
  @Input({ required: true }) patientId!: number;

  private readonly service = inject(InsuranceService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly canEdit = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance', 'Reception'].some((r) => this.auth.hasRole(r));
  readonly policies = signal<PatientInsuranceDto[]>([]);
  readonly insurers = signal<InsurerDto[]>([]);
  readonly editing = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  private editId: number | null = null;
  form = this.empty();

  ngOnChanges(): void {
    if (!this.patientId) return;
    this.load();
  }

  load(): void {
    this.service.policies(this.patientId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((p) => this.policies.set(p));
  }

  startAdd(): void {
    this.editId = null;
    this.form = this.empty();
    this.openForm();
  }

  startEdit(p: PatientInsuranceDto): void {
    this.editId = p.id;
    this.form = {
      insurancePlanId: p.insurancePlanId as number | null,
      policyNumber: p.policyNumber,
      holderName: p.holderName ?? '',
      validFrom: p.validFrom.slice(0, 10),
      validTo: p.validTo ? p.validTo.slice(0, 10) : '',
      isPrimary: p.isPrimary,
      isActive: p.isActive,
    };
    this.openForm();
  }

  save(): void {
    this.busy.set(true);
    this.error.set(null);
    this.service
      .savePolicy(this.patientId, this.editId, {
        insurancePlanId: this.form.insurancePlanId!,
        policyNumber: this.form.policyNumber,
        holderName: this.form.holderName || null,
        validFrom: this.form.validFrom,
        validTo: this.form.validTo || null,
        isPrimary: this.form.isPrimary,
        isActive: this.form.isActive,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.editing.set(false);
          this.load();
        },
        error: (err) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(err));
        },
      });
  }

  private openForm(): void {
    this.error.set(null);
    this.editing.set(true);
    if (!this.insurers().length) {
      this.service.insurers().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((i) => this.insurers.set(i));
    }
  }

  private empty() {
    return {
      insurancePlanId: null as number | null,
      policyNumber: '',
      holderName: '',
      validFrom: new Date().toISOString().slice(0, 10),
      validTo: '',
      isPrimary: true,
      isActive: true,
    };
  }
}
