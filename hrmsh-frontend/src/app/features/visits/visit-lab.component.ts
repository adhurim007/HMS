import { Component, Input, OnChanges, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { FeedbackService } from '../../shared/ui';
import { DiagnosticTestDto, LaboratoryOrderDto } from '../diagnostics/diagnostics.api';
import { DiagnosticsService } from '../diagnostics/diagnostics.service';
import { VisitDto } from './visits.api';

const LAB_NORMAL = 2;
const LAB_URGENT = 4;

/** Laboratory orders of one visit: what was ordered and its results, and a quick new order. */
@Component({
  selector: 'app-visit-lab',
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
  template: `
<div class="card"><div class="card-body">
  @if (error) { <div class="alert alert-danger py-2">{{ error }}</div> }
  @for (o of orders; track o.id) {
    <div class="border rounded p-2 mb-2 small">
      <div class="d-flex justify-content-between"><strong>#{{ o.id }} · {{ o.orderedAt | date: 'dd.MM.yyyy' }}</strong><a routerLink="/diagnostics/laboratory-orders">{{ 'visit.lab.open' | t }}</a></div>
      @for (i of o.items; track i.id) { <span class="badge bg-light text-body border me-1">{{ i.testName }}</span> }
      <div class="text-muted mt-1">{{ (o.results.length ? 'visit.lab.hasResults' : 'visit.lab.waiting') | t }}</div>
    </div>
  } @empty { <p class="text-muted small">{{ 'visit.lab.none' | t }}</p> }

  @if (canOrder) {
    <h6 class="mt-3">{{ 'visit.lab.new' | t }}</h6>
    <input type="search" class="form-control form-control-sm mb-2" [(ngModel)]="search" [placeholder]="'visit.lab.search' | t" [attr.aria-label]="'visit.lab.search' | t" />
    <div class="border rounded p-2 mb-2" style="max-height: 220px; overflow: auto">
      @for (t of filtered; track t.id) {
        <div class="form-check">
          <input class="form-check-input" type="checkbox" [id]="'vl' + t.id" [checked]="picked.has(t.id)" (change)="toggle(t.id)" />
          <label class="form-check-label" [for]="'vl' + t.id">{{ t.name }} <span class="text-muted small">{{ t.code }}</span></label>
        </div>
      } @empty { <span class="text-muted small">{{ 'common.noData' | t }}</span> }
    </div>
    <input type="text" class="form-control form-control-sm mb-2" maxlength="500" [(ngModel)]="indication" [placeholder]="'visit.lab.indication' | t" [attr.aria-label]="'visit.lab.indication' | t" />
    <div class="d-flex align-items-center gap-3">
      <div class="form-check mb-0"><input class="form-check-input" type="checkbox" id="vl-urgent" [(ngModel)]="urgent" /><label class="form-check-label" for="vl-urgent">{{ 'visit.lab.urgent' | t }}</label></div>
      <button type="button" class="btn btn-primary btn-sm ms-auto" [disabled]="!picked.size || saving" (click)="order()">{{ 'visit.lab.order' | t }} ({{ picked.size }})</button>
    </div>
  }
</div></div>
`,
})
export class VisitLabComponent implements OnChanges {
  @Input({ required: true }) visit!: VisitDto;
  @Input() canOrder = false;

  private readonly api = inject(DiagnosticsService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  orders: LaboratoryOrderDto[] = [];
  tests: DiagnosticTestDto[] = [];
  readonly picked = new Set<number>();
  search = '';
  indication = '';
  urgent = false;
  saving = false;
  error = '';
  private loadedFor: number | null = null;

  get filtered(): DiagnosticTestDto[] {
    const q = this.search.trim().toLowerCase();
    return q ? this.tests.filter((t) => t.name.toLowerCase().includes(q) || t.code.toLowerCase().includes(q)) : this.tests;
  }

  ngOnChanges(): void {
    if (this.loadedFor === this.visit.id) return;
    this.loadedFor = this.visit.id;
    this.load();
    if (this.canOrder && !this.tests.length) {
      // 1 = laboratory (imaging is ordered on its own page)
      this.api.getTests({ type: 1 as never, isActive: true }).subscribe({ next: (t) => (this.tests = t), error: (e) => (this.error = apiErrorMessage(e)) });
    }
  }

  private load(): void {
    this.api.getLaboratoryOrders({ visitId: this.visit.id, page: 1, pageSize: 50 }).subscribe({ next: (r) => (this.orders = r.items), error: (e) => (this.error = apiErrorMessage(e)) });
  }

  toggle(id: number): void {
    if (!this.picked.delete(id)) this.picked.add(id);
  }

  order(): void {
    if (this.saving) return;
    this.saving = true;
    this.error = '';
    this.api
      .createLaboratoryOrder({
        patientId: this.visit.patientId,
        visitId: this.visit.id,
        referringDoctorId: this.visit.doctorId ?? null,
        clinicalIndication: this.indication.trim() || null,
        priority: this.urgent ? LAB_URGENT : LAB_NORMAL,
        items: [...this.picked].map((diagnosticTestId) => ({ diagnosticTestId })),
      })
      .subscribe({
        next: () => {
          this.saving = false;
          this.picked.clear();
          this.indication = '';
          this.urgent = false;
          this.feedback.success(this.i18n.t('visit.lab.ordered'));
          this.load();
        },
        error: (e) => {
          this.saving = false;
          this.error = apiErrorMessage(e);
        },
      });
  }
}
