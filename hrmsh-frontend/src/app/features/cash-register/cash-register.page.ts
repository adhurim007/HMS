import { FIELD_ERRORS } from '../../shared/forms/field-errors';
import { PageHeaderComponent, StatCardComponent } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { CashRegisterService } from './cash-register.service';
import { CashRegisterSessionDto, CashRegisterSessionStatus } from './cash-register.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { PdfService } from '../../core/services/pdf.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/**
 * Cashier shift ("Arka"): open a shift with a cash float, see payments taken during the shift
 * live, and close it with a physical cash count. Shows the difference (over / short) on close
 * and keeps a searchable history of past shifts.
 */
@Component({
    selector: 'app-cash-register-page',
    imports: [CommonModule, ReactiveFormsModule, FIELD_ERRORS, TranslatePipe, PageHeaderComponent, StatCardComponent],
    templateUrl: './cash-register.page.html',
    styleUrl: './cash-register.page.scss',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class CashRegisterPage implements OnInit {
  private readonly service = inject(CashRegisterService);
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  private readonly pdf = inject(PdfService);
  readonly zLoading = signal(false);

  readonly Status = CashRegisterSessionStatus;

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly success = signal<string | null>(null);

  readonly current = signal<CashRegisterSessionDto | null>(null);
  readonly lastClosed = signal<CashRegisterSessionDto | null>(null);
  readonly showCloseForm = signal(false);

  readonly history = signal<CashRegisterSessionDto[]>([]);
  readonly historyTotal = signal(0);
  readonly historyLoading = signal(false);
  readonly historyPage = signal(1);
  readonly historyPageSize = 10;
  readonly historyPages = computed(() => Math.max(1, Math.ceil(this.historyTotal() / this.historyPageSize)));

  readonly selected = signal<CashRegisterSessionDto | null>(null);

  readonly openForm = this.fb.nonNullable.group({
    openingBalance: [0, [Validators.required, Validators.min(0)]],
    notes: [''],
  });

  readonly closeForm = this.fb.nonNullable.group({
    countedCash: [0, [Validators.required, Validators.min(0)]],
    notes: [''],
  });

  readonly historyFilter = this.fb.nonNullable.group({
    from: [''],
    to: [''],
    onlyMine: [false],
  });

  /** Live preview of the over/short amount while the cashier types the counted cash. */
  readonly countedCash = signal(0);
  readonly previewDifference = computed(() => {
    const session = this.current();
    return session ? this.countedCash() - session.expectedCash : 0;
  });

  readonly differs = computed(() => Math.abs(this.previewDifference()) >= 0.005);

  /** Payment methods are stored in English; unknown ones are shown as written. */
  methodLabel(method?: string | null): string {
    const m = method || 'Cash';
    const key = 'pay.' + m;
    const label = tr(key);
    return label === key ? m : label;
  }

  ngOnInit(): void {
    this.closeForm.controls.countedCash.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((v) => this.countedCash.set(Number(v) || 0));

    this.loadCurrent();
    this.loadHistory();
  }

  loadCurrent(): void {
    this.loading.set(true);
    this.service
      .current()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => {
          this.current.set(s);
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err));
          this.loading.set(false);
        },
      });
  }

  loadHistory(page = this.historyPage()): void {
    const f = this.historyFilter.getRawValue();
    this.historyLoading.set(true);
    this.historyPage.set(page);
    this.service
      .history({
        from: f.from || null,
        to: f.to || null,
        onlyMine: f.onlyMine,
        page,
        pageSize: this.historyPageSize,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (r) => {
          this.history.set(r.items ?? []);
          this.historyTotal.set(r.totalCount ?? 0);
          this.historyLoading.set(false);
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err));
          this.historyLoading.set(false);
        },
      });
  }

  openShift(): void {
    if (this.openForm.invalid) {
      this.openForm.markAllAsTouched();
      return;
    }
    const v = this.openForm.getRawValue();
    this.run(this.service.open(Number(v.openingBalance), v.notes || null), (s) => {
      this.current.set(s);
      this.lastClosed.set(null);
      this.openForm.reset({ openingBalance: 0, notes: '' });
      this.success.set(tr('ui.shiftOpenedPaymentsYouRecordWillNow'));
      this.loadHistory(1);
    });
  }

  startClosing(): void {
    const s = this.current();
    if (!s) return;
    this.closeForm.reset({ countedCash: s.expectedCash, notes: '' });
    this.countedCash.set(s.expectedCash);
    this.showCloseForm.set(true);
  }

  closeShift(): void {
    const s = this.current();
    if (!s || this.closeForm.invalid) {
      this.closeForm.markAllAsTouched();
      return;
    }
    const v = this.closeForm.getRawValue();
    this.run(this.service.close(s.id, Number(v.countedCash), v.notes || null), (closed) => {
      this.current.set(null);
      this.lastClosed.set(closed);
      this.showCloseForm.set(false);
      this.success.set(tr('ui.shiftClosed'));
      this.loadHistory(1);
    });
  }

  refresh(): void {
    this.loadCurrent();
  }

  viewSession(id: number): void {
    this.service
      .get(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => this.selected.set(s),
        error: (err) => this.error.set(apiErrorMessage(err)),
      });
  }

  closeDetails(): void {
    this.selected.set(null);
  }

  print(): void {
    window.print();
  }

  /** End-of-shift Z report as PDF (X report while the shift is still open). */
  zReport(sessionId: number): void {
    this.zLoading.set(true);
    this.pdf.open(`cash-register/sessions/${sessionId}/z-report`).subscribe({
      next: () => this.zLoading.set(false),
      error: (err) => {
        this.zLoading.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }

  differenceClass(value: number | null | undefined): string {
    if (value === null || value === undefined) return 'text-muted';
    if (Math.abs(value) < 0.005) return 'text-success';
    return value < 0 ? 'text-danger' : 'text-warning';
  }

  differenceLabel(value: number | null | undefined): string {
    if (value === null || value === undefined) return '—';
    if (Math.abs(value) < 0.005) return 'Balanced';
    return value < 0 ? 'Short' : 'Over';
  }

  private run(obs: import('rxjs').Observable<CashRegisterSessionDto>, done: (s: CashRegisterSessionDto) => void): void {
    this.saving.set(true);
    this.error.set(null);
    this.success.set(null);
    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (s) => {
        this.saving.set(false);
        done(s);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(apiErrorMessage(err));
      },
    });
  }
}
