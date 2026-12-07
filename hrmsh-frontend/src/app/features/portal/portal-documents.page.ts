import { tr } from '../../core/i18n/i18n.service';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { PortalDocumentKind, PortalInvoice, PortalPrescription, PortalService, PortalVisit } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

type Tab = 'prescriptions' | 'invoices' | 'visits';

@Component({
    selector: 'app-portal-documents',
    imports: [CommonModule, TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <h4 class="mb-3">{{ 'ui.documents' | t }}</h4>
    <ul class="nav nav-pills mb-3" role="tablist">
      <li class="nav-item" *ngFor="let t of tabs">
        <button type="button" class="nav-link" role="tab" [class.active]="tab() === t.key" [attr.aria-selected]="tab() === t.key" (click)="tab.set(t.key)">
          <i class="me-1" [ngClass]="t.icon"></i>{{ t.label }}
        </button>
      </li>
    </ul>
    <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>

    <!-- prescriptions -->
    <ng-container *ngIf="tab() === 'prescriptions'">
      <div class="text-muted" *ngIf="prescriptions().length === 0">{{ 'ui.noPrescriptions' | t }}</div>
      <div class="card mb-3" *ngFor="let p of prescriptions()">
        <div class="card-header d-flex flex-wrap align-items-center gap-2">
          <div class="flex-grow-1"><span class="fw-semibold">{{ p.date | date: 'dd.MM.yyyy' }}</span><span class="text-muted small" *ngIf="p.doctor"> · {{ p.doctor }}</span></div>
          <span class="badge" [ngClass]="p.status === 'Dispensed' ? 'bg-success-subtle text-success' : 'bg-info-subtle text-info'">{{ p.status === 'Dispensed' ? ('ui.dispensed' | t) : ('ui.prescribed' | t) }}</span>
          <button type="button" class="btn btn-sm btn-soft-primary" (click)="pdf('prescription', p.id)"><i class="ri-file-pdf-2-line me-1"></i>PDF</button>
        </div>
        <ul class="list-group list-group-flush">
          <li class="list-group-item" *ngFor="let i of p.items">
            <div class="fw-semibold">{{ i.medicine }} <span class="text-muted fw-normal small">× {{ i.quantity }}</span></div>
            <div class="small">{{ [i.dosage, i.frequency, i.duration].filter(isSet).join(' · ') }}</div>
            <div class="small text-muted fst-italic" *ngIf="i.instructions">{{ i.instructions }}</div>
          </li>
        </ul>
      </div>
    </ng-container>

    <!-- invoices -->
    <ng-container *ngIf="tab() === 'invoices'">
      <div class="text-muted" *ngIf="invoices().length === 0">{{ 'ui.noInvoices' | t }}</div>
      <div class="table-responsive" *ngIf="invoices().length > 0">
        <table class="table align-middle">
          <thead class="table-light">
            <tr><th scope="col">{{ 'ui.invoice' | t }}</th><th scope="col">{{ 'ui.date' | t }}</th><th scope="col" class="text-end">{{ 'ui.total' | t }}</th><th scope="col" class="text-end">{{ 'ui.insurance' | t }}</th><th scope="col" class="text-end">{{ 'ui.yourShare' | t }}</th><th scope="col" class="text-end">{{ 'ui.toPay' | t }}</th><th scope="col"></th></tr>
          </thead>
          <tbody>
            <tr *ngFor="let i of invoices()">
              <td>{{ i.number }}</td>
              <td>{{ i.date | date: 'dd.MM.yyyy' }}</td>
              <td class="text-end">{{ i.total | number: '1.2-2' }} €</td>
              <td class="text-end text-muted">{{ i.insurerShare ? (i.insurerShare | number: '1.2-2') + ' €' : '—' }}</td>
              <td class="text-end">{{ i.patientShare | number: '1.2-2' }} €</td>
              <td class="text-end fw-semibold" [class.text-warning]="i.balance > 0">{{ i.balance > 0 ? (i.balance | number: '1.2-2') + ' €' : ('ui.paid' | t) }}</td>
              <td class="text-end"><button type="button" class="btn btn-sm btn-soft-primary" (click)="pdf('invoice', i.id)" [attr.aria-label]="'PDF of invoice ' + i.number"><i class="ri-file-pdf-2-line"></i></button></td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="small text-muted">{{ 'ui.paymentsAreMadeAtTheCashDesk' | t }}</p>
    </ng-container>

    <!-- visits -->
    <ng-container *ngIf="tab() === 'visits'">
      <div class="text-muted" *ngIf="visits().length === 0">{{ 'ui.noVisits' | t }}</div>
      <div class="list-group">
        <div class="list-group-item" *ngFor="let v of visits()">
          <div class="d-flex flex-wrap gap-2">
            <span class="fw-semibold">{{ v.date | date: 'dd.MM.yyyy' }}</span>
            <span>{{ v.doctor || '—' }}</span><span class="text-muted" *ngIf="v.department">· {{ v.department }}</span>
          </div>
          <div class="small" *ngIf="v.diagnosis || v.diagnosisCode">
            {{ 'ui.diagnosis' | t }}: {{ v.diagnosis || '' }} <span class="text-muted" *ngIf="v.diagnosisCode">({{ v.diagnosisCode }})</span>
          </div>
        </div>
      </div>
    </ng-container>
  `
})
export class PortalDocumentsPage implements OnInit {
  private readonly portal = inject(PortalService);
  private readonly route = inject(ActivatedRoute);

  readonly tabs: { key: Tab; label: string; icon: string }[] = [
    { key: 'prescriptions', label: tr('ui.prescriptions'), icon: 'ri-capsule-line' },
    { key: 'invoices', label: tr('ui.invoices'), icon: 'ri-bill-line' },
    { key: 'visits', label: tr('ui.visits'), icon: 'ri-stethoscope-line' },
  ];
  readonly tab = signal<Tab>('prescriptions');
  readonly prescriptions = signal<PortalPrescription[]>([]);
  readonly invoices = signal<PortalInvoice[]>([]);
  readonly visits = signal<PortalVisit[]>([]);
  readonly error = signal<string | null>(null);

  readonly isSet = (x: string | null | undefined): boolean => !!x && x.trim().length > 0;

  ngOnInit(): void {
    const t = this.route.snapshot.queryParamMap.get('tab') as Tab | null;
    if (t && this.tabs.some((x) => x.key === t)) this.tab.set(t);
    const fail = (e: unknown) => this.error.set(apiErrorMessage(e));
    this.portal.prescriptions().subscribe({ next: (x) => this.prescriptions.set(x), error: fail });
    this.portal.invoices().subscribe({ next: (x) => this.invoices.set(x), error: fail });
    this.portal.visits().subscribe({ next: (x) => this.visits.set(x), error: fail });
  }

  pdf(kind: PortalDocumentKind, id: number): void {
    this.portal.openDocument(kind, id).subscribe({ error: (e) => this.error.set(apiErrorMessage(e)) });
  }
}
