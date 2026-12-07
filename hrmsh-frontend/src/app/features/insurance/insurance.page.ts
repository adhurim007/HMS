import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { CLAIM_STATUS_META, ClaimDto, ClaimStatus, InsurancePlanDto, InsuranceService, InsurerDto } from './insurance.api';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

type Dialog =
  | { kind: 'decide'; claim: ClaimDto }
  | { kind: 'pay'; claim: ClaimDto }
  | { kind: 'insurer'; insurer: InsurerDto | null }
  | { kind: 'plan'; insurer: InsurerDto; plan: InsurancePlanDto | null }
  | { kind: 'remittance' };

/**
 * Health insurance: the claims workbench (submit, record the insurer's decision and payment, export)
 * and the configuration of insurers and their plans.
 */
@Component({
    selector: 'app-insurance-page',
    imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
    templateUrl: './insurance.page.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    styles: [`.modal.d-block { background: transparent; } .claims td { vertical-align: middle; }`]
})
export class InsurancePage implements OnInit {
  private readonly service = inject(InsuranceService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly Status = ClaimStatus;
  readonly statusMeta = CLAIM_STATUS_META;
  readonly statusFilters: (ClaimStatus | null)[] = [null, ClaimStatus.Draft, ClaimStatus.Submitted, ClaimStatus.Approved,
    ClaimStatus.PartiallyApproved, ClaimStatus.Rejected, ClaimStatus.Paid];

  readonly canManage = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance'].some((r) => this.auth.hasRole(r));
  readonly canConfigure = ['SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r));

  readonly tab = signal<'claims' | 'insurers'>('claims');
  readonly insurers = signal<InsurerDto[]>([]);
  readonly claims = signal<ClaimDto[]>([]);
  readonly total = signal(0);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly success = signal<string | null>(null);
  readonly busy = signal(false);
  readonly dialog = signal<Dialog | null>(null);
  readonly selected = signal<Set<number>>(new Set());

  status: ClaimStatus | null = null;
  insurerId: number | null = null;
  overdueOnly = false;
  page = 1;
  readonly pageSize = 25;

  // dialog fields
  amount = 0;
  note = '';
  form: Record<string, any> = {};

  readonly selectedDrafts = computed(() => this.claims().filter((c) => c.status === ClaimStatus.Draft && this.selected().has(c.id)));
  readonly totals = computed(() => {
    const list = this.claims();
    return {
      claimed: list.reduce((s, c) => s + c.claimedAmount, 0),
      owed: list.reduce((s, c) => s + (c.status === ClaimStatus.Submitted ? c.claimedAmount
        : c.status === ClaimStatus.Approved || c.status === ClaimStatus.PartiallyApproved ? (c.approvedAmount ?? 0) - c.paidAmount : 0), 0),
      overdue: list.filter((c) => c.isOverdue).length,
    };
  });

  ngOnInit(): void {
    this.loadInsurers();
    this.loadClaims();
  }

  loadInsurers(): void {
    this.service.insurers(true).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((list) => this.insurers.set(list));
  }

  loadClaims(page = this.page): void {
    this.page = page;
    this.loading.set(true);
    this.service
      .claims({ status: this.status, insurerId: this.insurerId, overdueOnly: this.overdueOnly, page, pageSize: this.pageSize })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (r) => {
          this.claims.set(r.items ?? []);
          this.total.set(r.totalCount ?? 0);
          this.selected.set(new Set());
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err));
          this.loading.set(false);
        },
      });
  }

  setStatus(s: ClaimStatus | null): void {
    this.status = s;
    this.loadClaims(1);
  }

  toggle(c: ClaimDto): void {
    const next = new Set(this.selected());
    next.has(c.id) ? next.delete(c.id) : next.add(c.id);
    this.selected.set(next);
  }

  toggleAllDrafts(checked: boolean): void {
    this.selected.set(new Set(checked ? this.claims().filter((c) => c.status === ClaimStatus.Draft).map((c) => c.id) : []));
  }

  submitSelected(): void {
    const ids = this.selectedDrafts().map((c) => c.id);
    if (!ids.length) return;
    this.run(this.service.submit(ids), () => this.success.set(`${ids.length} claim(s) submitted.`));
  }

  exportCsv(): void {
    this.service.exportCsv(this.insurerId, this.status).subscribe({ error: (err) => this.error.set(apiErrorMessage(err)) });
  }

  openDecide(c: ClaimDto): void {
    this.amount = c.claimedAmount;
    this.note = '';
    this.error.set(null);
    this.dialog.set({ kind: 'decide', claim: c });
  }

  openPay(c: ClaimDto): void {
    this.amount = Math.round(((c.approvedAmount ?? 0) - c.paidAmount) * 100) / 100;
    this.note = '';
    this.error.set(null);
    this.dialog.set({ kind: 'pay', claim: c });
  }

  confirmDialog(): void {
    const d = this.dialog();
    if (!d) return;
    switch (d.kind) {
      case 'decide':
        this.run(this.service.decide(d.claim.id, Number(this.amount), this.note || null), () => this.dialog.set(null));
        break;
      case 'pay':
        this.run(this.service.pay(d.claim.id, Number(this.amount), this.note || null), () => this.dialog.set(null));
        break;
      case 'remittance':
        this.busy.set(true);
        this.error.set(null);
        this.service.remittance(Number(this.form['insurerId']), Number(this.form['amount']), this.form['reference'])
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: (r) => {
              this.busy.set(false);
              this.dialog.set(null);
              this.success.set(`Transfer booked: ${r.allocated.toFixed(2)} € over ${r.claimsTouched} claim(s), ${r.claimsPaid} fully paid` +
                (r.unallocated > 0 ? `; ${r.unallocated.toFixed(2)} € not matched to any approved claim.` : '.'));
              this.loadClaims();
            },
            error: (err) => {
              this.busy.set(false);
              this.error.set(apiErrorMessage(err));
            },
          });
        break;
      case 'insurer':
        this.run(this.service.saveInsurer(d.insurer?.id ?? null, { ...this.form, paymentTermsDays: Number(this.form['paymentTermsDays']) }), () => {
          this.dialog.set(null);
          this.loadInsurers();
        }, false);
        break;
      case 'plan':
        this.run(
          this.service.savePlan(d.insurer.id, d.plan?.id ?? null, {
            ...this.form,
            servicesCoveragePercent: Number(this.form['servicesCoveragePercent']),
            laboratoryCoveragePercent: Number(this.form['laboratoryCoveragePercent']),
            pharmacyCoveragePercent: Number(this.form['pharmacyCoveragePercent']),
            copayPerInvoice: Number(this.form['copayPerInvoice']) || 0,
            annualLimit: this.form['annualLimit'] ? Number(this.form['annualLimit']) : null,
          }),
          () => {
            this.dialog.set(null);
            this.loadInsurers();
          },
          false,
        );
        break;
    }
  }

  /** One bank transfer from an insurer, spread over its approved claims (oldest first). */
  openRemittance(): void {
    this.form = { insurerId: this.insurerId, amount: null, reference: '' };
    this.error.set(null);
    this.dialog.set({ kind: 'remittance' });
  }

  openInsurer(insurer: InsurerDto | null): void {
    this.form = insurer
      ? { name: insurer.name, code: insurer.code, phone: insurer.phone, email: insurer.email, paymentTermsDays: insurer.paymentTermsDays, isActive: insurer.isActive }
      : { name: '', code: '', phone: '', email: '', paymentTermsDays: 30, isActive: true };
    this.error.set(null);
    this.dialog.set({ kind: 'insurer', insurer });
  }

  openPlan(insurer: InsurerDto, plan: InsurancePlanDto | null): void {
    this.form = plan
      ? { ...plan }
      : { name: '', servicesCoveragePercent: 80, laboratoryCoveragePercent: 80, pharmacyCoveragePercent: 0, copayPerInvoice: 0, annualLimit: null, isActive: true };
    this.error.set(null);
    this.dialog.set({ kind: 'plan', insurer, plan });
  }

  outstanding(c: ClaimDto): number {
    if (c.status === ClaimStatus.Submitted) return c.claimedAmount;
    if (c.status === ClaimStatus.Approved || c.status === ClaimStatus.PartiallyApproved) return (c.approvedAmount ?? 0) - c.paidAmount;
    return 0;
  }

  private run<T>(obs: Observable<T>, done: () => void, reloadClaims = true): void {
    this.busy.set(true);
    this.error.set(null);
    this.success.set(null);
    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        done();
        if (reloadClaims) this.loadClaims();
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }
}
