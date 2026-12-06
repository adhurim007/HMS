import { ChangeDetectionStrategy, Component, ElementRef, ViewChild, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DiagnosticsService } from './diagnostics.service';
import { ScannedSampleDto } from './diagnostics.api';
import { StatusBadgeComponent } from '../../shared/ui';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';

interface ReceptionLogRow {
  at: Date;
  barcode: string;
  patient: string;
  outcome: 'received' | 'again' | 'rejected' | 'error';
  note: string;
}

/**
 * Laboratory sample reception: scan each tube's barcode (handheld scanners type it and press Enter).
 * The tube is received at once; a wrong tube can be rejected with a reason, which sends the order to re-test.
 */
@Component({
  selector: 'app-sample-reception-page',
  imports: [CommonModule, FormsModule, RouterLink, StatusBadgeComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-title-box d-sm-flex align-items-center justify-content-between">
      <h4 class="mb-sm-0">{{ 'labBarcode.reception' | t }}</h4>
      <ol class="breadcrumb m-0">
        <li class="breadcrumb-item"><a routerLink="/diagnostics/laboratory-workflow" class="text-reset">{{ 'labBarcode.laboratory' | t }}</a></li>
        <li class="breadcrumb-item active">{{ 'labBarcode.reception' | t }}</li>
      </ol>
    </div>

    <div class="row g-3">
      <div class="col-lg-7">
        <div class="card">
          <div class="card-body">
            <form (ngSubmit)="scan()" class="d-flex gap-2 mb-2">
              <div class="input-group input-group-lg">
                <span class="input-group-text"><i class="ri-barcode-line"></i></span>
                <input #scanInput class="form-control" name="code" [(ngModel)]="code" autocomplete="off" autofocus
                       [placeholder]="'labBarcode.scanPlaceholder' | t" [disabled]="busy()" />
              </div>
              <button type="submit" class="btn btn-primary btn-lg" [disabled]="busy() || !code.trim()">{{ 'labBarcode.receive' | t }}</button>
            </form>
            <div class="small text-muted">{{ 'labBarcode.scanHint' | t }}</div>

            @if (error()) {
              <div class="alert alert-danger mt-3 mb-0 d-flex align-items-center"><i class="ri-error-warning-line me-2 fs-16"></i>{{ error() }}</div>
            }

            @if (current(); as c) {
              <div class="border rounded p-3 mt-3" [class.border-success]="!c.sample.rejectedAt" [class.border-danger]="!!c.sample.rejectedAt">
                <div class="d-flex align-items-start gap-2 mb-2">
                  <div class="flex-grow-1">
                    <div class="fs-5 fw-semibold">{{ c.patientName }}</div>
                    <div class="small text-muted">{{ c.medicalRecordNumber }} @if (c.dateOfBirth) { · {{ c.dateOfBirth | date: 'dd.MM.yyyy' }} }</div>
                  </div>
                  @if (isUrgent(c)) {
                    <hms-status-badge tone="danger">{{ 'labBarcode.urgent' | t }}</hms-status-badge>
                  }
                  @if (c.sample.rejectedAt) {
                    <hms-status-badge tone="danger">{{ 'labBarcode.rejected' | t }}</hms-status-badge>
                  } @else if (c.alreadyReceived) {
                    <hms-status-badge tone="warning">{{ 'labBarcode.alreadyReceived' | t }}</hms-status-badge>
                  } @else {
                    <hms-status-badge tone="success">{{ 'labBarcode.received' | t }}</hms-status-badge>
                  }
                </div>
                <div class="row small g-2">
                  <div class="col-sm-6"><span class="text-muted">{{ 'labBarcode.barcode' | t }}:</span> <code>{{ c.sample.sampleBarcode }}</code></div>
                  <div class="col-sm-6"><span class="text-muted">{{ 'labBarcode.specimen' | t }}:</span> {{ c.sample.sampleType }}</div>
                  <div class="col-sm-6"><span class="text-muted">{{ 'labBarcode.order' | t }}:</span> #{{ c.orderId }}</div>
                  <div class="col-sm-6"><span class="text-muted">{{ 'labBarcode.collectedAt' | t }}:</span> {{ c.sample.collectedAt | date: 'dd.MM.yyyy HH:mm' }}</div>
                  <div class="col-12"><span class="text-muted">{{ 'labBarcode.tests' | t }}:</span> {{ c.tests.join(', ') }}</div>
                  @if (c.sample.rejectedAt) {
                    <div class="col-12 text-danger"><span class="text-muted">{{ 'labBarcode.reason' | t }}:</span> {{ c.sample.rejectionReason }}</div>
                  } @else if (c.sample.receivedAt) {
                    <div class="col-12"><span class="text-muted">{{ 'labBarcode.receivedBy' | t }}:</span> {{ c.sample.receivedByName || '—' }}, {{ c.sample.receivedAt | date: 'dd.MM.yyyy HH:mm' }}</div>
                  }
                </div>

                @if (!c.sample.rejectedAt) {
                  @if (rejecting()) {
                    <form (ngSubmit)="reject(c)" class="d-flex gap-2 mt-3">
                      <select class="form-select form-select-sm" name="reasonPick" [(ngModel)]="reason">
                        <option value="">{{ 'labBarcode.pickReason' | t }}</option>
                        @for (r of reasons; track r) { <option [value]="r | t">{{ r | t }}</option> }
                      </select>
                      <input class="form-control form-control-sm" name="reason" [(ngModel)]="reason" [placeholder]="'labBarcode.reasonPlaceholder' | t" maxlength="300" />
                      <button type="submit" class="btn btn-danger btn-sm text-nowrap" [disabled]="busy() || !reason.trim()">{{ 'labBarcode.reject' | t }}</button>
                      <button type="button" class="btn btn-light btn-sm" (click)="rejecting.set(false)">{{ 'labBarcode.cancel' | t }}</button>
                    </form>
                  } @else {
                    <button type="button" class="btn btn-outline-danger btn-sm mt-3" (click)="rejecting.set(true)">
                      <i class="ri-close-circle-line me-1"></i>{{ 'labBarcode.rejectTube' | t }}
                    </button>
                  }
                }
              </div>
            }
          </div>
        </div>
      </div>

      <div class="col-lg-5">
        <div class="card">
          <div class="card-header py-2"><h6 class="mb-0">{{ 'labBarcode.thisSession' | t }} ({{ receivedCount() }})</h6></div>
          <div class="card-body p-0">
            @if (log().length === 0) {
              <div class="text-muted small p-3">{{ 'labBarcode.nothingYet' | t }}</div>
            } @else {
              <ul class="list-group list-group-flush small">
                @for (row of log(); track $index) {
                  <li class="list-group-item d-flex align-items-center gap-2 py-2">
                    <i [class]="icon(row.outcome)"></i>
                    <code>{{ row.barcode }}</code>
                    <span class="flex-grow-1 text-truncate">{{ row.patient }}</span>
                    <span class="text-muted">{{ row.at | date: 'HH:mm' }}</span>
                  </li>
                }
              </ul>
            }
          </div>
        </div>
      </div>
    </div>
  `,
})
export class SampleReceptionPage {
  private readonly lab = inject(DiagnosticsService);

  @ViewChild('scanInput') private scanInput?: ElementRef<HTMLInputElement>;

  code = '';
  reason = '';
  readonly reasons = ['labBarcode.reason.hemolyzed', 'labBarcode.reason.clotted', 'labBarcode.reason.insufficient', 'labBarcode.reason.wrongTube', 'labBarcode.reason.unlabeled'];

  readonly busy = signal(false);
  readonly error = signal('');
  readonly current = signal<ScannedSampleDto | null>(null);
  readonly rejecting = signal(false);
  readonly log = signal<ReceptionLogRow[]>([]);
  readonly receivedCount = signal(0);

  scan(): void {
    const code = this.code.trim();
    if (!code || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.rejecting.set(false);
    this.lab.receiveSample(code).subscribe({
      next: (r) => {
        this.current.set(r);
        if (!r.alreadyReceived) this.receivedCount.update((n) => n + 1);
        this.addLog(r.sample.sampleBarcode, r.patientName, r.alreadyReceived ? 'again' : 'received', '');
        this.done();
      },
      error: (e) => {
        const msg = apiErrorMessage(e);
        this.error.set(msg);
        this.current.set(null);
        // A rejected tube still shows who it belongs to.
        this.lab.scanSample(code).subscribe({ next: (r) => this.current.set(r), error: () => undefined });
        this.addLog(code.toUpperCase(), '—', 'error', msg);
        this.done();
      },
    });
  }

  reject(c: ScannedSampleDto): void {
    const reason = this.reason.trim();
    if (!reason || this.busy()) return;
    this.busy.set(true);
    this.lab.rejectSample(c.sample.sampleBarcode, reason).subscribe({
      next: (r) => {
        this.current.set(r);
        this.rejecting.set(false);
        this.reason = '';
        this.addLog(r.sample.sampleBarcode, r.patientName, 'rejected', reason);
        this.busy.set(false);
        this.focus();
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e));
        this.busy.set(false);
      },
    });
  }

  isUrgent(c: ScannedSampleDto): boolean {
    const p = c.priority;
    return p === 'High' || p === 'Urgent' || (typeof p === 'number' && p >= 3);
  }

  icon(outcome: ReceptionLogRow['outcome']): string {
    switch (outcome) {
      case 'received': return 'ri-checkbox-circle-fill text-success';
      case 'again': return 'ri-repeat-line text-warning';
      case 'rejected': return 'ri-close-circle-fill text-danger';
      default: return 'ri-error-warning-line text-danger';
    }
  }

  private addLog(barcode: string, patient: string, outcome: ReceptionLogRow['outcome'], note: string): void {
    this.log.update((rows) => [{ at: new Date(), barcode, patient, outcome, note }, ...rows].slice(0, 100));
  }

  /** Ready for the next tube: clear the field and put the cursor back in it. */
  private done(): void {
    this.code = '';
    this.busy.set(false);
    this.focus();
  }

  private focus(): void {
    setTimeout(() => this.scanInput?.nativeElement.focus());
  }
}
