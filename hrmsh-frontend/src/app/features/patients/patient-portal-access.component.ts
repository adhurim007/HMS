import { ChangeDetectionStrategy, Component, Input, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { apiErrorMessage } from '../../core/utils/api-error';

interface PortalAccess {
  hasAccount: boolean;
  accountEmail?: string | null;
  accountDisabled: boolean;
  invitationExpiresAt?: string | null;
}

interface PortalInvitation {
  code: string;
  expiresAt: string;
  patientName: string;
  medicalRecordNumber: string;
}

/**
 * "Patient portal" button for the patient card: shows whether the patient has an account, creates a one-time
 * activation code (shown once, printable as a slip) and withdraws access.
 */
@Component({
  selector: 'app-patient-portal-access',
  standalone: true,
  imports: [CommonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`.code { font-family: ui-monospace, Consolas, monospace; letter-spacing: .15em; font-size: 1.8rem; }`],
  template: `
    <button type="button" class="btn btn-soft-success btn-sm" (click)="openDialog()">
      <i class="ri-user-heart-line me-1"></i>Patient portal
    </button>

    <ng-container *ngIf="open()">
      <div class="modal-backdrop fade show"></div>
      <div class="modal fade show d-block" tabindex="-1" role="dialog" aria-modal="true" aria-labelledby="ppa-title" (click)="close()">
        <div class="modal-dialog modal-dialog-centered" role="document" (click)="$event.stopPropagation()">
          <div class="modal-content">
            <div class="modal-header">
              <h5 class="modal-title" id="ppa-title">Patient portal</h5>
              <button type="button" class="btn-close" aria-label="Close" (click)="close()"></button>
            </div>
            <div class="modal-body">
              <div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>
              <div *ngIf="!access() && !error()" class="text-center py-3"><div class="spinner-border text-primary" role="status"></div></div>

              <ng-container *ngIf="invitation() as inv">
                <div class="border rounded p-3 text-center mb-3" id="ppa-slip">
                  <div class="text-muted small">Activation code for {{ inv.patientName }} ({{ inv.medicalRecordNumber }})</div>
                  <div class="code fw-bold my-2">{{ inv.code }}</div>
                  <div class="small">Go to <strong>{{ portalUrl }}</strong>, enter this code, your record number and your date of birth.</div>
                  <div class="small text-muted">Valid until {{ inv.expiresAt | date: 'dd.MM.yyyy HH:mm' }} · works once</div>
                </div>
                <p class="small text-warning mb-0"><i class="ri-error-warning-line me-1"></i>The code is shown only now. Print it or write it down for the patient.</p>
              </ng-container>

              <ng-container *ngIf="access() as a">
                <ng-container *ngIf="!invitation()">
                  <p class="mb-2" *ngIf="a.hasAccount && !a.accountDisabled">
                    <i class="ri-checkbox-circle-line text-success me-1"></i>Active account: <strong>{{ a.accountEmail }}</strong>
                  </p>
                  <p class="mb-2" *ngIf="a.hasAccount && a.accountDisabled">
                    <i class="ri-forbid-line text-danger me-1"></i>Access withdrawn for {{ a.accountEmail }}.
                  </p>
                  <p class="mb-2" *ngIf="!a.hasAccount">
                    <i class="ri-information-line text-muted me-1"></i>No portal account yet.
                    <span *ngIf="a.invitationExpiresAt"> An activation code is open until {{ a.invitationExpiresAt | date: 'dd.MM.yyyy' }}.</span>
                  </p>
                  <p class="small text-muted mb-0">
                    The patient can see their appointments (and book free times), validated lab results, prescriptions and invoices.
                    They need their record number and date of birth together with the code.
                  </p>
                </ng-container>
              </ng-container>
            </div>
            <div class="modal-footer" *ngIf="access() as a">
              <button type="button" class="btn btn-soft-danger me-auto" *ngIf="a.hasAccount && !a.accountDisabled || a.invitationExpiresAt" (click)="revoke()" [disabled]="busy()">
                Withdraw access
              </button>
              <button type="button" class="btn btn-soft-primary" *ngIf="invitation()" (click)="print()"><i class="ri-printer-line me-1"></i>Print slip</button>
              <button type="button" class="btn btn-success" *ngIf="!invitation() && (!a.hasAccount || a.accountDisabled)" (click)="invite()" [disabled]="busy()">
                {{ a.invitationExpiresAt ? 'New code' : 'Create activation code' }}
              </button>
              <button type="button" class="btn btn-light" (click)="close()">Close</button>
            </div>
          </div>
        </div>
      </div>
    </ng-container>
  `,
})
export class PatientPortalAccessComponent {
  private readonly http = inject(HttpClient);
  @Input({ required: true }) patientId!: number;

  readonly open = signal(false);
  readonly access = signal<PortalAccess | null>(null);
  readonly invitation = signal<PortalInvitation | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly portalUrl = `${window.location.origin}/portal/activate`;

  private get base(): string {
    return `${environment.apiUrl}/patients/${this.patientId}/portal`;
  }

  openDialog(): void {
    this.open.set(true);
    this.invitation.set(null);
    this.load();
  }

  close(): void {
    this.open.set(false);
    this.invitation.set(null);
  }

  private load(): void {
    this.access.set(null);
    this.error.set(null);
    this.http.get<{ data: PortalAccess }>(this.base).pipe(map((r) => r.data)).subscribe({
      next: (a) => this.access.set(a),
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  invite(): void {
    this.busy.set(true);
    this.error.set(null);
    this.http.post<{ data: PortalInvitation }>(`${this.base}/invitation`, {}).pipe(map((r) => r.data)).subscribe({
      next: (inv) => {
        this.busy.set(false);
        this.invitation.set(inv);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }

  revoke(): void {
    if (!confirm('Withdraw portal access for this patient? Open codes stop working and the account can no longer sign in.')) return;
    this.busy.set(true);
    this.http.delete(this.base).subscribe({
      next: () => {
        this.busy.set(false);
        this.invitation.set(null);
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e));
      },
    });
  }

  /** Prints only the code slip, in a small window. */
  print(): void {
    const slip = document.getElementById('ppa-slip');
    const w = window.open('', '_blank', 'width=480,height=360');
    if (!slip || !w) return;
    w.document.write(`<html><head><title>Portal code</title></head><body style="font-family:sans-serif;text-align:center;padding:24px">${slip.innerHTML}</body></html>`);
    w.document.close();
    w.focus();
    w.print();
  }
}
