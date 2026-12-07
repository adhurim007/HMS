import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DrawerComponent, FeedbackService, PageHeaderComponent, StatCardComponent } from '../../../shared/ui';
import { Expense, ExpenseCategory, ExpenseList, FinanceService, todayIso } from './finance.api';

interface ExpenseForm {
  id: number | null;
  categoryId: string;
  expenseDate: string;
  description: string;
  amount: string;
  payeeName: string;
  documentNumber: string;
  dueDate: string;
  notes: string;
  payNow: boolean;
  paymentMethod: string;
  paymentReference: string;
  paidFromTill: boolean;
}

const PAYMENT_METHODS = ['Cash', 'Card', 'Bank Transfer'];

function monthStart(): string {
  return todayIso().slice(0, 8) + '01';
}

/** Hospital expenses: list with filters and totals, recording and paying them, and the categories. */
@Component({
  selector: 'app-expenses-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DatePipe, DecimalPipe, TranslatePipe, DrawerComponent, PageHeaderComponent, StatCardComponent],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'finance.expenses.title' | t" [subtitle]="'finance.expenses.subtitle' | t">
    <a routerLink="/billing/daily-close" class="btn btn-outline-secondary btn-sm">{{ 'menu.finance.dailyClose' | t }}</a>
    <button type="button" class="btn btn-outline-secondary btn-sm" (click)="openCategories()">{{ 'finance.expenses.categories' | t }}</button>
    <button type="button" class="btn btn-primary btn-sm" (click)="startNew()"><i class="ri-add-line me-1" aria-hidden="true"></i>{{ 'finance.expenses.new' | t }}</button>
  </hms-page-header>

  <form class="card card-body py-2 mb-3" (ngSubmit)="search(1)">
    <div class="row g-2 align-items-end">
      <div class="col-6 col-md-2">
        <label class="form-label small mb-1" for="ex-from">{{ 'finance.from' | t }}</label>
        <input id="ex-from" type="date" class="form-control form-control-sm" name="from" [(ngModel)]="from" />
      </div>
      <div class="col-6 col-md-2">
        <label class="form-label small mb-1" for="ex-to">{{ 'finance.to' | t }}</label>
        <input id="ex-to" type="date" class="form-control form-control-sm" name="to" [(ngModel)]="to" />
      </div>
      <div class="col-6 col-md-2">
        <label class="form-label small mb-1" for="ex-cat">{{ 'finance.expenses.category' | t }}</label>
        <select id="ex-cat" class="form-select form-select-sm" name="categoryId" [(ngModel)]="categoryId">
          <option value="">{{ 'common.all' | t }}</option>
          @for (c of categories(); track c.id) { <option [value]="c.id">{{ c.name }}</option> }
        </select>
      </div>
      <div class="col-6 col-md-2">
        <label class="form-label small mb-1" for="ex-paid">{{ 'finance.expenses.status' | t }}</label>
        <select id="ex-paid" class="form-select form-select-sm" name="paid" [(ngModel)]="paid">
          <option value="">{{ 'common.all' | t }}</option>
          <option value="true">{{ 'finance.expenses.paid' | t }}</option>
          <option value="false">{{ 'finance.expenses.unpaid' | t }}</option>
        </select>
      </div>
      <div class="col-8 col-md-3">
        <label class="form-label small mb-1" for="ex-search">{{ 'common.search' | t }}</label>
        <input id="ex-search" class="form-control form-control-sm" name="search" [(ngModel)]="text" maxlength="100"
               [placeholder]="'finance.expenses.searchHint' | t" />
      </div>
      <div class="col-4 col-md-1 d-grid">
        <button type="submit" class="btn btn-sm btn-secondary">{{ 'common.filter' | t }}</button>
      </div>
    </div>
  </form>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  @if (data(); as d) {
    <div class="row g-3 mb-3">
      <div class="col-md-4"><hms-stat-card [label]="'finance.expenses.total' | t" [value]="(d.total | number: '1.2-2') ?? ''" [note]="d.totalCount + ' ' + ('finance.expenses.records' | t)" icon="ri-wallet-3-line" /></div>
      <div class="col-md-4"><hms-stat-card [label]="'finance.expenses.paid' | t" [value]="(d.paid | number: '1.2-2') ?? ''" icon="ri-checkbox-circle-line" /></div>
      <div class="col-md-4"><hms-stat-card [label]="'finance.expenses.unpaid' | t" [value]="(d.unpaid | number: '1.2-2') ?? ''" icon="ri-time-line"
                                            [chip]="d.unpaid > 0 ? ('finance.expenses.toPay' | t) : null" chipTone="warning" /></div>
    </div>

    <div class="row g-3">
      <div class="col-xl-9">
        <div class="card">
          <div class="table-responsive">
            <table class="table table-sm table-hover align-middle mb-0">
              <thead class="table-light">
                <tr>
                  <th scope="col">{{ 'finance.date' | t }}</th>
                  <th scope="col">{{ 'finance.expenses.category' | t }}</th>
                  <th scope="col">{{ 'finance.expenses.description' | t }}</th>
                  <th scope="col">{{ 'finance.expenses.payee' | t }}</th>
                  <th scope="col" class="text-end">{{ 'finance.amount' | t }}</th>
                  <th scope="col">{{ 'finance.expenses.status' | t }}</th>
                  <th scope="col"><span class="visually-hidden">{{ 'common.actions' | t }}</span></th>
                </tr>
              </thead>
              <tbody>
                @for (e of d.items; track e.id) {
                  <tr>
                    <td class="text-nowrap">{{ e.expenseDate | date: 'dd.MM.yyyy' }}</td>
                    <td>{{ e.categoryName }}</td>
                    <td>
                      {{ e.description }}
                      @if (e.documentNumber) { <div class="small text-muted">{{ 'finance.expenses.document' | t }}: {{ e.documentNumber }}</div> }
                    </td>
                    <td>{{ e.supplierName || e.payeeName }}</td>
                    <td class="text-end fw-semibold text-nowrap">{{ e.amount | number: '1.2-2' }}</td>
                    <td class="text-nowrap">
                      @if (e.paidAt) {
                        <span class="badge bg-success-subtle text-success">{{ 'finance.expenses.paid' | t }}</span>
                        <div class="small text-muted">{{ ('pay.' + e.paymentMethod) | t }}@if (e.paidFromTill) { · {{ 'finance.expenses.fromTill' | t }} }</div>
                      } @else {
                        <span class="badge bg-warning-subtle text-warning">{{ 'finance.expenses.unpaid' | t }}</span>
                        @if (e.dueDate) { <div class="small" [class.text-danger]="overdue(e)">{{ 'finance.expenses.due' | t }} {{ e.dueDate | date: 'dd.MM.yyyy' }}</div> }
                      }
                    </td>
                    <td class="text-end text-nowrap">
                      @if (e.locked) {
                        <span class="text-muted small" [title]="'finance.expenses.lockedHint' | t"><i class="ri-lock-line" aria-hidden="true"></i> {{ 'finance.expenses.locked' | t }}</span>
                      } @else {
                        @if (!e.paidAt) {
                          <button type="button" class="btn btn-sm btn-soft-success" (click)="startPay(e)">{{ 'finance.expenses.pay' | t }}</button>
                        }
                        <button type="button" class="btn btn-sm btn-link" (click)="edit(e)">{{ 'common.edit' | t }}</button>
                        <button type="button" class="btn btn-sm btn-link text-danger" (click)="remove(e)">{{ 'common.delete' | t }}</button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="7" class="text-center text-muted py-4">{{ 'finance.expenses.empty' | t }}</td></tr>
                }
              </tbody>
            </table>
          </div>
          @if (pages() > 1) {
            <div class="card-footer d-flex justify-content-between align-items-center py-2">
              <button type="button" class="btn btn-sm btn-light" [disabled]="page() <= 1" (click)="search(page() - 1)">‹ {{ 'common.previous' | t }}</button>
              <span class="small text-muted">{{ page() }} / {{ pages() }}</span>
              <button type="button" class="btn btn-sm btn-light" [disabled]="page() >= pages()" (click)="search(page() + 1)">{{ 'common.next' | t }} ›</button>
            </div>
          }
        </div>
      </div>
      <div class="col-xl-3">
        <div class="card">
          <div class="card-header"><h6 class="mb-0">{{ 'finance.expenses.byCategory' | t }}</h6></div>
          <ul class="list-group list-group-flush">
            @for (c of d.byCategory; track c.category) {
              <li class="list-group-item d-flex justify-content-between py-2">
                <span>{{ c.category }} <span class="text-muted small">· {{ c.count }}</span></span>
                <strong>{{ c.amount | number: '1.2-2' }}</strong>
              </li>
            } @empty { <li class="list-group-item text-muted small">{{ 'finance.expenses.empty' | t }}</li> }
          </ul>
        </div>
      </div>
    </div>
  }
</div>

<hms-drawer [open]="formOpen()" [title]="(form.id ? 'finance.expenses.edit' : 'finance.expenses.new') | t" (closed)="formOpen.set(false)">
  <form id="expense-form" (ngSubmit)="save()" novalidate>
    <div class="mb-2">
      <label class="form-label" for="ef-cat">{{ 'finance.expenses.category' | t }} *</label>
      <select id="ef-cat" class="form-select" name="categoryId" [(ngModel)]="form.categoryId" required>
        <option value="">—</option>
        @for (c of activeCategories(); track c.id) { <option [value]="c.id">{{ c.name }}</option> }
      </select>
    </div>
    <div class="row g-2 mb-2">
      <div class="col-6">
        <label class="form-label" for="ef-date">{{ 'finance.date' | t }} *</label>
        <input id="ef-date" type="date" class="form-control" name="expenseDate" [(ngModel)]="form.expenseDate" [max]="today" required />
      </div>
      <div class="col-6">
        <label class="form-label" for="ef-amount">{{ 'finance.amount' | t }} *</label>
        <input id="ef-amount" class="form-control text-end" name="amount" inputmode="decimal" [(ngModel)]="form.amount"
               [disabled]="form.paidFromTill" maxlength="12" required />
        @if (form.paidFromTill) { <div class="form-text">{{ 'finance.expenses.tillAmountFixed' | t }}</div> }
      </div>
    </div>
    <div class="mb-2">
      <label class="form-label" for="ef-desc">{{ 'finance.expenses.description' | t }} *</label>
      <input id="ef-desc" class="form-control" name="description" [(ngModel)]="form.description" maxlength="500" required />
    </div>
    <div class="row g-2 mb-2">
      <div class="col-7">
        <label class="form-label" for="ef-payee">{{ 'finance.expenses.payee' | t }}</label>
        <input id="ef-payee" class="form-control" name="payeeName" [(ngModel)]="form.payeeName" maxlength="200" />
      </div>
      <div class="col-5">
        <label class="form-label" for="ef-doc">{{ 'finance.expenses.document' | t }}</label>
        <input id="ef-doc" class="form-control" name="documentNumber" [(ngModel)]="form.documentNumber" maxlength="100" />
      </div>
    </div>
    <div class="mb-2">
      <label class="form-label" for="ef-due">{{ 'finance.expenses.dueDate' | t }}</label>
      <input id="ef-due" type="date" class="form-control" name="dueDate" [(ngModel)]="form.dueDate" [min]="form.expenseDate" />
    </div>
    <div class="mb-2">
      <label class="form-label" for="ef-notes">{{ 'finance.expenses.notes' | t }}</label>
      <textarea id="ef-notes" class="form-control" rows="2" name="notes" [(ngModel)]="form.notes" maxlength="1000"></textarea>
    </div>
    @if (!editingPaid()) {
      <div class="form-check mb-2">
        <input id="ef-paynow" type="checkbox" class="form-check-input" name="payNow" [(ngModel)]="form.payNow" />
        <label class="form-check-label" for="ef-paynow">{{ 'finance.expenses.payNow' | t }}</label>
      </div>
      @if (form.payNow) {
        <div class="row g-2 mb-2">
          <div class="col-6">
            <label class="form-label" for="ef-method">{{ 'finance.method' | t }}</label>
            <select id="ef-method" class="form-select" name="paymentMethod" [(ngModel)]="form.paymentMethod">
              @for (m of methods; track m) { <option [value]="m">{{ ('pay.' + m) | t }}</option> }
            </select>
          </div>
          <div class="col-6">
            <label class="form-label" for="ef-ref">{{ 'finance.reference' | t }}</label>
            <input id="ef-ref" class="form-control" name="paymentReference" [(ngModel)]="form.paymentReference" maxlength="100" />
          </div>
          @if (form.paymentMethod === 'Cash') { <div class="col-12 form-text">{{ 'finance.expenses.cashHint' | t }}</div> }
        </div>
      }
    }
    @if (formError()) { <div class="alert alert-danger py-2 small" role="alert">{{ formError() }}</div> }
  </form>
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="formOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="submit" form="expense-form" class="btn btn-primary" [disabled]="saving()">{{ 'common.save' | t }}</button>
  </div>
</hms-drawer>

<hms-drawer [open]="!!paying()" [title]="'finance.expenses.pay' | t" [subtitle]="paying()?.description ?? null" (closed)="paying.set(null)">
  @if (paying(); as p) {
    <p class="mb-3">{{ 'finance.amount' | t }}: <strong>{{ p.amount | number: '1.2-2' }}</strong></p>
    <div class="mb-2">
      <label class="form-label" for="pay-method">{{ 'finance.method' | t }}</label>
      <select id="pay-method" class="form-select" [(ngModel)]="payMethod">
        @for (m of methods; track m) { <option [value]="m">{{ ('pay.' + m) | t }}</option> }
      </select>
      @if (payMethod === 'Cash') { <div class="form-text">{{ 'finance.expenses.cashHint' | t }}</div> }
    </div>
    <div class="mb-2">
      <label class="form-label" for="pay-ref">{{ 'finance.reference' | t }}</label>
      <input id="pay-ref" class="form-control" [(ngModel)]="payReference" maxlength="100" />
    </div>
  }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="paying.set(null)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-success" [disabled]="saving()" (click)="confirmPay()">{{ 'finance.expenses.pay' | t }}</button>
  </div>
</hms-drawer>

<hms-drawer [open]="categoriesOpen()" [title]="'finance.expenses.categories' | t" (closed)="categoriesOpen.set(false)">
  <ul class="list-group mb-3">
    @for (c of categories(); track c.id) {
      <li class="list-group-item d-flex justify-content-between align-items-center">
        <span [class.text-muted]="!c.isActive">{{ c.name }} @if (c.accountCode) { <span class="small text-muted">· {{ c.accountCode }}</span> }</span>
        <button type="button" class="btn btn-sm btn-link" (click)="editCategory(c)">{{ 'common.edit' | t }}</button>
      </li>
    }
  </ul>
  <form (ngSubmit)="saveCategory()" class="border rounded p-2">
    <div class="fw-semibold small mb-2">{{ (cat.id ? 'finance.expenses.editCategory' : 'finance.expenses.newCategory') | t }}</div>
    <div class="row g-2">
      <div class="col-7"><input class="form-control form-control-sm" name="catName" [(ngModel)]="cat.name" maxlength="100" [placeholder]="'finance.expenses.categoryName' | t" [attr.aria-label]="'finance.expenses.categoryName' | t" /></div>
      <div class="col-5"><input class="form-control form-control-sm" name="catCode" [(ngModel)]="cat.accountCode" maxlength="30" [placeholder]="'finance.expenses.accountCode' | t" [attr.aria-label]="'finance.expenses.accountCode' | t" /></div>
      <div class="col-12 form-check ms-1">
        <input id="cat-active" type="checkbox" class="form-check-input" name="catActive" [(ngModel)]="cat.isActive" />
        <label class="form-check-label small" for="cat-active">{{ 'finance.expenses.active' | t }}</label>
      </div>
    </div>
    <div class="d-flex justify-content-end gap-2 mt-2">
      @if (cat.id) { <button type="button" class="btn btn-sm btn-light" (click)="resetCategory()">{{ 'common.cancel' | t }}</button> }
      <button type="submit" class="btn btn-sm btn-primary" [disabled]="!cat.name.trim() || saving()">{{ 'common.save' | t }}</button>
    </div>
  </form>
</hms-drawer>
`,
})
export class ExpensesPage implements OnInit {
  private readonly api = inject(FinanceService);
  private readonly i18n = inject(I18nService);
  private readonly feedback = inject(FeedbackService);

  readonly methods = PAYMENT_METHODS;
  readonly today = todayIso();
  private readonly pageSize = 50;

  from = monthStart();
  to = todayIso();
  categoryId = '';
  paid = '';
  text = '';

  readonly data = signal<ExpenseList | null>(null);
  readonly categories = signal<ExpenseCategory[]>([]);
  readonly activeCategories = computed(() => this.categories().filter((c) => c.isActive));
  readonly page = signal(1);
  readonly pages = computed(() => Math.max(1, Math.ceil((this.data()?.totalCount ?? 0) / this.pageSize)));
  readonly error = signal('');
  readonly saving = signal(false);

  readonly formOpen = signal(false);
  readonly formError = signal('');
  readonly editingPaid = signal(false);
  form: ExpenseForm = this.blank();

  readonly paying = signal<Expense | null>(null);
  payMethod = 'Cash';
  payReference = '';

  readonly categoriesOpen = signal(false);
  cat = { id: null as number | null, name: '', accountCode: '', isActive: true };

  ngOnInit(): void {
    this.loadCategories();
    this.search(1);
  }

  private fail(e: unknown): string {
    return apiErrorMessage(e, this.i18n.t('common.error'));
  }

  private loadCategories(): void {
    this.api.categories().subscribe({ next: (c) => this.categories.set(c), error: (e) => this.error.set(this.fail(e)) });
  }

  search(page: number): void {
    if (this.from && this.to && this.to < this.from) {
      this.error.set(this.i18n.t('finance.errors.range'));
      return;
    }
    this.error.set('');
    this.page.set(page);
    this.api
      .list({
        from: this.from || null,
        to: this.to || null,
        categoryId: this.categoryId ? Number(this.categoryId) : null,
        paid: this.paid === '' ? null : this.paid === 'true',
        search: this.text.trim() || null,
        page,
        pageSize: this.pageSize,
      })
      .subscribe({ next: (d) => this.data.set(d), error: (e) => this.error.set(this.fail(e)) });
  }

  overdue(e: Expense): boolean {
    return !e.paidAt && !!e.dueDate && e.dueDate.slice(0, 10) < this.today;
  }

  private blank(): ExpenseForm {
    return {
      id: null, categoryId: '', expenseDate: todayIso(), description: '', amount: '', payeeName: '', documentNumber: '',
      dueDate: '', notes: '', payNow: false, paymentMethod: 'Cash', paymentReference: '', paidFromTill: false,
    };
  }

  startNew(): void {
    this.form = this.blank();
    this.editingPaid.set(false);
    this.formError.set('');
    this.formOpen.set(true);
  }

  edit(e: Expense): void {
    this.form = {
      id: e.id,
      categoryId: String(e.categoryId),
      expenseDate: e.expenseDate.slice(0, 10),
      description: e.description,
      amount: String(e.amount),
      payeeName: e.payeeName ?? '',
      documentNumber: e.documentNumber ?? '',
      dueDate: e.dueDate ? e.dueDate.slice(0, 10) : '',
      notes: e.notes ?? '',
      payNow: false,
      paymentMethod: 'Cash',
      paymentReference: '',
      paidFromTill: e.paidFromTill,
    };
    this.editingPaid.set(!!e.paidAt);
    this.formError.set('');
    this.formOpen.set(true);
  }

  /** Same rules as the server, so the drawer explains what is wrong before sending. */
  private validate(): string | null {
    const f = this.form;
    const amount = Number(f.amount.replace(',', '.'));
    if (!f.categoryId) return 'finance.errors.category';
    if (!f.expenseDate) return 'finance.errors.date';
    if (f.expenseDate > this.today) return 'finance.errors.future';
    if (!f.description.trim()) return 'finance.errors.description';
    if (!Number.isFinite(amount) || amount <= 0) return 'finance.errors.amount';
    if (amount >= 100_000_000) return 'finance.errors.amountTooLarge';
    if (f.dueDate && f.dueDate < f.expenseDate) return 'finance.errors.dueDate';
    return null;
  }

  save(): void {
    const invalid = this.validate();
    if (invalid) {
      this.formError.set(this.i18n.t(invalid));
      return;
    }
    const f = this.form;
    this.saving.set(true);
    this.api
      .save({
        id: f.id,
        categoryId: Number(f.categoryId),
        expenseDate: f.expenseDate,
        description: f.description.trim(),
        amount: Number(f.amount.replace(',', '.')),
        payeeName: f.payeeName.trim() || null,
        documentNumber: f.documentNumber.trim() || null,
        dueDate: f.dueDate || null,
        notes: f.notes.trim() || null,
        payNow: f.payNow,
        paymentMethod: f.payNow ? f.paymentMethod : null,
        paymentReference: f.payNow ? f.paymentReference.trim() || null : null,
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.formOpen.set(false);
          this.feedback.success(this.i18n.t('finance.expenses.saved'));
          this.search(this.page());
        },
        error: (e) => {
          this.saving.set(false);
          this.formError.set(this.fail(e));
        },
      });
  }

  startPay(e: Expense): void {
    this.payMethod = 'Cash';
    this.payReference = '';
    this.paying.set(e);
  }

  confirmPay(): void {
    const e = this.paying();
    if (!e) return;
    this.saving.set(true);
    this.api.pay(e.id, this.payMethod, this.payReference.trim() || null).subscribe({
      next: () => {
        this.saving.set(false);
        this.paying.set(null);
        this.feedback.success(this.i18n.t('finance.expenses.paidOk'));
        this.search(this.page());
      },
      error: (err) => {
        this.saving.set(false);
        this.feedback.error(this.fail(err));
      },
    });
  }

  async remove(e: Expense): Promise<void> {
    const ok = await this.feedback.confirm({
      title: this.i18n.t('finance.expenses.deleteTitle'),
      message: `${e.description} · ${e.amount.toFixed(2)}`,
      confirmText: this.i18n.t('common.delete'),
      danger: true,
    });
    if (!ok) return;
    this.api.remove(e.id).subscribe({
      next: () => {
        this.feedback.success(this.i18n.t('finance.expenses.deleted'));
        this.search(this.page());
      },
      error: (err) => this.feedback.error(this.fail(err)),
    });
  }

  openCategories(): void {
    this.resetCategory();
    this.categoriesOpen.set(true);
  }

  editCategory(c: ExpenseCategory): void {
    this.cat = { id: c.id, name: c.name, accountCode: c.accountCode ?? '', isActive: c.isActive };
  }

  resetCategory(): void {
    this.cat = { id: null, name: '', accountCode: '', isActive: true };
  }

  saveCategory(): void {
    if (!this.cat.name.trim()) return;
    this.saving.set(true);
    this.api
      .saveCategory({ id: this.cat.id, name: this.cat.name.trim(), accountCode: this.cat.accountCode.trim() || null, isActive: this.cat.isActive })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.resetCategory();
          this.loadCategories();
        },
        error: (e) => {
          this.saving.set(false);
          this.feedback.error(this.fail(e));
        },
      });
  }
}
