import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { environment } from '../../../environments/environment';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { FeedbackService } from '../../shared/ui';

interface FamilyLink {
  id: number;
  guardianPatientId: number;
  guardianName: string;
  guardianMrn: string;
  dependentPatientId: number;
  dependentName: string;
  dependentMrn: string;
  relationship: string;
  createdAt: string;
  createdBy?: string | null;
}

/**
 * Family access in the patient portal: this patient's portal account can open the records of the linked
 * family members (a parent for a child, a carer), and who can open this patient's record.
 */
@Component({
  selector: 'app-patient-portal-family',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, RouterLink, TranslatePipe],
  template: `
<div class="card"><div class="card-body">
  <div class="d-flex align-items-center mb-1">
    <h6 class="mb-0 flex-grow-1"><i class="ri-parent-line me-1" aria-hidden="true"></i>{{ 'portalFamily.title' | t }}</h6>
    @if (canManage() && !adding()) {
      <button type="button" class="btn btn-sm btn-link p-0" (click)="adding.set(true)">{{ 'portalFamily.add' | t }}</button>
    }
  </div>
  @if (links().length === 0 && !adding()) { <div class="small text-muted">{{ 'portalFamily.none' | t }}</div> }
  @for (l of links(); track l.id) {
    <div class="d-flex align-items-center gap-2 small py-1 border-top">
      <div class="flex-grow-1">
        @if (l.guardianPatientId === patientId()) {
          {{ 'portalFamily.canOpen' | t }} <a [routerLink]="['/patients', l.dependentPatientId, 'card']">{{ l.dependentName }}</a>
          <span class="text-muted">({{ l.relationship }})</span>
        } @else {
          <a [routerLink]="['/patients', l.guardianPatientId, 'card']">{{ l.guardianName }}</a>
          <span class="text-muted">({{ l.relationship }})</span> {{ 'portalFamily.opensThis' | t }}
        }
        <div class="text-muted">{{ l.createdAt | date: 'dd.MM.yyyy' }}@if (l.createdBy) { · {{ l.createdBy }} }</div>
      </div>
      @if (canManage()) {
        <button type="button" class="btn btn-sm btn-link text-danger p-0" (click)="revoke(l)">{{ 'portalFamily.revoke' | t }}</button>
      }
    </div>
  }
  @if (adding()) {
    <div class="border-top pt-2 mt-1">
      <div class="small text-muted mb-2">{{ 'portalFamily.addHint' | t }}</div>
      <div class="row g-2">
        <div class="col-sm-6">
          <label class="form-label small mb-0" for="pf-mrn">{{ 'portalFamily.mrn' | t }}</label>
          <input id="pf-mrn" class="form-control form-control-sm" [(ngModel)]="mrn" />
        </div>
        <div class="col-sm-6">
          <label class="form-label small mb-0" for="pf-rel">{{ 'portalFamily.relationship' | t }}</label>
          <input id="pf-rel" class="form-control form-control-sm" maxlength="50" [(ngModel)]="relationship" [attr.list]="'pf-rels'" />
          <datalist id="pf-rels">
            @for (r of suggestions; track r) { <option [value]="r | t"></option> }
          </datalist>
        </div>
      </div>
      <div class="d-flex justify-content-end gap-2 mt-2">
        <button type="button" class="btn btn-sm btn-light" (click)="adding.set(false)">{{ 'common.cancel' | t }}</button>
        <button type="button" class="btn btn-sm btn-primary" [disabled]="busy() || !mrn.trim() || !relationship.trim()" (click)="add()">{{ 'portalFamily.save' | t }}</button>
      </div>
    </div>
  }
</div></div>
  `,
})
export class PatientPortalFamilyComponent implements OnInit {
  readonly patientId = input.required<number>();
  readonly canManage = input(false);

  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  readonly links = signal<FamilyLink[]>([]);
  readonly adding = signal(false);
  readonly busy = signal(false);
  readonly suggestions = ['portalFamily.rel.mother', 'portalFamily.rel.father', 'portalFamily.rel.guardian', 'portalFamily.rel.carer'];
  mrn = '';
  relationship = '';

  private get base(): string {
    return `${environment.apiUrl}/patients/${this.patientId()}/portal-family`;
  }

  ngOnInit(): void {
    this.load();
  }

  private load(): void {
    this.http.get<{ data: FamilyLink[] }>(this.base).subscribe({ next: (r) => this.links.set(r.data), error: () => this.links.set([]) });
  }

  add(): void {
    this.busy.set(true);
    this.http.post(this.base, { dependentMedicalRecordNumber: this.mrn.trim(), relationship: this.relationship.trim() }).subscribe({
      next: () => {
        this.busy.set(false);
        this.adding.set(false);
        this.mrn = '';
        this.relationship = '';
        this.feedback.success(this.i18n.t('portalFamily.saved'));
        this.load();
      },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e)); },
    });
  }

  async revoke(l: FamilyLink): Promise<void> {
    const ok = await this.feedback.confirm({
      title: this.i18n.t('portalFamily.revokeTitle'),
      message: this.i18n.t('portalFamily.revokeMessage', { guardian: l.guardianName, dependent: l.dependentName }),
      confirmText: this.i18n.t('portalFamily.revoke'),
      danger: true,
    });
    if (!ok) return;
    this.http.delete(`${this.base}/${l.id}`).subscribe({
      next: () => this.load(),
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }
}
