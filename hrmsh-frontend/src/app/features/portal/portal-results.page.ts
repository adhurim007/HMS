import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { PortalLabOrder, PortalService } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

@Component({
    selector: 'app-portal-results',
    imports: [CommonModule, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <h4 class="mb-1">{{ 'ui.laboratoryResults' | t }}</h4>
    <p class="text-muted small mb-3">{{ 'ui.resultsAppearHereOnceTheLaboratoryHas' | t }}</p>
    <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>
    <div class="text-muted" *ngIf="loaded() && orders().length === 0">{{ 'ui.noResultsYet' | t }}</div>

    <div class="card mb-3" *ngFor="let o of orders()">
      <div class="card-header d-flex flex-wrap align-items-center gap-2">
        <div class="flex-grow-1">
          <span class="fw-semibold">{{ o.orderedAt | date: 'dd.MM.yyyy' }}</span>
          <span class="text-muted small" *ngIf="o.doctor"> · {{ 'ui.requestedByLc' | t }} {{ o.doctor }}</span>
        </div>
        <button type="button" class="btn btn-sm btn-soft-primary" (click)="pdf(o.id)"><i class="ri-file-pdf-2-line me-1"></i>PDF</button>
      </div>
      <div class="table-responsive">
        <table class="table table-sm align-middle mb-0">
          <thead class="table-light"><tr><th scope="col">{{ 'ui.test' | t }}</th><th scope="col">{{ 'ui.result' | t }}</th><th scope="col">{{ 'ui.reference' | t }}</th><th scope="col"></th></tr></thead>
          <tbody>
            <tr *ngFor="let r of o.results">
              <td>{{ r.test }}</td>
              <td class="fw-semibold">{{ r.value }} <span class="text-muted fw-normal">{{ r.unit }}</span></td>
              <td class="text-muted">{{ r.referenceRange || '—' }}</td>
              <td>
                <span class="badge" *ngIf="r.flag !== 'Normal'" [ngClass]="r.flag === 'Critical' ? 'bg-danger' : 'bg-warning-subtle text-warning'">
                  {{ r.flag === 'High' ? ('ui.aboveRange' | t) : r.flag === 'Low' ? ('ui.belowRange' | t) : r.flag }}
                </span>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `
})
export class PortalResultsPage implements OnInit {
  private readonly portal = inject(PortalService);
  readonly orders = signal<PortalLabOrder[]>([]);
  readonly loaded = signal(false);
  readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.portal.results().subscribe({
      next: (o) => {
        this.orders.set(o);
        this.loaded.set(true);
      },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  pdf(id: number): void {
    this.portal.openDocument('lab-report', id).subscribe({ error: (e) => this.error.set(apiErrorMessage(e)) });
  }
}
