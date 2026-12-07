import { storedLocale, tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, DestroyRef, Input, OnChanges, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule, formatDate } from '@angular/common';
import { RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

interface TimelineEvent {
  type: 'visit' | 'appointment' | 'lab' | 'prescription' | 'invoice' | 'payment' | string;
  id: number;
  at: string;
  title: string;
  detail?: string | null;
  status?: string | null;
  tone: 'info' | 'success' | 'warning' | 'danger' | 'secondary' | string;
  route?: string | null;
}

interface PatientTimeline {
  patientId: number;
  patientName: string;
  allergies?: string | null;
  chronicConditions?: string | null;
  lastVisitAt?: string | null;
  visitCount: number;
  outstandingBalance?: number | null;
  abnormalLabResults: number;
  events: TimelineEvent[];
}

const TYPE_META: Record<string, { label: string; icon: string }> = {
  visit: { label: tr('ui.visits'), icon: 'ri-stethoscope-line' },
  appointment: { label: tr('ui.appointments'), icon: 'ri-calendar-event-line' },
  lab: { label: tr('ui.laboratory'), icon: 'ri-test-tube-line' },
  prescription: { label: tr('ui.prescriptions'), icon: 'ri-capsule-line' },
  invoice: { label: tr('ui.invoices'), icon: 'ri-bill-line' },
  payment: { label: tr('ui.payments'), icon: 'ri-money-euro-circle-line' },
};

/** Chronological patient history with type filters, grouped by month. */
@Component({
    selector: 'app-patient-timeline',
    imports: [CommonModule, RouterLink, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    @if (loading()) {
      <div class="text-muted py-4 text-center"><span class="spinner-border spinner-border-sm me-2"></span>{{ 'ui.loadingHistory' | t }}</div>
    } @else if (error()) {
      <div class="alert alert-danger py-2">{{ error() }}</div>
    } @else {
    @if (data(); as d) {
      <!-- Alerts -->
      @if (d.allergies) {
        <div class="alert alert-danger py-2 mb-2"><i class="ri-alert-line me-1"></i><strong>{{ 'ui.allergies' | t }}:</strong> {{ d.allergies }}</div>
      }
      <div class="d-flex flex-wrap gap-2 mb-3">
        <span class="badge bg-light text-body fs-12">{{ d.visitCount }} {{ 'ui.visitsLc' | t }}</span>
        @if (d.lastVisitAt) {
          <span class="badge bg-light text-body fs-12">{{ 'ui.lastVisit' | t }} {{ d.lastVisitAt | date: 'dd.MM.yyyy' }}</span>
        }
        @if (d.abnormalLabResults > 0) {
          <span class="badge bg-warning-subtle text-warning fs-12">{{ d.abnormalLabResults }} {{ 'ui.abnormalLabResultsLc' | t }}</span>
        }
        @if (d.outstandingBalance != null && d.outstandingBalance > 0) {
          <span class="badge bg-danger-subtle text-danger fs-12">{{ 'ui.balanceDue' | t }} {{ d.outstandingBalance | number: '1.2-2' }} €</span>
        }
        @if (d.chronicConditions) {
          <span class="badge bg-info-subtle text-info fs-12">{{ 'ui.chronic' | t }}: {{ d.chronicConditions }}</span>
        }
      </div>

      <!-- Filters -->
      <div class="d-flex flex-wrap gap-1 mb-3">
        <button type="button" class="btn btn-sm" [class]="filter() === null ? 'btn-primary' : 'btn-light'" (click)="filter.set(null)">
          {{ 'ui.all' | t }} <span class="badge bg-white text-body ms-1">{{ d.events.length }}</span>
        </button>
        @for (t of types(); track t.type) {
          <button type="button" class="btn btn-sm" [class]="filter() === t.type ? 'btn-primary' : 'btn-light'" (click)="filter.set(t.type)">
            <i [class]="t.icon"></i> {{ t.label }} <span class="badge bg-white text-body ms-1">{{ t.count }}</span>
          </button>
        }
      </div>

      @for (group of grouped(); track group.key) {
        <h6 class="text-muted text-uppercase small mt-3 mb-2">{{ group.label }}</h6>
        <ul class="timeline-list list-unstyled mb-0">
          @for (e of group.events; track e.type + e.id) {
            <li class="tl-item" [attr.data-tone]="e.tone">
              <span class="tl-icon"><i [class]="icon(e.type)"></i></span>
              <div class="tl-body">
                <div class="d-flex justify-content-between gap-2">
                  @if (e.route) {
                    <a [routerLink]="e.route" class="fw-medium">{{ e.title }}</a>
                  } @else {
                    <span class="fw-medium">{{ e.title }}</span>
                  }
                  <small class="text-muted text-nowrap">{{ e.at | date: 'dd.MM.yyyy HH:mm' }}</small>
                </div>
                @if (e.detail) { <div class="text-muted small">{{ e.detail }}</div> }
                @if (e.status) { <span class="badge mt-1" [class]="'bg-' + e.tone + '-subtle text-' + e.tone">{{ e.status }}</span> }
              </div>
            </li>
          }
        </ul>
      } @empty {
        <p class="text-muted text-center py-4 mb-0">{{ 'ui.noHistoryYet' | t }}</p>
      }
    }
    }
  `,
    styles: [
        `
      .timeline-list { position: relative; margin-left: 14px; border-left: 2px solid var(--vz-border-color, #e9ebec); }
      .tl-item { position: relative; padding: 0 0 14px 22px; }
      .tl-icon {
        position: absolute; left: -15px; top: 0; width: 28px; height: 28px; border-radius: 50%;
        display: flex; align-items: center; justify-content: center; font-size: 14px;
        background: var(--vz-light, #f3f6f9); border: 2px solid var(--vz-secondary-bg, #fff);
      }
      .tl-item[data-tone='info'] .tl-icon { background: #e1ebfd; color: #299cdb; }
      .tl-item[data-tone='success'] .tl-icon { background: #daf4f0; color: #0ab39c; }
      .tl-item[data-tone='warning'] .tl-icon { background: #fef4e4; color: #f7b84b; }
      .tl-item[data-tone='danger'] .tl-icon { background: #fde8e4; color: #f06548; }
      .tl-body { padding-top: 3px; }
    `,
    ]
})
export class PatientTimelineComponent implements OnChanges {
  @Input({ required: true }) patientId!: number;

  private readonly api = inject(ApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly data = signal<PatientTimeline | null>(null);
  readonly filter = signal<string | null>(null);

  readonly types = computed(() => {
    const events = this.data()?.events ?? [];
    return Object.entries(TYPE_META)
      .map(([type, meta]) => ({ type, ...meta, count: events.filter((e) => e.type === type).length }))
      .filter((t) => t.count > 0);
  });

  readonly grouped = computed(() => {
    const f = this.filter();
    const events = (this.data()?.events ?? []).filter((e) => !f || e.type === f);
    const groups = new Map<string, { key: string; label: string; events: TimelineEvent[] }>();
    for (const e of events) {
      const d = new Date(e.at);
      const key = `${d.getFullYear()}-${d.getMonth()}`;
      if (!groups.has(key)) {
        groups.set(key, { key, label: formatDate(d, 'LLLL y', storedLocale()), events: [] });
      }
      groups.get(key)!.events.push(e);
    }
    return [...groups.values()];
  });

  ngOnChanges(): void {
    if (!this.patientId) return;
    this.loading.set(true);
    this.api
      .get<{ data?: PatientTimeline }>(`Patients/${this.patientId}/timeline`)
      .pipe(
        map((r) => r.data ?? null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (d) => {
          this.data.set(d);
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err));
          this.loading.set(false);
        },
      });
  }

  icon(type: string): string {
    return TYPE_META[type]?.icon ?? 'ri-record-circle-line';
  }
}
