import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DuplicatePair, DuplicatePatient, PatientDuplicatesService } from './patient-duplicates.api';
import { EmptyStateComponent, FeedbackService, StatusBadgeComponent } from '../../../shared/ui';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

/** Suggested duplicate patient records: compare side by side, keep one and merge, or mark as different people. */
@Component({
  selector: 'app-patient-duplicates-page',
  imports: [CommonModule, RouterLink, EmptyStateComponent, StatusBadgeComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-title-box d-sm-flex align-items-center justify-content-between">
      <h4 class="mb-sm-0">{{ 'dup.title' | t }}</h4>
      <ol class="breadcrumb m-0">
        <li class="breadcrumb-item"><a routerLink="/patients" class="text-reset">{{ 'dup.patients' | t }}</a></li>
        <li class="breadcrumb-item active">{{ 'dup.title' | t }}</li>
      </ol>
    </div>

    <div class="alert alert-info small py-2">
      <i class="ri-information-line me-1"></i>{{ 'dup.intro' | t }}
    </div>

    @if (loading()) {
      <div class="text-muted">…</div>
    } @else if (pairs().length === 0) {
      <hms-empty-state icon="ri-user-follow-line" [title]="'dup.noneTitle' | t" [text]="'dup.noneText' | t" />
    } @else {
      <div class="text-muted small mb-2">{{ 'dup.count' | t }}: <strong>{{ pairs().length }}</strong></div>
      @for (p of pairs(); track key(p)) {
        <div class="card mb-3">
          <div class="card-header d-flex align-items-center gap-2 py-2">
            <hms-status-badge [tone]="p.confidence === 'High' ? 'danger' : 'warning'">{{ ('dup.conf.' + p.confidence) | t }}</hms-status-badge>
            <span class="small text-muted flex-grow-1">{{ ('dup.reason.' + p.reason) | t }}</span>
            <button type="button" class="btn btn-sm btn-light" (click)="dismiss(p)" [disabled]="busy() === key(p)">
              <i class="ri-close-line me-1"></i>{{ 'dup.notDuplicate' | t }}
            </button>
            <button type="button" class="btn btn-sm btn-primary" (click)="merge(p)" [disabled]="busy() === key(p)">
              <i class="ri-git-merge-line me-1"></i>{{ 'dup.merge' | t }}
            </button>
          </div>
          <div class="card-body py-2">
            <div class="row g-2">
              @for (x of [p.a, p.b]; track x.id) {
                <div class="col-md-6">
                  <label class="d-block border rounded p-2 h-100" [class.border-primary]="keepOf(p) === x.id" [class.bg-primary-subtle]="keepOf(p) === x.id">
                    <div class="d-flex align-items-start gap-2">
                      <input type="radio" class="form-check-input mt-1" [name]="'keep-' + key(p)" [checked]="keepOf(p) === x.id" (change)="choose(p, x.id)" />
                      <div class="flex-grow-1">
                        <div class="fw-semibold">
                          <a [routerLink]="['/patients', x.id, 'card']" target="_blank">{{ x.fullName }}</a>
                          <span class="text-muted small ms-1">{{ x.medicalRecordNumber }}</span>
                          @if (keepOf(p) === x.id) { <span class="badge bg-primary ms-1">{{ 'dup.keep' | t }}</span> }
                        </div>
                        <div class="small text-muted">
                          {{ 'dup.dob' | t }}: {{ x.dateOfBirth ? (x.dateOfBirth | date: 'dd.MM.yyyy') : '—' }} ·
                          {{ 'dup.phone' | t }}: {{ x.phone || '—' }}
                          @if (x.email) { · {{ x.email }} }
                        </div>
                        <div class="small text-muted">
                          {{ 'dup.visits' | t }}: <strong>{{ x.visitCount }}</strong>
                          @if (x.lastVisitAt) { ({{ 'dup.last' | t }} {{ x.lastVisitAt | date: 'dd.MM.yyyy' }}) }
                          · {{ 'dup.created' | t }} {{ x.createdAt | date: 'dd.MM.yyyy' }}
                        </div>
                      </div>
                    </div>
                  </label>
                </div>
              }
            </div>
          </div>
        </div>
      }
    }
  `,
})
export class PatientDuplicatesPage implements OnInit {
  private readonly api = inject(PatientDuplicatesService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  readonly pairs = signal<DuplicatePair[]>([]);
  readonly loading = signal(false);
  readonly busy = signal<string | null>(null);
  /** Record chosen to be kept, per pair. */
  private readonly chosen = signal<Record<string, number>>({});
  keepOf(p: DuplicatePair): number {
    return this.chosen()[this.key(p)] ?? this.defaultKeep(p);
  }

  ngOnInit(): void {
    this.load();
  }

  key(p: DuplicatePair): string {
    return `${p.a.id}-${p.b.id}`;
  }

  /** The record with more history is kept; on a tie, the older one. */
  private defaultKeep(p: DuplicatePair): number {
    if (p.a.visitCount !== p.b.visitCount) return p.a.visitCount > p.b.visitCount ? p.a.id : p.b.id;
    return p.a.createdAt <= p.b.createdAt ? p.a.id : p.b.id;
  }

  choose(p: DuplicatePair, id: number): void {
    this.chosen.update((c) => ({ ...c, [this.key(p)]: id }));
  }

  load(): void {
    this.loading.set(true);
    this.api.list().subscribe({
      next: (list) => {
        this.pairs.set(list);
        this.loading.set(false);
      },
      error: (e) => {
        this.loading.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  private drop(p: DuplicatePair, alsoPatientId?: number): void {
    // A merged record can appear in other pairs too; those suggestions are gone with it.
    this.pairs.update((list) => list.filter((x) => x !== p && (alsoPatientId == null || (x.a.id !== alsoPatientId && x.b.id !== alsoPatientId))));
  }

  dismiss(p: DuplicatePair): void {
    this.busy.set(this.key(p));
    this.api.dismiss(p.a.id, p.b.id).subscribe({
      next: () => {
        this.busy.set(null);
        this.drop(p);
      },
      error: (e) => {
        this.busy.set(null);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  async merge(p: DuplicatePair): Promise<void> {
    const keepId = this.keepOf(p);
    const keep: DuplicatePatient = keepId === p.a.id ? p.a : p.b;
    const gone: DuplicatePatient = keepId === p.a.id ? p.b : p.a;
    const ok = await this.feedback.confirm({
      title: `${this.i18n.t('dup.confirmTitle')} ${gone.medicalRecordNumber} → ${keep.medicalRecordNumber}?`,
      message: this.i18n.t('dup.confirmText'),
      danger: true,
      confirmText: this.i18n.t('dup.merge'),
    });
    if (!ok) return;
    this.busy.set(this.key(p));
    this.api.merge(keep.id, gone.id).subscribe({
      next: (r) => {
        this.busy.set(null);
        this.drop(p, gone.id);
        this.feedback.success(`${this.i18n.t('dup.merged')}: ${r.recordsMoved} ${this.i18n.t('dup.recordsMoved')}`);
      },
      error: (e) => {
        this.busy.set(null);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }
}
