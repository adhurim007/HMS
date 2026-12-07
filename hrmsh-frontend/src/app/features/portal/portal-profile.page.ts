import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PortalOverview, PortalService } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

@Component({
    selector: 'app-portal-profile',
    imports: [CommonModule, FormsModule, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <h4 class="mb-3">{{ 'ui.profile' | t }}</h4>
    <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>
    <div class="alert alert-success" role="status" *ngIf="saved()">{{ 'ui.yourContactDetailsWereSaved' | t }}</div>

    <div class="row g-3" *ngIf="data() as d">
      <div class="col-lg-5">
        <div class="card h-100">
          <div class="card-body">
            <h6 class="text-uppercase text-muted small">{{ 'ui.personalData' | t }}</h6>
            <dl class="row mb-0">
              <dt class="col-5 fw-normal text-muted">{{ 'ui.name' | t }}</dt><dd class="col-7">{{ d.fullName }}</dd>
              <dt class="col-5 fw-normal text-muted">{{ 'ui.recordNo' | t }}</dt><dd class="col-7">{{ d.medicalRecordNumber }}</dd>
              <dt class="col-5 fw-normal text-muted">{{ 'ui.dateOfBirth' | t }}</dt><dd class="col-7">{{ d.dateOfBirth ? (d.dateOfBirth | date: 'dd.MM.yyyy') : '—' }}</dd>
            </dl>
            <p class="small text-muted mt-3 mb-0">{{ 'ui.toCorrectYourNameOrDateOf' | t }}</p>
          </div>
        </div>
      </div>
      <div class="col-lg-7">
        <form class="card h-100" (ngSubmit)="save()">
          <div class="card-body">
            <h6 class="text-uppercase text-muted small">{{ 'ui.contactDetails' | t }}</h6>
            <div class="mb-3">
              <label class="form-label" for="pp-phone">{{ 'ui.phone' | t }}</label>
              <input id="pp-phone" class="form-control" name="phone" [(ngModel)]="phone" maxlength="50" autocomplete="tel" />
            </div>
            <div class="mb-3">
              <label class="form-label" for="pp-email">{{ 'ui.emailForReminders' | t }}</label>
              <input id="pp-email" type="email" class="form-control" name="email" [(ngModel)]="email" maxlength="256" autocomplete="email" />
            </div>
            <div class="mb-3">
              <label class="form-label" for="pp-address">{{ 'ui.address' | t }}</label>
              <textarea id="pp-address" class="form-control" name="address" rows="2" [(ngModel)]="address" maxlength="500" autocomplete="street-address"></textarea>
            </div>
            <button type="submit" class="btn btn-primary" [disabled]="busy()">{{ busy() ? ('ui.saving2' | t) : ('ui.save' | t) }}</button>
          </div>
        </form>
      </div>
    </div>
  `
})
export class PortalProfilePage implements OnInit {
  private readonly portal = inject(PortalService);
  readonly data = signal<PortalOverview | null>(null);
  readonly error = signal<string | null>(null);
  readonly saved = signal(false);
  readonly busy = signal(false);
  phone = '';
  email = '';
  address = '';

  ngOnInit(): void {
    this.portal.overview().subscribe({
      next: (d) => {
        this.data.set(d);
        this.phone = d.phone ?? '';
        this.email = d.email ?? '';
        this.address = d.address ?? '';
      },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  save(): void {
    this.busy.set(true);
    this.saved.set(false);
    this.error.set(null);
    this.portal.updateProfile({ phone: this.phone.trim() || null, email: this.email.trim() || null, address: this.address.trim() || null }).subscribe({
      next: () => {
        this.busy.set(false);
        this.saved.set(true);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }
}
