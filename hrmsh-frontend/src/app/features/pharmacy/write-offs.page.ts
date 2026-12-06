import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { DrawerComponent, FeedbackService, PageHeaderComponent, StatCardComponent } from '../../shared/ui';
import { ProcurementService, SupplierDto } from './procurement.api';
import { ExpiringBatch, StockFlowService, StockWriteOffKind, StockWriteOffList } from './stock-flow.api';

interface DraftLine {
  batch: ExpiringBatch;
  quantity: number;
}

function iso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/**
 * Stock that leaves the shelves without a sale: expiring and expired batches, returns to suppliers and write-offs,
 * with their value at cost.
 */
@Component({
  selector: 'app-stock-write-offs-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, DecimalPipe, TranslatePipe, DrawerComponent, PageHeaderComponent, StatCardComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'writeOffs.title' | t" [subtitle]="'writeOffs.subtitle' | t" />

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  <div class="row g-3 mb-3">
    <div class="col-md-4"><hms-stat-card [label]="'writeOffs.expiredValue' | t" [value]="(expiredValue() | number: '1.2-2') ?? ''" icon="ri-error-warning-line"
                                          [chip]="expiredCount() ? expiredCount() + ' ' + ('writeOffs.batches' | t) : null" chipTone="danger" /></div>
    <div class="col-md-4"><hms-stat-card [label]="'writeOffs.expiringValue' | t" [value]="(expiringValue() | number: '1.2-2') ?? ''" icon="ri-time-line"
                                          [note]="('writeOffs.within' | t) + ' ' + days + ' ' + ('writeOffs.days' | t)" /></div>
    <div class="col-md-4"><hms-stat-card [label]="'writeOffs.periodLoss' | t" [value]="(list()?.totalValue ?? 0 | number: '1.2-2') ?? ''" icon="ri-delete-bin-6-line"
                                          [note]="from + ' – ' + to" /></div>
  </div>

  <div class="card mb-3">
    <div class="card-header d-flex flex-wrap align-items-center gap-2 py-2">
      <h6 class="mb-0 flex-grow-1">{{ 'writeOffs.expiring' | t }}</h6>
      <label class="small text-muted" for="wo-days">{{ 'writeOffs.within' | t }}</label>
      <select id="wo-days" class="form-select form-select-sm w-auto" [(ngModel)]="days" (change)="loadExpiring()">
        @for (d of dayOptions; track d) { <option [ngValue]="d">{{ d }} {{ 'writeOffs.days' | t }}</option> }
      </select>
      @if (canWrite) {
        <button type="button" class="btn btn-sm btn-outline-danger" [disabled]="!selectedCount()" (click)="openForm(kinds.Expired)">{{ 'writeOffs.writeOffSelected' | t }}</button>
        <button type="button" class="btn btn-sm btn-outline-primary" [disabled]="!selectedCount()" (click)="openForm(kinds.SupplierReturn)">{{ 'writeOffs.returnSelected' | t }}</button>
      }
    </div>
    <div class="table-responsive">
      <table class="table table-sm table-hover align-middle mb-0">
        <thead class="table-light"><tr>
          @if (canWrite) { <th scope="col" style="width: 2rem"><span class="visually-hidden">{{ 'writeOffs.select' | t }}</span></th> }
          <th scope="col">{{ 'writeOffs.product' | t }}</th>
          <th scope="col">{{ 'writeOffs.batch' | t }}</th>
          <th scope="col">{{ 'writeOffs.expiry' | t }}</th>
          <th scope="col" class="text-end">{{ 'writeOffs.onHand' | t }}</th>
          <th scope="col" class="text-end">{{ 'writeOffs.value' | t }}</th>
        </tr></thead>
        <tbody>
          @for (b of expiring(); track b.stockBatchId) {
            <tr [class.table-danger]="b.expired">
              @if (canWrite) {
                <td><input type="checkbox" class="form-check-input" [checked]="selected().has(b.stockBatchId)" (change)="toggle(b.stockBatchId)"
                           [attr.aria-label]="('writeOffs.select' | t) + ' ' + b.productName + ' ' + (b.batchNumber ?? '')" /></td>
              }
              <td>{{ b.productName }} <span class="small text-muted">{{ b.productCode }}</span></td>
              <td>{{ b.batchNumber || '—' }}</td>
              <td class="text-nowrap">
                {{ b.expiryDate | date: 'dd.MM.yyyy' }}
                @if (b.expired) { <span class="badge bg-danger ms-1">{{ 'writeOffs.expired' | t }}</span> }
                @else { <span class="small text-muted ms-1">{{ b.daysLeft }} {{ 'writeOffs.days' | t }}</span> }
              </td>
              <td class="text-end">{{ b.quantityOnHand }}</td>
              <td class="text-end">{{ b.value | number: '1.2-2' }}</td>
            </tr>
          } @empty {
            <tr><td [attr.colspan]="canWrite ? 6 : 5" class="text-center text-muted py-4">{{ 'writeOffs.noneExpiring' | t }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  </div>

  <div class="card">
    <div class="card-header d-flex flex-wrap align-items-end gap-2 py-2">
      <h6 class="mb-0 flex-grow-1">{{ 'writeOffs.documents' | t }}</h6>
      <div>
        <label class="form-label small mb-0" for="wo-from">{{ 'finance.from' | t }}</label>
        <input id="wo-from" type="date" class="form-control form-control-sm" [(ngModel)]="from" (change)="loadList()" />
      </div>
      <div>
        <label class="form-label small mb-0" for="wo-to">{{ 'finance.to' | t }}</label>
        <input id="wo-to" type="date" class="form-control form-control-sm" [(ngModel)]="to" (change)="loadList()" />
      </div>
      <div>
        <label class="form-label small mb-0" for="wo-kind">{{ 'writeOffs.kind' | t }}</label>
        <select id="wo-kind" class="form-select form-select-sm" [(ngModel)]="kindFilter" (change)="loadList()">
          <option [ngValue]="null">{{ 'common.all' | t }}</option>
          @for (k of kindList; track k) { <option [ngValue]="k">{{ kindLabel(k) }}</option> }
        </select>
      </div>
    </div>
    @if (list(); as l) {
      @if (l.totals.length) {
        <div class="card-body py-2 small border-bottom">
          @for (t of l.totals; track t.kind) { <span class="me-3">{{ kindLabel(t.kind) }}: <strong>{{ t.value | number: '1.2-2' }}</strong> ({{ t.count }})</span> }
        </div>
      }
      <ul class="list-group list-group-flush">
        @for (w of l.items; track w.id) {
          <li class="list-group-item">
            <div class="d-flex flex-wrap gap-2 align-items-center">
              <strong>{{ w.number }}</strong>
              <span class="badge" [class]="w.kind === kinds.SupplierReturn ? 'bg-primary-subtle text-primary' : 'bg-danger-subtle text-danger'">{{ kindLabel(w.kind) }}</span>
              @if (w.supplierName) { <span>{{ w.supplierName }}@if (w.supplierReference) { · {{ w.supplierReference }} }</span> }
              <span class="ms-auto small text-muted">{{ w.postedAt | date: 'dd.MM.yyyy HH:mm' }} · {{ w.postedByName }}</span>
              <strong>{{ w.totalValue | number: '1.2-2' }}</strong>
            </div>
            <div class="small text-muted">{{ w.reason }}</div>
            <div class="small">
              @for (x of w.lines; track x.stockBatchId) { <span class="me-3">{{ x.productName }} · {{ x.batchNumber || '—' }} × {{ x.quantity }}</span> }
            </div>
          </li>
        } @empty { <li class="list-group-item text-muted small">{{ 'writeOffs.noneDocs' | t }}</li> }
      </ul>
    }
  </div>
</div>

<hms-drawer [open]="formOpen()" [title]="kindLabel(formKind)" size="wide" (closed)="formOpen.set(false)">
  <div class="mb-2">
    <label class="form-label" for="wf-kind">{{ 'writeOffs.kind' | t }}</label>
    <select id="wf-kind" class="form-select" [(ngModel)]="formKind">
      @for (k of kindList; track k) { <option [ngValue]="k">{{ kindLabel(k) }}</option> }
    </select>
  </div>
  @if (formKind === kinds.SupplierReturn) {
    <div class="row g-2 mb-2">
      <div class="col-md-7">
        <label class="form-label" for="wf-supplier">{{ 'writeOffs.supplier' | t }} *</label>
        <select id="wf-supplier" class="form-select" [(ngModel)]="supplierId">
          <option [ngValue]="null">—</option>
          @for (s of suppliers(); track s.id) { <option [ngValue]="s.id">{{ s.name }}</option> }
        </select>
      </div>
      <div class="col-md-5">
        <label class="form-label" for="wf-ref">{{ 'writeOffs.supplierReference' | t }}</label>
        <input id="wf-ref" class="form-control" maxlength="100" [(ngModel)]="supplierReference" />
      </div>
    </div>
  }
  <table class="table table-sm">
    <thead><tr>
      <th scope="col">{{ 'writeOffs.product' | t }}</th>
      <th scope="col">{{ 'writeOffs.batch' | t }}</th>
      <th scope="col" class="text-end">{{ 'writeOffs.quantity' | t }}</th>
      <th scope="col" class="text-end">{{ 'writeOffs.value' | t }}</th>
    </tr></thead>
    <tbody>
      @for (l of lines(); track l.batch.stockBatchId; let i = $index) {
        <tr>
          <td>{{ l.batch.productName }}</td>
          <td class="small">{{ l.batch.batchNumber || '—' }} · {{ l.batch.expiryDate | date: 'dd.MM.yyyy' }}
            @if (formKind === kinds.Expired && !l.batch.expired) { <div class="text-danger">{{ 'writeOffs.notExpired' | t }}</div> }</td>
          <td class="text-end" style="width: 7rem">
            <input type="number" class="form-control form-control-sm text-end" min="1" [max]="l.batch.quantityOnHand"
                   [attr.aria-label]="('writeOffs.quantity' | t) + ' ' + l.batch.productName" [ngModel]="l.quantity" (ngModelChange)="setQty(i, $event)" />
          </td>
          <td class="text-end">{{ (l.batch.unitCost ?? 0) * l.quantity | number: '1.2-2' }}</td>
        </tr>
      }
    </tbody>
    <tfoot><tr><th scope="row" colspan="3" class="text-end">{{ 'writeOffs.total' | t }}</th><td class="text-end fw-semibold">{{ formTotal() | number: '1.2-2' }}</td></tr></tfoot>
  </table>
  <label class="form-label" for="wf-reason">{{ 'writeOffs.reason' | t }} *</label>
  <textarea id="wf-reason" class="form-control" rows="2" maxlength="500" [(ngModel)]="reason"></textarea>
  @if (formError()) { <div class="alert alert-danger py-2 small mt-2" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="formOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-danger" [disabled]="busy()" (click)="submit()">{{ 'writeOffs.post' | t }}</button>
  </div>
</hms-drawer>
`,
})
export class StockWriteOffsPage implements OnInit {
  private readonly api = inject(StockFlowService);
  private readonly procurement = inject(ProcurementService);
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);

  readonly kinds = StockWriteOffKind;
  readonly kindList = [StockWriteOffKind.Expired, StockWriteOffKind.Damaged, StockWriteOffKind.SupplierReturn, StockWriteOffKind.Other];
  readonly dayOptions = [30, 60, 90, 180];
  readonly canWrite = ['SuperAdmin', 'HospitalAdmin', 'Pharmacist', 'Manager'].some((r) => this.auth.hasRole(r));

  days = 90;
  from = iso(new Date(new Date().getFullYear(), new Date().getMonth(), 1));
  to = iso(new Date());
  kindFilter: StockWriteOffKind | null = null;

  readonly expiring = signal<ExpiringBatch[]>([]);
  readonly expiredValue = signal(0);
  readonly expiringValue = signal(0);
  readonly expiredCount = computed(() => this.expiring().filter((b) => b.expired).length);
  readonly selected = signal<Set<number>>(new Set());
  readonly selectedCount = computed(() => this.selected().size);
  readonly list = signal<StockWriteOffList | null>(null);
  readonly suppliers = signal<SupplierDto[]>([]);
  readonly error = signal('');
  readonly busy = signal(false);

  readonly formOpen = signal(false);
  readonly lines = signal<DraftLine[]>([]);
  readonly formTotal = computed(() => this.lines().reduce((s, l) => s + Math.round((l.batch.unitCost ?? 0) * l.quantity * 100) / 100, 0));
  readonly formError = signal('');
  formKind = StockWriteOffKind.Expired;
  supplierId: number | null = null;
  supplierReference = '';
  reason = '';

  ngOnInit(): void {
    this.loadExpiring();
    this.loadList();
  }

  private fail(e: unknown): string {
    return apiErrorMessage(e, this.i18n.t('common.error'));
  }

  kindLabel(k: StockWriteOffKind): string {
    return this.i18n.t(['writeOffs.kinds.supplierReturn', 'writeOffs.kinds.expired', 'writeOffs.kinds.damaged', 'writeOffs.kinds.other'][k]);
  }

  loadExpiring(): void {
    this.api.expiring(this.days).subscribe({
      next: (r) => {
        this.expiring.set(r.batches);
        this.expiredValue.set(r.expiredValue);
        this.expiringValue.set(r.expiringValue);
        const ids = new Set(r.batches.map((b) => b.stockBatchId));
        this.selected.set(new Set([...this.selected()].filter((id) => ids.has(id))));
      },
      error: (e) => this.error.set(this.fail(e)),
    });
  }

  loadList(): void {
    if (this.from && this.to && this.to < this.from) {
      this.error.set(this.i18n.t('finance.errors.range'));
      return;
    }
    this.error.set('');
    this.api.writeOffs({ from: this.from || null, to: this.to || null, kind: this.kindFilter }).subscribe({
      next: (l) => this.list.set(l),
      error: (e) => this.error.set(this.fail(e)),
    });
  }

  toggle(id: number): void {
    const s = new Set(this.selected());
    if (s.has(id)) s.delete(id);
    else s.add(id);
    this.selected.set(s);
  }

  openForm(kind: StockWriteOffKind): void {
    const picked = this.expiring().filter((b) => this.selected().has(b.stockBatchId));
    if (!picked.length) return;
    this.formKind = kind;
    this.lines.set(picked.map((b) => ({ batch: b, quantity: b.quantityOnHand })));
    this.supplierId = null;
    this.supplierReference = '';
    this.reason = '';
    this.formError.set('');
    this.formOpen.set(true);
    if (!this.suppliers().length) this.procurement.suppliers().subscribe({ next: (s) => this.suppliers.set(s) });
  }

  setQty(i: number, v: number | string): void {
    const lines = [...this.lines()];
    const max = lines[i].batch.quantityOnHand;
    lines[i] = { ...lines[i], quantity: Math.min(max, Math.max(1, Math.floor(Number(v) || 1))) };
    this.lines.set(lines);
  }

  submit(): void {
    if (this.formKind === StockWriteOffKind.SupplierReturn && !this.supplierId) return this.formError.set(this.i18n.t('writeOffs.errors.supplier'));
    if (this.formKind === StockWriteOffKind.Expired && this.lines().some((l) => !l.batch.expired))
      return this.formError.set(this.i18n.t('writeOffs.errors.notExpired'));
    if (!this.reason.trim()) return this.formError.set(this.i18n.t('writeOffs.errors.reason'));
    this.busy.set(true);
    this.api
      .createWriteOff({
        kind: this.formKind,
        reason: this.reason.trim(),
        lines: this.lines().map((l) => ({ stockBatchId: l.batch.stockBatchId, quantity: l.quantity })),
        supplierId: this.formKind === StockWriteOffKind.SupplierReturn ? this.supplierId : null,
        supplierReference: this.formKind === StockWriteOffKind.SupplierReturn ? this.supplierReference.trim() || null : null,
      })
      .subscribe({
        next: (w) => {
          this.busy.set(false);
          this.formOpen.set(false);
          this.selected.set(new Set());
          this.feedback.success(this.i18n.t('writeOffs.postedOk').replace('{0}', w.number));
          this.loadExpiring();
          this.loadList();
        },
        error: (e) => {
          this.busy.set(false);
          this.formError.set(this.fail(e));
        },
      });
  }
}
