import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { PharmacyService } from './pharmacy.service';
import { FacilityStockDto, FacilityStockRowDto, StockBatchDto } from './pharmacy.api';
import { DrawerComponent, EmptyStateComponent, FeedbackService } from '../../shared/ui';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';

interface MoveForm {
  batch: StockBatchDto;
  toFacilityId: number | null;
  quantity: number;
  note: string;
}

/**
 * Stock of every medicine side by side per facility. A medicine opens its batches, which can be moved to another facility;
 * stock left without a facility (from before facilities were tracked) is assigned the same way.
 */
@Component({
  selector: 'app-facility-stock-page',
  imports: [CommonModule, FormsModule, RouterLink, DrawerComponent, EmptyStateComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-title-box d-sm-flex align-items-center justify-content-between">
      <h4 class="mb-sm-0">{{ 'facStock.title' | t }}</h4>
      <ol class="breadcrumb m-0">
        <li class="breadcrumb-item"><a routerLink="/pharmacy/stock" class="text-reset">{{ 'facStock.stock' | t }}</a></li>
        <li class="breadcrumb-item active">{{ 'facStock.title' | t }}</li>
      </ol>
    </div>

    <div class="alert alert-info small py-2"><i class="ri-information-line me-1"></i>{{ 'facStock.intro' | t }}</div>

    @if (data()?.hasUnassigned) {
      <div class="alert alert-warning small py-2 d-flex align-items-center">
        <i class="ri-error-warning-line me-2 fs-16"></i>
        <span class="flex-grow-1">{{ 'facStock.unassignedWarning' | t: { count: unassignedCount() } }}</span>
        <button type="button" class="btn btn-sm btn-warning" (click)="onlyUnassigned.set(!onlyUnassigned())">
          {{ (onlyUnassigned() ? 'facStock.showAll' : 'facStock.showUnassigned') | t }}
        </button>
      </div>
    }

    <div class="card">
      <div class="card-body border-bottom py-2">
        <form class="d-flex gap-2" (ngSubmit)="load()">
          <input class="form-control form-control-sm" style="max-width: 320px" name="search" [(ngModel)]="search" [placeholder]="'facStock.search' | t" />
          <button type="submit" class="btn btn-sm btn-light"><i class="ri-search-line"></i></button>
          <span class="flex-grow-1"></span>
          <span class="small text-muted align-self-center">{{ 'facStock.usableOnly' | t }}</span>
        </form>
      </div>
      <div class="card-body p-0">
        @if (loading() && !data()) {
          <div class="text-center py-5"><div class="spinner-border text-primary"></div></div>
        } @else if (rows().length === 0) {
          <hms-empty-state icon="ri-capsule-line" [title]="'facStock.emptyTitle' | t" [text]="'facStock.emptyText' | t" />
        } @else {
          <div class="table-responsive">
            <table class="table table-sm table-hover align-middle mb-0">
              <thead class="table-light">
                <tr>
                  <th>{{ 'facStock.medicine' | t }}</th>
                  @for (f of data()!.facilities; track f.id) { <th class="text-end">{{ f.name }}</th> }
                  @if (data()!.hasUnassigned) { <th class="text-end text-warning">{{ 'facStock.unassigned' | t }}</th> }
                  <th class="text-end">{{ 'facStock.total' | t }}</th>
                </tr>
              </thead>
              <tbody>
                @for (r of rows(); track r.productId) {
                  <tr role="button" (click)="open(r)">
                    <td>
                      <div class="fw-medium">{{ r.name }}</div>
                      <div class="small text-muted">{{ r.code }}@if (r.unit) { · {{ r.unit }} }</div>
                    </td>
                    @for (f of data()!.facilities; track f.id) {
                      <td class="text-end" [class.text-danger]="qty(r, f.id) === 0" [class.fw-semibold]="qty(r, f.id) > 0">{{ qty(r, f.id) }}</td>
                    }
                    @if (data()!.hasUnassigned) { <td class="text-end" [class.text-warning]="r.unassigned > 0">{{ r.unassigned || '–' }}</td> }
                    <td class="text-end fw-semibold">{{ r.total }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>
    </div>

    <hms-drawer [open]="!!selected()" [title]="selected()?.name ?? ''" [subtitle]="'facStock.batches' | t" size="wide" (closed)="close()">
      @if (loadingBatches()) {
        <div class="text-center py-4"><div class="spinner-border text-primary"></div></div>
      } @else if (batches().length === 0) {
        <div class="text-muted small">{{ 'facStock.noBatches' | t }}</div>
      } @else {
        <table class="table table-sm align-middle">
          <thead class="table-light">
            <tr>
              <th>{{ 'facStock.batch' | t }}</th><th>{{ 'facStock.facility' | t }}</th><th>{{ 'facStock.expiry' | t }}</th>
              <th class="text-end">{{ 'facStock.onHand' | t }}</th><th></th>
            </tr>
          </thead>
          <tbody>
            @for (b of batches(); track b.id) {
              <tr [class.table-warning]="!b.facilityId">
                <td>{{ b.batchNumber || ('#' + b.id) }}</td>
                <td>{{ b.facilityName || ('facStock.unassigned' | t) }}</td>
                <td>{{ b.expiryDate ? (b.expiryDate | date: 'dd.MM.yyyy') : '–' }}</td>
                <td class="text-end">{{ b.quantityOnHand }}</td>
                <td class="text-end">
                  @if (canMove && b.quantityOnHand > 0) {
                    <button type="button" class="btn btn-sm btn-soft-primary py-0" (click)="startMove(b)">
                      {{ (b.facilityId ? 'facStock.move' : 'facStock.assign') | t }}
                    </button>
                  }
                </td>
              </tr>
              @if (move(); as mv) { @if (mv.batch.id === b.id) {
                <tr>
                  <td colspan="5" class="bg-light">
                    <form class="row g-2 align-items-end" (ngSubmit)="submitMove()">
                      <div class="col-md-4">
                        <label class="form-label small mb-1">{{ 'facStock.to' | t }}</label>
                        <select class="form-select form-select-sm" name="to" [(ngModel)]="mv.toFacilityId">
                          @for (f of targets(b); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }
                        </select>
                      </div>
                      <div class="col-md-2">
                        <label class="form-label small mb-1">{{ 'facStock.quantity' | t }}</label>
                        <input type="number" class="form-control form-control-sm" name="qty" min="1" [max]="b.quantityOnHand" [(ngModel)]="mv.quantity" />
                      </div>
                      <div class="col-md-4">
                        <label class="form-label small mb-1">{{ 'facStock.note' | t }}</label>
                        <input class="form-control form-control-sm" name="note" maxlength="300" [(ngModel)]="mv.note" />
                      </div>
                      <div class="col-md-2 d-flex gap-1">
                        <button type="submit" class="btn btn-sm btn-primary" [disabled]="busy() || !mv.toFacilityId || mv.quantity < 1 || mv.quantity > b.quantityOnHand">
                          {{ 'facStock.confirm' | t }}
                        </button>
                        <button type="button" class="btn btn-sm btn-light" (click)="move.set(null)"><i class="ri-close-line"></i></button>
                      </div>
                    </form>
                  </td>
                </tr>
              } }
            }
          </tbody>
        </table>
      }
    </hms-drawer>
  `,
})
export class FacilityStockPage implements OnInit {
  private readonly pharmacy = inject(PharmacyService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly auth = inject(AuthService);

  search = '';
  readonly loading = signal(false);
  readonly data = signal<FacilityStockDto | null>(null);
  readonly onlyUnassigned = signal(false);
  readonly selected = signal<FacilityStockRowDto | null>(null);
  readonly batches = signal<StockBatchDto[]>([]);
  readonly loadingBatches = signal(false);
  readonly move = signal<MoveForm | null>(null);
  readonly busy = signal(false);

  readonly canMove = ['SuperAdmin', 'HospitalAdmin', 'Pharmacist', 'Manager'].some((r) => this.auth.hasRole(r));

  readonly rows = computed(() => {
    const rows = this.data()?.rows ?? [];
    return this.onlyUnassigned() ? rows.filter((r) => r.unassigned > 0) : rows;
  });
  readonly unassignedCount = computed(() => (this.data()?.rows ?? []).filter((r) => r.unassigned > 0).length);

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.pharmacy.getStockByFacility(this.search.trim() || null).subscribe({
      next: (d) => {
        this.data.set(d);
        if (!d.hasUnassigned) this.onlyUnassigned.set(false);
        this.loading.set(false);
      },
      error: (e) => {
        this.feedback.error(apiErrorMessage(e));
        this.loading.set(false);
      },
    });
  }

  qty(r: FacilityStockRowDto, facilityId: number): number {
    return r.byFacility[facilityId] ?? 0;
  }

  open(r: FacilityStockRowDto): void {
    this.selected.set(r);
    this.move.set(null);
    this.loadBatches(r.productId);
  }

  close(): void {
    this.selected.set(null);
    this.move.set(null);
  }

  targets(b: StockBatchDto) {
    return (this.data()?.facilities ?? []).filter((f) => f.id !== b.facilityId);
  }

  startMove(b: StockBatchDto): void {
    this.move.set({ batch: b, toFacilityId: this.targets(b)[0]?.id ?? null, quantity: b.quantityOnHand, note: '' });
  }

  submitMove(): void {
    const m = this.move();
    if (!m || !m.toFacilityId || this.busy()) return;
    this.busy.set(true);
    this.pharmacy
      .transferStock({ stockBatchId: m.batch.id, toFacilityId: m.toFacilityId, quantity: Number(m.quantity), note: m.note.trim() || null })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.move.set(null);
          this.feedback.success(this.i18n.t('facStock.moved'));
          const r = this.selected();
          if (r) this.loadBatches(r.productId);
          this.load();
        },
        error: (e) => {
          this.busy.set(false);
          this.feedback.error(apiErrorMessage(e));
        },
      });
  }

  private loadBatches(productId: number): void {
    this.loadingBatches.set(true);
    this.pharmacy.getStockBatches(productId).subscribe({
      next: (b) => {
        this.batches.set(b.filter((x) => x.quantityOnHand > 0));
        this.loadingBatches.set(false);
      },
      error: (e) => {
        this.feedback.error(apiErrorMessage(e));
        this.loadingBatches.set(false);
      },
    });
  }
}
