import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CriticalAlertChannel, CriticalAlertsService, LabCriticalAlertDto } from './critical-alerts.service';
import { DrawerComponent, EmptyStateComponent, FeedbackService } from '../../shared/ui';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/utils/api-error';

interface AckForm {
  alert: LabCriticalAlertDto;
  channel: CriticalAlertChannel;
  communicatedTo: string;
  note: string;
}

/**
 * Critical laboratory values: the open ones first (oldest at the top), then the confirmed history.
 * The ordering doctor confirms in the system; the laboratory records a phone call or a handover, with who was told.
 */
@Component({
  selector: 'app-critical-values-page',
  imports: [CommonModule, FormsModule, RouterLink, DrawerComponent, EmptyStateComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-title-box d-sm-flex align-items-center justify-content-between">
      <h4 class="mb-sm-0">{{ 'critical.title' | t }}</h4>
      <div class="btn-group btn-group-sm" role="group">
        <button type="button" class="btn" [class.btn-primary]="openOnly()" [class.btn-light]="!openOnly()" (click)="setOpenOnly(true)">
          {{ 'critical.filterOpen' | t }}
        </button>
        <button type="button" class="btn" [class.btn-primary]="!openOnly()" [class.btn-light]="openOnly()" (click)="setOpenOnly(false)">
          {{ 'critical.filterAll' | t }}
        </button>
      </div>
    </div>

    <div class="alert alert-info small py-2"><i class="ri-information-line me-1"></i>{{ (labSide ? 'critical.introLab' : 'critical.introDoctor') | t }}</div>

    <div class="card">
      <div class="card-body p-0">
        @if (loading() && !alerts().length) {
          <div class="text-center py-5"><div class="spinner-border text-primary"></div></div>
        } @else if (!alerts().length) {
          <hms-empty-state icon="ri-shield-check-line" [title]="'critical.emptyTitle' | t" [text]="(openOnly() ? 'critical.emptyOpen' : 'critical.emptyAll') | t" />
        } @else {
          <div class="table-responsive">
            <table class="table table-sm table-hover align-middle mb-0">
              <thead class="table-light">
                <tr>
                  <th>{{ 'critical.raised' | t }}</th>
                  <th>{{ 'critical.patient' | t }}</th>
                  <th>{{ 'critical.test' | t }}</th>
                  <th class="text-end">{{ 'critical.value' | t }}</th>
                  <th>{{ 'critical.doctor' | t }}</th>
                  <th>{{ 'critical.status' | t }}</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                @for (a of alerts(); track a.id) {
                  <tr [class.table-danger]="!a.acknowledgedAt">
                    <td class="small text-nowrap">
                      {{ a.raisedAt | date: 'dd.MM HH:mm' }}
                      @if (!a.acknowledgedAt) { <div class="text-danger fw-semibold">{{ 'critical.minutesAgo' | t: { n: minutes(a) } }}</div> }
                    </td>
                    <td>
                      <a [routerLink]="['/patients', a.patientId, 'card']" class="fw-medium">{{ a.patientName }}</a>
                      @if (a.medicalRecordNumber) { <div class="small text-muted">{{ a.medicalRecordNumber }}</div> }
                    </td>
                    <td>{{ a.testName }}</td>
                    <td class="text-end">
                      <span class="fw-bold text-danger">{{ a.value }}</span> <span class="small text-muted">{{ a.unit }}</span>
                      @if (a.referenceRange) { <div class="small text-muted">{{ 'critical.ref' | t }} {{ a.referenceRange }}</div> }
                    </td>
                    <td>
                      @if (a.doctorName) { {{ a.doctorName }} } @else { <span class="badge bg-warning-subtle text-warning">{{ 'critical.noDoctor' | t }}</span> }
                    </td>
                    <td class="small">
                      @if (a.acknowledgedAt) {
                        <span class="badge bg-success-subtle text-success"><i class="ri-check-line me-1"></i>{{ channelLabel(a.channel) }}</span>
                        <div class="text-muted">{{ a.acknowledgedAt | date: 'dd.MM HH:mm' }} · {{ a.acknowledgedByName }}</div>
                        @if (a.communicatedTo) { <div class="text-muted">{{ 'critical.toldTo' | t }} {{ a.communicatedTo }}</div> }
                        @if (a.note) { <div class="text-muted fst-italic">{{ a.note }}</div> }
                      } @else if (a.needsCall) {
                        <span class="badge bg-danger"><i class="ri-phone-line me-1"></i>{{ 'critical.needsCall' | t }}</span>
                      } @else {
                        <span class="badge bg-danger-subtle text-danger">{{ 'critical.waiting' | t }}</span>
                      }
                    </td>
                    <td class="text-end">
                      @if (!a.acknowledgedAt && (a.isMine || labSide)) {
                        <button type="button" class="btn btn-sm btn-danger" (click)="startAck(a)">{{ 'critical.confirm' | t }}</button>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>
    </div>

    <hms-drawer [open]="!!ack()" [title]="'critical.confirmTitle' | t" [subtitle]="ackSubtitle()" (closed)="ack.set(null)">
      @if (ack(); as f) {
        <div class="alert alert-danger py-2">
          <div class="fw-semibold">{{ f.alert.patientName }}</div>
          {{ f.alert.testName }}: <strong>{{ f.alert.value }} {{ f.alert.unit }}</strong>
          @if (f.alert.referenceRange) { <span class="small">({{ 'critical.ref' | t }} {{ f.alert.referenceRange }})</span> }
        </div>
        <form (ngSubmit)="submitAck()">
          <label class="form-label">{{ 'critical.how' | t }}</label>
          <div class="d-flex flex-column gap-1 mb-3">
            @if (f.alert.isMine) {
              <label class="form-check"><input class="form-check-input" type="radio" name="ch" [value]="0" [(ngModel)]="f.channel" />
                <span class="form-check-label">{{ 'critical.channel.0' | t }}</span></label>
            }
            <label class="form-check"><input class="form-check-input" type="radio" name="ch" [value]="1" [(ngModel)]="f.channel" />
              <span class="form-check-label">{{ 'critical.channel.1' | t }}</span></label>
            <label class="form-check"><input class="form-check-input" type="radio" name="ch" [value]="2" [(ngModel)]="f.channel" />
              <span class="form-check-label">{{ 'critical.channel.2' | t }}</span></label>
          </div>
          @if (f.channel !== 0) {
            <label class="form-label">{{ 'critical.toldTo' | t }} *</label>
            <input class="form-control mb-1" name="to" maxlength="200" [(ngModel)]="f.communicatedTo" [placeholder]="f.alert.doctorName || ''" />
            <div class="form-text mb-3">{{ 'critical.readBack' | t }}</div>
          }
          <label class="form-label">{{ 'critical.note' | t }}</label>
          <textarea class="form-control mb-3" rows="2" name="note" maxlength="500" [(ngModel)]="f.note" [placeholder]="'critical.notePh' | t"></textarea>
          <button type="submit" class="btn btn-danger w-100" [disabled]="busy() || (f.channel !== 0 && !f.communicatedTo.trim())">
            <i class="ri-check-double-line me-1"></i>{{ 'critical.confirm' | t }}
          </button>
        </form>
      }
    </hms-drawer>
  `,
})
export class CriticalValuesPage implements OnInit {
  private readonly service = inject(CriticalAlertsService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly auth = inject(AuthService);

  readonly alerts = signal<LabCriticalAlertDto[]>([]);
  readonly loading = signal(false);
  readonly openOnly = signal(true);
  readonly ack = signal<AckForm | null>(null);
  readonly busy = signal(false);
  private readonly now = signal(Date.now());

  readonly labSide = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Laboratory', 'Laboratori'].some((r) => this.auth.hasRole(r));
  readonly ackSubtitle = computed(() => this.ack()?.alert.doctorName ?? '');

  ngOnInit(): void {
    this.load();
  }

  setOpenOnly(v: boolean): void {
    this.openOnly.set(v);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.service.list(this.openOnly(), 30).subscribe({
      next: (l) => {
        this.now.set(Date.now());
        this.alerts.set(l);
        this.loading.set(false);
      },
      error: (e) => {
        this.loading.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  minutes(a: LabCriticalAlertDto): number {
    const raised = new Date(a.raisedAt.endsWith('Z') ? a.raisedAt : a.raisedAt + 'Z').getTime();
    return Math.max(0, Math.round((this.now() - raised) / 60000));
  }

  channelLabel(c: CriticalAlertChannel | null | undefined): string {
    return this.i18n.t('critical.channel.' + (c ?? 0));
  }

  startAck(a: LabCriticalAlertDto): void {
    this.ack.set({ alert: a, channel: a.isMine ? 0 : 1, communicatedTo: a.isMine ? '' : a.doctorName ?? '', note: '' });
  }

  submitAck(): void {
    const f = this.ack();
    if (!f || this.busy()) return;
    this.busy.set(true);
    this.service
      .acknowledge(f.alert.id, {
        channel: Number(f.channel) as CriticalAlertChannel,
        communicatedTo: Number(f.channel) === 0 ? null : f.communicatedTo.trim(),
        note: f.note.trim() || null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.ack.set(null);
          this.feedback.success(this.i18n.t('critical.confirmed'));
          window.dispatchEvent(new Event('hms:critical-alerts-changed'));
          this.load();
        },
        error: (e) => {
          this.busy.set(false);
          this.feedback.error(apiErrorMessage(e));
        },
      });
  }
}
