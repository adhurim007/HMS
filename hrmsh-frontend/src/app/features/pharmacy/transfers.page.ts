import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { FacilityContextService } from '../../core/services/facility-context.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { BarcodeScanComponent } from '../../shared/barcode-scan.component';
import { DrawerComponent, FeedbackService, PageHeaderComponent } from '../../shared/ui';
import { ProductListDto, StockFacilityDto } from './pharmacy.api';
import { PharmacyService } from './pharmacy.service';
import { StockFlowService, StockTransfer, StockTransferStatus } from './stock-flow.api';

interface DraftLine {
  productId: number;
  name: string;
  quantity: number;
}

/** Transfers between facilities: the receiving facility asks, the sending one ships (FEFO), the receiving one confirms. */
@Component({
  selector: 'app-stock-transfers-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DatePipe, TranslatePipe, DrawerComponent, PageHeaderComponent, BarcodeScanComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'transfers.title' | t" [subtitle]="'transfers.subtitle' | t">
    <a routerLink="/pharmacy/stock-by-facility" class="btn btn-outline-secondary btn-sm">{{ 'transfers.stockByFacility' | t }}</a>
    @if (canWrite) {
      <button type="button" class="btn btn-primary btn-sm" (click)="startRequest()"><i class="ri-add-line me-1" aria-hidden="true"></i>{{ 'transfers.request' | t }}</button>
    }
  </hms-page-header>

  @if (!activeFacilityId) { <div class="alert alert-info py-2">{{ 'transfers.chooseFacility' | t }}</div> }
  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  <ul class="nav nav-tabs mb-3">
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="open()" (click)="setOpen(true)">{{ 'transfers.open' | t }}</button></li>
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="!open()" (click)="setOpen(false)">{{ 'transfers.all' | t }}</button></li>
  </ul>

  @for (tr of transfers(); track tr.id) {
    <div class="card mb-2">
      <div class="card-header d-flex flex-wrap align-items-center gap-2 py-2">
        <strong>{{ tr.number }}</strong>
        <span>{{ tr.fromFacilityName }} <i class="ri-arrow-right-line" aria-hidden="true"></i> {{ tr.toFacilityName }}</span>
        @if (tr.direction === 'in') { <span class="badge bg-info-subtle text-info">{{ 'transfers.incoming' | t }}</span> }
        @if (tr.direction === 'out') { <span class="badge bg-secondary-subtle text-secondary">{{ 'transfers.outgoing' | t }}</span> }
        <span class="badge" [class]="badge(tr.status)">{{ statusLabel(tr.status) }}</span>
        <span class="ms-auto small text-muted">{{ tr.requestedAt | date: 'dd.MM.yyyy HH:mm' }} · {{ tr.requestedByName }}</span>
      </div>
      <div class="card-body py-2">
        @if (tr.requestNote) { <p class="small text-muted mb-2">{{ tr.requestNote }}</p> }
        <table class="table table-sm mb-2">
          <thead><tr>
            <th scope="col">{{ 'transfers.product' | t }}</th>
            <th scope="col" class="text-end">{{ 'transfers.requested' | t }}</th>
            <th scope="col" class="text-end">{{ 'transfers.shipped' | t }}</th>
            <th scope="col">{{ 'transfers.batches' | t }}</th>
          </tr></thead>
          <tbody>
            @for (l of tr.lines; track l.id) {
              <tr>
                <td>{{ l.productName }} <span class="text-muted small">{{ l.productCode }}</span></td>
                <td class="text-end">{{ l.quantityRequested }}</td>
                <td class="text-end">
                  @if (shipping() === tr.id) {
                    <input type="number" class="form-control form-control-sm text-end d-inline-block" style="width: 6rem" min="0" [max]="l.quantityRequested"
                           [attr.aria-label]="('transfers.shipped' | t) + ' ' + l.productName" [ngModel]="shipQty[l.id]" (ngModelChange)="shipQty[l.id] = $event" />
                  } @else if (tr.status !== statuses.Requested) { {{ l.quantityShipped }} }
                </td>
                <td class="small text-muted">
                  @for (p of l.picks; track p.sourceBatchId) { <div>{{ p.batchNumber || '—' }} · {{ p.expiryDate | date: 'dd.MM.yyyy' }} · {{ p.quantity }}</div> }
                </td>
              </tr>
            }
          </tbody>
        </table>
        <div class="small text-muted">
          @if (tr.shippedAt) { <div>{{ 'transfers.shippedBy' | t }} {{ tr.shippedByName }} · {{ tr.shippedAt | date: 'dd.MM.yyyy HH:mm' }}</div> }
          @if (tr.receivedAt) { <div>{{ 'transfers.receivedBy' | t }} {{ tr.receivedByName }} · {{ tr.receivedAt | date: 'dd.MM.yyyy HH:mm' }} @if (tr.receiveNote) { — {{ tr.receiveNote }} }</div> }
          @if (tr.cancelledAt) { <div class="text-danger">{{ 'transfers.cancelledBy' | t }} {{ tr.cancelledByName }} · {{ tr.cancelReason }}</div> }
        </div>
        @if (canWrite) {
          <div class="d-flex flex-wrap gap-2 justify-content-end mt-2">
            @if (tr.status === statuses.Requested && canShip(tr)) {
              @if (shipping() === tr.id) {
                <button type="button" class="btn btn-sm btn-light" (click)="shipping.set(null)">{{ 'common.cancel' | t }}</button>
                <button type="button" class="btn btn-sm btn-primary" [disabled]="busy()" (click)="ship(tr)">{{ 'transfers.confirmShip' | t }}</button>
              } @else {
                <button type="button" class="btn btn-sm btn-primary" (click)="startShip(tr)"><i class="ri-truck-line me-1" aria-hidden="true"></i>{{ 'transfers.ship' | t }}</button>
              }
            }
            @if (tr.status === statuses.Shipped && canReceive(tr)) {
              <button type="button" class="btn btn-sm btn-success" [disabled]="busy()" (click)="receive(tr)"><i class="ri-inbox-archive-line me-1" aria-hidden="true"></i>{{ 'transfers.receive' | t }}</button>
            }
            @if (tr.status === statuses.Requested || tr.status === statuses.Shipped) {
              <button type="button" class="btn btn-sm btn-outline-danger" [disabled]="busy()" (click)="startCancel(tr)">{{ 'transfers.cancel' | t }}</button>
            }
          </div>
        }
      </div>
    </div>
  } @empty {
    <div class="text-center text-muted py-5">{{ (open() ? 'transfers.noneOpen' : 'transfers.none') | t }}</div>
  }
</div>

<hms-drawer [open]="requestOpen()" [title]="'transfers.request' | t" size="wide" (closed)="requestOpen.set(false)">
  <div class="mb-2">
    <label class="form-label" for="tr-from">{{ 'transfers.from' | t }} *</label>
    <select id="tr-from" class="form-select" [(ngModel)]="fromFacilityId">
      <option [ngValue]="null">—</option>
      @for (f of otherFacilities(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }
    </select>
  </div>
  <div class="mb-2">
    <label class="form-label" for="tr-to">{{ 'transfers.to' | t }} *</label>
    <select id="tr-to" class="form-select" [(ngModel)]="toFacilityId" [disabled]="!!activeFacilityId">
      <option [ngValue]="null">—</option>
      @for (f of facilities(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }
    </select>
  </div>
  <label class="form-label">{{ 'transfers.addProduct' | t }}</label>
  <hms-barcode-scan [small]="true" (scanned)="onScan($event)" />
  <div class="input-group input-group-sm mt-2">
    <select class="form-select" [(ngModel)]="pickProductId" [attr.aria-label]="'transfers.product' | t">
      <option [ngValue]="null">{{ 'transfers.chooseProduct' | t }}</option>
      @for (p of products(); track p.id) { <option [ngValue]="p.id">{{ p.name }} ({{ p.code }})</option> }
    </select>
    <input type="number" class="form-control" style="max-width: 6rem" min="1" [(ngModel)]="pickQty" [attr.aria-label]="'transfers.quantity' | t" />
    <button type="button" class="btn btn-outline-primary" (click)="addPicked()">{{ 'transfers.add' | t }}</button>
  </div>
  <table class="table table-sm mt-3">
    <tbody>
      @for (l of draft(); track l.productId; let i = $index) {
        <tr>
          <td>{{ l.name }}</td>
          <td style="width: 7rem"><input type="number" class="form-control form-control-sm text-end" min="1" [attr.aria-label]="('transfers.quantity' | t) + ' ' + l.name"
                     [ngModel]="l.quantity" (ngModelChange)="setQty(i, $event)" /></td>
          <td class="text-end" style="width: 3rem"><button type="button" class="btn btn-sm btn-link text-danger" (click)="removeLine(i)" [attr.aria-label]="('common.delete' | t) + ' ' + l.name"><i class="ri-close-line" aria-hidden="true"></i></button></td>
        </tr>
      } @empty { <tr><td class="text-muted small">{{ 'transfers.noLines' | t }}</td></tr> }
    </tbody>
  </table>
  <label class="form-label" for="tr-note">{{ 'transfers.note' | t }}</label>
  <textarea id="tr-note" class="form-control" rows="2" maxlength="500" [(ngModel)]="note"></textarea>
  @if (formError()) { <div class="alert alert-danger py-2 small mt-2" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="requestOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="submitRequest()">{{ 'transfers.send' | t }}</button>
  </div>
</hms-drawer>

<hms-drawer [open]="!!cancelling()" [title]="'transfers.cancel' | t" [subtitle]="cancelling()?.number ?? null" (closed)="cancelling.set(null)">
  @if (cancelling()?.status === statuses.Shipped) { <p class="small text-warning">{{ 'transfers.cancelShippedHint' | t }}</p> }
  <label class="form-label" for="tr-cancel">{{ 'transfers.cancelReason' | t }} *</label>
  <textarea id="tr-cancel" class="form-control" rows="3" maxlength="500" [(ngModel)]="cancelReason"></textarea>
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="cancelling.set(null)">{{ 'common.close' | t }}</button>
    <button type="button" class="btn btn-danger" [disabled]="busy() || !cancelReason.trim()" (click)="confirmCancel()">{{ 'transfers.cancel' | t }}</button>
  </div>
</hms-drawer>
`,
})
export class StockTransfersPage implements OnInit {
  private readonly api = inject(StockFlowService);
  private readonly pharmacy = inject(PharmacyService);
  private readonly facilityContext = inject(FacilityContextService);
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);

  readonly statuses = StockTransferStatus;
  readonly canWrite = ['SuperAdmin', 'HospitalAdmin', 'Pharmacist', 'Manager'].some((r) => this.auth.hasRole(r));
  readonly activeFacilityId = this.facilityContext.getActiveFacilityId();

  readonly transfers = signal<StockTransfer[]>([]);
  readonly facilities = signal<StockFacilityDto[]>([]);
  readonly otherFacilities = computed(() => this.facilities().filter((f) => f.id !== this.activeFacilityId));
  readonly products = signal<ProductListDto[]>([]);
  readonly open = signal(true);
  readonly error = signal('');
  readonly busy = signal(false);

  readonly requestOpen = signal(false);
  readonly draft = signal<DraftLine[]>([]);
  readonly formError = signal('');
  fromFacilityId: number | null = null;
  toFacilityId: number | null = null;
  pickProductId: number | null = null;
  pickQty = 1;
  note = '';

  readonly shipping = signal<number | null>(null);
  shipQty: Record<number, number> = {};

  readonly cancelling = signal<StockTransfer | null>(null);
  cancelReason = '';

  ngOnInit(): void {
    this.load();
    this.pharmacy.getStockByFacility(null).subscribe({ next: (s) => this.facilities.set(s.facilities), error: () => this.facilities.set([]) });
  }

  private fail(e: unknown): string {
    return apiErrorMessage(e, this.i18n.t('common.error'));
  }

  setOpen(v: boolean): void {
    this.open.set(v);
    this.load();
  }

  private load(): void {
    this.error.set('');
    this.api.transfers(this.open()).subscribe({ next: (t) => this.transfers.set(t), error: (e) => this.error.set(this.fail(e)) });
  }

  statusLabel(s: StockTransferStatus): string {
    return this.i18n.t(['transfers.status.requested', 'transfers.status.shipped', 'transfers.status.received', 'transfers.status.cancelled'][s]);
  }

  badge(s: StockTransferStatus): string {
    return ['bg-warning-subtle text-warning', 'bg-info-subtle text-info', 'bg-success-subtle text-success', 'bg-secondary-subtle text-secondary'][s];
  }

  /** With no facility chosen (hospital-wide view) every action is offered; the server checks the facility. */
  canShip(t: StockTransfer): boolean {
    return !this.activeFacilityId || t.direction === 'out';
  }

  canReceive(t: StockTransfer): boolean {
    return !this.activeFacilityId || t.direction === 'in';
  }

  // ── request
  startRequest(): void {
    this.fromFacilityId = null;
    this.toFacilityId = this.activeFacilityId;
    this.draft.set([]);
    this.note = '';
    this.pickProductId = null;
    this.pickQty = 1;
    this.formError.set('');
    this.requestOpen.set(true);
    if (!this.products().length) {
      this.pharmacy.getProducts({ page: 1, pageSize: 500, search: null, isActive: true, sortBy: 'Name', sortDescending: false })
        .subscribe({ next: (r) => this.products.set(r.items ?? []) });
    }
  }

  private add(productId: number, name: string, qty: number): void {
    const lines = [...this.draft()];
    const existing = lines.find((l) => l.productId === productId);
    if (existing) existing.quantity += qty;
    else lines.push({ productId, name, quantity: qty });
    this.draft.set(lines);
  }

  addPicked(): void {
    const p = this.products().find((x) => x.id === this.pickProductId);
    const qty = Math.floor(Number(this.pickQty));
    if (!p || !(qty > 0)) return;
    this.add(p.id, p.name, qty);
    this.pickProductId = null;
    this.pickQty = 1;
  }

  onScan(code: string): void {
    this.api.scan(code).subscribe({
      next: (p) => {
        if (!p.isActive) return this.formError.set(this.i18n.t('barcode.inactive'));
        this.formError.set('');
        this.add(p.id, p.name, 1);
      },
      error: (e) => this.formError.set(this.fail(e)),
    });
  }

  setQty(i: number, v: number | string): void {
    const lines = [...this.draft()];
    lines[i] = { ...lines[i], quantity: Math.max(1, Math.floor(Number(v) || 1)) };
    this.draft.set(lines);
  }

  removeLine(i: number): void {
    this.draft.set(this.draft().filter((_, idx) => idx !== i));
  }

  submitRequest(): void {
    const to = this.activeFacilityId ?? this.toFacilityId;
    if (!this.fromFacilityId) return this.formError.set(this.i18n.t('transfers.errors.from'));
    if (!to) return this.formError.set(this.i18n.t('transfers.errors.to'));
    if (to === this.fromFacilityId) return this.formError.set(this.i18n.t('transfers.errors.same'));
    if (!this.draft().length) return this.formError.set(this.i18n.t('transfers.errors.lines'));
    if (this.draft().some((l) => l.quantity < 1 || l.quantity > 100000)) return this.formError.set(this.i18n.t('transfers.errors.quantity'));
    this.busy.set(true);
    this.api
      .requestTransfer({
        fromFacilityId: this.fromFacilityId,
        toFacilityId: to,
        note: this.note.trim() || null,
        lines: this.draft().map((l) => ({ productId: l.productId, quantity: l.quantity })),
      })
      .subscribe({
        next: (t) => {
          this.busy.set(false);
          this.requestOpen.set(false);
          this.feedback.success(this.i18n.t('transfers.requestedOk').replace('{0}', t.number));
          this.setOpen(true);
        },
        error: (e) => {
          this.busy.set(false);
          this.formError.set(this.fail(e));
        },
      });
  }

  // ── ship / receive / cancel
  startShip(t: StockTransfer): void {
    this.shipQty = Object.fromEntries(t.lines.map((l) => [l.id, l.quantityRequested]));
    this.shipping.set(t.id);
  }

  ship(t: StockTransfer): void {
    const quantities = t.lines.map((l) => ({ lineId: l.id, quantity: Math.max(0, Math.floor(Number(this.shipQty[l.id]) || 0)) }));
    if (quantities.some((q, i) => q.quantity > t.lines[i].quantityRequested)) return this.feedback.warning(this.i18n.t('transfers.errors.moreThanAsked'));
    if (quantities.every((q) => q.quantity === 0)) return this.feedback.warning(this.i18n.t('transfers.errors.nothing'));
    this.run(this.api.ship(t.id, quantities), 'transfers.shippedOk', () => this.shipping.set(null));
  }

  async receive(t: StockTransfer): Promise<void> {
    const ok = await this.feedback.confirm({
      title: this.i18n.t('transfers.receiveTitle'),
      message: this.i18n.t('transfers.receiveMessage'),
      confirmText: this.i18n.t('transfers.receive'),
    });
    if (ok) this.run(this.api.receive(t.id, null), 'transfers.receivedOk');
  }

  startCancel(t: StockTransfer): void {
    this.cancelReason = '';
    this.cancelling.set(t);
  }

  confirmCancel(): void {
    const t = this.cancelling();
    if (!t || !this.cancelReason.trim()) return;
    this.run(this.api.cancel(t.id, this.cancelReason.trim()), 'transfers.cancelledOk', () => this.cancelling.set(null));
  }

  private run(obs: ReturnType<StockFlowService['receive']>, okKey: string, after?: () => void): void {
    this.busy.set(true);
    obs.subscribe({
      next: () => {
        this.busy.set(false);
        after?.();
        this.feedback.success(this.i18n.t(okKey));
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(this.fail(e));
      },
    });
  }
}
