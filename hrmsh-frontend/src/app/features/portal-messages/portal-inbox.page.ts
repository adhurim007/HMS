import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpParams } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { FeedbackService, PageHeaderComponent } from '../../shared/ui';
import { PortalDoctor, PortalMessage, PortalThread, PortalThreadDetail, PortalThreadStatus, THREAD_CATEGORIES } from '../portal/portal.api';

type Filter = 'open' | 'unread' | 'closed' | 'all';

/** Staff inbox for messages from the patient portal. Doctors see conversations addressed to them or to the clinic. */
@Component({
  selector: 'app-portal-inbox',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe, PageHeaderComponent],
  styles: [`
    .thread { cursor: pointer; }
    .thread.active { background: var(--vz-primary-bg-subtle, rgba(64,81,137,.08)); }
    .bubble { max-width: 85%; white-space: pre-wrap; border-radius: .75rem; padding: .5rem .75rem; }
    .staff { background: var(--vz-primary); color: #fff; margin-left: auto; }
    .patient { background: var(--vz-secondary-bg); border: 1px solid var(--vz-border-color); }
  `],
  template: `
<hms-page-header [title]="'portalInbox.title' | t" [subtitle]="'portalInbox.subtitle' | t" [count]="threads().length" />

<ul class="nav nav-pills gap-1 mb-3">
  <li class="nav-item" *ngFor="let f of filters">
    <button type="button" class="nav-link py-1 px-3" [class.active]="filter() === f" (click)="setFilter(f)">{{ ('portalInbox.filter.' + f) | t }}</button>
  </li>
</ul>

<div class="row g-3">
  <div class="col-lg-5">
    <div class="card mb-0">
      <ul class="list-group list-group-flush">
        <li class="list-group-item text-muted" *ngIf="!loading() && threads().length === 0">{{ 'portalInbox.none' | t }}</li>
        <li *ngFor="let t of threads()" class="list-group-item thread" [class.active]="current()?.thread?.id === t.id"
            (click)="open(t.id)" (keydown.enter)="open(t.id)" tabindex="0" role="button">
          <div class="d-flex gap-2 align-items-center">
            <span class="fw-semibold flex-grow-1 text-truncate" [class.text-primary]="t.unread">{{ t.patientName }}</span>
            <span class="badge bg-primary" *ngIf="t.unread">{{ 'portalMsg.newBadge' | t }}</span>
            <span class="badge bg-secondary-subtle text-secondary" *ngIf="t.status === Status.Closed">{{ 'portalMsg.closed' | t }}</span>
          </div>
          <div class="small text-truncate">{{ t.subject }}</div>
          <div class="small text-muted">{{ t.lastMessageAt | date: 'dd.MM.yyyy HH:mm' }} · {{ ('portalMsg.cat.' + cat(t.category)) | t }} · {{ t.doctorName || ('portalInbox.clinic' | t) }}</div>
        </li>
      </ul>
    </div>
  </div>

  <div class="col-lg-7">
    <div class="card" *ngIf="current() as c; else pick">
      <div class="card-header d-flex flex-wrap gap-2 align-items-start">
        <div class="flex-grow-1">
          <h5 class="card-title mb-0">{{ c.thread.subject }}</h5>
          <div class="small text-muted">
            <a [routerLink]="['/patients', c.thread.patientId, 'card']">{{ c.thread.patientName }}</a>
            <span *ngIf="c.thread.medicalRecordNumber"> · {{ c.thread.medicalRecordNumber }}</span>
            · {{ ('portalMsg.cat.' + cat(c.thread.category)) | t }}
          </div>
        </div>
        <div class="d-flex gap-2 align-items-center">
          <label class="visually-hidden" for="pi-assign">{{ 'portalInbox.assign' | t }}</label>
          <select id="pi-assign" class="form-select form-select-sm w-auto" [ngModel]="c.thread.doctorId ?? null" (ngModelChange)="assign(c.thread.id, $event)">
            <option [ngValue]="null">{{ 'portalInbox.clinic' | t }}</option>
            <option *ngFor="let d of doctors()" [ngValue]="d.id">{{ d.fullName }}</option>
          </select>
          <button type="button" class="btn btn-sm btn-light" (click)="toggleStatus(c.thread)">
            {{ (c.thread.status === Status.Open ? 'portalInbox.close' : 'portalInbox.reopen') | t }}
          </button>
        </div>
      </div>
      <div class="card-body d-flex flex-column gap-2">
        <div *ngFor="let m of c.messages" class="bubble" [class.staff]="!m.fromPatient" [class.patient]="m.fromPatient">
          <div class="small opacity-75 mb-1">{{ m.authorName }} · {{ m.sentAt | date: 'dd.MM.yyyy HH:mm' }}</div>{{ m.body }}
        </div>
      </div>
      <div class="card-footer">
        <label class="visually-hidden" for="pi-answer">{{ 'portalInbox.answer' | t }}</label>
        <textarea id="pi-answer" class="form-control mb-2" rows="4" maxlength="4000" [(ngModel)]="answer" [placeholder]="'portalInbox.answer' | t"></textarea>
        <div class="d-flex flex-wrap gap-2 align-items-center">
          <div class="form-check me-auto">
            <input id="pi-close" class="form-check-input" type="checkbox" [(ngModel)]="closeAfter" />
            <label class="form-check-label small" for="pi-close">{{ 'portalInbox.closeAfter' | t }}</label>
          </div>
          <span class="small text-muted">{{ 'portalInbox.notifyHint' | t }}</span>
          <button type="button" class="btn btn-primary btn-sm" [disabled]="busy() || !answer.trim()" (click)="send(c.thread.id)">
            <i class="ri-send-plane-line me-1" aria-hidden="true"></i>{{ 'portalMsg.send' | t }}
          </button>
        </div>
      </div>
    </div>
    <ng-template #pick><div class="text-muted text-center py-5">{{ 'portalMsg.pick' | t }}</div></ng-template>
  </div>
</div>
  `,
})
export class PortalInboxPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly base = `${environment.apiUrl}/portal-messages`;

  readonly filters: Filter[] = ['open', 'unread', 'closed', 'all'];
  readonly filter = signal<Filter>('open');
  readonly Status = PortalThreadStatus;
  readonly cat = (i: number) => THREAD_CATEGORIES[i] ?? 'General';
  readonly threads = signal<PortalThread[]>([]);
  readonly current = signal<PortalThreadDetail | null>(null);
  readonly doctors = signal<PortalDoctor[]>([]);
  readonly loading = signal(false);
  readonly busy = signal(false);
  answer = '';
  closeAfter = false;

  ngOnInit(): void {
    this.load();
    this.get<PortalDoctor[]>('doctors').subscribe({ next: (d) => this.doctors.set(d), error: () => {} });
  }

  private get<T>(path: string, params?: HttpParams): Observable<T> {
    return this.http.get<{ data: T }>(`${this.base}${path ? '/' + path : ''}`, { params }).pipe(map((r) => r.data));
  }

  setFilter(f: Filter): void {
    this.filter.set(f);
    this.load();
  }

  load(): void {
    const f = this.filter();
    let params = new HttpParams();
    if (f === 'all') params = params.set('all', true);
    else if (f === 'closed') params = params.set('status', 'Closed');
    else if (f === 'unread') params = params.set('unreadOnly', true).set('all', true);
    this.loading.set(true);
    this.get<PortalThread[]>('', params).subscribe({
      next: (list) => { this.loading.set(false); this.threads.set(list); },
      error: (e) => { this.loading.set(false); this.feedback.error(apiErrorMessage(e)); },
    });
  }

  open(id: number): void {
    this.get<PortalThreadDetail>(String(id)).subscribe({
      next: (d) => {
        this.current.set(d);
        this.answer = '';
        this.closeAfter = false;
        this.threads.update((list) => list.map((t) => (t.id === id ? { ...t, unread: false } : t)));
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  send(id: number): void {
    this.busy.set(true);
    this.http.post<{ data: PortalMessage }>(`${this.base}/${id}/answer`, { body: this.answer.trim(), close: this.closeAfter }).subscribe({
      next: (r) => {
        this.busy.set(false);
        const closed = this.closeAfter;
        this.current.update((c) => (c ? { thread: { ...c.thread, status: closed ? PortalThreadStatus.Closed : PortalThreadStatus.Open }, messages: [...c.messages, r.data] } : c));
        this.answer = '';
        this.closeAfter = false;
        this.feedback.success(this.i18n.t('portalInbox.sent'));
        this.load();
      },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e)); },
    });
  }

  toggleStatus(t: PortalThread): void {
    const status = t.status === PortalThreadStatus.Open ? PortalThreadStatus.Closed : PortalThreadStatus.Open;
    this.http.post(`${this.base}/${t.id}/status`, { status }).subscribe({
      next: () => { this.current.update((c) => (c ? { ...c, thread: { ...c.thread, status } } : c)); this.load(); },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  assign(id: number, doctorId: number | null): void {
    this.http.post(`${this.base}/${id}/assign`, { doctorId }).subscribe({
      next: () => {
        const name = this.doctors().find((d) => d.id === doctorId)?.fullName ?? null;
        this.current.update((c) => (c ? { ...c, thread: { ...c.thread, doctorId, doctorName: name } } : c));
        this.feedback.success(this.i18n.t('portalInbox.assigned'));
        this.load();
      },
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }
}
